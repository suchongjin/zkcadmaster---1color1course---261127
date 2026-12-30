using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WarpKnittingCAD.Util
{
    /// <summary>
    /// UI 偏好数据模型，字段一一对应 UiPreference.json。
    /// 属性默认值即“出厂默认”，与 Properties/Settings.Designer.cs 的 DefaultSettingValue 保持一致，
    /// 当文件缺失或解析失败时兜底使用。
    /// </summary>
    public class UiPreferenceData
    {
        public string ProjectPath { get; set; } = "";
        public bool ShowGrid { get; set; } = true;
        public bool ShowRuler { get; set; } = false;
        /// <summary>记住的登录账号。非机密（切号比较逻辑依赖其明文值），故明文存放。</summary>
        public string LoginAccount { get; set; } = "";
        /// <summary>
        /// 记住的登录密码，存的是 CredentialStore 产出的密文（"dpapi:" + base64）。
        /// 本类只负责搬运字符串，绝不解密；加解密职责全部留在 CredentialStore。
        /// </summary>
        public string PasswordCipher { get; set; } = "";
        /// <summary>
        /// 界面语言（culture 名，仅 "zh-CN" / "en-US"）。默认中文，与 App.xaml 启动时硬合并的
        /// Chinese.xaml 保持一致；此前切语言只改运行期字典、从未落盘，所以重启必回中文。
        /// </summary>
        public string LanguageCulture { get; set; } = "zh-CN";
        /// <summary>
        /// 色块栏前景色(F 块当前绘图色)，存 WPF 颜色文本 "#AARRGGBB"。
        /// 默认空串 = 用户从没设过，启动时不覆盖 XAML 出厂灰(#FF808080)。
        /// </summary>
        public string ForeColor { get; set; } = "";
        /// <summary>色块栏背景色(B 块，擦除/扩展填充用的底色)，格式同 ForeColor。</summary>
        public string BackColor { get; set; } = "";
        /// <summary>
        /// 云端服务器地址（CloudService 遥测上报与版本检查的 BaseUrl）。
        /// 默认空串 = 未配置，由 CloudService.DefaultBaseUrl（生产地址）兜底。
        /// 这里曾把出厂默认写成联调地址 http://localhost:5000，而 Save 是「整体序列化落盘」：
        /// 任何一次偏好保存都会把这个联调地址永久写进每台机器的 UiPreference.json，
        /// 于是新装机器第一次上报必然打向 127.0.0.1:5000 被拒。出厂默认必须是「未配置」而非某个具体地址。
        /// 本机要连调试后台，请把该值写成 http://127.0.0.1:5000（见 CloudService.LegacyLocalhostDefault 的说明）。
        /// </summary>
        public string CloudServerUrl { get; set; } = "";

        /// <summary>
        /// 主画布光标处“色号实时提示”开关（视图菜单里的“色号提示”项）。默认开。
        /// 老用户的 UiPreference.json 里没有这个键，而 ReadFromFile 走整体反序列化，
        /// 缺失属性就保留字段初始值，因此无需补写迁移。本键在旧 Properties.Settings
        /// 里根本没有来源，故不进 KnownSettingNames（那份清单只管旧 user.config 的字段搬运）。
        /// </summary>
        public bool ShowColorTip { get; set; } = true;

        /// <summary>
        /// 左侧“贾卡分块”停靠面板显隐（视图菜单 JacBlockCheckBox）。默认显示，与 XAML 出厂勾选态一致。
        /// 与 ShowColorTip 同机制：旧 json 缺键时整体反序列化保留字段初始值，无需迁移；
        /// 全仓不 Deserialize customlayout.xml，布局不跨会话，面板显隐只由这组偏好回显决定。
        /// </summary>
        public bool ShowJacquardPanel { get; set; } = true;

        /// <summary>右侧“文件栏”停靠面板显隐（视图菜单 FileBarMenu）。口径同上条。</summary>
        public bool ShowFileManager { get; set; } = true;

        /// <summary>“中转站”横条显隐（视图菜单 TransferStationMenu，唯一入口——横条自身只有 +/⟳/🗑 三个数据按钮）。口径同上条。</summary>
        public bool ShowTransferStation { get; set; } = true;

        /// <summary>
        /// 直线参数浮层上次拖到的位置（相对宿主 Grid 的 Margin.Left/Top，DIP）。
        /// null = 从未拖过，首次右击弹在 XAML 默认的左上角；用可空类型而非 NaN：
        /// 默认序列化器（System.Text.Json，未开 AllowNamedFloatingPointLiterals）遇 NaN/Infinity 会直接抛，
        /// 把一个 NaN 写进偏好文件会让之后每次 Load 都失败并静默回退默认值。
        /// </summary>
        public double? LinePanelLeft { get; set; }
        public double? LinePanelTop { get; set; }

        /// <summary>
        /// 「打开」文件对话框上次真正用过的文件类型栏位（对应 OpenFileDialog.FilterIndex，**1 基**，0 是非法值）。
        /// 默认 1 = 列表第一栏「ZKP 文件(*.zkp)」，与从不写 FilterIndex 时的系统默认完全一致；
        /// 老用户的 json 里没有这个键，整体反序列化会保留该初始值，所以记忆功能上线前的表现逐字不变。
        /// </summary>
        public int OpenFileFilterIndex { get; set; } = 1;

        /// <summary>
        /// 「打开」文件对话框上次真正打开文件时所在的目录。空串 = 从未记录，此时对话框仍按工程文件夹定位，
        /// 与引入本键之前的表现逐字一致（老 json 缺键时整体反序列化保留该初始值）。
        /// 之所以要单独记：只有打开 .zkp 才会把工程文件夹切到文件所在目录（LoadSpecialFileCore 里 SetProjectFolder），
        /// .kmo/.szc 等工艺文件不改工程文件夹，于是每次打开都退回工程目录，用户得重新导航过去。
        /// 这里存的是原始绝对路径，不做相对化——它只用于给对话框定起点，不进任何工程文件。
        /// </summary>
        public string OpenFileLastDirectory { get; set; } = "";

        /// <summary>
        /// 「贾卡仿真设置」里各把 JB 的线圈/V点 F/B 勾选状态，应用级持久化（与「中转站」开关 ShowTransferStation 同存 UiPreference.json）。
        /// 这些是查看仿真效果的显示层开关，不进任何工程文件；按用户上次「确定」的显式选择记忆，跨重启保留。
        /// JacSimCheckedSaved=false（出厂默认）表示用户从未点过「确定」存过，此时对话框仍走构造函数的默认逻辑
        /// （含提点工艺自动勾 V点F），不用这些默认 false 覆盖——避免首次运行把提点默认勾冲掉。
        /// </summary>
        public bool JacSimCheckedSaved { get; set; } = false;
        public bool JacSim1LoopF { get; set; } = false;
        public bool JacSim1LoopB { get; set; } = false;
        public bool JacSim1VPointF { get; set; } = false;
        public bool JacSim1VPointB { get; set; } = false;
        public bool JacSim2LoopF { get; set; } = false;
        public bool JacSim2LoopB { get; set; } = false;
        public bool JacSim2VPointF { get; set; } = false;
        public bool JacSim2VPointB { get; set; } = false;
        public bool JacSim3LoopF { get; set; } = false;
        public bool JacSim3LoopB { get; set; } = false;
        public bool JacSim3VPointF { get; set; } = false;
        public bool JacSim3VPointB { get; set; } = false;
        // 子贾卡工位勾选持久化（三把贾卡 × 线圈/V点 × X.1/X.2/X.3 共 18 项）
        public bool JacSim11L { get; set; } = true;
        public bool JacSim12L { get; set; } = true;
        public bool JacSim13L { get; set; } = true;
        public bool JacSim11V { get; set; } = false;
        public bool JacSim12V { get; set; } = false;
        public bool JacSim13V { get; set; } = false;
        public bool JacSim21L { get; set; } = false;
        public bool JacSim22L { get; set; } = false;
        public bool JacSim23L { get; set; } = false;
        public bool JacSim21V { get; set; } = false;
        public bool JacSim22V { get; set; } = false;
        public bool JacSim23V { get; set; } = false;
        public bool JacSim31L { get; set; } = false;
        public bool JacSim32L { get; set; } = false;
        public bool JacSim33L { get; set; } = false;
        public bool JacSim31V { get; set; } = false;
        public bool JacSim32V { get; set; } = false;
        public bool JacSim33V { get; set; } = false;
    }

    /// <summary>
    /// UI 偏好（工程目录、主题、网格、标尺、记住的登录凭据）的统一读写入口。
    /// 背景：这些偏好原先走 Properties.Settings.Default（User scope），其落盘路径为
    ///   %LOCALAPPDATA%\{公司名}\{exe名}_Url_{路径哈希}\{AssemblyVersion}\user.config
    /// 而当时 AssemblyVersion 配的是 "1.2.*"（现为 "2.0.*"，通配机制未变：每次编译自动取日期时间生成 build/revision），
    /// 导致每重新编译一次就去一个新的版本目录读配置，等效于“全部设置被清空”
    /// （表现：每次编译后都要重选项目文件夹，网格/标尺/主题开关也一起复原）。
    /// 设计目标：
    /// 1) 持久层固定为 %AppData%\WarpKnittingCAD\UiPreference.json，与版本号、输出目录彻底解耦。
    /// 2) 首次运行自动从历史 user.config 捞回旧值（取最近一次写入且含有效值的文件），用户无需重选。
    /// 3) 文件缺失/解析失败时按属性默认值兜底；进程内缓存一份，避免反复 IO。
    /// </summary>
    public static class UiPreferenceStore
    {
        private const string FileName = "UiPreference.json";
        private const string AppFolderName = "WarpKnittingCAD";

        private static UiPreferenceData _cache;

        /// <summary>
        /// 用户数据目录下的持久配置文件路径（%AppData%\WarpKnittingCAD\...），读写的唯一目标。
        /// </summary>
        private static string ConfigFilePath
        {
            get
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(root, AppFolderName, FileName);
            }
        }

        /// <summary>
        /// 读取 UI 偏好：进程内缓存优先；其次用户数据目录文件（缺失先尝试从历史 user.config 迁移一次）；
        /// 最后回退属性默认值。
        /// </summary>
        public static UiPreferenceData Load()
        {
            if (_cache != null) return _cache;

            if (!File.Exists(ConfigFilePath)) MigrateFromLegacyUserConfig();
            _cache = ReadFromFile(ConfigFilePath) ?? new UiPreferenceData();
            return _cache;
        }

        /// <summary>
        /// 覆盖保存 UI 偏好评用户数据目录，自动创建目录，并同步刷新进程内缓存。
        /// </summary>
        public static void Save(UiPreferenceData data)
        {
            if (data == null) return;
            _cache = data;
            try
            {
                var dir = Path.GetDirectoryName(ConfigFilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(ConfigFilePath, Serialize(data), new UTF8Encoding(true));
            }
            catch
            {
                // 忽略写入异常（如磁盘/权限问题），不影响本次运行期使用
            }
        }

        private static string Serialize(UiPreferenceData data)
        {
            // 默认转义器会把非 ASCII（如中文路径）写成 \uXXXX，内容为纯 ASCII；再固定用 UTF-8 编码写入
            var options = new JsonSerializerOptions { WriteIndented = true };
            return JsonSerializer.Serialize(data, options);
        }

        private static UiPreferenceData ReadFromFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    return JsonSerializer.Deserialize<UiPreferenceData>(ReadAllTextAutoEncoding(path));
                }
            }
            catch
            {
                // 忽略读取异常，交由默认值兜底
            }
            return null;
        }

        /// <summary>
        /// 自动识别编码读取文本：优先 UTF-8（含BOM），其次严格 UTF-8，最后回退中文 GBK(936)。
        /// 中文路径写坏成 GBK 时仍能读出，避免工程目录被解析成乱码。
        /// </summary>
        private static string ReadAllTextAutoEncoding(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

            try
            {
                var utf8Strict = new UTF8Encoding(false, true);
                return utf8Strict.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                try
                {
                    return Encoding.GetEncoding(936).GetString(bytes);
                }
                catch
                {
                    return Encoding.UTF8.GetString(bytes);
                }
            }
        }

        #region 历史 user.config 一次性迁移

        /// <summary>
        /// 首次运行迁移：从旧的 Properties.Settings 落盘文件（user.config）里把值捞回来。
        /// 只在目标 json 不存在时执行；捞不到有效值则不生成文件，下次启动仍会再试一次。
        /// </summary>
        private static void MigrateFromLegacyUserConfig()
        {
            try
            {
                var data = ReadLegacyUserConfig();
                if (data == null) return;

                var dir = Path.GetDirectoryName(ConfigFilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(ConfigFilePath, Serialize(data), new UTF8Encoding(true));
            }
            catch
            {
                // 迁移失败不影响：后续按属性默认值兜底
            }
        }

        /// <summary>
        /// 从历史 user.config 合并出旧值。
        /// 各字段可能分散在不同文件里（Properties.Settings 与 ConfigData 两组由不同代码路径、在不同时机 Save），
        /// 因此按修改时间倒序逐文件合并，每个字段取“最近一次的有效值”，直到全部字段齐备即止。
        /// 一个有效值都没有时返回 null，以便下次启动仍能重试迁移，不把空偏好固化成 json。
        /// 性能：本方法在启动 UI 线程上执行，而历史文件可能有数百个（版本号每编译一次就新增一个目录），
        /// 故不做 DOM 解析，改用“文本预检 + 正则提取”，把绝大多数文件压在一次廉价字符串查找上。
        /// </summary>
        private static UiPreferenceData ReadLegacyUserConfig()
        {
            var merged = new Dictionary<string, string>(StringComparer.Ordinal);
            int scanned = 0;

            foreach (var file in EnumerateLegacyUserConfigs())
            {
                if (merged.Count >= KnownSettingNames.Length) break;
                // 封顶：只为找回“近期真正用过”的值，开发机可能积累数百份历史文件，扫够即止
                if (++scanned > LegacyScanFileLimit) break;

                string raw;
                try { raw = File.ReadAllText(file, Encoding.UTF8); }
                catch { continue; }                                   // 读不到的文件直接跳过

                if (!MayContainMissingSetting(raw, merged)) continue;  // 预检：不含任何仍缺失字段名就不必再解析

                foreach (Match m in LegacySettingPattern.Matches(raw))
                {
                    var name = m.Groups["name"].Value;
                    if (merged.ContainsKey(name)) continue;
                    var value = XmlUnescape(m.Groups["value"].Value);
                    if (!IsMeaningfulValue(name, value)) continue;
                    merged[name] = value;
                }
            }

            if (merged.Count == 0) return null;

            var data = new UiPreferenceData();
            if (merged.TryGetValue("ProjectPath", out var projectPath)) data.ProjectPath = projectPath;
            if (merged.TryGetValue("ShowGrid", out var showGrid)) data.ShowGrid = bool.Parse(showGrid);
            if (merged.TryGetValue("ShowRuler", out var showRuler)) data.ShowRuler = bool.Parse(showRuler);
            if (merged.TryGetValue("LoginAccount", out var loginAccount)) data.LoginAccount = loginAccount;
            // 密码原样搬运：密文带 dpapi: 前缀、历史明文无前缀，两者都由 CredentialStore 读取时自行判别
            if (merged.TryGetValue("Password", out var passwordCipher)) data.PasswordCipher = passwordCipher;
            return data;
        }

        /// <summary>本存储关注的全部可迁移字段名（横跨 Properties.Settings 与 ConfigData 两组）。</summary>
        private static readonly string[] KnownSettingNames =
        {
            "ProjectPath", "ShowGrid", "ShowRuler", "LoginAccount", "Password"
        };

        /// <summary>迁移最多扫描的历史文件数，防止开发机长期积累的版本目录把启动拖成长任务。</summary>
        private const int LegacyScanFileLimit = 400;

        // setting 片段：name="X" serializeAs="String"> 紧跟 <value ...>Y</value>；
        // 未闭合的自闭合 <value .../> 天然不匹配，正好当作“该字段无值”
        private static readonly Regex LegacySettingPattern = new Regex(
            "name=\"(?<name>[^\"]+)\"[^>]*>\\s*<value[^>]*>(?<value>.*?)</value>",
            RegexOptions.Compiled | RegexOptions.Singleline);

        /// <summary>
        /// 廉价预检：文件文本里是否出现某个“尚未取到值”的字段名。
        /// 多数历史文件只含已取齐的字段，靠这一步跳过正则扫描。
        /// </summary>
        private static bool MayContainMissingSetting(string raw, Dictionary<string, string> merged)
        {
            foreach (var name in KnownSettingNames)
            {
                if (merged.ContainsKey(name)) continue;
                if (raw.IndexOf("\"" + name + "\"", StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        /// <summary>
        /// 还原 user.config 中的 XML 实体（如目录名里的 & 被写成 &amp;）。
        /// 走正则提取而非 DOM，就要自己补这一步，否则含 & 的路径会因 Directory.Exists 失败而被误丢。
        /// </summary>
        private static string XmlUnescape(string value)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf('&') < 0) return value;
            try { return System.Net.WebUtility.HtmlDecode(value); }
            catch { return value; }
        }

        /// <summary>
        /// 枚举 %LOCALAPPDATA% 下本程序产生的所有 user.config（公司目录 / exe_Url_哈希 / 版本 三层结构），
        /// 按修改时间倒序返回。
        /// 关键取舍：逐个进入 %LOCALAPPDATA% 的所有顶层应用目录实测要 2.8 秒（本方法跑在启动 UI 线程上），
        /// 故先按本程序集的 AssemblyCompany 前缀锁定公司目录，只扫命中的那几个；一个都没命中才退回全量遍历。
        /// </summary>
        private static IEnumerable<string> EnumerateLegacyUserConfigs()
        {
            var result = new List<string>();
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(localAppData) || !Directory.Exists(localAppData)) return result;

            const string legacyDirPrefix = "ZKCAD.exe_";

            var companyDirs = FindLikelyCompanyDirs(localAppData);
            if (companyDirs.Count == 0)
            {
                // 公司名对不上（改过 AssemblyCompany 的历史版本）时退回全量，宁慢不漏
                companyDirs.AddRange(SafeEnumerateDirectories(localAppData));
            }

            foreach (var companyDir in companyDirs)
            {
                foreach (var exeDir in SafeEnumerateDirectories(companyDir))
                {
                    // 目录名形如 ZKCAD.exe_Url_xxxx 或 ZKCAD.exe_StrongName_xxxx
                    if (!Path.GetFileName(exeDir).StartsWith(legacyDirPrefix, StringComparison.OrdinalIgnoreCase))
                        continue;

                    foreach (var versionDir in SafeEnumerateDirectories(exeDir))
                    {
                        var cfg = Path.Combine(versionDir, "user.config");
                        if (File.Exists(cfg)) result.Add(cfg);
                    }
                }
            }

            // 时间戳必须先一次性取回再排序：写成 Sort((a,b) => File.GetLastWriteTime(b)...) 会让
            // List.Sort 的每次比较都现做磁盘 stat（612 个文件被问数千次），实测白耗 2.6 秒
            var stamped = new List<KeyValuePair<long, string>>(result.Count);
            foreach (var cfg in result)
            {
                long ticks;
                try { ticks = File.GetLastWriteTimeUtc(cfg).Ticks; }
                catch { ticks = 0; }
                stamped.Add(new KeyValuePair<long, string>(ticks, cfg));
            }
            stamped.Sort((a, b) => b.Key.CompareTo(a.Key));

            var ordered = new List<string>(stamped.Count);
            foreach (var pair in stamped) ordered.Add(pair.Value);
            return ordered;
        }

        /// <summary>
        /// 由 AssemblyCompany 直接推断 user.config 所在的“公司目录”。
        /// .NET 生成该目录名时把空格换成下划线、并截断过长的名称，故按“逐级缩短”探测是否存在；
        /// 这里刻意不去枚举 %LOCALAPPDATA% 顶层目录 —— 实测那一次调用就要 2 秒以上（该目录常有数千条目），
        /// 而 Directory.Exists 是廉价的定点 stat。一个都没探到则返回空列表，由上层退回全量遍历。
        /// </summary>
        private static List<string> FindLikelyCompanyDirs(string localAppData)
        {
            var list = new List<string>();
            try
            {
                object[] attrs = typeof(UiPreferenceStore).Assembly
                    .GetCustomAttributes(typeof(AssemblyCompanyAttribute), false);
                var company = attrs.Length > 0 ? ((AssemblyCompanyAttribute)attrs[0]).Company : null;
                if (string.IsNullOrEmpty(company)) return list;

                string normalized = company.Replace(' ', '_');
                foreach (char c in Path.GetInvalidFileNameChars()) normalized = normalized.Replace(c, '_');

                for (int len = normalized.Length; len >= 8; len--)
                {
                    var candidate = Path.Combine(localAppData, normalized.Substring(0, len));
                    if (Directory.Exists(candidate)) list.Add(candidate);
                }
            }
            catch
            {
                // 推断失败交给上层的全量回退
            }
            return list;
        }

        private static IEnumerable<string> SafeEnumerateDirectories(string dir)
        {
            try
            {
                return Directory.GetDirectories(dir);
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        /// <summary>
        /// 字段级有效性判定：只接受用户真正用得上的值，
        /// 避免把“已不存在的历史目录”或“解不出类型的脏值”迁进持久层反过来遮蔽后续设置。
        /// </summary>
        private static bool IsMeaningfulValue(string name, string value)
        {
            switch (name)
            {
                case "ProjectPath":
                    return Directory.Exists(value);
                case "ShowGrid":
                case "ShowRuler":
                    return bool.TryParse(value, out _);
                case "LoginAccount":
                case "Password":
                    return !string.IsNullOrEmpty(value);
                default:
                    return false;                                       // 非本存储关注的字段
            }
        }

        #endregion
    }
}
