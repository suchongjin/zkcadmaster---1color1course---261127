using System.Windows;
using System.Windows.Controls;

namespace WarpKnittingCAD
{
    /// <summary>
    /// 居中于所有者窗口的确认/提示对话框。
    /// 缘由：本机(Windows 25H2)上原生 MessageBox.Show(owner,...) 不按 owner 居中(仍屏幕居中)，
    /// 而 WPF Window 的 WindowStartupLocation=CenterOwner + Owner 机制可靠(参见 SmallSettingWindow)，
    /// 故用本对话框替代组织覆盖页(PatternWindow)的三处 MessageBox，保证弹窗居中于当前页面。
    /// 按钮文案复用现有语言键(OkButton/CancelButton)，不新增字典键。
    /// 图标：传了 MessageBoxImage 时把系统图标画在正文左侧，以保住原生 MessageBox 的警示级别；None 则不显形。
    /// </summary>
    public partial class MessageDialog : Window
    {
        /// <summary>点击结果；未点击任何按钮直接关闭时，YesNo 视为 No、其余视为 OK。</summary>
        public MessageBoxResult Result { get; private set; }

        public MessageDialog(Window owner, string message, string caption, MessageBoxButton button, MessageBoxImage image = MessageBoxImage.None)
        {
            InitializeComponent();
            if (owner != null)
                this.Owner = owner;                 //CenterOwner 依赖 Owner 才能相对其居中
            Title = caption ?? string.Empty;
            MessageText.Text = message ?? string.Empty;
            ApplyIcon(image);

            switch (button)
            {
                case MessageBoxButton.OK:
                    Result = MessageBoxResult.OK;   //直接关闭(X/Esc)时的默认结果
                    OkButton.Visibility = Visibility.Visible;
                    OkButton.SetResourceReference(ContentControl.ContentProperty, "OkButton");
                    OkButton.IsDefault = true;
                    OkButton.IsCancel = true;
                    break;
                case MessageBoxButton.OKCancel:
                    Result = MessageBoxResult.Cancel;
                    OkButton.Visibility = Visibility.Visible;
                    OkButton.SetResourceReference(ContentControl.ContentProperty, "OkButton");
                    OkButton.IsDefault = true;
                    NoButton.Visibility = Visibility.Visible;
                    NoButton.SetResourceReference(ContentControl.ContentProperty, "CancelButton");
                    NoButton.IsCancel = true;
                    break;
                case MessageBoxButton.YesNoCancel:
                    Result = MessageBoxResult.Cancel;   //直接关闭(X/Esc)视为取消
                    YesButton.Visibility = Visibility.Visible;
                    YesButton.SetResourceReference(ContentControl.ContentProperty, "YesButton");
                    YesButton.IsDefault = true;
                    OkButton.Visibility = Visibility.Visible;
                    OkButton.SetResourceReference(ContentControl.ContentProperty, "NoButton");
                    OkButton.Click -= Ok_Click;
                    OkButton.Click += (s, ev) => { Result = MessageBoxResult.No; DialogResult = false; };
                    NoButton.Visibility = Visibility.Visible;
                    NoButton.SetResourceReference(ContentControl.ContentProperty, "CancelButton");
                    NoButton.IsCancel = true;
                    NoButton.Click -= No_Click;
                    NoButton.Click += (s, ev) => { Result = MessageBoxResult.Cancel; DialogResult = false; };
                    break;
                default:                            //YesNo
                    Result = MessageBoxResult.No;   //直接关闭时视为否定，避免误触发确认逻辑
                    YesButton.Visibility = Visibility.Visible;
                    YesButton.SetResourceReference(ContentControl.ContentProperty, "OkButton");
                    YesButton.IsDefault = true;
                    NoButton.Visibility = Visibility.Visible;
                    NoButton.SetResourceReference(ContentControl.ContentProperty, "CancelButton");
                    NoButton.IsCancel = true;
                    break;
            }
        }

        private void Yes_Click(object sender, RoutedEventArgs e) { Result = MessageBoxResult.Yes; DialogResult = true; }
        private void No_Click(object sender, RoutedEventArgs e) { Result = MessageBoxResult.No; DialogResult = false; }
        private void Ok_Click(object sender, RoutedEventArgs e) { Result = MessageBoxResult.OK; DialogResult = true; }

        /// <summary>
        /// 把原生 MessageBoxImage 映射为系统图标画在正文左侧。
        /// 写 switch 时必须知道 MessageBoxImage 有多个成员同值（实测编译报 CS0152）：
        /// Hand==Stop==Error==16、Question==32、Exclamation==Warning==48、Asterisk==Information==64，
        /// 同值成员并列当 case 标签会编译失败，故每个值只写一个名字。
        /// 图标属装饰性内容，取不到时静默降级为无图标，不能让一个装饰把整弹框顶掉。
        /// </summary>
        private void ApplyIcon(MessageBoxImage image)
        {
            System.Drawing.Icon ico;
            switch (image)
            {
                case MessageBoxImage.Error:       ico = System.Drawing.SystemIcons.Error; break;        // 亦覆盖同值的 Hand/Stop
                case MessageBoxImage.Question:    ico = System.Drawing.SystemIcons.Question; break;
                case MessageBoxImage.Warning:     ico = System.Drawing.SystemIcons.Exclamation; break;  // 亦覆盖同值的 Exclamation
                case MessageBoxImage.Information: ico = System.Drawing.SystemIcons.Information; break;  // 亦覆盖同值的 Asterisk
                default: return;                       // None 及未知值：不显图标
            }
            try
            {
                // SystemIcons.* 是进程级静态图标，句柄不归本类拥有，故只取像素、绝不 DestroyIcon
                IconImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                    ico.Handle, System.Windows.Int32Rect.Empty,
                    System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                IconImage.Visibility = Visibility.Visible;
            }
            catch { IconImage.Visibility = Visibility.Collapsed; }
        }

        //弹框锚点元素：非空时把对话框改定位到该元素中心（用于“提示应落在触发它的页面上”而非整个主窗口）。
        private FrameworkElement anchorElement;

        /// <summary>
        /// 以 anchor 为居中基准弹出对话框（anchor 为 null 时等同于 Show(owner,...)，仍按 owner 窗口居中）。
        /// 本窗口是 SizeToContent=WidthAndHeight，尺寸要到 ContentRendered 才确定，故重定位挂在那一刻。
        /// 坐标换算刻意走 PointToScreen + TransformFromDevice（物理像素→DIP）而不是 TranslatePoint：
        /// 后者相对 owner 的客户区原点，会再吃一个标题栏/边框的非客户区偏差（约 15px 偏下），
        /// 而 Window.Left/Top 用的是 DIP，与 PointToScreen 返回的物理像素不同口径，必须经 TransformFromDevice 转换。
        /// </summary>
        public static MessageBoxResult Show(Window owner, FrameworkElement anchor, string message, string caption, MessageBoxButton button)
        {
            return Show(owner, anchor, message, caption, button, MessageBoxImage.None);
        }

        /// <summary>带 image 实参的锚定重载：image 决定正文左侧的系统图标，None 则不显。</summary>
        public static MessageBoxResult Show(Window owner, FrameworkElement anchor, string message, string caption, MessageBoxButton button, MessageBoxImage image)
        {
            MessageDialog dlg = new MessageDialog(owner, message, caption, button, image);
            if (anchor != null)
            {
                dlg.anchorElement = anchor;
                // 本机实测(见录屏)：Opacity=0 + ContentRendered 重定位并不能藏住首帧——窗口仍以 CenterOwner 位置先画出(甚至出现内容未绘制的黑框)再跳到锚点。
                // 根治＝在首次绘制前就把窗口摆到锚点：SizeToContent 窗口 Show 前无最终尺寸，先强制一次布局量出 DesiredSize，
                // 用 Manual 定位把左上角摆到“锚点中心 − 半尺寸”，ShowDialog 首帧即落在锚点；显示后再用真实 ActualWidth/Height 精修到精确居中。
                dlg.WindowStartupLocation = WindowStartupLocation.Manual;
                dlg.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Point? pre = dlg.ComputeAnchorTopLeft(dlg.DesiredSize.Width, dlg.DesiredSize.Height);
                if (pre.HasValue)
                {
                    dlg.Left = pre.Value.X;
                    dlg.Top = pre.Value.Y;
                    dlg.ContentRendered += (s, e) => dlg.CenterToAnchor();   //用真实窗口尺寸精修(锚点已失效则内部保持不动)
                }
                else
                {
                    dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;   //锚点暂不可用：退回按 owner 居中(不跳动)
                }
            }
            dlg.ShowDialog();
            return dlg.Result;
        }

        /// <summary>把自身中心对齐到锚点元素中心(用真实 ActualWidth/Height 精修)；锚点不可用时保持已设位置。</summary>
        private void CenterToAnchor()
        {
            Point? tl = ComputeAnchorTopLeft(ActualWidth, ActualHeight);
            if (tl.HasValue) { Left = tl.Value.X; Top = tl.Value.Y; }
        }

        /// <summary>按锚点元素中心与给定的窗口宽高，算出窗口左上角(DIP)；锚点不可见/零尺寸/取不到呈现源时返回 null。</summary>
        private Point? ComputeAnchorTopLeft(double winW, double winH)
        {
            if (anchorElement == null || !anchorElement.IsVisible) return null;
            double w = anchorElement.ActualWidth, h = anchorElement.ActualHeight;
            if (w <= 0 || h <= 0) return null;
            var source = PresentationSource.FromVisual(anchorElement);
            if (source == null || source.CompositionTarget == null) return null;
            Point deviceCenter = anchorElement.PointToScreen(new Point(w / 2, h / 2));
            Point dipCenter = source.CompositionTarget.TransformFromDevice.Transform(deviceCenter);
            return new Point(dipCenter.X - winW / 2, dipCenter.Y - winH / 2);
        }

        /// <summary>以 owner 为居中基准弹出对话框，返回与 MessageBox 一致的结果枚举。</summary>
        public static MessageBoxResult Show(Window owner, string message, string caption, MessageBoxButton button)
        {
            return Show(owner, message, caption, button, MessageBoxImage.None);
        }

        /// <summary>
        /// 对齐原生 MessageBox.Show(owner,msg,caption,button,image) 签名的重载：image 会真的画成系统图标，
        /// 所以带 MessageBoxImage 的旧调用可以逐字换成 MessageDialog.Show，警示级别不丢。
        /// </summary>
        public static MessageBoxResult Show(Window owner, string message, string caption, MessageBoxButton button, MessageBoxImage image)
        {
            MessageDialog dlg = new MessageDialog(owner, message, caption, button, image);
            dlg.ShowDialog();
            return dlg.Result;
        }

        /// <summary>仅提示(确定按钮)的简化重载，标题取语言键 Prompt。</summary>
        public static MessageBoxResult Show(Window owner, string message)
        {
            return Show(owner, message, (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
        }
    }
}
