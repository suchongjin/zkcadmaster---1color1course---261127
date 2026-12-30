using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WarpKnittingCAD.pages;    // WarpRunIn.RunInGeom / ComputeCourseRunInRaw：送经量算法单一实现

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// 「图案中的颜色」统计结果的一行（纯展示，无写回语义）
    /// </summary>
    public class PatternColorStatRow
    {
        public Color Color { get; set; }                 // 原始像素色（含 alpha），合并同类行就按它比对
        public int ColorIndex { get; set; }              // 标准色号；-1 表示该色不在 standardColorDic 内
        public bool IsTransparent { get; set; }          // alpha=0 的像素单独成行，不能当成 0 号色
        public string ColorIndexText { get; set; }       // 色号列文本；无号色显示“-”
        public long Cells { get; set; }                  // 格数（意匠图 1 格 = 1 像素）
        public string CellsText { get; set; }
        public string PercentText { get; set; }          // 占比文本（分母为当前条件下的总格数）
        public string ChainBlockText { get; set; }       // 基本链块列：该颜色 H/T 信号叠加链块号后 DowithCombString 返回的横移数据
        public string RepeatHeightRunInText { get; set; }// 花高送经量列：非独立=奇偶合并；独立时=奇(.1)列，口径同 WarpRunIn
        public string TotalRunInText { get; set; }       // 总送经量列：非独立=奇偶合并；独立时=奇(.1)列
        public string RepeatHeightRunInEvenText { get; set; } // 花高送经量(偶)：仅奇偶独立时填充，取 .2 段
        public string TotalRunInEvenText { get; set; }        // 总送经量(偶)：仅奇偶独立时填充，取 .2 段
        public long TotalRunInValue { get; set; }             // 总送经量(奇/合并)的数值，供底栏逐色求和
        public long TotalRunInEvenValue { get; set; }         // 总送经量(偶)的数值，供底栏逐色求和
        public double BarWidth { get; set; }             // 占比条宽（本次统计内最大色 = 满格）
        public Brush BarBrush { get; set; }              // 占比条配色（透明行给灰，否则画不出条）
        public Brush SwatchBackground { get; set; }      // 色块底：透明色走棋盘，其余为实色
    }

    /// <summary>
    /// 参与统计的单个图块。Counts 已由 MainWindow 算成最终格数（含排布重复份数与区域裁剪），
    /// 本窗不再乘 Repeat——Repeat 只用于「图块」那行把尺寸讲清楚。
    /// </summary>
    public class PatternColorStatBlock
    {
        public int BlockIndex;                           // 0..5，对应图块 A..F
        public string Name = "";                         // 展示用块名（大写）
        public int Repeat = 1;                           // 扩展公式里该块出现的总次数
        public int Width, Height;
        public Dictionary<Color, int> Counts = new Dictionary<Color, int>();
    }

    /// <summary>
    /// 一次主图颜色统计的完整结果（由 MainWindow.CollectPatternColorStatistics 产出，窗口只读）。
    /// 图幅四个量随结果一起交出：区域输入框的可用上界、以及“花高=横列”与“行号=意匠行”的换算都靠它们。
    /// </summary>
    public class PatternColorStatResult
    {
        public List<PatternColorStatBlock> Blocks = new List<PatternColorStatBlock>();
        public int PatternWidth;                         // 花宽（格），与列号同量纲
        public int PatternHeight;                        // 花高（横列数）
        public int BmpHeight;                            // 意匠行数（= 位图高）
        public int RowCourse = 2;                        // 1 意匠行 = RowCourse 横列（designRowCourse）
        public int LayoutWidth;                          // 按排布拼接后的总宽（格）
        public int LayoutHeight;                         // 按排布拼接后的总高（意匠行）
    }

    /// <summary>
    /// PatternColorStatWin.xaml 的交互逻辑：上半筛选、下半结果表。
    /// 两层筛选量纲不同——色号范围只过滤已算好的快照（视图层），统计区域改变了“数哪些格子”，
    /// 必须回调 MainWindow 重扫像素；因此仅在区域值真的变了时才重新取数。
    /// </summary>
    public partial class PatternColorStatWin : Window
    {
        private const double BarTrackWidth = 150;        // 占比轨道宽，与 XAML 里那条 #EFEFEF 底槽保持一致
        private const double BarMinWidth = 2;            // 有格数就至少露 2px，避免极小占比看着像 0

        private readonly MainWindow mainWin;
        private PatternColorStatResult stat;
        private List<PatternColorStatRow> snapshotRows = new List<PatternColorStatRow>();

        // 已生效的统计区域（1 基闭区间格号，0＝该向不限）；与输入框当前值不一致时才重扫
        private int appliedColFrom, appliedColTo, appliedRowFrom, appliedRowTo;

        // 已生效的色号范围（视图过滤）
        private bool indexFilterActive;
        private int filterMinIndex, filterMaxIndex;

        // 已生效的贾卡梳过滤（把号下标，恒 >=0）：不同贾卡把走不同的图与垫纱数码，
        // 选哪把就按那把的 basicImages[jac] 重取颜色格数，并据此算链块/送经量三列
        private int jacFilterIndex = 0;
        private bool jacRadioInit;                        // 生成单选钮阶段压制 Checked 触发的重建
        private readonly List<RadioButton> jacRadioButtons = new List<RadioButton>();

        // 色号输入框的默认端点＝整张标准色表的起止号，兼作“没缩窄＝不限”的判据
        private int defaultMinIndex, defaultMaxIndex;
        private bool defaultBoundsReady;                    // 色表是否已装载（没装载就留空而不是填 0）

        // 本次运行内的输入记忆：改过就回填，进程退出即弃（不落盘，避免把上一次会话的窄范围带到新工程上）
        private static string rememberedMinIndex = "";
        private static string rememberedMaxIndex = "";

        // 区域初值是取自主图框选还是全幅默认：只用来在提示里标注来源，每次开窗重新判断
        private bool areaFromSelection;

        public PatternColorStatWin(MainWindow mainWindow, PatternColorStatResult result)
        {
            InitializeComponent();
            this.mainWin = mainWindow;
            this.stat = result ?? new PatternColorStatResult();
            this.Owner = mainWindow;                      // 置于主窗口上一层
            // 传入的 result 按主窗当前把（seleJacIndex）取的数；把筛选默认对齐它，颜色格数与链块/送经量才同源于同一把图
            int initial = (mainWin != null && mainWin.seleJacIndex >= 0) ? mainWin.seleJacIndex : 0;
            // 主图选中把超出实际把数（数据不一致）时钳回第一把；钳在 RebuildRows 之前，避免链块列先按越界把号画后不刷新
            int jacCountForClamp = Math.Min(3, Math.Max(1, mainWin != null ? mainWin.jacBarNum : 1));
            if (initial >= jacCountForClamp)
            {
                initial = 0;
                this.stat = mainWin != null
                    ? mainWin.CollectPatternColorStatistics(0, 0, 0, 0, 0)
                    : new PatternColorStatResult();
            }
            jacFilterIndex = initial;
            RebuildRows();
            InitIndexInputs();
            InitAreaInputs();
            InitJacBarRadios();
            ApplyOddEvenColumns();                        // 奇偶独立时展开/隐藏送经量偶列
            CreateCommand();
            RefreshView();
        }

        /// <summary>
        /// 标题栏只留关闭按钮：本窗是 ShowDialog 打开且 ShowInTaskbar=False，一旦最小化，主窗被禁用、
        /// 任务栏又找不到入口，等于把自己关进去；但颜色行多，拖边缘放大仍然要保留，
        /// 所以不改 ResizeMode（那样会连拖边一起失去），改走 IconHelper 清 Win32 的按钮位。
        /// </summary>
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IconHelper.HideMinMaxButtons(this);         // 必须在这里：构造函数阶段 HWND 还没建
        }

        /// <summary>
        /// 奇偶纵列独立时把送经量拆成奇/偶两组列（偶列默认折叠，这里打开），否则收起偶列、
        /// 奇列恢复“合并”表头；同时按列数调整窗口宽度（4 列比 2 列宽）。窗口生命周期内
        /// oddEvenIndependentFlag 不变，只在构造函数调一次。
        /// </summary>
        private void ApplyOddEvenColumns()
        {
            bool indep = mainWin != null && mainWin.oddEvenIndependentFlag;
            Visibility vis = indep ? Visibility.Visible : Visibility.Collapsed;
            if (RunInEvenCol != null) RunInEvenCol.Visibility = vis;
            if (TotalEvenCol != null) TotalEvenCol.Visibility = vis;
            if (RunInOddCol != null) RunInOddCol.Header = TryFindResource(indep ? "Pcs_ColRunInPerPatternOdd" : "Pcs_ColRunInPerPattern");
            if (TotalOddCol != null) TotalOddCol.Header = TryFindResource(indep ? "Pcs_ColRunInTotalOdd" : "Pcs_ColRunInTotal");
            this.Width = indep ? 1160 : 960;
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

        /// <summary>
        /// 用当前 stat 重建展示快照。颜色→色号 反查表每次重建（standardColorDic 可能被改过），
        /// 逐行线性扫会把开窗时间拖长（同 JacSide 反查表的教训），这里仍是 O(1) 字典查。
        /// </summary>
        private void RebuildRows()
        {
            Dictionary<Color, int> color2Index = new Dictionary<Color, int>();
            if (mainWin != null && mainWin.standardColorDic != null)
            {
                foreach (var pair in mainWin.standardColorDic)
                    color2Index[pair.Value] = pair.Key;
            }
            snapshotRows = MakeRows(color2Index);
            BuildSizeText();
        }

        /// <summary>把各块（已含份数与区域裁剪的）逐色计数合并成行，并按本次总量算占比与条长。</summary>
        private List<PatternColorStatRow> MakeRows(Dictionary<Color, int> color2Index)
        {
            List<PatternColorStatRow> rows = new List<PatternColorStatRow>();
            if (stat == null || stat.Blocks == null) return rows;

            Brush transBrush = TryFindResource("TransBrush") as Brush;    // 透明行色块的棋盘底

            // 颜色→行 字典去重，避免多块同色时逐行 FirstOrDefault 的 O(N²)（色板一大就慢）
            Dictionary<Color, PatternColorStatRow> rowByColor = new Dictionary<Color, PatternColorStatRow>();
            foreach (var block in stat.Blocks)
            {
                foreach (var pair in block.Counts)
                {
                    if (pair.Value <= 0) continue;
                    if (!rowByColor.TryGetValue(pair.Key, out PatternColorStatRow row))
                    {
                        row = new PatternColorStatRow { Color = pair.Key, Cells = 0 };
                        rowByColor[pair.Key] = row;
                        rows.Add(row);
                    }
                    row.Cells += pair.Value;
                }
            }

            long total = rows.Sum(r => r.Cells);
            long max = rows.Count > 0 ? rows.Max(r => r.Cells) : 0;
            foreach (var row in rows)
            {
                row.IsTransparent = row.Color.A == 0;
                row.ColorIndex = !row.IsTransparent && color2Index.TryGetValue(row.Color, out int idx) ? idx : -1;
                row.ColorIndexText = row.ColorIndex >= 0 ? row.ColorIndex.ToString() : "-";
                row.CellsText = row.Cells.ToString("N0");
                double percent = total > 0 ? row.Cells * 100.0 / total : 0;
                row.PercentText = percent.ToString("0.##") + "%";
                row.BarWidth = max > 0 ? Math.Max(BarMinWidth, row.Cells * BarTrackWidth / max) : 0;
                BuildChainAndRunIn(row);
                row.SwatchBackground = row.IsTransparent ? transBrush : new SolidColorBrush(row.Color);
                row.BarBrush = row.IsTransparent ? new SolidColorBrush(Color.FromRgb(0xB0, 0xB0, 0xB0)) : new SolidColorBrush(row.Color);
            }
            return rows;
        }

        /// <summary>
        /// 链块列 + 送经量两列统一出口：三段永远同源——先按 InitGuiTwo 口径收集该色逐梳链块段，
        /// 链块列直接拼接显示；送经量列按 WarpRunIn 静态核心对链块全循环逐横列加和，
        /// 再折算到每 1 意匠行（全循环和 × designRowCourse ÷ 循环横列数），总列 = 折算值乘格数。
        /// 只读展示：任何数据缺失都不允许打断统计窗，缺失一律 "-"。
        /// </summary>
        private void BuildChainAndRunIn(PatternColorStatRow row)
        {
            row.ChainBlockText = "-";
            row.RepeatHeightRunInText = "-";
            row.TotalRunInText = "-";
            row.RepeatHeightRunInEvenText = null;   // 仅奇偶独立时填充；非独立保持空（列已折叠不展示）
            row.TotalRunInEvenText = null;
            row.TotalRunInValue = 0;
            row.TotalRunInEvenValue = 0;
            try
            {
                List<(int jac, string sub, string offStr)> segs = CollectColorChainBlocks(row);
                if (segs.Count == 0) return;

                List<string> disp = new List<string>();
                // 贾卡梳已筛选，只剩选中那把：非独立时直接列垫纱数码；
                // 奇偶独立时不单写 .1/.2，改用完整梳栉名（如 JB1.1 / JB1.2）标记区分
                // CollectColorChainBlocks 已限到 jacFilterIndex，把号同一，前缀取一次就够
                List<string> barNames = JacBarPrefixes();
                string barPrefix = jacFilterIndex < barNames.Count ? barNames[jacFilterIndex] : "JB" + (jacFilterIndex + 1);
                foreach (var s in segs)
                    disp.Add(string.IsNullOrEmpty(s.sub) ? s.offStr : barPrefix + s.sub + "  " + s.offStr);
                row.ChainBlockText = string.Join("   ", disp);

                bool isDoubleBed = mainWin.needleBedNum == Global_BTYPE.BTYPE_DNB;
                // 花高送经量 = cycleSum × bedFactor ÷ cycleCourses。
                // 双床：DowithCombStringCore 将 1*2→1*4 展开，cycleCourses 含占位轨（值=0），× 2 抵消；
                // 单床：链块无占位轨展开，cycleCourses = 有效横列数，× 1。
                int bedFactor = isDoubleBed ? 2 : 1;
                bool indep = mainWin.oddEvenIndependentFlag;

                if (!indep)
                {
                    // 整把梳合并成一个花高送经量
                    if (TryComputeRunInPerRepeatHeight(segs, out long cycleSum, out int cycleCourses) && cycleCourses >= 2)
                    {
                        long perDesignRow = (long)Math.Round(cycleSum * (double)bedFactor / cycleCourses, MidpointRounding.AwayFromZero);
                        row.RepeatHeightRunInText = perDesignRow.ToString();
                        row.TotalRunInValue = perDesignRow * row.Cells;
                        row.TotalRunInText = row.TotalRunInValue.ToString("N0");
#if ENABLE_DEBUG
                        // 取证埋点：链块串→全循环和→折算→总量一条链，和送经量页 [WarpRunIn] 的逐横列值对账
                        Serilog.Log.Information("[PcsRunIn] 色={0} 格数={1} 段={2} 全循环和={3} 循环横列数={4} bedFactor={5} 每意匠行={6} 总量={7}",
                            row.ColorIndex, row.Cells, string.Join(" | ", disp), cycleSum, cycleCourses, bedFactor, perDesignRow, perDesignRow * row.Cells);
#endif
                    }
                }
                else
                {
                    // 奇偶纵列独立：.1(奇) 与 .2(偶) 各按自身链块折算，分列展示（不再取均值）
                    if (TryComputeRunInPerRepeatHeight(segs, out long oddSum, out int oddCourses, s => s != ".2") && oddCourses >= 2)
                    {
                        long oddRow = (long)Math.Round(oddSum * (double)bedFactor / oddCourses, MidpointRounding.AwayFromZero);
                        row.RepeatHeightRunInText = oddRow.ToString();
                        row.TotalRunInValue = oddRow * row.Cells;
                        row.TotalRunInText = row.TotalRunInValue.ToString("N0");
                    }
                    if (TryComputeRunInPerRepeatHeight(segs, out long evenSum, out int evenCourses, s => s == ".2") && evenCourses >= 2)
                    {
                        long evenRow = (long)Math.Round(evenSum * (double)bedFactor / evenCourses, MidpointRounding.AwayFromZero);
                        row.RepeatHeightRunInEvenText = evenRow.ToString();
                        row.TotalRunInEvenValue = evenRow * row.Cells;
                        row.TotalRunInEvenText = row.TotalRunInEvenValue.ToString("N0");
                    }
#if ENABLE_DEBUG
                    Serilog.Log.Information("[PcsRunIn] 奇偶独立 色={0} 格数={1} 段={2} bedFactor={3} 花高奇={4} 花高偶={5} 总奇={6} 总偶={7}",
                        row.ColorIndex, row.Cells, string.Join(" | ", disp), bedFactor,
                        row.RepeatHeightRunInText, row.RepeatHeightRunInEvenText, row.TotalRunInText, row.TotalRunInEvenText);
#endif
                }
#if ENABLE_DEBUG
                // ── 诊断埋点：对比 raw链块 vs DowithCombStringCore输出 解析出的 tracks 及其逐横列值 ──
                var info2 = mainWin?.jacBasicPatternInfo;
                if (info2 != null)
                {
                    string[] jbO2  = { info2.JB11, info2.JB21, info2.JB31 };
                    string[] jbE2  = { info2.JB12, info2.JB22, info2.JB32 };
                    bool isDB = mainWin.needleBedNum == Global_BTYPE.BTYPE_DNB;
                    double gauge2 = 0;
                    string mg2 = mainWin.machineGauge;
                    if (!string.IsNullOrEmpty(mg2) && mg2.Length > 1) double.TryParse(mg2.Substring(1), out gauge2);
                    double nd2 = 0.50;
                    if (!string.IsNullOrEmpty(mainWin.runInNeedleDia) && double.TryParse(mainWin.runInNeedleDia, out double t) && t > 0) nd2 = t;
                    double bd2 = isDB ? 2.5 : 0;
                    if (isDB && !string.IsNullOrEmpty(mainWin.runInOpeningDistance) && double.TryParse(mainWin.runInOpeningDistance, out double tb) && tb > 0) bd2 = tb;
                    WarpRunIn.RunInGeom g2 = new WarpRunIn.RunInGeom
                    {
                        Density = mainWin.verDensity, NeedleDia = nd2, Gauge = gauge2,
                        BedDistance = bd2, RateFactor = 1.0,
                    };
                    int j = jacFilterIndex;
                    string rawOdd  = (j < 3 && jbO2[j]  != null) ? jbO2[j].Trim()  : "";
                    string rawEven = (j < 3 && jbE2[j]  != null) ? jbE2[j].Trim()  : "";
                    Serilog.Log.Information("[PcsDiag] JB{0} rawOdd={1} rawEven={2}", j + 1, rawOdd, rawEven);

                    // 用 raw 链块解析 tracks 并逐横列计算
                    List<(int, int)> rawTracks;
                    if (TryParseChainNeedles(rawOdd, out rawTracks))
                    {
                        long rawSum = 0;
                        List<string> rawCols = new List<string>();
                        for (int k = 0; k < rawTracks.Count; k++)
                        {
                            double r = WarpRunIn.ComputeCourseRunInRaw(g2, rawTracks, k, isDB);
                            int ri = WarpRunIn.RoundToRunIn(r);
                            rawSum += ri;
                            rawCols.Add("k" + k + "(" + rawTracks[k].Item1 + "," + rawTracks[k].Item2 + ")=" + ri);
                        }
                        Serilog.Log.Information("[PcsDiag] JB{0}.1 rawTracks.Count={1} rawSum={2} 逐列[{3}]",
                            j + 1, rawTracks.Count, rawSum, string.Join(" ", rawCols));
                    }
                    if (rawEven != rawOdd && TryParseChainNeedles(rawEven, out rawTracks))
                    {
                        long rawSum = 0;
                        List<string> rawCols = new List<string>();
                        for (int k = 0; k < rawTracks.Count; k++)
                        {
                            double r = WarpRunIn.ComputeCourseRunInRaw(g2, rawTracks, k, isDB);
                            int ri = WarpRunIn.RoundToRunIn(r);
                            rawSum += ri;
                            rawCols.Add("k" + k + "(" + rawTracks[k].Item1 + "," + rawTracks[k].Item2 + ")=" + ri);
                        }
                        Serilog.Log.Information("[PcsDiag] JB{0}.2 rawTracks.Count={1} rawSum={2} 逐列[{3}]",
                            j + 1, rawTracks.Count, rawSum, string.Join(" ", rawCols));
                    }

                    // 对比：DowithCombStringCore 输出的 offStr 解析结果
                    foreach (var seg in segs)
                    {
                        List<(int, int)> modTracks;
                        if (TryParseChainNeedles(seg.offStr, out modTracks))
                        {
                            long modSum = 0;
                            List<string> modCols = new List<string>();
                            for (int k = 0; k < modTracks.Count; k++)
                            {
                                double r = WarpRunIn.ComputeCourseRunInRaw(g2, modTracks, k, isDB);
                                int ri = WarpRunIn.RoundToRunIn(r);
                                modSum += ri;
                                modCols.Add("k" + k + "(" + modTracks[k].Item1 + "," + modTracks[k].Item2 + ")=" + ri);
                            }
                            Serilog.Log.Information("[PcsDiag] JB{0}{1} offStr={2} modTracks.Count={3} modSum={4} 逐列[{5}]",
                                seg.jac + 1, seg.sub, seg.offStr, modTracks.Count, modSum, string.Join(" ", modCols));
                        }
                    }
                }
#endif
            }
            catch { /* 兜底保持三列均 "-" */ }
        }

        /// <summary>
        /// 该颜色在各把贾卡梳上的链块段：口径对齐基本组织页 InitGuiTwo ——
        /// offCode 取 OrgCode 配置表（1=奇纵列 / 0=偶纵列 / 2=全针），combString 取该贾卡梳的 JBn.1/JBn.2 链块号串，
        /// 经 DowithCombStringCore（与旧页 DowithCombString 同一实现）叠加 H/T 信号后得到横移数据。
        /// 奇偶独立（或 JBn.1≠JBn.2）时每把梳出 .1/.2 两段，否则一段（sub=""）。
        /// </summary>
        private List<(int jac, string sub, string offStr)> CollectColorChainBlocks(PatternColorStatRow row)
        {
            List<(int jac, string sub, string offStr)> segs = new List<(int, string, string)>();
            if (mainWin == null || row.ColorIndex < 0) return segs;
            var info = mainWin.jacBasicPatternInfo;
            if (info == null) return segs;

            string[] jbOdd = { info.JB11, info.JB21, info.JB31 };
            string[] jbEven = { info.JB12, info.JB22, info.JB32 };
            int jacCount = Math.Min(3, Math.Max(1, mainWin.jacBarNum));
            for (int j = 0; j < jacCount; j++)
            {
                if (j != jacFilterIndex) continue;                      // 贾卡梳筛选：只算选中的那把梳
                string odd = (jbOdd[j] ?? "").Trim();
                string even = (jbEven[j] ?? "").Trim();
                if (odd.Length == 0 && even.Length == 0) continue;      // 该梳没有链块号数据

                if (odd == even && !mainWin.oddEvenIndependentFlag)      // 全针共用一条链块号（旧页 JBn.1 分支）
                {
                    string offCode = FindOrgCodeOff(row.ColorIndex, j, 2)
                                  ?? FindOrgCodeOff(row.ColorIndex, j, 1)
                                  ?? FindOrgCodeOff(row.ColorIndex, j, 0);
                    if (offCode != null)
                        segs.Add((j, "", BasicPatternWinNew.DowithCombStringCore(mainWin, ApplyHtInverse(offCode, j), odd)));
                }
                else                                                    // 奇偶纵列独立：各配各的 offCode 与链块号
                {
                    string all = FindOrgCodeOff(row.ColorIndex, j, 2);
                    string offOdd = FindOrgCodeOff(row.ColorIndex, j, 1) ?? all;
                    string offEven = FindOrgCodeOff(row.ColorIndex, j, 0) ?? all;
                    if (odd.Length > 0 && offOdd != null)
                        segs.Add((j, ".1", BasicPatternWinNew.DowithCombStringCore(mainWin, ApplyHtInverse(offOdd, j), odd)));
                    if (even.Length > 0 && offEven != null)
                        segs.Add((j, ".2", BasicPatternWinNew.DowithCombStringCore(mainWin, ApplyHtInverse(offEven, j), even)));
                }
            }
            return segs;
        }

        /// <summary>
        /// 一个花高（链块全循环）的送经量：链块串每个 pair 即一个横列的（起针,弯纱针）轨行（与送经量页 JB 轨日志对账证实），
        /// 调 WarpRunIn.ComputeCourseRunInRaw 对循环内全部横列（pair 数：1*2 档 2、2*4 档 4）逐横列取整后加和
        /// ——送经量页本就是逐横列口径，这里等价于把该梳轨换成该色链块轨后整循环求和。
        /// 贾卡梳筛选后只剩选中那一把的段；同梳奇偶两段：提点工艺只认前床 .1（后床段语义不同，本期不累加），否则两段取均值。
        /// cycleCourses 一并交出，供总列按「全循环和 × 2 ÷ 循环横列数」折算到每 2 横列再乘格数。
        /// 参数默认：针径 0.50 / 双床开档 2.5 / 比例 100%（送经量页这三项可改但不落 MainWindow，统计窗取同款默认）。
        /// </summary>
        private bool TryComputeRunInPerRepeatHeight(List<(int jac, string sub, string offStr)> segs, out long cycleSum, out int cycleCourses, Predicate<string> subMatch = null)
        {
            cycleSum = 0;
            cycleCourses = 0;
            bool isDoubleBed = mainWin.needleBedNum == Global_BTYPE.BTYPE_DNB;
            double gauge = 0;
            string mg = mainWin.machineGauge;
            if (!string.IsNullOrEmpty(mg) && mg.Length > 1) double.TryParse(mg.Substring(1), out gauge);

            // 针径：优先读送经量页会话缓存，读不到沿用 0.50
            double needleDia = 0.50;
            if (!string.IsNullOrEmpty(mainWin.runInNeedleDia)
                && double.TryParse(mainWin.runInNeedleDia, out double nd) && nd > 0)
                needleDia = nd;

            // 开档：双床优先读会话缓存，读不到沿用 2.5；单床恒 0
            double bedDist = 0;
            if (isDoubleBed)
            {
                bedDist = 2.5;
                if (!string.IsNullOrEmpty(mainWin.runInOpeningDistance)
                    && double.TryParse(mainWin.runInOpeningDistance, out double bd) && bd > 0)
                    bedDist = bd;
            }

            WarpRunIn.RunInGeom g = new WarpRunIn.RunInGeom
            {
                Density     = mainWin.verDensity,
                NeedleDia   = needleDia,
                Gauge       = gauge,
                BedDistance = bedDist,
                RateFactor  = 1.0,
            };
            if (!g.IsValid) return false;
#if ENABLE_DEBUG
            Serilog.Log.Information("[PcsRunIn] 几何参数：纵密={0} 针径={1} 机号={2} 开档={3} 比例={4} 双床={5}",
                g.Density, g.NeedleDia, g.Gauge, g.BedDistance, g.RateFactor, isDoubleBed);
#endif

            // 按梳归组：贾卡梳筛选后通常只剩选中把；奇偶两段的均值/取舍在梳内处理
            Dictionary<int, List<(string sub, string offStr)>> byJac = new Dictionary<int, List<(string, string)>>();
            foreach (var s in segs)
            {
                if (!byJac.TryGetValue(s.jac, out var lst)) { lst = new List<(string, string)>(); byJac[s.jac] = lst; }
                lst.Add((s.sub, s.offStr));
            }

            bool tiDian = mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM;
            bool any = false;
            foreach (var kv in byJac)
            {
                if (!IsJacBarUsed(kv.Key)) continue;                    // 使用=0 的贾卡梳贡献记 0（同 WarpRunIn 联动判据）

                // 奇偶两段并存时：提点取 .1（前床），否则取两段均值；各段按全循环逐横列加和
                List<int> segSums = new List<int>();
                List<int> segCourses = new List<int>();
                foreach (var seg in kv.Value)
                {
                    if (tiDian && seg.sub == ".2") continue;
                    if (subMatch != null && !subMatch(seg.sub)) continue; // 奇偶拆列：只参与匹配 sub 的段
                    List<(int, int)> tracks;
                    if (!TryParseChainNeedles(seg.offStr, out tracks))
                    {
#if ENABLE_DEBUG
                        Serilog.Log.Information("[PcsRunIn] JB{0}{1} 链块解析失败：{2}", kv.Key + 1, seg.sub, seg.offStr);
#endif
                        continue;
                    }
                    if (isDoubleBed && tracks.Count % 2 != 0) continue; // 横列不成对：床别无法配对
                    int v = 0;
#if ENABLE_DEBUG
                    List<string> courseVals = new List<string>();
#endif
                    for (int k = 0; k < tracks.Count; k++)
                    {
                        double raw = WarpRunIn.ComputeCourseRunInRaw(g, tracks, k, isDoubleBed);
                        int rv = WarpRunIn.RoundToRunIn(raw * g.RateFactor);
                        v += rv;
#if ENABLE_DEBUG
                        courseVals.Add("k" + k + "轨(" + tracks[k].Item1 + "," + tracks[k].Item2 + ")=" + rv);
#endif
                    }
                    segSums.Add(v);
                    segCourses.Add(tracks.Count);
#if ENABLE_DEBUG
                    // 逐横列展开：pair 当横列轨行对不对，看这里和送经量页同梳逐横列值是否一致
                    Serilog.Log.Information("[PcsRunIn] JB{0}{1} 链块={2} 轨数={3} 段和={4} 逐列[{5}]",
                        kv.Key + 1, seg.sub, seg.offStr, tracks.Count, v, string.Join(" ", courseVals));
#endif
                }
                if (segSums.Count == 0) continue;
                cycleSum += segSums.Sum() / segSums.Count;              // 单段即本身；两段取均值
                cycleCourses += segCourses.Sum() / segCourses.Count;
                any = true;
            }
            return any;
        }

        /// <summary>链块串 "a-b/c-d/.../" → 每横列一条垫纱轨行：pair 即同一横列的（起针,弯纱针）（与送经量页 JB 轨日志对账证实，
        /// 不是相邻两横列的针位，不做闭链拼接）；轨数 = pair 数，一段都解析不出返回 false。</summary>
        private static bool TryParseChainNeedles(string chainBlock, out List<(int, int)> tracks)
        {
            tracks = null;
            if (string.IsNullOrEmpty(chainBlock)) return false;
            List<(int, int)> rows = new List<(int, int)>();
            foreach (string raw in chainBlock.TrimEnd('/').Split('/'))
            {
                string s = raw.Trim();
                if (s.Length == 0) continue;
                // "a-b"：a 前导负号时分隔符是第二个 '-'；b 带负号（"0--1"）由 int.TryParse 直接吃下
                int d = s.StartsWith("-") ? s.IndexOf('-', 1) : s.IndexOf('-');
                if (d <= 0) return false;
                int a, b;
                if (!int.TryParse(s.Substring(0, d), out a) || !int.TryParse(s.Substring(d + 1), out b)) return false;
                rows.Add((a, b));
            }
            if (rows.Count < 1) return false;
            tracks = rows;
            return true;
        }

        /// <summary>机型「梳栉信息」里 JB 前缀按出现序去重（与送经量页行序同口径），把号 j ↔ prefixes[j]。</summary>
        private List<string> JacBarPrefixes()
        {
            List<string> prefixes = new List<string>();
            var bars = mainWin?.machine?.GuideBars;
            if (bars == null) return prefixes;
            foreach (var b in bars)
            {
                string n = b?.GuideBarName?.ToUpper();
                if (n == null || !n.StartsWith("JB")) continue;
                string p = n.Replace('-', '.').Split('.')[0];
                if (!prefixes.Contains(p)) prefixes.Add(p);
            }
            return prefixes;
        }

        /// <summary>
        /// 贾卡梳筛选单选钮：按机型贾卡把号（jacBarNum，钳 1..3）动态生成每把梳一个，默认勾中主图当前选中那把。
        /// 不设「全部」档——不同贾卡梳可以走不同的垫纱数码，混在一起求和没有意义，看哪把梳就选哪把。
        /// 梳名与「梳栉信息」JB 前缀出现序对齐（同 IsJacBarUsed），取不到退回 JBn；
        /// 选中某把后，颜色格数/占比与链块/送经量三列都按该把的图重取（不同把图不同）。
        /// </summary>
        private void InitJacBarRadios()
        {
            if (JacBarRadioPanel == null) return;
            jacRadioInit = true;
            int jacCount = Math.Min(3, Math.Max(1, mainWin != null ? mainWin.jacBarNum : 1));
            List<string> prefixes = JacBarPrefixes();
            for (int j = 0; j < jacCount; j++)
                jacRadioButtons.Add(MakeJacRadio(j < prefixes.Count ? prefixes[j] : "JB" + (j + 1), j, j == jacFilterIndex));
            jacRadioInit = false;
        }

        private RadioButton MakeJacRadio(string text, int jacIndex, bool isChecked)
        {
            RadioButton rb = new RadioButton
            {
                Content = text,
                Tag = jacIndex,
                GroupName = "JacFilter",
                IsChecked = isChecked,
                Margin = new Thickness(0, 0, 16, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            rb.Checked += JacRadio_Checked;
            JacBarRadioPanel.Children.Add(rb);
            return rb;
        }

        private void JacRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (jacRadioInit) return;                     // 生成阶段的程序化勾选不重建
            int idx = (int)((RadioButton)sender).Tag;
            if (idx == jacFilterIndex) return;
            jacFilterIndex = idx;
            // 不同把图不同：旧的区域/色号筛对新图无意义，一律作废；先清 applied 再按新把全幅重取，最后用新 stat 回填输入框
            ClearAppliedFilterState();
            ReloadStatForJac();
            RebuildRows();
            PrefillFilterInputsFromCurrentStat();
            RefreshView();
        }

        /// <summary>按当前 jacFilterIndex 与已生效的区域重取颜色格数。图不同所以格数也不同，换把必须重取。</summary>
        private void ReloadStatForJac()
        {
            if (mainWin == null) return;
            stat = mainWin.CollectPatternColorStatistics(appliedColFrom, appliedColTo, appliedRowFrom, appliedRowTo, jacFilterIndex);
        }

        /// <summary>清“已生效”的筛选状态（区域 applied / 色号视图过滤）；不回填输入框，
        /// 回填需先拿到新把的 stat 才能取到真实的 maxCol/maxRow，预留给 PrefillFilterInputsFromCurrentStat。</summary>
        private void ClearAppliedFilterState()
        {
            appliedColFrom = appliedColTo = appliedRowFrom = appliedRowTo = 0;
            indexFilterActive = false;
            filterMinIndex = 0;
            filterMaxIndex = int.MaxValue;
            areaFromSelection = false;
        }

        /// <summary>把区域与色号输入框回填到“全幅 + 色表默认端点”；必须在 stat 已是目标把之后调，
        /// 因为 maxCol/maxRow 读的是当前 stat 的 LayoutWidth / BmpHeight。</summary>
        private void PrefillFilterInputsFromCurrentStat()
        {
            int maxCol = GetMaxColumnCount();
            int maxRow = GetMaxRowCount();
            ColFromTextBox.Text = maxCol > 0 ? "1" : "";
            ColToTextBox.Text = maxCol > 0 ? maxCol.ToString() : "";
            RowFromTextBox.Text = maxRow > 0 ? "1" : "";
            RowToTextBox.Text = maxRow > 0 ? maxRow.ToString() : "";
            UpdateAreaLimitText();

            MinIndexTextBox.Text = defaultBoundsReady ? defaultMinIndex.ToString() : "";
            MaxIndexTextBox.Text = defaultBoundsReady ? defaultMaxIndex.ToString() : "";
            rememberedMinIndex = "";
            rememberedMaxIndex = "";
        }

        /// <summary>贾卡把号 → 机型「梳栉信息」是否使用：按 machine.GuideBars 里 JB 前缀出现序对齐把号（与送经量页同序口径），
        /// 取不到按"使用"处理，绝不因数据缺失误置 0。</summary>
        private bool IsJacBarUsed(int jacIndex)
        {
            var bars = mainWin?.machine?.GuideBars;
            if (bars == null) return true;
            List<string> prefixes = JacBarPrefixes();
            if (jacIndex < 0 || jacIndex >= prefixes.Count) return true;
            string want = prefixes[jacIndex] + ".";
            foreach (var b in bars)
            {
                string n = b?.GuideBarName?.ToUpper();
                if (n != null && n.StartsWith(want) && n.EndsWith(".1")) return b.Usage == 0 ? false : true;
            }
            return true;
        }

        /// <summary>只读地查 OrgCode 配置表里该颜色在第 jacIndex 把贾卡、oddNeedle 针位下的 OffCode；
        /// 不走 GetOrgCodeFromColor，避免其“缺配置即建默认条目入 _configList”的写副作用。</summary>
        private string FindOrgCodeOff(int colorIndex, int jacIndex, int oddNeedle)
        {
            var list = mainWin?.jacBasicPatternInfo?.OrgCode;
            if (list == null) return null;
            foreach (var item in list)
            {
                if (item != null && item.ColorIndex == colorIndex && item.JacIndex == jacIndex && item.OddNeedle == oddNeedle)
                    return item.OffCode;
            }
            return null;
        }

        /// <summary>H/T 取反：与旧页 InitGuiTwo 同判据——全局取反开启且本组 JBn.1/JBn.2 任一为左起时，先对调 H/T 再喂链块叠加。</summary>
        private string ApplyHtInverse(string offCode, int jacIndex)
        {
            if (!mainWin.HTinverseFlag || string.IsNullOrEmpty(offCode)) return offCode;
            int i = jacIndex * 2;
            bool inverse = (i < mainWin.HTinverse_list.Count && mainWin.HTinverse_list[i])
                        || (i + 1 < mainWin.HTinverse_list.Count && mainWin.HTinverse_list[i + 1]);
            return inverse ? BasicPatternWinNew.SwapHTLinq(offCode) : offCode;
        }

        /// <summary>
        /// 上半区两行只读说明：图幅给花宽（格）/花高（横列）及其对应的意匠行数，
        /// 图块行给排布总尺寸与命中区域的各块尺寸；区域可用上界同步写进输入框右侧提示。
        /// </summary>
        private void BuildSizeText()
        {
            List<string> parts = new List<string> { string.Format(Loc("Pcs_LayoutSizeFormat"), stat.LayoutWidth, stat.LayoutHeight) };
            foreach (var block in stat.Blocks)
            {
                string text = block.Name + " " + block.Width + "×" + block.Height;
                if (block.Repeat > 1) text += " ×" + block.Repeat;         // 只有一遍时不啰嗦
                parts.Add(text);
            }
            BlockSizeText.Text = string.Join("    ", parts);

            UpdateAreaLimitText();
        }

        /// <summary>
        /// 区域可用上界提示：X 取拼接宽（即花宽格号），Y 取意匠行数。
        /// 初值来自框选时额外标注来源，否则看着四个框都有数，分不清是框选带的还是本来就该这样。
        /// </summary>
        private void UpdateAreaLimitText()
        {
            string text = string.Format(Loc("Pcs_AreaLimitFormat"), GetMaxColumnCount(), GetMaxRowCount());
            if (areaFromSelection) text += "  " + Loc("Pcs_AreaFromSelection");
            AreaLimitText.Text = text;
        }

        private int GetMaxColumnCount()
        {
            return stat.LayoutWidth > 0 ? stat.LayoutWidth : Math.Max(0, stat.PatternWidth);
        }

        /// <summary>行的可用上界：以意匠行为准（花高是横列数，量纲不同，须按 RowCourse 换算后再看）。</summary>
        private int GetMaxRowCount()
        {
            return stat.BmpHeight > 0 ? stat.BmpHeight : Math.Max(0, stat.LayoutHeight);
        }

        /// <summary>
        /// 取整张标准色表的起止色号作为输入框默认值。用 Keys 的 Min/Max 而不是写死 0/255：
        /// 色表按机型/配置装载，端点会变，写死会把默认值变成一个真的窄范围。
        /// 色表为空时返回 false，由调用方留空（而不是填 0 让人以为被卡了范围）。
        /// </summary>
        private bool ReadPaletteBounds(out int minIndex, out int maxIndex)
        {
            minIndex = 0;
            maxIndex = 0;
            if (mainWin == null || mainWin.standardColorDic == null || mainWin.standardColorDic.Count == 0) return false;
            minIndex = mainWin.standardColorDic.Keys.Min();
            maxIndex = mainWin.standardColorDic.Keys.Max();
            return true;
        }

        /// <summary>
        /// 开窗时给两个色号框一个初值：本次运行内用户改过就沿用上次的输入，否则填整张色表的起止号。
        /// 默认端点在 ApplyIndexRange 里等价于“不限”，所以填着数也不会刚开窗就悄悄滤掉无号色。
        /// </summary>
        private void InitIndexInputs()
        {
            defaultBoundsReady = ReadPaletteBounds(out int lo, out int hi);
            defaultMinIndex = lo;
            defaultMaxIndex = hi;
            MinIndexTextBox.Text = rememberedMinIndex.Length > 0 ? rememberedMinIndex : (defaultBoundsReady ? lo.ToString() : "");
            MaxIndexTextBox.Text = rememberedMaxIndex.Length > 0 ? rememberedMaxIndex : (defaultBoundsReady ? hi.ToString() : "");
            ApplyIndexRange();
        }

        /// <summary>把两个色号框的当前值读成过滤条件。等于默认端点的那一端视为未设。</summary>
        private void ApplyIndexRange()
        {
            TryReadValue(MinIndexTextBox.Text, out int lo);
            TryReadValue(MaxIndexTextBox.Text, out int hi);
            indexFilterActive = (lo > 0 && lo != defaultMinIndex) || (hi > 0 && hi != defaultMaxIndex);
            // 下界缺省取 0：无号色的 ColorIndex 是 -1，因此一旦真的设了范围它们就会被排除（底栏另行报数）
            filterMinIndex = lo > 0 ? lo : 0;
            filterMaxIndex = hi > 0 ? hi : int.MaxValue;
        }

        // 记的是输入框原文：下次开窗先回填，再由 ApplyIndexRange 判断它是否仍等于默认端点
        private void RememberIndexInputs()
        {
            rememberedMinIndex = MinIndexTextBox.Text.Trim();
            rememberedMaxIndex = MaxIndexTextBox.Text.Trim();
        }

        /// <summary>
        /// 开窗时给区域四个框一个初值：主图上有矩形框选（进本窗前先问一次 MainWindow）就按框选取，
        /// 没有框选就填全幅默认范围。全幅经 TryReadArea 归零后等价“不限”，因此不会白扫一次像素；
        /// 只有确实缩到局部时才按框选重取一遍数据，让表格和区域里的数字对得上。
        /// </summary>
        private void InitAreaInputs()
        {
            int maxCol = GetMaxColumnCount();
            int maxRow = GetMaxRowCount();
            if (maxCol <= 0 || maxRow <= 0) return;         // 拿不到图幅就不预填，留空即全幅

            int colFrom = 1, colTo = maxCol, rowFrom = 1, rowTo = maxRow;
            areaFromSelection = false;
            if (mainWin != null && mainWin.TryGetSelectRectCells(out int selLeft, out int selRight, out int selTop, out int selBottom))
            {
                // 框选可能越出当前排布（换贾卡或改花宽后的残留），钳回可用范围
                colFrom = Math.Max(1, Math.Min(selLeft, maxCol));
                colTo = Math.Max(1, Math.Min(selRight, maxCol));
                rowFrom = Math.Max(1, Math.Min(selTop, maxRow));
                rowTo = Math.Max(1, Math.Min(selBottom, maxRow));
                if (colFrom <= colTo && rowFrom <= rowTo) areaFromSelection = true;
                else { colFrom = 1; colTo = maxCol; rowFrom = 1; rowTo = maxRow; }     // 钳完没交集就退回全幅
            }

            ColFromTextBox.Text = colFrom.ToString();
            ColToTextBox.Text = colTo.ToString();
            RowFromTextBox.Text = rowFrom.ToString();
            RowToTextBox.Text = rowTo.ToString();

            // 复用 TryReadArea 的钳位与“全幅归零”，避免两处口径各写一遍
            if (!TryReadArea(out colFrom, out colTo, out rowFrom, out rowTo)) return;
            appliedColFrom = colFrom; appliedColTo = colTo; appliedRowFrom = rowFrom; appliedRowTo = rowTo;
            if (colFrom == 0 && colTo == 0 && rowFrom == 0 && rowTo == 0) return;      // 全幅：首帧数据就是它

            stat = mainWin.CollectPatternColorStatistics(colFrom, colTo, rowFrom, rowTo, jacFilterIndex);
            RebuildRows();
        }

        /// <summary>「筛选」/回车：先收色号范围（视图层），再收统计区域（数据层，变了才重扫像素）。</summary>
        private void ApplyFilter()
        {
            TryReadValue(MinIndexTextBox.Text, out int lo);
            TryReadValue(MaxIndexTextBox.Text, out int hi);
            if (lo > 0 && hi > 0 && lo > hi)
            {
                MessageDialog.Show(this, Loc("Pcs_RangeInvalid"));
                return;
            }
            ApplyIndexRange();
            RememberIndexInputs();

            if (!TryReadArea(out int colFrom, out int colTo, out int rowFrom, out int rowTo)) return;

            if (colFrom != appliedColFrom || colTo != appliedColTo || rowFrom != appliedRowFrom || rowTo != appliedRowTo)
            {
                appliedColFrom = colFrom; appliedColTo = colTo; appliedRowFrom = rowFrom; appliedRowTo = rowTo;
                stat = mainWin != null
                    ? mainWin.CollectPatternColorStatistics(colFrom, colTo, rowFrom, rowTo, jacFilterIndex)
                    : new PatternColorStatResult();
                RebuildRows();
            }
            RefreshView();
        }

        /// <summary>
        /// 读四个区域输入框：空/0＝该向不限，起始大于结束拦下不动表。
        /// 超出图幅的部分静默钳掉并回填到输入框——多打几位就把整表清空不如按能算的范围算，
        /// 但钳完的值必须让用户看得见，故回填 + 底栏报出生效区域。
        /// </summary>
        private bool TryReadArea(out int colFrom, out int colTo, out int rowFrom, out int rowTo)
        {
            TryReadValue(ColFromTextBox.Text, out colFrom);
            TryReadValue(ColToTextBox.Text, out colTo);
            TryReadValue(RowFromTextBox.Text, out rowFrom);
            TryReadValue(RowToTextBox.Text, out rowTo);

            if (colFrom > 0 && colTo > 0 && colFrom > colTo || rowFrom > 0 && rowTo > 0 && rowFrom > rowTo)
            {
                MessageDialog.Show(this, Loc("Pcs_AreaInvalid"));
                return false;
            }

            int maxCol = GetMaxColumnCount();
            int maxRow = GetMaxRowCount();
            if (maxCol > 0)
            {
                if (Clamp(ref colFrom, maxCol)) ColFromTextBox.Text = colFrom.ToString();
                if (Clamp(ref colTo, maxCol)) ColToTextBox.Text = colTo.ToString();
            }
            if (maxRow > 0)
            {
                if (Clamp(ref rowFrom, maxRow)) RowFromTextBox.Text = rowFrom.ToString();
                if (Clamp(ref rowTo, maxRow)) RowToTextBox.Text = rowTo.ToString();
            }
            // 钳完正好铺满整幅＝与“不限”完全等价：归零处理，免得白扫一次像素、又在底栏挂一条没有信息量的区域说明
            if (maxCol > 0 && maxRow > 0
                && colFrom <= 1 && (colTo <= 0 || colTo >= maxCol)
                && rowFrom <= 1 && (rowTo <= 0 || rowTo >= maxRow))
            {
                colFrom = colTo = rowFrom = rowTo = 0;
            }
            return true;
        }

        private static bool Clamp(ref int value, int max)
        {
            if (value <= 0 || value <= max) return false;
            value = max;
            return true;
        }

        /// <summary>读一个非负整数格号/色号；空或非法返回 false 且置 0（＝不限）。</summary>
        private static bool TryReadValue(string text, out int value)
        {
            value = 0;
            string trimmed = text == null ? "" : text.Trim();
            if (trimmed.Length == 0) return false;
            if (!int.TryParse(trimmed, out value) || value < 0) value = 0;
            return value > 0;
        }

        /// <summary>出表：色号范围过滤（数据已是区域内的计数）→ 排序 → 合计文案（带生效区域）。</summary>
        private void RefreshView()
        {
            List<PatternColorStatRow> rows = snapshotRows ?? new List<PatternColorStatRow>();
            int excluded = 0;
            if (indexFilterActive)
            {
                List<PatternColorStatRow> kept = new List<PatternColorStatRow>();
                foreach (PatternColorStatRow row in rows)
                {
                    if (row.ColorIndex >= filterMinIndex && row.ColorIndex <= filterMaxIndex) kept.Add(row);
                    else excluded++;
                }
                rows = kept;
            }

            if (SortComboBox != null && SortComboBox.SelectedIndex == 1)
                // 色号升序：非标准色/透明（无号可排）沉到底，不与 0 号色抢首位
                rows = rows.OrderBy(r => r.ColorIndex < 0 ? int.MaxValue : r.ColorIndex).ThenByDescending(r => r.Cells).ToList();
            else
                rows = rows.OrderByDescending(r => r.Cells).ThenBy(r => r.ColorIndex).ToList();

            if (StatDataGridView != null) StatDataGridView.ItemsSource = rows;

            // 当前贾卡梳各显示行总送经量求和（奇/合并 + 偶）；先于空表早退赋值，保证切到无图把时归零不留旧值
            if (TotalRunInSummaryText != null)
            {
                long grandOdd = 0, grandEven = 0;
                foreach (var r in rows) { grandOdd += r.TotalRunInValue; grandEven += r.TotalRunInEvenValue; }
                bool indep = mainWin != null && mainWin.oddEvenIndependentFlag;
                long grand = grandOdd + grandEven;
                TotalRunInSummaryText.Text = string.Format(Loc("Pcs_TotalRunInSummaryFormat"), grand.ToString("N0"));
                // 奇偶独立时在悬停里拆奇/偶，合计不丢信息
                TotalRunInSummaryText.ToolTip = indep
                    ? string.Format(Loc("Pcs_TotalRunInSummaryTipFormat"), grandOdd.ToString("N0"), grandEven.ToString("N0"))
                    : null;
            }

            if (rows.Count == 0)
            {
                // 区分“真没图”与“条件太窄”：只要设过区域或色号，就说当前条件无匹配，而不是让人以为花型是空的
                bool areaApplied = appliedColFrom > 0 || appliedColTo > 0 || appliedRowFrom > 0 || appliedRowTo > 0;
                SummaryText.Text = indexFilterActive || areaApplied ? Loc("Pcs_NoMatch") : Loc("Pcs_Empty");
                return;
            }

            long total = rows.Sum(r => r.Cells);
            int nonStandard = rows.Count(r => r.ColorIndex < 0 && !r.IsTransparent);
            string summary = "";
            if (appliedColFrom > 0 || appliedColTo > 0 || appliedRowFrom > 0 || appliedRowTo > 0)
                summary += string.Format(Loc("Pcs_ActiveAreaFormat"),
                    appliedColFrom > 0 ? appliedColFrom : 1,
                    appliedColTo > 0 ? appliedColTo : GetMaxColumnCount(),
                    appliedRowFrom > 0 ? appliedRowFrom : 1,
                    appliedRowTo > 0 ? appliedRowTo : GetMaxRowCount()) + "    ";
            summary += string.Format(Loc("Pcs_SummaryFormat"), rows.Count, total.ToString("N0"));
            if (nonStandard > 0) summary += "    " + string.Format(Loc("Pcs_NonStandardFormat"), nonStandard);
            if (excluded > 0) summary += "    " + string.Format(Loc("Pcs_FilteredOutFormat"), excluded);
            SummaryText.Text = summary;
        }

        // 语言键兜底：缺键回退键名本身（纯 ASCII），既不显示空串也不会因 FindResource 抛异常中断出表
        private static string Loc(string key)
        {
            object res = Application.Current?.TryFindResource(key);
            return res is string s ? s : key;
        }

        // 格号/色号只接受非负整数，直接在输入层挡掉字母与负号，省掉一次报错弹窗
        private void NumericTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(ch => ch >= '0' && ch <= '9');
        }

        private void RangeTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ApplyFilter();
                e.Handled = true;
            }
        }

        private void FilterButton_Click(object sender, RoutedEventArgs e)
        {
            ApplyFilter();
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            // 重置只回筛选（区域/色号），不动贾卡把——贾卡把“看哪把”属于视图开关，不属于可重置的筛选条件
            bool areaChanged = appliedColFrom != 0 || appliedColTo != 0 || appliedRowFrom != 0 || appliedRowTo != 0;
            ClearAppliedFilterState();
            PrefillFilterInputsFromCurrentStat();

            // 上一轮按区域取的数 → 回全幅重取（仍沿当前把），否则“重置”后表里仍是局部区域的计数
            if (areaChanged)
            {
                stat = mainWin != null
                    ? mainWin.CollectPatternColorStatistics(0, 0, 0, 0, jacFilterIndex)
                    : new PatternColorStatResult();
                RebuildRows();
            }
            RefreshView();
        }

        private void SortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // InitializeComponent 阶段就会触发本处理器（SelectedIndex="0"），此时命名元素可能尚未全部就绪
            if (StatDataGridView == null || SummaryText == null) return;
            RefreshView();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}
