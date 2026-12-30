using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using Serilog;

namespace WarpKnittingCAD.Service
{
    /// <summary>
    /// 自动更新客户端逻辑：后台下载更新包 -> SHA256/大小校验 -> 启动 Updater.exe 覆盖并重启。
    /// 所有对外方法均 try-catch 包裹，失败只记 Serilog Warning，绝不影响主业务。
    /// 免下载更新流程约定：下载 ZIP 到本地临时目录 -> 提示用户重启 -> Updater.exe 解压覆盖 -> 重启主程序。
    /// </summary>
    internal static class UpdateManager
    {
        // 更新包下载到的临时目录（用户级 AppData\Local，无需管理员权限）
        private static readonly string TempDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZKCAD_Updates");

        // 专用于下载的 HttpClient：5 分钟超时，避免大包下载被 CloudService 的 10s 超时打断
        private static readonly HttpClient _downloadClient = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(5)
        };

        // 下载/提示的互斥闸，避免重复触发（启动检查与心跳可能并发）
        private static int _busy = 0;

        /// <summary>
        /// 当前是否有更新已下载就绪。
        /// </summary>
        public static bool UpdateReady { get; private set; }

        private static string _pendingZipPath;
        private static string _pendingVersion;

        /// <summary>
        /// 后台下载更新包。在版本检查发现新版本后调用（非强制更新时为静默下载）。
        /// </summary>
        /// <param name="downloadUrl">更新包下载地址</param>
        /// <param name="version">新版本号</param>
        /// <param name="fileHash">更新包 SHA256（小写十六进制），为空则跳过校验</param>
        /// <param name="fileSize">更新包字节数，&lt;=0 则跳过校验</param>
        /// <param name="promptRestart">true（默认）：下载就绪后弹"是否立即重启更新"提示；false：强制更新场景，下载就绪后直接应用重启</param>
        public static async Task DownloadUpdateAsync(string downloadUrl, string version, string fileHash, long fileSize, bool promptRestart = true)
        {
            try
            {
                if (string.IsNullOrEmpty(downloadUrl))
                {
                    Log.Warning("[UpdateManager] Download skipped: empty downloadUrl");
                    return;
                }

                // 互斥：同一时间只允许一个下载/提示流程
                if (System.Threading.Interlocked.Exchange(ref _busy, 1) == 1)
                {
                    Log.Information("[UpdateManager] Download already in progress, skip");
                    return;
                }

                try
                {
                    // 1. 创建临时目录
                    Directory.CreateDirectory(TempDir);

                    string safeVersion = string.IsNullOrEmpty(version) ? "latest" : version;
                    string zipPath = Path.Combine(TempDir, $"ZKCAD-update-{safeVersion}.zip");

                    // 若同名包已存在（上次残留），先删除以保证下载到的是最新内容
                    try { if (File.Exists(zipPath)) File.Delete(zipPath); }
                    catch (Exception delEx) { Log.Warning(delEx, "[UpdateManager] Failed to delete stale zip {Path}", zipPath); }

                    // 2. 下载 ZIP 文件到 TempDir/ZKCAD-update-{version}.zip（流式写入，避免大包占内存）
                    Log.Information("[UpdateManager] Start downloading update {Version} from {Url}", safeVersion, downloadUrl);
                    using (var response = await _downloadClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                    {
                        response.EnsureSuccessStatusCode();

                        using (var remote = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (var local = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                        {
                            var buffer = new byte[81920];
                            long total = 0;
                            long contentLength = response.Content.Headers.ContentLength ?? -1;
                            int read;
                            while ((read = await remote.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                            {
                                await local.WriteAsync(buffer, 0, read).ConfigureAwait(false);
                                total += read;
                            }
                            Log.Information("[UpdateManager] Download completed: {Bytes} bytes (content-length {Len})", total, contentLength);
                        }
                    }

                    // 3. 校验 SHA256（如果 fileHash 非空）
                    if (!string.IsNullOrEmpty(fileHash))
                    {
                        string actual = ComputeFileSha256(zipPath);
                        if (!string.Equals(actual, fileHash.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            Log.Warning("[UpdateManager] SHA256 mismatch. expected={Expected} actual={Actual}, deleting {Path}", fileHash, actual, zipPath);
                            TryDelete(zipPath);
                            return;
                        }
                        Log.Information("[UpdateManager] SHA256 verified OK");
                    }

                    // 4. 校验文件大小（如果 fileSize > 0）
                    if (fileSize > 0)
                    {
                        long actualSize = new FileInfo(zipPath).Length;
                        if (actualSize != fileSize)
                        {
                            Log.Warning("[UpdateManager] File size mismatch. expected={Expected} actual={Actual}, deleting {Path}", fileSize, actualSize, zipPath);
                            TryDelete(zipPath);
                            return;
                        }
                        Log.Information("[UpdateManager] File size verified OK ({Size} bytes)", actualSize);
                    }

                    // 5. 设置 UpdateReady = true，保存 _pendingZipPath 和 _pendingVersion
                    _pendingZipPath = zipPath;
                    _pendingVersion = safeVersion;
                    UpdateReady = true;
                    Log.Information("[UpdateManager] Update ready: {Path}", zipPath);

                    // 6. 提示或直接应用
                    if (promptRestart)
                    {
                        // 非强制：在 UI 线程弹"新版本 {version} 已下载完成，是否立即重启更新？"
                        PromptRestartOnUiThread(safeVersion);
                    }
                    else
                    {
                        // 强制更新：下载就绪后直接应用（启动 Updater 并关闭当前程序）
                        var dispatcher = Application.Current?.Dispatcher;
                        if (dispatcher != null) dispatcher.Invoke(() => ApplyUpdate());
                        else ApplyUpdate();
                    }
                }
                finally
                {
                    System.Threading.Interlocked.Exchange(ref _busy, 0);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "[UpdateManager] DownloadUpdateAsync failed");
            }
        }

        /// <summary>
        /// 在 UI 线程弹出"是否立即重启更新"提示。Invoke 内再包一层 try-catch，失败只记日志。
        /// </summary>
        private static void PromptRestartOnUiThread(string version)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null)
            {
                // 无 UI 上下文（异常场景），下次启动 CheckPendingUpdate 会再次提示
                Log.Warning("[UpdateManager] No dispatcher to prompt restart for {Version}", version);
                return;
            }

            dispatcher.Invoke(() =>
            {
                try
                {
                    var result = MessageBox.Show(
                        $"新版本 {version} 已下载完成，是否立即重启更新？",
                        "更新就绪",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question,
                        MessageBoxResult.Yes);

                    if (result == MessageBoxResult.Yes)
                    {
                        ApplyUpdate();
                    }
                    // 选"稍后"：不做任何事，下次启动 CheckPendingUpdate 再次提示
                }
                catch (Exception dlgEx)
                {
                    Log.Warning(dlgEx, "[UpdateManager] PromptRestart failed");
                }
            });
        }

        /// <summary>
        /// 应用更新：把 Updater.exe 复制到 %TEMP% 并以管理员权限（UAC 提权，被拒则降级）启动副本，
        /// 由其解压覆盖安装目录后重启主程序，随后关闭当前程序。
        /// </summary>
        public static void ApplyUpdate()
        {
            try
            {
                if (string.IsNullOrEmpty(_pendingZipPath) || !File.Exists(_pendingZipPath))
                {
                    Log.Warning("[UpdateManager] ApplyUpdate skipped: no pending zip ({Path})", _pendingZipPath);
                    MessageBox.Show("更新包未就绪，请重新检查更新。", "更新失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // 1. 找到 Updater.exe 路径（与主程序同目录）
                string updaterPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Updater.exe");
                if (!File.Exists(updaterPath))
                {
                    Log.Warning("[UpdateManager] Updater.exe not found at {Path}", updaterPath);
                    MessageBox.Show("更新程序未找到，请手动更新。", "更新失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // 2. 构造命令行参数
                int currentPid = Process.GetCurrentProcess().Id;
                string targetDir = AppDomain.CurrentDomain.BaseDirectory;
                string mainExe = "ZKCAD.exe";
                try
                {
                    string full = Process.GetCurrentProcess().MainModule?.FileName;
                    if (!string.IsNullOrEmpty(full))
                        mainExe = Path.GetFileName(full);
                }
                catch (Exception ex)
                {
                    // 加壳/权限等场景可能取不到 MainModule，回退到默认名
                    Log.Warning(ex, "[UpdateManager] Failed to resolve main exe name, fallback to {Name}", mainExe);
                }

                string args = $"--pid {currentPid} --zip \"{_pendingZipPath}\" --target \"{targetDir}\" --exe \"{mainExe}\"";

                // 3. 先把 Updater.exe 复制到 %TEMP% 再启动副本：
                //    更新包 ZIP 中可能含有新版 Updater.exe，若直接从安装目录启动，
                //    解压覆盖时会撞上正在运行的自身文件导致失败。
                string tempUpdater = Path.Combine(Path.GetTempPath(), "ZKCAD_Updater.exe");
                try
                {
                    File.Copy(updaterPath, tempUpdater, true);
                }
                catch (Exception copyEx)
                {
                    // 复制失败（副本被占用/权限等）不阻断更新，退回用安装目录的 Updater.exe
                    Log.Warning(copyEx, "[UpdateManager] Failed to copy Updater.exe to {Temp}, fallback to {Path}", tempUpdater, updaterPath);
                    tempUpdater = updaterPath;
                }

                // 4. 启动 Updater：安装目录可能位于 Program Files，覆盖文件需要管理员权限，
                //    故 UseShellExecute=true + Verb="runas" 请求 UAC 提权
                //    （注意 UseShellExecute=true 时 CreateNoWindow 会被忽略，不能同时使用）。
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = tempUpdater,
                        Arguments = args,
                        UseShellExecute = true,
                        Verb = "runas"
                    });
                    Log.Information("[UpdateManager] Updater launched (elevated): {Exe} {Args}", tempUpdater, args);
                }
                catch (System.ComponentModel.Win32Exception uacEx)
                {
                    // 用户拒绝 UAC 提权：降级为不提权启动，由 Updater 自身在日志中报告权限不足
                    Log.Warning(uacEx, "[UpdateManager] Elevation rejected/failed, relaunch Updater without admin rights");
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = tempUpdater,
                        Arguments = args,
                        UseShellExecute = true,
                        Verb = ""
                    });
                    Log.Information("[UpdateManager] Updater launched (non-elevated): {Exe} {Args}", tempUpdater, args);
                }

                // 5. 关闭当前程序
                Application.Current?.Shutdown();
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "[UpdateManager] ApplyUpdate failed");
            }
        }

        /// <summary>
        /// 应用启动时检查是否有已下载但未安装的更新。
        /// 扫描 TempDir 下的 ZKCAD-update-*.zip：有则提示用户是否立即更新，
        /// 选"是"→ ApplyUpdate()；选"否"→ 删除旧 ZIP。
        /// </summary>
        public static void CheckPendingUpdate()
        {
            try
            {
                if (!Directory.Exists(TempDir)) return;

                string[] zips = Directory.GetFiles(TempDir, "ZKCAD-update-*.zip");
                if (zips == null || zips.Length == 0) return;

                // 取最新的一个作为待安装包
                string latestZip = null;
                DateTime latestTime = DateTime.MinValue;
                foreach (var z in zips)
                {
                    try
                    {
                        var t = File.GetLastWriteTime(z);
                        if (latestZip == null || t > latestTime)
                        {
                            latestTime = t;
                            latestZip = z;
                        }
                    }
                    catch { }
                }
                if (string.IsNullOrEmpty(latestZip)) return;

                // 从文件名 ZKCAD-update-{version}.zip 解析版本号
                string pendingVersion = "latest";
                try
                {
                    string name = Path.GetFileNameWithoutExtension(latestZip); // ZKCAD-update-{version}
                    const string prefix = "ZKCAD-update-";
                    if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        pendingVersion = name.Substring(prefix.Length);
                }
                catch { }

                _pendingZipPath = latestZip;
                _pendingVersion = pendingVersion;
                UpdateReady = true;

                Log.Information("[UpdateManager] Found pending update: {Path}", latestZip);

                var dispatcher = Application.Current?.Dispatcher;
                Action prompt = () =>
                {
                    try
                    {
                        var result = MessageBox.Show(
                            $"上次下载的更新（{pendingVersion}）尚未安装，是否立即更新？",
                            "发现待安装更新",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question,
                            MessageBoxResult.Yes);

                        if (result == MessageBoxResult.Yes)
                        {
                            ApplyUpdate();
                        }
                        else
                        {
                            // 用户选"否"：删除旧 ZIP
                            foreach (var z in zips) TryDelete(z);
                            UpdateReady = false;
                            _pendingZipPath = null;
                            Log.Information("[UpdateManager] Pending update discarded by user");
                        }
                    }
                    catch (Exception dlgEx)
                    {
                        Log.Warning(dlgEx, "[UpdateManager] CheckPendingUpdate prompt failed");
                    }
                };

                if (dispatcher != null) dispatcher.Invoke(prompt);
                else prompt();
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "[UpdateManager] CheckPendingUpdate failed");
            }
        }

        /// <summary>
        /// 计算文件的 SHA256（小写十六进制字符串）。
        /// </summary>
        private static string ComputeFileSha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920))
            {
                byte[] hash = sha.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        /// <summary>
        /// 静默删除文件，失败只记日志。
        /// </summary>
        private static void TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "[UpdateManager] Failed to delete {Path}", path);
            }
        }
    }
}
