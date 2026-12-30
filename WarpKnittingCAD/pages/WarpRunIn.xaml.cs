using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;  // DataTable
using System.Linq;  // FitRunInColumnWidth 从现有列里找回送经量列用的 FirstOrDefault
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;   // ButtonBase：回车快捷键要识别「焦点在某个按钮上」
using System.Windows.Input;
using WarpKnittingCAD.CombSClass;

namespace WarpKnittingCAD.pages
{
    public partial class WarpRunIn : Page
    {
        private MainWindow MainWindow;
        // 梳栉画布（与 machine.GuideBars 同序）：全项目只本页读它，不对外开放
        private ObservableCollection<CombLayerItem> WarpcombCanvas = new();

        // ============ 算法常量 ============
        // 送经量单位换算系数（与原 VB6 版一致）
        private const double COEFFICIENT_480 = 480.0;
        // 跨床段弯折余量：纱线穿过两床间隙并非纯直线，两端有弯折，按经验放大 10%
        private const double CROSS_BED_ALLOWANCE = 1.1;

        // 送经量串结束符：沿用垫纱数码串的既有约定（见 BasicPatternWinNew 的 Join("/") + "//"），表示这把梳栉的横列序列到此结束。
        // 展开端无需为此改动：按 '/' 拆段时空段本就被跳过。
        private const string RUN_IN_END = "//";

        /// <summary>
        /// 送经量几何参数组：由纵密/针径/机号/开档/比例派生圈柱、圈弧、针距。
        /// internal 暴露给「图案中的颜色」统计窗复用同一算法口径（ComputeCourseRunInRaw）。
        /// </summary>
        internal struct RunInGeom
        {
            public double Density;        // 纵密（做除数，>0）
            public double NeedleDia;      // 织针直径 mm
            public double Gauge;          // 机号（数字部分，>0）
            public double BedDistance;    // 针床间距（开档）：单床恒 0，双床默认 2.5
            public double RateFactor;     // 整体比例因子（100% => 1.0）

            public double LenQuanzhu { get => 10.0 / Density; }                    // 圈柱
            public double LenYuanhu { get => 3.14 * NeedleDia / 2.2; }             // 圈弧（纯针径几何，开档不进圈弧）
            public double NeedleDistance { get => 25.4 / Gauge; }                   // 针距
            public bool IsValid { get => Density > 0 && NeedleDia > 0 && Gauge > 0 && RateFactor > 0; }
        }

        // 本轮计算用的几何参数快照（FillRunInTable 解析校验后写入，逐梳计算只读）：
        // 圈柱/圈弧/针距/开档一律由它派生，不再另存四份页面字段（旧 public 兼容字段全项目无外部引用，已清）。
        private RunInGeom _geom;

        // ============ 机型 ============
        // 页面打开时由 MainWindow.needleBedNum 判定一次，页面存活期内不变。
        // 0（未设置）按单针床降级处理，兼容旧工艺数据。
        private readonly bool _isDoubleBed;

        // 右侧 DataGrid 的数据源（绑定时取 DefaultView，不再另存一份视图属性）
        private DataTable _runInTable = new DataTable();

        // 本轮逐梳算出的送经量串，下标 = combIndex（与 machine.GuideBars 同序）。
        // 贾卡梳不进表格也不计算，但提交文本必须按梳序逐梳留一行，所以另存这份全序数组供写回用。
        private string[] _runInValuesByComb = Array.Empty<string>();

        // 送经量列（自动生成时记下引用，供填完表后按内容配列宽）
        private DataGridColumn _runInColumn;

        // 送经量列宽下限：沿用从前写死的 150px；上限：串现在动辄上千字符，不封顶会出现几万宽的滚动区、拖不到边。
        private const double RunInColMinWidth = 150;
        private const double RunInColMaxWidth = 4000;

        // 上次导出所在目录。必须是静态：本页每次打开都是新实例，记在实例字段上等于每次都退回默认位置。
        private static string s_lastExportDir = "";

        // 打开页面时的输入快照，供"取消"回滚。机号与纵密是只读框（IsEnabled=False）改不动，不必入快照。
        private string _initNeedleDia = "";
        private string _initOpeningDistance = "";
        private string _initScale = "";
        private string _initWarpRunInfo = "";

        // 关掉送经量窗（右上角 X / ESC）视为认可屏幕上已算出的结果，Closing 里会把它提交给 WarpRunInfo；
        // 而「取消」按钮的语义就是作废，所以它先置这个标志、再 Close，让 Closing 的提交早退。
        private bool _discardOnClose = false;
        // 已挂上 Closing 的宿主窗口：Loaded/Unloaded 会成对反复触发（ShowPage 换 Content、关窗 teardown），
        // 靠它保证同一窗口上只挂一个处理器，不会把提交跑两遍。
        private Window _closeHookWindow = null;

        public WarpRunIn(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            WarpcombCanvas = MainWindow.combCanvas;
            InitializeComponent();

            txtMachineNo.Text = mainWindow.machineGauge;
            txtDensity.Text = mainWindow.verDensity.ToString();

            // ★ 机型静态判定：双针床开档距离可编、默认 2.5；单针床禁编、恒 0。
            //   必须在自动计算之前执行，保证初始计算就用对参数。
            _isDoubleBed = (mainWindow.needleBedNum == Global_BTYPE.BTYPE_DNB);
            txtOpening_Distance.IsEnabled = _isDoubleBed;
            txtOpening_Distance.Text = _isDoubleBed ? "2.5" : "0";
            // 同一机型本次会话内点过「计算」，则接着用上次的三项参数（没缓存就保持上面的默认值）。
            RestoreRunInParams(mainWindow);

            // 回车即计算（见 Page_PreviewKeyDown）。不用 Button.IsDefault：本页结果表可编辑，
            // 默认按钮会无差别吃掉回车，用户改完一格值一按回车就被重算冲掉。
            PreviewKeyDown += Page_PreviewKeyDown;

            // 关窗提交要往宿主窗口的 Closing 上挂，而构造期取不到那个窗口（ShowWarpRunInPage 先 new 页面、
            // 后 ShowPage 把页面塞进 Content），所以订阅本身延到 Loaded。
            Loaded += Page_Loaded;
            Unloaded += Page_Unloaded;

            // 初始绑定
            ResultDataGrid.ItemsSource = _runInTable.DefaultView;

            // 表格常驻显示：构造期只刷新显示，不写 MainWindow.WarpRunInfo（提交只由"计算"负责）。
            // 守卫必须：FillRunInTable 的 catch 会弹模态框（MessageDialog），构造期弹窗会卡页面初始化；
            // 且它对参数有要求（纵密做除数、机号要截掉前缀字母再转数字），参数没就绪不抢算。
            if (WarpcombCanvas.Count > 0
                && double.TryParse(txtDensity.Text, out var density) && density > 0
                && txtMachineNo.Text.Length > 1
                && double.TryParse(txtMachineNo.Text.Substring(1), out var gauge) && gauge > 0)
            {
                FillRunInTable();
            }

            // 快照在自动计算之后、离开构造函数之前取：三个框就是用户第一眼看到的值，
            // "取消"要退回的正是这个状态（开档距离单床恒"0"，双床是打开时的值）。
            _initNeedleDia = txtNeedleDia.Text;
            _initOpeningDistance = txtOpening_Distance.Text;
            _initScale = txtScale.Text;
            _initWarpRunInfo = MainWindow.WarpRunInfo;
        }

        /// <summary>
        /// 接上同一机型上次「计算」提交的三项参数（会话级，关程序即忘，既不写机型库也不写工程文件）。
        /// 归属机型名与当前 machineName 不一致（换机型 / 新建工程）时整体不接，保持默认值。
        /// 单针床开档恒 0 且禁编，所以只有双床才接开档距离。
        /// </summary>
        private void RestoreRunInParams(MainWindow mainWindow)
        {
            if (mainWindow.runInParamOwner != (mainWindow.machineName ?? "")) return;

            if (!string.IsNullOrEmpty(mainWindow.runInNeedleDia))
                txtNeedleDia.Text = mainWindow.runInNeedleDia;
            if (_isDoubleBed && !string.IsNullOrEmpty(mainWindow.runInOpeningDistance))
                txtOpening_Distance.Text = mainWindow.runInOpeningDistance;
            if (!string.IsNullOrEmpty(mainWindow.runInScale))
                txtScale.Text = mainWindow.runInScale;
        }

        /// <summary>
        /// 三项参数与 WarpRunInfo 同批提交，供下次打开本页沿用（开档距离不再一重开页面就退回 2.5）。
        /// 只有「计算」会走到这里，即这组参数是用户看到过结果并认可过的。
        /// </summary>
        private void CommitRunInParams()
        {
            MainWindow.runInParamOwner = MainWindow.machineName ?? "";
            MainWindow.runInNeedleDia = txtNeedleDia.Text;
            MainWindow.runInOpeningDistance = _isDoubleBed ? txtOpening_Distance.Text : "0";
            MainWindow.runInScale = txtScale.Text;
        }

        /// <summary>
        /// 弹窗宿主窗口。本页常驻 SmallSettingWindow 的 Content 里，Window.GetWindow 取到的就是它；
        /// 取不到（构造期还没进可视树）退回主窗口，保证 MessageDialog 的 CenterOwner 始终有基准。
        /// 全页不用原生 MessageBox.Show：本机(Windows 25H2)上它不按 owner 居中，单参写法还会留下空标题。
        /// </summary>
        private Window HostWindow => Window.GetWindow(this) ?? Application.Current?.MainWindow;

        //计算送经量
        private void FillRunInTable()
        {
            ResultDataGrid.ItemsSource = null;

            int rows = WarpcombCanvas.Count;
            if (rows == 0)
            {
                _runInTable.Clear();
                _runInTable.Columns.Clear();
                _runInValuesByComb = Array.Empty<string>();
                ResultDataGrid.ItemsSource = _runInTable.DefaultView;
                return;
            }

            // ---------- 参数解析与校验（抛异常统一由 catch 弹窗） ----------
            // 纵密与机号取自机型参数、在本页是只读框，提示不能说「请输入」（用户在这里改不了），要指回机型参数；
            // 机号格式错误直接复用新建工程用的 ErrGauge，两处口径统一。
            if (!double.TryParse(txtDensity.Text, out double density) || density <= 0)
                throw new FormatException((string)Application.Current.FindResource("ErrDensityFromMachine"));

            if (!double.TryParse(txtNeedleDia.Text, out double needleDia) || needleDia <= 0)
                throw new FormatException((string)Application.Current.FindResource("PleaseInputNeedleDia"));

            if (txtMachineNo.Text.Length <= 1
                || !double.TryParse(txtMachineNo.Text.Substring(1), out double gauge) || gauge <= 0)
                throw new FormatException((string)Application.Current.FindResource("ErrGauge"));

            // 开档距离（针床间距）：单床恒 0（禁编保证）；双床必须 > 0
            if (!double.TryParse(txtOpening_Distance.Text, out double bedDistance) || bedDistance < 0)
                throw new FormatException((string)Application.Current.FindResource("PleaseInputOpeningDistance"));
            if (_isDoubleBed && bedDistance <= 0)
                throw new FormatException((string)Application.Current.FindResource("PleaseInputOpeningDistance"));

            // 整体比例：留空默认 100（不缩放）；填了必须 >= 1
            if (!TryParseOptional(txtScale.Text, 100.0, 1.0, out double totalRate))
                throw new FormatException((string)Application.Current.FindResource("PleaseInputScale"));
            double rateFactor = totalRate / 100.0;

            // ---------- 基础线圈几何长度 ----------
            // 参数收拢进几何结构：本页与「图案中的颜色」统计窗共用同一算法口径。
            _geom = new RunInGeom { Density = density, NeedleDia = needleDia, Gauge = gauge, BedDistance = bedDistance, RateFactor = 1.0 };
            // 三项基础长度（圈柱由纵密定、圈弧为纯针径几何、针距由机号定）统一从 _geom 派生，不再双存。

            string guideBarCol = (string)Application.Current.TryFindResource("GuideBar");
            string runInCol = (string)Application.Current.TryFindResource("WarpRunIn");

            _runInTable.Clear();
            _runInTable.Columns.Clear();
            _runInTable.Columns.Add(guideBarCol, typeof(string));   // 第一列：梳栉（不可编辑）
            _runInTable.Columns.Add(runInCol, typeof(string));      // 第二列：送经量（可编辑）

            try
            {
                var valuesByComb = new string[rows];
                for (int i = 0; i < rows; i++)
                {
                    string combName = GetGuideBarNameAt(i);   // 用当前机型「梳栉信息」里的真实梳栉名，而非统一 "GB{i+1}"

                    // 未使用梳（Usage=0）：整行不显示（与穿经/垫纱同口径，按梳名判定）；送经量存值记 "0" 与 SyncWarpRunInfoByUsage 一致。
                    // valuesByComb[i] 仍留一行占位（提交按 machine.GuideBars 全序逐梳写），否则下游按行位置对梳序会整体错位。
                    if (MainWindow != null && MainWindow.IsCombHiddenByName(combName))
                    {
                        valuesByComb[i] = "0";
                        continue;
                    }

                    // 贾卡梳不在本页计算、也不进表格：贾卡送经量后续以「图案中的颜色」统计窗为准。
                    // 但提交文本仍按 machine.GuideBars 全序逐梳留一行（值留空），否则下游按行位置对梳序会整体错位。
                    if (IsJacqBarName(combName))
                    {
                        valuesByComb[i] = "";
                        continue;
                    }

                    // 逐梳独立计算：轨数据优先 combCanvas.xCombTrack，为空时回退 LappingdataTable（见 ResolveCombTracks）。
                    // 某把梳确实无横列数据/双床不成对时，只让本行显示 "0"，不抛异常中断整表。
                    string runInStr = ComputeRowRunInString(i, rateFactor);
                    valuesByComb[i] = runInStr;

                    var row = _runInTable.NewRow();
                    row[guideBarCol] = combName;
                    row[runInCol] = runInStr;
                    _runInTable.Rows.Add(row);
                }
                _runInValuesByComb = valuesByComb;

                ResultDataGrid.ItemsSource = _runInTable.DefaultView;

                // 列宽要随内容放宽，否则长串永远被裁在 150px 里、横向滚动条不会触发（见 FitRunInColumnWidth）
                FitRunInColumnWidth();
            }
            catch (Exception ex)
            {
                MessageDialog.Show(HostWindow,
                    (string)Application.Current.FindResource("CalcError") + ex.Message,
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 计算第 combIndex 把梳的送经量显示串。逐梳独立，数据缺失/异常只影响本行，不外溢到整表。
        /// 轨数据源(combIndex 与 machine.GuideBars/LappingdataTable 同序)：优先 combCanvas[combIndex].xCombTrack，
        /// 其为空(载入态尤其含贾卡梳 JB 时常见——xCombTrack 只在垫纱数码窗口确认后才回填)则回退到单表权威 LappingdataTable。
        /// - 两源都取不到横列(cols==0)：无耗纱数据可算 → "0"。
        /// - 双针床该梳横列数不成对(奇数)：床别无法配对 → "0"（不抛异常清空整表）。这条闸门判的是原始横列数——
        ///   双床占位横列只把该列耗纱记 0、并不删列，因此不受占位剔除影响。
        /// - 使用=0(machine.GuideBars[combIndex].Usage)：直接返回 "0"（不再把全 0 横列压缩成 "0*20"；与梳栉信息「使用」列联动）。
        /// 其余各梳按原公式逐横列计算，与地梳同口径。
        /// 注：三条闸门返回的是裸 "0"、不带 // 结束符（它们根本没有横列序列，且与
        /// SyncWarpRunInfoByUsage 给未使能梳写纯 "0" 的口径保持一致）；真正算出来的序列才以 // 收尾。
        /// </summary>
        private string ComputeRowRunInString(int combIndex, double rateFactor)
        {
            var tracks = ResolveCombTracks(combIndex);
            int cols = tracks?.Count ?? 0;

            if (cols == 0 || (_isDoubleBed && cols % 2 != 0))
                return "0";

            // 使用=0：直接显示 "0"，不把全 0 横列压缩成 "0*20" 之类（与「梳栉信息」使用列联动）
            if (!IsGuideBarUsedAt(combIndex))
                return "0";

            int[] rowValues = new int[cols];

            // 「使用=0」的梳已在上面 return "0"，这里不必再判一次使能
            for (int j = 0; j < cols; j++)
            {
                // 逐横列原始耗纱收拢到静态核心（单床 j+1 同床衔接；双床 j+2 同床衔接 + j+1 异床跨床段），
                // 供「图案中的颜色」统计窗按颜色链块复用同一口径。
                double rawValue = ComputeCourseRunInRaw(_geom, tracks, j, _isDoubleBed);

                // 先按比例缩放、再一次四舍五入（比"先取整再缩放"少一层二次舍入误差）
                rowValues[j] = RoundToRunIn(rawValue * rateFactor);
            }

            return CompressRowToString(rowValues);
        }

        /// <summary>
        /// 取第 combIndex 把梳的逐横列垫纱轨数据（combIndex 与 machine.GuideBars / LappingdataTable 同序）。
        /// 优先 combCanvas[i].xCombTrack；其为空(载入态尤其含贾卡梳 JB 时常见——xCombTrack 只在垫纱数码窗口确认后才回填)
        /// 则回退到单表权威 LappingdataTable（与 xCombTrack 同源，见 LappingDataWindow 回填口径）。两源都拿不到返回原值(可能为空)。
        /// </summary>
        private List<(int, int)> ResolveCombTracks(int combIndex)
        {
            var tracks = (combIndex >= 0 && combIndex < WarpcombCanvas.Count) ? WarpcombCanvas[combIndex].xCombTrack : null;
            if (tracks != null && tracks.Count > 0) return tracks;

            var table = MainWindow?.LappingdataTable;
            if (table == null || table.Rows.Count == 0) return tracks;

            // 第 0 列是递增 ID，梳 i 对应 i+1 列（与 GetpathList 口径一致）；越界则无兜底源
            if (combIndex + 1 >= table.Columns.Count) return tracks;

            return MainWindow.GetpathList(table, combIndex);
        }

        /// <summary>
        /// 送经量与「梳栉信息」使用列联动的判定：第 combIndex 把梳是否“使用”(Usage=1)。
        /// 数据源用 machine.GuideBars——它就是「机型参数」窗口 GuideBarDataGrid 绑定、编辑后回写的权威梳栉信息，
        /// 且其行序与 combCanvas / 送经量行(GB{combIndex+1}) 完全一致（均由 machine.GuideBars 依序生成，见 CreateConnectComb），
        /// 因此按索引取最稳，避免用 GuideBarName 匹配（新增梳名恒为 "GB"，按名会把所有梳塌缩到同一行）。
        /// 取不到（machine/GuideBars 为空、越界）时返回 true（按“使用”处理，正常计算），绝不因数据缺失而误置 0。
        /// </summary>
        private bool IsGuideBarUsedAt(int combIndex)
        {
            var bars = MainWindow?.machine?.GuideBars;
            if (bars == null || combIndex < 0 || combIndex >= bars.Count) return true;
            var bar = bars[combIndex];
            return bar == null || bar.Usage != 0;
        }

        /// <summary>
        /// 送经量页某行(combIndex)显示的梳栉名：取当前机型「梳栉信息」(machine.GuideBars)里对应行的真实名称，
        /// 与送经量/使用判定同一行序。名缺失/为空时回退 "GB{combIndex+1}"，保证行始终有可读标签。
        /// </summary>
        private string GetGuideBarNameAt(int combIndex)
        {
            var bars = MainWindow?.machine?.GuideBars;
            string name = (bars != null && combIndex >= 0 && combIndex < bars.Count) ? bars[combIndex]?.GuideBarName : null;
            return string.IsNullOrWhiteSpace(name) ? $"GB{combIndex + 1}" : name;
        }

        /// <summary>
        /// 贾卡梳认定：梳名前缀 JB（大小写不敏感）。送经量页据此跳过计算与表格显示——贾卡送经量后续以
        /// 「图案中的颜色」统计窗为准。不用机型«梳栉信息»的 GuideBarType∈{5,6,7,8,11}：那要机型库如实维护，
        /// 而 JB 前缀是建机/导表就有的既有约定（与 FileRWProcess 按 GB/PB/JB 筛列、ShowData 归一化梳名同一口径）。
        /// </summary>
        private static bool IsJacqBarName(string combName)
        {
            return !string.IsNullOrEmpty(combName)
                && combName.StartsWith("JB", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 单床口径一横列的原始耗纱（含 480 系数，未缩放未取整）。几何量全部取自 RunInGeom，无页面状态。
        /// cur/next 必须是同一张床上的横列（双针床时调用方传 j 与 j+2）。
        /// 内部为原有公式：零偏移边界修正 + 按垫纱偏移量分类的三大组织分支。
        /// </summary>
        private static double ComputeBedCourseRaw((int, int) cur, (int, int) next, RunInGeom g)
        {
            double Len_Quanzhu = g.LenQuanzhu;
            double Len_Yuanhu = g.LenYuanhu;
            double needleDistance = g.NeedleDistance;
            int offset_curNeedle = cur.Item1 - cur.Item2;
            int offset_nextNeedle = next.Item1 - next.Item2;
            int ForeNeedleIn = 0;
            int BackNeedleIn = 0;

            if (offset_curNeedle == 0 || offset_nextNeedle == 0)
            {
                if (offset_curNeedle == 0)
                {
                    ForeNeedleIn = (cur.Item1 >= Math.Max(next.Item1, next.Item2))
                        ? cur.Item1 - 1 : cur.Item1;
                    BackNeedleIn = (next.Item1 < next.Item2)
                        ? next.Item1 : next.Item1 - 1;
                }
                if (offset_nextNeedle == 0)
                {
                    BackNeedleIn = (next.Item1 >= Math.Max(cur.Item1, cur.Item2))
                        ? next.Item1 - 1 : next.Item1;
                    ForeNeedleIn = (cur.Item2 < cur.Item1)
                        ? cur.Item2 : cur.Item2 - 1;
                }
            }
            else
            {
                ForeNeedleIn = (cur.Item2 < cur.Item1) ? cur.Item2 : cur.Item2 - 1;
                BackNeedleIn = (next.Item1 < next.Item2) ? next.Item1 : next.Item1 - 1;
            }

            int offset_needle_true = Math.Abs(ForeNeedleIn - BackNeedleIn);

            double raw;
            switch (Math.Abs(offset_curNeedle))
            {
                case 0:     // 衬纬 / 衬经（双针床未成圈横列如 (1,1) 也落在此处，语义正确）
                    switch (offset_needle_true)
                    {
                        case 0: raw = COEFFICIENT_480 * Len_Quanzhu; break;
                        case 1: raw = COEFFICIENT_480 * (Len_Quanzhu + 0.4 * Len_Quanzhu); break;
                        case 2: raw = COEFFICIENT_480 * ((offset_needle_true - 1) * needleDistance + 0.6 * needleDistance); break;
                        default: raw = COEFFICIENT_480 * ((offset_needle_true - 1) * needleDistance + 0.5 * needleDistance); break;
                    }
                    break;

                case 1:     // 编链 / 成圈
                    switch (offset_needle_true)
                    {
                        case 0: raw = COEFFICIENT_480 * (3 * Len_Quanzhu + Len_Yuanhu); break;
                        default: raw = COEFFICIENT_480 * (2 * Len_Quanzhu + Len_Yuanhu + offset_needle_true * needleDistance); break;
                    }
                    break;

                default:    // 重经组织
                    switch (offset_needle_true)
                    {
                        case 0: raw = COEFFICIENT_480 * (5 * Len_Quanzhu + 2 * Len_Yuanhu + needleDistance); break;
                        default: raw = COEFFICIENT_480 * (4 * Len_Quanzhu + 2 * Len_Yuanhu + (offset_needle_true + 1) * needleDistance); break;
                    }
                    break;
            }

            return raw;
        }

        /// <summary>
        /// 双针床「占位横列（未成圈）」判据：同一张床的 起针==弯纱针（1-1 / 0-0 / 2-2 这类走法）
        /// → 导纱针这一横列没有走位、没有成圈，整列不计耗纱；起针!=弯纱针（1-0 / 1-2 / 0-2）才是真实摆动。
        /// 只看针位，不读机型«梳栉信息»里的梳栉类型/作用针床（真需要区分“这床没织”与“在垫纱”时再接进来）。
        /// 只用于双针床语境，单针床另有口径不走这里。
        /// </summary>
        private static bool IsPlaceholderCourse((int, int) track)
        {
            return track.Item1 == track.Item2;
        }

        /// <summary>
        /// 第 j 横列的原始耗纱（未缩放未取整）：单床走 j+1 同床衔接；双床为 j+2 同床组织衔接 + j+1 异床跨床段。
        /// 双床多一道占位剔除（见 IsPlaceholderCourse）：
        /// 不计的横列返回 0，且前一横列指向它的跨床开档段同样不计；
        /// 这里只置值不删列，所以下游拿到的横列数、床别奇偶、每格横列数全部保持原样
        /// （列数要继续供 FillRunInTable 的成对闸门判定；这些 0 值在出串时作为无效段被 CompressRowToString 剔掉）。
        /// internal 暴露：送经量页逐梳轨与「图案中的颜色」统计窗按颜色链块构造的轨共用此入口。
        /// </summary>
        internal static double ComputeCourseRunInRaw(RunInGeom g, List<(int, int)> tracks, int j, bool isDoubleBed)
        {
            int cols = tracks.Count;
            var curTrack = tracks[j];
            if (isDoubleBed)
            {
                // ⓪ 本横列为占位（该床起针==弯纱针，未成圈）→ 整列记 0。
                //    注意只置值不删列，横列号与列数保持不变（出串时这一格的 0 属无效段，压缩端直接剔除，不再占一个 0*1 段）。
                if (IsPlaceholderCourse(curTrack)) return 0d;

                // ① 组织衔接判定必须用"同床"的下一横列：j+2
                double bedPart = ComputeBedCourseRaw(curTrack, tracks[(j + 2) % cols], g);

                // ② 跨床段：本横列成圈针(Item2) → 下一横列(异床)垫纱起点(Item1)。
                // j+1 即异床下一横列（取轨每 2 行配 1 列：偶列=前床、奇列=后床）。
                // 它若不计耗纱（那边根本没织，导纱针不必过床），这一段开档纱同样不计。
                var otherBedNext = tracks[(j + 1) % cols];
                bool skipCrossBed = IsPlaceholderCourse(otherBedNext);
                double crossPart = 0d;
                if (!skipCrossBed)
                {
                    int phase = Math.Abs(curTrack.Item2 - otherBedNext.Item1);
                    double horizontal = phase * g.NeedleDistance;
                    double crossLen = Math.Sqrt(g.BedDistance * g.BedDistance + horizontal * horizontal)
                                      * CROSS_BED_ALLOWANCE;
                    crossPart = COEFFICIENT_480 * crossLen;
                }

                return bedPart + crossPart;
            }
            // ===== 单针床：j+1 即同床下一横列 =====
            return ComputeBedCourseRaw(curTrack, tracks[(j + 1) % cols], g);
        }

        /// <summary>
        /// 送经量取整：四舍五入（AwayFromZero）。
        /// C# 的 (int) 强转是截断、Math.Round 默认是银行家舍入，都不符合工艺四舍五入要求。
        /// </summary>
        internal static int RoundToRunIn(double value)
        {
            return (int)Math.Round(value, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// 解析可选数值输入：留空返回默认值（不算错误）；填了但非法返回 false。
        /// </summary>
        private static bool TryParseOptional(string text, double defaultValue, double minValue, out double result)
        {
            result = defaultValue;
            if (string.IsNullOrWhiteSpace(text))
                return true;
            if (!double.TryParse(text, out result) || result < minValue)
            {
                result = defaultValue;
                return false;
            }
            return true;
        }

        /// <summary>
        /// 横列数值压缩（单双床共用一套语法，不再分叉）：先剔除值为 0 的无效段，再把相邻相同值并成一段「值*次数」，
        /// 段间用 / 分隔，末尾补 // 作结束符；次数为 1 也照写，保证串里每一段都是同一种读法。
        /// 全列为 0 显示「0//」（与「使用=0」同口径给纯 0），一个有效段都没有时不给空的「//」。
        /// 剔 0 的口径（2026-12-09 改）：值 0 只来自双床占位横列（见 IsPlaceholderCourse，起针==弯纱针），
        /// 那横列导纱针没走位、不成圈，本就不耗纱，是无效数据；单床各分支最小也是 480×圈柱 > 0，正常算不出 0，
        /// 因此不区分床别统一剔除。剔掉它们不只是省字符——更要紧的是双床数组按「前床值,后床值」交替，
        /// 一床不走的横列会把前后同值横列隔成游程 1（1418*1/0*1/1418*1/…），剔除后才会并成 1418*n。
        /// 代价是「次数」由「物理横列跨度」变成「有效送经量横列数」，展开总次数可小于横列总数；
        /// 应用内没有任何消费方把这条串展开回逐横列数组（工艺单/导出都当整段文本用），求和口径不受影响。
        /// </summary>
        private string CompressRowToString(int[] values)
        {
            if (values.Length == 0) return "";

            // 无效段计数：一次遍历确定有没有 0，顺带得出压缩数组的长度（全非 0 时直接复用原数组，不额外分配）
            int nonZeroCount = 0;
            for (int j = 0; j < values.Length; j++)
            {
                if (values[j] != 0) nonZeroCount++;
            }

            // 全列为 0（双床整把梳都在占位横列时会出现）→ 与「使用=0」同口径显示纯 "0"
            if (nonZeroCount == 0) return "0" + RUN_IN_END;

            if (nonZeroCount == values.Length) return CompressConsecutive(values) + RUN_IN_END;

            var valid = new int[nonZeroCount];
            for (int j = 0, w = 0; j < values.Length; j++)
            {
                if (values[j] != 0) valid[w++] = values[j];
            }
            return CompressConsecutive(valid) + RUN_IN_END;
        }

        /// <summary>
        /// 游程压缩：连续相同数值合并为 数值*次数，组之间用 / 分隔；次数为 1 也写出「值*1」，
        /// 让展开端只有一种读法（无需再判「省略次数」）。
        /// </summary>
        private string CompressConsecutive(int[] values)
        {
            StringBuilder sb = new StringBuilder();
            int curValue = values[0];
            int count = 1;

            for (int j = 1; j < values.Length; j++)
            {
                if (values[j] == curValue)
                {
                    count++;
                }
                else
                {
                    sb.Append($"{curValue}*{count}/");
                    curValue = values[j];
                    count = 1;
                }
            }
            sb.Append($"{curValue}*{count}");
            return sb.ToString();
        }

        /// <summary>
        /// 写回 MainWindow.WarpRunInfo 的文本：逐行「梳栉名:送经量」，且必须按 machine.GuideBars 全序逐梳一行。
        /// 下游两个消费方都是按行位置对齐梳序的（SyncWarpRunInfoByUsage 回写「使用=0」、
        /// ProcessData 工艺单取第 i 行填第 i 把梳的送经量列），所以贾卡梳虽不算，也要留一行空值占位。
        /// </summary>
        private string BuildRunInStringFromTable()
        {
            string[] values = _runInValuesByComb;
            if (values == null || values.Length == 0) return "";

            StringBuilder sbInfo = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                // 贾卡梳那行 values[i] 为空 → 出「JB3.1:」，工艺单该格显示空白（未计算），不再是假的 0
                sbInfo.AppendLine($"{GetGuideBarNameAt(i)}:{values[i] ?? ""}");
            }
            return sbInfo.ToString();
        }

        private string BuildExpandedStringFromTable()
        {
            if (_runInTable == null || _runInTable.Rows.Count == 0) return "";

            var sb = new System.Text.StringBuilder();
            foreach (System.Data.DataRow row in _runInTable.Rows)
            {
                sb.Append(row[0].ToString() + ":");
                for (int i = 1; i < _runInTable.Columns.Count; i++)
                {
                    sb.Append("\t" + row[i].ToString());
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_runInTable == null || _runInTable.Rows.Count == 0)
            {
                MessageDialog.Show(HostWindow,
                    (string)Application.Current.FindResource("TableEmpty"),
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                SaveFileDialog dlg = new SaveFileDialog
                {
                    Title = (string)Application.Current.FindResource("ChooseImportLocation"),
                    DefaultExt = ".txt",
                    Filter = "文本文件|*.txt|CSV文件|*.csv"
                };

                // 落回上次导出的目录（原先写死 C:\，每次都要从根目录重找一遍）。
                // 目录可能已被删掉或本就是掉线的网络盘，不存在就不设，交给系统默认位置——
                // 弹框因为一个失效路径抛异常，比退回默认目录更打断操作。
                if (!string.IsNullOrEmpty(s_lastExportDir)
                    && System.IO.Directory.Exists(s_lastExportDir))
                    dlg.InitialDirectory = s_lastExportDir;

                if (dlg.ShowDialog() == true)
                {
                    var content = BuildExpandedStringFromTable(); // 见下方方法定义
                    FileRWProcess.WriteFile(dlg.FileName, content);

                    // 只记成功导出的目录：写盘失败(异常已抛出)时不更新，下次仍去上一个可用位置
                    s_lastExportDir = System.IO.Path.GetDirectoryName(dlg.FileName) ?? "";

                    MessageDialog.Show(HostWindow,
                        (string)Application.Current.FindResource("ExportOK") + dlg.FileName,
                        (string)Application.Current.FindResource("Success"),
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageDialog.Show(HostWindow,
                    (string)Application.Current.FindResource("ExportError") + ex.Message,
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            // 取消 = 作废本次操作：退回打开页面时的参数与送经量文本，然后关窗。
            // 开档距离虽在单床下禁编，但照常回滚无副作用（值恒为"0"）。
            txtNeedleDia.Text = _initNeedleDia;
            txtOpening_Distance.Text = _initOpeningDistance;
            txtScale.Text = _initScale;
            MainWindow.WarpRunInfo = _initWarpRunInfo;
            // 参数缓存一并退回打开页面时的值，否则「取消」只作废了结果，下次打开还带着被作废的参数
            MainWindow.runInParamOwner = MainWindow.machineName ?? "";
            MainWindow.runInNeedleDia = _initNeedleDia;
            MainWindow.runInOpeningDistance = _initOpeningDistance;
            MainWindow.runInScale = _initScale;
            _discardOnClose = true;   // 上面刚把 WarpRunInfo 回滚，Closing 里绝不能再把本次结果提交回去

            ((Window)this.Parent).Close();
        }

        /// <summary>
        /// 把送经量结果的提交时机从“只认「计算」按钮”扩到“关窗即提交”：
        /// 页面打开就自动算过一次，用户看到表格里有数、却没点计算就直接关窗时，
        /// 那份结果以前会随页面实例一起丢弃，工艺单（ProcessData）只读 WarpRunInfo，于是一整列空。
        /// 三条边界：
        /// 1)「取消」不走提交（_discardOnClose）；
        /// 2) 只提交不重算：_runInValuesByComb 是用户正看到的那份，参数框可能已被改过但没点计算，
        ///    现算会得到一版屏幕上根本没出现过的数据；
        /// 3) 不提交三项参数缓存（不调 CommitRunInParams）：结果可以随关窗带走，参数没被「计算」认可过，
        ///    一并提交会让下次打开页面沿用一套从未产生过结果的参数。
        /// 出串路径与「计算」按钮完全同一（BuildRunInStringFromTable），不另开一条。
        /// </summary>
        private void HostWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            DetachCloseHook();
            if (_discardOnClose) return;

            // 空数组必须早退：构造期守卫没过（无梳栉数据、纵密/机号不可解析）或计算抛异常时它就是空的，
            // 拿它出串会把 WarpRunInfo 覆盖成空串——工艺单从“有数”被刷成“整列空白”，比不提交更糟。
            if (_runInValuesByComb == null || _runInValuesByComb.Length == 0) return;

            string runInText = BuildRunInStringFromTable();
            if (string.IsNullOrEmpty(runInText)) return;

            MainWindow.WarpRunInfo = runInText;
        }

        // 宿主窗口只在 Loaded 之后才取得到：本页始终住在 SmallSettingWindow 的 Content 里，
        // 构造期还没进可视树（全页弹窗用的 HostWindow 属性就是为同一件事才写了回退主窗口）。
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            Window host = Window.GetWindow(this);
            if (host == null || ReferenceEquals(host, _closeHookWindow)) return;

            DetachCloseHook();
            host.Closing += HostWindow_Closing;
            _closeHookWindow = host;
        }

        // ShowPage 把 Content 换成别的页时旧页面会走到这里，钩子必须跟着退：
        // 页面实例虽然没人引用了，但它挂在窗口 Closing 上就还能被唤起一次隐式提交。
        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            DetachCloseHook();
        }

        private void DetachCloseHook()
        {
            if (_closeHookWindow == null) return;
            _closeHookWindow.Closing -= HostWindow_Closing;
            _closeHookWindow = null;
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(txtDensity.Text))
            {
                MessageDialog.Show(HostWindow,
                    (string)Application.Current.FindResource("ErrDensityFromMachine"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (string.IsNullOrEmpty(txtNeedleDia.Text))
            {
                MessageDialog.Show(HostWindow,
                    (string)Application.Current.FindResource("PleaseInputNeedleDia"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (string.IsNullOrEmpty(txtMachineNo.Text))
            {
                MessageDialog.Show(HostWindow,
                    (string)Application.Current.FindResource("ErrGauge"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (WarpcombCanvas.Count == 0)
            {
                MessageDialog.Show(HostWindow,
                    (string)Application.Current.FindResource("NoCombInfo"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 双针床：开档距离（针床间距）必填且 > 0
            if (_isDoubleBed)
            {
                if (string.IsNullOrWhiteSpace(txtOpening_Distance.Text)
                    || !double.TryParse(txtOpening_Distance.Text, out double bd) || bd <= 0)
                {
                    MessageDialog.Show(HostWindow,
                        (string)Application.Current.FindResource("PleaseInputOpeningDistance"),
                        (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            // 整体比例：填了就必须 >= 1（留空走默认 100）
            if (!string.IsNullOrWhiteSpace(txtScale.Text)
                && (!double.TryParse(txtScale.Text, out double rate) || rate < 1))
            {
                MessageDialog.Show(HostWindow,
                    (string)Application.Current.FindResource("PleaseInputScale"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                FillRunInTable();                // 计算并刷新 DataTable
                MainWindow.WarpRunInfo = BuildRunInStringFromTable();
                CommitRunInParams();      // 结果与三项参数同批提交，下次打开本页沿用
            }
            catch (Exception ex)
            {
                MessageDialog.Show(HostWindow,
                    (string)Application.Current.FindResource("CalcError") + ex.Message,
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 回车即计算：Enter 等效点击「计算」。挂在页级 PreviewKeyDown 而不是给按钮设 IsDefault，
        /// 是因为本页结果表可编辑，默认按钮会在任何位置抢回车；这里显式让两种情况：
        ///  - 焦点在结果表格内：回车留给 DataGrid 提交/移动单元格编辑，不触发重算（否则手工值被冲掉）；
        ///  - 焦点本身是按钮（取消 / 导出）：回车归那个按钮，不叠加一次计算。
        /// </summary>
        private void Page_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Handled || e.Key != Key.Enter) return;
            if (Keyboard.Modifiers != ModifierKeys.None) return;      // 带 Ctrl/Alt/Shift 的回车留给既有组合键
            if (ResultDataGrid != null && ResultDataGrid.IsKeyboardFocusWithin) return;
            if (Keyboard.FocusedElement is ButtonBase) return;

            OKButton_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }

        // 梳栉列固定窄宽
        private void ResultDataGrid_AutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
        {
            if (e.PropertyName == (string)Application.Current.FindResource("GuideBar"))
            {
                e.Column.Width = new DataGridLength(60, DataGridLengthUnitType.Pixel);
            }
            else if (e.PropertyName == (string)Application.Current.FindResource("WarpRunIn"))
            {
                // 根宽先给下限，真正的列宽由 FitRunInColumnWidth 按表内最长串放宽（在列全部生成后的回调里做）；
                // 一旦总宽超出面板可视区，CompactDataGrid 样式里的 HorizontalScrollBarVisibility=Auto 就会打出水平滚动条。
                e.Column.Width = new DataGridLength(RunInColMinWidth, DataGridLengthUnitType.Pixel);
                e.Column.MinWidth = RunInColMinWidth;
                e.Column.MaxWidth = RunInColMaxWidth;
                _runInColumn = e.Column;
            }
        }

        /// <summary>
        /// 列全部生成后的收尾：冻结梳栉列 + 按内容配送经量列宽。
        /// 两件事都不能放到 AutoGeneratingColumn 里：那时 Columns 还是空的，
        /// FrozenColumnCount 会被强制回 0，列宽也会被后面生成的列盖掉。
        /// </summary>
        private void ResultDataGrid_AutoGeneratedColumns(object sender, EventArgs e)
        {
            // 冻结梳栉列（恒为第 0 列）：不然一拖水平滚动条去看长串，就分不清当前行是哪把梳了
            if (ResultDataGrid.Columns.Count > 0)
                ResultDataGrid.FrozenColumnCount = 1;

            FitRunInColumnWidth();
        }

        /// <summary>
        /// 送经量列按内容配宽。右侧面板固定 250px，列宽不超出可视区时 DataGrid 认为「没溢出」，
        /// 长串只会在格子里被裁掉、不会出滚动条，所以必须先把列放宽到真能装下最长那一条。
        /// 只对表里最长的一条量一次宽度：整列 SizeToCells 会让 630 行× 数千字符逐格过一轮布局，
        /// 还会关掉该列虚拟化，为一个滚动条不值得。
        /// 手工改单元格不重算：编辑态重算会把列宽弹回来干扰输入。
        /// </summary>
        private void FitRunInColumnWidth()
        {
            if (_runInColumn == null)
            {
                // 兜底：ItemsSource 未变时列不会重新生成（不再走 AutoGeneratingColumn），直接从现有列里按表头找回；
                // 表头比对也没命中则取最后一列——本表固定两列（梳栉 / 送经量），送经量列恒在末位。
                object runInHeader = Application.Current.TryFindResource("WarpRunIn");
                _runInColumn = ResultDataGrid.Columns.Cast<DataGridColumn>().FirstOrDefault(c => Equals(c.Header, runInHeader))
                    ?? (ResultDataGrid.Columns.Count > 1 ? ResultDataGrid.Columns[ResultDataGrid.Columns.Count - 1] : null);
            }
            if (_runInColumn == null) return;
            if (_runInTable == null || _runInTable.Rows.Count == 0) return;

            string longest = null;
            foreach (DataRow r in _runInTable.Rows)
            {
                string s = r[1] as string;      // 第二列就是送经量列（表结构固定两列，不取列名避开本地化差异）
                if (s != null && (longest == null || s.Length > longest.Length)) longest = s;
            }
            if (string.IsNullOrEmpty(longest)) return;

            // 用与表格同一套字体量一次「单行不换行」的自然宽（TextBlock 不入场，开销相当于一次 FormattedText）
            var probe = new TextBlock
            {
                Text = longest,
                FontFamily = ResultDataGrid.FontFamily,
                FontSize = ResultDataGrid.FontSize,
                FontStyle = ResultDataGrid.FontStyle,
                FontWeight = ResultDataGrid.FontWeight,
                TextWrapping = TextWrapping.NoWrap,
            };
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

            // +12：单元格左右内边距与列边框的余量，免得刚好卡在上限处又被裁掉末尾 //
            double wanted = Math.Ceiling(probe.DesiredSize.Width) + 12;
            double width = Math.Max(RunInColMinWidth, Math.Min(RunInColMaxWidth, wanted));
            _runInColumn.Width = new DataGridLength(width, DataGridLengthUnitType.Pixel);
        }

        // 禁止编辑第一列（梳栉列）
        private void ResultDataGrid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
        {
            // 如果是第一列（索引 0），禁止编辑
            if (e.Column.DisplayIndex == 0)
            {
                e.Cancel = true;
            }
        }
    }
}
