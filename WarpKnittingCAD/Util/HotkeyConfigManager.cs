using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;

namespace WarpKnittingCAD.Util
{
    public static class HotkeyConfigManager
    {
        private static readonly string ConfigFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shortcuts.json");

        // 从文件读取配置
        public static List<HotkeyConfig> Load()
        {
            if (!File.Exists(ConfigFilePath))
                return new List<HotkeyConfig>();

            try
            {
                string json = File.ReadAllText(ConfigFilePath);
                return JsonSerializer.Deserialize<List<HotkeyConfig>>(json)
                       ?? new List<HotkeyConfig>();
            }
            catch
            {
                return new List<HotkeyConfig>();
            }
        }

        // 保存配置到文件
        public static void Save(List<HotkeyConfig> configs)
        {
            var options = new JsonSerializerOptions { WriteIndented = true };
            string json = JsonSerializer.Serialize(configs, options);
            File.WriteAllText(ConfigFilePath, json);
        }
    }

    public static class HotkeyRegistry
    {
        public static Dictionary<string, HotkeyProfile> Profiles { get; } = new Dictionary<string, HotkeyProfile>();

        // 本注册表历次 BindToWindow 实际挂到宿主窗口上的绑定账本：CreateCommand 会被反复调用且 InitializeDefaults 每次重建命令实例，
        // 只按命令身份或只按当前实例都清不干净（旧实例绑定会残留堆积），故挂一条记一条、重绑时按账本精确拆除。
        private static readonly List<(UIElement host, CommandBinding binding)> _registeredBindings = new List<(UIElement, CommandBinding)>();

        public static void InitializeDefaults()
        {
            Profiles.Clear(); 

            // 列表展示顺序即此处的注册先后(Profiles 按插入顺序枚举)。按修饰键分组：Ctrl → 单键 → Alt。
            // ---- Ctrl 组合 ----
            Register("UndoCommand", "撤销", UndoButton_Click, Key.Z, ModifierKeys.Control);
            Register("RedoCommand", "重做", RedoButton_Click, Key.Y, ModifierKeys.Control);
            Register("SaveCommand", "保存", SaveButton_Click, Key.S, ModifierKeys.Control);
            Register("SelectAll", "全选", SelectAll_Click, Key.A, ModifierKeys.Control);
            Register("CopyToClip", "复制", CopyMenu_Click, Key.C, ModifierKeys.Control);
            Register("PasteToCanvas", "粘贴", PasteMenu_Click, Key.V, ModifierKeys.Control);
            Register("Cut", "剪切", Cut_Executed, Key.X, ModifierKeys.Control);
            Register("FlipHorizontal", "水平翻转", FlipHorizontalButton_Click, Key.D1, ModifierKeys.Control);
            Register("FlipVertical", "垂直翻转", FlipVerticalButton_Click, Key.D2, ModifierKeys.Control);
            Register("Rotate90", "旋转90度", Rotate90_Click, Key.D3, ModifierKeys.Control);
            Register("Rotate180", "旋转180度", Rotate180_Executed, Key.D4, ModifierKeys.Control);

            // ---- 单键(无修饰) ----
            Register("OptimalSizeCommand", "原始比例", OptimalSizeButton_Click, Key.F1);
            Register("Shrink1XCommand", "缩小1倍", Shrink1XButton_Click, Key.F2);
            Register("Enlarge1XCommand", "放大1倍", Enlarge1XButton_Click, Key.F3);
            Register("Simulation2D", "仿真", Simulation2D_Command, Key.F4);
            Register("SwitchJacIndex", "切换1/2贾卡", SwitchJacIndexSelect, Key.F5);
            Register("SwapTheJacCommand", "贾卡对调", SwapTheJacMenu_Click, Key.F6);
            Register("ClearSelect", "取消选择", ClearSelect_Click, Key.Escape);
            Register("FinishPaste", "完成粘贴", FinishPaste_Click, Key.Enter);
            Register("ColorPick", "取色", ColorPick_Executed, Key.Space);

            // ---- Alt 组合(含右侧停靠面板开关) ----
            Register("SwitchJacFrontRoBack", "切换前后针床", SwitchJacIndex_Click, Key.S, ModifierKeys.Alt);
            Register("FabricCover", "组织覆盖", FabricCover_Executed, Key.F, ModifierKeys.Alt);
            Register("JacBinding", "贾卡包边", JacBinding_Executed, Key.B, ModifierKeys.Alt);
            Register("Gradient", "喷墨渐变", Gradient_Executed, Key.D, ModifierKeys.Alt);
        }

        private static void Register(string id, string name, ExecutedRoutedEventHandler handler, Key key, ModifierKeys modifiers = ModifierKeys.None)
        {
            Profiles[id] = new HotkeyProfile
            {
                DisplayName = name,
                Handler = handler,
                DefaultKey = key,
                DefaultModifiers = modifiers,
                CurrentKey = key, // 初始时当前值等于默认值
                CurrentModifiers = modifiers
            };
        }

        /// <summary>
        /// 用 JSON 的数据覆盖默认值
        /// </summary>
        public static void ApplyConfigs(List<HotkeyConfig> configs)
        {
            if (configs == null) return;

            foreach (var cfg in configs)
            {
                if (cfg == null || string.IsNullOrEmpty(cfg.CommandName)) continue;
                if (Profiles.TryGetValue(cfg.CommandName, out var profile))
                {
                    if (Enum.TryParse(cfg.Key, out Key keyObj))
                        profile.CurrentKey = keyObj;
                    if (Enum.TryParse(cfg.Modifiers, out ModifierKeys modObj))
                        profile.CurrentModifiers = modObj;
                }
            }
        }

        /// <summary>
        /// 绑定到界面
        /// </summary>
        public static void BindToWindow(UIElement element)
        {
            // 只拆本注册表自己挂过的绑定（按账本），不得 Clear() 全清：
            // 原 Clear() 会误杀宿主窗口 XAML 声明的 ApplicationCommands.New/Open/Save 三条 CommandBinding，
            // 菜单项因 CanExecute 无处理器被 WPF 标准行为置灰（打开/新建项目后 CreateCommand 触发本方法即发作），Ctrl+S 同步失效。
            for (int i = _registeredBindings.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_registeredBindings[i].host, element)) continue;
                element.CommandBindings.Remove(_registeredBindings[i].binding);
                _registeredBindings.RemoveAt(i);
            }

            foreach (var profile in Profiles.Values)
            {
                Key finalKey = profile.CurrentKey != Key.None ? profile.CurrentKey : profile.DefaultKey;
                ModifierKeys finalMods = profile.CurrentModifiers;

                profile.Command.InputGestures.Clear();
                try
                {
                    profile.Command.InputGestures.Add(new KeyGesture(finalKey, finalMods));
                }
                catch { /* 忽略不支持的组合 */ }

                // 绑定命令事件，并记账供下次重绑时精确拆除
                var binding = new CommandBinding(profile.Command, profile.Handler);
                element.CommandBindings.Add(binding);
                _registeredBindings.Add((element, binding));
            }
        }

        public static ExecutedRoutedEventHandler UndoButton_Click { get; set; }
        public static ExecutedRoutedEventHandler RedoButton_Click { get; set; }
        public static ExecutedRoutedEventHandler SaveButton_Click { get; set; }
        public static ExecutedRoutedEventHandler SelectAll_Click { get; set; }
        public static ExecutedRoutedEventHandler CopyMenu_Click { get; set; }
        public static ExecutedRoutedEventHandler PasteMenu_Click { get; set; }
        public static ExecutedRoutedEventHandler OptimalSizeButton_Click { get; set; }
        public static ExecutedRoutedEventHandler Shrink1XButton_Click { get; set; }
        public static ExecutedRoutedEventHandler Enlarge1XButton_Click { get; set; }
        public static ExecutedRoutedEventHandler Simulation2D_Command { get; set; }
        public static ExecutedRoutedEventHandler SwitchJacIndexSelect { get; set; }
        public static ExecutedRoutedEventHandler SwapTheJacMenu_Click { get; set; }
        public static ExecutedRoutedEventHandler SwitchJacIndex_Click { get; set; }
        public static ExecutedRoutedEventHandler FlipHorizontalButton_Click { get; set; }
        public static ExecutedRoutedEventHandler FlipVerticalButton_Click { get; set; }
        public static ExecutedRoutedEventHandler Rotate90_Click { get; set; }
        public static ExecutedRoutedEventHandler Rotate180_Executed { get; set; }
        public static ExecutedRoutedEventHandler ClearSelect_Click { get; set; }
        public static ExecutedRoutedEventHandler FinishPaste_Click { get; set; }
        public static ExecutedRoutedEventHandler ColorPick_Executed { get; set; }
        public static ExecutedRoutedEventHandler Cut_Executed { get; set; }
        public static ExecutedRoutedEventHandler FabricCover_Executed { get; set; }
        public static ExecutedRoutedEventHandler JacBinding_Executed { get; set; }
        public static ExecutedRoutedEventHandler Gradient_Executed { get; set; }
    }

    // 用于 JSON 序列化的配置类
    public class HotkeyConfig
    {
        public string CommandName { get; set; }
        public string DisplayName { get; set; }
        public string Key { get; set; }
        public string Modifiers { get; set; }
    }

    // 定义命令的详细信息
    public class HotkeyProfile
    {
        public string DisplayName { get; set; }
        public RoutedCommand Command { get; set; } = new RoutedCommand();
        public ExecutedRoutedEventHandler Handler { get; set; }
        public Key DefaultKey { get; set; }
        public ModifierKeys DefaultModifiers { get; set; }
        public Key CurrentKey { get; set; }
        public ModifierKeys CurrentModifiers { get; set; }
    }
}
