using QRCoder;
using SqlSugar;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarpKnittingCAD;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;
using WarpKnittingCAD.windows;

public class ProcessData
{
    private MainWindow mainWindow;
    private ProcessDataWindow processData;
    List<string> DrawingInList = new List<string>();

    private ISqlSugarClient _db { get => DbHelper.Instance.Db; }

    // 工艺单统一字体。首项必须是 DengXian：本机 Fonts.SystemFontFamilies 注册的是英文名，
    // “等线”只是中文显示名（WPF 解析不到），微软雅黑/Segoe UI 作为逐字符回退的后备。
    private static readonly FontFamily mixedFont = new FontFamily("DengXian, Microsoft YaHei, Segoe UI");

    public ProcessData(ProcessDataWindow processData)
    {
        this.processData = processData;
    }

    public FlowDocument CreateProcessDataDocument(MainWindow mainWindow)
    {
        this.mainWindow = mainWindow;
        try
        {
            // 字体只能挂在 FlowDocument 上（FontFamily/FontSize 是继承属性）：
            // 早先的写法是往 doc.Resources 塞 typeof(Paragraph) 隐式样式，而样式注册在 Table 挂进文档之前，
            // FrameworkContentElement 的隐式样式只在父级变化时查找一次，TableCell 里的 Paragraph 不会再回查，
            // 于是整张表退回 FlowDocument 默认的 Georgia/16——中文靠系统回退看着正常，数字却用 Georgia 的旧式字形（高矮不齐、像斜体），
            // 预览、打印、导出 PDF 三条路径共用同一个分页器，所以三处一起变形。
            FlowDocument doc = new FlowDocument
            {
                PagePadding = new Thickness(20),
                ColumnWidth = 800,
                FontFamily = mixedFont,
                FontSize = 14.0 // 14px = Word五号字，最适合数据表
            };

            // 标题
            Paragraph title = new Paragraph(new Run("杰嘉科技工艺数据模板"))
            {
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 10, 0, 5)
            };
            doc.Blocks.Add(title);
            Paragraph Englishtitle = new Paragraph(new Run("Zayka Technology Process Data Template"))
            {
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 20)
            };
            doc.Blocks.Add(Englishtitle);

            // 工艺数据表格
            Paragraph processData = new Paragraph(new Run("工艺数据:"))
            {
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Left,
                Margin = new Thickness(0, 10, 0, 0)
            };
            doc.Blocks.Add(processData);
            Table processDataTable = CreateProcessDataTable();
            doc.Blocks.Add(processDataTable);

            // 梳栉数据表格
            Paragraph combData = new Paragraph(new Run("梳栉数据:"))
            {
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Left,
                Margin = new Thickness(0, 10, 0, 0)
            };
            doc.Blocks.Add(combData);

            Table shuttleTable = CreateShuttleTable();
            doc.Blocks.Add(shuttleTable);

            // 原料表格
            Paragraph materialData = new Paragraph(new Run("原   料:"))
            {
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Left,
                Margin = new Thickness(0, 10, 0, 0)
            };
            doc.Blocks.Add(materialData);

            Table materialTable = CreateMaterialTable();
            doc.Blocks.Add(materialTable);

            // 送经量和备注
            Table SimpleTable = CreateSimpleTable();
            doc.Blocks.Add(SimpleTable);
            //doc.Blocks.Add(CreateSimpleTable("送经量:"));
            //doc.Blocks.Add(CreateSimpleTable("备注:"));

            return doc;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"打印失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
    }

    // 生成二维码内容
    public string GenerateQRCodeContent()
    {
        var table = CreateProcessDataTable();
        return GetKeySummaryFromProcessTable(table);
    }

    // 使用 QRCoder库生成二维码图片
    public BitmapSource GenerateQRCodeBitmap(string text, int pixelSize)
    {
        return GenerateQRCode(text ?? string.Empty, pixelSize);
    }

    // 二维码内容
    private string GetKeySummaryFromProcessTable(Table processDataTable)
    {
        try
        {
            if (processDataTable == null) return string.Empty;
            if (processDataTable.RowGroups.Count == 0) return string.Empty;
            var rows = processDataTable.RowGroups[0].Rows;
            if (rows.Count == 0) return string.Empty;
            var first = rows[0];
            string v1 = GetCellTextSafe(first, 1);
            string v2 = GetCellTextSafe(first, 3);
            string v3 = GetCellTextSafe(first, 5);
            return $"产品号:{v1}; 产品名称:{v2}; 日期:{v3}";
        }
        catch
        {
            return string.Empty;
        }
    }

    private string GetCellTextSafe(TableRow row, int cellIndex)
    {
        if (row == null) return string.Empty;
        if (cellIndex < 0 || cellIndex >= row.Cells.Count) return string.Empty;
        var cell = row.Cells[cellIndex];
        foreach (Block b in cell.Blocks)
        {
            if (b is Paragraph p)
            {
                foreach (Inline inline in p.Inlines)
                {
                    if (inline is Run r)
                    {
                        return r.Text?.Trim() ?? string.Empty;
                    }
                }
            }
        }
        return string.Empty;
    }

    private Table CreateProcessDataTable()
    {
        Table table = new Table();
        table.CellSpacing = 0;
        table.BorderBrush = System.Windows.Media.Brushes.Black;
        table.BorderThickness = new Thickness(1);
        table.Columns.Add(new TableColumn() { Width = new GridLength(100) });
        table.Columns.Add(new TableColumn() { Width = GridLength.Auto });
        table.Columns.Add(new TableColumn() { Width = new GridLength(100) });
        table.Columns.Add(new TableColumn() { Width = GridLength.Auto });
        table.Columns.Add(new TableColumn() { Width = new GridLength(100) });
        table.Columns.Add(new TableColumn() { Width = GridLength.Auto });

        //// 表头
        //TableRowGroup headerGroup = new TableRowGroup();
        //TableRow headerRow = new TableRow();

        //AddTableCell(headerRow, "工艺数据:", 1, true);

        //headerGroup.Rows.Add(headerRow);
        //table.RowGroups.Add(headerGroup);

        // 数据行
        TableRowGroup dataGroup = new TableRowGroup();

        AddDataRow(dataGroup, "产 品 名", $"{processData.ProductName}", "机       型", $"{processData.MachineModel}", "花       高", $"{processData.PatternHeight}");
        AddDataRow(dataGroup, "设计号", $"{processData.DesignNo}", "机       号", $"{processData.Gauge}", "花       宽", $"{processData.PatternWidth}");
        AddDataRow(dataGroup, "日       期", $"{processData.Date}", "机上纵密", $"{processData.RunningWaleDensity}", "幅       宽", $"{processData.FabricWidth}");
        AddDataRow(dataGroup, "设 计 人", $"{processData.Designer}", "机上横密", $"{processData.RunningCourseDensity}", "幅       数", $"{processData.NumberOfPanels}");
        AddDataRow(dataGroup, "客       户", $"{processData.Customer}", "机       宽", $"{processData.MachineWidth}", "机       速", $"{processData.MachineSpeed}");
        AddDataRow(dataGroup, "成品花高", $"{processData.FinishedPatternHeight}", "成品花宽", $"{processData.FinishedPatternWidth}", "横向缩率", $"{processData.WidthwiseShrinkage}");
        AddDataRow(dataGroup, "成品纵密", $"{processData.FinishedWaleDensity}", "成品横密", $"{processData.FinishedCourseDensity}", "毛坯幅宽", $"{processData.GreyFabricWidth}");
        AddDataRow(dataGroup, "生产总数", $"{processData.TotalProduction}", "落布米长", $"{processData.DropLength}", "毛坯克重", $"{processData.GreyFabricWeight}");
        AddDataRow(dataGroup, "克       重", $"{processData.FabricWeight}", "产       量", $"{processData.Output}", "效       率", $"{processData.Efficiency}");
        AddDataRow(dataGroup, "工作针数", $"{processData.WorkingNeedles}", "", "", "", "");

        table.RowGroups.Add(dataGroup);
        return table;
    }

    private Table CreateShuttleTable()
    {
        Table table = new Table();
        table.CellSpacing = 0;
        table.BorderBrush = Brushes.Black;
        table.BorderThickness = new Thickness(1);
        // 送经量是 2817*3/2576*1/1384*628// 这种无空格长串，Auto 列一窄就会被按字符断到数字中间（138 / 4*628//），
        // 所以按 14 号字下约 24 个字符的宽度给这一列留固定位，宁可让它占宽也不要把数值拆行。
        table.Columns.Add(new TableColumn() { Width = new GridLength(80) });
        table.Columns.Add(new TableColumn() { Width = GridLength.Auto });
        table.Columns.Add(new TableColumn() { Width = GridLength.Auto });
        table.Columns.Add(new TableColumn() { Width = GridLength.Auto });
        table.Columns.Add(new TableColumn() { Width = new GridLength(180) });

        // 数据行
        TableRowGroup dataGroup = new TableRowGroup();

        AddShuttleRow(dataGroup, "梳     序", "垫纱数码", "穿     经", "整     经", "送经量");

        var machineData = mainWindow.machine;

        List<string> pureDataList = new List<string>();
        // 与 pureDataList 同序的行首梳名（送经量页写回时用的就是 machine.GuideBars 里的梳名），只参与下面的对位校验
        List<string> runInNameList = new List<string>();

        string[] lines = mainWindow.WarpRunInfo?.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                         ?? Array.Empty<string>();

        if (!mainWindow.WarpRunInfo.IsNullOrEmpty())
        {
            foreach (string line in lines)
            {
                int colonIndex = line.IndexOf(':');
                // 允许“梳名:”这种空值行：送经量页不再计算贾卡梳，会留下一行空值占位。
                // 必须照样入列，否则 pureDataList 少一项，下面按 machine.GuideBars 下标取送经量时整列前移错位。
                if (colonIndex != -1)
                {
                    runInNameList.Add(line.Substring(0, colonIndex).Trim());
                    string purePart = line.Substring(colonIndex + 1);
                    pureDataList.Add(purePart);
                }
            }
        }

        // 对位校验：送经量列是按行位置对梳序取的，一旦文本与当前机型梳栉不是同一批梳，取到的就是别的梳的耗纱。
        // 文本里本来就带着梳名（此前被丢弃），比对一次就能把“静默错值”变成可查的告警。
        // 分三档而不是一失配就整列留空：机型参数页的梳名是可编辑列（MachineParameterWindow 梳栉表 GuideBarName），
        // 纯改名/删中间一把梳都会让行位错位但值本身仍可用，此时按名重排比清空更贴近用户预期。
        List<string> runInByBar = null;                 // 非空即已按 machine.GuideBars 序排好，下面逐行取这一份
        var barsForCheck = machineData?.GuideBars;
        if (barsForCheck != null && runInNameList.Count > 0)
        {
            bool positionalOk = true;
            for (int c = 0; c < barsForCheck.Count && c < runInNameList.Count; c++)
            {
                string expect = (barsForCheck[c]?.GuideBarName ?? "").Trim();
                // 机型侧梳名为空时无法比对，不算失配（送经量页对这种梳写的是回退名 GB{n}，行位仍是对的）
                if (expect.Length == 0 || string.Equals(expect, runInNameList[c], StringComparison.OrdinalIgnoreCase)) continue;
                positionalOk = false;
                break;
            }

            if (positionalOk)
            {
                runInByBar = pureDataList;
            }
            else
            {
                // 按名重排的前提是名字能当键：重名或空名一律放弃重排（与送经量页不用梳名匹配、只按索引取同一口径）
                var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                bool nameUsable = true;
                for (int c = 0; c < runInNameList.Count; c++)
                {
                    string key = runInNameList[c];
                    if (key.Length == 0 || byName.ContainsKey(key)) { nameUsable = false; break; }
                    byName[key] = pureDataList[c];
                }

                if (nameUsable)
                {
                    runInByBar = new List<string>();
                    int unmatched = 0;
                    foreach (var bar in barsForCheck)
                    {
                        string key = (bar?.GuideBarName ?? "").Trim();
                        if (byName.TryGetValue(key, out string v)) runInByBar.Add(v);
                        else { runInByBar.Add(""); unmatched++; }    // 新增梳本就没算过，留空而不是串用邻梳的值
                    }
                    Serilog.Log.Warning("[工艺单] 送经量文本行序与机型梳栉不一致，已按梳名重排（{0}/{1} 把梳在文本中找不到，该格留空）",
                        unmatched, runInByBar.Count);
                }
                else
                {
                    Serilog.Log.Warning("[工艺单] 送经量文本行序与机型梳栉不一致且梳名不可用作对位键（重名/空名），送经量列整列留空");
                    runInByBar = new List<string>();
                }
            }
        }

        // 垫纱数码改用当前花样的真实链块：
        // bar.CombBasicPaths 是建机时给每把梳灌的同一份机型模板（双床 1,0,1,1,1,2,1,1 / 单床 1,0,1,2），
        // 直接打印会让贾卡梳也显示地梳链块——工艺单上那是假数据。
        Dictionary<string, string> lappingByName = BuildLappingDigitalMap();
        List<string> lappingMissing = new List<string>();

        // 动态添加梳栉数据行
        if (machineData?.GuideBars != null && machineData.GuideBars.Any())
        {
            int i = 0;
            foreach (var bar in machineData.GuideBars)
            {
                // 使用=0 的梳不进工艺数据（与穿经/送经量/垫纱三页同口径）；i 仍自增，
                // 因为 threading 取 DrawingInTable.Rows[i]、feedRate 取 runInByBar[i] 都按 machine.GuideBars 全序对位，不自增会让其后梳整列错位。
                if (bar != null && bar.Usage == 0) { i++; continue; }
                string name = bar.GuideBarName ?? "Unknown";           // 梳栉名 
                // 垫纱数码：按梳名取真实链块；取不到就留空，不退回机型模板（那正是之前的假数据）
                string chainData = lappingByName.TryGetValue(NormalizeCombName(name), out string digital)
                    ? digital : "";
                if (chainData.Length == 0) lappingMissing.Add(name);

                string threading = "";
                if (mainWindow.DrawingInTable != null &&
                    mainWindow.DrawingInTable.Rows.Count > i &&
                    mainWindow.DrawingInTable.Rows[i].ItemArray.Length > 1 &&
                    mainWindow.DrawingInTable.Rows[i][1] != null)
                {
                    threading = mainWindow.DrawingInTable.Rows[i][1].ToString();
                    DrawingInList.Add(threading);
                }

                string warp = "";                                      // 整经
                // 送经量只在这一格改显示形态，WarpRunInfo 原串不动：那串还要给送经量页回显、并随工艺文件下发机器，
                // 机器侧要的是逐段可展开的「值*次数/」读法，工艺单要的是能一眼看出循环规律的短串，两者本就不该一致。
                string feedRate = (runInByBar != null && runInByBar.Count > i)
                    ? FormatFeedRateForPrint(runInByBar[i]) : "";
                // 贾卡梳在送经量页不参与计算（其耗纱后续以「图案中的颜色」统计窗为准），WarpRunInfo 里那一行空值是
                // 特意留的占位，只为让下游端按行位对梳序不错位。空到工艺单上会被读成“忘了算”，所以这里补 '/'
                // 说明“该梳本就没有这项数据”；补在显示层而不写回 WarpRunInfo，是为了不把 '/' 下发给机器去解析。
                if (feedRate.Length == 0 && IsJacCombName(name)) feedRate = "/";
                AddShuttleRow(dataGroup, name, chainData, threading, warp, feedRate);
                i++;
            }

            // 留空是诚实的，但必须可查：梳名被改过（机型参数页 GuideBarName 可编辑）也会走到这里
            if (lappingMissing.Count > 0)
                Serilog.Log.Warning("[工艺单] {0} 把梳在垫纱数码表与 combPaths 里都找不到链块数据，垫纱数码列留空（梳名={1}）",
                    lappingMissing.Count, string.Join(", ", lappingMissing));
        }
        else
        {
            AddShuttleRow(dataGroup, "暂无数据", "", "", "", "");
        }

        table.RowGroups.Add(dataGroup);
        return table;
    }

    /// <summary>
    /// 梳名归一化：与 MainWindow.NormalizeCombName、LappingDataWindow.ShowData 同口径（大写 + '.'→'-'）。
    /// 垫纱表列名是横线惯例名（JB3-1）、机型梳名是带点名（JB3.1），而工艺单行首取的是
    /// machine.GuideBars[].GuideBarName（带点），两边归一化后才能按名对上。
    /// </summary>
    private static string NormalizeCombName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        return name.ToUpper().Replace('.', '-');
    }

    /// <summary>不是梳栉数据的列：垫纱表的序号列与两个隐藏辅助列（BackColor/LapRowIdx）。</summary>
    private static bool IsNonCombColumn(string columnName)
    {
        string key = NormalizeCombName(columnName);
        return key == "ROWNO" || key == "BACKCOLOR" || key == "LAPROWIDX" || key.Length == 0;
    }

    /// <summary>
    /// 贾卡梳认定：梳名前缀 JB（大小写不敏感），与 WarpRunIn.IsJacqBarName 同口径。
    /// 不用机型「梳栉信息」的 GuideBarType∈{5,6,7,8,11}：那要机型库如实维护，前缀判据与送经量页现有行为一致。
    /// </summary>
    private static bool IsJacCombName(string combName)
    {
        return !string.IsNullOrEmpty(combName)
            && combName.StartsWith("JB", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 构造「梳名 → 垫纱数码串」。数据源优先级：
    /// 1) LappingdataTable——垫纱数码页的单表权威，显示/编辑/导出都作用在这张全花高表上，用户手改的格子只在这里有；
    /// 2) combPaths——GetBasicCombPath 的逐梳最小循环，表还没建起来时（例如未打开过垫纱数码页的新建工程）的同源后备。
    /// 两者都按梳名归一化匹配而不按行位：没填链块的贾卡梳（典型三工位 JBn.3）不进 combPaths，行位与 machine.GuideBars 本就不对齐。
    /// </summary>
    private Dictionary<string, string> BuildLappingDigitalMap()
    {
        var map = new Dictionary<string, string>();

        DataTable lappingTable = mainWindow?.LappingdataTable;
        if (lappingTable != null && lappingTable.Rows.Count >= 2)
        {
            foreach (DataColumn col in lappingTable.Columns)
            {
                if (IsNonCombColumn(col.ColumnName)) continue;
                AddLappingEntry(map, col.ColumnName, ReadPairsFromColumn(lappingTable, col.Ordinal), "垫纱数码表");
            }
        }

        if (mainWindow?.combPaths != null)
        {
            foreach (var item in mainWindow.combPaths)
            {
                if (IsNonCombColumn(item.Item1)) continue;
                AddLappingEntry(map, item.Item1, item.Item2, "combPaths");
            }
        }
        return map;
    }

    /// <summary>
    /// 写入一把梳的垫纱数码串：先到者为准（垫纱表优先于 combPaths），
    /// 空数据不写入——没链块就留空，比退回机型模板的公共值诚实。
    /// </summary>
    private static void AddLappingEntry(Dictionary<string, string> map, string combName, List<(int, int)> pairs, string sourceTag)
    {
        string key = NormalizeCombName(combName);
        string digital = BuildLappingDigital(pairs);
        if (key.Length == 0 || digital.Length == 0) return;

        if (map.ContainsKey(key))
        {
            // 同源重名或低优先级源带不同值：静默覆盖会让工艺单把另一把梳的链块打上来，故保留先到值并发声
            if (map[key] != digital)
                Serilog.Log.Warning("[工艺单] 梳名 {0} 在 {1} 又遇一条不同链块（保留 {2}，丢弃 {3}）",
                    key, sourceTag, map[key], digital);
            return;
        }
        map[key] = digital;
    }

    /// <summary>
    /// 从垫纱表某一列读回逐横列垫纱轨：每 pair 摊两行（偶数行=Item1、奇数行=Item2），
    /// 行布局与 LappingDataWindow.ShowData、MainWindow.GetpathList、xCombTrack 回写三处同口径。
    /// 任一格非数字即整列放弃（返回空表→走 combPaths 后备）：半截数据出串比留空更误导工艺员。
    /// </summary>
    private static List<(int, int)> ReadPairsFromColumn(DataTable table, int ordinal)
    {
        var pairs = new List<(int, int)>();
        for (int r = 0; r + 1 < table.Rows.Count; r += 2)
        {
            if (!int.TryParse(table.Rows[r][ordinal]?.ToString(), out int closedLoop) ||
                !int.TryParse(table.Rows[r + 1][ordinal]?.ToString(), out int openLoop))
                return new List<(int, int)>();
            pairs.Add((closedLoop, openLoop));
        }
        return pairs;
    }

    /// <summary>
    /// 出串：先还原最小循环（链块本身就是循环，工艺单要的是链块号而不是整幅花高的逐横列流水），
    /// 再把循环内连续相同的 pair 并成「a-b*次数」。段间用 / 分隔、末尾补 //，
    /// 沿用应用内链块与送经量串的同一读法（见 MainWindow 的 1-0/1-1/1-2/1-1//）。
    /// 找不到整除周期（用户在垫纱页手改过个别横列）时按全序列出串——宁可长也不掩盖真实数据。
    /// </summary>
    private static string BuildLappingDigital(List<(int, int)> pairs)
    {
        if (pairs == null || pairs.Count == 0) return "";

        int cycle = FindShortestCycle(pairs);
        List<string> segments = new List<string>();
        for (int p = 0; p < cycle;)
        {
            int run = 1;
            while (p + run < cycle &&
                   pairs[p + run].Item1 == pairs[p].Item1 &&
                   pairs[p + run].Item2 == pairs[p].Item2)
                run++;

            string body = $"{pairs[p].Item1}-{pairs[p].Item2}";
            segments.Add(run > 1 ? $"{body}*{run}" : body);
            p += run;
        }
        return string.Join("/", segments) + "//";
    }

    /// <summary>最短重复周期（pair 个数）：从 1 起试，必须整除总数且逐位相同；都不满足则返回总长（视作不重复）。</summary>
    private static int FindShortestCycle(List<(int, int)> pairs)
    {
        for (int len = 1; len <= pairs.Count / 2; len++)
        {
            if (pairs.Count % len != 0) continue;
            bool periodic = true;
            for (int k = len; k < pairs.Count && periodic; k++)
                if (pairs[k].Item1 != pairs[k % len].Item1 || pairs[k].Item2 != pairs[k % len].Item2)
                    periodic = false;
            if (periodic) return len;
        }
        return pairs.Count;
    }

    // 找循环块时的组块长度上限（横列数）。送经量的循环周期来自垫纱最小循环（双床 8 横列、单床 4 横列，
    // 多梳交错时更长些），取 128 已远超任何实际机型；不设上限的话每次贪心扫描是 O(n²)，
    // 花高上千横列时打印一张工艺单要卡好几秒。
    private const int MaxFeedCycleLen = 128;

    // 展开上限：串里出现 值*999999 这种异常次数时不去分配百万级 List，直接放弃压缩返回原串。
    private const int MaxFeedExpand = 100000;

    /// <summary>
    /// 工艺单专用：把送经量串按「一个 / 为一组」找出不断循环的若干组，写成 (组块)×循环次数。
    /// 例 1384*2/2817*1/1384*2/2817*1/1384*2/2817*1// → (1384*2/2817*1)×3//。
    /// 记法与 MainWindow.BuildStandardThreadingInfo 的穿经信息压缩同套路（(块)×次数 + 尾部剩余），
    /// 末尾保留 // 结束符不动，工艺员在两处看到的就是同一种写法。
    /// 只做显示层压缩，绝不回写 WarpRunInfo——送经量页与下游机器仍按原串工作。
    /// </summary>
    private static string FormatFeedRateForPrint(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";

        const string endMark = "//";
        string body = raw.Trim();
        if (body.EndsWith(endMark)) body = body.Substring(0, body.Length - endMark.Length);
        if (body.Length == 0) return raw;

        // 先展开回逐横列值。周期检测必须在这一层做，不能直接拿 '/' 切出来的段去找循环：
        // 游程压缩会把跨循环边界的相同值并进同一段（循环体 A-B-B-A 连着下一轮的 A，原串里合成 A*3），
        // 段级比对必然判不出循环，可读性压缩就整列失效。
        List<int> values = new List<int>();
        foreach (string seg in body.Split('/'))
        {
            if (seg.Length == 0) continue;
            string[] kv = seg.Split('*');
            // 不是「值*次数」的段（未使用梳的 "0"、异常数据）一律原样返回，不去猜它的语义
            if (kv.Length != 2 || !int.TryParse(kv[0], out int value) || !int.TryParse(kv[1], out int count) || count <= 0)
                return raw;
            if (values.Count + count > MaxFeedExpand) return raw;
            for (int k = 0; k < count; k++) values.Add(value);
        }

        string compressed = BuildFeedCycleString(values);
        if (compressed.Length == 0) return raw;

        // 压缩的唯一目的是可读：没变短就说明这批横列本来没规律，退回原串，不给工艺单添一对没用的括号。
        if (compressed.Length + endMark.Length >= raw.Length) return raw;
        return compressed + endMark;
    }

    /// <summary>
    /// 从左到右贪心切段：每个位置上找「能从此处整段重复≥2 次」的最短组块，找到就压成 (块)×次数；
    /// 找不到就只吃掉开头一段连续相同值，下个位置继续试——否则循环块若没对齐第 1 横列，整串一点都压不出来。
    /// 多块之间仍以 / 连接（送经量的段分隔符本就是 /，不另引入新符号）。
    /// </summary>
    private static string BuildFeedCycleString(List<int> values)
    {
        if (values == null || values.Count == 0) return "";

        StringBuilder sb = new StringBuilder();
        int pos = 0;
        while (pos < values.Count)
        {
            int rest = values.Count - pos;
            int bestLen = 0, bestRepeat = 1, bestCover = 0;
            // 组块从 2 个横列起试：1 个横列的“循环”等于纯重复，游程压缩早就把它并成一段 值*次数，再套括号只会更长
            int maxLen = Math.Min(MaxFeedCycleLen, rest / 2);
            for (int len = 2; len <= maxLen; len++)
            {
                int i = pos;
                while (i < values.Count && values[i] == values[pos + (i - pos) % len]) i++;
                int repeat = (i - pos) / len;
                if (repeat < 2) continue;

                int cover = repeat * len;
                // 与穿经信息同判据：先取覆盖面最大的，同样大时取重复次数多的
                if (cover > bestCover || (cover == bestCover && repeat > bestRepeat))
                {
                    bestCover = cover;
                    bestRepeat = repeat;
                    bestLen = len;
                }
            }

            if (sb.Length > 0) sb.Append('/');
            if (bestLen > 0)
            {
                sb.Append('(').Append(CompressFeedRuns(values, pos, bestLen)).Append(")×").Append(bestRepeat);
                pos += bestCover;
            }
            else
            {
                int tail = pos + 1;
                while (tail < values.Count && values[tail] == values[pos]) tail++;
                sb.Append(CompressFeedRuns(values, pos, tail - pos));
                pos = tail;
            }
        }
        return sb.ToString();
    }

    /// <summary>把 values[start, start+count) 游程压缩成「值*次数/值*次数」。次数为 1 也写出 *1，与送经量页展开端口径一致。</summary>
    private static string CompressFeedRuns(List<int> values, int start, int count)
    {
        StringBuilder sb = new StringBuilder();
        int cur = values[start];
        int run = 1;
        for (int i = 1; i < count; i++)
        {
            if (values[start + i] == cur) { run++; continue; }
            sb.Append(cur).Append('*').Append(run).Append('/');
            cur = values[start + i];
            run = 1;
        }
        sb.Append(cur).Append('*').Append(run);
        return sb.ToString();
    }

    private Table CreateMaterialTable()
    {
        Table table = new Table();
        table.CellSpacing = 0;
        table.BorderBrush = Brushes.Black;
        table.BorderThickness = new Thickness(1);
        table.Columns.Add(new TableColumn() { Width = new GridLength(70) });
        table.Columns.Add(new TableColumn() { Width = new GridLength(60) });
        table.Columns.Add(new TableColumn() { Width = new GridLength(70) });
        table.Columns.Add(new TableColumn() { Width = new GridLength(70) });
        table.Columns.Add(new TableColumn() { Width = GridLength.Auto });
        table.Columns.Add(new TableColumn() { Width = new GridLength(80) });
        table.Columns.Add(new TableColumn() { Width = new GridLength(80) });
        table.Columns.Add(new TableColumn() { Width = new GridLength(70) });
        // 数据行
        TableRowGroup dataGroup = new TableRowGroup();
        AddMaterialRow(dataGroup, "原     料", "dtex", "细     度", "张     力", "原料规格", "延 伸 力", "原 料 比", "重     量");
        var materials = _db.Queryable<MaterialCharacteristics>().ToList();
        string allLetters = string.Concat(DrawingInList.Where(l => l != null).SelectMany(l => l).Where(char.IsLetter));
        // 动态添加梳栉数据行
        if (materials != null && materials.Any())
        {
            foreach (var material in materials)
            {
                string materialName = material.MaterialName ?? "";
                if (!string.IsNullOrEmpty(materialName) &&
                    !allLetters.ToLower().Contains(materialName.ToLower()))
                {
                    continue;
                }

                string dtex = SafeToString(material.dtex);
                string MaterialFineness = SafeToString(material.MaterialFineness);
                string MaterialTension = SafeToString(material.MaterialTension);
                string MaterialSpecifications = material.MaterialSpecifications ?? "";
                string Elongation = SafeToString(material.Elongation);
                string MaterialRatio = SafeToString(material.MaterialRatio);
                string Weight = SafeToString(material.Weight);

                AddMaterialRow(dataGroup, materialName, dtex, MaterialFineness, MaterialTension, MaterialSpecifications, Elongation, MaterialRatio, Weight);
            }
        }
        else
        {
            // 如果数据库没查到数据，给一个默认的空行提示
            AddMaterialRow(dataGroup, "暂无数据", "", "", "", "", "", "", "");
        }

        table.RowGroups.Add(dataGroup);
        return table;
    }
    private string SafeToString(object value)
    {
        if (value == null) return "";
        // 如果是可空数值类型（如 int?, double?）且没有值，返回空字符串而不是 "0"
        if (value is DBNull) return "";
        return value.ToString();
    }
    private Table CreateSimpleTable()
    {
        Table table = new Table();
        table.CellSpacing = 0;
        table.BorderBrush = Brushes.Black;
        table.BorderThickness = new Thickness(1);
        table.Columns.Add(new TableColumn() { Width = new GridLength(80) });
        table.Columns.Add(new TableColumn() { Width = GridLength.Auto });
        // 数据行
        TableRowGroup dataGroup = new TableRowGroup();
        AddRemarkRow(dataGroup, "备注");
        table.RowGroups.Add(dataGroup);
        return table;
    }

    private void AddRemarkRow(TableRowGroup dataGroup, string remark)
    {
        TableRow row = new TableRow();

        AddTableCell(row, remark, 1);
        AddTableCell(row, "", 1);
    }

    private Table CreateSimpleTable(string title)
    {
        Table table = new Table();
        table.CellSpacing = 0;
        table.BorderBrush = Brushes.Black;
        table.BorderThickness = new Thickness(1);

        TableRowGroup group = new TableRowGroup();
        TableRow row = new TableRow();

        AddTableCell(row, title, 1, true);

        group.Rows.Add(row);
        table.RowGroups.Add(group);

        return table;
    }

    private void AddTableCell(TableRow row, string content, int columnSpan, bool isHeader = false)
    {
        TableCell cell = new TableCell(new Paragraph(new Run(content)))
        {
            ColumnSpan = columnSpan,//设置列跨度
            TextAlignment = TextAlignment.Center,//设置文本居中
            FontFamily = mixedFont,//单元格本地值兜底：文档级继承一旦失效也不会退回 Georgia
            FontWeight = isHeader ? FontWeights.Bold : FontWeights.Normal,//设置字体加粗
            BorderBrush = Brushes.Black,//设置边框颜色
            BorderThickness = new Thickness(0.5),//设置边框厚度
            Padding = new Thickness(5, 8, 5, 8)
        };
        row.Cells.Add(cell);
    }

    private void AddDataRow(TableRowGroup group, string label1, string value1, string label2, string value2, string label3, string value3)
    {
        TableRow row = new TableRow();

        AddTableCell(row, label1, 1);
        AddTableCell(row, value1, 1);
        AddTableCell(row, label2, 1);
        AddTableCell(row, value2, 1);
        AddTableCell(row, label3, 1);
        AddTableCell(row, value3, 1);

        group.Rows.Add(row);
    }

    private void AddShuttleRow(TableRowGroup group, string shuttleId, string yarnCode, string threading, string warping, string warpRunIn)
    {
        TableRow row = new TableRow();

        AddTableCell(row, shuttleId, 1);
        AddTableCell(row, yarnCode, 1);
        AddTableCell(row, threading, 1);
        AddTableCell(row, warping, 1);
        AddTableCell(row, warpRunIn, 1);

        group.Rows.Add(row);
    }

    private void AddMaterialRow(TableRowGroup group, string materialId, string dtex,
        string MaterialFineness, string MaterialTension, string MaterialSpecifications,
        string Elongation, string MaterialRatio, string Weight)
    {
        TableRow row = new TableRow();

        AddTableCell(row, materialId, 1);
        AddTableCell(row, dtex, 1);
        AddTableCell(row, MaterialFineness, 1);
        AddTableCell(row, MaterialTension, 1);
        AddTableCell(row, MaterialSpecifications, 1);
        AddTableCell(row, Elongation, 1);
        AddTableCell(row, MaterialRatio, 1);
        AddTableCell(row, Weight, 1);

        group.Rows.Add(row);
    }

    /// <summary>
    /// 生成二维码图片
    /// </summary>
    /// <param name="content">二维码内容</param>
    /// <param name="pixelSize">每个模块的像素大小</param>
    /// <returns>BitmapSource 对象</returns>
    public BitmapSource GenerateQRCode(string content, int pixelSize = 5)
    {
        try
        {
            using (QRCodeGenerator qrGenerator = new QRCodeGenerator())
            using (QRCodeData qrCodeData = qrGenerator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M))
            using (QRCode qrCode = new QRCode(qrCodeData))
            using (System.Drawing.Bitmap qrCodeImage = qrCode.GetGraphic(pixelSize))
            {
                // 转换为 BitmapSource
                IntPtr hBitmap = qrCodeImage.GetHbitmap();
                try
                {
                    BitmapSource bitmapSource = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    return bitmapSource;
                }
                finally
                {
                    DeleteObject(hBitmap);
                }
            }
        }
        catch (Exception ex)
        {
            throw new Exception($"生成二维码失败: {ex.Message}");
        }
    }



    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);
}
