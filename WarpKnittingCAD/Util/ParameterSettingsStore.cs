using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Media;

namespace WarpKnittingCAD.Util
{
    /// <summary>
    /// 参数设置页面的数据模型，字段一一对应 ParameterSettingsWindow.json。
    /// 属性默认值即“出厂默认”，当文件缺失或解析失败时兜底使用。
    /// </summary>
    public class ParameterSettingsData
    {
        public string LayingWidthValue { get; set; } = "0.01";
        public string LayingColorValue { get; set; } = "#DAA520";
        public int AutoSaveTimeValue { get; set; } = 3;
        public string CompanyNameCNValue { get; set; } = "福建杰嘉科技有限公司";
        public string CompanyNameENValue { get; set; } = "Fujian Zayka Technology Co., Ltd.";
        public string CursorModeValue { get; set; } = "Default";
        public string CustomPatternFileNameValue { get; set; } = "zk";
        /// <summary>
        /// 主界面“自动保存”开关上一次的状态（用户手动意图，与 AutoSaveTimeValue 独立持久化）。
        /// 出厂默认 false：与改动前“启动即关”行为一致；用户开过一次后被记住，重启恢复。
        /// 注意：AutoSaveTimeValue==0 属强制关，启动时会把本值归零（见 MainWindow 恢复逻辑），
        /// 故“填回时间”不会自动重开——开关以用户最后一次显式操作为准。
        /// </summary>
        public bool AutoSaveEnabledValue { get; set; } = false;
        /// <summary>
        /// 平面仿真四周预留的余量（画布内容坐标单位，0=不留边、与旧行为完全一致）。
        /// 贴边线圈会向花宽/花高外各伸出小半针，而图案齐边贴死在滚动内容原点，外伸部分落在可滚动内容之外被裁掉
        /// （表现为最外列线圈被拦腰切）。留此余量让外伸部分有地方显示。单位与 totalBmpWidth 同一口径，非针数。
        /// </summary>
        public int SimMarginValue { get; set; } = 0;
    }

    /// <summary>
    /// ParameterSettingsWindow.json 的统一读写入口。
    /// 设计目标：
    /// 1) 用户数据目录持久层：读写均针对 %AppData%\WarpKnittingCAD\ParameterSettingsWindow.json，
    ///    不随 Clean/Rebuild/输出目录清空而丢失，多用户各自独立。
    /// 2) 运行目录那份仅作首装种子：首次运行时若用户数据目录尚无配置，则把运行目录已有的
    ///    （可能含历史保存值）复制过来一次；此后运行目录不再参与读写。
    /// 3) 用户数据目录文件缺失且无可迁移种子、或解析失败时，用属性默认值兜底。
    /// </summary>
    public static class ParameterSettingsStore
    {
        private const string FileName = "ParameterSettingsWindow.json";
        private const string AppFolderName = "WarpKnittingCAD";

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
        /// 历史运行目录（输出目录）里的那份 json，仅用于首次迁移时取种子，之后不再读写。
        /// </summary>
        private static string LegacyShippingFilePath =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);

        /// <summary>
        /// 首次运行迁移：用户数据目录尚无配置时，把运行目录已有的那份复制过来（保留历史保存值）。
        /// 目标已存在则不动；无旧文件或异常则静默跳过，交由属性默认值兜底。
        /// </summary>
        private static void MigrateFromLegacyIfNeeded()
        {
            try
            {
                if (File.Exists(ConfigFilePath)) return;
                if (!File.Exists(LegacyShippingFilePath)) return;
                var dir = Path.GetDirectoryName(ConfigFilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.Copy(LegacyShippingFilePath, ConfigFilePath, overwrite: false);
            }
            catch
            {
                // 迁移失败不影响：后续按属性默认值兜底
            }
        }

        /// <summary>
        /// 读取配置：用户数据目录文件优先（缺失先尝试从运行目录迁移一次），再回退属性默认值。
        /// </summary>
        public static ParameterSettingsData Load()
        {
            // 1) 用户数据目录（持久层，不随构建波动）
            if (!File.Exists(ConfigFilePath)) MigrateFromLegacyIfNeeded();
            var data = ReadFromFile(ConfigFilePath);
            if (data != null) return data;

            // 2) 属性默认值
            return new ParameterSettingsData();
        }

        private static ParameterSettingsData ReadFromFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    return JsonSerializer.Deserialize<ParameterSettingsData>(ReadAllTextAutoEncoding(path));
                }
            }
            catch
            {
                // 忽略读取异常，继续回退下一优先级
            }
            return null;
        }

        /// <summary>
        /// 自动识别编码读取文本：优先 UTF-8（含BOM），其次严格 UTF-8，最后回退中文 GBK(936)。
        /// 兼容用记事本/VS 以 ANSI(GBK) 保存的含中文出厂 JSON，避免中文乱码。
        /// </summary>
        private static string ReadAllTextAutoEncoding(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);

            // 1) UTF-8 BOM
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

            // 2) 严格 UTF-8（遇到非法字节会抛异常）
            try
            {
                var utf8Strict = new UTF8Encoding(false, true);
                return utf8Strict.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                // 3) 回退到中文 ANSI(GBK/936)；若环境不支持再退回默认 UTF-8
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

        /// <summary>
        /// 将数据覆盖保存到用户数据目录配置文件，自动创建目录。
        /// </summary>
        public static void Save(ParameterSettingsData data)
        {
            if (data == null) return;
            try
            {
                var dir = Path.GetDirectoryName(ConfigFilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                // 默认转义器会把非 ASCII（如中文）写成 \uXXXX，内容为纯 ASCII；再固定用 UTF-8 编码写入
                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(ConfigFilePath, JsonSerializer.Serialize(data, options), new UTF8Encoding(true));
            }
            catch
            {
                // 忽略写入异常（如磁盘/权限问题）
            }
        }

        /// <summary>
        /// 供绘制使用：垫纱颜色（WPF Media.Color）。解析失败回退 #DAA520。
        /// </summary>
        public static Color GetLayingColorValue()
        {
            try
            {
                if (ColorConverter.ConvertFromString(Load().LayingColorValue) is Color c)
                    return c;
            }
            catch
            {
                // 落到兜底颜色
            }
            return Color.FromRgb(0xDA, 0xA5, 0x20);
        }

        /// <summary>
        /// 供绘制使用：垫纱宽度（Double）。解析失败回退 0.01。
        /// </summary>
        public static double GetLayingWidth()
        {
            return double.TryParse(Load().LayingWidthValue, out var v) ? v : 0.01;
        }

        /// <summary>
        /// 供平面仿真使用：四周余量（画布内容坐标单位）。钳下界 0（负数按 0），0=不留边。
        /// 本存储无进程内缓存，每次都读盘，故 Draw2D 现取即可拿到刚保存的新值（改完重开一次仿真即生效，无需重编译）。
        /// </summary>
        public static int GetSimMargin()
        {
            int m = Load().SimMarginValue;
            return m > 0 ? m : 0;
        }

        /// <summary>
        /// 供主窗口使用：光标模式标识（Default/Cross/GridCross/Hand），语言无关的稳定值。
        /// </summary>
        public static string GetCursorMode()
        {
            return Load().CursorModeValue;
        }

        /// <summary>自动存储间隔的出厂默认（分钟），也是参数缺失或非法时的回退值。</summary>
        public const int DefaultAutoSaveMinutes = 3;

        /// <summary>
        /// 用户选的"关掉自动保存"的表示法：自动存储时间填 0。
        /// 负数是无效输入（不是关闭意图），故只认恰好 0。
        /// </summary>
        public static bool IsAutoSaveDisabledBySetting()
        {
            return Load().AutoSaveTimeValue == 0;
        }

        /// <summary>
        /// 供自动保存循环使用：存储间隔（分钟）。
        /// 必须钳下界：参数窗口的 NumericUpDown 不限范围，填 0 会让 Task.Delay 立即返回，
        /// 自动保存退化成反复全量序列化并写盘的忙循环（还在 UI 上下文上），比不改更糟；负值同理。
        /// 注意 0 另有语义（= 关闭自动保存，见 IsAutoSaveDisabledBySetting），那个判断在启停处做；
        /// 这里的钳制只是兜底安全网，保证即使漏判也绝不会退化成 0 间隔的忙循环。
        /// 本存储无进程内缓存，每次都读盘，故调用方可在循环内现取以拿到刚保存的新值。
        /// </summary>
        public static int GetAutoSaveMinutes()
        {
            int minutes = Load().AutoSaveTimeValue;
            return minutes >= 1 ? minutes : DefaultAutoSaveMinutes;
        }

        /// <summary>
        /// 记住主界面“自动保存”开关的状态，供下次启动恢复。读-改-写：只动本字段，
        /// 不覆盖参数窗口刚写入的其它值（间隔、颜色等）。值未变则直接返回，避免无谓落盘。
        /// </summary>
        public static void SetAutoSaveEnabled(bool enabled)
        {
            var data = Load();
            if (data.AutoSaveEnabledValue == enabled) return;
            data.AutoSaveEnabledValue = enabled;
            Save(data);
        }
    }
}
