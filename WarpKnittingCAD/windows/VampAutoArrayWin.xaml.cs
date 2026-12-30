using ControlzEx.Theming;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data.Entity.Core.Common.CommandTrees.ExpressionBuilder;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Configuration;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using WarpKnittingCAD.JacTools;
using WarpKnittingCAD.pages;
using WarpKnittingCAD.Status;
using static System.Windows.Media.Imaging.WriteableBitmapExtensions;
//using System.Diagnostics.Metrics;
namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// VampAutoArrayWin.xaml 的交互逻辑
    /// </summary>
    public partial class VampAutoArrayWin : Window
    {
        WriteableBitmap rectBitmap = null;
        MainWindow mainWin = null;
        int leftRightSpace = 10;
        int upDownSpace = 10;
        int leftSideWidth = 30;
        int rightSideWidth = 30;
        int UpSideWidth = 30;
        int DownSideWidth = 30;
        int totalWidth = 1560;
        int rows = 2;           //行数
        int cols = 0;           //列数
        int validPixelCount = 0;      //保留的像素数
        private WriteableBitmap initBitmap1 = null;      //保留原始图形
        private WriteableBitmap initBitmap2 = null;     //保留原始图形
        private WriteableBitmap initBitmap3 = null;     //保留原始图形
        private WriteableBitmap initBitmap4 = null;     //保留原始图形

        //贾卡保存
        private WriteableBitmap JacRectBitmap1 = null;  //保留贾卡1选择图形
        private WriteableBitmap JacRectBitmap2 = null;  //保留贾卡2选择图形
        private WriteableBitmap JacRectBitmap3 = null;  //保留贾卡3选择图形
        Dictionary<string, int> keyValuePairs = new Dictionary<string, int>()
        {
            {"B", 1},
            {"C", 2},
            {"D", 3},
            {"E", 4},
            {"F", 5}
        };
        private int normalArrayCount = 0;          //正排方案的鞋面数量，供错位咬合方案比较占比
        private int normalArrayHeight = 0;         //正排方案的画布高度
        private int normalArrayColumns = 0;        //正排方案实际画出的列数
        private StaggeredLayout image3Layout = null; //图3最终采用的错排方案，null 表示回退正排
        private int normalReverseArrayCount = 0;   //正反排方案的鞋面数量
        private int normalReverseArrayHeight = 0;  //正反排方案的画布高度
        private int normalReverseArrayColumns = 0; //正反排方案实际画出的列数
        private int normalReverseArrayPitch = 0;   //正反排方案同列相邻排的实际层间距
        private int normalArrayPitch = 0;          //正排方案同列相邻排的实际层间距
        private int normalStepReverse = 0;         //图2 轮廓口径直接算出的列步距，供图4 作为标准步距基准
        private StaggeredLayout image4Layout = null; //图4最终采用的错排方案，null 表示回退正反排
        private WriteableBitmap layoutBitmap = null;
        private WriteableBitmap layoutBitmapSource = null;
        private readonly Dictionary<Tuple<WriteableBitmap, WriteableBitmap, int, LayoutClearance>, BitmapCollisionPair>
            collisionPairCache = new Dictionary<Tuple<WriteableBitmap, WriteableBitmap, int, LayoutClearance>, BitmapCollisionPair>();
        //十字判据的缓存：把“逐行水平”与“逐列垂直”两个判据对象合成一条，按图像对+水平间距复用。
        private readonly Dictionary<Tuple<WriteableBitmap, WriteableBitmap, int, LayoutClearance>, ClearanceGuard>
            crossPairCache = new Dictionary<Tuple<WriteableBitmap, WriteableBitmap, int, LayoutClearance>, ClearanceGuard>();
        WidthExtensionWindow widthExtensionWindow = null;
        /// <summary>
        /// 为 true 时允许 OnClosing 真正关闭（确认扩展后需关闭本窗并回到主界面）；
        /// 默认 false：OnClosing 取消关闭并 Hide，保留窗口复用。
        /// </summary>
        private bool _forceClose = false;

        #region 强制把主窗切回前台（绕过 SetForegroundWindow 前台锁）
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr ProcessId);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool SetActiveWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        private const int SW_RESTORE = 9;

        /// <summary>
        /// 关闭本活动窗口后，系统常把前台焦点判给上一个外部程序；
        /// 通过 AttachThreadInput 附加到当前前台线程，绕过前台锁把 CAD 主窗强制切回前台。
        /// </summary>
        private void ForceForegroundToMain()
        {
            try
            {
                if (mainWin == null) return;
                IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(mainWin).Handle;
                if (hwnd == IntPtr.Zero) return;
                if (IsIconic(hwnd)) ShowWindowAsync(hwnd, SW_RESTORE);
                IntPtr fore = GetForegroundWindow();
                uint foreTid = GetWindowThreadProcessId(fore, IntPtr.Zero);
                uint curTid = GetCurrentThreadId();
                if (fore != IntPtr.Zero && foreTid != curTid)
                {
                    AttachThreadInput(curTid, foreTid, true);
                    BringWindowToTop(hwnd);
                    SetForegroundWindow(hwnd);
                    SetActiveWindow(hwnd);
                    AttachThreadInput(curTid, foreTid, false);
                }
                else
                {
                    BringWindowToTop(hwnd);
                    SetForegroundWindow(hwnd);
                }
                mainWin.Activate();
            }
            catch { }
        }
        #endregion
        public VampAutoArrayWin(MainWindow mainWin)
        {
            InitializeComponent();
            //尺寸必须在 Owner/CenterOwner 定位之前定好，否则之后改大小窗口就不再居中
            FitWindowToWorkArea();
            this.mainWin = mainWin;
            //JacNum = mainWin.seleJacIndex;
            jacSelect.SelectedIndex = mainWin.seleJacIndex;         //Combox选中的
            this.Owner = mainWin;
            #region 只显示有的贾卡，没有的移除掉
            if (mainWin.jacBarNum == 2)
            {
                jacSelect.Items.RemoveAt(2);
            }
            if (mainWin.jacBarNum == 1)
            {
                jacSelect.Items.RemoveAt(2);
                jacSelect.Items.RemoveAt(1);
            }
            #endregion
            //不再给四幅图钉死Width/Height（原为totalWidth×totalWidth，导致窗体缩放时图片不跟随，
            //Uniform只能在固定盒子内部缩放）；尺寸全交给Stretch=Uniform自适应单元格，
            //滚轮缩放已改为RenderTransform相对倍率，两者互不干扰。
            //红框参数回显：上次记忆值同时覆盖控件与字段；无记录时一个控件都不碰，出厂表现逐字不变。
            //必须赶在下面 CreateRectImage/UpdateImage 之前——那两步吃的就是这些参数。
            ApplyStoredArrayParams();
            widthExtensionWindow = new WidthExtensionWindow(mainWin);
            //img = mainWin.totalViewBitmap;
            //Color blackColor = System.Windows.Media.Color.FromArgb(0, 0, 0, 0);
            //mainWin.excludeColors.Add(blackColor);
            //int count1 = 0, count2 = 0;
            if (mainWin.vampRect != null && mainWin.vampRect.Width > 0 && mainWin.vampRect.Height > 0)
            {
                validPixelCount = CreateRectImage(mainWin.writeableVamps[mainWin.seleJacIndex], mainWin.vampRect, mainWin.excludeColors);
                VampImage.Source = rectBitmap;
                UpdateImage();
            }
            else
            {
                MessageBox.Show((string)Application.Current.FindResource("ReqSelectShoe"));// MessageBox.Show("请先选择要自动排列的鞋面");
            }
            CreateCommand();
            // 严格模态：本窗可见期间锁主窗口交互，鞋样源数据(totalViewBitmap/选区/快照)不会被误改；
            // 隐藏(✕按钮走 OnClosing→Hide)与真关闭(双击写回路径 _forceClose)都必须解锁，否则主窗口永久禁用。
            this.IsVisibleChanged += VampWin_IsVisibleChanged;
            this.Closed += VampWin_Closed;
        }

        /// <summary>
        /// 窗口尺寸按显示器可用工作区的 80% 定，不再吃 XAML 里钉死的 1200×800。
        /// 每次打开都要重算（入口 VampAutoArray_Click 在 ShowDialog 之前调），因为本窗是复用实例：
        /// ✕ 只 Hide 不 Close，构造函数那一趟这辈子只跑一次，不重算就会带着上次的尺寸（甚至用户手拖的大小）出现。
        /// MinWidth/MinHeight 必须一起夹到不超过目标尺寸，否则设计下限 1180 会把 80% 直接顶掉
        /// （1024×768 的 80% 只有 819 宽）；顶部参数条已可横向滚动，窄于此值不会把右侧参数裁掉。
        /// 重定尺寸同时得重定位置（算法同 CenterOwner），否则复用 HWND 的窗口会把下半截落在屏外。
        /// </summary>
        internal void FitWindowToWorkArea()
        {
            Rect work = SystemParameters.WorkArea;              //已扣除任务栏，单位 DIP
            double w = Math.Max(640, Math.Round(work.Width * 0.8));
            double h = Math.Max(320, Math.Round(work.Height * 0.8));
            MinWidth = Math.Min(MinWidth, w);
            MinHeight = Math.Min(MinHeight, h);
            Width = w;
            Height = h;

            //尺寸重算了就得把位置也算一遍：✕ 只 Hide 不 Close，HWND 复用，而 WindowStartupLocation=CenterOwner
            //只在「首次显示」按当时尺寸定位一次。只改尺寸不改位置，上次被拖到角落再缩小的窗口，
            //这次按 80% 放大就会把右下半截推出屏幕（四宫格与贾卡下拉看不见也点不到）。
            Window host = Owner;
            if (host == null) return;       //构造函数那一趟在 L148 才挂 Owner，首帧交给 CenterOwner 定位即可
            //锚点取宿主窗口矩形本身（与 WPF 算 CenterOwner 的口径一致；最大化时 Left/Top 常为负，下面会夹回来）
            double anchorX = host.ActualWidth > 0 ? host.Left : work.Left;
            double anchorW = host.ActualWidth > 0 ? host.ActualWidth : work.Width;
            double anchorY = host.ActualHeight > 0 ? host.Top : work.Top;
            double anchorH = host.ActualHeight > 0 ? host.ActualHeight : work.Height;
            Left = anchorX + (anchorW - w) / 2.0;
            Top = anchorY + (anchorH - h) / 2.0;
            //夹取用的是「所有显示器拼起来的虚拟屏」而不是主屏 WorkArea：
            //夹 WorkArea 会把宿主在副屏的排版窗硬拽回主屏（副屏坐标常为负值或超出主屏右界，一夹就跳回去）。
            double vsL = SystemParameters.VirtualScreenLeft, vsT = SystemParameters.VirtualScreenTop;
            double vsR = vsL + SystemParameters.VirtualScreenWidth, vsB = vsT + SystemParameters.VirtualScreenHeight;
            Left = Math.Max(vsL, Math.Min(Left, vsR - w));
            Top = Math.Max(vsT, Math.Min(Top, vsB - h));
        }

        /// <summary>
        /// 标题栏只留关闭按钮：本窗已改真模态（入口 ShowDialog），owner 被 Win32 禁用，
        /// 一旦最小化就既点不到主窗、又因 ShowInTaskbar=False 没有任务栏入口，只能靠 Alt+Tab 捞回来。
        /// 但四幅预览图需要拖大看细节，所以不能动 ResizeMode（那会连拖边缩放一起失去），改走 IconHelper 清按钮位。
        /// 本窗 ✕ 走 Hide 复用实例，HWND 只在首次创建，故这里只跑一次即可，Hide→再 ShowDialog 不会丢样式。
        /// </summary>
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IconHelper.HideMinMaxButtons(this);         // 必须在这里：构造函数阶段 HWND 还没建
        }

        private void VampWin_IsVisibleChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
        {
            if (mainWin == null) return;
            if ((bool)e.NewValue)
            {
                // 从隐藏态被入口 Show 复用：主窗口在锁定期间可能已重新框选鞋面，按当前选区重取单元图再重排
                if (mainWin.vampRect != null && mainWin.vampRect.Width > 0 && mainWin.vampRect.Height > 0)
                {
                    //取整幅原图时必须把主体交给剪枝环节，否则选区两侧切到的相邻组织会留在预览上
                    validPixelCount = CreateRectImage(mainWin.totalViewBitmap, mainWin.vampRect, mainWin.excludeColors, GetSelectedVampBody());
                    VampImage.Source = rectBitmap;
                    UpdateImage();
                }
            }
            else
            {
                mainWin.IsEnabled = true;
                // ✕/ESC 走 OnClosing→Hide(复用非真关)时，OS 不一定把焦点还给 owner；延后一帧强制把主窗切回前台
                Dispatcher.BeginInvoke(new Action(() => ForceForegroundToMain()), System.Windows.Threading.DispatcherPriority.Background);
            }
        }

        private void VampWin_Closed(object sender, EventArgs e)
        {
            // 真关闭兜底解锁：若双击写回路径已把静态实例换成新窗，旧实例的 Closed 不能把主窗口误解锁
            if (mainWin != null && !ReferenceEquals(MainWindow.VampAutoArrayWin, this))
                mainWin.IsEnabled = true;

            // 真关闭后必须释放静态引用（2026-11-01 现场日志：15 条 InvalidOperationException，入口 Show 打在已关闭实例上）。
            // 本窗有两种关法：✕/ESC 走 OnClosing→Hide(可复用，不触发 Closed)；双击写回置 _forceClose 后 Close() 是真关。
            // 真关的 Window 不能再 Show()，而全仓唯一的赋值点在“新建”分支、没有任何置空点 ⇒ 字段永指死实例，
            // 于是入口每次命中 if(!=null)→Show()→抛→被 catch 吞，表现为“按钮点了没反应”，本进程内该功能永久失效只能重启。
            // 【零行为变动声明】① 只在字段确实指向本实例时置空，字段已被换成别的活实例时不碰（故绝不摘掉可用引用）；
            //   ② Hide 不进入本处理器，复用收益与“✕关闭再点不丢选区刷新”完全不变；
            //   ③ null 是字段声明时的初态、入口本就有 ==null 分支，置空后下次点击走的就是改版前就存在的 new 路径；
            //   ④ 上面的解锁判定读本语句之前的字段值，逐字不变。
            if (ReferenceEquals(MainWindow.VampAutoArrayWin, this))
                MainWindow.VampAutoArrayWin = null;
        }

        #region 红框参数持久化（上下/左右间隔、四向布边宽、花型总宽、排数、翻转方向）
        /// <summary>
        /// 排数值 → 下拉选中索引，与 Rows_SelectionChanged 里的 switch 互为逆映射（索引 0/1/2 → 1/2/4 排）。
        /// 认值不认索引：json 里存的是用户语义上的“几排”，将来增删档位只改这两处映射。
        /// </summary>
        private static int RowsIndexFromRows(int rowsValue)
        {
            switch (rowsValue)
            {
                case 1: return 0;
                case 4: return 2;
                default: return 1;           //2 排（出厂档）以及一切非法值都落到这里
            }
        }

        /// <summary>
        /// 构造期回显：把上次记忆的参数写进控件，同时写进同名 int 字段。
        /// 两边都必须写——出厂值原本硬写在 XAML 的 Text 与字段初始值两处（双真相源），
        /// 只改控件会让 TileImage 等直接读字段的路径继续拿出厂值，只改字段会让框里显示旧数字。
        /// Load 返回 null（没有记录或 json 坏了）时不碰任何控件，表现与加持久化之前一致。
        /// 赋 SelectedIndex 触发的 Rows_SelectionChanged 被其 rectBitmap==null 守卫挡住，不会在这里重排或反写盘；
        /// 赋 RadioButton.IsChecked 只走 Checked 事件、不触发 Click 处理器，同理。
        /// </summary>
        private void ApplyStoredArrayParams()
        {
            var p = WarpKnittingCAD.Util.VampArrayParamStore.Load();
            if (p == null) return;
            upDownSpace = p.UpDownSpace;              UpDownSpace.Text = p.UpDownSpace.ToString();
            leftRightSpace = p.LeftRightSpace;        LeftRightSpace.Text = p.LeftRightSpace.ToString();
            leftSideWidth = p.LeftSideWidth;          LeftSideWidth.Text = p.LeftSideWidth.ToString();
            rightSideWidth = p.RightSideWidth;        RightSideWidth.Text = p.RightSideWidth.ToString();
            UpSideWidth = p.UpSideWidth;              UpSideWid.Text = p.UpSideWidth.ToString();
            DownSideWidth = p.DownSideWidth;          DownSideWid.Text = p.DownSideWidth.ToString();
            totalWidth = p.TotalWidth;                TotalWidth.Text = p.TotalWidth.ToString();
            rows = p.Rows;                            Rows.SelectedIndex = RowsIndexFromRows(p.Rows);
            //同一 GroupName 的二选一：两边显式赋值，避免坏 json 让两个都不选中（那时排版会走 else 分支，与用户意图无关）
            VerticalFlip.IsChecked = p.IsVerticalFlip;
            HorizontalFlip.IsChecked = !p.IsVerticalFlip;
        }

        /// <summary>
        /// 采集面板上当前的红框参数。七个数字框以 TryParse 为准，解析不出就保留正在生效的字段值——
        /// 用户手抖留了空框或非法字符时，落盘的仍是这次排版真正用的数，不会把记忆“写坏”。
        /// </summary>
        private WarpKnittingCAD.Util.VampArrayParamData CaptureArrayParams()
        {
            var p = new WarpKnittingCAD.Util.VampArrayParamData
            {
                UpDownSpace = upDownSpace,
                LeftRightSpace = leftRightSpace,
                LeftSideWidth = leftSideWidth,
                RightSideWidth = rightSideWidth,
                UpSideWidth = UpSideWidth,
                DownSideWidth = DownSideWidth,
                TotalWidth = totalWidth,
                Rows = rows,
                IsVerticalFlip = VerticalFlip.IsChecked == true
            };
            int v;
            if (int.TryParse(UpDownSpace.Text, out v)) p.UpDownSpace = v;
            if (int.TryParse(LeftRightSpace.Text, out v)) p.LeftRightSpace = v;
            if (int.TryParse(LeftSideWidth.Text, out v)) p.LeftSideWidth = v;
            if (int.TryParse(RightSideWidth.Text, out v)) p.RightSideWidth = v;
            if (int.TryParse(UpSideWid.Text, out v)) p.UpSideWidth = v;
            if (int.TryParse(DownSideWid.Text, out v)) p.DownSideWidth = v;
            if (int.TryParse(TotalWidth.Text, out v)) p.TotalWidth = v;
            return p;
        }

        /// <summary>
        /// 改动即落盘（全局一份、整份覆盖写）。调用点只有三个收口：
        /// 刷新数据/参数框回车、换排数、切翻转——都是用户已经表达出“这组参数我要用”的时刻。
        /// “左右料/上下料”两框不参与：它们是排版算出来的只读显示值。
        /// </summary>
        private void SaveArrayParams()
        {
            WarpKnittingCAD.Util.VampArrayParamStore.Save(CaptureArrayParams());
        }
        #endregion

        private void CreateCommand()
        {
            RoutedCommand winESC = new RoutedCommand();
            winESC.InputGestures.Add(new KeyGesture(Key.Escape));

            CommandBindings.Add(new CommandBinding(winESC, Window_Close));
        }
        private void Window_Close(object sender, ExecutedRoutedEventArgs e)
        {
            //MainWindow.vampAutoArrayWin = null;
            this.Close();
        }
        private void ShowResult(int count1, int count2, int count3, int count4)
        {
            int vampHeight = (int)VampImage1.Source.Height;
            //图1 的层间距是 rectHeight+上下间隔，不是整幅花高；原先传 vampHeight+upDownSpace
            //会把余数段里本该计入的后续排全部抹掉，图1 的每1000横列鞋面数长期比图2 偏低。
            count1 = CalculateUniformCountIn1000Rows(count1, rows, vampHeight, UpSideWidth,
                normalArrayPitch > 0 ? normalArrayPitch : vampHeight + upDownSpace);
            count2 = CalculateUniformCountIn1000Rows(count2, rows, (int)VampImage2.Source.Height, UpSideWidth, normalReverseArrayPitch);

            //四幅图统一折算到页面设置的参考花宽，窄单元可按横向平铺倍数参与比较。
            int referenceWidth = Math.Max(1, totalWidth);
            count3 = image3Layout?.CountIn1000RowsAtWidth(referenceWidth, UpSideWidth) ?? count1;
            count4 = image4Layout?.CountIn1000RowsAtWidth(referenceWidth, UpSideWidth) ?? count2;

            //四个统计控件已由 Label 换成允许折行的 TextBlock（见 VampAutoArrayWin.xaml 状态条三列分栏），TextBlock 上没有 Content，赋值相应改为 .Text。
            Vamp1Result.Text = $"{Application.Current.FindResource("PatternHeight")}:{VampImage1.Source.Height * 2}  {Application.Current.FindResource("PatternWidth")}:{VampImage1.Source.Width}, " +
                $"  {Application.Current.FindResource("InTheory")}:{count1}{Application.Current.FindResource("Shoe")}/1000{Application.Current.FindResource("Rows")} {Math.Round(validPixelCount * count1 / 1000.0 / referenceWidth * 100, 0)}%";
            Vamp2Result.Text = $"{Application.Current.FindResource("PatternHeight")}:{VampImage2.Source.Height * 2}   {Application.Current.FindResource("PatternWidth")}:{VampImage2.Source.Width}," +
                $"  {Application.Current.FindResource("InTheory")}:{count2}{Application.Current.FindResource("Shoe")}/1000{Application.Current.FindResource("Rows")} {Math.Round(validPixelCount * count2 / 1000.0 / referenceWidth * 100, 0)}%";
            Vamp3Result.Text = $"{Application.Current.FindResource("PatternHeight")}:{VampImage3.Source.Height * 2}   {Application.Current.FindResource("PatternWidth")}:{VampImage3.Source.Width}, " +
                $"  {Application.Current.FindResource("InTheory")}:{count3}{Application.Current.FindResource("Shoe")}/1000{Application.Current.FindResource("Rows")} {Math.Round(validPixelCount * count3 / 1000.0 / referenceWidth * 100, 0)}%";
            Vamp4Result.Text = $"{Application.Current.FindResource("PatternHeight")}:{VampImage4.Source.Height * 2}   {Application.Current.FindResource("PatternWidth")}:{VampImage4.Source.Width}," +
                $"  {Application.Current.FindResource("InTheory")}:{count4}{Application.Current.FindResource("Shoe")}/1000{Application.Current.FindResource("Rows")} {Math.Round(validPixelCount * count4 / 1000.0 / referenceWidth * 100, 0)}%";

            //预览图与主画布比例对齐：主画布按横密/纵密(含 designRowCourse)对意匠格做了分轴缩放，
            //本窗预览原先按原始像素 1:1 画，缺这层换算 → 鞋样胖瘦与主图不协调。这里只加显示层
            //LayoutTransform，比值取主画布真实 ScaleX/ScaleY(未就绪回退密度公式)，不改 initBitmapN，导出仍为原始像素。
            ApplyDensityAspect();
        }

        /// <summary>
        /// 把主画布的密度分轴比例套到本窗四张预览图上，使鞋样观感与主图一致。
        /// 纯显示层 LayoutTransform，不影响排版数值、统计与导出位图（导出仍取原始 initBitmapN）。
        /// </summary>
        private void ApplyDensityAspect()
        {
            double ratio = 1.0;
            if (mainWin != null)
            {
                if (mainWin.st != null && mainWin.st.ScaleX > 0 && mainWin.st.ScaleY > 0)
                    ratio = mainWin.st.ScaleX / mainWin.st.ScaleY;                    //与主画布显示比例严格同源（含 designRowCourse 与实时缩放）
                else if (mainWin.horDensity > 0 && mainWin.verDensity > 0)
                    ratio = (double)mainWin.verDensity / ((double)mainWin.horDensity * Math.Max(1, mainWin.designRowCourse)); //回退：同 SetScaleRatio 公式
            }
            if (double.IsNaN(ratio) || double.IsInfinity(ratio) || ratio <= 0) ratio = 1.0;

            //LayoutTransform 参与布局，Stretch=Uniform 会在缩放后的槽位里适配，不会溢出邻格；
            //Freeze 后同一实例可安全共享给多个元素（未冻结的 Freezable 不能挂到两处）。
            var aspect = new System.Windows.Media.ScaleTransform(ratio, 1.0);
            aspect.Freeze();
            VampImage.LayoutTransform = aspect;   //右上角选区缩略图同口径（其 XAML 已去掉写死尺寸，靠 Uniform 填满 100×100 边框）
            VampImage1.LayoutTransform = aspect;
            VampImage2.LayoutTransform = aspect;
            VampImage3.LayoutTransform = aspect;
            VampImage4.LayoutTransform = aspect;
        }

        private void SelectVamp_Click(object sender, RoutedEventArgs e)
        {
            this.WindowState = WindowState.Minimized;
        }

        //totalBmpWidth为单个贾卡的扩展宽度，非双贾卡和三贾卡总拼接宽度
        private void SaveWriteableBitmapAsImage(WriteableBitmap writeableBitmap)
        {
            Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "PNG Image|*.png",
                Title = "保存 Image 文件",
                FileName = "image.png"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                using (var fileStream = new FileStream(saveFileDialog.FileName, FileMode.Create))
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(writeableBitmap));
                    encoder.Save(fileStream);
                }
            }
        }

        /// <summary>
        /// 保存为本地文件
        /// </summary>
        /// <param name="writeableBitmap"></param>
        /// <returns></returns>
        public BitmapImage ConvertWriteableBitmapToBitmapImage(WriteableBitmap writeableBitmap)
        {
            using (var memoryStream = new MemoryStream())
            {
                // 将 WriteableBitmap 编码为 PNG 格式并保存到 MemoryStream
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(writeableBitmap));
                encoder.Save(memoryStream);

                // 重置 MemoryStream 位置
                memoryStream.Position = 0;
                // 从 MemoryStream 创建 BitmapImage
                var bitmapImage = new BitmapImage();
                bitmapImage.BeginInit();
                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                bitmapImage.StreamSource = memoryStream;
                bitmapImage.EndInit();
                bitmapImage.Freeze(); // 冻结图像以提高性能

                return bitmapImage;
            }
        }
        private ImageSource ConvertToImageSource(System.Drawing.Image image)
        {
            using (var memoryStream = new MemoryStream())
            {
                image.Save(memoryStream, System.Drawing.Imaging.ImageFormat.Png);
                memoryStream.Position = 0;

                var bitmapImage = new BitmapImage();
                bitmapImage.BeginInit();
                bitmapImage.StreamSource = memoryStream;
                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                bitmapImage.EndInit();
                bitmapImage.Freeze(); // 冻结图像以提高性能

                return bitmapImage;
            }
        }
        /// <summary>
        /// 创建用于复制的矩形区域，排除指定颜色；末尾剪掉“从选取框边切进来的相邻组织”，框内孤岛保留（见 TrimOutsideMainBody）。
        /// bodySource：主体来源图（点选泛洪结果，选区矩形内 alpha≠0 的像素即本次鞋样）；
        /// 不传时默认拿 sourceImage 自己当主体（源本身就是泛洪图时单元图上只有主体，剪枝为 no-op，但掩码仍约束补回范围）。
        /// </summary>
        /// <param name="sourceImage"></param>
        /// <param name="rect"></param>
        /// <param name="colorList"></param>
        private int CreateRectImage(BitmapSource sourceImage, System.Drawing.Rectangle rect, List<Color> colorList, BitmapSource bodySource = null)
        {
#if ENABLE_DEBUG
            if (sourceImage == null) { Probe.Info("[VampArray][选区] CreateRectImage：sourceImage=null，直接返回 0（rectBitmap 保持上一轮的值）"); return 0; }
#else
            if (sourceImage == null) return 0;
#endif
            int sourceWidth = (int)sourceImage.PixelWidth;
            int sourceHeight = (int)sourceImage.PixelHeight;
            // 获取矩形区域的宽度和高度
            int rectWidth = (int)rect.Width;
            int rectHeight = (int)rect.Height;
            // ---- 临时只读取证（查“没框选直接点 Auto 会不会卡死”）：只打日志，不改任何判断与流程，查完即删 ----
            // 本文件全部 [选区] 埋点都圈在 ENABLE_DEBUG 里（宏只在 csproj 的 Debug 配置定义），发版包不参与编译。
#if ENABLE_DEBUG
            Probe.Info("[VampArray][选区] CreateRectImage 进入：源={SW}x{SH} 选区=({RX},{RY},{RW},{RH})",
                sourceWidth, sourceHeight, rect.X, rect.Y, rectWidth, rectHeight);
#endif

            // 创建一个 WriteableBitmap 来存储矩形区域
            rectBitmap = new WriteableBitmap(rectWidth, rectHeight, sourceImage.DpiX, sourceImage.DpiY, sourceImage.Format, null);
            layoutBitmap = null;
            layoutBitmapSource = null;
            collisionPairCache.Clear();
            crossPairCache.Clear();
            rectBitmap.Lock();
#if ENABLE_DEBUG
            Probe.Info("[VampArray][选区] rectBitmap 已 Lock（{BW}x{BH}），准备 CopyPixels", rectBitmap.PixelWidth, rectBitmap.PixelHeight);
#endif
            switch (mainWin.seleJacIndex)
            {
                case 0:
                    JacRectBitmap1 = rectBitmap;
                    break;
                case 1:
                    JacRectBitmap2 = rectBitmap;
                    break;
                case 2:
                    JacRectBitmap3 = rectBitmap;
                    break;
                default:
                    break;
            }
            // 复制矩形区域并排除指定颜色
            byte[] pixels = new byte[rectBitmap.BackBufferStride * rectHeight];
            try
            {
                sourceImage.CopyPixels(
                    new Int32Rect((int)rect.X, (int)rect.Y, rectWidth, rectHeight),
                    pixels,
                    rectBitmap.BackBufferStride,
                    0);
            }
            catch (ArgumentException)
            {
#if ENABLE_DEBUG
                Probe.Info("[VampArray][选区] CopyPixels 抛 ArgumentException：选区越界，这里 return 0 且 rectBitmap 仍保持 Locked（未 Unlock）");
#endif
                return 0;
            }

            validPixelCount = 0;
            for (int y = 0; y < rectHeight; y++)
            {
                for (int x = 0; x < rectWidth; x++)
                {
                    // 计算当前像素在 pixels 数组中的索引（ARGB 格式，每像素4字节）
                    int index = y * rectBitmap.BackBufferStride + x * 4;
                    // 提取 R、G、B、A 通道值
                    byte r = pixels[index];
                    byte g = pixels[index + 1];
                    byte b = pixels[index + 2];
                    byte a = pixels[index + 3];
                    // 组合成 Color 对象
                    Color pixelColor = Color.FromArgb(a, r, g, b);
                    // 若颜色不在排除列表中，则保留该像素
                    if (!colorList.Contains(pixelColor))
                    {
                        // 将像素数据复制到 rectBitmap 的后备缓冲区
                        Marshal.Copy(
                            pixels,                         // 源内存地址（pixels 数组）
                            y * rectBitmap.BackBufferStride + x * 4,        // 源偏移量（当前像素位置）
                            rectBitmap.BackBuffer + y * rectBitmap.BackBufferStride + x * 4,    // 目标内存地址（rectBitmap 缓冲区）
                            4);                             // 复制字节数（每像素4字节）
                        validPixelCount++;
                    }
                }
            }

            rectBitmap.AddDirtyRect(new Int32Rect(0, 0, rectWidth, rectHeight));
            rectBitmap.Unlock();
#if ENABLE_DEBUG
            Probe.Info("[VampArray][选区] CreateRectImage：已 Unlock，接下来进 TrimOutsideMainBody 泛洪");
#endif
            //统一在出口剪枝：不管取的是泛洪图还是整幅原图，从框边切进来的相邻组织都不允许留在单元图上（四宫格预览与导出同受约束）。
            TrimOutsideMainBody(bodySource ?? sourceImage, rect);
            VampImage.Source = rectBitmap;
#if ENABLE_DEBUG
            Probe.Info("[VampArray][选区] CreateRectImage 正常出口：泛洪与缩略图赋值都走完了，validPixelCount={N}", validPixelCount);
#endif
            //DrawMethods.SaveWritebitmap(rectBitmap, "D:\\TestPic\\rectBitmap.png");
            return validPixelCount;
        }
        /// <summary>
        /// 导出前把被泛洪漏掉的孤立色块(如红十字标记)补回单元图：
        /// 底图仍是本贾卡自己的泛洪结果(各贾卡配色不被污染)，
        /// 仅补 rectBitmap 上透明(泛洪未到达)且全视图同位置非排除色的像素，鞋面连通区一字不动。
        /// </summary>
        private void OverlayIsolatedPixels()
        {
            var full = mainWin.totalViewBitmap;
            if (full == null || rectBitmap == null) return;
            if (mainWin.vampRect == null || mainWin.vampRect.Width <= 0 || mainWin.vampRect.Height <= 0) return;
            int rectWidth = rectBitmap.PixelWidth;
            int rectHeight = rectBitmap.PixelHeight;
            byte[] src;
            try
            {
                src = new byte[rectWidth * 4 * rectHeight];
                full.CopyPixels(new Int32Rect((int)mainWin.vampRect.X, (int)mainWin.vampRect.Y, rectWidth, rectHeight), src, rectWidth * 4, 0);
            }
            catch (ArgumentException)
            {
                return;     //选区越界：不补，维持原泛洪导出结果
            }
            byte[] dst = new byte[rectWidth * 4 * rectHeight];
            rectBitmap.CopyPixels(dst, rectWidth * 4, 0);
            bool changed = false;
            var excl = mainWin.excludeColors;
            for (int y = 0; y < rectHeight; y++)
            {
                for (int x = 0; x < rectWidth; x++)
                {
                    int p = (y * rectWidth + x) * 4;
                    if (dst[p + 3] != 0) continue;          //连通区已有像素：不动
                    //只补“走不到框边”的孤岛：TrimOutsideMainBody 算出的“从框边切进来的其它组织”一律不补，
                    //否则相邻复制单元被选区切到的两侧组织会被当成孤岛重新填回来。
                    if (_outsideBodyMask != null && _outsideBodyMask.Length == rectWidth * rectHeight
                        && _outsideBodyMask[y * rectWidth + x]) continue;
                    //通道序与 CreateRectImage 同款读法，保证排除色判定口径一致
                    Color c = Color.FromArgb(src[p + 3], src[p], src[p + 1], src[p + 2]);
                    if (excl.Contains(c)) continue;         //背景排除色：继续留透明
                    dst[p] = src[p]; dst[p + 1] = src[p + 1]; dst[p + 2] = src[p + 2]; dst[p + 3] = src[p + 3];
                    validPixelCount++;
                    changed = true;
                }
            }
            if (changed)
                rectBitmap.WritePixels(new Int32Rect(0, 0, rectWidth, rectHeight), dst, rectWidth * 4, 0);
        }

        //与 rectBitmap 等大的“从框边切进来的其它组织”标记，由 TrimOutsideMainBody 每次重算并缓存，供 OverlayIsolatedPixels 复用（同一张图只泛洪一遍）。
        private bool[] _outsideBodyMask = null;

        /// <summary>
        /// 把单元图上“从选取框边切进来的相邻组织”清成透明，框内的孤岛一律不动（用户 2026-11-12 规格：框内孤岛要留、框外不要留）。
        /// 三分类：主体 = bodySource 在选区矩形内 alpha≠0 的像素（AutoSelectVamp1 以 0 号色为墙泛洪而来，天然只含点选的那只鞋）；
        ///          背景 = 全视图同位置的颜色命中 excludeColors（0 号色）；其余 = 其它组织（既不是主体也不是背景）。
        /// 判据是“能不能从框边走过来”：从矩形四边入水做四向泛洪，水只能穿过“其它组织”——主体和 0 号色背景都是墙。
        ///   走得到的 = 相邻复制单元被选区从框边切到的两侧碎片 → 清透明；
        ///   走不到的 = 被主体或 0 号色围在框内的孤岛（如图案里的红十字）→ 原样保留，导出时也照样补回。
        /// 上一版把墙只设成“主体”，让水顺着 0 号色背景一路淹到孤岛，于是孤岛被误判成框外清掉；本版把 0 号色也当墙。
        /// 掩码同时缓存给 OverlayIsolatedPixels，使“补回孤岛”只发生在这些走不到的孤岛里。
        /// </summary>
        private void TrimOutsideMainBody(BitmapSource bodySource, System.Drawing.Rectangle rect)
        {
            _outsideBodyMask = null;
            if (rectBitmap == null || bodySource == null) return;
            int w = rectBitmap.PixelWidth, h = rectBitmap.PixelHeight;
            if (w <= 0 || h <= 0) return;
            if (mainWin.totalViewBitmap == null) return;
            byte[] body;
            byte[] full;      //全视图同区域：只用来认“0 号色背景”这道墙，不参与写图
            try
            {
                body = new byte[w * 4 * h];
                bodySource.CopyPixels(new Int32Rect((int)rect.X, (int)rect.Y, w, h), body, w * 4, 0);
                full = new byte[w * 4 * h];
                mainWin.totalViewBitmap.CopyPixels(new Int32Rect((int)rect.X, (int)rect.Y, w, h), full, w * 4, 0);
            }
            catch (ArgumentException)
            {
                return;     //选区越界：不剪，维持原单元图
            }
            int n = w * h;
            bool[] isBody = new bool[n];
            bool[] passable = new bool[n];    //水能走的像素 = 其它组织；主体与 0 号色背景都算墙
            var excl = mainWin.excludeColors;
            for (int i = 0; i < n; i++)
            {
                int p = i * 4;
                isBody[i] = body[p + 3] != 0;                 //泛洪未写入处 alpha 恒为 0
                //通道序与 CreateRectImage 同款读法，保证排除色判定口径一致
                Color c = Color.FromArgb(full[p + 3], full[p], full[p + 1], full[p + 2]);
                passable[i] = !isBody[i] && !excl.Contains(c);
            }
            //从矩形四边入水的四向泛洪，水只能穿过“其它组织”，既穿不过鞋样主体，也穿不过 0 号色背景
            bool[] outside = new bool[n];
            Stack<int> flood = new Stack<int>(n);
            void Push(int idx)
            {
                if (idx < 0 || idx >= n || !passable[idx] || outside[idx]) return;
                outside[idx] = true;
                flood.Push(idx);
            }
            for (int x = 0; x < w; x++) { Push(x); Push((h - 1) * w + x); }
            for (int y = 0; y < h; y++) { Push(y * w); Push(y * w + w - 1); }
            while (flood.Count > 0)
            {
                int idx = flood.Pop();
                int x = idx % w, y = idx / w;
                if (x > 0) Push(idx - 1);
                if (x < w - 1) Push(idx + 1);
                if (y > 0) Push(idx - w);
                if (y < h - 1) Push(idx + w);
            }
            byte[] dst = new byte[n * 4];
            rectBitmap.CopyPixels(dst, w * 4, 0);
            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                if (!outside[i]) continue;
                int p = i * 4;
                if (dst[p + 3] == 0) continue;              //本来就透明
                dst[p] = 0; dst[p + 1] = 0; dst[p + 2] = 0; dst[p + 3] = 0;
                validPixelCount--;                          //剪掉的不算有效像素，否则“理论只数”会虚高
                changed = true;
            }
            if (changed)
                rectBitmap.WritePixels(new Int32Rect(0, 0, w, h), dst, w * 4, 0);
            _outsideBodyMask = outside;
        }

        //取“本次点选的鞋样主体图”；主窗口未选或索引越界时返回 null（此时不剪枝，维持原行为，不拿别的贾卡顶）。
        private WriteableBitmap GetSelectedVampBody()
        {
            int idx = mainWin.seleJacIndex;
            if (mainWin.writeableVamps == null || idx < 0 || idx >= mainWin.writeableVamps.Count) return null;
            return mainWin.writeableVamps[idx];
        }

        //四幅图统一使用不透明轮廓的外接框作为排版单元，布边和鞋面间距都相对真实花型边缘计算。
        private WriteableBitmap GetLayoutBitmap()
        {
            if (rectBitmap == null) return null;
            if (layoutBitmap == null || !ReferenceEquals(layoutBitmapSource, rectBitmap))
            {
                layoutBitmapSource = rectBitmap;
                layoutBitmap = CropToOpaqueBounds(rectBitmap, GetOpaqueData(rectBitmap).Bounds);
                collisionPairCache.Clear();
                crossPairCache.Clear();
            }
            return layoutBitmap;
        }

        //花宽只有一个来源：文本框当前值，解析失败或非法时退回字段（即上一次生效的值）。
        //原先四个 Tile 方法各读各的——两处 int.Parse、两处 TryParse，而 UpdateImage 又用字段 totalWidth，
        //清空文本框会让 int.Parse 直接抛 FormatException；改完宽没按回车则会出现按旧花宽授权列数、按新花宽落笔。
        private int ResolveFlowerWidth()
        {
            int width;
            string text = TotalWidth.Text == null ? string.Empty : TotalWidth.Text.Trim();
            if (int.TryParse(text, out width) && width > 0) return width;
            return totalWidth > 0 ? totalWidth : 1;
        }

        #region 排版列数与居中的唯一口径（四张图共用）
        /// <summary>
        /// 定稿顺序里“② 列数定稿 → ③ 居中定稿”这一段，四张预览图/导出底图共用，避免各图各写一套算子。
        /// 调用前提：step 必须是**最终生效**的步距（图3/图4使用为多排一列反推的咬合步距），
        /// 否则居中标尺与循环实际行距不同源——这正是图2/图4 实测偏左 96px、下留白多 6px 的由来。
        /// nCols 返回的就是循环真正会画出的列数：maxFit 已保证 left+(n-1)*step+鞋宽 不越右布边，
        /// 故各图循环里那条 `x + rectWidth + rightSideWidth > targetWidth → break` 退为保险，不再改变居中基准。
        /// left 是“内容包络宽 (n-1)*step+鞋宽”在扣除左右布边的**可画区内**居中的结果：
        /// 左右布边相等时与旧“整幅中点”写法同值；不等时以可画区中点为准，且永不向左布边以下退化。
        /// </summary>
        private static void SolveArrayCenter(int targetWidth, int rectWidth, int step, int capCols,
            int leftSideWidth, int rightSideWidth, out int nCols, out int left)
        {
            //step<=0 只在左右间隔被算成小于负鞋宽这类退化数据时出现，此时不参与整除，直接按一列处理
            int maxFit = step > 0 ? (targetWidth - leftSideWidth - rightSideWidth - rectWidth) / step + 1 : 1;
            if (maxFit < 1) maxFit = 1;
            nCols = Math.Min(capCols, maxFit);
            if (nCols < 1) nCols = 1;
            int contentWidth = (nCols - 1) * step + rectWidth;                   //内容包络宽，不是 step*nCols（那会多算一份间隔）
            left = leftSideWidth + (targetWidth - leftSideWidth - rightSideWidth - contentWidth) / 2;
            if (left < leftSideWidth) left = leftSideWidth;                       //可画区本身放不下时退回贴左布边，与改版前行为一致
        }

        //普通排版按预览图整体纵向平铺；余数高度内只要某一排已经进入，就计入该排的鞋面数量。
        private static int CalculateUniformCountIn1000Rows(int count, int rows, int imageHeight, int topSideWidth, int layerPitch)
        {
            if (count <= 0 || rows <= 0 || imageHeight <= 0) return 0;
            int columns = count / rows;
            int fullTiles = 1000 / imageHeight;
            int remainder = 1000 % imageHeight;
            int result = fullTiles * count;
            for (int row = 0; row < rows; row++)
            {
                if (topSideWidth + row * layerPitch < remainder) result += columns;
            }
            return result;
        }

        //纵向错列按奇偶列各自的实际层位置统计，避免用总 count/2 近似奇数列或忽略偏移/上下布边。
        private static int CalculateInterlockedCountIn1000Rows(
            int evenColumns, int oddColumns, int evenLayers, int oddLayers,
            int imageHeight, int topSideWidth, int oddOffset, int evenOffset,
            int evenPitch, int oddPitch)
        {
            int count = evenColumns * evenLayers + oddColumns * oddLayers;
            if (count <= 0 || imageHeight <= 0) return 0;
            int fullTiles = 1000 / imageHeight;
            int remainder = 1000 % imageHeight;
            int result = fullTiles * count;
            for (int row = 0; row < evenLayers; row++)
            {
                if (topSideWidth + evenOffset + row * evenPitch < remainder) result += evenColumns;
            }
            for (int row = 0; row < oddLayers; row++)
            {
                if (topSideWidth + oddOffset + row * oddPitch < remainder) result += oddColumns;
            }
            return result;
        }

        private readonly struct LayoutClearance : IEquatable<LayoutClearance>
        {
            public readonly int Horizontal;
            public readonly int Vertical;

            public LayoutClearance(int horizontal, int vertical)
            {
                Horizontal = Math.Max(0, horizontal);
                Vertical = Math.Max(0, vertical);
            }

            public bool Equals(LayoutClearance other)
            {
                return Horizontal == other.Horizontal && Vertical == other.Vertical;
            }

            public override bool Equals(object obj)
            {
                return obj is LayoutClearance other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (Horizontal * 397) ^ Vertical;
                }
            }
        }

        private sealed class StaggeredLayout
        {
            public int TargetWidth;
            public int Columns;
            public int Left;
            public int Step;
            public int OddOffset;
            public int EvenOffset;    //偶数列纵向相位：>0 表示偶数列整体下移，等价于奇数列相对上移（图4 反向半层互锁用）
            public int OddShift;      //奇数列整体额外的水平偏移：偶→奇间隙 = Step+OddShift，奇→偶间隙 = Step-OddShift
            public int OddLayerShift; //奇数层整列额外的水平偏移：让同列上下两层斜向嵌套，换取更小的层间距
            public int EvenPitch;
            public int OddPitch;
            public int EvenLayers;
            public int OddLayers;
            public int TargetHeight;

            public int Count
            {
                get
                {
                    int evenColumns = (Columns + 1) / 2;
                    int oddColumns = Columns / 2;
                    return evenColumns * EvenLayers + oddColumns * OddLayers;
                }
            }

            public int CountIn1000Rows(int topSideWidth)
            {
                return CalculateInterlockedCountIn1000Rows(
                    (Columns + 1) / 2, Columns / 2, EvenLayers, OddLayers,
                    TargetHeight, topSideWidth, OddOffset, EvenOffset, EvenPitch, OddPitch);
            }

            //把更窄的花型重复单元折算回同一参考花宽，避免“单元变窄但只数减少”被误判为无收益。
            public int CountIn1000RowsAtWidth(int referenceWidth, int topSideWidth)
            {
                if (referenceWidth <= 0 || TargetWidth <= 0) return 0;
                int unitCount = CountIn1000Rows(topSideWidth);
                if (unitCount <= 0) return 0;
                double scale = (double)referenceWidth / TargetWidth;
                return Math.Max(unitCount,
                    (int)Math.Round(unitCount * scale, MidpointRounding.AwayFromZero));
            }

            //列起点统一从这里取，保证奇偶不等间距时渲染与碰撞校验用的是同一套几何。
            public int GetColumnX(int column)
            {
                return Left + column * Step + (column % 2 == 1 ? OddShift : 0);
            }

            //列偏移与层偏移在这里合成。渲染、整版校验必须共用它，否则可能校验通过而画出来重叠。
            public int GetCellX(int column, int layer)
            {
                return GetColumnX(column) + (layer % 2 == 1 ? OddLayerShift : 0);
            }
        }

        //判断错排是否处于“半层互锁”相位：奇/偶两组列纵向错开约半个层间距，
        //使“每列 rows 层”在画面上读成 2×rows 排（如 2 排看着像 4 排）。容差取 pitch 的 ±25%。
        private static bool IsHalfPhaseInterlock(StaggeredLayout layout)
        {
            if (layout == null || layout.EvenPitch <= 0) return false;
            int phase = Math.Abs(layout.OddOffset - layout.EvenOffset);
            double ratio = (double)phase / layout.EvenPitch;
            return ratio >= 0.25 && ratio <= 0.75;
        }

        //把半层互锁的重复单元折回一个互锁周期：每列层数 rows→rows/2，只保留视觉 rows 排。
        //列数/步距/相位/层间距全部沿用，仅重算层数与花高；渲染与导出据此图同源，天然同步。
        private StaggeredLayout CollapseToInterlockPeriod(StaggeredLayout src, int rectHeight, int rows)
        {
            if (src == null || rows < 2) return null;
            int layers = rows / 2;
            if (layers < 1) return null;
            int evenExtent = src.EvenOffset + (layers - 1) * src.EvenPitch;
            int oddExtent = src.OddOffset + (layers - 1) * src.OddPitch;
            return new StaggeredLayout
            {
                TargetWidth = src.TargetWidth,
                Columns = src.Columns,
                Left = src.Left,
                Step = src.Step,
                OddOffset = src.OddOffset,
                EvenOffset = src.EvenOffset,
                OddShift = src.OddShift,
                OddLayerShift = src.OddLayerShift,
                EvenPitch = src.EvenPitch,
                OddPitch = src.OddPitch,
                EvenLayers = layers,
                OddLayers = layers,
                TargetHeight = UpSideWidth + Math.Max(evenExtent, oddExtent) + rectHeight + DownSideWidth
            };
        }

        private static bool IsBetterStaggeredLayout(
            StaggeredLayout candidate, StaggeredLayout current, int topSideWidth)
        {
            if (candidate == null) return false;
            if (current == null) return true;
            if (candidate.TargetWidth <= 0) return false;
            if (current.TargetWidth <= 0) return true;

            //错层主要评价同花宽内的鞋面密度，目标宽度不同也不能只比较单元内只数。
            long occupancyCompare =
                (long)candidate.CountIn1000Rows(topSideWidth) * current.TargetWidth -
                (long)current.CountIn1000Rows(topSideWidth) * candidate.TargetWidth;
            if (occupancyCompare != 0) return occupancyCompare > 0;
            long heightCompare =
                (long)candidate.Count * current.TargetHeight -
                (long)current.Count * candidate.TargetHeight;
            if (heightCompare != 0) return heightCompare > 0;
            if (candidate.Columns != current.Columns) return candidate.Columns > current.Columns;
            if (candidate.TargetWidth != current.TargetWidth)
                return candidate.TargetWidth < current.TargetWidth;
            return candidate.Step < current.Step;
        }

        //列数优先的纵向错列搜索：花宽固定为 targetWidth，从“比基准多一列”起逐档往上试。
        //每个列数都取它允许的最大步距 StepForColumns(columns)，错开量取该步距下最矮的安全值；
        //错列会把花高拉长 offset，但花高允许改变，只要多塞的列把面积密度抬上去就值得采用。
        //可行性随列数增加而转差，先二分找出可行上限，再从上限向下比若干档密度取最优。
        //allowOddShift：仅当相邻列图形不互为镜像时才打开，否则奇偶间隙不等价不会带来新解。
        private StaggeredLayout SolveColumnInterlock(
            int targetWidth, int rectWidth, int rectHeight, int baselineColumns,
            int span, int minimumStep, int standardStep, int leftSideWidth, int rightSideWidth,
            LayoutClearance clearance, int minLayerPitch, int rows, WriteableBitmap[] cellImages,
            string source, bool allowOddShift, int layerShift, bool allowHalfGrid = false)
        {
            const int DensityProbeCount = 6;            //从可行上限向下比密度的档数
            if (rows <= 0 || span < minimumStep) return null;

            int lowColumns = baselineColumns + 1;
            int highColumns = span / minimumStep + 1;   //再挤也不过是每列只留最小间隔
            if (highColumns < lowColumns) return null;

            var solved = new Dictionary<int, StaggeredLayout>();
            StaggeredLayout SolveForColumns(int columns)
            {
                StaggeredLayout cached;
                if (solved.TryGetValue(columns, out cached)) return cached;
                int step = StepForColumns(columns, span, standardStep);
                int actualColumns;
                int left;
                SolveArrayCenter(targetWidth, rectWidth, step, columns,
                    leftSideWidth, rightSideWidth, out actualColumns, out left);
                StaggeredLayout result = SolveColumnInterlockAtStep(
                    targetWidth, rectWidth, rectHeight, actualColumns, step, left,
                    clearance, minLayerPitch, rows, cellImages, layerShift, allowHalfGrid);
                solved[columns] = result;
                return result;
            }

            int largestFeasible = 0;
            int probeLow = lowColumns;
            int probeHigh = highColumns;
            while (probeLow <= probeHigh)
            {
                int columns = probeLow + (probeHigh - probeLow) / 2;
                if (SolveForColumns(columns) != null)
                {
                    largestFeasible = columns;
                    probeLow = columns + 1;
                }
                else
                {
                    probeHigh = columns - 1;
                }
            }
            //诊断：回退到底是“挤不出列”还是“花高付不起”，看这两个数和下面的候选详情。
            Probe.Debug("[VampArray] {Source} 错列搜索：基准列数={Base} 理论上限={High} 可行最大列数={Feasible} span={Span} minimumStep={MinStep}",
                source, baselineColumns, highColumns, largestFeasible, span, minimumStep);
            //等间距一列都争不到时不能直接收工，下面的“奇偶间隙不等”阶段正是为这种情况准备的，
            //因此这里不提前 return；best 为空时 Δ 阶段会从“基准列数 + 1”开始尝试。
            //列数越多步距越紧、需要的错开量也越大，面积密度未必单调，故从上限向下逐档比。
            StaggeredLayout best = null;
            int stopColumns = Math.Max(lowColumns, largestFeasible - DensityProbeCount + 1);
            for (int columns = largestFeasible; columns >= stopColumns; columns--)
            {
                StaggeredLayout candidate = SolveForColumns(columns);
                if (candidate != null)
                {
                    Probe.Debug("[VampArray] {Source} 候选：列数={Columns} step={Step} 错开量={Offset} 层间距={EvenPitch}/{OddPitch} 层偏移={LayerShift} 花高={Height} 每千行鞋面={Per1000}",
                        source, columns, candidate.Step, candidate.OddOffset, candidate.EvenPitch,
                        candidate.OddPitch, candidate.OddLayerShift, candidate.TargetHeight, candidate.CountIn1000Rows(UpSideWidth));
                }
                if (IsBetterStaggeredLayout(candidate, best, UpSideWidth)) best = candidate;
            }

            //等间距争不到的那一列，再给“奇偶间隙不等”一次机会：180° 互补轮廓左右两侧的接触形状
            //不同（鞋头侧挤得进、鞋跟侧挤不进），把同一份宽度在两侧之间重新分配才可能多塞一列。
            //只对“当前列数 +1/+2”做，且一旦不划算就停，避免把搜索维度铺开。
            int shiftBaseColumns = best != null ? best.Columns : baselineColumns;
            for (int columns = shiftBaseColumns + 1;
                allowOddShift && columns <= highColumns && columns <= shiftBaseColumns + 2; columns++)
            {
                StaggeredLayout shifted = SolveColumnInterlockWithOddShift(
                    targetWidth, rectWidth, rectHeight, columns, span, minimumStep, standardStep,
                    leftSideWidth, rightSideWidth, clearance, minLayerPitch, rows, cellImages,
                    source, layerShift);
                if (shifted == null) break;
                if (!IsBetterStaggeredLayout(shifted, best, UpSideWidth)) break;
                best = shifted;
            }
            return best;
        }

        //奇偶间隙不等的错列：偶→奇 = step+oddShift，奇→偶 = step-oddShift，两者之和仍是 2*step，
        //所以列数与花宽的换算不变，只是把同一份宽度在两侧之间重新分配。
        //错开量按粗扫 + 就地回探取最小可行值，层间距固定取物理下界（轮廓高+上下间隔），
        //跨行互锁与横纵平铺接缝全交给整版校验裁决，不再在这里开第二套解析估计。
        private StaggeredLayout SolveColumnInterlockWithOddShift(
            int targetWidth, int rectWidth, int rectHeight, int columns, int span,
            int minimumStep, int standardStep, int leftSideWidth, int rightSideWidth,
            LayoutClearance clearance, int minLayerPitch, int rows, WriteableBitmap[] cellImages,
            string source, int layerShift)
        {
            if (columns <= 1 || rows <= 0 || cellImages == null) return null;
            int step = StepForColumns(columns, span, standardStep);
            if (step < minimumStep) return null;

            int drawableWidth = span + rectWidth;
            int baseContentWidth = (columns - 1) * step + rectWidth;
            bool lastColumnOdd = columns % 2 == 0;          //末列下标为 columns-1，奇数列会跟着右移
            int maxOffset = Math.Min(minLayerPitch,
                rectHeight * 2 + Math.Max(clearance.Horizontal, clearance.Vertical) - 2);
            //oddShift 上限取半个步距：再大就是把奇偶列整体调换，不产生新排布。
            //分三档就够覆盖“松一点/紧一点”两个方向，档位再多只是成倍放大碰撞判定次数。
            int maxShift = Math.Max(1, step / 2);
            int unit = Math.Max(1, maxShift / 3);
            //错开量粗扫格数控制在 32 以内，且每格内只回探至多 7 像素，
            //防止每改一次参数都要重跑上万次碰撞判定。
            int stride = Math.Max(4, maxOffset / 32);
            const int FineProbeRange = 6;
            //同排咬合通过后，跨行互锁往往还要把层间距抬高一点。下界是物理最小值（轮廓高+上下间隔），
            //往上逐格试到整版校验通过为止；超出预算就当作这一档不划算，不再自己解析估计。
            const int PitchProbeCount = 12;

            StaggeredLayout best = null;
            int bestHeight = int.MaxValue;
            for (int magnitude = unit; magnitude <= maxShift; magnitude += unit)
            {
                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    int oddShift = magnitude * sign;
                    int contentWidth = baseContentWidth + (lastColumnOdd ? oddShift : 0);
                    if (contentWidth > drawableWidth) continue;
                    int left = leftSideWidth + (drawableWidth - contentWidth) / 2;
                    if (left < leftSideWidth) continue;

                    int gapFwd = step + oddShift;
                    int gapBwd = step - oddShift;
                    if (gapFwd < minimumStep || gapBwd < minimumStep) continue;

                    bool settled = false;
                    for (int coarse = 0; coarse <= maxOffset && !settled; coarse += stride)
                    {
                        //粗扫点的高度已是本档下限，再大就没有翻盘机会。
                        int coarseHeight = UpSideWidth + coarse
                            + (rows - 1) * minLayerPitch + rectHeight + DownSideWidth;
                        if (coarseHeight >= bestHeight) break;

                        int fineEnd = Math.Min(coarse + FineProbeRange, maxOffset);
                        for (int offset = coarse; offset <= fineEnd && !settled; offset++)
                        {
                            if (!IsOddShiftRowSafe(cellImages, clearance, gapFwd, gapBwd, offset)) continue;

                            int maxPitch = rows > 1 ? minLayerPitch + PitchProbeCount : minLayerPitch;
                            for (int pitch = minLayerPitch; pitch <= maxPitch; pitch++)
                            {
                                var candidate = new StaggeredLayout
                                {
                                    TargetWidth = targetWidth,      //花宽固定，错列不得改动
                                    Columns = columns,
                                    Left = left,
                                    Step = step,
                                    OddShift = oddShift,
                                    OddLayerShift = layerShift,
                                    OddOffset = offset,
                                    EvenPitch = pitch,
                                    OddPitch = pitch,
                                    EvenLayers = rows,
                                    OddLayers = rows,
                                    TargetHeight = UpSideWidth + offset
                                        + (rows - 1) * pitch + rectHeight + DownSideWidth
                                };
                                //层间距单调增大，高度已不划算就停；通过整版校验就锁定本档。
                                if (candidate.TargetHeight >= bestHeight) break;
                                if (!IsStaggeredLayoutGloballySafe(
                                    candidate, rectWidth, rectHeight, clearance, cellImages)) continue;
                                best = candidate;
                                bestHeight = candidate.TargetHeight;
                                settled = true;
                                break;
                            }
                        }
                    }
                }
            }

            if (best == null)
            {
                Serilog.Log.Debug("[VampArray] {Source} 奇偶不等间距尝试：列数={Columns} step={Step} 无可行方案", source, columns, step);
            }
            else
            {
                Serilog.Log.Debug("[VampArray] {Source} 奇偶不等间距命中：列数={Columns} step={Step} oddShift={Shift} 错开量={Offset} 花高={Height} 每千行鞋面={Per1000}",
                    source, columns, best.Step, best.OddShift, best.OddOffset, best.TargetHeight,
                    best.CountIn1000Rows(UpSideWidth));
            }
            return best;
        }

        //奇偶间隙不等时同排相邻列有两组接触：偶→奇在 dx=step+oddShift、dy=+错开量，
        //奇→偶在 dx=step-oddShift、dy=-错开量；上下两种类别的图形各一对，共四组。
        private bool IsOddShiftRowSafe(WriteableBitmap[] cellImages, LayoutClearance clearance,
            int gapFwd, int gapBwd, int offset)
        {
            if (!CreateCrossPair(cellImages[0], cellImages[1], gapFwd, clearance).IsSafe(offset)) return false;
            if (!CreateCrossPair(cellImages[2], cellImages[3], gapFwd, clearance).IsSafe(offset)) return false;
            if (!CreateCrossPair(cellImages[1], cellImages[0], gapBwd, clearance).IsSafe(-offset)) return false;
            if (!CreateCrossPair(cellImages[3], cellImages[2], gapBwd, clearance).IsSafe(-offset)) return false;
            return true;
        }

        //在固定列数和步距下让奇数列纵向错开；返回该步距下总高度最小的安全方案。
        //TargetWidth 必须等于外部 targetWidth（即用户设定的花宽），错列只在同一花宽内多塞列、
        //压缩高度，绝不允许把花宽改小——不同排列方式必须在同一花宽基线上公平比较，
        //否则“占比提升”只是分母缩小的假象，导出后还会反过来修正布面宽度，破坏业务约定。
        //Left 保持 SolveArrayCenter 的居中结果，让 tile 内部内容相对可画区居中，横向平铺后无偏。
        private StaggeredLayout SolveColumnInterlockAtStep(
            int targetWidth, int rectWidth, int rectHeight, int columns,
            int step, int left, LayoutClearance clearance, int minLayerPitch,
            int rows, WriteableBitmap[] cellImages, int layerShift, bool allowHalfGrid)
        {
            if (columns <= 1 || rows <= 0 || step <= 0) return null;

            int maxDy = rectHeight * 2 + Math.Max(clearance.Horizontal, clearance.Vertical) - 2;
            //同排相邻列在同一层，上下层的偏移互相抵消，仍相差整 step；
            //跨列的斜向对则会被层偏移拉近或推远 step 这么多，这里按更紧的一侧估，
            //宁可比实际多抬一两格层间距，也不要放过一个其实不安全的候选（最终由整版校验裁决）。
            int diagonalStep = Math.Max(1, step - Math.Abs(layerShift));
            ClearanceGuard sameEvenPair = CreateCrossPair(
                cellImages[0], cellImages[1], step, clearance);
            ClearanceGuard sameOddPair = CreateCrossPair(
                cellImages[2], cellImages[3], step, clearance);
            ClearanceGuard downEvenPair = CreateCrossPair(
                cellImages[0], cellImages[3], diagonalStep, clearance);
            ClearanceGuard downOddPair = CreateCrossPair(
                cellImages[2], cellImages[1], diagonalStep, clearance);
            ClearanceGuard upEvenPair = CreateCrossPair(
                cellImages[3], cellImages[0], diagonalStep, clearance);
            ClearanceGuard upOddPair = CreateCrossPair(
                cellImages[1], cellImages[2], diagonalStep, clearance);

            //错开量不设固定值，从 0 起逐个向上试，取第一个满足全部约束的量。
            //旧写法把起点抬到 max(奇偶列各自的第一安全错开量)，而安全区间非单调：
            //两个列对可能各自在 8、46 才安全，但两者都安全的量是 12，
            //取 max 就白白多付三十几像素花高——这点高度差往往就是采用与回退的分界。
            //上界取一个层高：再往下移就等价于整列平移一层，不产生新排布。
            int upperOffset = Math.Min(minLayerPitch, maxDy);

            // 半层斜向嵌套（仅图4 打开）：奇、偶两列都保持 rows 排（不削减层数），靠一个接近半个
            // 层间距的纵向相位把一列的鞋跟斜插进邻列两排之间的缝——上下间隔只有 5，斜向贴近不算
            // 越界，于是同一间隔参数下能压出更小步距、多塞一列。是否划算仍由整版校验+上层密度门槛裁决。
            // 图3(allowHalfGrid=false) 保持“取到第一个安全错开量即按最矮收敛”的旧路径，行为逐字不变。

            //安全区间非单调，错开量和层间距都从各自的下界逐个向上验证，
            //扫到的第一个可行解就是该步距下最矮、面积密度最高的方案。
            //错开量下界取 1 而不是 0：offset=0 就是完全不错列的正排，即便步距收得进也只是
            //轮廓自然互让的功劳，不该由错层图认领，否则图3 会拿零错开的摆法冒充错层提升。
            int firstPairwiseSafeOffset = 0;   // 仅诊断用：第一个通过同排咬合的错开量
            StaggeredLayout best = null;
            int bestHeight = int.MaxValue;
            for (int offset = 1; offset <= upperOffset; offset++)
            {
                int minimumHeight = UpSideWidth + offset
                    + (rows - 1) * minLayerPitch + rectHeight + DownSideWidth;
                // 图3 一找到更矮就收敛；图4 要扫完整段相位，才能确认“半层”这一档到底过不过。
                if (!allowHalfGrid && minimumHeight >= bestHeight) break;
                if (!sameEvenPair.IsSafe(offset) || !sameOddPair.IsSafe(offset)) continue;
                if (firstPairwiseSafeOffset == 0) firstPairwiseSafeOffset = offset;

                //层间距的下界是“同列相邻层的实际轮廓净距 ≥ 上下间隔”，即 minLayerPitch；
                //跨列互锁的额外要求交给下面的 IsSafe 往上爬。不再用 first-safe 估计值当起点，
                //否则会跳过一些其实已经安全的更小间距。
                int evenPitch = minLayerPitch;
                int oddPitch = minLayerPitch;
                if (rows > 1)
                {
                    int maxEvenPitch = maxDy + offset + 1;
                    while (evenPitch <= maxEvenPitch
                        && (!upEvenPair.IsSafe(evenPitch - offset)
                            || !upOddPair.IsSafe(evenPitch - offset)))
                    {
                        evenPitch++;
                    }

                    int maxOddPitch = maxDy - offset + 1;
                    while (oddPitch <= maxOddPitch
                        && (!downEvenPair.IsSafe(oddPitch + offset)
                            || !downOddPair.IsSafe(oddPitch + offset)))
                    {
                        oddPitch++;
                    }
                    if (evenPitch > maxEvenPitch || oddPitch > maxOddPitch) continue;
                }

                int targetHeight = UpSideWidth + offset
                    + (rows - 1) * oddPitch + rectHeight + DownSideWidth;
                targetHeight = Math.Max(targetHeight, UpSideWidth
                    + (rows - 1) * evenPitch + rectHeight + DownSideWidth);
                if (targetHeight >= bestHeight) continue;

                //花宽 = 用户设定的 targetWidth，错列不得改动；Left 沿用居中结果，
                //tile 横向平铺时靠 wrap 接缝检查保证安全，而不是靠把花宽算小。
                //奇、偶两列都保持 rows 排（EvenLayers=OddLayers=rows），只改纵向相位，符合“两列都 2 排”的目标排布。
                var candidate = new StaggeredLayout
                {
                    TargetWidth = targetWidth,
                    Columns = columns,
                    Left = left,
                    Step = step,
                    OddLayerShift = layerShift,
                    OddOffset = offset,
                    EvenPitch = evenPitch,
                    OddPitch = oddPitch,
                    EvenLayers = rows,
                    OddLayers = rows,
                    TargetHeight = targetHeight
                };
                if (!IsStaggeredLayoutGloballySafe(
                    candidate, rectWidth, rectHeight, clearance, cellImages))
                {
                    continue;
                }
                best = candidate;
                bestHeight = targetHeight;
            }

            // 反向相位族（仅图4 打开）：上面的正相位族把“鞋头朝下”的奇数列向下错，两列宽口相对，
            // 需≈整层才不撞（日志里 firstPairwiseSafeOffset≈199 就是它），再大又退化成整列平移一层。
            // 这里改把偶数列整体下移 offset、奇数列留在顶部，等价于奇数列相对上移——两列窄端
            // （鞋头/鞋跟）相对、宽口分处上下，半层即可斜向互锁，正是参考图能放下 5 列的摆法。
            // 同排剪枝用带符号的 -offset（img1 位于 img0 上方）；层间距从物理下界起小幅上爬，
            // 是否成立仍由整版校验裁决，只会新增可行解、不会让更差方案上位。
            int firstEvenSafeOffset = 0;
            if (allowHalfGrid)
            {
                const int EvenPitchProbe = 12;
                bool reverseFound = false;
                //反向族越靠小相位越矮（密度越高），真正的最优解必在最小的几个安全相位里；
                //放宽层间距上界后，若真无解会把每个相位都爬满整段层间距、成倍放大整版校验次数。
                //故限制参与层间距上爬的相位个数，把无解路径的开销钉在可接受范围。
                const int MaxReverseOffsetTries = 32;
                int reverseOffsetTries = 0;
                for (int offset = 1; offset <= upperOffset && !reverseFound; offset++)
                {
                    int minHeight = UpSideWidth + offset + (rows - 1) * minLayerPitch
                        + rectHeight + DownSideWidth;
                    if (minHeight >= bestHeight) break;
                    if (!sameEvenPair.IsSafe(-offset) || !sameOddPair.IsSafe(-offset)) continue;
                    if (firstEvenSafeOffset == 0) firstEvenSafeOffset = offset;
                    if (++reverseOffsetTries > MaxReverseOffsetTries) break;

                    //反向族的真正瓶颈是“跨行斜向对”：偶数列第1排宽口(下) 与 奇数列第2排宽口(上)
                    //要错开，需要 oddPitch ≥ offset + 轮廓高 + 上下净距，而不是贴着物理下界。
                    //参考图 5 列花高明显高于 4 列正是靠这份“纵向留白换一列”，故上界放到该量级。
                    int pitchCeil = Math.Max(minLayerPitch + EvenPitchProbe,
                        offset + rectHeight + clearance.Vertical);
                    for (int pitch = minLayerPitch; pitch <= pitchCeil; pitch++)
                    {
                        int evenExtent = offset + (rows - 1) * pitch;
                        int oddExtent = (rows - 1) * pitch;
                        int targetHeight = UpSideWidth + Math.Max(evenExtent, oddExtent)
                            + rectHeight + DownSideWidth;
                        if (targetHeight >= bestHeight) break;
                        var candidate = new StaggeredLayout
                        {
                            TargetWidth = targetWidth,
                            Columns = columns,
                            Left = left,
                            Step = step,
                            OddLayerShift = layerShift,
                            EvenOffset = offset,
                            OddOffset = 0,
                            EvenPitch = pitch,
                            OddPitch = pitch,
                            EvenLayers = rows,
                            OddLayers = rows,
                            TargetHeight = targetHeight
                        };
                        if (IsStaggeredLayoutGloballySafe(
                            candidate, rectWidth, rectHeight, clearance, cellImages))
                        {
                            best = candidate;
                            bestHeight = targetHeight;
                            reverseFound = true;
                            break;
                        }
                    }
                }
            }

            // 图4 回退时给出可定位的诊断：区分“同排咬合就过不了（相位/步距太紧）”和
            // “同排能过、但整版接缝/跨列校验卡住”，两者对应的下一步改法完全不同。
            // “下错”=奇数列向下错(宽口对宽口)，“上错”=奇数列相对上移(窄端对窄端)；两者都为 0 说明同排根本咬不住。
            if (allowHalfGrid && best == null)
            {
                Serilog.Log.Debug("[VampArray] 图4 半层相位诊断：列数={Columns} step={Step} 相位上界={Upper} 下错首安={FirstDown} 上错首安={FirstUp}（0=连同排都咬不住）",
                    columns, step, upperOffset, firstPairwiseSafeOffset, firstEvenSafeOffset);

                // 同排已能过（上错首安>0）却仍回退时，取反向族最小安全相位 + 放宽后的层间距上界
                // 组一个代表候选，让整版校验核心报出“第一个越界的到底是哪一类、哪一对”。
                if (firstEvenSafeOffset > 0)
                {
                    int repPitch = Math.Max(minLayerPitch + 12,
                        firstEvenSafeOffset + rectHeight + clearance.Vertical);
                    int repEvenExtent = firstEvenSafeOffset + (rows - 1) * repPitch;
                    var rep = new StaggeredLayout
                    {
                        TargetWidth = targetWidth,
                        Columns = columns,
                        Left = left,
                        Step = step,
                        OddLayerShift = layerShift,
                        EvenOffset = firstEvenSafeOffset,
                        OddOffset = 0,
                        EvenPitch = repPitch,
                        OddPitch = repPitch,
                        EvenLayers = rows,
                        OddLayers = rows,
                        TargetHeight = UpSideWidth + Math.Max(repEvenExtent, (rows - 1) * repPitch)
                            + rectHeight + DownSideWidth
                    };
                    string repFail;
                    CheckStaggeredSafety(rep, rectWidth, rectHeight, clearance, cellImages, out repFail);
                    Serilog.Log.Debug("[VampArray] 图4 反向族越界定位：列数={Columns} step={Step} 相位={Offset} 层间距={Pitch} 首个越界={Fail}",
                        columns, step, firstEvenSafeOffset, repPitch, repFail ?? "（已安全，疑为上层密度门槛未过）");
                }
            }
            return best;
        }

        //纯诊断专用：把错开量、奇偶不等间距、层偏移全压成 0，层间距取物理下界（轮廓高+上下间隔），
        //再用与错列搜索完全相同的 StepForColumns / SolveArrayCenter / 整版校验算出“完全不错列能塞几列”。
        //图1 的列数来自纯外接框公式，每列之间硬留一整个左右间隔，从不量真实轮廓；
        //错列搜索却是按轮廓判据压步距的。两套口径之间可能本来就差一两列，
        //于是错层图会把图1 算漏的那一列认领成自己的提升。这里只写日志，不参与任何采用判断。
        private StaggeredLayout SolveZeroOffsetLayout(
            int targetWidth, int rectWidth, int rectHeight, int columns, int span,
            int minimumStep, int standardStep, int leftSideWidth, int rightSideWidth,
            LayoutClearance clearance, int minLayerPitch, int rows, WriteableBitmap[] cellImages)
        {
            if (columns < 1 || rows <= 0 || cellImages == null) return null;
            int step = StepForColumns(columns, span, standardStep);
            if (step < minimumStep) return null;

            int actualColumns;
            int left;
            SolveArrayCenter(targetWidth, rectWidth, step, columns,
                leftSideWidth, rightSideWidth, out actualColumns, out left);
            //SolveArrayCenter 会把超出花宽的列截掉，出现截断就说明这一档物理上已经放不下。
            if (actualColumns < columns) return null;

            var layout = new StaggeredLayout
            {
                TargetWidth = targetWidth,      //花宽同样固定，诊断也不许把单元算窄
                Columns = actualColumns,
                Left = left,
                Step = step,
                OddOffset = 0,
                OddShift = 0,
                OddLayerShift = 0,
                EvenPitch = minLayerPitch,
                OddPitch = minLayerPitch,
                EvenLayers = rows,
                OddLayers = rows,
                TargetHeight = UpSideWidth + (rows - 1) * minLayerPitch + rectHeight + DownSideWidth
            };
            return IsStaggeredLayoutGloballySafe(
                layout, rectWidth, rectHeight, clearance, cellImages) ? layout : null;
        }

        //零错列的上限搜索：列数越多步距越紧，可行性单调转差，二分即可定位最大可行列数。
        //起点 fromColumns 取外接框口径的列数——它是保守下界，比它更少没有比较意义。
        //图1 用它把列数从外接框口径升级到轮廓口径，图3 用它核对多出来的那一列是不是错层挣的。
        private StaggeredLayout SolveZeroOffsetBestLayout(
            int targetWidth, int rectWidth, int rectHeight, int span, int minimumStep,
            int standardStep, int leftSideWidth, int rightSideWidth, LayoutClearance clearance,
            int minLayerPitch, int rows, WriteableBitmap[] cellImages, int fromColumns)
        {
            StaggeredLayout best = null;
            int probeLow = Math.Max(1, fromColumns);
            int probeHigh = span / Math.Max(1, minimumStep) + 1;
            while (probeLow <= probeHigh)
            {
                int columns = probeLow + (probeHigh - probeLow) / 2;
                StaggeredLayout solved = SolveZeroOffsetLayout(targetWidth, rectWidth, rectHeight,
                    columns, span, minimumStep, standardStep, leftSideWidth, rightSideWidth,
                    clearance, minLayerPitch, rows, cellImages);
                if (solved != null)
                {
                    best = solved;
                    probeLow = columns + 1;
                }
                else
                {
                    probeHigh = columns - 1;
                }
            }
            return best;
        }

        private bool IsStaggeredLayoutGloballySafe(
            StaggeredLayout layout, int rectWidth, int rectHeight,
            LayoutClearance clearance, WriteableBitmap[] cellImages)
        {
            string ignored;
            return CheckStaggeredSafety(layout, rectWidth, rectHeight, clearance, cellImages, out ignored);
        }

        //整版校验核心：与 IsStaggeredLayoutGloballySafe 完全同判据，只是额外把“第一个越界的配对”
        //连同它属于同版内/纵向接缝/横向接缝哪一类写进 failReason，供图4 回退时定位真正的拦路约束。
        private bool CheckStaggeredSafety(
            StaggeredLayout layout, int rectWidth, int rectHeight,
            LayoutClearance clearance, WriteableBitmap[] cellImages, out string failReason)
        {
            failReason = null;
            var cells = new List<Tuple<int, int, int>>();
            var pairCache = new Dictionary<Tuple<int, int, int>, ClearanceGuard>();
            ClearanceGuard GetPair(int leftImage, int rightImage, int dx)
            {
                var key = Tuple.Create(leftImage, rightImage, dx);
                ClearanceGuard guard;
                if (!pairCache.TryGetValue(key, out guard))
                {
                    //不再按“是不是同一列”分流：十字判据对每一种关系都同时量水平与垂直净距。
                    //同列上下层多出来的那条水平判断，在两者行区间不相交时恒过，不会额外收紧。
                    guard = CreateCrossPair(cellImages[leftImage], cellImages[rightImage], dx, clearance);
                    pairCache[key] = guard;
                }
                return guard;
            }

            for (int col = 0; col < layout.Columns; col++)
            {
                int layers = col % 2 == 0 ? layout.EvenLayers : layout.OddLayers;
                int pitch = col % 2 == 0 ? layout.EvenPitch : layout.OddPitch;
                int offset = col % 2 == 0 ? layout.EvenOffset : layout.OddOffset;
                for (int layer = 0; layer < layers; layer++)
                {
                    int x = layout.GetCellX(col, layer);
                    int y = UpSideWidth + offset + layer * pitch;
                    cells.Add(Tuple.Create(x, y, (layer % 2) * 2 + col % 2));
                }
            }

            for (int i = 0; i < cells.Count; i++)
            {
                for (int j = i + 1; j < cells.Count; j++)
                {
                    Tuple<int, int, int> left = cells[i];
                    Tuple<int, int, int> right = cells[j];
                    if (left.Item1 > right.Item1)
                    {
                        Tuple<int, int, int> temp = left;
                        left = right;
                        right = temp;
                    }
                    int dx = right.Item1 - left.Item1;
                    int dy = right.Item2 - left.Item2;
                    if (dx >= rectWidth + clearance.Horizontal
                        || Math.Abs(dy) >= rectHeight + clearance.Vertical)
                    {
                        continue;
                    }
                    if (!GetPair(left.Item3, right.Item3, dx).IsSafe(dy))
                    {
                        failReason = string.Format("同版内 img{0}-img{1} dx={2} dy={3}", left.Item3, right.Item3, dx, dy);
                        return false;
                    }
                }
            }

            //预览图会按 TargetHeight 纵向周期平铺，必须同时校验上一块末排与下一块首排。
            for (int i = 0; i < cells.Count; i++)
            {
                for (int j = 0; j < cells.Count; j++)
                {
                    Tuple<int, int, int> current = cells[i];
                    Tuple<int, int, int> next = cells[j];
                    int dx = next.Item1 - current.Item1;
                    int dy = layout.TargetHeight + next.Item2 - current.Item2;
                    if (Math.Abs(dx) >= rectWidth + clearance.Horizontal
                        || Math.Abs(dy) >= rectHeight + clearance.Vertical)
                    {
                        continue;
                    }
                    int leftImage = dx >= 0 ? current.Item3 : next.Item3;
                    int rightImage = dx >= 0 ? next.Item3 : current.Item3;
                    if (!GetPair(leftImage, rightImage, Math.Abs(dx)).IsSafe(dy))
                    {
                        failReason = string.Format("纵向接缝 img{0}-img{1} dx={2} dy={3}", leftImage, rightImage, Math.Abs(dx), dy);
                        return false;
                    }
                }
            }

            //SolveColumnInterlock 会把 TargetWidth 收紧到“内容包络 + 左右布边”，tile 横向平铺后
            //本块末列与下块首列之间只隔着 dxWrap = TargetWidth - (columns-1)*step，必须同样验证
            //（包含列奇偶、跨行及反向 pair）；上下方向同样多行，一并取 ±TargetHeight 探探。
            for (int i = 0; i < cells.Count; i++)
            {
                for (int j = 0; j < cells.Count; j++)
                {
                    Tuple<int, int, int> current = cells[i];
                    Tuple<int, int, int> next = cells[j];
                    int dx = layout.TargetWidth + next.Item1 - current.Item1;
                    int dy = next.Item2 - current.Item2;
                    if (Math.Abs(dx) >= rectWidth + clearance.Horizontal
                        || Math.Abs(dy) >= rectHeight + clearance.Vertical)
                    {
                        continue;
                    }
                    int leftImage = dx >= 0 ? current.Item3 : next.Item3;
                    int rightImage = dx >= 0 ? next.Item3 : current.Item3;
                    if (!GetPair(leftImage, rightImage, Math.Abs(dx)).IsSafe(dy))
                    {
                        failReason = string.Format("横向接缝 img{0}-img{1} dx={2} dy={3}", leftImage, rightImage, Math.Abs(dx), dy);
                        return false;
                    }
                }
            }
            return true;
        }

        private WriteableBitmap RenderStaggeredLayout(
            WriteableBitmap source, StaggeredLayout layout,
            int rectWidth, int rectHeight, WriteableBitmap[] cellImages)
        {
            var targetImage = new WriteableBitmap(
                layout.TargetWidth, layout.TargetHeight,
                source.DpiX, source.DpiY, source.Format, null);
            for (int col = 0; col < layout.Columns; col++)
            {
                int layers = col % 2 == 0 ? layout.EvenLayers : layout.OddLayers;
                int pitch = col % 2 == 0 ? layout.EvenPitch : layout.OddPitch;
                int offset = col % 2 == 0 ? layout.EvenOffset : layout.OddOffset;
                for (int layer = 0; layer < layers; layer++)
                {
                    int x = layout.GetCellX(col, layer);
                    int y = UpSideWidth + offset + layer * pitch;
                    targetImage.Blit(
                        new Rect(x, y, rectWidth, rectHeight),
                        cellImages[(layer % 2) * 2 + col % 2],
                        new Rect(0, 0, rectWidth, rectHeight), BlendMode.Alpha);
                }
            }
            return targetImage;
        }
        #endregion

        /// <summary>
        /// 正排版1
        /// </summary>
        /// <param name="sourceImage"></param>
        /// <param name="rect"></param>
        /// <param name="rows"></param>
        /// <param name="columns"></param>
        /// <param name="tiledImage"></param>
        /// <param name="horizontalSpacing">左右间隔</param>
        /// <param name="verticalSpacing">上下间隔</param>
        /// <param name="leftSideWidth">左布边宽</param>
        /// <param name="rightSideWidth">右布边宽</param>
        /// <returns></returns>
        private int TileImage(System.Drawing.Rectangle rect, int rows, int columns,
            Image tiledImage, int horizontalSpacing, int verticalSpacing, int leftSideWidth,
            int stepOverride, WriteableBitmap flippedSource)//BitmapSource sourceImage, List<Color> colorList,
        {
            int count = 0;
            WriteableBitmap sourceBitmap = GetLayoutBitmap();
            if (sourceBitmap == null)
            {
                initBitmap1 = null;
                return 0;
            }
            int rectWidth = sourceBitmap.PixelWidth;
            int rectHeight = sourceBitmap.PixelHeight;
            int targetWidth = ResolveFlowerWidth();
            int targetHeight = rectHeight * rows + verticalSpacing * (rows - 1) + UpSideWidth + DownSideWidth;
            //横向步距由 UpdateImage 按轮廓判据搜出来；没搜到（传 0）就沿用外接框口径，行为与改版前一致。
            int step = stepOverride > 0 ? stepOverride : rectWidth + horizontalSpacing;
            int drawnCols;
            int realLeftSide;
            SolveArrayCenter(targetWidth, rectWidth, step, columns, leftSideWidth, rightSideWidth, out drawnCols, out realLeftSide);
            columns = drawnCols;

            WriteableBitmap targetImage = new WriteableBitmap(targetWidth, targetHeight, sourceBitmap.DpiX, sourceBitmap.DpiY, sourceBitmap.Format, null);
            //镜像图由调用方生成并复用，保证列数搜索用的图形对与这里画出的是同一个实例。
            WriteableBitmap srcImg = flippedSource ?? Flip(sourceBitmap,
                HorizontalFlip.IsChecked == true ? FlipMode.Horizontal : FlipMode.Vertical);
            if (srcImg == null)
            {
                initBitmap1 = null;
                return 0;
            }

            //纵向仍按页面参数的排距；横向 step 可能小于外接框宽+左右间隔，
            //此时外接框在画布上会重叠几像素，但同一横向上两个鞋面轮廓的净距始终 ≥ 左右间隔。
            for (int row = 0; row < rows; row++)
            {
                for (int col = 0; col < columns; col++)
                {
                    int x = col * step + realLeftSide;
                    if (x + rectWidth + rightSideWidth > targetWidth) break;
                    int y = row * (rectHeight + verticalSpacing) + UpSideWidth;
                    targetImage.Blit(
                        new Rect(x, y, rectWidth, rectHeight),
                        (row + 1) % 2 == 0 ? sourceBitmap : srcImg,
                        new Rect(0, 0, rectWidth, rectHeight),
                        BlendMode.None
                    );
                    count++;
                }
            }
            WriteableBitmap fillGrayImg = CopyAndFillWithGray(targetImage);
            tiledImage.Source = fillGrayImg;
            initBitmap1 = fillGrayImg;
            //图1 同列相邻排的实际层间距，供状态条统计每1000横列鞋面数使用（不能用整幅花高）。
            normalArrayPitch = rectHeight + verticalSpacing;
            return count;
        }
        private int TileImage1(System.Drawing.Rectangle rect, int rows,
            Image tiledImage, int horizontalClearance, int verticalSpacing, int leftSideWidth)
        {
            image3Layout = null;
            WriteableBitmap sourceBitmap = GetLayoutBitmap();
            if (sourceBitmap == null)
            {
                initBitmap3 = null;
                return 0;
            }

            int rectWidth = sourceBitmap.PixelWidth;
            int rectHeight = sourceBitmap.PixelHeight;
            int targetWidth = ResolveFlowerWidth();

            int FallbackToNormal()
            {
                image3Layout = null;
                tiledImage.Source = initBitmap1;
                initBitmap3 = initBitmap1;
                return normalArrayCount;
            }

            if (normalArrayCount <= 0 || normalArrayHeight <= 0 || normalArrayColumns <= 0 || initBitmap1 == null)
                return FallbackToNormal();

            WriteableBitmap srcImg = Flip(sourceBitmap,
                HorizontalFlip.IsChecked == true ? FlipMode.Horizontal : FlipMode.Vertical);
            if (srcImg == null) return FallbackToNormal();

            //图3只按排的正反切换，不按列做180°切换。
            WriteableBitmap[] cellImages = { srcImg, srcImg, sourceBitmap, sourceBitmap };
            var clearance = new LayoutClearance(horizontalClearance, verticalSpacing);
            int minimumStep = Math.Max(1, clearance.Horizontal);
            int drawableWidth = targetWidth - leftSideWidth - rightSideWidth;

            //错列目标：花宽固定为页面设定的 targetWidth，排数与图1 一致，
            //靠纵向错开奇数列把步距压到图1 放不下的程度，在同一花宽里多塞列；
            //花高允许变长，最终用每1000横列鞋面数的面积密度决定采用还是回退。
            int interlockSpan = drawableWidth - rectWidth;
            //与图4 同口径：先按真实轮廓咬合算出更紧的层间距下限与可用的斜向层偏移，
            //再把奇偶不等间距与反向相位族一并打开，让正排错列也走“紧层间距+斜向嵌套+间隙重分配”这套搜索。
            //花宽固定、排数与图1 一致；是否划算仍由整版校验+面积密度门槛裁决，不划算照旧回退图1。
            int layerShift;
            int layerPitchFloor = SolveTightLayerPitch(
                cellImages, clearance, rectHeight, rows, "图3", out layerShift);
            StaggeredLayout best = SolveColumnInterlock(targetWidth, rectWidth, rectHeight,
                normalArrayColumns, interlockSpan - layerShift, minimumStep,
                rectWidth + clearance.Horizontal, leftSideWidth, rightSideWidth,
                clearance, layerPitchFloor, rows, cellImages, "图3", true, layerShift, true);

            if (best == null)
            {
                Serilog.Log.Debug("[VampArray] 图3 回退图1：错列在固定花宽内找不到更多可行列");
                return FallbackToNormal();
            }
            //认领闸门：图1 现在也按同一判据把零错列能塞的列数塞满了，
            //图3 只有严格超过这个上限才算错层挣来的列，否则那一列本来就该在图1 里。
            //密度比较是对整数只数做浮点比较，可能把零收益判成微增，所以这里显式拦住。
            StaggeredLayout zeroOffset = SolveZeroOffsetBestLayout(targetWidth, rectWidth, rectHeight,
                interlockSpan, minimumStep, rectWidth + clearance.Horizontal,
                leftSideWidth, rightSideWidth, clearance, layerPitchFloor,
                rows, cellImages, normalArrayColumns);
            int zeroOffsetColumns = zeroOffset != null ? zeroOffset.Columns : 0;
            Serilog.Log.Debug("[VampArray] 图3 零错列诊断：不错列可行最大列数={Max} step={Step} 花高={Height}；基准列数={Base}，错列认领的{Claimed}列在零错列下{Verdict}",
                zeroOffsetColumns,
                zeroOffset != null ? zeroOffset.Step : 0,
                zeroOffset != null ? zeroOffset.TargetHeight : 0,
                normalArrayColumns, best.Columns,
                best.Columns <= zeroOffsetColumns ? "即可放下" : "放不下");
            if (best.Columns <= zeroOffsetColumns)
            {
                Serilog.Log.Debug("[VampArray] 图3 回退图1：错列列数{Columns}未超过零错列上限{Max}，那一列本来就属于图1",
                    best.Columns, zeroOffsetColumns);
                return FallbackToNormal();
            }
            int normalCountIn1000 = CalculateUniformCountIn1000Rows(
                normalArrayCount, rows, normalArrayHeight, UpSideWidth, rectHeight + clearance.Vertical);
            double bestDensity = (double)best.CountIn1000Rows(UpSideWidth) / Math.Max(1, best.TargetWidth);
            double normalDensity = (double)normalCountIn1000 / Math.Max(1, targetWidth);
            if (bestDensity <= normalDensity + 0.0000000001)
            {
                Serilog.Log.Debug("[VampArray] 图3 回退图1：面积密度未提升 best={Best:F6} 基准={Normal:F6} 列数={Columns} 基准列数={Base} 错开量={Offset} oddShift={Shift} 花高={Height}",
                    bestDensity, normalDensity, best.Columns, normalArrayColumns,
                    best.OddOffset, best.OddShift, best.TargetHeight);
                return FallbackToNormal();
            }
            Serilog.Log.Debug("[VampArray] 图3 采用错列：列数={Columns} 基准列数={Base} step={Step} 错开量={Offset} oddShift={Shift} 层间距={Pitch} 花高={Height} 密度 {Best:F6} > {Normal:F6}",
                best.Columns, normalArrayColumns, best.Step, best.OddOffset, best.OddShift,
                best.EvenPitch, best.TargetHeight, bestDensity, normalDensity);

            //视觉减半：半层互锁会把“每列 rows 层”在画面上读成 2×rows 排（如 2 排看着像 4 排）。
            //命中半层相位且排数≥2 时折回一个互锁周期（每列 rows/2 层），只保留视觉 rows 排；
            //折叠后仍以面积密度与图1 比较：有优势才采用折叠版（渲染/导出同源自动同步），否则回退图1。
            StaggeredLayout finalLayout = best;
            if (rows >= 2 && IsHalfPhaseInterlock(best))
            {
                StaggeredLayout collapsed = CollapseToInterlockPeriod(best, rectHeight, rows);
                if (collapsed != null && IsStaggeredLayoutGloballySafe(collapsed, rectWidth, rectHeight, clearance, cellImages))
                {
                    double collapsedDensity = (double)collapsed.CountIn1000Rows(UpSideWidth) / Math.Max(1, collapsed.TargetWidth);
                    if (collapsedDensity > normalDensity + 0.0000000001)
                    {
                        finalLayout = collapsed;
                        Serilog.Log.Debug("[VampArray] 图3 视觉减半采用：折叠为{Layers}层 花高={Height} 密度 {C:F6} > {Normal:F6}",
                            collapsed.EvenLayers, collapsed.TargetHeight, collapsedDensity, normalDensity);
                    }
                    else
                    {
                        Serilog.Log.Debug("[VampArray] 图3 回退图1：折叠后密度未超图1 折叠={C:F6} 基准={Normal:F6}", collapsedDensity, normalDensity);
                        return FallbackToNormal();
                    }
                }
                else
                {
                    Serilog.Log.Debug("[VampArray] 图3 回退图1：折叠后接缝校验不通过");
                    return FallbackToNormal();
                }
            }

            WriteableBitmap targetImage = RenderStaggeredLayout(
                sourceBitmap, finalLayout, rectWidth, rectHeight, cellImages);
            WriteableBitmap fillGrayImg = CopyAndFillWithGray(targetImage);
            tiledImage.Source = fillGrayImg;
            initBitmap3 = fillGrayImg;
            image3Layout = finalLayout;
            return finalLayout.Count;
        }

        //指定列数在固定花宽内允许的最大横向步距，上限不超过原始“轮廓宽 + 左右间隔”。
        private static int StepForColumns(int columns, int span, int standardStep)
        {
            if (columns <= 1) return standardStep;
            int step = span / (columns - 1);
            return step > standardStep ? standardStep : step;
        }

        //一次扫描求出每行最左/最右不透明像素；无内容的行 right 记 -1、left 记 +∞，
        //这样“任一行空 → 贴近量 ≈ 0”，不会参与最大值竞争（同行必同高，正常不会出现单边空行）。
        private static void BuildRowExtents(WriteableBitmap bmp, out int[] rowLeft, out int[] rowRight)
        {
            int h = bmp.PixelHeight;
            rowLeft = new int[h];
            rowRight = new int[h];
            for (int i = 0; i < h; i++)
            {
                rowLeft[i] = int.MaxValue;
                rowRight[i] = -1;
            }
            var data = GetOpaqueData(bmp);
            foreach (Point pt in data.Points)
            {
                int y = (int)pt.Y;
                if (y < 0 || y >= h) continue;
                int x = (int)pt.X;
                if (x < rowLeft[y]) rowLeft[y] = x;
                if (x > rowRight[y]) rowRight[y] = x;
            }
        }

        //轮廓口径直接定步距：逐行量“左鞋最右可见轮廓”与“右鞋最左可见轮廓”的水平距离，
        //step = 所有相邻图像对 × 所有行里的最大贴近量 + 1 + 左右间隔。
        //与外接框无关：鞋形不对称（最宽处偏一侧）时，180° 旋转后最宽行错开，
        //该值可低于 rectWidth + 间隔，从根上解开“膨胀判据与预筛重合导致 step 卡死”的死锁。
        //算出的值仍超过上限（外接框步距）时返回 -1，调用方保持原步距。
        private int SolveContourMinStep(WriteableBitmap[] cellImages, int rectHeight,
            int horizontalSpacing, int upperBound)
        {
            if (cellImages == null || rectHeight <= 0) return -1;
            //cellImages 索引约定 (layer%2)*2 + col%2：同层相邻列恒为 (0,1)/(2,3) 两种组合。
            int[][] pairIndices = { new[] { 0, 1 }, new[] { 2, 3 } };
            int maxDelta = int.MinValue;
            foreach (var pair in pairIndices)
            {
                WriteableBitmap left = cellImages[pair[0]];
                WriteableBitmap right = cellImages[pair[1]];
                if (left == null || right == null) return -1;
                int[] leftRowL, leftRowR, rightRowL, rightRowR;
                BuildRowExtents(left, out leftRowL, out leftRowR);
                BuildRowExtents(right, out rightRowL, out rightRowR);
                for (int y = 0; y < rectHeight; y++)
                {
                    if (y >= leftRowR.Length || y >= rightRowL.Length) break;
                    //左行或右行无内容时贴近量记 -1（两行轮廓本就不相遇，不构成约束）。
                    int delta = (leftRowR[y] >= 0 && rightRowL[y] < int.MaxValue)
                        ? leftRowR[y] - rightRowL[y]
                        : -1;
                    if (delta > maxDelta) maxDelta = delta;
                }
            }
            if (maxDelta == int.MinValue) return -1;
            int required = maxDelta + 1 + horizontalSpacing;
            if (required < 1) required = 1;
            return required <= upperBound ? required : -1;
        }

        /// <summary>
        /// 正反排
        /// </summary>
        /// <param name="rect"></param>
        /// <param name="rows"></param>
        /// <param name="tiledImage"></param>
        /// <param name="horizontalSpacing"></param>
        /// <param name="verticalSpacing"></param>
        private int TileImage180(System.Drawing.Rectangle rect, int rows,
            Image tiledImage, int horizontalSpacing, int verticalSpacing, int leftSideWidth)
        {
            WriteableBitmap sourceBitmap = GetLayoutBitmap();
            if (sourceBitmap == null)
            {
                initBitmap2 = null;
                return 0;
            }

            int count = 0;
            int rectWidth = sourceBitmap.PixelWidth;
            int rectHeight = sourceBitmap.PixelHeight;
            int targetWidth = ResolveFlowerWidth();
            int effectiveHorizontalSpacing = Math.Max(0, horizontalSpacing);
            int effectiveVerticalSpacing = Math.Max(0, verticalSpacing);
            int layerPitch = rectHeight + effectiveVerticalSpacing;
            int targetHeight = rectHeight * rows + effectiveVerticalSpacing * (rows - 1) + UpSideWidth + DownSideWidth;
            FlipMode flipMode = HorizontalFlip.IsChecked == true
                ? FlipMode.Horizontal : FlipMode.Vertical;

            //预先固定四格单元，避免每个鞋面重复 Rotate/Flip，也供轮廓碰撞校验复用同一批位图。
            WriteableBitmap rect180 = sourceBitmap.Rotate(180);
            WriteableBitmap row0Even = Flip(sourceBitmap, flipMode);
            WriteableBitmap row0Odd = Flip(rect180, flipMode);
            WriteableBitmap[] cellImages = rect180 != null && row0Even != null && row0Odd != null
                ? new[] { row0Even, row0Odd, sourceBitmap, rect180 }
                : null;

            // 轮廓口径直接定步距：逐行量左鞋右轮廓与右鞋左轮廓的水平距离，
            // 最小轮廓间距恰好 = 左右间隔参数，与外接框无关；多余宽度全部归左右布边。
            // 步距只由鞋形与间隔参数决定、与花宽无关，花宽增大只会增列数或加宽布边。
            int bboxStep = rectWidth + effectiveHorizontalSpacing;
            int step = bboxStep;
            int columns;
            int sideStart2;
            if (cellImages != null)
            {
                int contourStep = SolveContourMinStep(cellImages, rectHeight,
                    effectiveHorizontalSpacing, bboxStep);
                if (contourStep > 0 && contourStep < step)
                    step = contourStep;
            }
            normalStepReverse = step; // 供图4 作为标准步距基准
            SolveArrayCenter(targetWidth, rectWidth, step, int.MaxValue, leftSideWidth, rightSideWidth,
                out columns, out sideStart2);
            WriteableBitmap targetImage = new WriteableBitmap(targetWidth, targetHeight, sourceBitmap.DpiX, sourceBitmap.DpiY, sourceBitmap.Format, null);
            for (int row = 0; row < rows; row++)
            {
                for (int col = 0; col < columns; col++)
                {
                    int x = col * step + sideStart2;
                    if (x + rectWidth + rightSideWidth > targetWidth) break;
                    int y = row * layerPitch + UpSideWidth;
                    WriteableBitmap newImg;
                    if (cellImages != null)
                    {
                        newImg = cellImages[(row % 2) * 2 + (col % 2)];
                    }
                    else
                    {
                        //异常翻转返回 null 时保留原正反排绘制路径，避免整幅预览直接失效。
                        newImg = col % 2 == 0 ? sourceBitmap : sourceBitmap.Rotate(180);
                        if (row % 2 == 0) newImg = Flip(newImg, flipMode);
                    }
                    if (newImg == null) continue;
                    targetImage.Blit(
                        new Rect(x, y, rectWidth, rectHeight),
                        newImg,
                        new Rect(0, 0, rectWidth, rectHeight),
                        BlendMode.Alpha
                    );
                    count++;
                }
            }
            WriteableBitmap fillGrayImg = CopyAndFillWithGray(targetImage);
            tiledImage.Source = fillGrayImg;
            initBitmap2 = fillGrayImg;
            normalReverseArrayPitch = layerPitch;
            Serilog.Log.Debug("[VampArray] 图2 采用：外接框步距={Bbox} 轮廓步距={Step} 列数={Columns} 排数={Rows} 花高={Height} 鞋面数={Count}",
                bboxStep, step, columns, rows, targetHeight, count);
            return count;
        }
        /// <summary>
        /// 正反排错位咬合
        /// </summary>
        /// <param name="rect"></param>
        /// <param name="rows"></param>
        /// <param name="tiledImage"></param>
        /// <param name="verticalSpacing"></param>
        /// <param name="horizontalClearance"></param>
        private int TileImage180_1(System.Drawing.Rectangle rect, int rows,
            Image tiledImage, int verticalSpacing, int horizontalClearance, int leftSideWidth)
        {
            image4Layout = null;
            WriteableBitmap sourceBitmap = GetLayoutBitmap();
            if (sourceBitmap == null)
            {
                initBitmap4 = null;
                return 0;
            }

            int targetWidth = ResolveFlowerWidth();

            int FallbackToNormalReverse()
            {
                image4Layout = null;
                tiledImage.Source = initBitmap2;
                initBitmap4 = initBitmap2;
                return normalReverseArrayCount;
            }

            if (normalReverseArrayCount <= 0 || normalReverseArrayColumns <= 0
                || normalReverseArrayHeight <= 0 || initBitmap2 == null)
                return FallbackToNormalReverse();

            int rectWidth = sourceBitmap.PixelWidth;
            int rectHeight = sourceBitmap.PixelHeight;
            FlipMode flipMode = HorizontalFlip.IsChecked == true
                ? FlipMode.Horizontal : FlipMode.Vertical;
            WriteableBitmap rect180 = sourceBitmap.Rotate(180);
            WriteableBitmap row0Even = Flip(sourceBitmap, flipMode);
            WriteableBitmap row0Odd = Flip(rect180, flipMode);
            if (rect180 == null || row0Even == null || row0Odd == null)
                return FallbackToNormalReverse();

            WriteableBitmap[] cellImages = { row0Even, row0Odd, sourceBitmap, rect180 };
            var clearance = new LayoutClearance(horizontalClearance, verticalSpacing);
            // 轮廓口径：standardStep 取图2 的轮廓步距，minimumStep 取左右间隔（允许 bbox 重叠、
            // 只要轮廓净距 ≥ 间隔）；多余宽度由 SolveArrayCenter 归布边居中。
            int standardStep = normalStepReverse > 0 ? normalStepReverse : rectWidth + clearance.Horizontal;
            int minimumStep = Math.Max(1, clearance.Horizontal);
            int drawableWidth = targetWidth - leftSideWidth - rightSideWidth;

            //与图3同口径：花宽固定、排数与图2 一致，靠纵向错列在同花宽内多塞列；
            //图2 已经吃掉了“不错位也能塞下”的列数，这里能赢就必定是真错列。
            int interlockSpan = drawableWidth - rectWidth;
            //上下方向也按实际轮廓咬合。同列上下两层是左右镜像关系（不是 180° 互补），正对着贴时
            //中段“顶天立地”的轮廓榨不出空间，所以要额外给一个层偏移自由度：奇数层整体平移几个像素，
            //让两层从“镜像对顶”变成“斜向嵌套”，换来更小的层间距。
            //错开量抬多高花高就涨多少，而多一列只多 1/列数 的收益，所以省层间距才是把错层从
            //“必亏”救回“有赚”的那一步；图2 保持平行摆放，基线不动。
            int layerShift;
            int layerPitchFloor = SolveTightLayerPitch(
                cellImages, clearance, rectHeight, rows, "图4", out layerShift);
            //奇数层右移 layerShift 会让内容包络同样变宽，先从可用横向宽度里扣掉，
            //再把同一个值交给两个搜索阶段写进布局，保证包络、渲染、校验用的是同一套几何。
            StaggeredLayout best = SolveColumnInterlock(targetWidth, rectWidth, rectHeight,
                normalReverseArrayColumns, interlockSpan - layerShift, minimumStep,
                standardStep, leftSideWidth, rightSideWidth,
                clearance, layerPitchFloor, rows, cellImages, "图4", true, layerShift, true);

            if (best == null)
            {
                Serilog.Log.Debug("[VampArray] 图4 回退图2：错列在固定花宽内找不到比图2 更多的可行列");
                return FallbackToNormalReverse();
            }
            int normalCountIn1000 = CalculateUniformCountIn1000Rows(
                normalReverseArrayCount, rows, normalReverseArrayHeight,
                UpSideWidth, normalReverseArrayPitch);
            double bestDensity = (double)best.CountIn1000Rows(UpSideWidth) / Math.Max(1, best.TargetWidth);
            double normalDensity = (double)normalCountIn1000 / Math.Max(1, targetWidth);
            if (bestDensity <= normalDensity + 0.0000000001)
            {
                Serilog.Log.Debug("[VampArray] 图4 回退图2：面积密度未提升 best={Best:F6} 基准={Normal:F6} 列数={Columns} 基准列数={Base} 下错量={Offset} 上错量={EvenOff} oddShift={Shift} 层偏移={LayerShift} 花高={Height}",
                    bestDensity, normalDensity, best.Columns, normalReverseArrayColumns,
                    best.OddOffset, best.EvenOffset, best.OddShift, best.OddLayerShift, best.TargetHeight);
                return FallbackToNormalReverse();
            }
            Serilog.Log.Debug("[VampArray] 图4 采用错列：列数={Columns} 基准列数={Base} step={Step} 下错量={Offset} 上错量={EvenOff} oddShift={Shift} 层间距={Pitch} 层偏移={LayerShift} 花高={Height} 密度 {Best:F6} > {Normal:F6}",
                best.Columns, normalReverseArrayColumns, best.Step, best.OddOffset, best.EvenOffset, best.OddShift,
                best.EvenPitch, best.OddLayerShift, best.TargetHeight, bestDensity, normalDensity);

            //视觉减半：与图3 同规则——半层互锁读成 2×rows 排时折回一个互锁周期（每列 rows/2 层），
            //只保留视觉 rows 排；折叠后仍以面积密度与图2 比较，有优势才采用（渲染/导出同源），否则回退图2。
            StaggeredLayout finalLayout = best;
            if (rows >= 2 && IsHalfPhaseInterlock(best))
            {
                StaggeredLayout collapsed = CollapseToInterlockPeriod(best, rectHeight, rows);
                if (collapsed != null && IsStaggeredLayoutGloballySafe(collapsed, rectWidth, rectHeight, clearance, cellImages))
                {
                    double collapsedDensity = (double)collapsed.CountIn1000Rows(UpSideWidth) / Math.Max(1, collapsed.TargetWidth);
                    if (collapsedDensity > normalDensity + 0.0000000001)
                    {
                        finalLayout = collapsed;
                        Serilog.Log.Debug("[VampArray] 图4 视觉减半采用：折叠为{Layers}层 花高={Height} 密度 {C:F6} > {Normal:F6}",
                            collapsed.EvenLayers, collapsed.TargetHeight, collapsedDensity, normalDensity);
                    }
                    else
                    {
                        Serilog.Log.Debug("[VampArray] 图4 回退图2：折叠后密度未超图2 折叠={C:F6} 基准={Normal:F6}", collapsedDensity, normalDensity);
                        return FallbackToNormalReverse();
                    }
                }
                else
                {
                    Serilog.Log.Debug("[VampArray] 图4 回退图2：折叠后接缝校验不通过");
                    return FallbackToNormalReverse();
                }
            }

            WriteableBitmap targetImage = RenderStaggeredLayout(
                sourceBitmap, finalLayout, rectWidth, rectHeight, cellImages);
            WriteableBitmap fillGrayImg = CopyAndFillWithGray(targetImage);
            tiledImage.Source = fillGrayImg;
            initBitmap4 = fillGrayImg;
            image4Layout = finalLayout;
            return finalLayout.Count;
        }


        private sealed class BitmapOpaqueData
        {
            internal readonly List<Point> Points;
            internal readonly int Width;
            internal readonly int Height;
            internal readonly Int32Rect Bounds;
            private readonly Dictionary<LayoutClearance, bool[,]> dilatedMaps = new Dictionary<LayoutClearance, bool[,]>();

            internal BitmapOpaqueData(WriteableBitmap bmp)
            {
                Points = GetOpaquePoints(bmp);
                Width = bmp.PixelWidth;
                Height = bmp.PixelHeight;
                int minX = Width;
                int minY = Height;
                int maxX = -1;
                int maxY = -1;
                foreach (Point point in Points)
                {
                    minX = Math.Min(minX, (int)point.X);
                    minY = Math.Min(minY, (int)point.Y);
                    maxX = Math.Max(maxX, (int)point.X);
                    maxY = Math.Max(maxY, (int)point.Y);
                }
                Bounds = maxX < minX
                    ? new Int32Rect(0, 0, Width, Height)
                    : new Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
            }

            internal bool[,] GetDilatedMap(LayoutClearance clearance)
            {
                lock (dilatedMaps)
                {
                    bool[,] dilated;
                    if (dilatedMaps.TryGetValue(clearance, out dilated)) return dilated;
                    int radiusX = clearance.Horizontal;
                    int radiusY = clearance.Vertical;
                    int paddedWidth = Width + radiusX * 2;
                    int paddedHeight = Height + radiusY * 2;
                    dilated = new bool[paddedWidth, paddedHeight];

                    if (radiusX <= 0 && radiusY <= 0)
                    {
                        foreach (Point point in Points)
                            dilated[(int)point.X, (int)point.Y] = true;
                    }
                    else if (radiusX <= 0)
                    {
                        //只限制纵向时按列标记，避免把横向约束也放大。
                        foreach (Point point in Points)
                        {
                            int centerX = (int)point.X;
                            int centerY = (int)point.Y + radiusY;
                            int top = Math.Max(0, centerY - radiusY);
                            int bottom = Math.Min(paddedHeight - 1, centerY + radiusY);
                            for (int y = top; y <= bottom; y++)
                                dilated[centerX, y] = true;
                        }
                    }
                    else if (radiusY <= 0)
                    {
                        //只限制横向时按行标记，避免把纵向约束也放大。
                        var rowDiff = new int[paddedHeight][];
                        foreach (Point point in Points)
                        {
                            int centerX = (int)point.X + radiusX;
                            int y = (int)point.Y;
                            int start = Math.Max(0, centerX - radiusX);
                            int end = Math.Min(paddedWidth - 1, centerX + radiusX);
                            int[] diff = rowDiff[y];
                            if (diff == null)
                            {
                                diff = new int[paddedWidth + 1];
                                rowDiff[y] = diff;
                            }
                            diff[start]++;
                            diff[end + 1]--;
                        }
                        for (int y = 0; y < paddedHeight; y++)
                        {
                            int[] diff = rowDiff[y];
                            if (diff == null) continue;
                            int coverage = 0;
                            for (int x = 0; x < paddedWidth; x++)
                            {
                                coverage += diff[x];
                                if (coverage > 0) dilated[x, y] = true;
                            }
                        }
                    }
                    else
                    {
                        //横纵净距必须同时满足：只有两轴像素边缘距离都小于净距时才冲突。
                        //用二维差分标记每个不透明点周围的矩形冲突区，避免逐点遍历横纵半径。
                        var diff = new int[paddedWidth + 1, paddedHeight + 1];
                        foreach (Point point in Points)
                        {
                            int centerX = (int)point.X + radiusX;
                            int centerY = (int)point.Y + radiusY;
                            int left = Math.Max(0, centerX - radiusX);
                            int right = Math.Min(paddedWidth - 1, centerX + radiusX);
                            int top = Math.Max(0, centerY - radiusY);
                            int bottom = Math.Min(paddedHeight - 1, centerY + radiusY);
                            diff[left, top]++;
                            diff[right + 1, top]--;
                            diff[left, bottom + 1]--;
                            diff[right + 1, bottom + 1]++;
                        }
                        for (int y = 0; y < paddedHeight; y++)
                        {
                            for (int x = 0; x < paddedWidth; x++)
                            {
                                int coverage = diff[x, y];
                                if (x > 0) coverage += diff[x - 1, y];
                                if (y > 0) coverage += diff[x, y - 1];
                                if (x > 0 && y > 0) coverage -= diff[x - 1, y - 1];
                                diff[x, y] = coverage;
                                if (coverage > 0) dilated[x, y] = true;
                            }
                        }
                    }
                    dilatedMaps.Add(clearance, dilated);
                    return dilated;
                }
            }

            //每根竖线上第一个/最后一个不透明像素的行号，无像素的列记 -1；算一次长期复用。
            private int[] columnTop;
            private int[] columnBottom;

            internal void GetColumnSpans(out int[] top, out int[] bottom)
            {
                lock (dilatedMaps)
                {
                    if (columnTop == null)
                    {
                        var tops = new int[Width];
                        var bottoms = new int[Width];
                        for (int i = 0; i < Width; i++)
                        {
                            tops[i] = -1;
                            bottoms[i] = -1;
                        }
                        foreach (Point point in Points)
                        {
                            int x = (int)point.X;
                            int y = (int)point.Y;
                            if (x < 0 || x >= Width) continue;
                            if (tops[x] < 0 || y < tops[x]) tops[x] = y;
                            if (y > bottoms[x]) bottoms[x] = y;
                        }
                        columnTop = tops;
                        columnBottom = bottoms;
                    }
                    top = columnTop;
                    bottom = columnBottom;
                }
            }

            #region 行区间表（把像素集合压成“每行若干段闭区间”，碰撞判定改为整行区间相交）
            /// <summary>
            /// 像素集合的行段表。与逐点判据**严格等价**：段相交 ⟺ 该行存在共同像素列。
            /// 既不是抽样，也不是只取轮廓——行内有洞的会按真实分段记录。
            /// </summary>
            internal sealed class RowSpanTable
            {
                internal readonly int[] Offset;   //长度 Height+1：第 y 行的段落在 Start/End 的 [Offset[y], Offset[y+1])
                internal readonly int[] Start;    //段左端（含）
                internal readonly int[] End;      //段右端（含）
                internal readonly int FirstRow;   //有内容的最小行，-1 表示整表为空
                internal readonly int LastRow;    //有内容的最大行
                internal readonly int MinX;       //全部段的严格包络
                internal readonly int MaxX;

                internal RowSpanTable(int[] offset, int[] start, int[] end,
                    int firstRow, int lastRow, int minX, int maxX)
                {
                    Offset = offset;
                    Start = start;
                    End = end;
                    FirstRow = firstRow;
                    LastRow = lastRow;
                    MinX = minX;
                    MaxX = maxX;
                }
            }

            private RowSpanTable ownRowSpans;      //本图点集的行段表
            private readonly Dictionary<LayoutClearance, RowSpanTable> dilatedRowSpans
                = new Dictionary<LayoutClearance, RowSpanTable>();   //膨胀图的行段表（按净距缓存）

            internal RowSpanTable GetOwnRowSpans()
            {
                lock (dilatedMaps)
                {
                    if (ownRowSpans == null) ownRowSpans = BuildRowSpans(Points, Height);
                    return ownRowSpans;
                }
            }

            internal RowSpanTable GetDilatedRowSpans(LayoutClearance clearance)
            {
                lock (dilatedMaps)
                {
                    RowSpanTable spans;
                    if (dilatedRowSpans.TryGetValue(clearance, out spans)) return spans;
                    //直接取旧判据用的那张膨胀图来提段，保证与逐点判据同源同口径
                    spans = BuildRowSpans(GetDilatedMap(clearance));
                    dilatedRowSpans.Add(clearance, spans);
                    return spans;
                }
            }

            //点集 → 行段表：单段行走常数级快路径，只有“行内有洞”的行才挑出来排序合并。
            private static RowSpanTable BuildRowSpans(List<Point> points, int height)
            {
                var rowMin = new int[height];
                var rowMax = new int[height];
                var rowCount = new int[height];
                for (int i = 0; i < height; i++) { rowMin[i] = int.MaxValue; rowMax[i] = -1; }

                foreach (Point point in points)
                {
                    int y = (int)point.Y;
                    if (y < 0 || y >= height) continue;
                    int x = (int)point.X;
                    if (x < rowMin[y]) rowMin[y] = x;
                    if (x > rowMax[y]) rowMax[y] = x;
                    rowCount[y]++;
                }

                //行内有洞：像素不连续，必须按真实分段记；只把这些行的 x 收出来排序，不做整份点集排序
                Dictionary<int, List<int>> holes = null;
                for (int y = 0; y < height; y++)
                {
                    if (rowCount[y] == 0 || rowCount[y] == rowMax[y] - rowMin[y] + 1) continue;
                    if (holes == null) holes = new Dictionary<int, List<int>>();
                    holes.Add(y, new List<int>());
                }
                if (holes != null)
                {
                    foreach (Point point in points)
                    {
                        int y = (int)point.Y;
                        List<int> xs;
                        if (holes.TryGetValue(y, out xs)) xs.Add((int)point.X);
                    }
                }

                var offset = new int[height + 1];
                var starts = new List<int>();
                var ends = new List<int>();
                int firstRow = -1, lastRow = -1, minX = int.MaxValue, maxX = -1;

                for (int y = 0; y < height; y++)
                {
                    offset[y] = starts.Count;
                    if (rowCount[y] == 0) continue;
                    if (firstRow < 0) firstRow = y;
                    lastRow = y;

                    List<int> holeXs;
                    if (holes != null && holes.TryGetValue(y, out holeXs))
                    {
                        holeXs.Sort();
                        int runStart = holeXs[0], runEnd = holeXs[0];
                        for (int k = 1; k < holeXs.Count; k++)
                        {
                            int x = holeXs[k];
                            if (x <= runEnd) continue;
                            if (x == runEnd + 1) { runEnd = x; continue; }
                            starts.Add(runStart);
                            ends.Add(runEnd);
                            runStart = runEnd = x;
                        }
                        starts.Add(runStart);
                        ends.Add(runEnd);
                    }
                    else
                    {
                        starts.Add(rowMin[y]);
                        ends.Add(rowMax[y]);
                    }
                    if (rowMin[y] < minX) minX = rowMin[y];
                    if (rowMax[y] > maxX) maxX = rowMax[y];
                }
                offset[height] = starts.Count;
                return new RowSpanTable(offset, starts.ToArray(), ends.ToArray(), firstRow, lastRow, minX, maxX);
            }

            //膨胀图 → 行段表：逐行扫描布尔图提连续段，一次性开销 O(宽×高)。
            private static RowSpanTable BuildRowSpans(bool[,] map)
            {
                int width = map.GetLength(0);
                int height = map.GetLength(1);
                var offset = new int[height + 1];
                var starts = new List<int>();
                var ends = new List<int>();
                int firstRow = -1, lastRow = -1, minX = int.MaxValue, maxX = -1;

                for (int y = 0; y < height; y++)
                {
                    offset[y] = starts.Count;
                    int runStart = -1;
                    for (int x = 0; x < width; x++)
                    {
                        if (map[x, y])
                        {
                            if (runStart < 0) runStart = x;
                        }
                        else if (runStart >= 0)
                        {
                            starts.Add(runStart);
                            ends.Add(x - 1);
                            if (runStart < minX) minX = runStart;
                            if (x - 1 > maxX) maxX = x - 1;
                            runStart = -1;
                        }
                    }
                    if (runStart >= 0)
                    {
                        starts.Add(runStart);
                        ends.Add(width - 1);
                        if (runStart < minX) minX = runStart;
                        if (width - 1 > maxX) maxX = width - 1;
                    }
                    if (starts.Count > offset[y])
                    {
                        if (firstRow < 0) firstRow = y;
                        lastRow = y;
                    }
                }
                offset[height] = starts.Count;
                return new RowSpanTable(offset, starts.ToArray(), ends.ToArray(), firstRow, lastRow, minX, maxX);
            }
            #endregion
        }

        private static readonly ConditionalWeakTable<WriteableBitmap, BitmapOpaqueData> opaqueDataCache
            = new ConditionalWeakTable<WriteableBitmap, BitmapOpaqueData>();

        private static BitmapOpaqueData GetOpaqueData(WriteableBitmap bmp)
        {
            return opaqueDataCache.GetValue(bmp, key => new BitmapOpaqueData(key));
        }

        //缓存一组图像对的碰撞数据，供候选偏移/层间距反复校验，避免每次重新扫描像素。
        private sealed class BitmapCollisionPair
        {
            private readonly BitmapOpaqueData data1;
            private readonly BitmapOpaqueData data2;
            private readonly int horizontalSpacing;
            private readonly LayoutClearance clearance;
            private readonly Dictionary<int, bool> safetyCache = new Dictionary<int, bool>();

            internal BitmapCollisionPair(WriteableBitmap bmp1, WriteableBitmap bmp2, int horizontalSpacing, LayoutClearance clearance)
            {
                data1 = GetOpaqueData(bmp1);
                data2 = GetOpaqueData(bmp2);
                this.horizontalSpacing = horizontalSpacing;
                this.clearance = clearance;
            }

            public bool IsSafe(int dy)
            {
                lock (safetyCache)
                {
                    bool cached;
                    if (safetyCache.TryGetValue(dy, out cached)) return cached;
                    bool safe = IsSafeByRowSpans(dy);
                    safetyCache.Add(dy, safe);
                    return safe;
                }
            }

            /// <summary>
            /// 行区间判据：与逐点判据严格等价（同一张膨胀图、同一套平移量），
            /// 段相交 ⟺ 该行存在一个被挡住的像素。
            /// 安全候选是最费时的一档（逐点写法必须扫完全部不透明点才能确认），
            /// 现在只需 200 多行的双指针比较，量级从“点数”降到“行数×段数”。
            /// 改前/改后判据已离线逐组合比对（61425 组合零不一致）并现场核验（171 条决策日志逐位相同）。
            /// </summary>
            private bool IsSafeByRowSpans(int dy)
            {
                BitmapOpaqueData.RowSpanTable blocked = data1.GetDilatedRowSpans(clearance);
                if (blocked.FirstRow < 0) return true;                  //膨胀图为空：不可能撞
                BitmapOpaqueData.RowSpanTable self = data2.GetOwnRowSpans();
                if (self.FirstRow < 0) return true;

                int xShift = horizontalSpacing + clearance.Horizontal;  //原图 x → 膨胀图列号（与旧判据同一平移量）
                int yShift = dy + clearance.Vertical;                   //原图 y → 膨胀图行号

                //严格剪枝：只有两边都有内容的行才可能冲突
                int yLo = Math.Max(blocked.FirstRow, self.FirstRow + yShift);
                int yHi = Math.Min(blocked.LastRow, self.LastRow + yShift);
                if (yLo > yHi) return true;
                //严格剪枝：横向包络不相交就整幅都不可能撞
                if (self.MaxX + xShift < blocked.MinX || self.MinX + xShift > blocked.MaxX) return true;

                for (int y = yLo; y <= yHi; y++)
                {
                    int b0 = blocked.Offset[y], b1 = blocked.Offset[y + 1];
                    if (b0 == b1) continue;
                    int selfRow = y - yShift;
                    int s0 = self.Offset[selfRow], s1 = self.Offset[selfRow + 1];
                    if (s0 == s1) continue;
                    int i = b0, j = s0;
                    while (i < b1 && j < s1)
                    {
                        int selfStart = self.Start[j] + xShift;
                        int selfEnd = self.End[j] + xShift;
                        if (blocked.End[i] < selfStart) { i++; continue; }
                        if (selfEnd < blocked.Start[i]) { j++; continue; }
                        return false;                                   //有共同像素列：不安全
                    }
                }
                return true;
            }
        }

        private static WriteableBitmap CropToOpaqueBounds(WriteableBitmap source, Int32Rect bounds)
        {
            if (bounds.X == 0 && bounds.Y == 0
                && bounds.Width == source.PixelWidth && bounds.Height == source.PixelHeight)
            {
                return source;
            }
            var cropped = new WriteableBitmap(
                bounds.Width, bounds.Height, source.DpiX, source.DpiY, source.Format, null);
            cropped.Blit(
                new Rect(0, 0, bounds.Width, bounds.Height), source,
                new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height), BlendMode.Alpha);
            return cropped;
        }

        //业务判据：左右相邻两个鞋面只要“同一条横向上的净距 ≥ 左右间隔”就合格，
        //斜向贴近不算越界——错层咬合靠的正是把鞋尖插进邻格让出的斜空隙。
        //旧写法把上下间隔也套在左右校验上（每个像素向横竖各涂出一圈），等价于要求
        //“任意两像素要么水平隔够、要么垂直也隔够”，每次插入都得额外在纵向多让一圈，
        //累积起来把本来几像素够用的错开量顶到上百像素，错层收益全被花高吃掉。
        //这里把纵向半径归零，GetDilatedMap 会走“只限制横向时按行标记”的分支，就是逐行判据。
        //它只管水平方向，垂直净距由 CreateLayerPair 负责，两条合起来才是 CreateCrossPair 的十字判据。
        private BitmapCollisionPair CreateCollisionPair(
            WriteableBitmap bmp1, WriteableBitmap bmp2, int horizontalSpacing, LayoutClearance clearance)
        {
            var rowClearance = new LayoutClearance(clearance.Horizontal, 0);
            var key = Tuple.Create(bmp1, bmp2, horizontalSpacing, rowClearance);
            lock (collisionPairCache)
            {
                BitmapCollisionPair pair;
                if (!collisionPairCache.TryGetValue(key, out pair))
                {
                    pair = new BitmapCollisionPair(bmp1, bmp2, horizontalSpacing, rowClearance);
                    collisionPairCache.Add(key, pair);
                }
                return pair;
            }
        }

        //上下咬合专用判据：把横向半径归零，GetDilatedMap 走“只限制纵向时按列标记”的分支，
        //IsSafe(dy) 的语义随之变成“同一竖列上的垂直净距 ≥ 上下间隔”，与左右判据完全对称。
        //dx 是两个图形在水平方向上的相距（奇数层嵌套时不为 0），与逐行判据用的是同一套坐标约定。
        private BitmapCollisionPair CreateLayerPair(
            WriteableBitmap upper, WriteableBitmap lower, int dx, LayoutClearance clearance)
        {
            var columnClearance = new LayoutClearance(0, clearance.Vertical);
            var key = Tuple.Create(upper, lower, dx, columnClearance);
            lock (collisionPairCache)
            {
                BitmapCollisionPair pair;
                if (!collisionPairCache.TryGetValue(key, out pair))
                {
                    pair = new BitmapCollisionPair(upper, lower, dx, columnClearance);
                    collisionPairCache.Add(key, pair);
                }
                return pair;
            }
        }

        //十字判据：同一行看水平净距、同一列看垂直净距，两条都过才算安全。
        //只用逐行判据会留一个盲区——两个像素不同行却落在同一竖列上、竖直只差一两像素时照样贴上，
        //画出来就是“上下间隔没满足参数、两个鞋样挤在一起”。反过来只用逐列判据也同样漏掉同行贴住。
        //它仍然不约束斜向像素对（Δx、Δy 都不为零），所以错层咬合依赖的斜空隙照旧保留，
        //不会退回到最初那种方框膨胀（Chebyshev）把错开量顶到上百像素的状态。
        private struct ClearanceGuard
        {
            private readonly BitmapCollisionPair horizontal;
            private readonly BitmapCollisionPair vertical;

            internal ClearanceGuard(BitmapCollisionPair horizontal, BitmapCollisionPair vertical)
            {
                this.horizontal = horizontal;
                this.vertical = vertical;
            }

            internal bool IsSafe(int dy)
            {
                return horizontal.IsSafe(dy) && vertical.IsSafe(dy);
            }
        }

        private ClearanceGuard CreateCrossPair(
            WriteableBitmap bmp1, WriteableBitmap bmp2, int horizontalSpacing, LayoutClearance clearance)
        {
            var key = Tuple.Create(bmp1, bmp2, horizontalSpacing, clearance);
            lock (crossPairCache)
            {
                ClearanceGuard guard;
                if (!crossPairCache.TryGetValue(key, out guard))
                {
                    guard = new ClearanceGuard(
                        CreateCollisionPair(bmp1, bmp2, horizontalSpacing, clearance),
                        CreateLayerPair(bmp1, bmp2, horizontalSpacing, clearance));
                    crossPairCache.Add(key, guard);
                }
                return guard;
            }
        }

        //同一竖线上上下两个形状所需的最小层间距：
        //上层在某根竖线的最下行 bottom，下层平移到同一根竖线后的最上行 top，
        //只要 dy + top - bottom 还留得住上下间隔就行，即 dy ≥ 上下间隔 + 1 + bottom - top。
        //对全部竖线取最大值就是这一档水平偏移下的最优层间距。
        //只用“每列的最上/最下像素”，一次线性扫描出结果，比逐格跑位图碰撞便宜几个量级。
        //对实心轮廓精确；若有镂空会把中间那段当成占据，结果偏保守，最终仍由整版校验裁决。
        private static int RequiredLayerPitch(
            WriteableBitmap upper, WriteableBitmap lower, int dx, int verticalGap)
        {
            int[] upperTop;
            int[] upperBottom;
            GetOpaqueData(upper).GetColumnSpans(out upperTop, out upperBottom);
            int[] lowerTop;
            int[] lowerBottom;
            GetOpaqueData(lower).GetColumnSpans(out lowerTop, out lowerBottom);

            int need = 1;
            for (int j = 0; j < lowerTop.Length; j++)
            {
                if (lowerTop[j] < 0) continue;             //下层在这根竖线上没有像素
                int i = j + dx;                            //下层第 j 列落在的绝对竖线
                if (i < 0 || i >= upperTop.Length || upperTop[i] < 0) continue;
                int required = verticalGap + 1 + upperBottom[i] - lowerTop[j];
                if (required > need) need = required;
            }
            return need;
        }

        //纵向层间距下限（2026-12 语义修订）：上下间隔 = 两个鞋样“外接框”之间的可见垂直间隙，
        //不再允许用轮廓咬合把层间距压到 rectHeight+上下间隔 以下——轮廓互让只保留给横向“左右间隔”。
        //因此同列相邻层的最小层间距恒等于外接框口径 boxPitch = rectHeight + 上下间隔，且不引入
        //为纵向压缩服务的斜向层偏移（layerShift 恒为 0）。渲染、整版校验、每千行统计据此同源。
        //横向错列咬合（把步距压到 rectWidth+左右间隔 以下以多塞一列）不受影响，仍由整版十字校验裁决。
        private int SolveTightLayerPitch(
            WriteableBitmap[] cellImages, LayoutClearance clearance, int rectHeight, int rows,
            string source, out int layerShift)
        {
            layerShift = 0;
            int boxPitch = rectHeight + clearance.Vertical;
            Serilog.Log.Debug("[VampArray] {Source} 层间距下限：外接框口径={Box} 轮廓咬合={Tight} 可省={Saved} 层偏移={Shift}",
                source, boxPitch, boxPitch, 0, 0);
            return boxPitch;
        }

        private static List<Point> GetOpaquePoints(WriteableBitmap bmp)
        {
            List<Point> points = new List<Point>();
            int width = bmp.PixelWidth;
            int height = bmp.PixelHeight;
            byte[] pixels = new byte[width * height * 4];
            // ---- 临时只读取证：夹住这个 CopyPixels——它拿的是 rectBitmap，若上一轮带锁返回过，这里就是死锁点；
            //      只看到“准备”看不到“完成”即坐实。查完即删（同样只在 ENABLE_DEBUG 下编译，两头的 #if 不能合并，
            //      否则 Release 连 CopyPixels 本身一起丢了）----
#if ENABLE_DEBUG
            Serilog.Log.Information("[VampArray][选区] GetOpaquePoints 准备 CopyPixels：{W}x{H}", width, height);
#endif
            bmp.CopyPixels(pixels, width * 4, 0);
#if ENABLE_DEBUG
            Serilog.Log.Information("[VampArray][选区] GetOpaquePoints CopyPixels 已返回");
#endif

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = (y * width + x) * 4 + 3; // Alpha通道 
                    if (pixels[index] > 30)
                        points.Add(new Point(x, y));
                }
            }
            return points;
        }

        public unsafe WriteableBitmap Flip(WriteableBitmap bmp, FlipMode flipMode)
        {
            using BitmapContext bitmapContext = bmp.GetBitmapContext(ReadWriteMode.ReadOnly);
            int width = bitmapContext.Width;
            int height = bitmapContext.Height;
            int* pixels = bitmapContext.Pixels;
            int num = 0;
            WriteableBitmap writeableBitmap = null;
            switch (flipMode)
            {
                case FlipMode.Vertical:
                    {
                        writeableBitmap = BitmapFactory.New(width, height);
                        using (BitmapContext bitmapContext3 = writeableBitmap.GetBitmapContext())
                        {
                            int* pixels3 = bitmapContext3.Pixels;
                            for (int num4 = height - 1; num4 >= 0; num4--)
                            {
                                for (int j = 0; j < width; j++)
                                {
                                    int num5 = num4 * width + j;
                                    pixels3[num] = pixels[num5];
                                    num++;
                                }
                            }
                        }
                        break;
                    }
                case FlipMode.Horizontal:
                    {
                        writeableBitmap = BitmapFactory.New(width, height);
                        using (BitmapContext bitmapContext2 = writeableBitmap.GetBitmapContext())
                        {
                            int* pixels2 = bitmapContext2.Pixels;
                            for (int i = 0; i < height; i++)
                            {
                                for (int num2 = width - 1; num2 >= 0; num2--)
                                {
                                    int num3 = i * width + num2;
                                    pixels2[num] = pixels[num3];
                                    num++;
                                }
                            }
                        }
                        break;
                    }
            }

            return writeableBitmap;
        }

        WriteableBitmap CopyAndFillWithGray(WriteableBitmap sourceBitmap)
        {
            // 创建一个新的 WriteableBitmap，大小与源位图相同
            WriteableBitmap targetBitmap = new WriteableBitmap(
                sourceBitmap.PixelWidth,
                sourceBitmap.PixelHeight,
                sourceBitmap.DpiX,
                sourceBitmap.DpiY,
                sourceBitmap.Format,
                null);

            // 锁定位图的后台缓冲区
            sourceBitmap.Lock();
            targetBitmap.Lock();
            // 获取后台缓冲区指针
            IntPtr sourcePtr = sourceBitmap.BackBuffer;
            IntPtr targetPtr = targetBitmap.BackBuffer;
            // 获取步长
            int stride = sourceBitmap.BackBufferStride;
            // 获取像素数据
            byte[] sourcePixels = new byte[stride * sourceBitmap.PixelHeight];
            byte[] targetPixels = new byte[stride * sourceBitmap.PixelHeight];
            // 复制源位图的像素数据到目标位图
            Marshal.Copy(sourcePtr, sourcePixels, 0, sourcePixels.Length);
            Array.Copy(sourcePixels, targetPixels, sourcePixels.Length);

            // 填充没有颜色的部分为灰色
            int grayValue = 0x80;               // 灰色值 0号色
            for (int i = 0; i < targetPixels.Length; i += 4)
            {
                // 检查像素是否为透明（假设透明像素的 alpha 值为 0）
                if (targetPixels[i + 3] == 0)
                {
                    targetPixels[i] = (byte)grayValue;      // B
                    targetPixels[i + 1] = (byte)grayValue;  // G
                    targetPixels[i + 2] = (byte)grayValue;  // R
                    targetPixels[i + 3] = 255;              // A (不透明)
                }
            }

            // 将修改后的像素数据复制回目标位图
            Marshal.Copy(targetPixels, 0, targetPtr, targetPixels.Length);
            // 解锁位图的后台缓冲区
            sourceBitmap.Unlock();
            targetBitmap.AddDirtyRect(new Int32Rect(0, 0, sourceBitmap.PixelWidth, sourceBitmap.PixelHeight));
            targetBitmap.Unlock();

            return targetBitmap;
        }
        /// <summary>
        /// 图片加载完成后 → 等比充满单元格（随窗体缩放自动适配）
        /// </summary>
        public void VampImage_Loaded(object sender, RoutedEventArgs e)
        {
            Image image = sender as Image;
            if (image == null || image.Source == null) return;

            //等比充满单元格，尺寸随窗体缩放自动适配；不再“测量后钉回Width”
            //（滚轮缩放已整体移除：预览图以自适应为准，看细节拉大窗口或双击应用到画布后查看）
            image.Stretch = Stretch.Uniform;
            image.Width = double.NaN;
            image.Height = double.NaN;
        }
        private void ResetImage(Image image)
        {
            switch (image.Name)
            {
                case "VampImage1":
                    image.Source = initBitmap1;
                    break;
                case "VampImage2":
                    image.Source = initBitmap2;
                    break;
                case "VampImage3":
                    image.Source = initBitmap3;
                    break;
                case "VampImage4":
                    image.Source = initBitmap4;
                    break;
            }
        }

        private void UpDownFlip_Click(object sender, RoutedEventArgs e)
        {
            if (VerticalFlip.IsChecked == true)
            {
                SaveArrayParams();      //翻转方向也是红框参数，点一下即记忆
                UpdateImage();
            }
        }

        private void LeftRightFlip_Click(object sender, RoutedEventArgs e)
        {
            if (HorizontalFlip.IsChecked == true)
            {
                SaveArrayParams();      //同上
                UpdateImage();
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // 确认扩展等场景需要真正关闭窗口并回到主界面；否则默认仅隐藏以便复用
            if (_forceClose)
            {
                base.OnClosing(e);
                return;
            }
            e.Cancel = true;  // cancels the window close    
            this.Hide();      // Programmatically hides the window（IsVisibleChanged 会随之解锁主窗口）
        }

        private void UpdateImage()
        {
            if (rectBitmap == null) return;
            WriteableBitmap sourceBitmap = GetLayoutBitmap();
            if (sourceBitmap == null) return;
            //参数或翻转变化会生成新的单元位图，先释放上一轮碰撞对，避免缓存持续累积。
            collisionPairCache.Clear();
            crossPairCache.Clear();
            //花宽回写字段，让列数搜索、诊断日志与四个 Tile 的渲染同源；
            //点翻转、换排数、切贾卡这几条路径不经过 RefreshDataCore，不回写就会拿着旧花宽算新排布。
            totalWidth = ResolveFlowerWidth();
            //诊断头部：把本轮所有输入堆在一条里，后面的候选/回退行才能单独读懂。
            Serilog.Log.Debug("[VampArray] ==== 重新排布：花宽={Width} 轮廓={RectW}x{RectH} 间隔=({HSpace},{VSpace}) 布边 L/R/T/B={L}/{R}/{T}/{B} 排数={Rows} 上下翻转={VF} 左右翻转={HF} ====",
                totalWidth, sourceBitmap.PixelWidth, sourceBitmap.PixelHeight, leftRightSpace, upDownSpace,
                leftSideWidth, rightSideWidth, UpSideWidth, DownSideWidth, rows,
                VerticalFlip.IsChecked == true, HorizontalFlip.IsChecked == true);
            //列数口径必须与 SolveArrayCenter 的 maxFit 一致：先留给第一列一个鞋宽，剩下的宽度能放几个步距。
            //旧写法 drawable/step 少算第一列，遇到 drawable%step ≥ 鞋宽（约“左右间隔/步距”的概率）
            //就系统性少画一列：图1 只数与占比偏低，图3 的基线列数也跟着被压低。
            //但即便算对了，外接框口径本身仍然偏保守，见下面那段轮廓口径搜索。
            int normalStep = sourceBitmap.PixelWidth + leftRightSpace;
            cols = normalStep > 0
                ? (totalWidth - leftSideWidth - rightSideWidth - sourceBitmap.PixelWidth) / normalStep + 1
                : 1;
            if (cols < 1) cols = 1;
            //外接框口径把“左右间隔”当成相邻外接框之间的空档，比参数本身要求的更保守：
            //业务口径是同一横向上两个鞋面轮廓的净距 ≥ 左右间隔，而鞋样是斜长形、外接框里大片空白，
            //于是每列都白让几像素，攒起来往往正好够多塞一列。这里用与图3 完全相同的判据
            //（零错列、层间距取物理下界）把列数搜到真实上限；图1 仍是正排，只是横向步距按轮廓收紧。
            int boxColumns = cols;
            WriteableBitmap normalFlipped = Flip(sourceBitmap,
                HorizontalFlip.IsChecked == true ? FlipMode.Horizontal : FlipMode.Vertical);
            if (normalFlipped != null)
            {
                //索引 (layer%2)*2+col%2 必须与 TileImage 的按排交替一致：偶排原图、奇排镜像图，列不翻转。
                WriteableBitmap[] normalCells = { sourceBitmap, sourceBitmap, normalFlipped, normalFlipped };
                var normalClearance = new LayoutClearance(leftRightSpace, upDownSpace);
                StaggeredLayout tightNormal = SolveZeroOffsetBestLayout(
                    totalWidth, sourceBitmap.PixelWidth, sourceBitmap.PixelHeight,
                    totalWidth - leftSideWidth - rightSideWidth - sourceBitmap.PixelWidth,
                    Math.Max(1, leftRightSpace), normalStep, leftSideWidth, rightSideWidth,
                    normalClearance, sourceBitmap.PixelHeight + upDownSpace, rows, normalCells, boxColumns);
                if (tightNormal != null && tightNormal.Columns > cols)
                {
                    cols = tightNormal.Columns;
                    normalStep = tightNormal.Step;
                }
            }
            Serilog.Log.Debug("[VampArray] 图1 列数搜索：外接框口径={Box} 轮廓口径={Cols} step={Step}",
                boxColumns, cols, normalStep);
            int count1 = TileImage(mainWin.vampRect, rows, cols, VampImage1, leftRightSpace, upDownSpace, leftSideWidth, normalStep, normalFlipped);
            normalArrayCount = count1;
            normalArrayHeight = initBitmap1?.PixelHeight ?? 0;
            normalArrayColumns = rows > 0 ? count1 / rows : 0;
            int count2 = TileImage180(mainWin.vampRect, rows, VampImage2, leftRightSpace, upDownSpace, leftSideWidth);
            normalReverseArrayCount = count2;
            normalReverseArrayHeight = initBitmap2?.PixelHeight ?? 0;
            normalReverseArrayColumns = rows > 0 ? count2 / rows : 0;
            int count3 = TileImage1(mainWin.vampRect, rows, VampImage3,
                leftRightSpace, upDownSpace, leftSideWidth);
            int count4 = TileImage180_1(mainWin.vampRect, rows, VampImage4, upDownSpace, leftRightSpace, leftSideWidth);
            //诊断结论：false 就是看图时看到的“回退到图1/图2”。
            Serilog.Log.Debug("[VampArray] ==== 单元鞋面数：图1={C1} 图2={C2} 图3={C3} 图4={C4}；图3采用错列={S3} 图4采用错列={S4} ====",
                count1, count2, count3, count4, image3Layout != null, image4Layout != null);
            ShowResult(count1, count2, count3, count4);
        }

        // 窄屏（1366×768、1920@150% 等）下顶部参数条会被横向滚动，而那条滚动条是透明浮层、缺省不可见，
        // 客户往往不知道能拖；WPF 的滚轮只驱动垂直偏移，本条 VerticalScrollBarVisibility=Disabled 后
        // 滚轮事件直接冒泡走掉，所以这里手动把它折成横向偏移。
        // 只在真滚得动（ScrollableWidth>0）时消费：宽屏下事件原样继续冒泡，窗口其他滚轮行为逐字不变。
        private void TopBarScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var bar = (ScrollViewer)sender;
            if (bar.ScrollableWidth <= 0) return;
            bar.ScrollToHorizontalOffset(bar.HorizontalOffset - e.Delta);
            e.Handled = true;
        }

        private void TextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            // 只允许输入数字
            if (!Regex.IsMatch(e.Text, "^[0-9]+$"))
                e.Handled = true;
        }

        // 窗口级回车单点接管：隧道事件先于任何控件处理，焦点在窗内任意位置按回车都执行刷新
        // （原 7 个框级 PreviewKeyDown 处理器已拆挂并删除，避免双通道重复重算）。
        // 不置 e.Handled：保留回车对按钮等焦点控件的原有激活行为。
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
                RefreshDataCore();
        }
        private void Rows_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (rectBitmap == null) return;
            //按选中索引而非文本映射(选项顺序 第1行/第2行/第4行 → 0/1/2 对应 rows=1/2/4)，
            //避免语言字典把文本改成“第N行”后与旧 switch 的“N排”失配致下拉不生效
            switch (Rows.SelectedIndex)
            {
                case 0: rows = 1; break;
                case 1: rows = 2; break;
                case 2: rows = 4; break;
                default: return;
            }
            SaveArrayParams();          //换排数即记忆（构造期回显时 rectBitmap 尚为 null，走不到这里）
            UpdateImage();
        }

        /// <summary>
        /// 刷新数据，重新获取选中的鞋样数据和四个排版位图
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void RefreshData_Click(object sender, RoutedEventArgs e)
        {
            RefreshDataCore();
        }

        // 刷新核心：全量回读面板参数(不依赖各框 Enter 提交) + 重取底图单元 + 重排四宫格。
        // 按钮与七个参数框的回车统一走这里，改任一值后回车/点按钮均即时生效。
        // （左右料/上下料两框的 Enter 处理器本就是注释掉的死代码，不参与计算，此处不拾取）
        private void RefreshDataCore()
        {
            int space;
            if (int.TryParse(TotalWidth.Text, out space)) totalWidth = space;
            if (int.TryParse(UpDownSpace.Text, out space)) upDownSpace = space;
            if (int.TryParse(LeftRightSpace.Text, out space)) leftRightSpace = space;
            if (int.TryParse(LeftSideWidth.Text, out space)) leftSideWidth = space;
            if (int.TryParse(RightSideWidth.Text, out space)) rightSideWidth = space;
            if (int.TryParse(UpSideWid.Text, out space)) UpSideWidth = space;
            if (int.TryParse(DownSideWid.Text, out space)) DownSideWidth = space;
            //参数收口点顺手记忆：放在重排之前，后面取底图/排版即便抛异常，这次填的数也已经记住了
            SaveArrayParams();
            //同上：刷新数据/参数框回车走的是整幅原图，需带上主体掩码才能剪掉外围
            validPixelCount = CreateRectImage(mainWin.totalViewBitmap, mainWin.vampRect, mainWin.excludeColors, GetSelectedVampBody());
            VampImage.Source = rectBitmap;
            UpdateImage();
        }

        private void JacSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (rectBitmap == null) return;
            if (jacSelect.SelectedItem != null)
            {
                if (jacSelect.SelectedIndex == mainWin.jacBarNum) return;
                string temp = jacSelect.SelectedValue.ToString();
                temp = temp.Replace("System.Windows.Controls.ComboBoxItem: ", "");
                switch (temp)
                {
                    case "贾卡-1":
                        var mainImg = mainWin.writeableVamps[0];
                        if (mainImg != null)
                        {
                            var img = mainImg.ConvertToWriteableBitmap();
                            CreateRectImage(img, mainWin.vampRect, mainWin.excludeColors);
                            UpdateImage();
                        }
                        else
                        {
                            MessageBox.Show((String)Application.Current.FindResource("JacquardDataNotFound"));
                        }
                        break;
                    case "贾卡-2":
                        var mainImg2 = mainWin.writeableVamps[1];
                        //Console.WriteLine("basicImages.Length=" + mainWin.basicImages.Length);
                        if (mainImg2 != null)
                        {
                            var img = mainImg2.ConvertToWriteableBitmap();
                            CreateRectImage(img, mainWin.vampRect, mainWin.excludeColors);
                            UpdateImage();
                        }
                        else
                        {
                            MessageBox.Show((String)Application.Current.FindResource("JacquardDataNotFound"));
                        }
                        break;
                    case "贾卡-3":
                        var mainImg3 = mainWin.writeableVamps[2];
                        if (mainImg3 != null)
                        {
                            var img = mainImg3.ConvertToWriteableBitmap();
                            CreateRectImage(img, mainWin.vampRect, mainWin.excludeColors);
                            UpdateImage();
                        }
                        else
                        {
                            MessageBox.Show((String)Application.Current.FindResource("JacquardDataNotFound"));
                        }
                        break;
                    default:
                        break;
                }
            }
        }

        private void image_MouseDown(object sender, MouseButtonEventArgs e)
        {
            //双击画面 与 点状态条上的“导出数据”按钮 必须是同一件事，所以两条入口都只转发到下面的 ImportVampImage，不复制一份逻辑。
            if (e.ClickCount == 2) // 双击 
                ImportVampImage(((Image)sender).Name);
        }

        //状态条上的“导出数据”按钮：Tag 里放本格画面的名字（VampImage1..4），点一下等价于双击该画面。
        private void ImportVampImage_Click(object sender, RoutedEventArgs e)
        {
            ImportVampImage((string)((FrameworkElement)sender).Tag);
        }

        /// <summary>
        /// 把 imageName 所在格的鞋面图扩展进该格下拉框选中的 B~F 区（确认 → 建列 → 花高对齐 → 写 basicImages → 刷新主界面后关窗）。
        /// imageName 同时用于定位该格的下拉框 cboxChooseImportVampImageN 与原始图 initBitmapN，取值 VampImage1..4。
        /// 唯一实现，由 image_MouseDown（双击）与 ImportVampImage_Click（按钮）共用。
        /// </summary>
        private void ImportVampImage(string imageName)
        {
            bool closeWindow = false;
            int i = 1;//双击选择的第几幅图（BCDEF）
            //下面这对花括号是原先 if (e.ClickCount == 2) 的代码块：判断已上移到两条入口，此处特意原样保留，
            //使这 120 行逻辑不因抽方法而整体缩进一级，diff 可逐行与改前对上；closeWindow/i 仍声明在块外供末尾使用。
            {
                int formertotalBmpHeight = mainWin.totalBmpHeight;
                string selectedName = "";
                switch (imageName)
                {
                    case "VampImage1":
                        selectedName = cboxChooseImportVampImage1.Text;
                        break;
                    case "VampImage2":
                        selectedName = cboxChooseImportVampImage2.Text;
                        break;
                    case "VampImage3":
                        selectedName = cboxChooseImportVampImage3.Text;
                        break;
                    case "VampImage4":
                        selectedName = cboxChooseImportVampImage4.Text;
                        break;
                    default:
                        break;
                }
                // 显示确认对话框
                System.Windows.Forms.DialogResult result = System.Windows.Forms.MessageBox.Show(
                    "您确定要此扩展到" + selectedName + "区吗？",
                    "确认",
                    System.Windows.Forms.MessageBoxButtons.YesNo,
                    System.Windows.Forms.MessageBoxIcon.Question);

                for (int jacNum = 0; jacNum < mainWin.jacBarNum; jacNum++)
                {
                    var mainImg = mainWin.writeableVamps[jacNum]; ;
                    if (mainImg != null)
                    {
                        var img = mainImg.ConvertToWriteableBitmap();
                        CreateRectImage(img, mainWin.vampRect, mainWin.excludeColors);
                        OverlayIsolatedPixels();    //方案B：补回被泛洪漏掉的孤立色块(如红十字)，底图仍为本贾卡自己的泛洪结果
                        UpdateImage();
                        WriteableBitmap initBitmap = null;
                        switch (imageName)
                        {
                            case "VampImage1":
                                initBitmap = initBitmap1;
                                break;
                            case "VampImage2":
                                initBitmap = initBitmap2;
                                break;
                            case "VampImage3":
                                initBitmap = initBitmap3;
                                break;
                            case "VampImage4":
                                initBitmap = initBitmap4;
                                break;
                            default:
                                break;
                        }
                        // 根据用户的选择执行相应操作
                        if (result == System.Windows.Forms.DialogResult.Yes)
                        {
                            if (selectedName != "")
                            {
                                i = keyValuePairs[selectedName];
                                int totalBmpHeight = (int)initBitmap.Height;
                                int width = (int)initBitmap.Width;
                                //(widthExtensionWindow)((TextBox)WidthUni.Children[i]).Text;
                                #region 创建出指定位置（BCDEF）   扩展后的宽度 
                                widthExtensionWindow.Window_Loaded(null, null);
                                widthExtensionWindow.loadedFlag = true;
                                widthExtensionWindow.skipUsedBlockGuard = true;     //本路径只把该位置宽度灌成 >0、不删块，豁免"排列引用块被归0"校验（那是给手工改花宽用的），否则误伤自动排列
                                //排列公式不属于“把鞋面扩展到某区”这个动作的语义，绝不在这里整串覆盖：
                                //上面 Window_Loaded 已把用户现有排列回填进 ExpressionText，原先写法用 "{letter}*1" 盖掉它，
                                //OKButton_Click 再把它写回 expressList，结果“扩展到E区”把排列由 a*1 改成 e*1，A 块从排列里凭空消失。
                                //口径与 MainWindow.PasteCopyToColumn 完全一致（用户 2026-10-19 裁决：既不替换也不追加，
                                //要让它真正参与编织由用户自己在公式里补字母，自动追加属越权）。
                                //仅当工程尚无排列(空串)时才退化出这一列：空串会让 CalculateWidth 首行 return false，
                                //headless 下变成一个无人应答的“表达式错误”模态框并中止整个导出。
                                if (string.IsNullOrWhiteSpace(widthExtensionWindow.ExpressionText.Text))
                                    widthExtensionWindow.ExpressionText.Text = selectedName.ToLower() + "*1";
                                ((TextBox)widthExtensionWindow.WidthUni.Children[i]).Text = width.ToString();
                                widthExtensionWindow.OKButton_Click(null, null);
                                mainWin.ClearSelectionUI(JacSelectMode.Vamp1, true);
                                mainWin.currentJacStyleIndex = i;//调用扩展宽度后currentJacStyleIndex被默认为-1，需修改为当前贾卡位
                                mainWin.recordJacStyleIndex = i;
                                #endregion
                                #region 先使用增减行列将花高增到指定大小否则会导致坐标出现负值
                                AddOrSubWHPage addOrSubWHPage = new AddOrSubWHPage(mainWin);
                                addOrSubWHPage.targetStyleIndex = i;      //显式指定增减花高的目标分块（本次要建的 B~F 列），不再依赖排列首项，否则前置校验一旦提前返回会把增减打到主体 A 上
                                // [FIX-ARR] 差值基准必须与 AddOrSubWHPage 的受力对象同源，不能取“全局 totalBmpHeight”。
                                // 增减行列改的是 basicImages[seleJacIndex][i] 这一块（它的 beforeHeight 取的就是它，见 OkButton_Click 开头），
                                // 旧写法拿“当前显示块的高”当基准，两者不等高时差值就是错的：2026-11-14 现场埋点实测
                                // 显示块 E=486、目标块 F=294、目标高=481 ⇒ 差值 = 481-486 = -5 ⇒ F 被“删 5 行”改成 289，
                                // 比应有的 481 少 192 行（花高少 384 横列：状态栏显示 578 而非 962，十字光标靶线只覆盖上半区）。
                                // 目标块尚未建（null 或 0 高）时退回全局口径，与 OkButton_Click 自身“取不到块就退到 jacVarCanvas[0]”一致。
                                int baseBlockHeight = 0;
                                if (mainWin.seleJacIndex >= 0 && mainWin.seleJacIndex < mainWin.basicImages.Length
                                    && mainWin.basicImages[mainWin.seleJacIndex] != null
                                    && i >= 0 && i < mainWin.basicImages[mainWin.seleJacIndex].Count)
                                    baseBlockHeight = (mainWin.basicImages[mainWin.seleJacIndex][i] as BitmapSource)?.PixelHeight ?? 0;
                                int differenceHeight = totalBmpHeight - (baseBlockHeight > 0 ? baseBlockHeight : mainWin.totalBmpHeight);
                                if (differenceHeight < 0)
                                {
                                    addOrSubWHPage.AddHeightRadioButton.IsChecked = false;
                                    addOrSubWHPage.CutHeightRadioButton.IsChecked = true;
                                }
                                addOrSubWHPage.IntTextHT.Text = (0).ToString();
                                addOrSubWHPage.IntTextHH.Text = (Math.Abs(differenceHeight)).ToString();
                                addOrSubWHPage.OkButton_Click(null, null);
                                #endregion
                                #region 目标图设置
                                WriteableBitmap basicImage = new WriteableBitmap(width, totalBmpHeight, 96, 96, PixelFormats.Bgra32, null);
                                DrawMethods.ClearToColor(basicImage, Colors.Gray);
                                DrawMethods.CopyRectangleRegion(0, 0, basicImage, initBitmap, true);
                                mainWin.basicImages[jacNum][i] = basicImage;
                                #endregion
                                #region 主图位置变更后需重新获取鞋面区域否则第二贾卡会获取异常
                                Point SelectVamp1Top = new Point((mainWin.totalBmpWidth - rectBitmap.Width), mainWin.totalBmpHeight - rectBitmap.Height);
                                //mainWin.vampRect = new System.Drawing.Rectangle((int)Canvas.GetLeft(mainWin.VisibleSelectVamp1), (int)Canvas.GetTop(mainWin.VisibleSelectVamp1) + totalBmpHeight - formertotalBmpHeight, (int)rectBitmap.Width, (int)rectBitmap.Height);
                                #endregion
                                mainWin.changeDataPoint = new List<(int, int)>();
                                if (mainWin.colorDatas[jacNum][i] != null)
                                {
                                    var colorArray = ImageProcessing.RecordColorToArray((WriteableBitmap)mainWin.basicImages[jacNum][i], mainWin.standardColors);
                                    mainWin.colorDatas[jacNum][i] = colorArray;
                                    mainWin.changeDataPoint.Add((jacNum, i));
                                    mainWin.JacCombCanvasAll[jacNum][i] = null;
                                }
                                #region [FIX-ARR] 按位图真值回写几何账本（治本）
                                // ③④两步只换了 basicImages[jacNum][i] 与 colorDatas[jacNum][i]，几何账本
                                // （basicWidths/basicHeights、预览层、隐色层、totalBmpHeight/newPtnHeight、jacSize）
                                // 全停在②增减行列算出的那个值上。而显示链 UpdateCanvas 是按 basicHeights[排列末项] 发布
                                // 状态栏花高(×2)与十字光标靶线的（MainWindow.xaml.cs L19406 / L19459），账本不跟着位图走就出现
                                // 2026-11-14 现场实测的“块已 481、账本仍 289 ⇒ 花高显示 578 而非 962、289 行以下 CollapseCrosshair”。
                                // 收口口径照「插入行列完成」(MainWindow.xaml.cs L5040-5072) 与 AddOrSubWHPage 收尾逐条搬过来，
                                // 但**不调 BasicImageFromSize**：它的语义是“把位图改成账本说的尺寸”（尺寸不符就重建块并重排 colorDatas），
                                // 方向与本次相反，且会顺手改动其它块。
                                // 本处也不调 CreateJacFromData/DoStep：窗口关闭后的收尾显示链
                                // （SelectOneBasicImage→CreateJacFromData→UpdateCanvas）会按已修正的账本重新发布宽高。
                                // 提醒后来者：本 region 位于外层 for(jacNum) 之内，多贾卡时会跑 jacBarNum 遍；取值全部来自
                                // “当时的位图真值”，不依赖上一轮结果，故每遍都收敛到同一最终态（幂等），不要在这里加增量式累加。
                                for (int l = 0; l < mainWin.basicImages.Length; l++)
                                {
                                    if (mainWin.basicImages[l] == null || i < 0 || i >= mainWin.basicImages[l].Count) continue;
                                    var block = mainWin.basicImages[l][i];
                                    if (block == null) continue;
                                    int blockW = (int)block.Width, blockH = (int)block.Height;
                                    // 0/负尺寸的块是历史遗留的非法位图（AddOrSubWHPage「不允许把当前块的某个维度整块删空」
                                    // 那段注释记录了 2026-11-03 实测过的“0 高度非法位图”，旧存档里可能仍带着这种块），
                                    // 而 new WriteableBitmap 遇 0 维直接抛，会让整条自动排版链路在步骤④之后中断。
                                    // 健康数据恒不为 0，这里只是把非法块挡在重建之外（同时不动它的垫纱层，维持现状）。
                                    if (blockW <= 0 || blockH <= 0) continue;
                                    bool rebuiltBuffer = false;
                                    //预览层/隐色层只在缓冲尺寸与本块位图不符（或从未建）时重建；尺寸已一致就原样保留，
                                    //免得把预览层里已有的内容无谓清空（「增减行列」真改了行高时本来就会重建，两者叠加无副作用）。
                                    //隐色层面积必须等于色号数组长度，否则「粘贴提交守卫」的 sizePaired 恒为 false。
                                    if (mainWin.basicPreviewImages[l] != null && i < mainWin.basicPreviewImages[l].Count)
                                    {
                                        var previewBuf = mainWin.basicPreviewImages[l][i];
                                        if (previewBuf == null || (int)previewBuf.Width != blockW || (int)previewBuf.Height != blockH)
                                        {
                                            mainWin.basicPreviewImages[l][i] = new WriteableBitmap(blockW, blockH, 96, 96, PixelFormats.Bgra32, null);
                                            rebuiltBuffer = true;
                                        }
                                    }
                                    if (mainWin.basicColorHiddenImages[l] != null && i < mainWin.basicColorHiddenImages[l].Count)
                                    {
                                        var hiddenBuf = mainWin.basicColorHiddenImages[l][i];
                                        if (hiddenBuf == null || (int)hiddenBuf.Width != blockW || (int)hiddenBuf.Height != blockH)
                                        {
                                            mainWin.basicColorHiddenImages[l][i] = new WriteableBitmap(blockW, blockH, 96, 96, PixelFormats.Bgra32, null);
                                            rebuiltBuffer = true;
                                        }
                                    }
                                    //垫纱效应随尺寸失效，交由收尾的 CreateConnectJacCombNew 重建（同「插入行列完成」L5028）
                                    if (rebuiltBuffer && mainWin.JacCombCanvasAll[l] != null && i < mainWin.JacCombCanvasAll[l].Count)
                                        mainWin.JacCombCanvasAll[l][i] = null;
                                }
                                // 块轴→宽高账本整体重算（上界钳位语义见 MainWindow.BlockIterBound），null 块宽高一并归 0
                                if (mainWin.seleJacIndex >= 0 && mainWin.seleJacIndex < mainWin.basicImages.Length
                                    && mainWin.basicImages[mainWin.seleJacIndex] != null)
                                {
                                    for (int c = 0; c < MainWindow.BlockIterBound(mainWin.basicImages[mainWin.seleJacIndex].Count, mainWin.basicWidths.Length); c++)
                                    {
                                        var col = mainWin.basicImages[mainWin.seleJacIndex][c];
                                        if (col == null)
                                        {
                                            mainWin.basicWidths[c] = 0;
                                            mainWin.basicHeights[c] = 0;
                                        }
                                        else
                                        {
                                            mainWin.basicWidths[c] = (int)col.Width;
                                            mainWin.basicHeights[c] = (int)col.Height;
                                        }
                                    }
                                }
                                // 全局高取本次目标块的账本值（已与位图对齐），newPtnHeight 与状态栏花高同源(×2)，
                                // 它同时被 KMO/EL 导出当横列数消费（FileRWProcess L2940），此前全程无人维护。
                                // 取 seleJacIndex 层而非硬编码贾卡0，口径同「插入行列完成」L5059。
                                if (i >= 0 && i < mainWin.basicHeights.Length)
                                {
                                    mainWin.totalBmpHeight = mainWin.basicHeights[i];
                                    mainWin.newPtnHeight = mainWin.PtnHeightOf(mainWin.totalBmpHeight);
                                }
                                mainWin.UpdateJacSize();
                                #endregion
                            }
                            mainWin.ClearSelect();
                            mainWin.color1.Visibility = Visibility.Collapsed;
                            mainWin.color2.Visibility = Visibility.Collapsed;
                            mainWin.color3.Visibility = Visibility.Collapsed;
                            mainWin.RectangleAreaButton.IsChecked = false;
                            mainWin.vampExtendShowFlag = true;
                            //mainWin.currentJacStyleIndex = -1;
                            mainWin.VampSelect.IsChecked = false;
                            mainWin.DoStep();
                            closeWindow = true;
                        }
                        else
                        {
                            break;
                        }
                    }
                }
            }
            if (closeWindow)
            {
                int capturedI = i;
                // 延迟到 MouseDown 事件处理完毕后再关闭：避免在鼠标按下事件中销毁窗口导致 OS 把前台焦点判给外部程序
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
                {
                    _forceClose = true;
                    this.Close();
                    #region 主界面显示扩展后的图
                    mainWin.currentJacStyleIndex = capturedI;
                    mainWin.CreateConnectJacCombNew();//鞋面扩展
                    mainWin.SelectOneBasicImage(capturedI);
                    //自动扩展用新位图对象替换了 basicImages[sele][i] 的引用(见上方 L1534)，但显示链
                    //SelectOneBasicImage→CreateJacFromData→UpdateCanvas 只重建 jacVarCanvas，不给 jacImage 赋值。
                    //包边主图管线读写的是 jacImage 字段(见 UCJacSide.jacSide)，不同步就会仍指向被替换掉的旧对象，
                    //画面显示新图而包边按旧对象定位/写入、结果落不回当前块。按 L16521/L18411 同口径回灌，恢复不变量。
                    if (mainWin.seleJacIndex >= 0 && mainWin.seleJacIndex < mainWin.basicImages.Length
                        && mainWin.basicImages[mainWin.seleJacIndex] != null
                        && capturedI >= 0 && capturedI < mainWin.basicImages[mainWin.seleJacIndex].Count)
                        mainWin.jacImage = mainWin.basicImages[mainWin.seleJacIndex][capturedI] as WriteableBitmap;
                    ((Label)mainWin.OrderGrid.Children[capturedI]).FontSize = 20;
                    mainWin.SetScaleRatio(mainWin.verDensity, mainWin.horDensity);
                    mainWin.SetImageToCenter();
                    #endregion
                    // owned 窗口关闭后 OS 应自动激活 owner，保险再强制一次
                    ForceForegroundToMain();
                }));
            }
        }
    }
}
