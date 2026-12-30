using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using WarpKnittingCAD.Model.Models;

namespace WarpKnittingCAD.Model
{
    public class MainWindowModel : INotifyPropertyChanged
    {
        public MainWindowModel()
        {

            foreach (GradientType type in Enum.GetValues(typeof(GradientType)))
            {
                GradientTypes.Add(new EnumItem<GradientType> { Value = type });
            }

            _chainEditorHidden = false;

            // 先获取一次初始值
            UpdateLocalizedTexts();

            // 订阅全局语言切换事件
            TotalSetting.LanguageChanged += OnLanguageChanged;
        }

        #region 喷墨渐变
        //public ObservableCollection<string> GradientTypes { get; }

        public enum GradientType
        {
            Exponential,  // 指数渐变
            Ripple,      // 水波纹渐变
            Reciprocal   // 倒数渐变
        }

        public ObservableCollection<EnumItem<GradientType>> GradientTypes { get; set; }
            = new ObservableCollection<EnumItem<GradientType>>();

        //改为枚举类型
        private GradientType _selectedGradientType;
        public GradientType SelectedGradientType
        {
            get => _selectedGradientType;
            set
            {
                _selectedGradientType = value;
                OnPropertyChanged();
                UpdateControlStates(); // 更新控件状态
                UpdateGradient(); // 更新渐变参数
            }
        }

        //public ObservableCollection<string> chineseFontNames { get; set; }
        //public ObservableCollection<string> SelectedFontFamily { get; set; }
        #region 滑块参数
        //（滑块一）最小值
        private double _exponentSliderMin;
        public double ExponentSliderMin
        {
            get => _exponentSliderMin;
            set => SetProperty(ref _exponentSliderMin, value);
        }
        //（滑块一）最大值
        private double _exponentSliderMax;
        public double ExponentSliderMax
        {
            get => _exponentSliderMax;
            set => SetProperty(ref _exponentSliderMax, value);
        }
        //（滑块一）默认值
        private double _exponentValue;
        public double ExponentValue
        {
            get => _exponentValue;
            set => SetProperty(ref _exponentValue, value);
        }

        private bool _phaseShiftSliderEnabled;
        public bool PhaseShiftSliderEnabled
        {
            get => _phaseShiftSliderEnabled;
            set => SetProperty(ref _phaseShiftSliderEnabled, value);
        }

        //DensitySliderTwo 密度二isEnabled属性
        private bool _densitySliderTwoEnabled;
        public bool DensitySliderTwoEnabled
        {
            get => _densitySliderTwoEnabled;
            set => SetProperty(ref _densitySliderTwoEnabled, value);
        }
        #endregion

        #region 方向单选按钮
        //线-单选按钮
        private bool _islinearBtnSelected = true;
        public bool IslinearBtnSelected
        {
            get => _islinearBtnSelected;
            set
            {
                if (SetProperty(ref _islinearBtnSelected, value))
                {
                    // 如果此属性被设为true，则更新其他属性为false
                    if (value)
                    {
                        IsCenterBtnSelected = false;
                    }
                    UpdateDisplayText();
                }
            }
        }

        //中心-单选按钮
        private bool _isCenterBtnSelected;
        public bool IsCenterBtnSelected
        {
            get => _isCenterBtnSelected;
            set
            {
                if (SetProperty(ref _isCenterBtnSelected, value))
                {
                    if (value)
                    {
                        IslinearBtnSelected = false;
                        IsBottomToTopSelected = false;
                        IsLeftToRightSelected = false;
                    }
                    UpdateDisplayText();
                }
            }
        }

        //上下-单选按钮
        private bool _isBottomToTopSelected = true;
        public bool IsBottomToTopSelected
        {
            get => _isBottomToTopSelected;
            set
            {
                if (SetProperty(ref _isBottomToTopSelected, value))
                {
                    if (value)
                    {
                        IsLeftToRightSelected = false;
                    }
                    UpdateDisplayText();
                }
            }
        }
        //左右-单选按钮
        private bool _isLeftToRightSelected;
        public bool IsLeftToRightSelected
        {
            get => _isLeftToRightSelected;
            set
            {
                if (SetProperty(ref _isLeftToRightSelected, value))
                {
                    if (value)
                    {
                        IsBottomToTopSelected = false;
                    }
                    UpdateDisplayText();
                }
            }
        }
        #endregion


        #region tip信息
        //指数参数提示--显示
        private string _exponentTip = "Visible";
        public string ExponentTip
        {
            get => _exponentTip;
            set { SetProperty(ref _exponentTip, value); }
        }
        //水波纹渐变提示 - 显示
        private string _sintTip = "Collapsed";
        public string SintTip
        {
            get => _sintTip;
            set { SetProperty(ref _sintTip, value); }
        }
        //倒数参数提示 -显示
        private string _countdownTip = "Collapsed";
        public string CountdownTip
        {
            get => _countdownTip;
            set { SetProperty(ref _countdownTip, value); }
        }
        #endregion

        #region 滑块文本
        // TextBlock要绑定的文本
        private string _displayTextOne;
        public string DisplayTextOne
        {
            get => _displayTextOne;
            set => SetProperty(ref _displayTextOne, value);
        }

        private string _displayTextTwo;
        public string DisplayTextTwo
        {
            get => _displayTextTwo;
            set => SetProperty(ref _displayTextTwo, value);
        }

        // TextBlock要绑定的文本
        private string _parameterText;
        public string ParameterText
        {
            get => _parameterText;
            set => SetProperty(ref _parameterText, value);
        }
        // TextBlock要绑定的文本
        private string _phaseShiftText;
        public string PhaseShiftText
        {
            get => _phaseShiftText;
            set => SetProperty(ref _phaseShiftText, value);
        }
        #endregion

        private void UpdateControlStates()
        {
            switch (SelectedGradientType)
            {
                case GradientType.Exponential:
                    DensitySliderTwoEnabled = true;
                    ExponentSliderMin = 0.1;
                    ExponentSliderMax = 10;
                    ExponentValue = 1;
                    PhaseShiftSliderEnabled = false;
                    ParameterText = Application.Current.FindResource("Param_Exponent") as string;
                    ExponentTip = "Visible";
                    SintTip = "Collapsed";
                    CountdownTip = "Collapsed";
                    break;
                case GradientType.Ripple:
                    DensitySliderTwoEnabled = false;
                    ExponentSliderMin = 1;
                    ExponentSliderMax = 30;
                    ExponentValue = 1;
                    PhaseShiftSliderEnabled = true;
                    ParameterText = Application.Current.FindResource("Param_Wave") as string;
                    ExponentTip = "Collapsed";
                    SintTip = "Visible";
                    CountdownTip = "Collapsed";
                    break;
                case GradientType.Reciprocal:
                    DensitySliderTwoEnabled = true;
                    ExponentSliderMin = 0;
                    ExponentSliderMax = 20;
                    ExponentValue = 3;
                    PhaseShiftSliderEnabled = false;
                    ParameterText = Application.Current.FindResource("Param_Reciprocal") as string;
                    ExponentTip = "Collapsed";
                    SintTip = "Collapsed";
                    CountdownTip = "Visible";
                    break;

                default:
                    DensitySliderTwoEnabled = true;
                    PhaseShiftSliderEnabled = false;
                    break;
            }
        }

        // --- 根据选中的布尔属性来更新显示文本 ---
        private void UpdateDisplayText()
        {
            if (IsCenterBtnSelected)
            {
                DisplayTextOne = Application.Current.FindResource("Den_Center") as string;
                DisplayTextTwo = Application.Current.FindResource("Den_Edge") as string;
            }
            else
            {
                if (IsBottomToTopSelected)
                {
                    DisplayTextOne = Application.Current.FindResource("Den_Top") as string;
                    DisplayTextTwo = Application.Current.FindResource("Den_Bottom") as string;
                }
                else
                {
                    DisplayTextOne = Application.Current.FindResource("Den_Right") as string;
                    DisplayTextTwo = Application.Current.FindResource("Den_Left") as string;
                }
            }
        }
        #endregion

        #region 数据编辑
        //isEnabled属性
        private bool _chainEditorHidden;
        public bool ChainEditorHidden
        {
            get => _chainEditorHidden;
            set => SetProperty(ref _chainEditorHidden, value);
        }

        #endregion

        #region 登录名称
        private User _loggingUser;

        // 当前登录的用户对象
        public User LoggingUser
        {
            get => _loggingUser;
            set
            {
                if (_loggingUser != value)
                {
                    _loggingUser = value;
                    OnPropertyChanged();

                    OnPropertyChanged(nameof(CurrentUserDisplayString));
                }
            }
        }

        private string _currentUserDisplayString;
        public string CurrentUserDisplayString
        {
            get => _currentUserDisplayString;
            set
            {
                _currentUserDisplayString = value;
                OnPropertyChanged(); // 通知前端刷新
            }
        }
        #endregion

        #region 权限设置
        // 用户管理isEnabled属性
        private bool _userManagementEnabled;
        public bool UserManagementEnabled
        {
            get => _userManagementEnabled;
            set => SetProperty(ref _userManagementEnabled, value);
        }

        #endregion

        #region 滚动条焦点
        private bool _isMoveMode;
        public bool IsMoveMode
        {
            get => _isMoveMode;
            set
            {
                if (_isMoveMode != value)
                {
                    _isMoveMode = value;
                    OnPropertyChanged();
                }
            }
        }
        #endregion

        #region 状态栏
        //就绪
        private string _statusPrompt;
        public string StatusPrompt
        {
            get => _statusPrompt;
            set
            {
                _statusPrompt = value;
                OnPropertyChanged(); // 通知前端刷新
            }
        }

        //第几贾卡
        private string _jacInfoPrompt;
        public string JacInfoPrompt
        {
            get => _jacInfoPrompt;
            set
            {
                _jacInfoPrompt = value;
                OnPropertyChanged(); // 通知前端刷新
            }
        }

        private int _patternModel;
        public int PatternModel
        {
            get => _patternModel;
            set
            {
                _patternModel = value;
                OnPropertyChanged(); // 通知前端刷新
                UpdateJacInfoPrompt();
            }
        }

        private int _seleJacIndex;
        public int SeleJacIndex
        {
            get => _seleJacIndex;
            set
            {
                _seleJacIndex = value;
                OnPropertyChanged(); // 通知前端刷新
                UpdateJacInfoPrompt();
            }
        }



        //花高花宽
        private string _patternSize;
        public string PatternSize
        {
            get => _patternSize;
            set
            {
                _patternSize = value;
                OnPropertyChanged(); // 通知前端刷新
            }
        }

        private int _totalBmpWidth;
        public int TotalBmpWidth
        {
            get => _totalBmpWidth;
            set
            {
                if (_totalBmpWidth != value)
                {
                    _totalBmpWidth = value;
                    OnPropertyChanged();
                    UpdatePatternSize(); // 宽高改变了，立刻刷新状态栏
                }
            }
        }

        private int _totalBmpHeight;
        public int TotalBmpHeight
        {
            get => _totalBmpHeight;
            set
            {
                if (_totalBmpHeight != value)
                {
                    _totalBmpHeight = value;
                    OnPropertyChanged();
                    UpdatePatternSize(); // 宽高改变了，立刻刷新状态栏
                }
            }
        }

        //矩形高
        private string _rectangleHeight;
        public string RectangleHeight
        {
            get => _rectangleHeight;
            set
            {
                _rectangleHeight = value;
                OnPropertyChanged(); // 通知前端刷新
            }
        }

        //矩形宽
        private string _rectangleWidth;
        public string RectangleWidth
        {
            get => _rectangleWidth;
            set
            {
                _rectangleWidth = value;
                OnPropertyChanged(); // 通知前端刷新
            }
        }

        private double _rectHeight;
        public double RectHeight
        {
            get => _rectHeight;
            set
            {
                _rectHeight = value;
                OnPropertyChanged(); // 通知前端刷新
                UpdateRectSize();
            }
        }

        private double _rectWidth;
        public double RectWidth
        {
            get => _rectWidth;
            set
            {
                _rectWidth = value;
                OnPropertyChanged(); // 通知前端刷新
                UpdateRectSize();
            }
        }
        #endregion

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            UpdateLocalizedTexts();
        }

        private void UpdateLocalizedTexts()
        {
            //渐变
            UpdateGradient();

            //就绪
            UpdateStatusPrompt();

            //贾卡数
            UpdateJacInfoPrompt();

            //花高花宽
            UpdatePatternSize();

            //矩形宽高
            UpdateRectSize();

            //状态栏颜色编号
            UpdateColorIndexText();

            //登录名
            UpdateLoggingUserTexts();
        }



        private void UpdateGradient()
        {

            foreach (var item in GradientTypes)
            {
                string resourceKey = $"Grad_{item.Value}";
                item.Display = Application.Current.TryFindResource(resourceKey) as string;
            }

            UpdateControlStates(); // 更新控件状态

            PhaseShiftText = Application.Current.TryFindResource("Param_Wave") as string;
            if (IsCenterBtnSelected)
            {
                DisplayTextOne = Application.Current.FindResource("Den_Center") as string;
                DisplayTextTwo = Application.Current.FindResource("Den_Edge") as string;
            }
            else
            {
                if (IsBottomToTopSelected)
                {
                    DisplayTextOne = Application.Current.FindResource("Den_Top") as string;
                    DisplayTextTwo = Application.Current.FindResource("Den_Bottom") as string;
                }
                else
                {
                    DisplayTextOne = Application.Current.FindResource("Den_Right") as string;
                    DisplayTextTwo = Application.Current.FindResource("Den_Left") as string;
                }
            }
        }

        public void UpdateStatusPrompt(string statusKey = "ReadyStatus")
        {
            string promptText = Application.Current.TryFindResource(statusKey) as string;

            if (!string.IsNullOrEmpty(promptText))
            {
                StatusPrompt = promptText;
            }
        }

        public void UpdateLoggingUserTexts()
        {
            string currentUserLabel = Application.Current.TryFindResource("CurrentUser") as string;
            string guestLabel = Application.Current.TryFindResource("GuestLogin") as string;

            if (LoggingUser == null)
            {
                CurrentUserDisplayString = $"{currentUserLabel}{guestLabel}";
            }
            else
            {
                CurrentUserDisplayString = $"{currentUserLabel}{LoggingUser.LoginName}";
            }
        }

        //任务栏花宽/花高后面追加织物实际物理长度：长度(cm) = 针数(或横列数) / 密度(根/cm)，横密决定花宽方向、纵密决定花高方向
        private void UpdatePatternSize()
        {
            var widthRes = Application.Current.TryFindResource("PatternWidth") as string ?? "Width";
            var heightRes = Application.Current.TryFindResource("PatternHeight") as string ?? "Height";

            int patternWidth = TotalBmpWidth;             //花宽：纵列数
            //花高：横列数 = 位图行 × 意匠横列数（designRowCourse），与 UpdateRectSize 的选区高度同口径
            int patternHeight = TotalBmpHeight * DesignRowCourse;

            //密度取主窗体实时值，避免在模型里另存一份造成不同步
            (float verDensity, float horDensity) = GetMachineDensity();

            PatternSize = string.Format("{0} : {1}{2}   {3} : {4}{5}",
                widthRes, patternWidth, FormatRealLength(patternWidth, horDensity),        //花宽长度 = 花宽/横密
                heightRes, patternHeight, FormatRealLength(patternHeight, verDensity));    //花高长度 = 花高/纵密

            HookSelectRectSizeSync();   //图形加载后画布已就绪，顺带把选区矩形的尺寸变化挂上监听
        }

        /// <summary>横密/纵密单独变更（花宽花高没变）后调用，刷新任务栏上的实际长度</summary>
        public void RefreshPatternSize()
        {
            UpdatePatternSize();
        }

        /// <summary>
        /// 意匠横列数（1/2）：状态栏花高与选区高度共用。取主窗体实时值（口径同 GetMachineDensity），
        /// 不在模型里另存一份 F 避免不同步；主窗体未就绪时回落到 2（既有全机型默认口径）。
        /// </summary>
        private int DesignRowCourse
        {
            get
            {
                MainWindow mainWin = FindMainWindow();
                return mainWin != null && mainWin.designRowCourse == 1 ? 1 : 2;
            }
        }

        /// <summary>取当前工艺的纵密/横密（主窗体未就绪或未设工艺时为 0）</summary>
        private static (float ver, float hor) GetMachineDensity()
        {
            MainWindow mainWin = FindMainWindow();
            return mainWin != null ? (mainWin.verDensity, mainWin.horDensity) : (0, 0);
        }

        /// <summary>取主窗体（不用 Application.Current.MainWindow，以免被登录窗占用）</summary>
        private static MainWindow FindMainWindow()
        {
            if (Application.Current == null) return null;

            foreach (Window win in Application.Current.Windows)
            {
                if (win is MainWindow mainWin)
                    return mainWin;
            }
            return null;
        }

        #region 选区宽高同步
        //状态栏的选区“宽/高”原本只由 MainWindow.MainContent_MouseMove 推送，
        //而 Ctrl+A 全选、粘贴/翻转还原矩形、文字选区这些直接改 VisibleSelectRectangle 的路径不推，
        //于是选区已成形但状态栏仍是 0，要等鼠标再动一下才刷新。
        //改为监听选区矩形自身的 Width/Height：任何来源的尺寸变化都同步，不必到各处补调用。
        private FrameworkElement _hookedSelectRect;
        private DependencyPropertyDescriptor _hookedWidthDesc;
        private DependencyPropertyDescriptor _hookedHeightDesc;

        private void HookSelectRectSizeSync()
        {
            MainWindow mainWin = FindMainWindow();
            if (mainWin == null) return;                        //主窗体还没进 Application.Windows，下次再挂

            FrameworkElement selectRect = mainWin.VisibleSelectRectangle;
            if (selectRect == null || ReferenceEquals(selectRect, _hookedSelectRect)) return;

            UnhookSelectRectSizeSync();                         //注销/重建主窗体时换挂到新实例上

            _hookedWidthDesc = DependencyPropertyDescriptor.FromProperty(FrameworkElement.WidthProperty, typeof(FrameworkElement));
            _hookedHeightDesc = DependencyPropertyDescriptor.FromProperty(FrameworkElement.HeightProperty, typeof(FrameworkElement));
            _hookedWidthDesc.AddValueChanged(selectRect, OnSelectRectSizeChanged);
            _hookedHeightDesc.AddValueChanged(selectRect, OnSelectRectSizeChanged);
            _hookedSelectRect = selectRect;
        }

        private void UnhookSelectRectSizeSync()
        {
            if (_hookedSelectRect == null) return;

            _hookedWidthDesc?.RemoveValueChanged(_hookedSelectRect, OnSelectRectSizeChanged);
            _hookedHeightDesc?.RemoveValueChanged(_hookedSelectRect, OnSelectRectSizeChanged);
            _hookedSelectRect = null;
        }

        private void OnSelectRectSizeChanged(object sender, EventArgs e)
        {
            FrameworkElement selectRect = sender as FrameworkElement;
            if (selectRect == null) return;

            //XAML 未给初始 Width/Height（NaN）：选区还没成形时不推送，避免状态栏显示 NaN
            if (!double.IsNaN(selectRect.Width) && selectRect.Width >= 0 && RectWidth != selectRect.Width)
                RectWidth = selectRect.Width;
            if (!double.IsNaN(selectRect.Height) && selectRect.Height >= 0 && RectHeight != selectRect.Height)
                RectHeight = selectRect.Height;
        }
        #endregion

        /// <summary>针数/横列数按密度折算成实际长度文本，如“/22.6cm”；密度未设置(<=0)时返回空串，只显针数</summary>
        private static string FormatRealLength(int loops, float density)
        {
            if (loops <= 0 || density <= 0 || float.IsNaN(density) || float.IsInfinity(density))
                return "";

            return "/" + (loops / (double)density).ToString("0.0") + "cm";
        }

        private void UpdateJacInfoPrompt()
        {
            string jacText = Application.Current.TryFindResource("JacquardText") as string ?? "Jacquard: ";
            string frontText = Application.Current.TryFindResource("Front") as string ?? " Front";
            string backText = Application.Current.TryFindResource("Back") as string ?? " Back";

            if (PatternModel == Global_PTNMODEL.PTNMODEL_MESH || PatternModel == Global_PTNMODEL.PTNMODEL_CROSS_PULL)
            {
                JacInfoPrompt = jacText + (SeleJacIndex + 1);
            }
            else
            {
                if (SeleJacIndex % 2 != 0)
                    JacInfoPrompt = jacText + (SeleJacIndex / 2 + 1) + backText;
                else
                    JacInfoPrompt = jacText + (SeleJacIndex / 2 + 1) + frontText;
            }
        }

        //状态栏选区宽高：宽=纵列数(针数)，与任务栏花宽同口径；高=横列数，1 格 = designRowCourse 个横列，故取 选区行数 × designRowCourse，与 UpdatePatternSize 的花高保持一致
        private void UpdateRectSize()
        {
            HookSelectRectSizeSync();   //首次刷新选区大小时补挂监听（模型刚建时主窗体可能还不在 Windows 集合里）

            var widthRes = Application.Current.TryFindResource("RectangleWidth") as string ?? "Rect W:";
            var heightRes = Application.Current.TryFindResource("RectangleHeight") as string ?? "Rect H:";

            //RectWidth/RectHeight 由 MainWindow 直接取画布上的格子数（1 格 = 1 纵列 / 1 组织行），可能是带小数的 double，先量化成整数再换算
            int selectWidth = (int)Math.Round(RectWidth);
            int selectHeight = (int)Math.Round(RectHeight) * DesignRowCourse;

            RectangleWidth = string.Format("{0} : {1}", widthRes, selectWidth);
            RectangleHeight = string.Format("{0} : {1}", heightRes, selectHeight);
        }

        //状态栏颜色编号：标签(随语言切换)+当前颜色值
        private string _curColorValue = "";
        public string CurColorValue
        {
            get => _curColorValue;
            set
            {
                _curColorValue = value;
                OnPropertyChanged();
                UpdateColorIndexText();
            }
        }

        private string _colorIndexDisplay;
        public string ColorIndexDisplay
        {
            get => _colorIndexDisplay;
            set
            {
                _colorIndexDisplay = value;
                OnPropertyChanged();
            }
        }

        private void UpdateColorIndexText()
        {
            var label = Application.Current.TryFindResource("CurColrIndex") as string ?? "";
            ColorIndexDisplay = label + CurColorValue;
        }

        public void Dispose()
        {
            TotalSetting.LanguageChanged -= OnLanguageChanged;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(name);
            return true;
        }
    }

    public class EnumItem<T> : INotifyPropertyChanged where T : Enum
    {
        // 枚举的真实值（如 GradientType.Exponent）
        public T Value { get; set; }

        private string _display;

        // 显示在前端的文本（如 "指数渐变" 或 "Exponential Gradient"）
        public string Display
        {
            get => _display;
            set
            {
                _display = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>
    /// 打开项目文件(.zkp) / 工艺文件(.kmo .mc .dzc .szc .sjk .sc3 .pj3) 时的阶段进度。
    /// 打开过程全程占住 UI 线程，而进度显示的既有入口是 MainWindow.BtnStart_Click(currentLen, len)
    /// （它已负责 pbMain.Value、StatusPrompt 与 UpdateUIRender 强制渲染），这里只补三件事：
    /// 1) 让帧：BtnStart_Click 是 async void + await Task.Run -> Dispatcher.Invoke(Send)，更新是排队项，
    ///    UI 线程被占住时不会自动生效；在 UI 线程上以低于当前帧的优先级调用 Invoke 会 PushFrame 让出一帧，
    ///    把排队项执行掉（ClsSimulation2D.AddPath 用的就是同一招）。
    /// 2) 收口：Run 的 finally 保证异常、以及打开内核里那些提前 return 都能收起进度条并恢复“就绪”。
    /// 3) 不缓存窗口引用，每次从 Application.Current.Windows 现取，避免窗口关闭后悬挂。
    /// 进度只是辅助反馈，任何调度异常都不应影响打开结果，故这里一律吃掉异常。
    /// </summary>
    public static class FileLoadProgress
    {
        //进度条是否真的亮过。用于区分“用户取消了文件对话框、一次都没干活”和“干完了/干砸了”，
        //前者不该去动状态栏，否则会把它原本显示的内容冲成“就绪”。
        private static bool _shown;

        private static MainWindow FindMainWindow()
        {
            if (Application.Current == null) return null;

            foreach (Window win in Application.Current.Windows)
            {
                if (win is MainWindow mainWin)
                    return mainWin;
            }
            return null;
        }

        /// <summary>包一层执行打开流程：进入即亮进度条，无论成功、异常还是内核提前 return 都会收起。</summary>
        public static async Task Run(Func<Task> loadCore)
        {
            try
            {
                _shown = false;
                Pump(1);
                await loadCore();
            }
            finally
            {
                Close();
            }
        }

        /// <summary>
        /// 包一层执行同步流程（导出工艺文件走这个重载）。与打开流程的区别是这里不预先 Pump：
        /// 导出开头要先弹 SaveFileDialog 等用户选文件，那段时间不该亮进度条；
        /// 真正的显示由内核里第一处 Pump 触发，而 finally 保证提前 return（校验失败、锁错误、
        /// 扩展名不匹配等）和异常同样会收起进度条、恢复“就绪”。
        /// </summary>
        public static void Run(Action core)
        {
            try
            {
                _shown = false;
                core();
            }
            finally
            {
                Close();
            }
        }

        /// <summary>
        /// 后台执行期间干活那侧随时写的真实进度(1-95)，0 表示还没回报。后台线程只写这一个 int、
        /// UI 线程只读它，不碰控件，因此没有线程亲和问题；每次 RunBusy 入口清零，避免上一轮残留。
        /// </summary>
        public static volatile int BusyPercent;

        /// <summary>
        /// 上一次真正显示过的百分比（Pump 与 PaintBusy 都会进来记一笔），0 表示还没亮过。只给 RunBusy
        /// 做“还没回报”时的兜底用，免得写死一个常量把低起点区间顶上去再退回来。
        /// Close 里必须清零，否则下一轮开档会拿上一轮的末尾值当起点。
        /// </summary>
        private static int _lastShownPercent;

        /// <summary>
        /// RunBusy / RunTail 共用的等待体：UI 线程只在嵌套消息循环里刷进度条，界面不冻结。
        /// 异常经 GetAwaiter().GetResult() 原样（不套 AggregateException）抛回调用方，与同步执行一致。
        /// 泛型版供需要返回值的调用点使用（打开侧逐句包 ReadJZCFile/ReadBINFile 这类“一句一个结果”的形态）；
        /// 原先的 bool 专用版由它覆盖：现有调用点的内核全部返回 bool，类型推导结果不变。
        /// </summary>
        private static T PumpUntilCompleted<T>(MainWindow mainWin, Task<T> task)
        {
            DispatcherFrame frame = new DispatcherFrame(false);
            DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background, mainWin.Dispatcher);
            timer.Interval = TimeSpan.FromMilliseconds(60);
            timer.Tick += (s, e) =>
            {
                if (!task.IsCompleted)
                {
                    //没回报之前沿用上一次显示的百分比（原先这里写死 25：打开 .jzc 时 Pump(3) 之后
                    //会先冲到 25、再退回内核首报的 5，出现可见回跳）；一次都没显示过就保持不动。
                    if (BusyPercent > 0)
                        PaintBusy(mainWin, Math.Min(BusyPercent, 95));
                    else if (_lastShownPercent > 0)
                        PaintBusy(mainWin, _lastShownPercent);
                    return;
                }
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
            return task.GetAwaiter().GetResult();
        }

        /// <summary>
        /// 收尾段进行中标记。RunTail 等待期间主窗口照常可用（那段不再读界面数据），
        /// 导出入口靠这道闸识别重入：重入那一趟退回“整段锁窗”的老走法，并用 WaitPreviousTail 先等上一次落盘结束，
        /// 免得同一个目标路径被两次导出同时写（那会有一边抛 IOException）。
        /// （中间文件不在此列：CreateDirectory 每次开一个 GUID 命名的临时目录，天然隔离。）
        /// </summary>
        public static volatile bool InTail;

        /// <summary>当前正在后台跑的那段收尾（没在跑则为 null）。给重入的下一场导出“先等它落盘完”用。</summary>
        private static Task _tailTask;

        /// <summary>
        /// 把耗时内核丢到线程池执行，UI 线程只在一帧嵌套消息循环里刷进度条，界面不再冻结 5~7 秒。
        /// 用 DispatcherFrame 轮询而不是 await，是为了保住调用方的同步签名：导出内核里有十几处提前 return，
        /// 改 async 要把整条链一起翻，风险面太大。
        /// 等待期间把主窗口整体禁用——改前 UI 线程被占死、用户点不动任何东西，取数天然是同一份快照；
        /// 后台化后若还能边导边改意匠图/颜色表，就会拿到半份数据静默出错，故用禁用把这道保证原样还回去。
        /// （只适用于“还要读界面上的活数据”的取数段；取完之后的收尾段用 RunTail，不必再锁。）
        /// </summary>
        public static T RunBusy<T>(Func<T> core)
        {
            MainWindow mainWin = FindMainWindow();
            if (mainWin == null) return core();            //拿不到窗口就退回同步执行，行为与改前一致

            BusyPercent = 0;
            bool wasEnabled = mainWin.IsEnabled;
            try
            {
                _shown = true;
                mainWin.IsEnabled = false;
                return PumpUntilCompleted(mainWin, Task.Run(core));
            }
            finally
            {
                mainWin.IsEnabled = wasEnabled;
            }
        }

        /// <summary>
        /// 与 RunBusy 同一条嵌套泵，**唯一区别是等待期间不禁用主窗口**：给“取数已完成、后续不再读界面数据”
        /// 的收尾段用（.zk 导出里就是 AES 加密 + 双信封 + 压缩落盘那 1.4~1.7s）。
        /// 为什么不改 async：调用方同步签名后面还排着 Pump(92)/成功弹框/文件树刷新，翻 async 要把整条链一起改。
        /// 不清零 BusyPercent，进度条从取数段末尾接着爬；重入靠 InTail 在导出入口拦。
        /// </summary>
        public static T RunTail<T>(Func<T> core)
        {
            MainWindow mainWin = FindMainWindow();
            if (mainWin == null) return core();

            bool wasTail = InTail;
            Task prevTask = _tailTask;
            try
            {
                _shown = true;
                InTail = true;
                Task<T> task = Task.Run(core);
                _tailTask = task;
                return PumpUntilCompleted(mainWin, task);
            }
            finally
            {
                InTail = wasTail;
                _tailTask = wasTail ? prevTask : null;      //嵌套收尾（几乎不会发生）退出后把外层那次重新挂回去
            }
        }

        /// <summary>
        /// 等上一场导出的收尾段落盘结束。timeoutMs 缺省一直等（重入导出那条路）；传正数就是“最多等这么久”（关窗那条路）。
        /// 能安全等的前提是收尾段本身不碰 UI（实测 L700 以后 mainWin 引用为 0），所以不会反过来等一个需要 UI 线程的任务。
        /// 前一次收尾自己的异常由它那一层的调用方处置（那边的 GetResult 会拿到），这里只等它结束、不把异常传给别人。
        /// </summary>
        public static void WaitPreviousTail(int timeoutMs = -1)
        {
            var t = _tailTask;
            if (t == null) return;
            try
            {
                if (timeoutMs < 0) t.GetAwaiter().GetResult();
                else t.Wait(timeoutMs);
            }
            catch { }
        }

        /// <summary>刷左下角进度条与百分比。效果对齐 BtnStart_Click，但不走它的 async 排队。</summary>
        private static void PaintBusy(MainWindow mainWin, int percent)
        {
            try
            {
                mainWin.pbMain.Visibility = Visibility.Visible;
                mainWin.pbMain.Value = percent;
                _lastShownPercent = percent;                    //留一档给 RunBusy 的兜底，避开“没回报时回跳”
                mainWin.tbPercent.Foreground = System.Windows.Media.Brushes.White;
                if (mainWin.DataContext is MainWindowModel vm)
                    vm.StatusPrompt = percent + "% ";
            }
            catch { }                                   //进度只是辅助反馈，任何异常都不该影响导出结果
        }

        /// <summary>推进到指定百分比(0-99)。调用点紧跟的就是该阶段的耗时计算，所以必须先让帧再干活。</summary>
        public static void Pump(int percent)
        {
            if (percent < 0) percent = 0;
            if (percent > 99) percent = 99;                 //100 留给 Close，避免中途就把进度条收起

            MainWindow mainWin = FindMainWindow();
            if (mainWin == null) return;
            _shown = true;
            _lastShownPercent = percent;                      //本函数实际走 BtnStart_Click 画，这里同步记一笔

            try
            {
                //len 传 100，则 BtnStart_Click 内部 progress = (currentLen + 1) / 100 * 100 = percent
                mainWin.Dispatcher.Invoke(DispatcherPriority.Background,
                    new Action(() => mainWin.BtnStart_Click(percent - 1, 100)));
                mainWin.Dispatcher.Invoke(DispatcherPriority.Background,
                    new Action(() => { }));                 //再让出一帧，把上一条更新真正渲染出来
            }
            catch { }
        }

        /// <summary>收起进度条、恢复“就绪”。直接同步改控件，不依赖 BtnStart_Click 的排队更新。</summary>
        public static void Close()
        {
            if (!_shown) return;                            //从未亮过进度条，别动状态栏
            _shown = false;

            MainWindow mainWin = FindMainWindow();
            if (mainWin == null) return;

            try
            {
                mainWin.Dispatcher.Invoke(DispatcherPriority.Background,
                    new Action(() => { }));                 //先把还压在队列里的进度更新吃掉

                mainWin.pbMain.Visibility = Visibility.Hidden;
                mainWin.pbMain.Value = 0;
                _lastShownPercent = 0;                        //随进度条一起复位，下一轮从“没亮过”重新开始
                mainWin.tbPercent.ClearValue(System.Windows.Controls.TextBlock.ForegroundProperty); //还原 BtnStart_Click 改过的白/绿色
                if (mainWin.DataContext is MainWindowModel loadVm)
                    loadVm.UpdateStatusPrompt("ReadyStatus");
            }
            catch { }
        }
    }
}
