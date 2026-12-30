using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace Updater
{
    /// <summary>
    /// ZKCAD 独立更新器（无 UI 控制台程序）。
    ///
    /// 调用契约（由主程序的 UpdateManager 发起）：
    ///     Updater.exe --pid &lt;主进程PID&gt; --zip &lt;更新包ZIP路径&gt; --target &lt;安装目录&gt; --exe &lt;主程序exe文件名&gt;
    ///
    /// 执行流程：
    ///     1. 解析参数（缺参则打印用法并退出）
    ///     2. 等待主进程退出（最多 30 秒）
    ///     3. 再等 1 秒，确保文件句柄释放
    ///     4. 解压 ZIP 到目标目录（逐条目覆盖）
    ///     5. 删除临时 ZIP
    ///     6. 启动主程序
    ///
    /// 说明：.NET Framework 4.8 的 <c>ZipFile.ExtractToDirectory</c> 只有
    /// <c>(string, string)</c> 与 <c>(string, string, Encoding)</c> 两个重载，
    /// 没有 .NET Core 的 <c>bool overwrite</c> 重载，且遇到已存在文件会直接抛
    /// IOException，无法用于"覆盖安装目录"的升级场景；因此这里改用
    /// <c>ZipFileExtensions.ExtractToFile(entry, dest, true)</c> 逐条目覆盖解压。
    ///
    /// 退出码：
    ///     0 = 全部成功
    ///     1 = 命令行参数缺失/非法
    ///     2 = 部分文件覆盖失败（已记录日志，主程序仍已启动）
    ///     3 = 主程序启动失败
    ///     4 = 未预期的致命异常
    /// </summary>
    internal static class Program
    {
        private const string LogFileName = "update_log.txt";

        /// <summary>等待主进程退出的最长时间（毫秒）。</summary>
        private const int WaitForExitTimeoutMs = 30000;

        /// <summary>主进程退出后额外等待时间，确保句柄释放。</summary>
        private const int PostExitDelayMs = 1000;

        /// <summary>单个文件覆盖失败时的重试次数。</summary>
        private const int ExtractRetryCount = 3;

        /// <summary>重试基础间隔（毫秒），按次数递增。</summary>
        private const int ExtractRetryDelayMs = 250;

        private const int ExitOk = 0;
        private const int ExitBadArgs = 1;
        private const int ExitPartialFailed = 2;
        private const int ExitLaunchFailed = 3;
        private const int ExitFatal = 4;

        /// <summary>日志文件全路径（优先目标目录，不可写时回退到更新器自身目录）。</summary>
        private static string _logPath;
        private static bool _logFallbackTried;

        /// <summary>更新器自身 exe 路径（缓存，避免在重试循环里反复查询 MainModule）。</summary>
        private static string _selfExePath;
        private static bool _selfExePathResolved;

        private static int Main(string[] args)
        {
            string target = null;
            string exeName = null;
            string zipPath = null;
            int pid;

            try
            {
                // ---------- 1. 解析命令行参数 ----------
                if (!TryParseArgs(args, out pid, out zipPath, out target, out exeName))
                {
                    // 参数错误也尽量留痕：若已解析出 target，就把用法一并写进 update_log.txt。
                    if (!string.IsNullOrEmpty(target))
                    {
                        InitLog(target);
                    }

                    PrintUsage();
                    return ExitBadArgs;
                }

                InitLog(target);

                Log("==== Updater started ====");
                Log("args    : " + string.Join(" ", args ?? new string[0]));
                Log("pid     : " + pid);
                Log("zip     : " + zipPath);
                Log("target  : " + target);
                Log("exe     : " + exeName);
                Log("self    : " + CurrentExePath());

                // 提前探测目标目录写权限：Program Files 下的覆盖通常需要管理员权限，
                // 权限不足时这里给出明确指引，而不是等几十个条目逐个失败后才发现。
                ProbeTargetWritable(target);

                // ---------- 2/3. 等待主进程退出 + 句柄释放缓冲 ----------
                WaitForMainProcess(pid);

                // ---------- 4. 解压覆盖 ----------
                int failedCount = 0;
                if (File.Exists(zipPath))
                {
                    failedCount = ExtractPackage(zipPath, target);
                }
                else
                {
                    failedCount = 1;
                    Log("[ERROR] update package not found: " + zipPath);
                }

                // ---------- 5. 删除临时 ZIP ----------
                TryDeletePackage(zipPath);

                // ---------- 6. 启动主程序 ----------
                // 即使解压有失败条目也要启动，让用户至少能用旧版本。
                if (!TryStartMain(target, exeName))
                {
                    Log("==== Updater finished with launch failure ====");
                    return ExitLaunchFailed;
                }

                if (failedCount > 0)
                {
                    Log("==== Updater finished with " + failedCount + " failed entry(ies) ====");
                    return ExitPartialFailed;
                }

                Log("==== Updater finished successfully ====");
                return ExitOk;
            }
            catch (Exception ex)
            {
                Log("[FATAL] " + FormatException(ex));

                // 兜底：无论如何都尽量把主程序拉起来，避免用户"更新完程序没了"。
                if (!string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(exeName))
                {
                    try
                    {
                        TryStartMain(target, exeName);
                    }
                    catch (Exception ex2)
                    {
                        Log("[ERROR] fallback launch failed: " + FormatException(ex2));
                    }
                }

                return ExitFatal;
            }
        }

        #region 参数解析

        /// <summary>
        /// 解析命令行。同时支持 <c>--key value</c> 与 <c>--key=value</c> 两种写法，键名大小写不敏感。
        /// </summary>
        private static bool TryParseArgs(string[] args, out int pid, out string zipPath, out string target, out string exeName)
        {
            pid = 0;
            zipPath = null;
            target = null;
            exeName = null;

            string pidText = null;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i];
                    if (string.IsNullOrEmpty(arg))
                    {
                        continue;
                    }

                    string key = arg;
                    string value = null;

                    int eq = arg.IndexOf('=');
                    if (eq >= 0)
                    {
                        key = arg.Substring(0, eq);
                        value = arg.Substring(eq + 1);
                    }
                    else if (i + 1 < args.Length && !IsSwitch(args[i + 1]))
                    {
                        value = args[++i];
                    }

                    value = TrimQuotes(value);

                    switch (key.Trim().ToLowerInvariant())
                    {
                        case "--pid":
                        case "-pid":
                        case "/pid":
                            pidText = value;
                            break;
                        case "--zip":
                        case "-zip":
                        case "/zip":
                            zipPath = value;
                            break;
                        case "--target":
                        case "-target":
                        case "/target":
                            target = value;
                            break;
                        case "--exe":
                        case "-exe":
                        case "/exe":
                            exeName = value;
                            break;
                        default:
                            // 未识别的参数直接忽略，保持向前兼容。
                            break;
                    }
                }
            }

            if (string.IsNullOrEmpty(pidText) || string.IsNullOrEmpty(zipPath)
                || string.IsNullOrEmpty(target) || string.IsNullOrEmpty(exeName))
            {
                return false;
            }

            if (!int.TryParse(pidText, out pid))
            {
                return false;
            }

            target = TrimTrailingSeparator(TrimQuotes(target));
            zipPath = TrimQuotes(zipPath);
            exeName = TrimQuotes(exeName);

            return !string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(exeName) && !string.IsNullOrEmpty(zipPath);
        }

        private static bool IsSwitch(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return false;
            }

            return s.StartsWith("--") || s.StartsWith("-") || s.StartsWith("/");
        }

        private static string TrimQuotes(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return s;
            }

            return s.Trim().Trim('"').Trim();
        }

        /// <summary>
        /// 去掉目录末尾的分隔符，但保留形如 "C:\\" 的驱动器根与 "\\\\server\\share" 这类 UNC 根。
        /// （直接用 TrimEnd('\\') 会把 "C:\\" 变成 "C:"，而 GetFullPath("C:") 会解析成该盘当前目录。）
        /// </summary>
        private static string TrimTrailingSeparator(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return path;
            }

            int end = path.Length;
            while (end > 3 && (path[end - 1] == '\\' || path[end - 1] == '/'))
            {
                end--;
            }

            return path.Substring(0, end);
        }

        private static void PrintUsage()
        {
            string usage =
                "ZKCAD Updater - usage:" + Environment.NewLine +
                "  Updater.exe --pid <mainProcessId> --zip <packageZipPath> --target <installDir> --exe <mainExeFileName>" + Environment.NewLine +
                Environment.NewLine +
                "  --pid      PID of the running ZKCAD process to wait for (0 = do not wait)" + Environment.NewLine +
                "  --zip      full path of the downloaded update package (.zip)" + Environment.NewLine +
                "  --target   installation directory that the package is extracted into" + Environment.NewLine +
                "  --exe      main executable file name, e.g. ZKCAD.exe" + Environment.NewLine +
                Environment.NewLine +
                "Example:" + Environment.NewLine +
                "  Updater.exe --pid 12345 --zip C:\\Temp\\ZKCAD-update-2.1.0.zip --target \"C:\\Program Files\\ZKCAD\" --exe ZKCAD.exe";

            WriteToConsole(usage);

            // 参数错误时也可能已经拿到 target（例如只缺 --exe），尽量把用法也落盘一份。
            try
            {
                if (_logPath != null)
                {
                    AppendTo(_logPath, "[ERROR] invalid or missing arguments." + Environment.NewLine + usage);
                }
            }
            catch
            {
                // 忽略：日志失败不能影响退出码。
            }
        }

        #endregion

        #region 等待主进程

        private static void WaitForMainProcess(int pid)
        {
            if (pid <= 0)
            {
                Log("[INFO] pid <= 0, skip waiting for main process.");
                Thread.Sleep(PostExitDelayMs);
                return;
            }

            try
            {
                Process process = Process.GetProcessById(pid);
                using (process)
                {
                    Log("[INFO] waiting for main process '" + process.ProcessName + "' (pid=" + pid + ") to exit, timeout="
                        + WaitForExitTimeoutMs + "ms ...");

                    if (process.WaitForExit(WaitForExitTimeoutMs))
                    {
                        Log("[INFO] main process exited.");
                    }
                    else
                    {
                        // 超时说明主进程仍在运行：文件很可能仍被占用。
                        // 仍然继续尝试覆盖（能覆盖多少算多少），失败条目会被单独记录。
                        Log("[WARN] main process did not exit within " + WaitForExitTimeoutMs
                            + "ms. Proceeding anyway; locked files will be reported.");
                    }
                }
            }
            catch (ArgumentException)
            {
                // 进程已经不存在（正常情况：主程序启动更新器后立刻退出）。
                Log("[INFO] main process (pid=" + pid + ") is already gone.");
            }
            catch (Exception ex)
            {
                Log("[WARN] wait for main process failed: " + FormatException(ex));
            }

            // 主进程退出后再等一会儿，确保 OS 释放文件句柄。
            Log("[INFO] sleeping " + PostExitDelayMs + "ms for handle release ...");
            Thread.Sleep(PostExitDelayMs);
        }

        #endregion

        #region 解压覆盖

        /// <summary>
        /// 把更新包逐条目解压到目标目录，已存在的文件一律覆盖。
        /// 返回覆盖失败的条目数（0 表示全部成功）。
        /// </summary>
        private static int ExtractPackage(string zipPath, string targetDir)
        {
            string targetRoot;

            try
            {
                targetRoot = EnsureTrailingSeparator(Path.GetFullPath(targetDir));

                if (!Directory.Exists(targetRoot))
                {
                    Directory.CreateDirectory(targetRoot);
                    Log("[INFO] created target directory: " + targetRoot);
                }
            }
            catch (Exception ex)
            {
                Log("[ERROR] cannot prepare target directory '" + targetDir + "': " + FormatException(ex));
                return 1;
            }

            int okCount = 0;
            int failedCount = 0;
            int dirCount = 0;

            Log("[INFO] extracting '" + zipPath + "' -> '" + targetRoot + "' ...");

            try
            {
                using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string relative = entry.FullName.Replace('/', '\\');

                        if (string.IsNullOrEmpty(relative))
                        {
                            continue;
                        }

                        // 目录条目（Name 为空）只建目录。
                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            try
                            {
                                string dirPath = Path.GetFullPath(Path.Combine(targetRoot, relative));
                                if (IsInsideRoot(dirPath, targetRoot))
                                {
                                    Directory.CreateDirectory(dirPath);
                                    dirCount++;
                                }
                                else
                                {
                                    Log("[WARN] skipped out-of-target directory entry: " + entry.FullName);
                                    failedCount++;
                                }
                            }
                            catch (Exception ex)
                            {
                                Log("[WARN] cannot create directory '" + entry.FullName + "': " + FormatException(ex));
                                failedCount++;
                            }

                            continue;
                        }

                        string destination;
                        try
                        {
                            destination = Path.GetFullPath(Path.Combine(targetRoot, relative));
                        }
                        catch (Exception ex)
                        {
                            Log("[ERROR] invalid entry path '" + entry.FullName + "': " + FormatException(ex));
                            failedCount++;
                            continue;
                        }

                        // zip-slip 防护：拒绝逃出安装目录的条目（例如 ..\..\Windows\xxx）。
                        if (!IsInsideRoot(destination, targetRoot))
                        {
                            Log("[WARN] skipped out-of-target entry: " + entry.FullName);
                            failedCount++;
                            continue;
                        }

                        if (ExtractEntryWithRetry(entry, destination))
                        {
                            okCount++;
                        }
                        else
                        {
                            failedCount++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 打开/读取 ZIP 本身失败：整包解压失败，交由上层"仍然启动主程序"。
                Log("[ERROR] extract aborted: " + FormatException(ex));
                return failedCount + 1;
            }

            Log("[INFO] extract finished. ok=" + okCount + ", failed=" + failedCount + ", dirs=" + dirCount);
            return failedCount;
        }

        /// <summary>
        /// 覆盖写出单个条目，带重试；被占用时尝试把旧文件改名让路。
        /// </summary>
        private static bool ExtractEntryWithRetry(ZipArchiveEntry entry, string destination)
        {
            Exception lastError = null;

            for (int attempt = 1; attempt <= ExtractRetryCount; attempt++)
            {
                try
                {
                    string dir = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    ClearReadOnly(destination);

                    // 关键：ExtractToFile(overwrite:true) 实现"覆盖已有文件"。
                    entry.ExtractToFile(destination, true);

                    // 覆盖成功后清掉可能留下的 .old 让路文件。
                    QuietDelete(destination + ".old");
                    return true;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    Log("[WARN] extract attempt " + attempt + "/" + ExtractRetryCount + " failed for '"
                        + entry.FullName + "': " + FormatException(ex));

                    // 旧文件可能被短暂占用：尝试改名让路，下一轮再写入新文件。
                    string backupPath = destination + ".old";
                    if (TryMoveAside(destination, backupPath))
                    {
                        Log("[INFO] moved locked file aside -> " + backupPath);
                    }
                    else if (string.Equals(destination, CurrentExePath(), StringComparison.OrdinalIgnoreCase))
                    {
                        Log("[WARN] cannot overwrite the running Updater itself: " + destination
                            + " (client should copy Updater.exe to a temp directory before launching)");
                    }

                    if (attempt < ExtractRetryCount)
                    {
                        Thread.Sleep(ExtractRetryDelayMs * attempt);
                    }
                }
            }

            Log("[ERROR] giving up on '" + entry.FullName + "' -> '" + destination + "'. last error: "
                + FormatException(lastError));
            return false;
        }

        private static void ClearReadOnly(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return;
                }

                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                {
                    File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                }
            }
            catch
            {
                // 属性处理失败不致命，后续写入自会暴露真正的错误。
            }
        }

        private static bool TryMoveAside(string path, string backupPath)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return false;
                }

                ClearReadOnly(path);

                if (File.Exists(backupPath))
                {
                    File.Delete(backupPath);
                }

                File.Move(path, backupPath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void QuietDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    ClearReadOnly(path);
                    File.Delete(path);
                }
            }
            catch
            {
                // 清理失败忽略。
            }
        }

        private static bool IsInsideRoot(string fullPath, string rootWithSeparator)
        {
            if (string.IsNullOrEmpty(fullPath) || string.IsNullOrEmpty(rootWithSeparator))
            {
                return false;
            }

            return fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase);
        }

        private static string EnsureTrailingSeparator(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return path;
            }

            char last = path[path.Length - 1];
            if (last == Path.DirectorySeparatorChar || last == Path.AltDirectorySeparatorChar)
            {
                return path;
            }

            return path + Path.DirectorySeparatorChar;
        }

        #endregion

        #region 清理与重启

        private static void TryDeletePackage(string zipPath)
        {
            if (string.IsNullOrEmpty(zipPath))
            {
                return;
            }

            try
            {
                if (!File.Exists(zipPath))
                {
                    Log("[INFO] temp package already gone: " + zipPath);
                    return;
                }

                ClearReadOnly(zipPath);
                File.Delete(zipPath);
                Log("[INFO] temp package deleted: " + zipPath);
            }
            catch (Exception ex)
            {
                // 删不掉不影响升级结果，只记录。
                Log("[WARN] cannot delete temp package '" + zipPath + "': " + FormatException(ex));
            }
        }

        private static bool TryStartMain(string targetDir, string exeName)
        {
            string exePath = null;

            try
            {
                exePath = Path.Combine(targetDir ?? string.Empty, exeName);

                if (!File.Exists(exePath))
                {
                    Log("[ERROR] main executable not found: " + exePath);
                    return false;
                }

                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = exePath,
                    // 工作目录必须是安装目录：主程序按 CWD 读取配置/底图等相对路径。
                    WorkingDirectory = targetDir,
                    UseShellExecute = true
                };

                Process process = Process.Start(startInfo);
                if (process != null)
                {
                    Log("[INFO] main program started, pid=" + process.Id);
                    process.Dispose();
                }
                else
                {
                    Log("[INFO] main program start returned null: " + exePath);
                }

                return true;
            }
            catch (Exception ex)
            {
                Log("[ERROR] cannot start main program '" + (exePath ?? "<unknown>") + "': " + FormatException(ex));
                return false;
            }
        }

        #endregion

        #region 日志

        private static void InitLog(string targetDir)
        {
            _logFallbackTried = false;

            try
            {
                if (!string.IsNullOrEmpty(targetDir))
                {
                    if (!Directory.Exists(targetDir))
                    {
                        Directory.CreateDirectory(targetDir);
                    }

                    _logPath = Path.Combine(targetDir, LogFileName);
                    return;
                }
            }
            catch
            {
                _logPath = null;
            }

            _logPath = Path.Combine(CurrentDirectorySafe(), LogFileName);
        }

        private static void Log(string message)
        {
            string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + message;

            WriteToConsole(line);

            if (AppendTo(_logPath, line))
            {
                return;
            }

            // 目标目录不可写（权限/被占用）时回退到更新器自身目录，保证错误一定留痕。
            if (!_logFallbackTried)
            {
                _logFallbackTried = true;
                _logPath = Path.Combine(CurrentDirectorySafe(), LogFileName);
                AppendTo(_logPath, line);
            }
        }

        private static bool AppendTo(string path, string text)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            try
            {
                File.AppendAllText(path, text + Environment.NewLine, Encoding.UTF8);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void WriteToConsole(string text)
        {
            // 被 GUI 进程以 CreateNoWindow 方式拉起时可能没有控制台，写入失败一律忽略。
            try
            {
                Console.WriteLine(text);
            }
            catch
            {
                // ignore
            }
        }

        private static string FormatException(Exception ex)
        {
            if (ex == null)
            {
                return "<no exception>";
            }

            string message = ex.GetType().Name + ": " + ex.Message;
            if (ex.InnerException != null)
            {
                message += " | inner: " + ex.InnerException.GetType().Name + ": " + ex.InnerException.Message;
            }

            return message;
        }

        #endregion

        #region 辅助

        private static string CurrentExePath()
        {
            if (_selfExePathResolved)
            {
                return _selfExePath;
            }

            _selfExePathResolved = true;

            try
            {
                Process current = Process.GetCurrentProcess();
                using (current)
                {
                    if (current.MainModule != null && !string.IsNullOrEmpty(current.MainModule.FileName))
                    {
                        _selfExePath = current.MainModule.FileName;
                        return _selfExePath;
                    }
                }
            }
            catch
            {
                // 忽略，回退到 AppDomain。
            }

            try
            {
                _selfExePath = AppDomain.CurrentDomain.BaseDirectory;
            }
            catch
            {
                _selfExePath = string.Empty;
            }

            return _selfExePath;
        }

        /// <summary>
        /// 探测目标目录是否可写（写入并立即删除一个探针文件）。
        /// 不可写时提前给出"需要提权"的明确日志，便于定位权限类升级失败。
        /// </summary>
        private static void ProbeTargetWritable(string targetDir)
        {
            if (string.IsNullOrEmpty(targetDir))
            {
                return;
            }

            string probePath = null;

            try
            {
                if (!Directory.Exists(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }

                probePath = Path.Combine(targetDir, "update_probe.tmp");
                File.WriteAllText(probePath, "probe");
                Log("[INFO] target directory is writable.");
            }
            catch (Exception ex)
            {
                Log("[WARN] target directory is NOT writable ('" + targetDir + "'): " + FormatException(ex)
                    + " -- extraction will most likely fail. Launch Updater.exe elevated (ShellExecute verb 'runas'),"
                    + " or grant Modify permission on the install directory.");
            }
            finally
            {
                QuietDelete(probePath);
            }
        }

        private static string CurrentDirectorySafe()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir))
                {
                    return baseDir;
                }
            }
            catch
            {
                // ignore
            }

            try
            {
                return Environment.CurrentDirectory;
            }
            catch
            {
                return Path.GetTempPath();
            }
        }

        #endregion
    }
}
