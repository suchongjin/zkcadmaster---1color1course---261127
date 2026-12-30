using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WarpKnittingCAD.Util;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// CommandWindow.xaml 的交互逻辑
    /// </summary>
    public partial class CommandWindow : Window
    {
        private List<ShortcutDisplay> _displayList;
        private ShortcutDisplay _editingConfig;

        // 当前通过键盘录入的主键（Key.None 表示尚未录入）
        private Key _capturedKey = Key.None;

        public CommandWindow()
        {
            InitializeComponent();
            this.Owner = Application.Current.MainWindow;

            _displayList = new List<ShortcutDisplay>();
            foreach (var pair in HotkeyRegistry.Profiles)
            {
                _displayList.Add(new ShortcutDisplay
                {
                    CommandName = pair.Key,
                    DisplayName = GetLocalizedDisplayName(pair.Key, pair.Value.DisplayName),
                    KeyStr = pair.Value.CurrentKey.ToString(),
                    ModifierStr = pair.Value.CurrentModifiers.ToString()
                });
            }

            ShortcutGrid.ItemsSource = _displayList;
            CreateCommand();
        }

        /// <summary>
        /// 左列功能名的多语言出口：注册表 InitializeDefaults() 存的是硬编码中文（兼作兜底值），
        /// 这里按 CommandName 取语言字典的 “Hotkey+CommandName” 键，取不到就退回注册表原值——
        /// 宁可退回中文也不能像 DynamicResource 缺键那样静默留空（表头那种写法缺键只会给出一列空白）。
        /// 本窗口由 ShortcutKeysMenu_Click 每次 new 后 ShowDialog 模态打开（MainWindow.xaml.cs L27322），
        /// 语言切换钮在宿主主窗口上，二者不可能并存，所以构造期一次性取值不存在“开着它切语言不回填”的问题。
        /// </summary>
        /// <param name="commandName">注册表字典键，同时是语言键后缀</param>
        /// <param name="fallback">注册表里的中文名</param>
        private static string GetLocalizedDisplayName(string commandName, string fallback)
        {
            return Application.Current.TryFindResource("Hotkey" + commandName) is string text && !string.IsNullOrEmpty(text)
                ? text
                : fallback;
        }

        private void CreateCommand()
        {
            RoutedCommand winESC = new RoutedCommand();
            winESC.InputGestures.Add(new KeyGesture(Key.Escape));
            CommandBindings.Add(new CommandBinding(winESC, Window_Close));
        }
        private void Window_Close(object sender, ExecutedRoutedEventArgs e)
        {
            this.Close();
        }
        // 保存按钮事件
        private void SaveEdit_Click(object sender, RoutedEventArgs e)
        {
            if (_editingConfig == null) return;

            // 1. 校验：必须已通过键盘录入有效主键
            if (_capturedKey == Key.None)
            {
                MessageDialog.Show(this, (String)Application.Current.FindResource("ShortcutFailed"), (String)Application.Current.FindResource("ExError"), MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            // 2. 危险/保留键守卫(早于冲突检测与模型写入，命中即返回，不污染内存/列表，也不写 JSON)：
            string newModifier = GetModifierFromUI();
            string newKey = _capturedKey.ToString();
            // V3 抢焦点：Tab 等保留键被焦点导航占用，设为快捷键会误触命令，禁(与录入阶段 V5 同一判据)。
            if (IsReservedMainKey(_capturedKey))
            {
                MessageDialog.Show(this, LocalizedOrDefault("ShortcutReservedKey", "Tab 键用于界面焦点导航，不能作为快捷键。"), (String)Application.Current.FindResource("ExError"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            // V2 抢输入：无修饰键的字母/数字/小键盘键会劫持主界面文本框输入(打字即触发命令)，必须搭配 Ctrl/Alt/Shift。
            // 现有 F1~F6/Esc/Enter/Space 等控制键不属此类，仍可裸用，默认值不受影响。
            if (newModifier == "None" && IsTypingKey(_capturedKey))
            {
                MessageDialog.Show(this, LocalizedOrDefault("ShortcutHijackTyping", "字母/数字键作为快捷键时必须搭配 Ctrl/Alt/Shift，否则会劫持主界面的文本输入。"), (String)Application.Current.FindResource("ExError"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 3. 冲突守卫：同一 (修饰键 + 主键) 组合不得被两个功能占用。否则 BindToWindow 会在同一宿主上挂
            //    两条相同 KeyGesture，WPF 输入解析只命中其一、另一条静默失效，且冲突状态被写进 shortcuts.json 持久化，
            //    重开仍冲突。比对用枚举原名(ModifierStr/KeyStr)而非展示串：展示串已把 Control 归一成 Ctrl 等，不是稳定唯一键。
            var conflict = _displayList.FirstOrDefault(it =>
                !ReferenceEquals(it, _editingConfig)
                && it.ModifierStr == newModifier
                && it.KeyStr == newKey);
            if (conflict != null)
            {
                MessageDialog.Show(this,
                    string.Format(LocalizedOrDefault("ShortcutConflict", "快捷键 {0} 已被功能 {1} 占用，请换一个组合。"), DescribeCombo(newModifier, newKey), conflict.DisplayName),
                    (String)Application.Current.FindResource("ExError"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 更新内存
            _editingConfig.KeyStr = newKey;
            _editingConfig.ModifierStr = newModifier; // 获取修饰键

            // 刷新列表显示
            ShortcutGrid.Items.Refresh();

            // 保存的数据结构
            var saveList = new List<HotkeyConfig>();
            foreach (var item in _displayList)
            {
                saveList.Add(new HotkeyConfig
                {
                    CommandName = item.CommandName,
                    DisplayName = item.DisplayName,
                    Key = item.KeyStr,
                    Modifiers = item.ModifierStr
                });
            }

            // 4. 保存到 JSON 文件
            HotkeyConfigManager.Save(saveList);

            HotkeyRegistry.ApplyConfigs(saveList); // 更新内存
            HotkeyRegistry.BindToWindow(this.Owner); // 重新绑定到主窗口

            MessageDialog.Show(this, LocalizedOrDefault("ShortcutSaveSuccess", "快捷键已保存并生效！"), (String)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Information);
            EditPanel.Visibility = Visibility.Collapsed;
        }

        // 获取修饰键
        private string GetModifierFromUI()
        {
            if (rbCtrl.IsChecked == true) return "Control";
            if (rbAlt.IsChecked == true) return "Alt";
            if (rbShift.IsChecked == true) return "Shift";
            return "None";
        }

        // 把 (修饰键枚举名 + 主键枚举名) 组合拼成与列表展示同口径的友好串(Conflict 提示用)：
        // Control 归一为 Ctrl、None 只显示主键不带 "+"、数字键 D0-D9 显示为 0-9(复用 GetKeyDisplayText)。
        private static string DescribeCombo(string modifierStr, string keyStr)
        {
            string key = Enum.TryParse(keyStr, out Key k) ? GetKeyDisplayText(k) : keyStr;
            if (string.IsNullOrWhiteSpace(modifierStr) || modifierStr == "None")
                return key;
            string mod = modifierStr == "Control" ? "Ctrl" : modifierStr;
            return mod + " + " + key;
        }

        /// <summary>从当前语言字典取本地化串；键缺失时返回中文兜底，保证两种语言字典对齐前也不会崩溃。</summary>
        private static string LocalizedOrDefault(string resourceKey, string fallback)
        {
            return Application.Current.TryFindResource(resourceKey) is string s && !string.IsNullOrEmpty(s)
                ? s : fallback;
        }

        // 是否为"会在文本框里打出字符"的键：字母 A-Z、主键盘数字 D0-D9、小键盘 NumPad0-9。
        // 这三段在 Key 枚举里各自连续，判区间即可。无修饰键时它们会劫持主界面输入，须搭配修饰键。
        // F1~F12/方向键/编辑键(Esc/Enter/Space/Insert…) 不打字符，不在禁止之列。
        private static bool IsTypingKey(Key key)
        {
            if (key >= Key.A && key <= Key.Z) return true;
            if (key >= Key.D0 && key <= Key.D9) return true;
            if (key >= Key.NumPad0 && key <= Key.NumPad9) return true;
            return false;
        }

        // 点击“修改”按钮
        private void EditRow_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is ShortcutDisplay config)
            {
                _editingConfig = config;
                NameTextBox.Text = config.DisplayName;

                // 从当前配置恢复待录入的主键，仅用于显示，保存时以捕获结果为准
                _capturedKey = Enum.TryParse(config.KeyStr, out Key currentKey) ? currentKey : Key.None;
                KeyInputBox.Text = GetKeyDisplayText(_capturedKey);

                // 设置单选按钮状态
                SetModifierRadioButton(config.ModifierStr);
                EditPanel.Visibility = Visibility.Visible;
                KeyInputBox.Focus(); // 打开面板后直接等待按键录入
            }
        }

        private void SetModifierRadioButton(string mod)
        {
            rbNone.IsChecked = mod == "None";
            rbCtrl.IsChecked = mod == "Control";
            rbAlt.IsChecked = mod == "Alt";
            rbShift.IsChecked = mod == "Shift";
        }

        // 修饰键单选按钮的Checked事件处理
        private void Modifier_Checked(object sender, RoutedEventArgs e)
        {
            // 暂存式编辑：单选态只是"待保存的修饰键"，不写回 _editingConfig 模型。真值源是 UI，Save 时由
            // GetModifierFromUI() 现取。旧实现在这里直接改模型，导致：一点单选就即时改脏列表、点"取消"也撤不掉、
            // 且下一次保存任意其它行时整表 _displayList 落盘，把这次未保存的改动一并持久化（取消形同无效）。
            // 故此方法刻意不产生任何模型副作用。
        }

        // 按键捕获：输入框内按下任意键即录入为快捷键主键，无需手工输入文本
        private void KeyInputBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Alt 等系统按键的真实键值保存在 SystemKey / ImeProcessedKey 中
            Key key = e.Key == Key.System ? e.SystemKey
                    : e.Key == Key.ImeProcessed ? e.ImeProcessedKey
                    : e.Key;

            // 单纯按下修饰键（Ctrl/Alt/Shift/Win）不构成快捷键，仅等待主键
            if (IsModifierKey(key))
            {
                // 拦截默认行为（如 Alt 激活菜单模式）
                e.Handled = true;
                return;
            }

            // Windows 键不能参与快捷键组合，忽略本次按键
            if ((Keyboard.Modifiers & ModifierKeys.Windows) != 0)
            {
                e.Handled = true;
                return;
            }

            if (key == Key.None)
            {
                e.Handled = true;
                return;
            }

            // V5：Tab 等保留键不能作快捷键主键。录入阶段即拒绝，且不覆盖上一次有效录入(_capturedKey/显示)，
            // 免得输入框与列表停在"一个永远绑不上、保存又会被拒"的残值上误导用户。
            if (IsReservedMainKey(key))
            {
                e.Handled = true;
                return;
            }

            // 录入主键并显示
            _capturedKey = key;
            KeyInputBox.Text = GetKeyDisplayText(key);

            // 按住修饰键录入时自动同步单选按钮（Ctrl > Alt > Shift）；未按修饰键则保留手动选择
            if (Keyboard.Modifiers != ModifierKeys.None)
            {
                SyncModifierRadioButtons(Keyboard.Modifiers);
            }

            // 拦截按键，防止其进入输入框或触发焦点切换等默认行为
            e.Handled = true;
        }

        // 判断是否为纯修饰键
        private static bool IsModifierKey(Key key)
        {
            switch (key)
            {
                case Key.LeftCtrl:
                case Key.RightCtrl:
                case Key.LeftAlt:
                case Key.RightAlt:
                case Key.LeftShift:
                case Key.RightShift:
                case Key.LWin:
                case Key.RWin:
                    return true;
                default:
                    return false;
            }
        }

        // 不能作为快捷键主键的保留键：Tab 抢焦点导航(设了会既误触命令、又废掉 Tab 导航)。
        // 纯修饰键与 Win 键在录入里已由 IsModifierKey/Windows 位单独拦掉，此处只补这一枚业务保留键。
        // 说明：录入阶段据此拒绝(V5)，保存阶段再兜一次底(V3)——直接改 JSON 载入的残值也能被拦下。
        private static bool IsReservedMainKey(Key key)
        {
            return key == Key.Tab;
        }

        // 依据录入时按住的修饰键联动单选按钮（仅支持单修饰键，取优先级最高者）
        private void SyncModifierRadioButtons(ModifierKeys modifiers)
        {
            if ((modifiers & ModifierKeys.Control) != 0) rbCtrl.IsChecked = true;
            else if ((modifiers & ModifierKeys.Alt) != 0) rbAlt.IsChecked = true;
            else if ((modifiers & ModifierKeys.Shift) != 0) rbShift.IsChecked = true;
        }

        // 主键的友好显示：数字键 D0-D9 显示为 0-9，其余显示枚举名
        private static string GetKeyDisplayText(Key key)
        {
            if (key == Key.None) return string.Empty;
            if (key >= Key.D0 && key <= Key.D9) return ((int)key - (int)Key.D0).ToString();
            return key.ToString();
        }

        // 取消编辑
        private void CancelEdit_Click(object sender, RoutedEventArgs e)
        {
            EditPanel.Visibility = Visibility.Collapsed;
        }
    }

    // 用于 DataGrid 显示的辅助类
    public class ShortcutDisplay
    {
        public string CommandName { get; set; }
        public string DisplayName { get; set; }
        public string KeyStr { get; set; }
        public string ModifierStr { get; set; }
        public ModifierKeys Modifiers
        {
            get => Enum.TryParse(ModifierStr, out ModifierKeys mod) ? mod : ModifierKeys.None;
            set => ModifierStr = value.ToString();
        }

        /// <summary>
        /// 仅用于列表展示的拼接结果：不改 ModifierStr/KeyStr 本体（存 JSON 与 Enum.TryParse 回解析都依赖枚举原名）。
        /// Control 归一为更直观的 "Ctrl"；无修饰键(None/空)时只显示主键、不带 "+ 号"。
        /// 列绑定此属性，Items.Refresh() 时重新求值。
        /// </summary>
        public string ShortcutText
        {
            get
            {
                if (string.IsNullOrWhiteSpace(ModifierStr) || ModifierStr == "None")
                    return KeyStr;
                string mod = ModifierStr == "Control" ? "Ctrl" : ModifierStr;
                return mod + " + " + KeyStr;
            }
        }
    }
}
