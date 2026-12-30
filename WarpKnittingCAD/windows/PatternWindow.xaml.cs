using PatternWindow.Model;
using Newtonsoft.Json;
using SqlSugar;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Model.Models.BaseModel;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;
using MessageBox = System.Windows.MessageBox;


namespace WarpKnittingCAD
{
    /// <summary>
    /// PatternWindow.xaml 的交互逻辑（组织覆盖面板，嵌入主窗口右侧 LayoutAnchorable）
    /// </summary>
    public partial class PatternWindow : UserControl
    {
        private MainWindow MainWindow;
        // 面板化后本类不再是 Window，弹窗对话框需要一个 Window 作为 Owner：优先主窗口，兜底应用主窗口
        private Window OwnerWin => MainWindow != null ? (Window)MainWindow : Application.Current.MainWindow;
        //组织覆盖页弹框的锚点：提示框居中于本页面（PatternEditLayout 的整页根 Grid）而不是整个主窗口。
        //面板未打开/尚未加载完时拿到 null，MessageDialog 会自动退回按 owner 窗口居中，不会定位到错误位置。
        private FrameworkElement DialogAnchor => MainWindow?.patternEditRootGrid;

        #region 组织编辑控件转发（原属本窗体右侧栏 100-146 行，现分离至主窗口停靠面板的 PatternEditPanel）
        // 这些控件已移入 MainWindow.patternEditPanel；此处以同名只读访问器转发，
        // 使既有编辑逻辑（画格、行列、命名等）无需改动即可继续驱动同一批控件。
        internal System.Windows.Controls.Image imageControl => MainWindow?.patternEditPanel?.GridImage;
        internal TextBox col => MainWindow?.patternEditPanel?.ColBox;
        internal TextBox row => MainWindow?.patternEditPanel?.RowBox;
        // 组织名称不再是面板上的单一输入框：改为“每个颜色按钮右侧一个名称框”(见 BuildColorPalette)。
        // 本字段仅作为既有新增/更新/库拖入逻辑(fname.Text 读写)的内存后备：
        // 选中颜色、从库选图时同步进/出该色对应的显示框，未选中任何颜色时不触碰任何行。
        internal TextBox fname { get; } = new TextBox { Text = "" };
        #endregion

        public Dictionary<Color, BitmapSource> applyDic = new Dictionary<Color, BitmapSource>();           //生成叠加图案的字典
        public ObservableCollection<Color> colors = new ObservableCollection<Color>();                     //贾卡中存在的颜色 --- 显示在“颜色”下
        public SelectPatternItem selectPatternItem = new SelectPatternItem(); //替换原本的selectPatterns
        public ObservableCollection<DefaultPatternItem> defaultPatterns = new ObservableCollection<DefaultPatternItem>();   //预设的图案
        public DefaultPatternItem selectPattern = new DefaultPatternItem(); //选择显示/修改的pattern
        //public WriteableBitmap editMap;
        //private WriteableBitmap totalViewBitmap, totalPreviewBitmap;
        //string patterndataPath;             //文件路径
        //public SQLiteConnection sqliteConn; //数据库连接
        //int maxId;
        public bool allEmptyFlag = true;
        int patternDefaultSize = 20;        //组织覆盖单元显示默认尺寸

        // 本区域覆盖：为 true 时，组织覆盖只在点击点所在的同色连通区域内落笔（与单色填充 FillInRegion 语义一致），
        // 而不是覆盖整张画布上所有同色区域。仅作用于 CreatePatternPreview（覆盖全部路径，原 coverAll 开关已移除、默认走该路径）。
        public bool coverRegionMode = false;
        public Point coverSeedPoint = new Point(-1, -1); // 连通区域种子点（坐标系与覆盖位图一致）

        // 几何矩形覆盖：非空时，组织覆盖只在矩形范围内的像素落笔（纯几何掩码，不做同色泛洪）。
        // 供实心矩形快速覆盖使用——覆盖区域应限定在拖出的矩形框内，而不是框内颜色在全图的连续区域。
        // 与 coverRegionMode 互斥（二者只设其一）；坐标为覆盖位图(第一可见分块)像素系。
        public Rect coverGeometricRect = Rect.Empty;

        // 逐块跨块铺（仅“快速矩形/椭圆”置 true）：组织覆盖不再只渲染第一分块，而是对形状途经的每个分块
        // 各自按“块原点局部相位”平铺（pattern[块内Y%ph][块内X%pw]），使整幅每块都铺到组织、相位在块边界重置。
        // false 时维持既有“首块 + 泛洪/几何掩码”单块口径，通用覆盖入口(单色填充/替换/选区)一律 false，行为逐字不变。
        public bool coverPerBlock = false;
        // coverPerBlock 下的形状类型：true=椭圆(以 coverGeometricRect 为外接框做公式掩码)，false=矩形(coverGeometricRect 即几何框)。
        public bool coverShapeEllipse = false;

        private WriteableBitmap bitmap;
        private int pixelSize = 20; // 每个格子的大小(随 col/row 自适应，范围 CellMinSize~CellMaxSize)
        private const int CellMaxSize = 40;      // 单个格子最大像素
        private const int CellMinSize = 20;      // 单个格子最小像素(维持原大小)
        private const int GridContainerSize = 288; // 编辑网格容器基准的**兜底值**：仅在实测拿不到尺寸(面板未加载/隐藏中)时用。
                                                   // 原为唯一基准并把外层视口钉死 380；现编辑区随窗高按比例分配，
                                                   // 基准改由 GetGridContainerSize() 按实测容器算（本常量身兼"视口基准"与
                                                   // "每格像素基准"双职，只放大视口不改它 = 白边，故必须一并转成实测）。
        private const int EmptyColorIndex = int.MaxValue; // 空白单元哨兵索引(超出标准色范围→渲染为透明)，与 GetColorKey 未匹配返回值一致
        // 落库专用的紧凑透明标记：内存里透明始终以 EmptyColorIndex(int.MaxValue)表示，只在拼 PatternInfo 串时换成它。
        // 依据：标准色固定为 Sk0..Sk63 共 64 色(色号≤63)，99 既是“越界正整数”——ColorIntToBitmap 按 >=standardColors.Count 判透明、
        //       GenerateInitialBlock 按 standardColorDic 查不到判透明，两处读取端都无需回映射；又绝不会与任何真实色号相撞。
        // 收益：透明单元占库字节从 11("2147483647,")降到 3("99,")，库行更紧凑(PatternInfo 已升 mediumtext，容量上限由编辑端 500×500 钳制兜底)。
        // 兼容：历史已按 int.MaxValue 落库的行读回仍判透明，无需迁移。
        private const int DbEmptyColorIndex = 99;
        //组织覆盖编辑/存储的行列上限(500×500)：行列输入超过即在 ResizeFabric 钳制回写。
        //依据：PatternInfo 为 mediumtext(16MB)，500×500=250000 单元按最坏 3 字节/格约 750KB，容量充裕；
        //再放大要慎重：编辑位图按最小 20px/格算，500 列边长已达 10000px(约 400MB 像素内存)，
        //1000×1000 就是 20000px(GB 级)会拖垮界面——上限同时是内存预算的闸门。
        private const int MaxEditGridSize = 500;
        private Color selectedColor = Colors.Gray; // 默认选择的颜色
        // 右键"在本区域内取色"得到的落笔色；null=没取过色，落笔色沿用主窗口前景色(targetColor)。
        // 必须单独存一份：原实现每次左键第一行就把 selectedColor 覆写为 targetColor，
        // 取到的色若只写进 selectedColor，下一次左键就被冲掉。
        private Color? _pickedBrushColor = null;
        //上一次观测到的 targetColor，用于识别"用户回主窗口重新选了色"→放弃取色覆盖、重新跟随主窗口
        private Color _lastTargetColor = Colors.Gray;
        // 编辑网格"按住拖动连续画格"所需状态。
        // _painting 由 Down 置真、Up 置假，Move 仅在其为真时落笔——不判按钮，保持原来"任意键按下即画"的口径不变。
        // _lastPaintCx/_lastPaintCy 记住上一格：MouseMove 是每帧高频事件，若每个采样点都落笔，就会按帧率
        // 反复执行 RenderUnitBitmap(每次都新建整张 WriteableBitmap 并重铺全部格子)，故仅"跨到新格"才画。
        // 初值 -1 保证起笔的第一格必画；起笔也必画，所以中途换色不会出现"同格被跳过而漏画"。
        private bool _painting = false;
        private int _lastPaintCx = -1, _lastPaintCy = -1;
        private Dictionary<int, Color> colorMapping = new Dictionary<int, Color> { };

        private Color[,] initialBlock; // 存储初始的颜色块
        private Color[,] currentBlock; // 存储当前修改后的颜色块
        private int blockRows;
        private int blockCols;
        //private bool updateBlockFlag = true;
        private bool suppressColRowRefresh = false;   //程序化设置 col/row(重置网格)时抑制 TextChanged 触发重建，防递归
        //重置(resetButton)目标二选一：从组织库选图开始编辑→回到载入时的库组织快照；否则→1×1 空白。
        //private bool _editStartedFromLibrary = false;   //当前编辑是否由"从组织库选图"开始(决定重置目标)
        private Color[,] _libraryBaselineBlock;          //库选图载入瞬间的组织快照(不受后续 Resize 污染)，重置时还原到它
        private bool _pendingClearNameOnEdit = false;     //刚从组织库载入(名称框即库组织名)：编辑区数据一旦变化即清空名称框与 fname(内容已非该库组织)

        // ===== 调色板：每个颜色各自保存“已确定(点确定提交)”的组织；未确定的编辑在切换颜色时丢弃 =====
        /// <summary>某颜色已确定下来的网格组织(记录矩阵+组织名称，行列由矩阵维度隐含)。
        /// internal 而非 private：本表的本体已上移到 MainWindow.confirmedCovers（见下方 _confirmed 属性注释），
        /// 主窗口侧声明字典需要引用该类型，同程序集 internal 即可，无需 public。</summary>
        internal class ConfirmedPatternEntry
        {
            public Color[,] Block;
            public string Name;   //该颜色对应的组织名称(来自颜色按钮右侧名称框)
            //锚点掩码：确定(含再次确定合并)时刻“整幅原始合成”中该色像素的位置，按 行主序 y*MaskW+x 索引，1bit/像素。
            //拖拽/右键粘贴会把预览覆盖层“烧进”主图数据，目标幅里原色像素被图案色替换，纯像素判色的铺贴会找不到锚点、
            //导致该色再次编辑无效。TileBlockOnto 用“像素命中 OR 掩码命中”判定落笔位置，掩码即为此而持久化；
            //整幅尺寸变化(新建列/改宽高)时掩码自动失效退回纯像素判色，避免错位污染。
            public BitArray Mask;
            public int MaskW;
            public int MaskH;
        }
        //key=调色板颜色(currColorDic 的值)；仅点“确定”才写入/更新，决定“下次选中可见”与红点。
        //本体上移到 MainWindow.confirmedCovers 并按 (贾卡索引 × A~F 分块) 分片，这里只转发到“当前块那一片”
        //（表达式体属性，本文件其余 14 处用法一字不用改）：
        //原先它是本实例的字段，而 ClosePatternPanel 会主动把 patternWindow 置 null，于是“关掉面板再打开”=换一个空字典，
        //绑定必然丢失——不是保存失败，是从没有存储层。改为引用主窗口的表后，面板实例可照常销毁重建。
        //按块分片的原因：同工程 A~F 常同宽同高，TileBlockOnto 的掩码守卫只比尺寸，共表会让旧块掩码在新块上
        //被判“可用”而错位落笔；分片后各块互不可见，切块即切换作用域（见 RequestCoverScopeRefresh）。
        //重新打开文件时 MainWindow.CloseAll() 整表 Clear（打开即重设）；跨机复用走“导出/导入配置文件”。
        private Dictionary<Color, ConfirmedPatternEntry> _confirmed => MainWindow.CurrentCoverScope();
        //最近一次副本刷新时的“原始合成”快照(ApplyPatternPreviewOnto 里铺贴前的 src)，供确定时生成/合并锚点掩码
        private byte[] _rawSnapSrc;
        private int _rawSnapW, _rawSnapH, _rawSnapStride;
        //颜色 → 调色板按钮，用于确定后给对应按钮打红点(Tag="edited")
        private readonly Dictionary<Color, ToggleButton> _paletteBtnByColor = new Dictionary<Color, ToggleButton>();
        //颜色 → 该色按钮右侧的“组织名称输入框”，用于库选图回填、切色恢复、提交保存
        private readonly Dictionary<Color, TextBox> _paletteNameByColor = new Dictionary<Color, TextBox>();
        //当前选中的调色板按钮(提交红点时的兜底目标，避免 Color 键匹配失败)
        private ToggleButton _currentPaletteBtn;

        public int rectWidth;//用于保存主窗口传过来的矩形选取高宽
        public int rectHeight;
        private Point startPoint = new Point(0, 0);
        public ISqlSugarClient _db { get => DbHelper.Instance.Db; }  // 数据库操作对象 
        public List<PatternDataInfo> PatternInfos { get; set; } = new List<PatternDataInfo>();
        public PatternWindow(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            InitializeComponent();
            colorMapping = MainWindow.standardColorDic;

            // 网格控件现居 PatternEditPanel，原先的 XAML 事件挂接已随分离失效，
            // 改由运行时订阅；实例每次打开新建、关闭时(PanelClosing)退订，避免重复挂接。
            if (MainWindow.patternEditPanel != null)
            {
                MainWindow.patternEditPanel.GridImage.MouseDown += ImageControl_MouseDown;
                //右键=在本区域内取色。除 MouseDown 内的分流外再显式挂一条，两条路都覆盖，
                //不依赖"MouseDown 对右键是否触发"这一未证语义；取色幂等，重复进入无副作用。
                MainWindow.patternEditPanel.GridImage.MouseRightButtonDown += ImageControl_MouseRightButtonDown;
                //按住左键拖动连续画格：Move 负责跨格续画，Up 负责结束并释放鼠标捕获(与上面两条一并退订)
                MainWindow.patternEditPanel.GridImage.MouseMove += ImageControl_MouseMove;
                MainWindow.patternEditPanel.GridImage.MouseUp += ImageControl_MouseUp;
                //col/row 输入变化时即时重建网格(格子数量随值更新)，无需再点击网格区域
                MainWindow.patternEditPanel.ColBox.TextChanged += ColRow_TextChanged;
                MainWindow.patternEditPanel.RowBox.TextChanged += ColRow_TextChanged;
                //编辑区已改为随窗高按比例分配，网格容器的实测高会随窗体变；容器一变就重算每格像素并重渲染，
                //否则窗口拉高只会多出一圈白边（GridContainerSize 同时是"视口基准"与"每格像素基准"）。
                MainWindow.patternEditPanel.EditScrollViewer.SizeChanged += EditScrollViewer_SizeChanged;
                // 编辑/新增/绑定/复位/确定/取消按钮已从 PatternWindow 移入 PatternEditPanel，
                // 业务逻辑仍在本类，故运行时把它们的 Click 挂到原有处理方法(PanelClosing 对称退订)
                MainWindow.patternEditPanel.UpdateButton.Click += EditComb_Click;
                MainWindow.patternEditPanel.AddFabricButton.Click += AddNewComb_Click;
                MainWindow.patternEditPanel.BindFabricButton.Click += BindingComb_Click;
                MainWindow.patternEditPanel.ResetButton.Click += CancelButton1_Click;
                MainWindow.patternEditPanel.OkButton.Click += OKButton_Click;
                //组织覆盖模板：导出按钮把当前分块“色号→已确定组织”存为库模板；
                //下拉框只负责选模板(切换不应用)，原“导入配置”按钮改为“应用所选模板”的确认键。
                MainWindow.patternEditPanel.ExportCoverButton.Click += ExportCoverConfig_Click;
                MainWindow.patternEditPanel.ImportCoverButton.Click += ApplyCoverTemplate_Click;
                //“应用到原图”：把预览中已确定的组织覆盖落地写回当前这块花型（工程态同步 colorDatas，中转站(沙盒)态只写位图）。
                MainWindow.patternEditPanel.ApplyToOriginalButton.Click += ApplyToOriginal_Click;
                MainWindow.patternEditPanel.CoverTemplateDeleteRequested += DeleteCoverTemplateByName;   //下拉列表行内✕直删
                //模板下拉要查 t_covertemplate：先幂等补建可能缺失的表（新版实体上线时该库未必点过
                //「初始化数据库」按钮，CreatTable() 不在启动链），再刷新列表。
                ProgramInitHelper.EnsureSelfHealTables();
                ProgramInitHelper.EnsureColumnTypes(); // 同步列类型（如 PatternInfo text→mediumtext，InitTables 对已存在表不生效）
                RefreshCoverTemplateList();
                //MainWindow.patternEditPanel.CancelButton.Click += CancelButton_Click;
                //方向微调十字：四个按钮共享一个处理器，靠 Tag 区分方向(与 PatternMovePage 中 ↑←→↓ 语义对齐)。
                MainWindow.patternEditPanel.UpShiftButton.Click += ShiftCurrentBlock_Click;
                MainWindow.patternEditPanel.DownShiftButton.Click += ShiftCurrentBlock_Click;
                MainWindow.patternEditPanel.LeftShiftButton.Click += ShiftCurrentBlock_Click;
                MainWindow.patternEditPanel.RightShiftButton.Click += ShiftCurrentBlock_Click;
            }

            KindsCombobox.Items.Add("(All)");
            KindsCombobox.SelectedIndex = 0;
            SizeComboBox.Items.Add("(All)");
            SizeComboBox.SelectedIndex = 0;

            CreateImages();//生成预设
            // “添加组织”(画布框选后右键→菜单，见 MainWindow.MenuItem_AddFabricCoverButton)与“组织覆盖”
            // (普通打开)走同一条构造链，二者仅靠 MainWindow.currentItem 是否携带画布取样位图来区分：
            //   携带(=刚框选并把选区内容写进 currentItem)→把选框内容直接渲染进右侧编辑网格(imageControl)，
            //     让用户接着在网格上编辑，等价于“从组织库选图”那条 InitializeBitmap 路径；
            //   不携带(普通打开)→维持原空白 1×1 起步。
            // 原实现对两种入口都无条件跑 InitializeEmptyBitmap()，选区内容只落到 selectPattern 却从不进编辑网格，
            // 故点“添加组织”后面板照常空白、看似“无效果”。这里记住取样来源，改走 InitializeBitmap 载入选区。
            bool loadedFromCanvasSelection = false;
            if (MainWindow.currentItem != null && MainWindow.currentItem.bitmapSource != null)  // && selectPattern==null)
            {
                selectPattern = MainWindow.currentItem;
                selectPatternItem.bitmapSource = MainWindow.currentItem.bitmapSource;
                loadedFromCanvasSelection = true;
            }
            else
            {
                //组织库为空（全新环境一条组织都没存，或库里脏数据被逐条跳过后剩 0 条）时，
                //defaultPatterns[0] 会直接抛 ArgumentOutOfRangeException 打断整个构造——表现为“打开覆盖面板没反应”
                //或“快速覆盖抬笔后什么也没发生”（Begin*Cover 里的 new(this) 也在同一条链上）。
                //只跳过“预设默认组织”这一步：列表 DataContext 与调色板仍要建起来——
                //库为空时用户恰恰需要靠这个面板新建第一个组织，在构造函数里提前 return 会把面板变成空壳。
                if (defaultPatterns.Count == 0)
                {
                    Serilog.Log.Warning("组织库为空，本次不预设覆盖组织（需先在组织覆盖面板里新建并保存一个组织）");
                }
                else
                {
                    selectPattern = defaultPatterns[0];
                    selectPatternItem.bitmapSource = selectPattern.bitmapSource;
                }
            }
            fname.Text = selectPattern.customName;
            //「添加组织」入口(currentItem 带选区位图)：把主窗口选中的组织直接绘制进编辑网格，
            //行列数取自选区位图尺寸(totalViewBitmap 恒为 1 单元=1 像素，故位图宽高即单元行列数)；
            //其余入口(工具栏/库浏览等 currentItem 无位图)保持原有“打开即空白(1×1)”语义。
            //if (MainWindow.currentItem != null && MainWindow.currentItem.bitmapSource != null)
            //    InitializeBitmap(MainWindow.currentItem);
            if (loadedFromCanvasSelection)
                InitializeBitmap(selectPattern);   //添加组织：按选区位图的行列与色号把框选内容载入编辑网格，供用户接着编辑
            else
                InitializeEmptyBitmap();   //打开组织覆盖时右侧编辑区默认空白，行列数取自 col/row(默认 1)，不再预载预设图案
            PatternDefault.DataContext = defaultPatterns;//显示预设//PatternDefaultName.DataContext = 
            //在编辑面板左侧生成主窗口整幅图现有颜色按钮；按要求不预设默认选中，用户点选后才确定落笔色
            BuildColorPalette();
            Mouse.SetCursor(Cursors.AppStarting);
            Mouse.SetCursor(Cursors.Arrow);
            if (allEmptyFlag) return;
        }

        public string patternDatapanth;

        #region 组织编辑
        private void InitializeBitmap(DefaultPatternItem defaultPatternItem)
        {
            // 假设的初始数据和尺寸
            List<int> colorData = defaultPatternItem.patternContent;
            blockRows = (int)defaultPatternItem.bitmapSource.Height;    // 行数
            blockCols = (int)defaultPatternItem.bitmapSource.Width;     // 列数
            if (blockRows < 1) blockRows = 1;
            if (blockCols < 1) blockCols = 1;
            suppressColRowRefresh = true;                          //程序化同步 col/row 文本，避免触发 TextChanged 误重建
            try
            {
                col.Text = blockCols.ToString();        //更新行列数
                row.Text = blockRows.ToString();
            }
            finally { suppressColRowRefresh = false; }

            // 生成初始色块矩阵
            initialBlock = GenerateInitialBlock(colorData, blockRows, blockCols);
            // 将初始块保存为当前块
            currentBlock = DeepCopyColorArray(initialBlock);
            // 按 col×row 渲染编辑网格(格子尺寸自适应，容器内平铺、溢出滚动)
            RenderUnitBitmap();
            RequestCopyPreviewRefresh(true);     //行列变更/重建后刷新副本预览(未选色则跳过)
        }

        /// <summary>
        /// 打开组织覆盖时的初始状态：右侧编辑区为空白（全透明单元），行列数取自 col/row 输入框、非法/空则默认 1。
        /// 位图保持全透明(WriteableBitmap 初始即为 0)，故仅显露绿色网格背景、无任何预载图案；
        /// currentBlock 各单元为 Color 默认值(0,0,0,0 透明)，配合 GetColorKey 的透明哨兵，缩放重建也不会抛异常。
        /// </summary>
        private void InitializeEmptyBitmap()
        {
            //每次打开组织覆盖、每次点击色号按钮都强制重置：col/row 归 1、网格清空为空白
            suppressColRowRefresh = true;                          //程序化写 col/row 会触发 TextChanged，此处抑制避免误走 ResizeFabric 递归
            //_editStartedFromLibrary = false;                       //空白初始态：非库编辑，重置目标为 1×1 空白
            _libraryBaselineBlock = null;
            _pendingClearNameOnEdit = false;
            try
            {
                if (col != null) col.Text = "1";
                if (row != null) row.Text = "1";
                blockCols = 1;
                blockRows = 1;

                currentBlock = new Color[blockRows, blockCols];    //所有单元默认透明=空白
                initialBlock = DeepCopyColorArray(currentBlock);
                RenderUnitBitmap();                                //白底+绿网格、无填色→呈现空白编辑格
            }
            finally
            {
                suppressColRowRefresh = false;
            }
            RequestCopyPreviewRefresh();     //重置/打开后刷新副本预览
        }

        /// <summary>
        /// 页面已打开时「添加组织」的载入收口：把主画布矩形框选的位图直接替换进右侧编辑网格，
        /// 不重建面板、不重跑“打开”序列（视口保持原位，编辑区内容按需直接替换）。2026-11-11 需求。
        /// 动作口径逐句对齐构造函数里 canvas 取样入口那一段（selectPattern 指向取样项→fname→InitializeBitmap），
        /// 因此“面板未开走新建”与“面板已开走本方法”两条路的最终编辑态完全一致。
        /// 库编辑态三判据一并复位：画布取样不是“从组织库选图”，若留着旧库快照，“重置”按钮会回到上一个库组织
        /// 而不是空白（口径同 RestoreBlockToGrid 的复位注释）。
        /// </summary>
        public void LoadCanvasSelectionToEditGrid(DefaultPatternItem item)
        {
            if (item == null || item.bitmapSource == null) return;
            selectPattern = item;
            selectPatternItem.bitmapSource = item.bitmapSource;
            if (fname != null) fname.Text = item.customName;
            InitializeBitmap(item);   //行列取自选区位图(1 单元=1 像素)，内部完成 col/row 同步、currentBlock 重建、RenderUnitBitmap 与副本预览刷新
            //_editStartedFromLibrary = false;
            _libraryBaselineBlock = null;
            _pendingClearNameOnEdit = false;
        }

        // 反向查找颜色对应的整数值
        private int GetColorKey(Color color)
        {
            foreach (var pair in colorMapping)
            {
                if (pair.Value == color)
                {
                    return pair.Key;
                }
            }
            // 空白/透明等未收录的颜色：返回超出标准色范围的哨兵索引。
            // ColorIntToBitmap 会把 >= standardColors.Count 的索引渲染为透明，GenerateInitialBlock 亦映射回透明，
            // 从而让"空"单元在缩放重建(ConvertBlockToList→GenerateInitialBlock)时安全往返，不再抛异常。
            return EmptyColorIndex;
        }

        // 将 currentBlock 转换回 List<int>
        public List<int> ConvertBlockToList(Color[,] block)
        {
            int rows = block.GetLength(0);
            int cols = block.GetLength(1);
            List<int> result = new List<int>();

            for (int i = 0; i < rows; i++)
            {
                for (int j = 0; j < cols; j++)
                {
                    result.Add(GetColorKey(block[i, j]));
                }
            }

            return result;
        }

        /// <summary>
        /// 生成“入库用”的色号数组：先按 ConvertBlockToList 转色号，再把透明单元(EmptyColorIndex)补成“当前选中色”的色号。
        /// 需求：给某色(如 2 号)设组织后保存入库，透明处应填该色号(2)而非留空——空值(EmptyColorIndex)入库后会被下游当作 0 号色。
        /// 无选中色、或选中色反查不到有效色号(非标准色)时，保持透明原样，绝不臆造填充。
        /// 仅用于写库路径；编辑/预览所依赖的“透明=空白”地基由 ConvertBlockToList 本身保持不变。
        /// </summary>
        private int[] BuildLibraryColorArray(Color[,] block)
        {
            int[] arr = ConvertBlockToList(block).ToArray();
            if (SelectedCopyColor != null)
            {
                int fill = GetColorKey(SelectedCopyColor.Value);
                if (fill != EmptyColorIndex)                       //选中色能反查到有效色号才补，否则保留透明
                    for (int i = 0; i < arr.Length; i++)
                        if (arr[i] == EmptyColorIndex) arr[i] = fill;
            }
            return arr;
        }

        private Color[,] GenerateInitialBlock(List<int> data, int rows, int cols)
        {
            Color[,] block = new Color[rows, cols];

            for (int i = 0; i < rows; i++)
            {
                for (int j = 0; j < cols; j++)
                {
                    int dataIndex = i * cols + j;
                    if (dataIndex < data.Count && colorMapping.ContainsKey(data[dataIndex]))
                    {
                        block[i, j] = colorMapping[data[dataIndex]];
                    }
                    else
                    {
                        // 越界/哨兵(空白)索引一律还原为透明单元，保证"空"的往返一致性
                        block[i, j] = Colors.Transparent;
                    }
                }
            }

            return block;
        }

        /// <summary>
        /// 依 col×row 与**实测容器**计算单个格子像素：尽量铺满容器但不超过 CellMaxSize(40)、不低于 CellMinSize(20)。
        /// 若 col/row 太大即使 20px 也超出容器，则由滚动条呈现(不改变格子最小尺寸)。
        /// </summary>
        private void ComputePixelSize()
        {
            if (blockCols < 1) blockCols = 1;
            if (blockRows < 1) blockRows = 1;
            int container = GetGridContainerSize();
            int fit = Math.Min(container / blockCols, container / blockRows);
            if (fit > CellMaxSize) fit = CellMaxSize;
            if (fit < CellMinSize) fit = CellMinSize;
            pixelSize = fit;
        }

        /// <summary>编辑网格滚动容器的实测边长(取宽高较小者，与原"单一标量同时套两轴"的口径一致)。
        /// 用 ActualWidth/ActualHeight 而**不是** ViewportWidth/ViewportHeight：视口会被自己弹出的滚动条再扣掉一截，
        /// 于是"格子变大→出滚动条→视口变小→格子变小"形成自激振荡；控件自身占位(Actual)由布局行高决定，
        /// 与内容无关，天然无反馈环。拿不到(未加载/隐藏)时退回常量 288。</summary>
        private int GetGridContainerSize()
        {
            var sv = MainWindow?.patternEditPanel?.EditScrollViewer;
            if (sv == null) return GridContainerSize;
            double side = Math.Min(sv.ActualWidth, sv.ActualHeight);
            if (double.IsNaN(side) || double.IsInfinity(side) || side <= 1) return GridContainerSize;
            return (int)side;
        }

        /// <summary>编辑区改为随窗高按比例分配后，网格容器的实测高会跟着窗体变；这里在尺寸变化后重算每格像素并重渲染，
        /// 让格子真正随窗口放大缩小（只改视口不改基准 = 多一圈白边）。
        /// 判据取"算出的 pixelSize 是否变化"：不变就一次位图都不重建，避免布局抖动引起反复重画。
        /// RenderUnitBitmap 是 currentBlock + blockCols/Rows + pixelSize 的纯函数，重画不回写任何编辑状态。</summary>
        private void EditScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            try
            {
                if (currentBlock == null || blockCols < 1 || blockRows < 1) return;      //还没建过网格：无内容可重渲染
                if (currentBlock.GetLength(0) != blockRows || currentBlock.GetLength(1) != blockCols) return;
                int before = pixelSize;
                ComputePixelSize();
                if (pixelSize == before) return;
                RenderUnitBitmap();
            }
            catch (Exception ex)
            {
                //本文件原先没有 using Serilog（历史上从不在此记日志），这里全限定调用以免与 SqlSugar 等同名符号抢解析
                Serilog.Log.Error(ex, (String)Application.Current.FindResource("ExError"));
            }
        }

        /// <summary>
        /// 按 col×row 渲染编辑网格位图：白底 + 绿色网格线 + 各单元色(currentBlock 透明单元留白)。
        /// 位图尺寸 = blockCols*pixelSize × blockRows*pixelSize，交给 Stretch=None 的 imageControl 逐像素显示，
        /// 超出容器(见 GridContainerSize)部分由 ScrollViewer 滚动条呈现。
        /// </summary>
        private void RenderUnitBitmap()
        {
            ComputePixelSize();
            int w = blockCols * pixelSize;
            int h = blockRows * pixelSize;
            bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
            //白底
            FillRectangle(bitmap, 0, 0, w, h, Colors.White);
            //色格：内缩 1px 以露出网格线；透明(空白)单元跳过留白
            for (int i = 0; i < blockRows; i++)
            {
                for (int j = 0; j < blockCols; j++)
                {
                    Color color = currentBlock[i, j];
                    if (color.A == 0) continue;
                    FillRectangle(bitmap, j * pixelSize + 1, i * pixelSize + 1, pixelSize - 1, pixelSize - 1, color);
                }
            }
            //绿色网格线(1px)：竖线 blockCols+1 条、横线 blockRows+1 条，末条贴边用 w-1/h-1 防越界
            Color grid = Colors.Green;
            for (int x = 0; x <= blockCols; x++)
                FillRectangle(bitmap, Math.Min(x * pixelSize, w - 1), 0, 1, h, grid);
            for (int y = 0; y <= blockRows; y++)
                FillRectangle(bitmap, 0, Math.Min(y * pixelSize, h - 1), w, 1, grid);

            imageControl.Source = bitmap;
        }

        private void FillRectangle(WriteableBitmap bitmap, int x, int y, int width, int height, Color color)
        {
            int stride = width * 4;
            byte[] colorData = new byte[stride * height];

            for (int i = 0; i < colorData.Length; i += 4)
            {
                colorData[i] = color.B;
                colorData[i + 1] = color.G;
                colorData[i + 2] = color.R;
                colorData[i + 3] = color.A;
            }

            Int32Rect rect = new Int32Rect(x, y, width, height);
            bitmap.WritePixels(rect, colorData, stride, 0);
        }

        private void ImageControl_MouseDown(object sender, MouseButtonEventArgs e)
        {
            //右键不进画格逻辑，转交"本区域内取色"(见 ImageControl_MouseRightButtonDown)。
            //这里显式判键而不是依赖"MouseDown 是否只对左键触发"：无论框架把右键送不送进来，行为都确定。
            if (e.ChangedButton == MouseButton.Right)
            {
                ImageControl_MouseRightButtonDown(sender, e);
                return;
            }

            //落笔色来源：默认跟随主窗口当前前景色(左侧调色板只表示"副本中待编辑哪种颜色"，不参与落笔色)。
            //但若用户在本区域内右键取过色，则优先用取到的色；一旦检测到主窗口前景色又变了，
            //说明用户回主窗口重新选过色，就放弃取色覆盖、重新跟随——与改动前"始终跟随"的语义兼容。
            Color fore = MainWindow.targetColor;
            if (!_lastTargetColor.Equals(fore))
            {
                _lastTargetColor = fore;
                _pickedBrushColor = null;
            }
            selectedColor = _pickedBrushColor ?? fore;

            //行列数若与输入框不符，先按新 col/row 重建(内部会重算 pixelSize 并重渲染)。
            //此处原先是 int.Parse(col.Text)：col/row 是自由输入的 TextBox，用户把它们清空后，
            //ColRow_TextChanged 的 TryParse 早退并不会把值填回来，于是"点一下网格"就抛 FormatException，
            //而本方法没有任何 try/catch，异常直达全局处理。改为 TryParse + 与 ResizeFabric 同一口径
            //(非法/空/小于1 一律视为"尺寸没变")：解析不出合法正整数时不重建，按当前网格继续落笔。
            if (int.TryParse(col?.Text, out int c) && int.TryParse(row?.Text, out int r)
                && c >= 1 && r >= 1 && (c != blockCols || r != blockRows))
            {
                ResizeFabric();
            }

            //命中格换算与落笔收口到 TryGetCell / PaintCell，供"按下"与"拖动跨格"两条路径共用同一口径
            if (!TryGetCell(e, out int cx, out int cy)) return;
            PaintCell(cx, cy);                       //起笔无条件画：即使与上一次落在同一格也要画，因为中途可能换了色
            _lastPaintCx = cx;
            _lastPaintCy = cy;
            _painting = true;
            //捕获鼠标：拖到网格/容器外仍能持续收到 MouseMove 与最终的 MouseUp，途中也不会误触发别处控件；
            //松手由 ImageControl_MouseUp 释放，异常收不到 Up 时面板关闭会退订事件，实例字段随新实例复位。
            imageControl.CaptureMouse();
        }

        /// <summary>
        /// 命中格换算（左键起笔与拖动续画共用一套口径，避免两份实现漂移）。
        /// Stretch=None 下 imageControl 元素坐标=位图坐标，÷pixelSize 即单元，越界一律夹取到 [0, cols/rows-1]。
        /// 返回 false 表示当前没有可计算的网格(控件或数据未就绪)，调用方应直接早退。
        /// </summary>
        private bool TryGetCell(MouseEventArgs e, out int cx, out int cy)
        {
            cx = -1; cy = -1;
            if (imageControl == null || currentBlock == null || pixelSize <= 0) return false;
            Point p = e.GetPosition(imageControl);
            cx = (int)(p.X / pixelSize);
            cy = (int)(p.Y / pixelSize);
            if (cx < 0) cx = 0;
            if (cy < 0) cy = 0;
            if (cx >= blockCols) cx = blockCols - 1;
            if (cy >= blockRows) cy = blockRows - 1;
            return true;
        }

        /// <summary>把一格写为当前落笔色、重渲染并请求副本刷新(防抖合并)。按下与拖动跨格都走这里，口径唯一。</summary>
        private void PaintCell(int cx, int cy)
        {
            currentBlock[cy, cx] = selectedColor;
            InvalidateLoadedOrgNameIfEdited();   //编辑区数据已变：若内容来自刚载入的库组织，清空其名字
            RenderUnitBitmap();
            //updateBlockFlag = false;
            RequestCopyPreviewRefresh(true);     //画格即时反映到副本铺贴预览(防抖，未选色则跳过)
        }

        /// <summary>编辑区数据发生变化(画格/改尺寸等)时调用：若当前内容来自"刚从组织库载入"(名称框即库组织名)，
        /// 则清空选中色名称框与内存后备 fname——编辑后内容已非那个库组织，沿用其名会误导，保存时应视为未命名。</summary>
        private void InvalidateLoadedOrgNameIfEdited()
        {
            if (!_pendingClearNameOnEdit) return;
            _pendingClearNameOnEdit = false;                     //一次性：清掉后不再干扰用户随后手输的名字
            if (fname != null) fname.Text = "";
            if (SelectedCopyColor != null && _paletteNameByColor.TryGetValue(SelectedCopyColor.Value, out var nb) && nb != null)
                nb.Text = "";
        }

        /// <summary>
        /// 按住拖动经过**新格子**时续画。两条刻意的约束：
        /// ① 仅当 (cx,cy) 与上一格不同才写回+重渲染——MouseMove 按鼠标采样率高频触发，
        ///    否则一次拖动会把 RenderUnitBitmap(每次新建整张 WriteableBitmap 并重铺全部格子)跑上百次；
        /// ② 不回读 col/row、不调 ResizeFabric：拖动途中网格尺寸与坐标基准必须稳定，不然会跳格错位。
        /// </summary>
        private void ImageControl_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_painting) return;
            //兜底防"粘笔"：CaptureMouse() 不保证成功(鼠标可能已被其它元素捕获)，一旦捕获失败、松手的 MouseUp
            //就送不回本控件，_painting 会一直停在 true，之后鼠标只要移动就继续画。这里直接读按键实时状态收口，
            //三键全松即判定本次绘制结束——不判具体按钮，故不改变"任意键按下都能画"的既有口径。
            if (e.LeftButton != MouseButtonState.Pressed
                && e.MiddleButton != MouseButtonState.Pressed
                && e.RightButton != MouseButtonState.Pressed)
            {
                _painting = false;
                _lastPaintCx = -1;
                _lastPaintCy = -1;
                return;
            }
            if (!TryGetCell(e, out int cx, out int cy)) return;
            if (cx == _lastPaintCx && cy == _lastPaintCy) return;   //同一格内移动不重复落笔
            _lastPaintCx = cx;
            _lastPaintCy = cy;
            PaintCell(cx, cy);
        }

        /// <summary>松手结束一次连续绘制：复位标志并释放鼠标捕获。不判按钮，保证任何键起笔都能收口。</summary>
        private void ImageControl_MouseUp(object sender, MouseButtonEventArgs e)
        {
            _painting = false;
            _lastPaintCx = -1;
            _lastPaintCy = -1;
            if (imageControl != null && imageControl.IsMouseCaptured) imageControl.ReleaseMouseCapture();
        }

        /// <summary>
        /// 右键＝在本区域内取色：把命中的那一格的颜色设为落笔色，供随后左键继续画同色。
        /// 取色源只读 currentBlock(本面板自己的编辑网格)，不读主画布也不改任何数据，天然限定在"本区域"内。
        /// 空白单元如实取其存储的透明色(Color 默认 A=0)，**不**折算成白底显示的那个白色：
        /// "透明=空白"是副本铺贴跳色、GetColorKey 哨兵往返、空白提交=取消编辑三处共同依赖的地基，
        /// 取到透明后左键落笔即擦除该格，属有意保留的用法。
        /// 只做取色不碰 ResizeFabric：即使 X/Y 框刚改过、防抖尚未重建，取到的仍是画面上看到的那一格。
        /// </summary>
        private void ImageControl_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (imageControl == null || currentBlock == null) return;

            //与左键同一套命中换算：Stretch=None 下元素坐标=位图坐标，÷pixelSize 即单元，越界夹取到有效范围
            Point position = e.GetPosition(imageControl);
            int cx = (int)(position.X / pixelSize);
            int cy = (int)(position.Y / pixelSize);
            if (cx < 0) cx = 0;
            if (cy < 0) cy = 0;
            if (cx >= blockCols) cx = blockCols - 1;
            if (cy >= blockRows) cy = blockRows - 1;

            //如实取存储值，包括空白单元的透明(A=0)，不折算成白底显示的那个白色。
            //依据(用户实测裁决)：改 X/Y 时新增的格子本来就是透明——见 ResizeFabric 里 `Color[,] nb = new Color[r, c]`
            //及其注释"新块默认透明(Color[,] 零值 A==0)"；取色若把透明报成白色，就与"新增格=空白"相悖，
            //且"透明=空白"同时被副本铺贴跳色、GetColorKey 哨兵往返、空白提交=取消编辑三处依赖，不可在此另立。
            Color picked = currentBlock[cy, cx];
            _pickedBrushColor = picked;                  //后续左键落笔优先用它(直到主窗口重新选色或再次取色)
            selectedColor = picked;                      //本次即生效，不必多点一次左键才换色
            //关键：同时把 _lastTargetColor 锚定为"此刻"的主窗口前景色。
            //否则取色后第一次左键会因 _lastTargetColor 仍是旧值(初值 Gray)被判定成"用户回主窗口重新选了色"，
            //立刻把刚取到的色清掉、用前景色落笔——表现为"右键白取了，左键还是老颜色"。
            //imageControl 非 null 蕴含 MainWindow 非 null(它是 MainWindow?.patternEditPanel?.GridImage)。
            _lastTargetColor = MainWindow.targetColor;
            //轻反馈：只显示色号(按要求不带格子坐标)。色号口径与左侧色号列表严格一致——GetColorKey 查的 colorMapping
            //就是 MainWindow.standardColorDic(L123)，而列表键由 GetAreacColor 从同一字典取出(currColorDic.Add(index,…))。
            //非标准色(混色/手工色)与空白单元的透明都反查不到号，一律显示 #-,绝不能把哨兵 EmptyColorIndex(int.MaxValue)当色号打出来。
            //即：看着是白、数据是空白的格子 ToolTip 就是 #-（"这格没色号"），不是白色有自己的号。
            int key = GetColorKey(picked);
            imageControl.ToolTip = key == EmptyColorIndex ? "#-" : $"#{key}";
            e.Handled = true;                            //吃掉右键，不再走画格分支，也避免冒泡到别处的右键处理
        }

        //col/row 输入框变化 → 400ms 防抖合并 → 调 ResizeFabric。避免“8→12”过程中被中间值“1”劫持引发图像抖动。
        //空/非法/无变化仍走早退分支；实际重建与“缩小丢弃确认”均在 ResizeFabric 内部完成。
        private System.Windows.Threading.DispatcherTimer _colRowDebounce;
        private void ColRow_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (suppressColRowRefresh) return;                     //程序化重置(InitializeEmptyBitmap)/回滚期间不响应
            if (currentBlock == null) return;                     //初始化早期忽略
            if (!int.TryParse(col?.Text, out int c) || c < 1) return;
            if (!int.TryParse(row?.Text, out int r) || r < 1) return;
            if (c == blockCols && r == blockRows) return;         //与当前一致，无需重建
            //重启防抖：用户输入停顿 ~400ms 才提交，其间任何新按键都会把提交向后推。
            if (_colRowDebounce == null)
            {
                _colRowDebounce = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(400)
                };
                _colRowDebounce.Tick += (s, a) =>
                {
                    _colRowDebounce.Stop();
                    ResizeFabric();
                };
            }
            _colRowDebounce.Stop();
            _colRowDebounce.Start();
        }

        /// <summary>
        /// 依 col/row 现值调整网格尺寸，保留已画内容(左上角对齐)：
        /// 二维区域复制——把 [0..minR-1]×[0..minC-1] 原样搬到新块，其余单元保持透明。
        /// 旧实现 flatten 成一维后按新列数重解释(步长变化)会让内容错步斜切，本函数彻底规避。
        /// 缩小不做确认提示，直接按新尺寸应用，超出新边界的已画单元自然丢弃。
        /// 行列超过 MaxEditGridSize(500) 时钳到上限回写输入框并提示，防止超大网格拖垮内存/入库。
        /// 不调用 InitializeBitmap，避免把 initialBlock(✕ 复位基线)误覆盖为 resize 后的版本。</summary>
        private void ResizeFabric()
        {
            if (!int.TryParse(col?.Text, out int c) || c < 1) return;
            if (!int.TryParse(row?.Text, out int r) || r < 1) return;
            if (c > MaxEditGridSize || r > MaxEditGridSize)      //超上限一律钳到 MaxEditGridSize 并回写输入框(抑制 TextChanged 防再入)：
            {                                                    //new Color[r,c] 与编辑位图随行列平方膨胀，不能让 1000×1000 这类输入走进去
                c = Math.Min(c, MaxEditGridSize);
                r = Math.Min(r, MaxEditGridSize);
                bool oldSuppress = suppressColRowRefresh;
                suppressColRowRefresh = true;
                try { col.Text = c.ToString(); row.Text = r.ToString(); }
                finally { suppressColRowRefresh = oldSuppress; }
                MessageDialog.Show(OwnerWin,
                    string.Format((string)Application.Current.FindResource("RowColOverLimit"), MaxEditGridSize),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
            }
            if (c == blockCols && r == blockRows) return;
            if (currentBlock == null)
            {
                //初始化早期兜底：无原块可保，仅更新尺寸与重画空网格。
                blockCols = c; blockRows = r;
                RenderUnitBitmap();
                RequestCopyPreviewRefresh(true);
                return;
            }

            int oldRows = blockRows, oldCols = blockCols;

            //二维区域复制：新块默认透明(Color[,] 零值 A==0)，重叠区原样搬运。
            Color[,] nb = new Color[r, c];
            int copyR = Math.Min(r, oldRows);
            int copyC = Math.Min(c, oldCols);
            for (int y = 0; y < copyR; y++)
                for (int x = 0; x < copyC; x++)
                    nb[y, x] = currentBlock[y, x];

            currentBlock = nb;
            blockCols = c;
            blockRows = r;
            InvalidateLoadedOrgNameIfEdited();   //改尺寸=编辑区数据变化：若内容来自刚载入的库组织，清空其名字

            RenderUnitBitmap();
            RequestCopyPreviewRefresh(true);
        }

        //本地选色相关方法(ColorButton_Click/ColorComboBox_SelectionChanged/CreatColorComboBox)已随选色行移除，
        //编辑颜色改为绘制时取主窗口 targetColor（见 ImageControl_MouseDown）。
        #region 编辑面板调色板
        /// <summary>
        /// 在编辑面板左侧颜色容器中，列出主窗口“整幅图中实际存在”的颜色（先 GetWholeImageColors 刷新 currColorDic，再据其生成 ToggleButton），而非全部标准色号。
        /// 每个按钮背景为该现有颜色、内容为色号；ToggleButton 无 GroupName，选中互斥在 Checked 回调里手动处理，选中即设定编辑色 selectedColor。
        /// 打开面板时不设默认选中，颜色须由用户手动点选后才作为落笔色。
        /// </summary>
        private void BuildColorPalette()
        {
            Panel host = MainWindow?.patternEditPanel?.ColorHost;
            if (host == null) return;
            //整幅图取色：GetAreacColor 读的是选框源，这里用 GetWholeImageColors 临时把整图交给扫描并回填 currColorDic，取完自动还原
            MainWindow.GetWholeImageColors();
            host.Children.Clear();
            _paletteBtnByColor.Clear();
            _paletteNameByColor.Clear();
            _currentPaletteBtn = null;                             //重建前清空，避免兜底引用到已移除的旧按钮
            //样式现定义于 PatternEditPanel 自身资源(UserControl.Resources)。用面板 TryFindResource 直接取到并静态赋值，
            //避免 SetResourceReference 动态引用在面板隐藏/视觉树未连接时解析不到，导致自定义模板(选中边框/红点)整个失效。
            Style paletteStyle = MainWindow.patternEditPanel.TryFindResource("PatternPaletteButtonStyle") as Style;
            foreach (var kv in MainWindow.currColorDic)
            {
                Color color = kv.Value;
                //纵向排列：每行 = 颜色按钮 + 右侧组织名称框(默认空，库选图/切色时回填)
                var rowPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                var tb = new ToggleButton
                {
                    Width = 28,
                    Height = 28,
                    //左边距归 0：让色块左边缘与上半区副本图的最左边对齐（外层 6 + Border 0 + colorHost 0 + 此处 0 = 6）；
                    //其余三边维持 3，行内色块与名称框、行与行之间的间距观感不变
                    Margin = new Thickness(0, 3, 3, 3),
                    FontSize = 10,
                    Background = new SolidColorBrush(color),
                    BorderBrush = Brushes.Gray,
                    BorderThickness = new Thickness(1),
                    Content = kv.Key,
                    ToolTip = kv.Key
                };
                //专用样式：选中=高亮边框，已确定组织=红点(见 PatternEditPanel.Resources PatternPaletteButtonStyle)
                if (paletteStyle != null)
                    tb.Style = paletteStyle;
                else
                    tb.SetResourceReference(ToggleButton.StyleProperty, "PatternPaletteButtonStyle");   //兜底：仍走动态引用
                tb.Checked += PanelColorButton_Checked;
                tb.Unchecked += PanelColorButton_Unchecked;   //取消选中(含点同一色取消)：把 SelectedCopyColor 归 null，使后续编辑区改动不再刷新预览
                //该颜色若已有“已确定”的组织(同一实例内)，重建后立即恢复红点显示
                if (_confirmed.ContainsKey(color))
                    tb.Tag = "edited";

                //组织名称框：默认空；若该色已确定过组织，恢复其保存的名称。
                //宽度按用户要求收窄(80→56、左边距 6→4)：它是两红线间最空的填充物，缩它即缩整列间隙；
                //左列 Auto 宽随之收缩，右侧编辑网格(*列)自动多占回来的宽度。
                var nameBox = new TextBox
                {
                    Width = 56,
                    Height = 24,
                    Margin = new Thickness(4, 0, 2, 0),
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Text = _confirmed.TryGetValue(color, out var ex) ? (ex?.Name ?? "") : ""
                };
                //每行右侧“清空”按钮：清除该颜色已填入的组织覆盖(移除 _confirmed、去红点、清名称框)
                var clearBtn = new Button
                {
                    Width = 30,
                    Height = 24,
                    Margin = new Thickness(2, 0, 3, 0),
                    FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    FontSize = 14,
                    Content = "\uE74D"                            // 垃圾桶图标(Segoe MDL2 Assets 的 Delete 字形)，替代原“清空”文字
                };
                Color clearColor = color;
                clearBtn.Click += (s, e) => ClearColorCover(clearColor);
                rowPanel.Children.Add(tb);
                rowPanel.Children.Add(nameBox);
                rowPanel.Children.Add(clearBtn);
                host.Children.Add(rowPanel);
                _paletteBtnByColor[color] = tb;
                _paletteNameByColor[color] = nameBox;
            }
            //按要求：打开面板时不设默认选中；此处选中仅表示副本中待编辑的颜色(SelectedCopyColor)，与右侧落笔色无关
            _shownScope = (MainWindow.seleJacIndex, MainWindow.currentJacStyleIndex);   //记住本次呈现的作用域，供 RequestCoverScopeRefresh 比对
        }

        //最近一次已呈现的“贾卡×分块”作用域；与当前键不同＝换了一块图，调色板与副本都要按该块自己的分片重建。
        //在 BuildColorPalette 末尾赋值（而不是在调用方），保证“调色板真的建成了”与“作用域已对齐”同步，
        //host 为空提前返回时不会被误记为已对齐。
        private (int, int)? _shownScope;

        /// <summary>主窗口切换贾卡(1/2/3 按钮、ALT+S 前后针床)或切换 A~F 分块后调用，让面板跟随新作用域：
        /// 重建调色板（红点/名称取自该块自己的分片）+ 刷新副本预览（只铺该块的已确定组织）。
        /// 键比对去重：同作用域内的反复刷新（编辑、拖拽、防抖）不会重建调色板，以免打断用户已选中的颜色。
        /// 换块时一并清掉“正在编辑但未确定”的内容——它属于上一块，跨块保留会把上一块的网格串到新块上。</summary>
        public void RequestCoverScopeRefresh()
        {
            if (MainWindow == null) return;
            var key = (MainWindow.seleJacIndex, MainWindow.currentJacStyleIndex);
            if (_shownScope == key)
            {
                //作用域未变：仅让副本与新图层一致（同一块内改过尺寸/图层时仍需重铺）
                try { MainWindow.RefreshPatternCopyPreview(); } catch { }
                return;
            }
            SelectedCopyColor = null;                          //换块：上一块的选中色在新块调色板里未必存在
            _currentPaletteBtn = null;
            fname.Text = "";
            InitializeEmptyBitmap();                           //编辑网格回到空白（未确定内容不跨块存活）
            BuildColorPalette();                               //内部会 GetWholeImageColors 回填 currColorDic 并同步 _shownScope
            try { MainWindow.RefreshPatternCopyPreview(); } catch { }
        }

        /// <summary>
        /// 清空指定颜色已填入的组织覆盖信息：移除其 _confirmed 记录、去掉调色板按钮红点、清空名称框；
        /// 若正是当前选中色，同时把编辑网格复位为 1×1 空白并清内存后备名 fname。最后刷新副本预览去掉该色铺贴。
        /// 与 CommitCurrentToConfirmed 的“空白=取消编辑”路径同一语义，只是可针对任意颜色就地触发。
        /// </summary>
        private void ClearColorCover(Color color)
        {
            _confirmed.Remove(color);
            if (_paletteBtnByColor.TryGetValue(color, out var btn) && btn != null)
                btn.Tag = null;                                   // Trigger Property=Tag Value=edited 不再匹配→红点消失
            if (_paletteNameByColor.TryGetValue(color, out var nb) && nb != null)
                nb.Text = "";                                     // 名称框清空
            //清的是当前正在编辑的颜色：编辑网格与内存后备名一并复位，避免残留
            if (SelectedCopyColor != null && SelectedCopyColor.Value.Equals(color))
            {
                fname.Text = "";
                InitializeEmptyBitmap();
            }
            RequestCopyPreviewRefresh();                          // 副本去掉该色铺贴
        }

        //把某颜色右侧名称框内容写入内存后备 fname.Text；无对应框(未生成)则清空，避免污染新增/更新逻辑
        private void SyncFnameFromColor(Color? color)
        {
            if (color != null && _paletteNameByColor.TryGetValue(color.Value, out var box))
                fname.Text = box.Text;
            else
                fname.Text = "";
        }

        //把某颜色右侧名称框重置为其“已确定”状态：已确定=显示保存名称，未确定=空。
        //用于切换颜色时丢弃未确认的名称编辑(与网格“未确认编辑丢弃”保持同一语义)。
        private void ResetNameBoxToConfirmed(Color color)
        {
            if (_paletteNameByColor.TryGetValue(color, out var box))
                box.Text = _confirmed.TryGetValue(color, out var e) ? (e?.Name ?? "") : "";
        }

        //面板色块选中：单选互斥（ToggleButton 无 GroupName，手动取消同级）。
        //语义：左侧调色板选中的是“上方预览图副本中需要被编辑的那种颜色”，并非右侧网格的落笔色（落笔色固定取主窗口前景色）。
        public Color? SelectedCopyColor { get; private set; }
        private void PanelColorButton_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton t) return;
            //单选互斥(ToggleButton 无 GroupName，手动取消同级)。
            //按钮现分居各自行容器(StackPanel)，同级遍历需下探 ColorHost 每个行的子控件。
            Panel host = MainWindow?.patternEditPanel?.ColorHost;
            if (host != null)
            {
                foreach (var rowObj in host.Children)
                {
                    if (rowObj is not Panel row) continue;
                    foreach (var child in row.Children)
                    {
                        if (child is ToggleButton other && !ReferenceEquals(other, t) && other.IsChecked == true)
                            other.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
                    }
                }
            }
            //记录副本待编辑颜色；不再写 selectedColor，避免影响右侧网格落笔
            Color color = (t.Background as SolidColorBrush)?.Color ?? Colors.Transparent;
            //切换色块：目标色有“已确定”组织→直接载入替换(不再判断/询问编辑区是否已保存)；目标色无组织→保留编辑区数据不动(不清空、不询问)。
            bool targetHasConfirmed = _confirmed.TryGetValue(color, out var incoming) && incoming?.Block != null;
            //保留态：目标色无已存组织、但编辑区正显示着“从组织库载入/上一色未保存”的内容——此时应把随内容一起带来的名字(fname)保留并回填到本色名称框，
            //而不是走 ResetNameBoxToConfirmed 清空(那会抹掉刚载入的数据库组织名，导致“先选组织后选色”时保存后名称框为空)。
            bool keepingEdit = !targetHasConfirmed && !IsBlockBlank(currentBlock);
            string pendingName = fname?.Text ?? "";               //必须在任何名称框重置/fname 同步之前捕获
            //离开上一个颜色：未点“确定”保存则其名称框一并清空(与网格“未确认编辑丢弃”一致)；已保存则恢复为保存时的名称
            if (SelectedCopyColor != null && !SelectedCopyColor.Value.Equals(color))
                ResetNameBoxToConfirmed(SelectedCopyColor.Value);
            SelectedCopyColor = color;
            _currentPaletteBtn = t;                                //记住当前选中按钮，提交红点兜底用
            if (targetHasConfirmed)
            {
                //目标色有已存组织→载入替换，名称框对齐其已存名
                ResetNameBoxToConfirmed(color);
                SyncFnameFromColor(color);
                RestoreBlockToGrid(incoming.Block);
            }
            else if (keepingEdit)
            {
                //保留编辑区内容与名字：把 pendingName 写进本色名称框与 fname，不清空
                if (_paletteNameByColor.TryGetValue(color, out var keepNb) && keepNb != null)
                    keepNb.Text = pendingName;
                fname.Text = pendingName;
            }
            else
            {
                //目标色无组织且编辑区本就空→名称框对齐(空)，再同步进内存后备 fname
                ResetNameBoxToConfirmed(color);
                SyncFnameFromColor(color);
            }
            RequestCopyPreviewRefresh();     //切换后刷新副本预览(显示该色已确定组织/空白，其它已确定色仍可见)
        }

        /// <summary>取消选中：仅当取消的是“当前选中色”时把 SelectedCopyColor 归 null，
        /// 使“未选中/选中又取消”两种状态统一走同一闸门(编辑区数据变化不再刷新预览)，并让提交/丢弃等既有 null 守卫语义一致。
        /// 切换颜色时本方法会因 PanelColorButton_Checked 的互斥逻辑对旧色被程序化取消而先嵌套触发，
        /// 故在此补回原“离开该色清名称框”动作(ResetNameBoxToConfirmed)，随后 Checked 处理器会把 SelectedCopyColor 设为新色，净结果正确。
        /// 取消后主动刷新一次预览：SelectedCopyColor 已归 null，该色若无“已确定”组织则其区域不再被 currentBlock 覆盖→回落原始底色(改回原样)；
        /// 若有已存组织则回落显示该组织。“取消后再改编辑区不更新”仍由 skipWhenNoSelection 闸门保证，与本句不冲突。</summary>
        private void PanelColorButton_Unchecked(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton t) return;
            Color color = (t.Background as SolidColorBrush)?.Color ?? Colors.Transparent;
            if (SelectedCopyColor != null && SelectedCopyColor.Value.Equals(color))
            {
                ResetNameBoxToConfirmed(color);          //离开该色：丢弃未确认的名称编辑(与原切换逻辑同语义)
                SelectedCopyColor = null;
                _currentPaletteBtn = null;
                RequestCopyPreviewRefresh();             //取消瞬间刷新：无已存组织的色块区域改回原样(切换时会被新色刷新在防抖内合并)
            }
        }

        /// <summary>把某个已确定的组织矩阵恢复到右侧编辑网格(同步 col/row 文本、currentBlock 并重渲染)。</summary>
        private void RestoreBlockToGrid(Color[,] block)
        {
            suppressColRowRefresh = true;
            //_editStartedFromLibrary = false;                       //恢复的是"已确定"组织，非库编辑；重置目标仍为 1×1 空白
            _libraryBaselineBlock = null;
            _pendingClearNameOnEdit = false;
            try
            {
                blockRows = block.GetLength(0);
                blockCols = block.GetLength(1);
                if (col != null) col.Text = blockCols.ToString();
                if (row != null) row.Text = blockRows.ToString();
                currentBlock = DeepCopyColorArray(block);
                initialBlock = DeepCopyColorArray(currentBlock);
                RenderUnitBitmap();
            }
            finally
            {
                suppressColRowRefresh = false;
            }
        }

        // ===== 方向微调十字：循环平移 currentBlock 内容 1 格(与 PatternMovePage 的 OffsetBitmap 语义对齐) =====
        //参考中 OffsetBitmap 对 bitmapSource 进行行/列环绕平移，内容整体往一个方向移动，越界部分环绕到对面；
        //这里对当前正在编辑颜色的 currentBlock(Color[,]) 作同样的环绕平移，并重画右侧网格位图 + 刷新副本铺贴预览。
        //与当前选中颜色未选时提示先选色，避免平移不反映到副本预览上却默默丢失。✕ 复位不保留平移(回 initialBlock/库基线)。
        private void ShiftCurrentBlock_Click(object sender, RoutedEventArgs e)
        {
            Button b = sender as Button;
            string dir = b == null ? null : b.Tag as string;
            if (string.IsNullOrEmpty(dir)) return;
            if (SelectedCopyColor == null)
            {
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("InstructionColorSelection"),
                    (string)Application.Current.FindResource("Prompt"),
                    MessageBoxButton.OK);
                return;
            }
            Color[,] rolled = RollBlock(currentBlock, dir);
            if (rolled == null) return;
            currentBlock = rolled;
            RenderUnitBitmap();
            RequestCopyPreviewRefresh();
        }

        /// <summary>将 block 内容沿 direction(up/down/left/right) 循环平移 1 格，尺寸不变；方向不合法或空图时返回 null。</summary>
        private Color[,] RollBlock(Color[,] block, string direction)
        {
            if (block == null) return null;
            int rows = block.GetLength(0);
            int cols = block.GetLength(1);
            if (rows <= 0 || cols <= 0) return null;
            Color[,] nb = new Color[rows, cols];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int sr = r, sc = c;
                    switch (direction)
                    {
                        case "up":    sr = (r + 1) % rows; break;               //内容整体上移，顶行环绕到底
                        case "down":  sr = (r - 1 + rows) % rows; break;        //内容整体下移，底行环绕到顶
                        case "left":  sc = (c + 1) % cols; break;               //内容整体左移，左列环绕到右
                        case "right": sc = (c - 1 + cols) % cols; break;        //内容整体右移，右列环绕到左
                        default: return null;
                    }
                    nb[r, c] = block[sr, sc];
                }
            return nb;
        }

        /// <summary>点“确定”时：把当前网格提交为选中颜色的“已确定”组织，并给对应按钮打红点。
        /// 特例：若当前网格为空白(被重置后无任何非透明单元)，则视为“取消编辑”——移除该色已确定内容、清除红点与名称框，按钮回到未编辑状态。</summary>
        private void CommitCurrentToConfirmed()
        {
            //尚未选中任何颜色，无提交对象：必须给提示。原先这里静默 return，用户点了保存只见界面不动，
            //无从知道差在“没选色”这一步（落笔色固定取主窗口前景色，与左侧选中色是两套语义）。
            if (SelectedCopyColor == null)
            {
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("CoverSaveNeedsColor"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
                return;
            }
            Color color = SelectedCopyColor.Value;
            if (currentBlock == null) return;
            //红点/按钮定位(先取好，供“取消编辑”与“确认编辑”两条路径共用)
            ToggleButton btn = null;
            _paletteBtnByColor.TryGetValue(color, out btn);
            if (btn == null) btn = _currentPaletteBtn;
            _paletteNameByColor.TryGetValue(color, out var nb);

            //空白(全透明)提交 = 取消编辑：移除已确定内容、清红点/名称，按钮回到未编辑态
            if (IsBlockBlank(currentBlock))
            {
                _confirmed.Remove(color);
                if (btn != null) btn.Tag = null;                   //Trigger Property=Tag Value=edited 不再匹配→红点消失
                if (nb != null) nb.Text = "";
                fname.Text = "";
                RequestCopyPreviewRefresh();                       //副本去掉该色铺贴
                return;
            }

            //名称优先取该色右侧名称框实时内容(用户可能直接改过)，取不到退回内存后备
            string name = nb != null ? nb.Text : fname.Text;
            //锚点掩码：以最近一次原始合成快照生成该色位置集合，并与旧掩码(尺寸一致时)取并集。
            //并集而非替换：粘贴烧图后主图中该色像素可能已消失，若每次重算会丢失原锚点→再次编辑无效；
            //尺寸不一致(新建列/改宽高)时旧掩码作废，只保留本次快照生成的新掩码。
            BitArray newMask = BuildAnchorMask(color);
            if (_confirmed.TryGetValue(color, out var prev) && prev?.Mask != null
                && newMask != null && prev.MaskW == _rawSnapW && prev.MaskH == _rawSnapH)
            {
                for (int i = 0; i < newMask.Length; i++)
                    if (prev.Mask[i]) newMask[i] = true;
            }
            _confirmed[color] = new ConfirmedPatternEntry
            {
                Block = DeepCopyColorArray(currentBlock),
                Name = name,
                Mask = newMask,
                MaskW = newMask == null ? 0 : _rawSnapW,
                MaskH = newMask == null ? 0 : _rawSnapH
            };
            if (btn != null)
                btn.Tag = "edited";                                //触发 PatternPaletteButtonStyle 红点(Trigger Property="Tag")
        }

        /// <summary>
        /// 由最近一次“原始合成”快照生成锚点掩码：标记整幅图中该颜色像素的全部位置。
        /// 无快照(尚未刷新过副本预览)时返回 null，铺贴退回纯像素判色。
        /// </summary>
        private BitArray BuildAnchorMask(Color color)
        {
            if (_rawSnapSrc == null || _rawSnapW <= 0 || _rawSnapH <= 0) return null;
            BitArray mask = new BitArray(_rawSnapW * _rawSnapH);
            for (int y = 0; y < _rawSnapH; y++)
            {
                int rowBase = y * _rawSnapStride;
                int maskBase = y * _rawSnapW;
                for (int x = 0; x < _rawSnapW; x++)
                {
                    int i = rowBase + x * 4;                      //Bgra32
                    if (_rawSnapSrc[i] == color.B && _rawSnapSrc[i + 1] == color.G
                        && _rawSnapSrc[i + 2] == color.R && _rawSnapSrc[i + 3] == color.A)
                        mask[maskBase + x] = true;
                }
            }
            return mask;
        }

        /// <summary>网格是否为“空白”：无任何非透明单元(所有单元 Alpha==0)。重置后的 1×1 空白即属此。</summary>
        private bool IsBlockBlank(Color[,] block)
        {
            if (block == null) return true;
            int rows = block.GetLength(0);
            int cols = block.GetLength(1);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    if (block[r, c].A != 0) return false;          //有任一非透明单元=非空白
            return true;
        }

        // ===== 副本实时预览：非破坏性铺贴(只写传入的预览像素缓冲，不触碰真实图层/colorDatas) =====
        //小圆点/网格每次改动都请求刷新，用 ~120ms 防抖合并，避免大位图逐格重算卡顿。
        private System.Windows.Threading.DispatcherTimer _previewDebounce;
        /// <summary>请求刷新副本预览(120ms 防抖合并)。skipWhenNoSelection=true 用于“编辑区数据变化”类触发：
        /// 未选中左侧目标色时，编辑区内容不归属任何色、也不应反映到预览，直接跳过(不影响 _confirmed 驱动的刷新)。</summary>
        private void RequestCopyPreviewRefresh(bool skipWhenNoSelection = false)
        {
            if (MainWindow == null) return;
            if (skipWhenNoSelection && SelectedCopyColor == null) return;   //未选目标色：编辑区改动不推送预览
            if (_previewDebounce == null)
            {
                _previewDebounce = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(120)
                };
                _previewDebounce.Tick += (s, e) =>
                {
                    _previewDebounce.Stop();
                    try { MainWindow.RefreshPatternCopyPreview(); } catch { }
                };
            }
            _previewDebounce.Stop();      //重排队，合并连续输入
            _previewDebounce.Start();
        }

        /// <summary>
        /// 由 MainWindow.RefreshPatternCopyPreview 回调：在整图合成底图的一个副本缓冲(buf, Bgra32)上，
        /// 把“每个已确定颜色 + 当前正在编辑颜色”的网格组织，按 1 单元格=1 像素循环铺到与该颜色相同的像素上。
        /// 判色用 buf 的原始快照(src)，写入改 buf，确保多色互不串色；透明单元格保留原底色(不覆盖)。
        /// confirmedOnly=true 时只铺“已确定(_confirmed)”、跳过“当前编辑瞬态层”——用于“应用到原图”落地：
        /// 落库以“已保存”清单为准最可预测，预览里那格“改了没点保存”的瞬态不随落地带走。
        /// </summary>
        public void ApplyPatternPreviewOnto(byte[] buf, int w, int h, int stride, bool confirmedOnly = false)
        {
            if (buf == null || w <= 0 || h <= 0) return;
            byte[] src = (byte[])buf.Clone();        //以原始底图颜色判定归属区域
            //缓存铺贴前的原始合成快照：确定时据此生成/合并该色锚点掩码(粘贴烧图后像素锚点消失，靠掩码续编辑)
            _rawSnapSrc = src;
            _rawSnapW = w; _rawSnapH = h; _rawSnapStride = stride;
        
            //1) 先铺所有“已确定”的颜色(像素判色 OR 该色锚点掩码)
            foreach (var kv in _confirmed)
                TileBlockOnto(buf, src, kv.Value.Block, kv.Key, w, h, stride, kv.Value.Mask, kv.Value.MaskW, kv.Value.MaskH);
        
            //2) 再用“当前正在编辑”的组织覆盖其颜色区域，实现编辑即时可见；
            //  该色已有“已确定”掩码时同样参与命中判定，保证粘贴烧图后正在编辑仍可见。
            //  confirmedOnly(落地)时整段跳过：只铺 _confirmed，不将未保存的编辑瞬态落回原图。
            if (!confirmedOnly && SelectedCopyColor != null && currentBlock != null)
            {
                ConfirmedPatternEntry selEntry = null;
                _confirmed.TryGetValue(SelectedCopyColor.Value, out selEntry);
                TileBlockOnto(buf, src, currentBlock, SelectedCopyColor.Value, w, h, stride,
                    selEntry?.Mask, selEntry?.MaskW ?? 0, selEntry?.MaskH ?? 0);
            }
        }

        /// <summary>“应用到原图”：把预览中“已确定(_confirmed)”的组织覆盖真正写回当前这块花型（工程态：图层+colorDatas；
        /// 中转站(沙盒)态：只写图层位图、不转 colorDatas）。
        /// 口径（用户 2026-11-01 锁定）：①只落“已保存”的 _confirmed；②只作用当前这把贾卡的当前这块（seleJacIndex×currentJacStyleIndex），绝不动其他贾卡位；
        /// ③整批一步撤销（交 DoStep 记一次）。空清单(无可应用内容)不落地；实际写回与态分叉收尾在 MainWindow.ApplyCoverToCurrentBlock。
        /// 口径变更（用户 2026-11-11）：点“应用”默认先自动执行一次“保存”（见 AutoSaveBeforeApply），
        /// “改了没点软盘”的编辑不再静默跳过；没选色/编辑格从未动过时静默不补，其余按既有 _confirmed 清单落地。</summary>
        private void ApplyToOriginal_Click(object sender, RoutedEventArgs e)
        {
            if (MainWindow == null) return;
            //应用即保存：先静默把当前选中色的编辑格提交为“已确定”，再走落地；软盘键语义不变，只是不再必须先手点。
            AutoSaveBeforeApply();
            //无“已确定”组织：无可应用内容（铺 0 条等于整图不变，不必白记一步 undo）。
            //判据挪到自动保存之后：否则“只编辑过、从没点过软盘”的首次应用会被误报“没有可应用内容”——
            //而那恰恰是本次口径变更要支持的主场景。
            if (_confirmed == null || _confirmed.Count == 0)
            {
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("CoverApplyEmpty"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try { MainWindow.ApplyCoverToCurrentBlock(); }
            catch (Exception ex) { Serilog.Log.Error(ex, (string)Application.Current.FindResource("ExError")); }
        }

        /// <summary>“应用”前的静默自动保存：复用软盘键的提交内核 CommitCurrentToConfirmed，落库动作/红点/锚点掩码与其完全同口径；
        /// 编辑格内容即该色最终落地内容（与手动“先保存再应用”殊途同归）。
        /// 两处静默跳过、不弹提示打断应用流：①未选中颜色（软盘键此处弹“请先选色”，应用流里它等于“没有待保存的编辑”）；
        /// ②currentBlock 为 null（编辑格从未初始化，无提交对象）。
        /// 空白编辑格不跳过：仍走 CommitCurrentToConfirmed 的“空白提交=取消该色编辑”既有语义（与手动点软盘一致，
        /// 口径由用户在 2026-11-11 确认“默认执行保存”时一并认可）。</summary>
        private void AutoSaveBeforeApply()
        {
            if (SelectedCopyColor == null) return;
            if (currentBlock == null) return;
            CommitCurrentToConfirmed();
        }

        /// <summary>丢弃“当前选中颜色的未确认编辑”：
        /// currentBlock 回到该色的 _confirmed 快照(没有则 1×1 空白)，名称框同步，
        /// 并同步刷新副本预览(绕开 RequestCopyPreviewRefresh 的 120ms 防抖)，
        /// 语义与“切到另一个颜色再切回”时丢弃未确认编辑一致。
        /// 拖拽开始时调用，确保缩略图/粘贴内容不包含未确定内容。</summary>
        public void DiscardUnconfirmedEdit()
        {
            if (SelectedCopyColor == null) return;
            Color color = SelectedCopyColor.Value;
            ResetNameBoxToConfirmed(color);
            SyncFnameFromColor(color);
            if (_confirmed.TryGetValue(color, out var entry) && entry?.Block != null)
                RestoreBlockToGrid(entry.Block);
            else
                InitializeEmptyBitmap();
            //同步刷新副本预览：拖拽 MouseDown 后需要马上拿到“仅含已确定”的新 previewCopyImage 作为缩略图源。
            try { MainWindow?.RefreshPatternCopyPreview(); } catch { }
        }

        //把 block(色矩阵)循环铺到 src 中等于 color 的像素上，写入 buf。block 空或无有效单元则跳过。
        //maskUsable 时命中判定为“像素判色 OR 掩码命中”：掩码记录确定时刻该色的整幅位置，
        //粘贴把覆盖烧进主图、原色像素消失后仍能命中锚点，保证该色可继续编辑；
        //掩码尺寸与当前整幅不一致(新建列/改宽高)则视为作废，退回纯像素判色，避免错位铺贴。
        private void TileBlockOnto(byte[] buf, byte[] src, Color[,] block, Color color, int w, int h, int stride,
                                   BitArray mask = null, int maskW = 0, int maskH = 0)
        {
            if (block == null) return;
            int rows = block.GetLength(0);
            int cols = block.GetLength(1);
            if (rows < 1 || cols < 1) return;
            bool maskUsable = mask != null && maskW == w && maskH == h;
            for (int y = 0; y < h; y++)
            {
                int rowBase = y * stride;
                int maskBase = y * w;
                int cellR = y % rows;
                for (int x = 0; x < w; x++)
                {
                    int i = rowBase + x * 4;                 //Bgra32：0=B,1=G,2=R,3=A
                    //与底图原始像素逐通道比较(含 Alpha)，或命中持久化锚点掩码，任一成立才落笔
                    bool hit = src[i] == color.B && src[i + 1] == color.G && src[i + 2] == color.R && src[i + 3] == color.A;
                    if (!hit && maskUsable) hit = mask[maskBase + x];
                    if (!hit) continue;
                    Color cell = block[cellR, x % cols];
                    if (cell.A == 0) continue;               //透明单元格=保留原底色
                    buf[i] = cell.B;
                    buf[i + 1] = cell.G;
                    buf[i + 2] = cell.R;
                    buf[i + 3] = cell.A;
                }
            }
        }
        #endregion

        private Color[,] DeepCopyColorArray(Color[,] original)
        {
            int rows = original.GetLength(0);
            int cols = original.GetLength(1);
            Color[,] copy = new Color[rows, cols];

            for (int i = 0; i < rows; i++)
            {
                for (int j = 0; j < cols; j++)
                {
                    copy[i, j] = original[i, j];
                }
            }

            return copy;
        }

        private void EditComb_Click(object sender, RoutedEventArgs e)
        {
            //用 CenterOwner 的自定义对话框替代原生 MessageBox：本机 MessageBox.Show(owner) 不按 owner 居中(仍屏幕居中)，而 Window 的 CenterOwner 可靠
            MessageBoxResult messageBoxResult = MessageDialog.Show(
                OwnerWin,   //owner 仍为主窗口（保证层级与随主窗口动），居中基准另由 DialogAnchor 定到组织覆盖页
                (String)Application.Current.FindResource("ConfirmOrganizationModify"),
                (String)Application.Current.FindResource("Prompt"),
                MessageBoxButton.YesNo);

            if (messageBoxResult == MessageBoxResult.Yes)
            {
                if (SelectedCopyColor != null) SyncFnameFromColor(SelectedCopyColor);   //用选中色右侧名称框实时值刷新后备，避免手动改名未同步
                //更新以数据库唯一主键为准：selectPattern.Id 来自库加载(coverage.Id)或新增(pattern.Id)，即 DB 主键。
                //若为 0(如从画布取样的 currentItem、未从库选定的默认项)，该组织在库中无对应记录，不能按 id 更新，提示改用“新增”。
                long editId = selectPattern?.Id ?? 0L;
                if (editId <= 0L)
                {
                    MessageDialog.Show(OwnerWin, DialogAnchor,
                        (String)Application.Current.FindResource("StatusMissingOrgId"),
                        (String)Application.Current.FindResource("Prompt"),
                        MessageBoxButton.OK);
                    return;
                }
                try
                {
                    string patternSize = blockCols + "×" + blockRows;
                    int[] currentContArray = BuildLibraryColorArray(currentBlock);   //透明单元补成选中色号后入库(避免空值入库后被下游当作 0 号色)
                    List<int> currentContList = currentContArray.ToList();
                    //按数据库 id 唯一定位内存中的对应项(取不到说明当前项不属库列表，避免 First 抛异常)
                    DefaultPatternItem defaultPatternItem = defaultPatterns.FirstOrDefault(w => w.Id == editId);
                    if (defaultPatternItem == null)
                    {
                        MessageDialog.Show(OwnerWin, DialogAnchor,
                            (String)Application.Current.FindResource("StatusMissingOrgId"),
                            (String)Application.Current.FindResource("Prompt"),
                            MessageBoxButton.OK);
                        return;
                    }
                    defaultPatternItem.size = patternSize;
                    defaultPatternItem.customName = fname.Text;
                    defaultPatternItem.previewBitmapSource = CreatePreview(patternSize, currentContArray);
                    WriteableBitmap writeableBitmap = ImageProcessing.LoadPatternImage(currentContArray, blockCols, blockRows, MainWindow.standardColors);
                    defaultPatternItem.bitmapSource = writeableBitmap;
                    defaultPatternItem.category = fname.Text;
                    defaultPatternItem.patternContent = currentContList;
                    selectPattern = defaultPatternItem;

                    //DB 更新严格按主键 Id 命中唯一记录
                    int affected = _db.Updateable<PatternDataInfo>().SetColumns(a => new PatternDataInfo()
                    {
                        PatternName = fname.Text,
                        PatternSize = patternSize,
                        PatternInfo = string.Join(",", currentContArray.Select(v => v == EmptyColorIndex ? DbEmptyColorIndex : v)),
                        PatternType = fname.Text
                    }).Where(a => a.Id == editId).ExecuteCommand();
                    _libraryCache = null;   //组织库内容已更新，作废会话缓存，下次打开按最新库重建
                    if (affected <= 0)
                    {
                        MessageDialog.Show(OwnerWin, DialogAnchor,
                            (String)Application.Current.FindResource("StatusMissingOrgId"),
                            (String)Application.Current.FindResource("Prompt"),
                            MessageBoxButton.OK);
                    }
                }
                catch (Exception ex)
                {
                    throw new Exception((String)Application.Current.FindResource("ErrorDataUpdateFailed") + ex.Message);//更新数据失败：
                }
            }
        }
        private void BindingComb_Click(object sender, RoutedEventArgs e)
        {
            SmallSettingWindow settingWindow = new SmallSettingWindow(MainWindow);
            settingWindow.Owner = OwnerWin;   //面板化后以主窗口为基准居中（原为居中于本窗口）
            settingWindow.ShowBindingCombPage();
            settingWindow.ShowDialog();
        }
        private void AddNewComb_Click(object sender, RoutedEventArgs e)
        {
            ////用 CenterOwner 的自定义对话框替代原生 MessageBox（同上）
            //MessageBoxResult messageBoxResult = MessageDialog.Show(
            //    OwnerWin,   //owner=主窗口：对话框居中于主窗口
            //    (String)Application.Current.FindResource("ConfirmOrganizationCreate"),
            //    (String)Application.Current.FindResource("Prompt"),
            //    MessageBoxButton.YesNo);

            //if (messageBoxResult == MessageBoxResult.Yes)
            //{
            if (SelectedCopyColor != null) SyncFnameFromColor(SelectedCopyColor);   //用选中色右侧名称框实时值刷新后备
                                                                                    //弹出名称编辑窗口(InputMessage)：有选中颜色→预填该色右侧名称框内容；无选中→空。
            string initial = SelectedCopyColor != null && _paletteNameByColor.TryGetValue(SelectedCopyColor.Value, out var cur)
                                ? cur.Text : "";
            WarpKnittingCAD.windows.InputMessage inputMessage = new WarpKnittingCAD.windows.InputMessage { Owner = OwnerWin };
            inputMessage.InputText = initial;
            inputMessage.ShowDialog();
            if (inputMessage.DialogResult != true) return;                            //取消/关窗：不新增
            string inputName = inputMessage.Tag?.ToString().Trim();
            if (string.IsNullOrEmpty(inputName))                                      //空名不允许
            {
                //本页所有提示统一走 MessageDialog：原生 MessageBox.Show 在本机连 owner 都不吃（仍屏幕居中）。
                MessageDialog.Show(OwnerWin, DialogAnchor, (string)Application.Current.FindResource("NamePrompt"),
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            //确定：把名称写回内存后备；若当前有选中色，同步回写其右侧名称框，保持红点/保存一致
            fname.Text = inputName;
            if (SelectedCopyColor != null && _paletteNameByColor.TryGetValue(SelectedCopyColor.Value, out var nb))
                nb.Text = inputName;
            //未编辑(透明)单元保留 EmptyColorIndex 哨兵入库，不再补成选中色号：库里“空”就是透明，
            //预览/回读/模板应用等读取端越界一律还原透明，语义无损；色号数组直传 AddPattern，
            //绕开其位图反读——RecordColorToArray 会把透明像素归成 0 号色，透明会在派生那一刻丢掉。
            int[] currentContArray = ConvertBlockToList(currentBlock).ToArray();
            WriteableBitmap writeableBitmap = ImageProcessing.LoadPatternImage(currentContArray, blockCols, blockRows, MainWindow.standardColors);
            string patternSize = blockCols + "×" + blockRows;
            AddPattern(writeableBitmap, patternSize, fname.Text, fname.Text, currentContArray);
            //}
        }

        private void CancelButton1_Click(object sender, RoutedEventArgs e)
        {
            //取消(resetButton)：保持当前 X/Y 尺寸不变，仅把编辑区内容全部清成透明(空白)，丢弃本次未确定的绘制。
            //按要求“只撤销编辑区的内容”：不动副本预览/名称框/红点/已确定组织(_confirmed)，也不弹提示框。
            currentBlock = new Color[blockRows, blockCols];        //尺寸沿用现状，各单元默认(0,0,0,0)透明=清空内容
            initialBlock = DeepCopyColorArray(currentBlock);
            RenderUnitBitmap();                                    //白底+绿网格、无填色→编辑区空白(imageControl.Source 由内部赋值)
            //updateBlockFlag = true;                                //当前=初始(皆空)，无未保存差异
            RequestCopyPreviewRefresh();                           //编辑区擦除即时反映到副本预览(当前编辑色变全透明→其铺贴被撤；仍不动 _confirmed/红点/名称)
        }

        #endregion
        #region 组织覆盖模板保存(入库)与配置文件导入

        //模板名上限=列宽契约(CoverTemplate.TemplateName varchar(255)，MySQL 按字符计)：
        //保存前预校验，免得超长名撑到 Insertable 才由 MySQL 抛 "Data too long"、被兜底 catch 显示成一句天书异常。
        private const int MaxCoverTemplateNameLength = 255;

        /// <summary>
        /// 把“当前这一块”设置过的色号→组织保存为组织覆盖模板写入数据库（t_covertemplate）。
        /// 模板只存色号与组织在组织库的 Id，不复制组织内容；未入库的新组织必须先入库才能存模板——
        /// 用户拒绝入库或入库失败时中止，绝不落一条引用悬空 Id 的模板。
        /// </summary>
        private void ExportCoverConfig_Click(object sender, RoutedEventArgs e)
        {
            if (MainWindow == null) return;
            if (_confirmed == null || _confirmed.Count == 0)
            {
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("CoverConfigEmpty"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
                return;
            }
            //编辑区还有“正在画、没点保存入库”的组织：先拦住（用户裁决），让他点保存把这块确定并入库再存模板。
            //不拦住的话模板会静默少这一块，而成功提示里那句条数不足以让人意识到少了什么。
            if (HasUncommittedCoverEdit())
            {
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("CoverTemplateUncommittedEdit"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            //与文件导出口径一致：没有网格组织的残条目不落模板；有效条目全空等同没内容。
            var usable = _confirmed.Where(kv => kv.Value?.Block != null).ToList();
            if (usable.Count == 0)
            {
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("CoverConfigEmpty"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
                return;
            }
            //无名组织无法按“名称+尺寸”入库与反查(AddPattern 的名称与分类同源)，模板又必须引用库 Id：先命名。
            if (usable.Any(kv => string.IsNullOrEmpty(kv.Value.Name)))
            {
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("CoverTemplateUnnamed"),
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            //库里还没有的组织：提示先保存至组织库(用户裁决：入库后才能保存为模板)，拒绝则整体中止。
            var missing = usable.Where(kv => ResolvePatternId(kv.Value.Name, SizeOf(kv.Value)) == 0).ToList();
            if (missing.Count > 0)
            {
                if (MessageDialog.Show(OwnerWin, DialogAnchor,
                        string.Format((string)Application.Current.FindResource("CoverTemplateAskStore"), missing.Count),
                        (string)Application.Current.FindResource("Prompt"),
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                foreach (var kv in missing)
                    StorePatternEntry(kv.Key, kv.Value);       //AddPattern 自带失败提示(不抛回本方法)
            }

            //逐条反查组织库 Id：任何一条查不到都说明入库没成功，不能拼出引用缺项的模板。
            var entries = new List<CoverTemplateEntry>();
            foreach (var kv in usable)
            {
                long id = ResolvePatternId(kv.Value.Name, SizeOf(kv.Value));
                if (id == 0)
                {
                    MessageDialog.Show(OwnerWin, DialogAnchor,
                        (string)Application.Current.FindResource("CoverTemplateStoreFailed"),
                        (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                entries.Add(new CoverTemplateEntry
                {
                    Color = CoverConfigStore.ToHex(kv.Key),
                    PatternId = id,
                    PatternName = kv.Value.Name
                });
            }

            //模板名：InputMessage 输入(与贾卡包边步骤保存同口径)；重名确认后覆盖旧模板。
            var input = new windows.InputMessage { Owner = OwnerWin };
            input.ShowDialog();
            if (input.DialogResult != true) return;                    //取消/关窗：不动任何数据
            string templateName = input.Tag?.ToString().Trim();
            if (string.IsNullOrWhiteSpace(templateName))
            {
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("NamePrompt"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
                return;
            }
            if (templateName.Length > MaxCoverTemplateNameLength)        //超长名先于写库拦下：列宽 varchar(255) 按字符计，
            {                                                            //不校验就得靠 MySQL "Data too long" 异常兜底，提示不可读
                MessageDialog.Show(OwnerWin,
                    string.Format((string)Application.Current.FindResource("CoverTemplateTooLong"), MaxCoverTemplateNameLength),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
                return;
            }
            var template = new CoverTemplate
            {
                TemplateName = templateName,
                JacIndex = MainWindow.seleJacIndex,
                BlkIndex = MainWindow.currentJacStyleIndex,
                MachineName = MainWindow.machineName ?? "",
                EntriesJson = JsonConvert.SerializeObject(entries)
            };
            try
            {
                var existing = _db.Queryable<CoverTemplate>().First(a => a.TemplateName == templateName);
                if (existing != null)
                {
                    if (MessageDialog.Show(OwnerWin, DialogAnchor,
                            (string)Application.Current.FindResource("TemplateName"),
                            (string)Application.Current.FindResource("ConfirmSave"),
                            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                        return;
                    //覆盖＝旧内容整行换新：在库中查得的实体上逐列覆写，而不是拿新实体配旧 Id 去 Updateable——
                    //DbBase.Ver 开启了更新版本校验，新实体 Ver=0 与库里 Ver>0 不匹配时更新会直接报错；
                    //复用 existing 还顺带保住主键/创建时间，ModifyTime 由 UpdateServerTime 自动刷新。
                    existing.JacIndex = template.JacIndex;
                    existing.BlkIndex = template.BlkIndex;
                    existing.MachineName = template.MachineName;
                    existing.EntriesJson = template.EntriesJson;
                    _db.Updateable(existing).ExecuteCommand();
                }
                else
                {
                    template.InitEntityWithId();
                    _db.Insertable(template).ExecuteCommand();
                }
                RefreshCoverTemplateList();                    //新存/覆盖的模板立刻出现在下拉里
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    string.Format((string)Application.Current.FindResource("CoverTemplateSaved"), entries.Count),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
            }
            catch (Exception ex)
            {
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("CoverTemplateSaveFailed") + " " + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// 编辑区是否还有“正在画、尚未点保存(确定)入库”的组织内容，三种情形：
        /// ①网格非空白且与当前选中色的已确定组织逐单元不一致（新建或改过没提交）；
        /// ②网格非空白但还没有选中色——落笔色固定取主窗口前景色、与左侧选中色是两套语义，
        ///   此时 CommitCurrentToConfirmed 第一行就 return，这块内容永远进不了 _confirmed；
        /// ③网格已清空但该色仍有已确定组织（清空这个动作没提交，模板会把旧内容当有效条目写进去）。
        /// 判据刻意取实际内容比对而非 updateBlockFlag：该字段全仓无一处读取、提交后也不复位，
        /// 用它会在“画完点过保存”的正常路径上误报。切色时 RestoreBlockToGrid 把 currentBlock 深拷成
        /// 该色已确定内容（L840-863 已实读），故此处天然一致、不会误拦。
        /// 提示文案的口径跟着判据走：②成立时光点保存仍不生效（无归属色），所以文案要求先选中颜色再点保存。
        /// </summary>
        private bool HasUncommittedCoverEdit()
        {
            if (currentBlock == null) return false;
            if (IsBlockBlank(currentBlock))
            {
                //空白本身不算“未保存的设定”；只有该色还留着已确定内容时，才谈得上“清空了但没提交”。
                return SelectedCopyColor != null
                    && _confirmed.TryGetValue(SelectedCopyColor.Value, out var kept) && kept?.Block != null;
            }
            if (SelectedCopyColor == null) return true;             //有内容却无归属色：提交不出去
            _confirmed.TryGetValue(SelectedCopyColor.Value, out var saved);
            return saved?.Block == null || !BlockContentEquals(saved.Block, currentBlock);
        }

        /// <summary>两个组织网格是否逐单元一致：先比行列数再按 Color.Equals 全比（Color 为结构体，Equals 即 A/R/G/B 四分量）。</summary>
        private static bool BlockContentEquals(Color[,] a, Color[,] b)
        {
            if (a == null || b == null) return ReferenceEquals(a, b);
            int rows = a.GetLength(0), cols = a.GetLength(1);
            if (b.GetLength(0) != rows || b.GetLength(1) != cols) return false;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    if (!a[r, c].Equals(b[r, c])) return false;
            return true;
        }

        /// <summary>条目的组织尺寸串“列×行”，与 t_patterndatainfo.PatternSize 的存储口径一致。</summary>
        private static string SizeOf(ConfirmedPatternEntry entry) =>
            entry.Block.GetLength(1) + "×" + entry.Block.GetLength(0);

        /// <summary>按“名称+尺寸”反查组织库主键 Id；查不到返回 0（判存在口径与组织入库的既有约定一致）。</summary>
        private long ResolvePatternId(string name, string size)
        {
            var rec = _db.Queryable<PatternDataInfo>().First(a => a.PatternName == name && a.PatternSize == size);
            return rec?.Id ?? 0;
        }

        /// <summary>
        /// 把一个已确定组织写入组织库(导入补库与模板保存前补库共用)。
        /// 透明单元补成“该条目自己的归属色号”，而不是复用 BuildLibraryColorArray：
        /// 它补的是 SelectedCopyColor，这里根本没有选中色，且一批条目各有各的归属色，
        /// 用同一个色去补会把不同底色的组织混成同一种，入库后图案就错了。
        /// AddPattern 内部自带失败提示(不抛回本方法)。
        /// </summary>
        private void StorePatternEntry(Color color, ConfirmedPatternEntry entry)
        {
            int cols = entry.Block.GetLength(1), rows = entry.Block.GetLength(0);
            int[] arr = ConvertBlockToList(entry.Block).ToArray();
            int fill = GetColorKey(color);
            if (fill != EmptyColorIndex)                             //反查不到色号(非标准色)就保留透明，绝不臆造
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i] == EmptyColorIndex) arr[i] = fill;
            var bmp = ImageProcessing.LoadPatternImage(arr, cols, rows, MainWindow.standardColors);
            AddPattern(bmp, cols + "×" + rows, entry.Name, entry.Name);
        }

        /// <summary>
        /// 重建模板下拉数据源：首项“请选择”＋库中全部模板名。
        /// 下拉切换本身不应用模板(确认键才应用)，刷新后固定回“请选择”，
        /// 避免库里模板增删后旧选项序号指到新列表里的同名项。
        /// </summary>
        private void RefreshCoverTemplateList()
        {
            var combo = MainWindow?.patternEditPanel?.CoverTemplateCombo;
            if (combo == null) return;
            combo.Items.Clear();
            combo.Items.Add(new windows.CoverTemplateItem
            {
                Name = (string)Application.Current.FindResource("CoverTemplateDefaultItem"),
                CanDelete = false
            });
            try
            {
                foreach (var t in _db.Queryable<CoverTemplate>().ToList())
                    if (!string.IsNullOrWhiteSpace(t.TemplateName))
                        combo.Items.Add(new windows.CoverTemplateItem { Name = t.TemplateName, CanDelete = true });
            }
            catch (Exception ex)
            {
                //查库失败(表缺失/权限/连不上)必须可见：静默留一个空下拉会被当成“库里没有模板”，
                //而上层构造函数里抛更糟——会被 FabricCoverButton_Click 的 catch 吞成“点了组织覆盖没反应”。
                //这里只降级：下拉保留“请选择”、面板照常打开，用户可继续用编辑区与存模板以外的功能。
                Serilog.Log.Error(ex, (String)Application.Current.FindResource("ExError"));
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("CoverTemplateListFailed"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            combo.SelectedIndex = 0;
        }

        /// <summary>
        /// “应用模板”确认键(importCoverButton 复用)：把下拉框当前选中的模板应用到当前分块——
        /// 遍历模板“色号→组织Id”，色号在当前副本(整幅图)中存在才应用：从组织库取回内容写入
        /// _confirmed 等效“确定”，随后重建调色板红点/名称并重铺副本；副本内没有该色号、或模板
        /// 引用的组织已被出库/数据损坏，一律计入“未使用”跳过（宁可跳过也不铺半张内容）。
        /// 应用是合并语义：只覆写命中色号，不动模板之外的既有确定组织。
        /// 停在“请选择”时点击无任何效果；应用后保留选中项，可反复确认同一模板。
        /// </summary>
        private void ApplyCoverTemplate_Click(object sender, RoutedEventArgs e)
        {
            var combo = MainWindow?.patternEditPanel?.CoverTemplateCombo;
            if (MainWindow == null || combo == null || combo.SelectedIndex <= 0)
                return;                                          //“请选择”/未选：无任何效果
            string templateName = (combo.SelectedItem as windows.CoverTemplateItem)?.Name;
            try                                                  //库连接/整表查询异常兜底：裸奔会直达全局处理(与保存路径同等待遇)
            {
                var template = _db.Queryable<CoverTemplate>().First(a => a.TemplateName == templateName);
                if (template == null)                            //模板已被他端/他会话删除而本地下拉未刷新：如实告知并重建列表，
                {                                                //不能静默按“空模板”走兜底提示——那会误导成“应用成功但没内容”。
                    RefreshCoverTemplateList();
                    MessageDialog.Show(OwnerWin,
                        string.Format((string)Application.Current.FindResource("CoverTemplateMissing"), templateName),
                        (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
                    return;
                }

                var entries = new List<CoverTemplateEntry>();
                if (!string.IsNullOrWhiteSpace(template.EntriesJson))
                {
                    try { entries = JsonConvert.DeserializeObject<List<CoverTemplateEntry>>(template.EntriesJson)
                                       ?? new List<CoverTemplateEntry>(); }
                    catch (JsonException) { }                    //JSON 损坏按空模板处理，全部计入未使用
                }

                //副本可用色：与配置文件导入口径一致，取自整幅图真实像素色，色号对不上即跳过
                var wholeColors = MainWindow.GetWholeImageColors();
                var available = wholeColors == null ? new HashSet<Color>() : new HashSet<Color>(wholeColors);
                var applied = new List<string>();
                var unused = new List<string>();                 //副本内没有的色号：压根没尝试应用
                var failed = new List<string>();                 //副本内有、但应用失败的色号(组织已出库/内容损坏/色号形态坏)
                foreach (var entry in entries)
                {
                    if (entry == null || !CoverConfigStore.TryFromHex(entry.Color, out Color color))
                    {
                        failed.Add(entry?.Color ?? "-");         //色号形态坏：模板自身数据异常，算使用失败而非未使用
                        continue;
                    }
                    int key = GetColorKey(color);
                    string disp = key == EmptyColorIndex ? entry.Color : "#" + key;   //显示口径与调色板按钮一致
                    if (!available.Contains(color)) { unused.Add(disp); continue; }   //副本内无相同色号→跳过
                    var rec = _db.Queryable<PatternDataInfo>().First(a => a.Id == entry.PatternId);
                    if (rec == null)                             //模板引用的组织已出库：色号在副本内、想应用但应用不了，属使用失败。
                    {                                            //不能靠下方 catch 兜底——调试器会在解引用空引用抛"未处理"的第一机会断点处中断；
                        failed.Add(disp);
                        continue;
                    }
                    Color[,] block;
                    try
                    {
                        var sizeParts = rec.PatternSize?.Split('×') ?? Array.Empty<string>();
                        int cols = int.Parse(sizeParts[0]);
                        int rows = int.Parse(sizeParts[1]);
                        var content = Array.ConvertAll(rec.PatternInfo.Split(','), int.Parse);
                        block = GenerateInitialBlock(new List<int>(content), rows, cols);
                    }
                    catch
                    {
                        failed.Add(disp);                        //组织内容行损坏：同样属使用失败而非未使用
                        continue;
                    }
                    //写入即“已确定”（与点确定/导入同构，无掩码退回纯像素判色），随后红点与副本铺贴按新表重建
                    _confirmed[color] = new ConfirmedPatternEntry
                    {
                        Block = block,
                        Name = rec.PatternName ?? "",
                        Mask = null,
                        MaskW = 0,
                        MaskH = 0
                    };
                    applied.Add(disp);
                }
                if (applied.Count > 0)
                {
                    BuildColorPalette();                         //按新分片恢复红点与名称框
                    MainWindow.RefreshPatternCopyPreview();      //重铺所有已确定组织
                }
                //提示语按段拼装：只列非空的段(全部成功时不再出现“未使用色号：”字样)，段间用“；”衔接、句末加“。”；
                //三段全空(空模板/JSON损坏)时兜底显示成功段，避免出现空白提示。
                var sections = new List<string>();
                if (applied.Count > 0)
                    sections.Add(string.Format((string)Application.Current.FindResource("CoverTemplateApplied"), string.Join("、", applied)));
                if (unused.Count > 0)
                    sections.Add(string.Format((string)Application.Current.FindResource("CoverTemplateUnused"), string.Join("、", unused)));
                if (failed.Count > 0)
                    sections.Add(string.Format((string)Application.Current.FindResource("CoverTemplateFailed"), string.Join("、", failed)));
                if (sections.Count == 0)
                    sections.Add(string.Format((string)Application.Current.FindResource("CoverTemplateApplied"), ""));
                //不回退“请选择”：选中项停在已应用的模板上，改选别的模板再点确认即可换绑
                MessageDialog.Show(OwnerWin, string.Join("；", sections) + "。",
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
            }
            catch (Exception ex)
            {
                MessageDialog.Show(OwnerWin,
                    (string)Application.Current.FindResource("CoverTemplateApplyFailed") + " " + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// 删除模板统一流程(下拉列表行内悬停✕触发，经面板 CoverTemplateDeleteRequested 事件进入)：
        /// YesNo 确认后把该模板整行从 t_covertemplate 物理删除(按 TemplateName 命中)，
        /// 只删模板自身、不动其引用的组织库记录；完成后重建下拉列表(复位“请选择”)。
        /// DB 异常兜底弹错，避免“用户以为已删”的半态。
        /// </summary>
        private void DeleteCoverTemplateByName(string templateName)
        {
            if (string.IsNullOrWhiteSpace(templateName)) return;
            try
            {
                if (MessageDialog.Show(OwnerWin,
                        string.Format((string)Application.Current.FindResource("CoverTemplateAskDelete"), templateName),
                        (string)Application.Current.FindResource("Prompt"),
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;                                      //取消/关窗：不删除
                _db.Deleteable<CoverTemplate>().Where(a => a.TemplateName == templateName).ExecuteCommand();
                RefreshCoverTemplateList();                      //重建列表并复位“请选择”
            }
            catch (Exception ex)
            {
                MessageDialog.Show(OwnerWin,
                    (string)Application.Current.FindResource("CoverTemplateDeleteFailed") + " " + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        #endregion

        #region 基础流程
        private WriteableBitmap CreatePreview(string size, int[] patternContent)
        {
            int repeatWidth = int.Parse(size.Split('×')[0]);
            int repeatHeight = int.Parse(size.Split('×')[1]);
            //一维数组化为二维数组,方便扩展显示
            int[,] repeatContent = new int[repeatHeight, repeatWidth];
            //RepeatHeight=row, RepeatWidth=column
            for (int i = 0; i < repeatHeight; i++)
            {
                for (int j = 0; j < repeatWidth; j++)
                {
                    repeatContent[i, j] = patternContent[i * repeatWidth + j];
                    //Console.WriteLine(i * RepeatWidth + j);
                    //Console.WriteLine("RepeatContent[" + i + "," + j +"]=" + RepeatContent[i, j]);
                }
            }

            int listWidth = repeatWidth;
            int listHeight = repeatHeight;

            if (repeatWidth < patternDefaultSize)
            {
                listWidth = patternDefaultSize;
            }
            if (repeatHeight < patternDefaultSize)
            {
                listHeight = patternDefaultSize;
            }

            //根据组织覆盖单元显示设置，扩展一维数组listContent
            int[] listContent = new int[listWidth * listHeight];

            for (int i = 0; i < listHeight; i++)
            {
                for (int j = 0; j < listWidth; j++)
                {
                    listContent[i * listWidth + j] = repeatContent[i % repeatHeight, j % repeatWidth];
                    //Console.WriteLine("listContent[" + i * listWidth + j + "]=" + listContent[i * listWidth + j]);
                }
            }
            return ImageProcessing.LoadPatternImage(listContent, listWidth, listHeight, MainWindow.standardColors);

        }
        //创建预设图
        //会话级缓存：组织库是全局表(无按项目过滤)，仅增/改名/改类型/删除/更新时变动；位图取固定 standardColors
        //生成，跨实例复用安全。PatternWindow 每次打开都重建，命中缓存则跳过“DB查询+逐条位图生成”这段主要耗时。
        //任一改库处(_libraryCache=null)作废缓存，下次打开按最新库重建。
        private static List<DefaultPatternItem> _libraryCache;
        private void CreateImages()
        {
            if (_libraryCache != null)
            {
                //命中缓存：复用已生成条目，仅重建当前实例的筛选下拉项(下拉框是每次新开的实例控件)。
                foreach (var it in _libraryCache)
                {
                    defaultPatterns.Add(it);
                    if (!KindsCombobox.Items.Contains(it.category))
                        KindsCombobox.Items.Add(it.category);
                    if (!SizeComboBox.Items.Contains(it.size))
                        SizeComboBox.Items.Add(it.size);
                }
                return;
            }

            int[] patternContent, listContent;
            int[,] repeatContent;
            int repeatWidth, repeatHeight, listWidth, listHeight;

            //按写入时间排序显示：最新保存的组织排最前；CreateTime 为空的行（历史数据/建列前写入）垫底，
            //同一时间（批量导入等）按雪花 Id 兜底，Id 本身随时间递增，顺序稳定可复现。
            var coverageList = _db.Queryable<PatternDataInfo>()
                .OrderBy(it => it.CreateTime, SqlSugar.OrderByType.Desc)
                .OrderBy(it => it.Id, SqlSugar.OrderByType.Desc)
                .ToList();

            foreach (var coverage in coverageList)
            {
                //逐条校验：库里任一行脉数据（PatternInfo 含空项/长度与声明尺寸不符/PatternSize 不是“宽×高”）都会
                //在 int.Parse、Split('×')[1] 或 patternContent 索引处抛出；而本方法由 PatternWindow 构造函数直调，
                //抛出即整个组织库加载中断——一条坏数据会连带把所有正常组织一起吞掉（与 LoadCoverButton 同源的同款陷阱）。
                if (!TryParsePatternRow(coverage, out patternContent, out repeatWidth, out repeatHeight)) continue;

                //一维数组化为二维数组,方便扩展显示
                repeatContent = new int[repeatHeight, repeatWidth];
                //RepeatHeight=row, RepeatWidth=column
                for (int i = 0; i < repeatHeight; i++)
                {
                    for (int j = 0; j < repeatWidth; j++)
                    {
                        repeatContent[i, j] = patternContent[i * repeatWidth + j];
                        //Console.WriteLine(i * RepeatWidth + j);
                        //Console.WriteLine("RepeatContent[" + i + "," + j +"]=" + RepeatContent[i, j]);
                    }
                }
                listWidth = repeatWidth;
                listHeight = repeatHeight;

                if (repeatWidth < patternDefaultSize)
                {
                    listWidth = patternDefaultSize;
                }
                if (repeatHeight < patternDefaultSize)
                {
                    listHeight = patternDefaultSize;
                }
                //根据组织覆盖单元显示设置，扩展一维数组listContent
                listContent = new int[listWidth * listHeight];

                for (int i = 0; i < listHeight; i++)
                {
                    for (int j = 0; j < listWidth; j++)
                    {
                        listContent[i * listWidth + j] = repeatContent[i % repeatHeight, j % repeatWidth];
                        //Console.WriteLine("listContent[" + i * listWidth + j + "]=" + listContent[i * listWidth + j]);
                    }
                }
                //绘制组织覆盖单元
                defaultPatterns.Add(new DefaultPatternItem()
                {
                    bitmapSource = ImageProcessing.LoadPatternImage(patternContent, repeatWidth, repeatHeight, MainWindow.standardColors),
                    previewBitmapSource = ImageProcessing.LoadPatternImage(listContent, listWidth, listHeight, MainWindow.standardColors),
                    size = coverage.PatternSize.ToString(),
                    category = coverage.PatternType.ToString(),
                    customName = coverage.PatternName.ToString().Equals(string.Empty) ? coverage.PatternType.ToString() : coverage.PatternName.ToString(),
                    Id = coverage.Id,
                    patternContent = new List<int>(patternContent)
                });

                //maxId = (int)reader["id"] > maxId ? (int)reader["id"] : maxId;  
                if (!KindsCombobox.Items.Contains(coverage.PatternType.ToString()))
                    KindsCombobox.Items.Add(coverage.PatternType.ToString());
                if (!SizeComboBox.Items.Contains(coverage.PatternSize.ToString()))
                    SizeComboBox.Items.Add(coverage.PatternSize.ToString());
            }

            //本次为冷启动(或改库后重建)：把刚生成的条目缓存下来，供后续打开复用。
            _libraryCache = defaultPatterns.ToList();
        }

        /// <summary>
        /// 解析一行组织库记录的色号数组与 repeat 尺寸，任何格式异常/长度不符均返回 false（调用方跳过该行）。
        /// 长度必须与声明尺寸完全相等：ColorIntToBitmap 开头就按 width*height != pattern.Length 弹“数据读取错误”，
        /// 不相等的行本来就渲染不出来，与其弹一个模态框打断构造，不如入库加载时就剔掉。
        /// </summary>
        private static bool TryParsePatternRow(PatternDataInfo coverage, out int[] patternContent, out int repeatWidth, out int repeatHeight)
        {
            patternContent = null;
            repeatWidth = 0;
            repeatHeight = 0;
            //尺寸文本在 try 外就取好：写在 try 里时，赋值语句本身抛异常（库里该行 PatternSize 为 null）
            //会让 catch 里的 sizeText 处于“未赋值”状态（编译不过，CS0165），日志反而写不出是哪行坏了。
            string sizeText = coverage.PatternSize?.ToString() ?? "";
            string infoText;
            try
            {
                infoText = coverage.PatternInfo.ToString();
                string[] sizeParts = sizeText.Split('×');
                if (sizeParts.Length < 2) return false;
                repeatWidth = int.Parse(sizeParts[0].Trim());
                repeatHeight = int.Parse(sizeParts[1].Trim());
                patternContent = Array.ConvertAll(infoText.Split(','), int.Parse);
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "组织库条目格式异常，已跳过该行：Id={Id} Size={Size}", coverage.Id, sizeText);
                return false;
            }
            if (repeatWidth <= 0 || repeatHeight <= 0 || patternContent.Length != repeatWidth * repeatHeight)
            {
                Serilog.Log.Warning("组织库条目尺寸与数据长度不符，已跳过该行：Id={Id} Size={Size} 数据个数={Count}",
                    coverage.Id, sizeText, patternContent.Length);
                return false;
            }
            return true;
        }
        //左键单击组织，导入数据到编辑区域，设置为覆盖组织
        private void PatternMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var item = ((Image)e.Source).DataContext as DefaultPatternItem;
            //DataContext 取不到条目（列表项被虚拟化回收后重挂、或库刚被清空而可视树未刷新）时，
            //下面 item.bitmapSource 会 NRE；不选任何组织直接返回，比报错强。
            if (item == null) return;
            DataObject data = new DataObject(DataFormats.Text, item.bitmapSource);
            selectPattern = item;
            InitializeBitmap(selectPattern);
            //本次编辑由"从组织库选图"开始：快照载入时的初始组织，供重置按钮回到"编辑前"状态
            //_editStartedFromLibrary = true;
            _libraryBaselineBlock = initialBlock != null ? DeepCopyColorArray(initialBlock) : null;
            //对接数据到文本框
            fname.Text = item.customName.ToString();
            //若已选中某颜色，则把该组织名称回填到其按钮右侧的名称框
            if (SelectedCopyColor != null && _paletteNameByColor.TryGetValue(SelectedCopyColor.Value, out var nb))
                nb.Text = item.customName.ToString();
            _pendingClearNameOnEdit = true;                    //标记：名字来自库载入，后续编辑区数据一变就清空
            selectPatternItem.bitmapSource = (BitmapSource)data.GetData(DataFormats.Text);
        }

        //确定：仅“确认网格绘制完成并保存到副本 + 按钮标记红点”，绝不写回主窗口原图。
        //真正应用到原图(选区/模态/写 colorDatas)由其它流程负责，这里不触发 PatternCoverState/ProcessEnterKeyAction。
        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            if (MainWindow.jacVarCanvas.Count <= 0)
            {
                //主视口还没有花型，副本无从铺贴：原先静默 return，点了保存像没反应。
                MessageDialog.Show(OwnerWin, DialogAnchor,
                    (string)Application.Current.FindResource("CoverSaveNoPattern"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
                return;
            }
            //① 把当前选中颜色的网格提交为其“已确定”组织并存入 _confirmed(下次点该色可见)
            //② 给对应按钮打 Tag="edited" → 触发 PatternPaletteButtonStyle 红点(按钮变带圆点样式)
            CommitCurrentToConfirmed();
            //③ 立即刷新副本预览(非破坏性铺贴，只写 previewCopyImage，不动 jacVarCanvas/colorDatas)
            RequestCopyPreviewRefresh();
        }
        /// <summary>
        /// 覆盖花型
        /// </summary>

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            MainWindow?.ClosePatternPanel();
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="originalBitmap">预览图</param>
        /// <param name="colorBlockBitmap">原图</param>
        /// <param name="patterns">选中颜色-组织</param>

        #endregion

        #region 筛选过滤
        //筛选种类
        private void KindsCombobox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            FilterPattern();
        }
        //筛选尺寸
        private void SizeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            FilterPattern();
        }
        private void FilterPattern()
        {
            ObservableCollection<DefaultPatternItem> result = defaultPatterns;
            if (KindsCombobox.SelectedIndex != 0)
                result = new ObservableCollection<DefaultPatternItem>(defaultPatterns.Where(w => w.category.Equals(KindsCombobox.SelectedValue)));
            if (SizeComboBox.SelectedIndex != 0)
                result = new ObservableCollection<DefaultPatternItem>(result.Where(w => w.size.Equals(SizeComboBox.SelectedValue)));

            PatternDefault.DataContext = result;//显示两重筛选后的结果 //PatternDefaultName.DataContext =
        }
        #endregion

        #region 增删改数据库
        //重命名组织
        public long defaultId;

        //编辑按钮
        public void RenamePattern(string name, string category)
        {
            DefaultPatternItem defaultPatternItem = defaultPatterns.First(w => w.Id.Equals(defaultId));
            if (name != "")
                defaultPatternItem.customName = name;
            else
                defaultPatternItem.customName = category;
            defaultPatternItem.category = category;
            _db.Updateable<PatternDataInfo>().SetColumns(a => new PatternDataInfo()
            {
                PatternName = name,
                //PatternSize = patternSize,
                PatternInfo = category,
                PatternType = name
            }).Where(a => a.Id == defaultId).ExecuteCommand();
            _libraryCache = null;   //改名/改类别后作废缓存
        }
        private void RenameButtonClick(object sender, RoutedEventArgs e)
        {
            RenameGrid.Visibility = Visibility.Visible;
            defaultId = int.Parse(((Button)sender).Tag.ToString());

            var pattern = _db.Queryable<PatternDataInfo>().First(a => a.Id == defaultId);
            ReNameTextBox.Text = pattern.PatternType;
            ReCategoryTextBox.Text = pattern.PatternInfo;
        }
        private void ReConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            if (ReCategoryTextBox.Text.Equals(string.Empty))
            {
                //MessageBox.Show(Application.Current.TryFindResource("Err_CategoryEmpty") as string);
                //原 2 参简化重载等价于 caption=Prompt + OK，这里展开是为了能带上页面锚点。
                MessageDialog.Show(OwnerWin, DialogAnchor, (String)Application.Current.FindResource("ValidationCategoryRequired"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK);
                return;
            }
            RenamePattern(ReNameTextBox.Text, ReCategoryTextBox.Text);
            RenameGrid.Visibility = Visibility.Hidden;
        }
        private void ReCancelButton_Click(object sender, RoutedEventArgs e)
        {
            RenameGrid.Visibility = Visibility.Hidden;
        }

        //双击更改 删除
        private void TextBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ((TextBox)sender).IsReadOnly = false;
            defaultId = int.Parse(((TextBox)sender).Tag.ToString());
        }
        private void TextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (((TextBox)sender).IsReadOnly == true) return;
            ((TextBox)sender).IsReadOnly = true;
            //if (MessageBox.Show(Application.Current.TryFindResource("Confirm_Rename") as string,
            //       Application.Current.TryFindResource("Prompt") as string,
            //       MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
            if (MessageDialog.Show(OwnerWin, DialogAnchor, (String)Application.Current.FindResource("ConfirmOrganizationRename"),
                (string)Application.Current.FindResource("Prompt"),
                MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
            {
                DefaultPatternItem defaultPatternItem = defaultPatterns.First(w => w.Id.Equals(defaultId));
                defaultPatternItem.customName = ((TextBox)sender).Text;

                _db.Updateable<PatternDataInfo>().SetColumns(a => new PatternDataInfo()
                {
                    PatternType = ((TextBox)sender).Text
                }).Where(a => a.Id == defaultId).ExecuteCommand();
                _libraryCache = null;   //改名后作废缓存
            }
            else
            {
                var defaultPatternItem = defaultPatterns.First(w => w.Id.Equals(defaultId));
                defaultPatternItem.customName = defaultPatterns.First(w => w.Id.Equals(defaultId)).customName;
            }
        }
        private void DeleteButtonClick(object sender, RoutedEventArgs e)
        {
            Image image = (((e.Source as Button).Parent as StackPanel).Parent as Grid).Children[0] as Image;
            defaultId = long.Parse(image.Tag.ToString());
            DeletePattern(defaultId);

            if (selectPattern != null)
            {
                //DelCoverageData(selectPattern);
            }
        }

        private void DeletePattern(long id)
        {
            //if (MessageBox.Show(Application.Current.TryFindResource("Confirm_Delete") as string,
            //       Application.Current.TryFindResource("Prompt") as string,
            //      MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
            if (MessageDialog.Show(OwnerWin, DialogAnchor, (String)Application.Current.FindResource("ConfirmDeleteAction"),
                (string)Application.Current.FindResource("Prompt"),
                MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
            {
                _db.Deleteable<PatternDataInfo>().Where(a => a.Id == id).ExecuteCommand();
                _libraryCache = null;   //删除组织后作废缓存

                var coverRecord = _db.Queryable<MainCoverButton>().First(a => a.CoverId == id);
                if (coverRecord != null)
                {
                    var reCoverNum = coverRecord.CoverButtonNum;
                    var coverName = "Cover" + reCoverNum;

                    //解引用必须晚于判空：原先 coverBtn.Tag = 0 排在 if (coverBtn != null) 之前，
                    //而 FindCoverBtn 旧签名 as Button 对 ToggleButton 恒返回 null，故只要删除的是
                    //"已绑定到快捷按钮"的组织，这一行必然抛 NRE——它下面的关联表删除与 defaultPatterns
                    //移除统统执行不到，而 _db.Deleteable<PatternDataInfo>() 已经跑过，结果是半提交态：
                    //库里组织已删、内存列表还在、快捷按钮仍显示这张已不存在的组织。
                    ToggleButton coverBtn = MainWindow.FindCoverBtn(coverName);
                    if (coverBtn != null)
                    {
                        //Tag 用字符串 "0"：与 XAML 初值 Tag="0" 及 BindingCombPage.SetButton 的
                        //Tag?.ToString() != "0" 判定同口径(IsCoverChecked 走 StartsWith("1") 分支，同样兼容)。
                        coverBtn.Tag = "0";
                        coverBtn.Content = null;
                    }
                    // 删除关联数据
                    _db.Deleteable<MainCoverButton>().Where(a => a.CoverId == id).ExecuteCommand();
                }
                var delItem = defaultPatterns.FirstOrDefault(a => a.Id == defaultId);
                if (delItem != null)
                    defaultPatterns.Remove(delItem);
            }
        }
        //新增组织
        //private void AddPatternButton_Click(object sender, RoutedEventArgs e)
        //{
        //    if (MainWindow.jacVarCanvas.Count <= 0) return;
        //    AddPatternState();
        //    MainWindow.StatusPrompt.Value = "请选择创建组织覆盖的区域，Enter键确认，Esc键取消";
        //}
        //进入选区状态
        public void PatternCoverState()
        {
            // 面板化：无需最小化本身，只需把主窗口/画布带到前台进入选区状态
            MainWindow.Show();
            MainWindow.Activate();
            MainWindow.addPatternStateFlag = true;
            MainWindow.DragCnavasState(true);
            //MainWindow.ClearSelectState(false);
        }
        /// <summary>
        /// 新增组织入库。bitmapSource 供预览与位图派生；patternContentOverride 可选：
        /// 调用方已有“权威色号数组”(含 EmptyColorIndex 透明哨兵)时直传，跳过位图反读——
        /// RecordColorToArray 对透明像素 IndexOf 未命中会归成 0 号色，透明区域将被抹白，
        /// 只有直传才能把“未编辑=透明”原样存进 PatternInfo(下游读取端越界一律还原透明)。
        /// 数组长度与位图不符时仍回退位图反读，防止错位入库。
        /// </summary>
        public void AddPattern(BitmapSource bitmapSource, string size, string name, string category, int[] patternContentOverride = null)
        {
            int repeatWidth, repeatHeight;
            int listWidth, listHeight;
            int[,] repeatContent;
            int[] patternContent = null, listContent;
            try
            {
                WriteableBitmap bitmap = new WriteableBitmap(bitmapSource);
                patternContent = patternContentOverride != null
                                 && patternContentOverride.Length == bitmap.PixelWidth * bitmap.PixelHeight
                    ? patternContentOverride
                    : ImageProcessing.RecordColorToArray(bitmap, MainWindow.standardColors);
                var pattern = new PatternDataInfo()
                {
                    PatternName = name,
                    PatternSize = size,
                    //落库把内存透明哨兵(int.MaxValue，10位)压成紧凑标记(99，2位)，其余色号原样；
                    //读回端按“越界正整数”判透明，无需把 99 再映射回 int.MaxValue。
                    PatternInfo = patternContent.IsNullOrEmpty() ? "" : string.Join(",", patternContent.Select(v => v == EmptyColorIndex ? DbEmptyColorIndex : v)),
                    PatternType = category
                };
                pattern.InitEntityWithId();
                ValidatePatternFieldLengths(pattern);
                _db.Insertable(pattern).ExecuteCommand();
                _libraryCache = null;   //新增组织后作废缓存

                repeatWidth = int.Parse(size.Split('×')[0]);
                repeatHeight = int.Parse(size.Split('×')[1]);
                //一维数组化为二维数组,方便扩展显示
                repeatContent = new int[repeatHeight, repeatWidth];
                //RepeatHeight=row, RepeatWidth=column
                for (int i = 0; i < repeatHeight; i++)
                {
                    for (int j = 0; j < repeatWidth; j++)
                    {
                        repeatContent[i, j] = patternContent[i * repeatWidth + j];
                        //Console.WriteLine(i * RepeatWidth + j);
                        //Console.WriteLine("RepeatContent[" + i + "," + j +"]=" + RepeatContent[i, j]);
                    }
                }
                listWidth = repeatWidth;
                listHeight = repeatHeight;

                if (repeatWidth < patternDefaultSize)
                {
                    listWidth = patternDefaultSize;
                }
                if (repeatHeight < patternDefaultSize)
                {
                    listHeight = patternDefaultSize;
                }

                //根据组织覆盖单元显示设置，扩展一维数组listContent
                listContent = new int[listWidth * listHeight];

                for (int i = 0; i < listHeight; i++)
                {
                    for (int j = 0; j < listWidth; j++)
                    {
                        listContent[i * listWidth + j] = repeatContent[i % repeatHeight, j % repeatWidth];
                        //Console.WriteLine("listContent[" + i * listWidth + j + "]=" + listContent[i * listWidth + j]);
                    }
                }
                var defaultPatternItem = new DefaultPatternItem()
                {
                    bitmapSource = bitmapSource,
                    previewBitmapSource = ImageProcessing.LoadPatternImage(listContent, listWidth, listHeight, MainWindow.standardColors),
                    size = size,
                    category = category,
                    customName = name.Equals(string.Empty) ? category : name,
                    Id = pattern.Id,
                    patternContent = new List<int>(patternContent)
                };
                //与加载端 CreateImages 的 CreateTime 倒序同口径：新组织插到最前，当场就能看到、无需重开面板。
                defaultPatterns.Insert(0, defaultPatternItem);
                //筛选下拉补登新条目的种类/尺寸（与 CreateImages 同源），再走 FilterPattern 刷新显示：
                //未筛选时 DataContext 就是 defaultPatterns 本身（ObservableCollection 自刷新），
                //筛选态下展示的是另建的副本集合，不重新过滤当场新增项不会出现。
                if (!KindsCombobox.Items.Contains(category))
                    KindsCombobox.Items.Add(category);
                if (!SizeComboBox.Items.Contains(size))
                    SizeComboBox.Items.Add(size);
                FilterPattern();
                selectPattern = defaultPatternItem;
            }
            catch (Exception ex)
            {
                //同上：异常提示也落在组织覆盖页上（原先连 owner 都没传，只会屏幕居中）。
                MessageDialog.Show(OwnerWin, DialogAnchor, (String)Application.Current.FindResource("ErrorDataInsertFailed") + $"{ex.Message}",
                          (String)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// 校验 PatternDataInfo 中 varchar(200) 字段是否超限。
        /// 注意：PatternInfo 列为 text(ColumnDataType="text")，长度随网格单元数增长(如 10×10 拼接即超 200)，
        /// 不属于 varchar(200) 限制范围，故不参与本校验，否则大组织会被误判 TooLarge 导致插入失败。
        /// </summary>
        private void ValidatePatternFieldLengths(PatternDataInfo pattern)
        {
            const int MaxLength = 200;

            var fieldChecks = new (string FieldName, string Value)[]
            {
                (nameof(pattern.PatternName), pattern.PatternName),
                (nameof(pattern.PatternSize), pattern.PatternSize),
                (nameof(pattern.PatternType), pattern.PatternType),
            };

            foreach (var (fieldName, value) in fieldChecks)
            {
                if (!string.IsNullOrEmpty(value) && value.Length > MaxLength)
                {
                    throw new InvalidOperationException((String)Application.Current.FindResource("TooLarge"));
                }
            }
        }
        #endregion

        // 面板彻底关闭（点 X 或业务Close）时的清理逻辑，原 Window_Closing；临时隐藏(Hide)不会走到这里
        public void PanelClosing()
        {
            _previewDebounce?.Stop();        //关闭后不再触发副本预览刷新
            _colRowDebounce?.Stop();         //关闭后不再触发防抖后的 col/row resize
            // 退订 PatternEditPanel 上运行时挂接的事件，防止下次打开新建实例后同一控件被重复处理
            if (MainWindow != null && MainWindow.patternEditPanel != null)
            {
                MainWindow.patternEditPanel.GridImage.MouseDown -= ImageControl_MouseDown;
                MainWindow.patternEditPanel.GridImage.MouseRightButtonDown -= ImageControl_MouseRightButtonDown;
                MainWindow.patternEditPanel.GridImage.MouseMove -= ImageControl_MouseMove;
                MainWindow.patternEditPanel.GridImage.MouseUp -= ImageControl_MouseUp;
                MainWindow.patternEditPanel.ColBox.TextChanged -= ColRow_TextChanged;
                MainWindow.patternEditPanel.RowBox.TextChanged -= ColRow_TextChanged;
                //与构造函数对称：容器尺寸变化的重渲染钩子也要退订，否则关面板后拖窗体仍会去驱动已废弃的实例
                MainWindow.patternEditPanel.EditScrollViewer.SizeChanged -= EditScrollViewer_SizeChanged;
                // 与构造函数对称：退订移入 PatternEditPanel 的功能按钮
                MainWindow.patternEditPanel.UpdateButton.Click -= EditComb_Click;
                MainWindow.patternEditPanel.AddFabricButton.Click -= AddNewComb_Click;
                MainWindow.patternEditPanel.BindFabricButton.Click -= BindingComb_Click;
                MainWindow.patternEditPanel.ResetButton.Click -= CancelButton1_Click;
                MainWindow.patternEditPanel.OkButton.Click -= OKButton_Click;
                MainWindow.patternEditPanel.ExportCoverButton.Click -= ExportCoverConfig_Click;
                MainWindow.patternEditPanel.ImportCoverButton.Click -= ApplyCoverTemplate_Click;
                MainWindow.patternEditPanel.ApplyToOriginalButton.Click -= ApplyToOriginal_Click;
                MainWindow.patternEditPanel.CoverTemplateDeleteRequested -= DeleteCoverTemplateByName;
                //MainWindow.patternEditPanel.CancelButton.Click -= CancelButton_Click;
                MainWindow.patternEditPanel.UpShiftButton.Click -= ShiftCurrentBlock_Click;
                MainWindow.patternEditPanel.DownShiftButton.Click -= ShiftCurrentBlock_Click;
                MainWindow.patternEditPanel.LeftShiftButton.Click -= ShiftCurrentBlock_Click;
                MainWindow.patternEditPanel.RightShiftButton.Click -= ShiftCurrentBlock_Click;
            }
            if (MainWindow.previewCanvas.Count > 0)
            {
                foreach (var preview in MainWindow.basicPreviewImages[MainWindow.seleJacIndex])
                {
                    if (preview != null)
                        DrawMethods.ClearToColor((WriteableBitmap)preview, Colors.Transparent);
                }
            }
            if (MainWindow.ColorHiddenCanvas.Count > 0)
            {
                foreach (var preview in MainWindow.basicColorHiddenImages[MainWindow.seleJacIndex])
                {
                    if (preview != null)
                        DrawMethods.ClearToColor((WriteableBitmap)preview, Colors.Transparent);
                }
            }
            //DrawMethods.ClearToColor((WriteableBitmap)MainWindow.allLayers[2].ImageSource, Colors.Transparent);
            selectPattern = null;
            MainWindow.currentItem = null;
            MainWindow.currColorDic.Clear();
            MainWindow.patternWindow = null;
            //MainWindow.DragCnavasState(false);
            MainWindow.addPatternStateFlag = false;
            foreach (ToggleButton btn in MainWindow.QuickCover.Children)
            {
                if (btn is ToggleButton)
                {
                    btn.BorderBrush = Brushes.LightGray;
                }
            }
        }
    }
}

namespace PatternWindow.Model
{
    public class SelectPatternItem : INotifyPropertyChanged     //左侧选中的图像
    {
        private BitmapSource _bitmap;
        public BitmapSource bitmapSource
        {
            get { return _bitmap; }
            set
            {
                _bitmap = value;
                this.NotifyPropertyChanged("bitmapSource");
            }
        }
        public int index { get; set; }
        public BitmapSource bitmapSources
        {
            get;
            set;
        }
        public event PropertyChangedEventHandler PropertyChanged;
        private void NotifyPropertyChanged(string name)
        {
            if (PropertyChanged != null)
                PropertyChanged(this, new PropertyChangedEventArgs(name));
        }
    }
    public class DefaultPatternItem : INotifyPropertyChanged    //右侧预设的图像
    {
        private string _name;
        private string _category;
        private BitmapSource _bitmapSource;
        private BitmapSource _preview;
        // 组织覆盖最小单元图
        public List<int> patternContent;
        public BitmapSource bitmapSource
        {
            get => _bitmapSource;
            set
            {
                if (_bitmapSource != value)
                {
                    _bitmapSource = value;
                    this.NotifyPropertyChanged(nameof(bitmapSource));
                }
            }
        }
        // 组织覆盖预览图
        public BitmapSource previewBitmapSource
        {
            get => _preview;
            set
            {
                if (_preview != value)
                {
                    _preview = value;
                    this.NotifyPropertyChanged(nameof(previewBitmapSource));
                }
            }
        }
        public string size { get; set; }
        public string customName
        {
            get { return _name; }
            set
            {
                _name = value;
                this.NotifyPropertyChanged("customName");
            }
        }
        public string category
        {
            get { return _category; }
            set
            {
                _category = value;
                this.NotifyPropertyChanged("category");
            }
        }
        public long Id { get; set; }
        public event PropertyChangedEventHandler PropertyChanged;
        private void NotifyPropertyChanged(string name)
        {
            if (PropertyChanged != null)
                PropertyChanged(this, new PropertyChangedEventArgs(name));
        }
    }
}