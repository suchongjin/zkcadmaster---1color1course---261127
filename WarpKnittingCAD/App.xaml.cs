using ControlzEx.Theming;
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace WarpKnittingCAD
{
    /// <summary>
    /// App.xaml 的交互逻辑
    /// </summary>
    public partial class App : Application
    {
        public static string PendingOpenFile = null;   //双击 .zkp 关联启动时传入的待打开文件路径

        //崩溃日志固定写到 exe 目录（绝对路径）：双击启动时 CWD 常为 System32，相对路径写不进去会丢失真异常
        public static readonly string CrashLogPath =
            System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash_log.txt");

        protected override void OnStartup(StartupEventArgs e)
        {
            ThemeManager.Current.ThemeSyncMode = ThemeSyncMode.SyncAll;
            ThemeManager.Current.SyncTheme();
            // 添加全局异常处理
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            //this.DispatcherUnhandledException += App_DispatcherUnhandledException;

            // DPI 感知统一由 Properties\app.manifest 声明（PerMonitorV2）。
            // 注意：不要再在此处用 P/Invoke 设置 DPI —— OnStartup 时 MainWindow 尚为 null，
            // 且进程 DPI 感知必须在任何窗口创建前、由清单确定，运行期调用无效。

            // 按上次保存的语言偏好切换。必须在 base.OnStartup 之前：它会依 StartupUri 创建 MainWindow，
            // 而主窗口构造期间就大量 FindResource 取文案，晚切会先闪一遍中文、且已取到的文案停在旧语言。
            ApplySavedLanguage();

            // Init 从构造函数移到此（base.OnStartup 之前）：狗登录模态框不再在构造函数里弹、不再重入启动流程；
            // 且仍在 MainWindow 构造之前，GlobalData/config 依赖不受影响。
            ProgramInitHelper.Init();
            base.OnStartup(e);
            //UI线程未捕获异常处理事件（UI主线程）
            this.DispatcherUnhandledException += App_DispatcherUnhandledException;

            // 双击 .zkp 关联启动：记录命令行传入的文件，待主窗口首帧渲染后打开
            if (e.Args != null && e.Args.Length > 0 && System.IO.File.Exists(e.Args[0]))
                PendingOpenFile = e.Args[0];

            // 每次启动自愈式注册 .zkp 文件关联（写 HKCU，免管理员；exe 移动/重装后自动纠正）
            RegisterZkpAssociation();

            // 每次启动清理 exe 当前目录下的 app.publish（ClickOnce 发布产物，随版本迭代堆积且无用）。
            // 放在注册之后、云端上报之前：纯本地 IO，绝不阻断启动。
            DeleteAppPublishFolder();

            // 云端通讯：无论是否登录都启动上报和心跳
            // 放在 OnStartup（而非 MainWindow.Loaded 登录成功分支），确保未登录/登录失败也会上报 startup。
            // fire-and-forget：不 await 也不 async void，避免阻塞启动或把网络异常升格为 UI 异常；
            // OnAppStartupAsync 内部已 try-catch 全部网络与弹框异常，这里再兜一层，启动路径绝不能再抛。
            // 此刻用户尚未登录，userId=0、loginName="" 属预期；Dispatcher 已可用，版本更新弹框能正常工作。
            try
            {
                //先把 UiPreference.json 里的 CloudServerUrl 同步到硬编码 DefaultBaseUrl，
                //再启动云端上报/心跳/版本检查——保证老 json 里粘着的旧域名不会拖累本次连接。
                Service.CloudService.SyncServerUrlFromDefault();
                _ = Service.CloudService.OnAppStartupAsync();
                Service.CloudService.StartHeartbeat();
            }
            catch (Exception ex)
            {
                System.IO.File.AppendAllText(CrashLogPath, $"CloudService startup failed: {ex}\n");
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // 云端通讯：退出上报。同步等待最多3秒，确保 shutdown 事件能发出去。
            // OnAppShutdownAsync 内部已吞全部网络异常，这里再兜一层：退出路径绝不能再抛。
            // 注意 Environment.Exit（如 /register 模式）不走本钩子，但那条路径从未启动云服务，不上报也合理。
            try
            {
                Service.CloudService.OnAppShutdownAsync().Wait(TimeSpan.FromSeconds(3));
            }
            catch (Exception ex)
            {
                System.IO.File.AppendAllText(CrashLogPath, $"CloudService.OnAppShutdownAsync failed: {ex}\n");
            }

            base.OnExit(e);
        }

        // P/Invoke 声明（DPI 感知已改由 app.manifest 声明，以下保留供需要时手动启用）
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        /// <summary>
        /// 应用上次保存的界面语言。已是出厂语言时直接跳过，避免启动即重建一遍资源字典。
        /// 失败不影响启动（退回默认中文）。
        /// </summary>
        private static void ApplySavedLanguage()
        {
            try
            {
                string culture = WarpKnittingCAD.Util.UiPreferenceStore.Load().LanguageCulture;
                if (string.IsNullOrEmpty(culture)) return;
                if (string.Equals(culture, TotalSetting.DefaultCulture, StringComparison.OrdinalIgnoreCase)) return;

                TotalSetting.SwitchLanguage(culture);
            }
            catch (Exception ex)
            {
                System.IO.File.AppendAllText(CrashLogPath, $"ApplySavedLanguage failed: {ex}\n");
            }
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            // 记录错误到文件或弹窗提示
            System.IO.File.AppendAllText(CrashLogPath,
                $"App Crash - UnhandledException: {e.ExceptionObject}\n");
            // 注意：在 AppDomain 关闭时，UI 操作可能不可靠
        }

        private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                // 记录错误到文件或弹窗提示
                System.IO.File.AppendAllText(CrashLogPath, $"App Crash - DispatcherUnhandledException: {e.Exception}\n");
                // 阻止默认的未处理异常行为（即崩溃）
                e.Handled = true;
                // 你可以选择在这里显示一个错误窗口，或者直接退出
                MessageBox.Show($"应用程序遇到致命错误: {e.Exception.Message}\n详情请查看 crash_log.txt", 
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                Application.Current.Shutdown();
                //MessageBox.Show(e.Exception.Message, (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                e.Handled = true;
            }
        }

        public App()
        {
            // 崩溃钩子必须在一切初始化之前挂上：ProgramInitHelper.Init 一旦抛异常，
            // OnStartup 还来不及执行，不提前注册就什么日志都留不下。
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

            // 独立注册开关：`ZKCAD.exe /register` 仅写 .zkp 关联后立即退出。
            // 放在构造最前面，跳过 SLM 硬件锁 / 数据库 / 界面初始化，供安装器与手动排错使用。
            string[] startupArgs = Environment.GetCommandLineArgs();
            for (int i = 1; i < startupArgs.Length; i++)
            {
                if (string.Equals(startupArgs[i], "/register", StringComparison.OrdinalIgnoreCase))
                {
                    RegisterZkpAssociation();
                    Environment.Exit(0);
                    return;
                }
            }

            // LightTheme.xaml 的常驻合并已改由 App.xaml 的 MergedDictionaries 声明式完成。
            // 不能放在此处：构造函数跑完后 App.InitializeComponent() 会用 App.xaml 里的
            // <Application.Resources> 整体替换 Resources，这里 Add 进去的字典会被覆盖丢失，
            // 导致 transGray / rulerLine 取空（表现为贾卡预览栏棋盘格全白、标尺无刻度线）。

            // 【修启动重入】ProgramInitHelper.Init() 原在构造函数里跑：它触发的 ConfigHelper 静态构造
            // 会执行加密狗 SlmProcess.Login，接近到期时弹「有效期还有10天」模态框，在构造函数期间泵消息
            // 重入 WPF 启动流程，导致 Application 的 StartupUri 建窗被跳过（实测 MainWindow 堆上 0 实例、
            // 主窗不出）。改到 OnStartup 里、base.OnStartup 之前执行：狗框不再于构造函数弹，主窗正常创建。
        }

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        // 自愈式注册：.zkp → ZKCAD.exe "%1"。用运行时真实 exe 路径写 HKCU（免管理员），
        // 每次启动都比对，dev 目录变化或重装换路径都能自动纠正。
        // 关键：SHCNE_ASSOCCHANGED 会让资源管理器重建图标缓存、把桌面所有图标刷一遍，
        // 代价很大。因此只有在 exe 路径 / 默认图标等关键值确实发生变化时才写并通知，
        // 正常重复启动（值未变）不触发刷新；首次安装或路径变更时仍能正确刷新。
        private static void RegisterZkpAssociation()
        {
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                string exeDir = System.IO.Path.GetDirectoryName(exe);
                var root = Microsoft.Win32.Registry.CurrentUser;

                bool changed = false;

                // 读取 key 下指定 value 的当前字符串值（不存在返回 null）
                Func<Microsoft.Win32.RegistryKey, string, string> currentValue = (key, name) =>
                {
                    if (key == null) return null;
                    var v = key.GetValue(name);
                    return v as string;
                };

                // 仅当值与期望不符时才写入，并把 changed 置 true
                Action<Microsoft.Win32.RegistryKey, string, string> setIfChanged = (key, name, want) =>
                {
                    if (key == null) return;
                    if (currentValue(key, name) != want)
                    {
                        key.SetValue(name, want);
                        changed = true;
                    }
                };

                using (var ext = root.CreateSubKey(@"Software\Classes\.zkp"))
                    setIfChanged(ext, "", "ZKCAD.zkp");

                using (var prog = root.CreateSubKey(@"Software\Classes\ZKCAD.zkp"))
                {
                    setIfChanged(prog, "", "ZKCAD 工程文件");
                    setIfChanged(prog, "FriendlyTypeName", "ZKCAD 工程文件");
                    using (var ico = prog.CreateSubKey("DefaultIcon"))
                        setIfChanged(ico, "", $"\"{exe}\",0");            //exe 内嵌图标(logo.ico)
                    using (var shell = prog.CreateSubKey("shell"))
                    {
                        setIfChanged(shell, "", "open");                  //显式默认动词，避免个别 Win11 环境无 verb 不响应双击
                        using (var open = shell.CreateSubKey("open"))
                        {
                            setIfChanged(open, "FriendlyAppName", "ZKCAD");
                            using (var cmd = open.CreateSubKey("command"))
                                setIfChanged(cmd, "", $"\"{exe}\" \"%1\""); //关键：exe + 文件全路径，带引号兼容空格
                        }
                    }
                }

                // 让 .zkp 进入“打开方式”候选列表（Win10/11 需要），用户首次也可在此选 ZKCAD
                using (var ow = root.CreateSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.zkp\OpenWithProgids"))
                    setIfChanged(ow, "ZKCAD.zkp", string.Empty);

                // App Paths：按 exe 名定位，改善部分启动场景
                using (var ap = root.CreateSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\App Paths\ZKCAD.exe"))
                {
                    setIfChanged(ap, "", exe);
                    setIfChanged(ap, "Path", exeDir);
                }

                // 仅当真有关联值发生变化时才通知资源管理器刷新，避免每次启动都重刷桌面图标
                if (changed)
                    SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED
            }
            catch (Exception ex)
            {
                System.IO.File.AppendAllText(CrashLogPath, $"RegisterZkpAssociation: {ex}\n");
            }
        }

        /// <summary>
        /// 删除 zkcad.exe 当前目录下的 app.publish 文件夹（连同其中所有文件一并递归删除）。
        /// 不存在时静默跳过；只读/占用/权限等任何异常都吞掉并写 crash_log，绝不影响启动。
        /// </summary>
        private static void DeleteAppPublishFolder()
        {
            try
            {
                string target = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.publish");
                if (System.IO.Directory.Exists(target))
                    System.IO.Directory.Delete(target, true);   // true = 递归删除子目录与文件
            }
            catch (Exception ex)
            {
                System.IO.File.AppendAllText(CrashLogPath, $"DeleteAppPublishFolder: {ex}\n");
            }
        }
    }
}
