using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace WarpKnittingCAD.Util
{
    /// <summary>
    /// 「自动排版」窗口(VampAutoArrayWin)顶部红框参数的数据模型，字段一一对应 VampAutoArrayWin.json。
    ///
    /// 属性默认值即“出厂默认”，与 XAML 各框的 Text、窗口内各 int 字段的初始值逐字一致
    /// （间隔 10/10、布边宽 30×4、花型总宽 1560、两排、左右翻转）：
    /// 文件缺失或解析失败时兜底回到出厂值，表现与加持久化之前完全相同。
    ///
    /// 只收用户可改的 9 项。“左右料/上下料”不在此列——那两框 XAML 上是 IsEnabled="False"，
    /// 对应字段 leftRightMaterial/upDownMaterial 在窗口代码里早已注释掉、其 Enter 处理器是死代码，
    /// 值由排版结果算出来再显示，存下来下次也会被重算覆盖，持久化没有意义。
    ///
    /// 新增字段无需迁移脚本：System.Text.Json 整体反序列化时，旧 json 里缺失的键保留本类的属性初始值。
    /// </summary>
    public class VampArrayParamData
    {
        /// <summary>上下间隔（对应控件 UpDownSpace）。</summary>
        public int UpDownSpace { get; set; } = 10;
        /// <summary>左右间隔（LeftRightSpace）。</summary>
        public int LeftRightSpace { get; set; } = 10;
        /// <summary>左布边宽（LeftSideWidth）。</summary>
        public int LeftSideWidth { get; set; } = 30;
        /// <summary>右布边宽（RightSideWidth）。</summary>
        public int RightSideWidth { get; set; } = 30;
        /// <summary>上布边宽（控件名 UpSideWid）。</summary>
        public int UpSideWidth { get; set; } = 30;
        /// <summary>下布边宽（控件名 DownSideWid）。</summary>
        public int DownSideWidth { get; set; } = 30;
        /// <summary>花型总宽（TotalWidth）。</summary>
        public int TotalWidth { get; set; } = 1560;
        /// <summary>排数：1/2/4 三档。存语义值而非下拉选中索引——索引依赖项序，值才是用户要的东西。</summary>
        public int Rows { get; set; } = 2;
        /// <summary>翻转方向：true=上下翻转，false=左右翻转。出厂左右，与 XAML 里 HorizontalFlip 的 IsChecked="True" 一致。</summary>
        public bool IsVerticalFlip { get; set; } = false;
    }

    /// <summary>
    /// VampAutoArrayWin.json 的统一读写入口。
    /// 路径沿用本项目既有偏好文件的约定：%AppData%\WarpKnittingCAD\，与版本号、输出目录彻底解耦
    /// （重新编译、Clean 输出目录都不丢，这是当年从 Properties.Settings 迁出来的原因）。
    /// 全局一份：所有工程/机型共用上次填的参数（用户裁决口径）。
    /// 读写异常一律吞掉——参数记忆是锦上添花，绝不能反过来打断排版窗的打开与刷新。
    /// </summary>
    public static class VampArrayParamStore
    {
        private const string FileName = "VampAutoArrayWin.json";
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
        /// 读取上次记忆的红框参数；文件缺失或解析失败返回 null，由调用方沿用出厂默认值。
        /// 返回 null 而不是 new VampArrayParamData()：调用点需要能区分“没有记录”与“记录就是默认值”，
        /// 前者不该在构造期把一堆出厂值回写进控件（那等于白改一遍 XAML）。
        /// 载荷只有数字与布尔、没有中文，故不必做编码嗅探，直接 File.ReadAllText。
        /// </summary>
        public static VampArrayParamData Load()
        {
            try
            {
                if (File.Exists(ConfigFilePath))
                {
                    return JsonSerializer.Deserialize<VampArrayParamData>(File.ReadAllText(ConfigFilePath));
                }
            }
            catch
            {
                // 忽略读取异常，按“没有记录”处理，交给出厂默认值兜底
            }
            return null;
        }

        /// <summary>
        /// 覆盖保存：本文件只服务于这一个面板，整份重写即可，无需读-改-写。
        /// 目录自动创建；写失败静默忽略，不影响本次排版操作。
        /// </summary>
        public static void Save(VampArrayParamData data)
        {
            if (data == null) return;
            try
            {
                var dir = Path.GetDirectoryName(ConfigFilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(ConfigFilePath, JsonSerializer.Serialize(data, options), new UTF8Encoding(true));
            }
            catch
            {
                // 忽略写入异常（如磁盘/权限问题）
            }
        }
    }
}
