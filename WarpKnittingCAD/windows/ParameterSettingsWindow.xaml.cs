using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WarpKnittingCAD.Util;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// ParameterSettingsWindow.xaml 的交互逻辑
    /// 参数设置页面：左右两个分区，分别展示参数名与参数值两列
    /// </summary>
    public partial class ParameterSettingsWindow : Window
    {
        private MainWindow mainWin;

        /// <summary>
        /// 当前登录者是否有权修改“受限参数”（公司中英文名、自定义工艺文件名、工艺密码）。
        /// 仅管理员/超级管理员可改，普通用户与游客只读。判据沿用主窗口 UserManagement_Click 的权限串比较。
        /// </summary>
        private bool _canEditRestrictedFields;

        public ParameterSettingsWindow(MainWindow mainWindow)
        {
            mainWin = mainWindow;
            this.Owner = mainWindow;
            InitializeComponent();
            // 从 ParameterSettingsWindow.json 读取设定的默认值，对应赋值给前端各控件
            ApplyJsonDefaults();
            // 依据登录者权限锁定受限参数（须在赋值之后，避免把只读态覆盖回可编辑）
            ApplyPermissionRestrictions();
        }

        /// <summary>
        /// 非管理员/超级管理员时，把受限参数控件置为只读并给出灰底视觉提示。
        /// </summary>
        private void ApplyPermissionRestrictions()
        {
            var user = mainWin?.LoggingUser;
            _canEditRestrictedFields = user != null
                && (user.UserPermissions == "管理员" || user.UserPermissions == "超级管理员");
            if (_canEditRestrictedFields) return;

            const string lockedBg = "#F5F5F5";
            SetReadOnly(CompanyNameCNValue, lockedBg);
            SetReadOnly(CompanyNameENValue, lockedBg);
            SetReadOnly(CustomPatternFileNameValue, lockedBg);
            PatternPasswordValue.IsReadOnly = true;
        }

        private static void SetReadOnly(TextBox box, string background)
        {
            box.IsReadOnly = true;
            // ColorConverter 返回的是 Color 而不是 Brush，直接强转 Brush 会在运行期抛 InvalidCastException
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(background);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            box.Background = brush;
        }

        /// <summary>
        /// 从 ParameterSettingsWindow.json 读取默认值/已保存值并赋值到各前端控件。
        /// 文件缺失或解析失败时保持 XAML 中的静态默认值不变。
        /// </summary>
        private void ApplyJsonDefaults()
        {
            var defaults = ParameterSettingsStore.Load();
            if (defaults == null) return;

            // 1.垫纱宽度
            if (!string.IsNullOrWhiteSpace(defaults.LayingWidthValue))
            {
                LayingWidthValue.Text = defaults.LayingWidthValue;
            }

            // 2.垫纱颜色（#RGB / #RRGGBB / #AARRGGBB）
            if (!string.IsNullOrWhiteSpace(defaults.LayingColorValue))
            {
                try
                {
                    var mediaColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(defaults.LayingColorValue);
                    LayingColorValue.Background = new SolidColorBrush(mediaColor);
                    LayingColorText.Text = $"#{mediaColor.R:X2}{mediaColor.G:X2}{mediaColor.B:X2}";
                    UpdateLayingTextForeground(mediaColor.R, mediaColor.G, mediaColor.B);
                }
                catch
                {
                    // 颜色格式非法时忽略，保留 XAML 默认值
                }
            }

            // 3.自动存储时间
            AutoSaveTimeValue.Value = defaults.AutoSaveTimeValue;

            // 3b.平面仿真余量（0=不留边）
            SimMarginValue.Value = defaults.SimMarginValue;

            // 4.公司中文名 5.公司英文名
            CompanyNameCNValue.Text = defaults.CompanyNameCNValue ?? string.Empty;
            CompanyNameENValue.Text = defaults.CompanyNameENValue ?? string.Empty;

            // 6.光标模式（按 Tag 标识匹配下拉项，显示文字随语言本地化）
            if (!string.IsNullOrWhiteSpace(defaults.CursorModeValue))
            {
                for (int i = 0; i < CursorModeValue.Items.Count; i++)
                {
                    if ((CursorModeValue.Items[i] as ComboBoxItem)?.Tag?.ToString() == defaults.CursorModeValue)
                    {
                        CursorModeValue.SelectedIndex = i;
                        break;
                    }
                }
            }

            // 7.自定义工艺文件（工艺密码属凭据，改存 config.data，见 OKButton_Click）
            CustomPatternFileNameValue.Text = defaults.CustomPatternFileNameValue ?? string.Empty;
            PatternPasswordValue.Password = ConfigHelper.GetPatternPassword() ?? string.Empty;
        }

        /// <summary>
        /// 当前选中的垫纱颜色（十六进制字符串，如 #00A1FF）
        /// </summary>
        public string SelectedLayingColor => LayingColorText.Text;

        /// <summary>
        /// 按色块背景亮度自动设置颜色值文字前景（浅底黑字、深底白字），保证文字叠在色块上时始终可读。
        /// </summary>
        private void UpdateLayingTextForeground(byte r, byte g, byte b)
        {
            bool light = (r * 299 + g * 587 + b * 114) / 1000 > 140;
            LayingColorText.Foreground = new SolidColorBrush(
                light ? System.Windows.Media.Colors.Black : System.Windows.Media.Colors.White);
        }

        /// <summary>
        /// 点击色块弹出系统颜色选择对话框（与 MaterialPage 选色方式一致）
        /// </summary>
        private void LayingColor_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var border = sender as Border;
            if (border == null) return;

            using (System.Windows.Forms.ColorDialog colorDialog = new System.Windows.Forms.ColorDialog())
            {
                // 以当前色块作为初始颜色
                if (border.Background is SolidColorBrush brush)
                {
                    colorDialog.Color = System.Drawing.Color.FromArgb(
                        brush.Color.A, brush.Color.R, brush.Color.G, brush.Color.B);
                }

                if (colorDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    var c = colorDialog.Color;
                    border.Background = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B));
                    LayingColorText.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
                    UpdateLayingTextForeground(c.R, c.G, c.B);
                }
            }
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            // 无受限参数修改权限时：先取现有已存值，稍后原样回写，保证确定保存不会篡改锁住的字段
            var existing = _canEditRestrictedFields ? null : ParameterSettingsStore.Load();

            // 工艺密码属凭据，统一加密存 config.data；先写它，失败则中止避免参数已存而凭据未存的不一致
            if (_canEditRestrictedFields && !ConfigHelper.SavePatternPassword(PatternPasswordValue.Password))
            {
                MessageBox.Show((string)Application.Current.FindResource("ConfigFailed"),
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            // 确认时将前端各控件的当前值覆盖写回 ParameterSettingsWindow.json。
            // 关键：开关状态 AutoSaveEnabledValue 不在本窗口编辑，必须从现有 json 原样带过来，
            // 否则 new 出来的默认 false 会把用户记住的“自动保存 开”抹掉。
            bool rememberedAutoSaveOn = ParameterSettingsStore.Load().AutoSaveEnabledValue;
            var data = new ParameterSettingsData
            {
                LayingWidthValue = LayingWidthValue.Text,
                LayingColorValue = LayingColorText.Text,
                AutoSaveTimeValue = AutoSaveTimeValue.Value,
                SimMarginValue = SimMarginValue.Value,
                CompanyNameCNValue = _canEditRestrictedFields ? CompanyNameCNValue.Text : (existing?.CompanyNameCNValue ?? string.Empty),
                CompanyNameENValue = _canEditRestrictedFields ? CompanyNameENValue.Text : (existing?.CompanyNameENValue ?? string.Empty),
                CustomPatternFileNameValue = _canEditRestrictedFields ? CustomPatternFileNameValue.Text : (existing?.CustomPatternFileNameValue ?? string.Empty),
                CursorModeValue = (CursorModeValue.SelectedItem as ComboBoxItem)?.Tag?.ToString()
                                  ?? ParameterSettingsStore.Load().CursorModeValue,
                // 先原样保留记住的开关；若时间为 0 再在下方强制归零。
                AutoSaveEnabledValue = rememberedAutoSaveOn
            };
            ParameterSettingsStore.Save(data);

            // 自动存储时间填 0 = 用户表示不要自动保存：关掉主界面开关并把记住的值归零，正在跑的循环随之停止。
            // 必须在 Save 之后：HandleAutoSaveStateChange 会回读该 json 判断是否被拦，先落盘才判得准。
            // 归零持久层才能坐实“反方向不代劳”——日后填回 3 分钟也不会擅自复活开关。
            if (data.AutoSaveTimeValue == 0)
            {
                ParameterSettingsStore.SetAutoSaveEnabled(false);
                if (mainWin.IsAutoSaveEnabled)
                    // 走护栏入口而非直接置属性：本窗口的“关”是时间填 0 带出来的程序化回拨，
                    // 归零持久层的活已由上一行干完，这里再写一次会把“只有用户亲手关才落盘”的规则漏破。
                    mainWin.SetAutoSaveStateFromProgram(false);
            }

            DialogResult = true;
            mainWin.layingWidth = WarpKnittingCAD.Util.ParameterSettingsStore.GetLayingWidth();
            mainWin.layingColorValue = WarpKnittingCAD.Util.ParameterSettingsStore.GetLayingColorValue();
            //垫纱颜色/宽度是在建垫纱效应层时烘进图层对象的，光改字段要等下次偶然重画才见效，
            //故此处显式把新值刷到已画好的效应图（含缓存层）上，做到保存即生效。
            mainWin.RefreshLayingStyle();
            mainWin.ApplyCursorMode();  //保存后立即把光标模式应用到主画布
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
