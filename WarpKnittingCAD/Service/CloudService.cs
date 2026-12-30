using System;
using System.Net.Http;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Text.Json;
using Serilog;
using WarpKnittingCAD.Util;

namespace WarpKnittingCAD.Service
{
    /// <summary>
    /// 云端遥测与版本检查服务：startup/login/heartbeat/shutdown 事件上报 + 新版本检查。
    /// 所有网络请求均由 try-catch 包裹，失败只记 Serilog Warning，不影响业务。
    /// </summary>
    internal static class CloudService
    {
        // 版本号单一来源：由 AssemblyVersion("2.0.*") 派生，取「主.次.生成」三段。
        // 通配位（生成号）由构建系统按日期自动生成（距 2000-01-01 的天数），发版不必再手改这里；
        // 第四段「修订号」是构建时刻的秒数，没有比较意义，故不参与版本号。
        // 后台发布时 Version 栏要填与发布包同一次构建产生的三段号，可在启动日志
        // 「[CloudService] Version check ... current=」里直接读到，不必再去 exe 属性里翻。
        public static readonly string AppVersion = ResolveAppVersion();

        private static string ResolveAppVersion()
        {
            try
            {
                var v = typeof(CloudService).Assembly.GetName().Version;
                if (v != null && v.Major > 0)
                {
                    // 只写两段（如 "2.0"）时 Build 为 -1，补 0 以免拼出 "2.0.-1" 让 new Version 抛异常
                    var build = v.Build < 0 ? 0 : v.Build;
                    return v.Major + "." + v.Minor + "." + build;
                }
            }
            catch
            {
                // 反射取版本失败属极端情况，走下方兜底
            }
            // 兜底刻意给一个恒大的版本号：宁可这次不提示更新，也不能让服务端版本显得「比当前新」，
            // 否则会每次启动都下载同一个更新包（下载→重启→又判定有更新，死循环）。
            return "9999.0.0";
        }

        // 发布渠道标识：由编译期功能开关组合决定（四渠道分发）
        // ENABLE_TRPPLE_JAC 开 = J3（三贾卡），关 = J2（双贾卡）
        // ENABLE_SGW 开 = 渠道名追加 -SGW 后缀
        // 服务端按 Versions:{channel} 节返回对应渠道的更新包，实现多渠道分发
#if ENABLE_TRPPLE_JAC
#if ENABLE_SGW
        public const string Channel = "J3-SGW";
#else
        public const string Channel = "J3";
#endif
#else
#if ENABLE_SGW
        public const string Channel = "J2-SGW";
#else
        public const string Channel = "J2";
#endif
#endif

        private static readonly HttpClient _client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        private static DispatcherTimer _heartbeatTimer;

        // HMAC 密钥：不再硬编码在本文件里。
        // 旧写法是把一串 Base64 样子的文本直接写进代码，实测它原样躺在 exe 的 #US 字符串堆里，
        // 十六进制编辑器（甚至 Notepad++）就能读出来——“编码混淆”不等于加密，主程序未加壳时形同明文。
        // 现改从 config.data 取（对称密钥在 SLM 狗内，无狗者拿到的只是密文），与库里已有的
        // BaseDb / DecryptPassWord / ZkpZipPassword / PatternPassword 同属一处，口径一致。
        //
        // 刻意**不留任何内置回退常量**：一旦写上“读不到就用代码里的老密钥”，明文又会回到 exe，改动即被抵消。
        // 因此密钥缺失时就是不签名（见 ComputeSignature），上报照发——服务端也从不以签名做正版判定，
        // 它只把 SignatureValid 记为一个标记，正版判定看上报的 lockSn 是否登记在锁档案里。
        private static byte[] ResolveHmacKey()
        {
            try
            {
                // ConfigHelper.GetValue 内部是 _config[key]，config.data 缺失/解密失败时 _config 为 null 会抛 NRE；
                // 遥测绝不能因为读不到密钥而中断整条上报，故这里连异常一并吞成“无密钥”。
                //
                // 取钥顺序：先 HmacKey_<渠道名>（如 HmacKey_J2-SGW），没有再用公用的 HmacKey。
                // 渠道名就是上方那个编译期常量，所以一个 exe 只会认自己渠道那把，不需要任何运行开关。
                // 它买到的只有“运维粒度”：某渠道要换钥/作废时改那一把，其余渠道不受影响（服务端本已支持逗号分隔多把）。
                // 它**不带来防伪能力**，也不真隔离：四个渠道共用同一份 config.data，插狗就能把全部密钥一次解开；
                // 要做到真隔离必须每渠道单独产一份 config.data（发布成倍麻烦），所以这一档只到“分钥可轮换”为止。
                var v = ConfigHelper.GetValue("HmacKey_" + Channel);
                if (string.IsNullOrWhiteSpace(v)) v = ConfigHelper.GetValue("c");
                return string.IsNullOrWhiteSpace(v) ? null : Encoding.UTF8.GetBytes(v.Trim());
            }
            catch
            {
                return null;
            }
        }

        // 服务器地址硬编码兜底值：当 UiPreference.CloudServerUrl 缺失/空白时使用。
        // 编译期分派（2026-11 拍板）：Debug 构建连本机联调后台，Release 构建连生产服务器。
        // ENABLE_DEBUG 只在 csproj 的 Debug 配置里定义（:40 Debug|Any CPU、:98 Debug|x64），
        // Release|Any CPU（:52）与 Release|x64（:109）都没有，故发版包必走 #else 分支。
        // 字面量结尾刻意不带 '/'：下方 SyncServerUrlFromDefault() 只把 json 值 TrimEnd('/') 再去比对常量，
        // 常量若带斜杠会让那个比较永不成立，导致每次启动都白白覆写落盘一次（取用处 :388/:455 自带 TrimEnd，不受影响）。
#if ENABLE_DEBUG
        private const string DefaultBaseUrl = "http://localhost:5000"; // 本机联调
#else
        private const string DefaultBaseUrl = "http://220.154.132.113:18083"; // 生产（走 nginx 反代的对外端口；5000 未对公网开，实测 TCP 超时）
#endif

        // 历史出厂默认值（UiPreferenceData.CloudServerUrl 曾经的初始值），它本质是开发机的联调地址。
        // 存量机器上这个值已被偏好保存写盘固化在 UiPreference.json 里，光改模型默认值治不了它们：
        // 文件里既然有这个键，反序列化就不会回退到默认值。故在取值处把它识别为「未配置」，让存量机器自愈。
        // 真要在本机连调试后台，把地址写成 http://127.0.0.1:5000 即可（字面量与遗留默认值不同就不会被误判）。
        private const string LegacyLocalhostDefault = "http://localhost:5000";

        // 遥测连接失败的日志分级（按构建极性）：
        // Debug 联调构建要留痕——开发机就靠这条判断本地后台起没起、上报通不通，故 Log.Warning 记录；
        // Release 跑在用户机器上，遥测是尽力而为的后台行为，连不上不刷用户日志，此处有意不记。
        private static void LogTelemetryFail(Exception ex, string message)
        {
#if ENABLE_DEBUG
            Log.Warning(ex, message);
#else
            // 发版机不写这类连接失败，免得刷用户日志。
#endif
        }

        // 服务器地址：优先从 UiPreferenceStore 读取（CloudServerUrl），回退到硬编码默认值。
        // Load() 内部有进程缓存且永不返回 null，故每次取值都很廉价；
        // 与下方 TrimEnd('/') 的用法保持一致，统一去掉结尾斜杠。
        private static bool _legacyUrlIgnoredLogged;   // 「遗留地址被忽略」只记一条的闸门
        private static string BaseUrl
        {
            get
            {
                var url = UiPreferenceStore.Load()?.CloudServerUrl?.Trim().TrimEnd('/');
                if (string.IsNullOrWhiteSpace(url))
                    return DefaultBaseUrl;
                if (string.Equals(url, LegacyLocalhostDefault, StringComparison.OrdinalIgnoreCase))
                {
                    if (!_legacyUrlIgnoredLogged)
                    {
                        _legacyUrlIgnoredLogged = true;
                        //Log.Warning("[CloudService] UiPreference.CloudServerUrl 仍为遗留默认值 {Url}（联调地址），已忽略并改用生产地址 {Fallback}",
                        //    LegacyLocalhostDefault, DefaultBaseUrl);
                    }
                    return DefaultBaseUrl;
                }
                return url;
            }
        }

        /// <summary>
        /// 启动时把落盘的云端地址强制对齐到代码内嵌的 DefaultBaseUrl：
        /// 只要 UiPreference.json 里的 CloudServerUrl ≠ DefaultBaseUrl（空白、遗留 localhost、历史旧域名均在内），
        /// 就用 DefaultBaseUrl 覆写并落盘（Save 内部同步刷新进程内缓存，BaseUrl getter 立即读到新值）。
        /// 产品决策（2026-10，用户拍板「激进口径」）：云端地址不开放给用户配置，唯一真相源是编译进去的版本；
        /// 本机要连调试后台，改 DefaultBaseUrl 常量重编译，而非改 json。
        /// 一致时直接返回不碰盘；任何异常吞成 Warning，绝不影响启动路径。
        /// </summary>
        public static void SyncServerUrlFromDefault()
        {
            try
            {
                var pref = UiPreferenceStore.Load();
                if (pref == null) return;
                var current = pref.CloudServerUrl?.Trim().TrimEnd('/');
                if (string.Equals(current, DefaultBaseUrl, StringComparison.OrdinalIgnoreCase)) return;
                pref.CloudServerUrl = DefaultBaseUrl;
                UiPreferenceStore.Save(pref);
                //Log.Information("[CloudService] UiPreference.CloudServerUrl 已强制对齐：旧值 {Old} → 代码默认 {New}",
                //    string.IsNullOrWhiteSpace(current) ? "(未配置)" : current, DefaultBaseUrl);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "ServerUrl 失败（不影响启动）");
            }
        }

        /// <summary>
        /// 硬件锁序列号挂点。
        /// 实测 SlmProcess（位于 WarpKnittingCAD 命名空间）并未暴露静态锁序列号成员，
        /// lock_sn 只是其回调 Handle_service_msg 内的局部变量；
        /// 锁插入回调（SS_MSG_LOCK_AVAILABLE）解析出序列号后可赋值到这里，未赋值时上报空串。
        /// </summary>
        internal static string LockSn { get; set; } = string.Empty;

        /// <summary>
        /// 启动时调用：上报 startup 事件 + 检查新版本。
        /// 在 App.OnStartup 中以 fire-and-forget 方式调用，与是否登录无关；
        /// 此时主窗体可能刚创建、用户尚未登录，userId/loginName 取空值属预期。
        /// </summary>
        public static async Task OnAppStartupAsync()
        {
            // 检查上次已下载但未安装的更新（用户可能上次选了"稍后"）
            try
            {
                UpdateManager.CheckPendingUpdate();
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "CheckPendingUpdate failed");
            }

            try
            {
                await ReportEventAsync("startup");
            }
            catch (Exception ex)
            {
                LogTelemetryFail(ex, "Startup report failed");
            }

            try
            {
                var versionInfo = await CheckVersionAsync();
#if ENABLE_DEBUG
                Log.Information("[CloudService] Version check channel={Channel} current={Current} latest={Latest}",
                    Channel, AppVersion, versionInfo?.LatestVersion ?? "(null)");
#endif
                if (versionInfo != null && !string.IsNullOrEmpty(versionInfo.LatestVersion))
                {
                    var current = new Version(AppVersion);
                    var latest = new Version(versionInfo.LatestVersion);
                    if (latest > current)
                    {
                        if (versionInfo.IsForceUpdate)
                        {
                            // 强制更新：UI 线程弹旧式 MessageBox（仅"确定"，不提供"稍后"），
                            // 点确定后后台下载，下载就绪直接重启安装。
                            System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                            {
                                try
                                {
                                    ShowForceUpdateNotice(versionInfo);
                                }
                                catch (Exception dlgEx)
                                {
                                    Log.Warning(dlgEx, "ShowForceUpdateNotice failed");
                                }
                            });

                            if (!string.IsNullOrEmpty(versionInfo.DownloadUrl))
                            {
                                await UpdateManager.DownloadUpdateAsync(
                                    versionInfo.DownloadUrl,
                                    versionInfo.LatestVersion,
                                    versionInfo.FileHash,
                                    versionInfo.FileSize,
                                    promptRestart: false);
                            }
                            else
                            {
                                Log.Warning("Force update but DownloadUrl is empty");
                            }
                        }
                        else
                        {
                            // 非强制更新：后台静默下载，下载完成后由 UpdateManager 内部弹"是否立即重启更新"提示。
                            if (!string.IsNullOrEmpty(versionInfo.DownloadUrl))
                            {
                                await UpdateManager.DownloadUpdateAsync(
                                    versionInfo.DownloadUrl,
                                    versionInfo.LatestVersion,
                                    versionInfo.FileHash,
                                    versionInfo.FileSize);
                            }
                            else
                            {
                                Log.Warning("New version {V} found but DownloadUrl is empty", versionInfo.LatestVersion);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogTelemetryFail(ex, "Version check failed");
            }
        }

        /// <summary>
        /// 登录成功后调用：补发 login 事件（带完整用户信息）。
        /// startup 事件在 App.OnStartup 发出时用户尚未登录（userId=0、loginName 空），
        /// 本事件用于把真实登录身份补上；fire-and-forget，不阻断登录流程。
        /// </summary>
        public static void ReportLogin()
        {
            // 注：ReportEventAsync 自身并没有全包 try-catch（只有取用户信息那一小段包了），
            // 现有调用方 OnAppStartupAsync / 心跳 Tick 都是在外层包的。
            // 故这里用 ContinueWith(OnlyOnFaulted) 观察并记录异常：既保持 fire-and-forget 不阻断登录，
            // 又避免未观察的 Task 异常（.NET Framework 下会成为 UnobservedTaskException）。
            _ = ReportEventAsync("login").ContinueWith(
                t => LogTelemetryFail(t.Exception, "Login report failed"),
                System.Threading.CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }

        /// <summary>
        /// 锁拔插事件即时上报（fire-and-forget，不阻断回调流程）。
        /// eventType 为 "lock-insert" 或 "lock-remove"。
        /// </summary>
        public static void ReportLockEvent(string eventType)
        {
            _ = ReportEventAsync(eventType).ContinueWith(
                t => Log.Warning(t.Exception, "LockEvent({Evt}) report failed", eventType),
                System.Threading.CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }

        /// <summary>
        /// 启动心跳定时器，每5分钟上报一次。
        /// </summary>
        public static void StartHeartbeat()
        {
            if (_heartbeatTimer != null) return;

            _heartbeatTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(5)
            };
            _heartbeatTimer.Tick += async (s, e) =>
            {
                try
                {
                    await ReportEventAsync("heartbeat");
                }
                catch (Exception ex)
                {
                    LogTelemetryFail(ex, "Heart failed");
                }
            };
            _heartbeatTimer.Start();
#if ENABLE_DEBUG
            Log.Information("[CloudService] Heartbeat timer started (interval: 5 min)");
#endif
        }

        /// <summary>
        /// 退出时调用：停止心跳 + 上报 shutdown 事件。
        /// 保留 async 形态供还有消息循环的场景使用；进程退出路径请改用 ReportShutdownBlocking。
        /// </summary>
        public static async Task OnAppShutdownAsync()
        {
            try
            {
                _heartbeatTimer?.Stop();
                _heartbeatTimer = null;
                await ReportEventAsync("shutdown");
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Shutdown failed");
            }
        }

        /// <summary>
        /// App.OnExit 专用：停心跳，把 shutdown 上报丢到线程池并限时同步等待。
        /// 为什么不能直接 await OnAppShutdownAsync().GetAwaiter().GetResult()：OnExit 跑在 UI 线程，
        /// ReportEventAsync 里 await PostAsync 的续体要回到 DispatcherSynchronizationContext，
        /// 而此刻 UI 线程正被自己阻塞、消息循环已在收尾，续体永远排不上 → 退出点死锁（进程挂住不消失）。
        /// Task.Run 内部 SynchronizationContext 为空，续体只在线程池上跑，外层 Wait 才安全。
        /// 限时等待是必须的：不等待则进程一退、在飞的请求直接丢；等太久则在后台无响应时拖住退出。
        /// </summary>
        public static void ReportShutdownBlocking(int timeoutMs = 3000)
        {
            // DispatcherTimer 只能由创建它的 UI 线程操作，而本方法正是在 OnExit（UI 线程）上调用，直接 Stop 合规。
            _heartbeatTimer?.Stop();
            _heartbeatTimer = null;

            try
            {
                var task = Task.Run(() => ReportEventAsync("shutdown"));
                if (!task.Wait(TimeSpan.FromMilliseconds(timeoutMs)))
                    Log.Warning("Shutdown timed out after {Ms} ms, giving up", timeoutMs);
                else if (task.IsFaulted)
                    Log.Warning(task.Exception, "Shutdown failed");
                else
                    Log.Debug("shutdown successfully");
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Shutdown failed");
            }
        }

        /// <summary>
        /// 检查最新版本（按当前编译渠道取对应的更新包信息）。
        /// channel 为编译时常量，服务端在缺失该渠道配置时会回退到 DefaultChannel / LatestVersion。
        /// </summary>
        public static async Task<VersionCheckResponse> CheckVersionAsync()
        {
            string url = $"{BaseUrl.TrimEnd('/')}/api/version/latest?channel={Uri.EscapeDataString(Channel)}";
            var response = await _client.GetAsync(url);
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<VersionCheckResponse>(json);
        }

        /// <summary>
        /// 通用遥测上报方法。
        /// 用户信息允许缺失：未登录（启动时上报）或主窗体尚未创建时，
        /// userId=0、loginName="" 属正常取值，不影响上报。
        /// </summary>
        private static async Task ReportEventAsync(string eventType)
        {
            // 获取当前用户信息（可能为空，如未登录时的 startup）
            int userId = 0;
            string loginName = "";
            try
            {
                var mainWin = FindMainWindow();
                if (mainWin?.LoggingUser != null)
                {
                    // User.Id 为雪花ID(long)，而遥测契约 UserId 为 int：仅取低 32 位作辅助标识，登录名为主标识
                    userId = unchecked((int)mainWin.LoggingUser.Id);
                    loginName = mainWin.LoggingUser.LoginName ?? "";
                }
            }
            catch { }

            if (userId != 0 || !string.IsNullOrEmpty(loginName))
            {
                _lastUserId = userId;
                _lastLoginName = loginName;
            }
            else
            {
                // 取不到主窗体的两种情形：startup（此时尚未登录，缓存也还是空，无副作用）与
                // shutdown（主窗体已 Close、已从 Application.Current.Windows 摘除）。
                // 后者必须沿用本进程最后一次已知身份，否则后台只看到一条"不知是谁退出了"的记录。
                userId = _lastUserId;
                loginName = _lastLoginName;
            }

            string lockSn = LockSn ?? "";
            string timestamp = DateTimeOffset.Now.ToString("o");

            string signature = ComputeSignature($"{lockSn}{userId}{eventType}{timestamp}");

            var request = new TelemetryRequest
            {
                ClientVersion = AppVersion,
                Channel = Channel,
                LockSn = lockSn,
                UserId = userId,
                LoginName = loginName,
                MachineHash = DeviceFingerprint.GetMachineHash(),
                // 明文硬件序列号（CPU ID + 主板 SN）：进程级静态缓存，每次上报只是读缓存值
                CpuId = DeviceFingerprint.GetCpuId(),
                BoardSerial = DeviceFingerprint.GetBoardSerial(),
                EventType = eventType,
                ClientTimestamp = timestamp,
                Signature = signature
            };

            string json = JsonSerializer.Serialize(request);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            string url = $"{BaseUrl.TrimEnd('/')}/api/telemetry/{eventType}";
            var response = await _client.PostAsync(url, content);
            response.EnsureSuccessStatusCode();

#if ENABLE_DEBUG
            Log.Debug("[CloudService] {EventType} reported successfully", eventType);
#endif
        }

        private static bool _hmacKeyMissingLogged;   // “未配密钥”只记一条 Warning 的闸门

        // 本进程内最后一次取到的登录身份，供主窗体已销毁时（shutdown）回退，见 ReportEventAsync。
        private static int _lastUserId;
        private static string _lastLoginName = string.Empty;

        /// <summary>
        /// HMAC-SHA256 签名。密钥来自 config.data（见 ResolveHmacKey）。
        /// 取不到密钥时返回空串（该条记录在后台显示为未签名），不抛异常、不影响上报本身。
        /// </summary>
        private static string ComputeSignature(string payload)
        {
            var key = ResolveHmacKey();
            if (key == null)
            {
                // 只记一次：config.data 里没有 HmacKey 属部署问题，每条上报都刷同一条 Warning 只会埋掉别的日志
                if (!_hmacKeyMissingLogged)
                {
                    _hmacKeyMissingLogged = true;
#if ENABLE_DEBUG
                    Log.Warning("[CloudService] config.data 未提供 HmacKey（也不存在 HmacKey_" + Channel + "），遥测将以未签名方式上报（服务端不影响入库与正版判定）");
#endif
                }
                return string.Empty;
            }
            using (var hmac = new HMACSHA256(key))
            {
                byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        /// <summary>
        /// 取主窗体。不用 Application.Current.MainWindow，以免被登录窗占用
        /// （与 MainWindowModel.FindMainWindow / FileLoadProgress.FindMainWindow 同口径）。
        /// </summary>
        private static MainWindow FindMainWindow()
        {
            if (System.Windows.Application.Current == null) return null;

            foreach (System.Windows.Window win in System.Windows.Application.Current.Windows)
            {
                if (win is MainWindow mainWin)
                    return mainWin;
            }
            return null;
        }

        /// <summary>
        /// 强制更新告知框：仅提供"确定"，不提供"稍后"。
        /// 用户点确定后返回，由调用方后台下载并强制重启安装。
        /// </summary>
        private static void ShowForceUpdateNotice(VersionCheckResponse info)
        {
            string message = $"发现新版本 {info.LatestVersion}，当前版本必须更新。\n\n{info.ReleaseNotes}\n\n发布日期：{info.PublishDate}\n\n点击“确定”后将自动下载并重启完成更新。";

            System.Windows.MessageBox.Show(
                message,
                "必须更新",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Information);
        }
    }
}
