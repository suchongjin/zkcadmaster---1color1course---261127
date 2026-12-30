using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using SqlSugar.Extensions;
using WarpKnittingCAD.CombSClass;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// LappingDataWindow.xaml 的交互逻辑
    /// </summary>
    public partial class LappingDataWindow : Window
    {
        MainWindow MainWindow;
        public DataTable copydataTable = new DataTable();
        public LappingDataWindow(MainWindow mainWindow)
        {
            InitializeComponent();
            MainWindow = mainWindow;
            //尺寸必须在 Owner/CenterOwner 定位之前定好，否则首次显示居中时会按旧尺寸算位置
            FitWindowToWorkArea();
            this.Owner = mainWindow;
        }

        /// <summary>
        /// 按当前分辨率把窗口尺寸定为可用工作区（已扣任务栏）的 50%，仿 VampAutoArrayWin。
        /// xaml 的 MinWidth/MinHeight(680/570) 必须一起夹到不超过目标尺寸，否则低分辨率下
        /// 设计下限会把 50% 直接顶掉；夹取用虚拟屏而非主屏 WorkArea，副屏上的宿主不会把窗口拽回主屏。
        /// </summary>
        private void FitWindowToWorkArea()
        {
            Rect work = SystemParameters.WorkArea;
            double w = Math.Max(480, Math.Round(work.Width * 0.5));
            double h = Math.Max(360, Math.Round(work.Height * 0.5));
            MinWidth = Math.Min(MinWidth, w);
            MinHeight = Math.Min(MinHeight, h);
            Width = w;
            Height = h;
            ReplaceRepeatTextBox.Text = MainWindow.totalBmpHeight.ToString();
            // CenterOwner 只在首次显示时按当时尺寸居中一次，这里提前按同款算法定位置，
            // 并按虚拟屏夹取，保证窗口不会有一半落在屏外。
            double vsL = SystemParameters.VirtualScreenLeft, vsT = SystemParameters.VirtualScreenTop;
            double vsR = vsL + SystemParameters.VirtualScreenWidth, vsB = vsT + SystemParameters.VirtualScreenHeight;
            Left = work.Left + (work.Width - w) / 2.0;
            Top = work.Top + (work.Height - h) / 2.0;
            Left = Math.Max(vsL, Math.Min(Left, vsR - w));
            Top = Math.Max(vsT, Math.Min(Top, vsB - h));
        }

        /// <summary>
        /// 在 SourceInitialized 的隐藏阶段按可见列宽收窄，不设置 MaxWidth。
        /// W = min(原比例宽度, ceil(max(表格所需宽度, 操作区所需宽度) + 窗框宽度))；
        /// 显示比例 = W / SystemParameters.WorkArea.Width。高度沿用原逻辑。
        /// </summary>
        private void FitInitialWidthToColumns()
        {
            if (WindowState != WindowState.Normal || !(Content is Grid root)) return;
            var columns = LappingDataGrid.Columns.Where(c => c.Visibility == Visibility.Visible).ToList();
            if (columns.Count == 0 || columns.Any(c => c.ActualWidth <= 0)) return;

            double frame = Math.Max(0, ActualWidth - root.ActualWidth);
            double tableWidth = columns.Sum(c => c.ActualWidth)
                + LappingDataGrid.Margin.Left + LappingDataGrid.Margin.Right
                + LappingDataGrid.BorderThickness.Left + LappingDataGrid.BorderThickness.Right
                + LappingDataGrid.Padding.Left + LappingDataGrid.Padding.Right
                + SystemParameters.VerticalScrollBarWidth;

            // 保持底部原有星号分配比例，用各分组的自然尺寸反推整行所需宽度。
            var copyBox = (GroupBox)CopyGroup.Parent;
            var replaceBox = (GroupBox)ReplaceGroup.Parent;
            var operations = (Grid)copyBox.Parent;
            double weights = operations.ColumnDefinitions.Sum(c => c.Width.Value);
            double bottomWidth = Math.Max(
                MeasureOperationWidth(CopyGroup) * weights / operations.ColumnDefinitions[Grid.GetColumn(copyBox)].Width.Value,
                MeasureOperationWidth(ReplaceGroup) * weights / operations.ColumnDefinitions[Grid.GetColumn(replaceBox)].Width.Value);
            foreach (var buttons in root.Children.OfType<StackPanel>().Where(p => Grid.GetRow(p) == 2))
                bottomWidth = Math.Max(bottomWidth, buttons.DesiredSize.Width);

            double oldWidth = ActualWidth;
            double width = Math.Min(Width, Math.Ceiling(Math.Max(tableWidth, bottomWidth) + frame));
            // 旧设计下限不能把内容自适应结果重新顶回 680；后续仍可自由拉宽、最大化。
            MinWidth = Math.Min(MinWidth, width);
            Width = width;
            double vsLeft = SystemParameters.VirtualScreenLeft;
            double vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
            Left = Math.Max(vsLeft, Math.Min(Left + (oldWidth - width) / 2, vsRight - width));
        }

        private static double MeasureOperationWidth(Grid content)
        {
            var box = (GroupBox)content.Parent;
            box.Measure(new Size(double.PositiveInfinity, box.ActualHeight));
            double left = 0, right = 0;
            foreach (FrameworkElement child in content.Children)
            {
                if (child.Visibility != Visibility.Visible) continue;
                if (child.HorizontalAlignment == HorizontalAlignment.Left)
                    left = Math.Max(left, child.DesiredSize.Width);
                else if (child.HorizontalAlignment == HorizontalAlignment.Right)
                    right = Math.Max(right, child.DesiredSize.Width);
            }
            // Grid 的自然宽度只取子项最大值；左右锚定控件还需预留各自宽度，防止相撞。
            double width = box.DesiredSize.Width + Math.Max(0, left + right - content.DesiredSize.Width);
            box.InvalidateMeasure();
            return width;
        }

        // 窗口保持可拖拽调整大小 + 最大化，仅去掉最小化按钮：
        // WPF 的 ResizeMode 没有「可调整但不能最小化」这一档，故在窗口句柄创建后清掉 win32 样式位 WS_MINIMIZEBOX。
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
        private const int GWL_STYLE = -16;
        private const int WS_MINIMIZEBOX = 0x00020000;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int style = GetWindowLong(hwnd, GWL_STYLE);
            SetWindowLong(hwnd, GWL_STYLE, style & ~WS_MINIMIZEBOX);
            // 此时首轮布局已完成，但原生窗口尚未显示；Loaded 时已可见，会出现先宽后窄。
            FitInitialWidthToColumns();
        }

        // 最大化画面残留修复：整表在新尺寸下重排要 2s+，UI 线程阻塞期间 DWM 会滞留「最后一帧」，
        // 表现为黑底 + 旧尺寸画面残影。做法：状态刚变最大化时先收起 DataGrid，让只含加载层的首帧
        // 瞬间完成并呈现（此后 DWM 滞留的就是干净的加载面），再用 Loaded 优先级把重排推迟到这一帧之后，
        // 重排渲染完成（ContextIdle）时收起加载层。总耗时不变，但等待期间看到的是「正在刷新显示」。
        private bool _refreshOverlayActive;

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (WindowState == WindowState.Maximized && !_refreshOverlayActive)
            {
                _refreshOverlayActive = true;
                LappingDataGrid.Visibility = Visibility.Collapsed;
                RefreshOverlay.Visibility = Visibility.Visible;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
                {
                    if (!_refreshOverlayActive) return;
                    LappingDataGrid.Visibility = Visibility.Visible;
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() =>
                    {
                        _refreshOverlayActive = false;
                        RefreshOverlay.Visibility = Visibility.Collapsed;
                    }));
                }));
            }
        }
        /// <summary>
        /// 梳名 → 该梳在 basicCombSelects（下方导纱针节点阵列）里的层号，配不上返回 -1。
        /// basicCombSelects 的 Name 取自机型梳名（带点，如 JB3.1），而本表列名在 ShowData 里已被换成
        /// 横线惯例名（JB3-1），两边都得归一化（大写 + '.'→'-'）才能对上。
        /// 返回 -1 时调用方按「无从判定空穿 ⇒ 整列有纱」处理，与旧行为（PathList 为空、判据直接 false）一致。
        /// </summary>
        private int FindBasicCombSelectLayer(string combName)
        {
            if (string.IsNullOrEmpty(combName) || MainWindow?.basicCombSelects == null) return -1;
            string norm = combName.ToUpper().Replace('.', '-');
            for (int y = 0; y < MainWindow.basicCombSelects.Count; y++)
            {
                string selName = MainWindow.basicCombSelects[y]?.Name;
                if (string.IsNullOrEmpty(selName)) continue;
                if (selName.ToUpper().Replace('.', '-') == norm) return y;
            }
            return -1;
        }

        /// <summary>
        /// combCanvas 里是否还有「本次要建的梳」能对上的层。有则说明这批层已被别的通路建好并填过数据
        /// （CreateCombFromData 还原的 lappingOffset/空穿 PathGeo、CreateConnectComb 的链块几何），
        /// ShowData 就不该整片 Clear 再用模板重算——那等于把这些已还原的信息冲掉（用户 2026-12-18 指出的病灶）。
        /// 两侧名字都归一化（大写 + '.'→'-'）：本方法在梳名循环之前调用，此刻 name 里的 JB3.1 还没换成 JB3-1，
        /// 而 combCanvas 里两种写法都可能出现。
        /// 判据故意取「一个都对不上才算要重建」，而不是「存在孤儿层就重建」：换机型/换工程的清场另有
        /// MainWindow.ClearComb 负责，这里判严一点，避免误清把在用的层连带冲掉。
        /// </summary>
        private bool HasReusableCombLayer(List<string> name)   // 不能是 static：MainWindow 是本窗的实例字段
        {
            var canvas = MainWindow.combCanvas;
            if (canvas == null || canvas.Count == 0 || name == null) return false;
            for (int i = 0; i < name.Count; i++)
            {
                if (string.IsNullOrEmpty(name[i])) continue;
                string norm = name[i].ToUpper().Replace('.', '-');
                for (int c = 0; c < canvas.Count; c++)
                {
                    string layerName = canvas[c]?.Name;
                    if (string.IsNullOrEmpty(layerName)) continue;
                    if (layerName.ToUpper().Replace('.', '-') == norm) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 把新建的梳层插到它在本次梳序里该待的位置，而不是追加到画布末尾。
        /// 必须这么做：主窗大量代码拿 combCanvas 下标当机型梳序用——BuildStandardThreadingInfo L9676 的原料字母
        /// (combLayer + 65)、IsCombMarkedUnused 查的「使用」标志、RestampColorIndices 的取色下标，顺序一乱
        /// 穿经信息就串梳（用户 2026-12-18 实测：GB1 使用 1→0→1 后掉到最后一行，穿经信息读取错误）。
        /// 旧写法靠 ShowData 开头那次整片 combCanvas.Clear() 天然保证顺序；Clear 已收窄成「画布上没有
        /// 可对上的层才清」（否则会把 CreateCombFromData 还原的穿经/延移冲掉），于是「撤层后重建」
        /// 这种部分缺失的情形就把 Add 追加末尾的老问题暴露了出来。
        /// 落点算法与 MainWindow.GetCombInsertLayerIndex 同式：数「本次梳序里排在它之前、且画布上已有同名层」的梳数。
        /// 梳名比较走 '.'→'-' 归一化：本循环 L182 会把 JB 梳就地改写成 JB3-1，不归一化会判成两层。
        /// </summary>
        private static void InsertCombLayerByOrder(ObservableCollection<CombLayerItem> canvas, List<string> name, int order, CombLayerItem item)
        {
            int insertAt = 0;
            for (int e = 0; e < order && e < name.Count; e++)
            {
                string prev = name[e];
                if (string.IsNullOrEmpty(prev)) continue;
                string norm = prev.ToUpper().Replace('.', '-');
                if (canvas.Any(l => !string.IsNullOrEmpty(l?.Name)
                    && l.Name.ToUpper().Replace('.', '-') == norm)) insertAt++;
            }
            canvas.Insert(Math.Min(insertAt, canvas.Count), item);
        }

        //读取数码到表格
        public DataTable ShowData(List<List<(int, int)>> dataDic,List<string> name, List<int> IsShow, DataTable lappingdataTable, bool tableOnly = false)
        {
            if (dataDic.Count.Equals(0)) return null;
            // 保留入参表：旧代码此处无条件 new DataTable() 把手改值整表丢弃（用户裁决 2026-12-10）。
            // 改为：入参表非空且已有数据列时，沿用旧表（含手改列值），只往下补新列；旧表为空才新建。
            bool reuseTable = lappingdataTable != null && lappingdataTable.Columns.Count > 1;   // >1：除 RowNo 外还有数据列
            if (!reuseTable)
            {
                lappingdataTable = new DataTable();
                DataColumn indexColumn = new DataColumn();
                indexColumn.ReadOnly = true;
                indexColumn.DataType = System.Type.GetType("System.String");
                // 序号列绑定路径须语言无关且不含句点：旧版直接把列名设成本地化 "No."，英文句点被 WPF 绑定路径当属性分隔符解析 → 序号列单元格全空。
                // 列名固定为安全名 "RowNo" 作绑定路径，表头在 AutoGeneratingColumn 里回填本地化文案（中文"序号"/英文"No."）。
                indexColumn.ColumnName = "RowNo";
                lappingdataTable.Columns.Add(indexColumn);
            }
            //string jacNameNum = null;
            //bool jacNameFlag = false;
            //Random random = new Random();   // 原先唯一用处是建层时的 Color.FromRgb(random.Next(255),…) 随机层色，已改成沿用旧层色/按梳序取原料色，这里再无引用
            List<List<int>> dataDics = new List<List<int>>();
            // 保留已有 combCanvas 层：旧代码无条件 Clear() 把手改 xCombTrack（.zkp 落盘源）连同 lappingOffset、
            // 已还原的空穿 PathGeo 一起清掉再用模板重建。改为「只对不上才清」：只要还能配上就不动整片层，
            // 缺的梳由下面建层块按名补插到该在的位置，多余的层交给 ClearComb 那条正道去收拾。
            int insertedCombLayers = 0;   // 补插过层就要在循环后按新层序重刷色号，没插过不动画布
            var oldCanvas = new List<CombLayerItem>(MainWindow.combCanvas);
            if (!tableOnly && (MainWindow.ptnBarNum > 0 || MainWindow.jacBarNum > 0) && !HasReusableCombLayer(name))
            {
                MainWindow.combCanvas.Clear();//垫纱数码也在此处-----combCanvas已在初始化CreateConnectComb函数内赋值，此函数内继续清除赋值会清掉原本设置好的穿经信息
            }
            for (int i = 0; i < dataDic.Count; i++)
            {
                List<int> data = new List<int>();
                List<(int, int)> listxCombTrack = new List<(int, int)>();
                if (name[i].ToUpper().StartsWith("JB"))
                    name[i] = name[i].ToUpper().Replace('.','-');//name[i].Split('.')[0];
                // 旧表已有该列：沿用旧列的手改值，不重复添加（下面按旧表行填 data）
                bool colExistsInOld = reuseTable && lappingdataTable.Columns.Contains(name[i]);
                if (colExistsInOld)
                {
                    // 从旧表该列读回全花高 pair 作为本梳数据（保住手改值），不再用模板 dataDic
                    int oldColIdx = lappingdataTable.Columns.IndexOf(name[i]);
                    listxCombTrack = MainWindow.GetpathList(lappingdataTable, oldColIdx - 1);
                }
                else
                {
                    if (lappingdataTable.Columns.Contains(name[i])) continue;
                    lappingdataTable.Columns.Add(name[i]);
                    listxCombTrack.AddRange(dataDic[i]);
                }
                foreach (var pair in listxCombTrack)
                {
                    data.Add(pair.Item1);
                    data.Add(pair.Item2);
                }
                dataDics.Add(data);
                if (tableOnly) continue;
                // 画布里已有同名层 ⇒ 本梳整块不参与重建（用户 2026-12-18 定口径）。
                // 旧写法即便层已存在，也要先算一遍 CreateOneComb 和 totalBmpWidth 个 CombPathItem，
                // 再靠下面两处 `FirstOrDefault(x => x.Name == name[i]) == null` 把成果丢掉——纯浪费；
                // 更要紧的是那两处守卫比的是原始名，JB3.1 与 JB3-1 会被当成两层，于是同一把梳能叠出两层。
                // 这里按归一化名跳过，既省下重算，也堵掉重名叠层。改表之后画布另有通路刷新：
                // 本窗「应用」按钮 L686-693 写 xCombTrack 并 UpdateConnectComb 重绘，MainWindow L19339-19340 同理，
                // 所以不必在这里为已存在的层重算几何。
                string normalizedName = name[i].ToUpper().Replace('.', '-');
                if (MainWindow.combCanvas.Any(x => !string.IsNullOrEmpty(x?.Name)
                    && x.Name.ToUpper().Replace('.', '-') == normalizedName)) continue;
                
                //if (MainWindow.ptnBarNum>0)
                {
                    StreamGeometry streamGeometry = MainWindow.CreateOneComb(listxCombTrack);
                    ObservableCollection<CombPathItem> pathList = new ObservableCollection<CombPathItem>();//横向重复
                    if (name[i].StartsWith("PB"))
                    {
                        pathList.Add(new CombPathItem()
                        {
                            PathGeo = streamGeometry,
                            Left = -i,
                            Color = MainWindow.combCanvas.Count
                        });
                    }
                    else
                    {
                        // 与 CreateConnectComb(MainWindow L7405-7414) 同式：PathList 必须按花宽铺满 totalBmpWidth 项。
                        // 【为什么必须填】本方法上方刚 combCanvas.Clear()，旧写法重建时只建了 xCombTrack、没建逐列节点，
                        // 每层 PathList.Count 直接归 0。但全代码库都把「每列一项」当不变量用：IsEmptyThreadingColumn 见
                        // Count==0 就返 false（整表再没空穿列）、CreateBasicComb 的 `x < PathList.Count` 守卫恒假（重铺也置不了
                        // 洞）、右键穿经/穿经平移同步都按下标写 PathGeo。于是「基本组织页点确定/应用」一趟（RebuildLapping →
                        // GetLappingData → 本方法）就把手工一穿一空和默认空穿全冲掉，非要重开工程才恢复。
                        // 空穿记录不存在 combCanvas 里，而在下方节点阵列 basicCombSelects 的 Color==200 上（CreateBasicComb
                        // L7288 与右键空穿 L7848 都写那里），所以这里按同名层把它镜像回来，与 UpdateConnectComb L8001 同判据。
                        int sourceLayer = FindBasicCombSelectLayer(name[i]);
                        var sourcePathList = (sourceLayer >= 0 && sourceLayer < MainWindow.basicCombSelects.Count)
                            ? MainWindow.basicCombSelects[sourceLayer]?.PathList : null;
                        bool canMirror = sourcePathList != null
                            && sourcePathList.Count == MainWindow.totalBmpWidth && MainWindow.totalBmpWidth > 0;
                        for (int index = 0; index < MainWindow.totalBmpWidth; index++)
                        {
                            bool isEmptyColumn = canMirror
                                && sourcePathList[MainWindow.totalBmpWidth - index - 1].Color == 200;
                            pathList.Add(new CombPathItem()
                            {
                                PathGeo = isEmptyColumn ? null : streamGeometry,
                                Left = -index + 1,
                                Color = MainWindow.combCanvas.Count
                            });
                        }
                    }
                    //IsShow = MainWindow.kmoELFile.CombSet.combActive;
                    // 旧 combCanvas 已有同名层：保留旧 xCombTrack（手改值），只重建几何/颜色
                    var oldLayer = oldCanvas.FirstOrDefault(x => x.Name == name[i]);
                    if (!colExistsInOld && oldLayer != null && oldLayer.xCombTrack != null && oldLayer.xCombTrack.Count > 0)
                        listxCombTrack = oldLayer.xCombTrack;
                    // 层色跟 xCombTrack 一起沿用旧层，不再现掷随机数。旧写法是
                    // Color.FromRgb(random.Next(255), random.Next(255), random.Next(255))，而上方刚 combCanvas.Clear()，
                    // 于是每跑一趟 ShowData（开工程、基本组织页点确定/应用、垫纱数码刷新）整片梳子的颜色就换一套——
                    // 彩色点的颜色 = combCanvas[行的 Color].combColor，画面上就是“点变色”。
                    // 用户 2026-12-17 报“改机型显示保存后颜色变了”，[CombColor] 取证显示两次保存之间 7 个层色全变、
                    // alpha 恒为 FF（FromRgb 的签名；MaterialToColor 的 alpha 是 150），病灶就在本行，不在机型参数保存链上。
                    // 确实没有旧层（首次建层）才按梳序取原料色，与 CreateConnectComb L8310/L8362 同口径，保证同一次会话内不漂。
                    Color color = (oldLayer != null && !oldLayer.combColor.Equals(default(Color)))
                        ? oldLayer.combColor
                        : new ClsSimulation2D().MaterialToColor(((char)(i + 65)).ToString(), MainWindow);
                    if (MainWindow.combCanvas.FirstOrDefault(x => x.Name == name[i]) == null && IsShow[i] == 1)
                    {
                        var combCanvasPathList = (new CombLayerItem() { PathList = pathList, xCombTrack = listxCombTrack, combColor = color, lappingOffset = 0, Name = name[i], streamGeometry = streamGeometry });//添加到显示线条
                        // 按梳序插位而不是 Add 到末尾，否则被撤过层的梳会排到最后一行（理由见 InsertCombLayerByOrder）
                        InsertCombLayerByOrder(MainWindow.combCanvas, name, i, combCanvasPathList);
                        insertedCombLayers++;
                    }
                    if (MainWindow.combCanvas.FirstOrDefault(x => x.Name == name[i]) == null && IsShow[i] == 0)
                    {
                        var combCanvasPathList = (new CombLayerItem() { PathList = null, xCombTrack = listxCombTrack, combColor = color, lappingOffset = 0, Name = name[i], streamGeometry = streamGeometry, layerIsSHow = false });//添加到显示线条（IsShow=0：该梳无穿经，跟着关掉下方彩色圆点开关；默认已是 true，垫纱线/效应/仿真不读这个字段）
                        InsertCombLayerByOrder(MainWindow.combCanvas, name, i, combCanvasPathList);
                        insertedCombLayers++;
                    }
                }
                // 插过层就必须按新层序重刷两集合的色号：上面建层时项的 Color 写的是“当时的 combCanvas.Count”，
                // 插队之后它后面那些层的项色号整体错位，不刷就会串到邻梳颜色（RestampColorIndices 按层下标/梳名重算）。
                if (insertedCombLayers > 0) MainWindow.RestampCombLayerColors();
            }//先创建列
            // RowFilter 引用 LapRowIdx 列对象；复用表时只调整辅助列的位置。
            var columns = lappingdataTable.Columns;
            var backColor = columns["BackColor"] ?? columns.Add("BackColor", typeof(Color));
            var lapRowIdx = columns["LapRowIdx"] ?? columns.Add("LapRowIdx", typeof(int));
            lapRowIdx.SetOrdinal(columns.Count - 1);
            backColor.SetOrdinal(columns.Count - 2);
            // 复用旧表：先清空旧行（列结构已保留，行要按新 dataDics 重填），避免行重复累加
            if (reuseTable) lappingdataTable.Rows.Clear();
            for (int i = 0; i < dataDics[0].Count; i++)//行数
            {
                object[] obj = new object[dataDics.Count + 3];//序号 + 各梳列 + BackColor + 行号(LapRowIdx)
                obj[0] = GetRowIndexLabel(i);  // 序号：单针床 B1,F1,... 双针床 BB1,BF1,FB1,FF1,...
                for (int layer = 0; layer < dataDics.Count; layer ++ )
                {
                    if (dataDics[layer].Count< dataDics[0].Count) continue;		//待测试 是否循环长度不同
                    obj[layer+1] = string.Format("{0}", dataDics[layer][i]);    //不需要倒序输出dataDic.Count - layer
                }
                if (MainWindow.needleBedNum == 1)
                {
                    // 单针床：每2行=1横列，白/蓝交替
                    obj[obj.Length - 2] = (i % 2 == 0)
                        ? Color.FromRgb(255, 255, 255) : Color.FromRgb(218, 232, 247);
                }
                else
                {
                    // 双针床（无论有无VL/VeL）：每4行=1横列，白/白/蓝/蓝分组
                    obj[obj.Length - 2] = (i % 4 == 0 || i % 4 == 1)
                        ? Color.FromRgb(255, 255, 255) : Color.FromRgb(218, 232, 247);
                }
                obj[obj.Length - 1] = i; // 行号：供视图过滤，隐藏不显示
                lappingdataTable.Rows.Add(obj);
            }
            return lappingdataTable;
        }

        /// <summary>
        /// 根据行索引和针床数生成序号标签
        /// 单针床：每KG 2行 → B1, F1, B2, F2, ...
        /// 双针床：每KG 4行 → BB1, BF1, FB1, FF1, BB2, ...
        /// </summary>
        private string GetRowIndexLabel(int rowIndex)
        {
            if (MainWindow.needleBedNum == 1)
            {
                int kg = rowIndex / 2 + 1;
                return (rowIndex % 2 == 0 ? "B" : "F") + kg;
            }
            else
            {
                // 双针床（无论有无VL/VeL）：每4行=1横列 BB/BF/FB/FF
                int kg = rowIndex / 4 + 1;
                string[] labels = { "BB", "BF", "FB", "FF" };
                return labels[rowIndex % 4] + kg;
            }
        }

        //编辑表格实时显示
        private void LappingDataGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            var row = LappingDataGrid.ItemContainerGenerator.ContainerFromIndex(0) as DataGridRow;
            if (e.EditAction == DataGridEditAction.Commit)
            {
                TextBox textbox = e.EditingElement as TextBox;
                if(textbox.Text == "") return; 
                if (textbox.Text != MainWindow.LappingdataTable.Rows[e.Row.GetIndex()][e.Column.DisplayIndex].ToString())//如果有更改
                {
                    if (GetSeparateValue(textbox.Text, out int int1))//格式规范
                    {
                        MainWindow.LappingdataTable.Rows[e.Row.GetIndex()][e.Column.DisplayIndex] = textbox.Text;//替换原本表格
                    }
                    else
                        textbox.Text = MainWindow.LappingdataTable.Rows[e.Row.GetIndex()][e.Column.DisplayIndex].ToString();//换回原来的
                }
            }
        }
        //选择单元格自动填入下方
        private void LappingDataGrid_SelectedCellsChanged(object sender, SelectedCellsChangedEventArgs e)
        {
            if (LappingDataGrid.SelectedCells.Count < 1) return;
            var start = LappingDataGrid.SelectedCells[0];//左上角单元格
            var end = LappingDataGrid.SelectedCells[LappingDataGrid.SelectedCells.Count - 1];//右下角单元格

            ReplaceLayerTextBox.Text = CopyLayerTextBox.Text = start.Column.DisplayIndex.ToString();//自动填写起始列（第一列序号刚好对应0）
            ReplaceRowTextBox.Text = CopyRowTextBox.Text = (LappingDataGrid.Items.IndexOf(start.Item) + 1).ToString();//自动填写起始行
            LengthTextBox.Text = (LappingDataGrid.Items.IndexOf(end.Item) - LappingDataGrid.Items.IndexOf(start.Item) + 1).ToString();//自动填写长度
            string selectedColName = MainWindow.LappingdataTable.Columns[start.Column.DisplayIndex].ColumnName;
            // 序号列内部名为安全的 "RowNo"，回填本地化文案避免"GB No."框露出内部名
            GuideBarNumber.Text = selectedColName == "RowNo" ? (string)Application.Current.FindResource("Number") : selectedColName;
            // 勾选「最小循环」后点格子＝顺手把该列的最小循环吐到循环组织框
            FillMinLoopFromSelectedCell();
        }

        private void MinLoopAutoFillCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            // 先选中了格子再勾选的情形：勾上即时补一次，不要求用户再点一下
            FillMinLoopFromSelectedCell();
        }

        // 按当前选中单元格所在列，取该列自身的最小循环回填循环组织框；无循环时填占位文案。
        // 未勾选 / 无选中 / 序号列属于“不该联动”，直接返回不动框里原有内容。
        // 列下标沿用本窗既有口径：BackColor/LapRowIdx 在 AutoGeneratedColumns 里已 Cancel，不占 DisplayIndex，
        // 且它们排在表尾，所以可见列的 DisplayIndex 与 DataTable 列序一一对应。
        private void FillMinLoopFromSelectedCell()
        {
            if (MinLoopAutoFillCheckBox?.IsChecked != true) return;
            if (LappingDataGrid.SelectedCells.Count < 1) return;
            var dt = MainWindow.LappingdataTable;
            if (dt == null) return;
            int colIndex = LappingDataGrid.SelectedCells[0].Column.DisplayIndex;
            if (colIndex < 0 || colIndex >= dt.Columns.Count) return;
            if (dt.Columns[colIndex].ColumnName == "RowNo") return;

            string text = BuildColumnMinLoopText(colIndex);
            if (text.Length > 0)
            {
                NewLappingTextBox.Text = text;
                return;
            }
            // 该列确实没循环（凑不满两整循环，或本身不是严格周期）：按当前语言填“无最小循环”，
            // 而不是把几千行整列灌进框里。这段文案过不了 LappingTextInspect，随后点「替换」会报输入错误，属预期拦截。
            NewLappingTextBox.Text = (string)Application.Current.FindResource("NoMinLoop");
        }

        // 取指定梳列自身的最小循环，按循环组织框的口径输出（形如 "1-0/2-3//"）；找不到循环返回空串。
        // 候选周期 p 只要求：① 偶数（每 pair 占 2 行，奇数会把 pair 拦腰截断）；② ≤ 列高一半（不足两整循环不算循环）。
        // 这里故意不套 GetMinLoopRowCount 的「jacSignalRow 整数倍」约束：单梳链块可以短于一个信号行组
        // （如 JB 的 1-2/3-4/ 只 2 pair），套上会把真循环否掉。
        private string BuildColumnMinLoopText(int colIndex)
        {
            var dt = MainWindow.LappingdataTable;
            int total = dt.Rows.Count;
            if (total < 4) return "";                       // 不足两 pair，谈不上循环

            var vals = new string[total];
            for (int i = 0; i < total; i++) vals[i] = dt.Rows[i][colIndex].ToString();

            int period = 0;
            for (int p = 2; p <= total / 2; p += 2)
            {
                bool ok = true;
                for (int i = p; i < total && ok; i++)
                    if (!string.Equals(vals[i], vals[i % p], StringComparison.Ordinal)) ok = false;
                if (ok) { period = p; break; }
            }
            if (period == 0) return "";

            var blocks = new List<string>(period / 2);
            for (int i = 0; i + 1 < period; i += 2)
                blocks.Add(vals[i] + "-" + vals[i + 1]);
            return string.Join("/", blocks) + "//";         // 末尾双斜杠是循环结束符，LappingTextInspect 会剔掉
        }

        //检测文本框内容是否为正
        private bool PassingInspect(Grid groupGrid, TextBox exceptTextBox, bool shouldInt)
        {
            bool pass = true;
            try
            {
                foreach (var control in groupGrid.Children)
                {
                    if (!pass)
                        break;
                    if (control is TextBox)
                    {
                        if (control == exceptTextBox)
                        {
                            if (shouldInt)
                                int.Parse(((TextBox)control).Text);
                        }
                        else
                        {
                            if (int.Parse(((TextBox)control).Text) < 1)
                            {
                                pass = false;
                                break;
                            }
                        }
                    }
                    else if (control is UniformGrid)
                    {
                        foreach (var c in ((UniformGrid)control).Children)
                        {
                            if (!(control is TextBox)) continue;
                            if (control == exceptTextBox)
                            {
                                if (shouldInt)
                                    int.Parse(((TextBox)control).Text);
                            }
                            else
                            {
                                if (int.Parse(((TextBox)control).Text) < 1)
                                {
                                    pass = false;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                pass = false;
            }
            return pass;
        }

        //复制垫纱数码
        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            if (PassingInspect(CopyGroup, OffsetTextBox, true) == false)
            {
                MessageBox.Show((string)Application.Current.FindResource("InputError"), 
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            int copyX = int.Parse(CopyLayerTextBox.Text);
            int copyY = int.Parse(CopyRowTextBox.Text) - 1;
            int pasteX = int.Parse(PasteLayerTextBox.Text);
            int pasteY = int.Parse(PasteRowTextBox.Text) - 1;
            int length = int.Parse(LengthTextBox.Text);
            int repeat = int.Parse(RepeatCountTextBox.Text);
            int offset = int.Parse(OffsetTextBox.Text);
            // 贾卡(JB)垫纱只能从基本组织页面的链块修改：粘贴列若为 JB 拒绝并提示
            if (pasteX >= 0 && pasteX < MainWindow.LappingdataTable.Columns.Count &&
                MainWindow.LappingdataTable.Columns[pasteX].ColumnName != null &&
                MainWindow.LappingdataTable.Columns[pasteX].ColumnName.ToUpper().StartsWith("JB"))
            {
                MessageBox.Show((string)Application.Current.FindResource("JacLappingEditPrompt"),
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            int layer = MainWindow.combCanvas.Count - pasteX;

            if (copyX >= MainWindow.LappingdataTable.Rows.Count || pasteX >= MainWindow.LappingdataTable.Rows.Count)
            {
                MessageBox.Show("梳栉号超出梳栉总数。", (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            for (int i = 0; i < length * repeat; i++)//长度*循环
            {
                if (pasteY + i >= MainWindow.LappingdataTable.Rows.Count) break;

                if (offset.Equals(0))//若无偏移
                    MainWindow.LappingdataTable.Rows[pasteY + i][pasteX] = MainWindow.LappingdataTable.Rows[copyY + i % length][copyX];//修改表
                else//有偏移重新赋值到表
                {
                    GetSeparateValue(MainWindow.LappingdataTable.Rows[copyY + i % length][copyX].ToString(), out int st);
                    MainWindow.LappingdataTable.Rows[pasteY + i][pasteX] = string.Format("{0}", st + offset);//修改表
                }

                if (MainWindow.GroundEditorActive) continue;
                GetSeparateValue(MainWindow.LappingdataTable.Rows[pasteY + i][pasteX].ToString(), out int inti);
                int locationRow = (pasteY + i) / 2;
                int start = int.Parse(MainWindow.LappingdataTable.Rows[locationRow * 2][pasteX].ToString());
                int end = int.Parse(MainWindow.LappingdataTable.Rows[locationRow * 2 + 1][pasteX].ToString());
                MainWindow.combCanvas[layer].xCombTrack[pasteY + i] = (start, end);//更改源数据
            }
            if (!MainWindow.GroundEditorActive) MainWindow.UpdateConnectComb(layer, MainWindow.combCanvas[layer].xCombTrack);//重绘
        }
        //从字符串获取两个整数（包含负数）
        private bool GetSeparateValue(string text, out int int1)
        {
            bool success = true;
            int c;// 分隔符的索引
            try
            {
                // 1. 空值或空白字符串直接排除 
                if (string.IsNullOrWhiteSpace(text))
                {
                    c = 0;
                    success = false;
                }
                // 2. 尝试转换为 int 类型 
                else if (int.TryParse(text, out int number))
                {
                    // 3. 判断是否大于 0 
                    c = int.Parse(text);
                    success = true;
                }
                else 
                {
                    c = 0;
                    success = false;
                }
                int1 = c;
            }
            catch
            {
                int1 = 0;
                success = false;
            }
            return success;
        }
        // 链块对调：把循环组织输入框里按「/」分隔的链块以「一个横列」为单位整体倒序，组内顺序不动
        //（单针床 1-0/2-3// → 2-3/1-0//）。
        // 分组粒度随针床数：单针床每 2 行＝1 个条目（1-0）⇒ 1 条一组；双针床每 4 行＝2 个条目（3-4/4-4）⇒ 2 条一组。
        // 判据与本窗行号标签（needleBedNum==1 出 B/F、否则出 BB/BF/FB/FF）及 MainWindow 侧 minLoopPairs 单2/双4 同源：
        // LappingTextInspect 每个 a-b 拆 2 个整数按行落表，故倒序必须按横列整组搬，组内 B 床两行在前、F 床两行在后不能拆。
        // 末尾的斜杠组（// 循环结束符）原样保留；双针床下条目数为奇数＝循环体凑不满整列，按裁决不做任何改动。
        // 倒完由用户过目再点「替换」落表。
        private void SwapButton_Click(object sender, RoutedEventArgs e)
        {
            string text = NewLappingTextBox.Text ?? "";
            int tail = 0;
            while (tail < text.Length && text[text.Length - 1 - tail] == '/') tail++;
            string body = text.Substring(0, text.Length - tail);
            if (body.Length == 0) return;             //空输入或纯斜杠，无块可倒
            string[] blocks = body.Split('/');
            int group = MainWindow.needleBedNum == Global_BTYPE.BTYPE_DNB ? 2 : 1;  //双针床 2 条(4 数)一组，其余按 1 条一组
            if (blocks.Length % group != 0) return;   //双针床循环体不完整，原样不动
            string[] groups = new string[blocks.Length / group];
            for (int g = 0; g < groups.Length; g++)
                groups[g] = string.Join("/", blocks, blocks.Length - (g + 1) * group, group);   //从尾组起逐组取，组内保持原序
            NewLappingTextBox.Text = string.Join("/", groups) + new string('/', tail);
        }

        //判断垫纱数码长字符串输入的规范性
        private List<int> LappingTextInspect()
        {
            List<int> newLappings = new List<int>();
            try
            {
                string lappingText = NewLappingTextBox.Text;//长文本

                if (lappingText.Substring(lappingText.Length - 1, 1).Equals("/"))//去除两次末尾/
                    lappingText = lappingText.Substring(0, lappingText.Length - 1);
                if (lappingText.Substring(lappingText.Length - 1, 1).Equals("/"))
                    lappingText = lappingText.Substring(0, lappingText.Length - 1);

                string[] shorts = lappingText.Split('/');//按/分隔
                foreach (string str in shorts)
                {
                    string[] lap = str.Split('-');//按-分隔
                    newLappings.Add(int.Parse(lap[0]));
                    newLappings.Add(int.Parse(lap[1]));
                }
                return newLappings;
            }
            catch
            {
                return null;
            }
        }
        //替换垫纱数码
        private void ReplaceButton_Click(object sender, RoutedEventArgs e)
        {
            List<int> newLappings = LappingTextInspect();
            if (newLappings == null || PassingInspect(ReplaceGroup, NewLappingTextBox, false) == false)
            {
                MessageBox.Show((string)Application.Current.FindResource("InputError"), 
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            try
            {
                int replaceX = int.Parse(ReplaceLayerTextBox.Text);//替换列
                string columnName = MainWindow.LappingdataTable.Columns[replaceX].ColumnName;
                // 贾卡(JB)垫纱只能从基本组织页面的链块修改：替换目标列若为 JB 拒绝并提示
                if (columnName != null && columnName.ToUpper().StartsWith("JB"))
                {
                    MessageBox.Show((string)Application.Current.FindResource("JacLappingEditPrompt"),
                        (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                int replaceY = int.Parse(ReplaceRowTextBox.Text) - 1;//从第几行开始替换
                int repeat = int.Parse(ReplaceRepeatTextBox.Text);//循环次数
                int layer = replaceX - 1;
                for (int i = 0;i< MainWindow.combCanvas.Count;i++) 
                {
                    if (MainWindow.combCanvas[i].Name == columnName) 
                    {
                        layer = i;
                        break;
                    }
                }
                var combTrack = MainWindow.combCanvas[layer].xCombTrack;
                // 工艺上限 = 表单实际行数（花高，如双针床 FF868）；循环次数超出则自动截到表尾，铺满每一行（不受 xCombTrack 项数限制）
                int maxCount = Math.Max(0, MainWindow.LappingdataTable.Rows.Count - replaceY);
                long wanted = (long)newLappings.Count * repeat;
                int total = (int)Math.Min(wanted, maxCount);
                for (int i = 0; i < total; i++)
                {
                    int locationRow = (replaceY + i);//目标行
                    // 表格（导出/显示真值）无条件替换到花高上限
                    MainWindow.LappingdataTable.Rows[locationRow][replaceX] = newLappings[i % newLappings.Count];

                    if (MainWindow.GroundEditorActive) continue;
                    // 同步 xCombTrack 源数据：仅在其覆盖范围内更新；
                    // KMO 双针床 xCombTrack 项数可能少于表格行数/2，超出部分跳过（不影响表格替换完整）
                    int trackIdx = locationRow / 2;
                    if (trackIdx < combTrack.Count && locationRow % 2 == 0
                        && locationRow + 1 < MainWindow.LappingdataTable.Rows.Count)
                    {
                        int start = int.Parse(MainWindow.LappingdataTable.Rows[locationRow][replaceX].ToString());
                        int end = int.Parse(MainWindow.LappingdataTable.Rows[locationRow + 1][replaceX].ToString());
                        combTrack[trackIdx] = (start, end);//更改源数据
                    }
                }
                //MainWindow.UpdateConnectComb(layer, MainWindow.combCanvas[layer].xCombTrack);//重绘
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, (String)Application.Current.FindResource("ExError"));
                MessageBox.Show((string)Application.Current.FindResource("InputError"), 
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }

        internal bool GroundApplied { get; private set; }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            if (MainWindow.GroundEditorActive)
            {
                if (!LappingDataGrid.CommitEdit(DataGridEditingUnit.Cell, true) ||
                    !LappingDataGrid.CommitEdit(DataGridEditingUnit.Row, true)) return;
                if (!MainWindow.ApplyGroundLaps(true))
                {
                    MessageBox.Show(System.Threading.Thread.CurrentThread.CurrentUICulture.TwoLetterISOLanguageName == "en"
                        ? "Check the guide bar names and lapping pairs." : "请检查梳栉名称和垫纱数码是否成对且为整数。");
                    return;
                }
                GroundApplied = true;
                Close();
                return;
            }
            for (int i = 0; i < MainWindow.combCanvas.Count; i++)
                MainWindow.FixLappingOffset(i);

            List<(int, int)>[] connectLst = new List<(int, int)>[MainWindow.totalBmpWidth];
            if (MainWindow.limitLeftTop.X< MainWindow.totalBmpWidth&& MainWindow.limitLeftTop.Y< MainWindow.totalBmpHeight)//位图左顶点不在主界面内不需要画
            {
                // 列序为 [序号, comb1..combN, BackColor, LapRowIdx]：末两根均为隐藏辅助列，梳列止于 Columns.Count-2
                for (int j = 1; j < MainWindow.LappingdataTable.Columns.Count - 2; j++)//格式规范---末两列为着色/行号
                {
                    int layer = j - 1;
                    if (layer >= MainWindow.combCanvas.Count) break;
                    // 方案B（所有梳）：把编辑后的表回写到该梳 xCombTrack（= .zkp 落盘源 YarnDigital），确保保存捕获编辑；
                    // 重开由载入侧用 YarnDigital 还原（见 GetBasicCombPath 后的覆盖块）。取消不会走到这里，回滚天然成立。
                    MainWindow.combCanvas[layer].xCombTrack = MainWindow.GetpathList(MainWindow.LappingdataTable, layer);
                    #region 这部分只针对少梳的情况（更改少梳画法）
                    if (MainWindow.jacBarNum <= 0 && MainWindow.machine.GuideBars[layer].Show == 1)
                    {
                        StreamGeometry streamGeometry = new StreamGeometry();
                        streamGeometry = MainWindow.CreateOneComb(MainWindow.combCanvas[layer].xCombTrack);
                        MainWindow.combCanvas[layer].streamGeometry = streamGeometry;
                        MainWindow.UpdateConnectComb(layer, MainWindow.combCanvas[layer].xCombTrack);//重绘
                        Canvas.SetTop(MainWindow.PreCombSelectPath, layer * MainWindow.interScale - MainWindow.PreCombSelectPath.Height * 0.5);
                    }
                    #endregion
                }
                MainWindow.Simulation2D_Click(null, null);
            }
            //MainWindow.DoStep();//保存为步骤//更改垫纱数码不需要保存步骤
            this.Close();
        }
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            //if (changed)//如果改变
            //    MainWindow.FreshCurrentStep();//返回最新步骤结果
            MainWindow.LappingdataTable = copydataTable.Copy();
            this.Close();
        }
        private void LappingDataGrid_AutoGeneratedColumns(object sender, DataGridAutoGeneratingColumnEventArgs e)
        {
            // 用 PropertyName(=DataTable 列名=绑定路径)判定，勿用 Header：序号列绑定路径须为语言无关的安全名 "RowNo"
            string propertyName = e.PropertyName;
            // 隐藏内部辅助列：BackColor(着色) 与 LapRowIdx(视图过滤行号)
            if (propertyName == "BackColor" || propertyName == "LapRowIdx")
            {
                e.Cancel = true;
            }
            else
            {
                // 「使用=0」的梳不在本表出列（用户 2026-12-18 定）：只折叠列可见性，既不 e.Cancel 不生成列，
                // 也不从 DataTable 删列。原因：ShowData 里 obj[layer+1] 是按层序号填的，本窗又有多处拿
                // e.Column.DisplayIndex 直接索引 DataRow（L378/382/385/396/399），少一列就会让可见序号与
                // DataColumn 序号错开一位，用户改的数当场写到邻梳列上；combCanvas 那边也必须继续为禁用梳
                // 建层，否则层数比 machine.GuideBars 少，IsCombMarkedUnused/原料字母那些按下标取数的地方
                // 会全体错一位（见 MainWindow L12922「全量形态」注释）。Collapsed 的列仍留在 Columns 集合里，
                // DisplayIndex 不变，上述索引一律不受影响；数据也照旧落盘，把「使用」改回 1 列就回来。
                // 判据取 IsCombUnusedByName（未命中机型表返回 false）而不用 IsCombHiddenByName：
                // 后者「不在机型表也算隐藏」，会连带吞掉 PB/VL 这类机型表里没有的附加列。
                if (MainWindow.IsCombUnusedByName(propertyName))
                    e.Column.Visibility = Visibility.Collapsed;
                // 序号列：绑定路径为安全名，表头单独回填本地化文案（中文"序号"/英文"No."）
                if (propertyName == "RowNo")
                    e.Column.Header = Application.Current.FindResource("Number");
                // 贾卡(JB)列只读：其垫纱数码只能从基本组织页面的链块修改，本窗口不开放逐格编辑
                if (propertyName != null && propertyName.ToUpper().StartsWith("JB"))
                    e.Column.IsReadOnly = true;
                // 所有可见列内容居中显示
                var centerStyle = new Style(typeof(TextBlock));
                centerStyle.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
                if (e.Column is DataGridBoundColumn boundCol)
                    boundCol.ElementStyle = centerStyle;
                // 列宽维持默认（表头/内容决定的固定宽度），不设 Star：
                // 窗口横向拉大时列不跟着变宽，右侧留填充区，与改前一致。
            }
        }

        // 「扩展至花高 / 缩至最小循环」切换态：false=当前按钮为"扩展至花高"，点击后铺满花高并切为"缩至最小循环"；true 反之
        private bool isExtendedToHeight = false;

        private void ExtendToHightButton_Click(object sender, RoutedEventArgs e)
        {
            // 纯视图切换：只改 LappingdataTable.DefaultView.RowFilter，绝不重建表 / 回写 combPaths / 污染导出。
            // 一个最小循环的行数由表格实际数据算出(与初始显示同口径)，不再用 combPaths[0] 的循环长度，
            // 以免把循环更长/已手工编辑的梳误截断。
            int loopRows = MainWindow.GetMinLoopRowCount(MainWindow.LappingdataTable);
            if (!isExtendedToHeight)
            {
                // 当前最小循环 → 扩展至花高：取消过滤，显示全部行
                MainWindow.LappingdataTable.DefaultView.RowFilter = "";
                isExtendedToHeight = true;
                ExtendToHightButton.Content = Application.Current.FindResource("ShrinkToMinLoop");
            }
            else
            {
                // 当前花高 → 缩至最小循环：只显示第一个循环的行
                MainWindow.LappingdataTable.DefaultView.RowFilter = loopRows > 0 ? $"LapRowIdx < {loopRows}" : "";
                isExtendedToHeight = false;
                ExtendToHightButton.Content = Application.Current.FindResource("ExtendToHight");
            }
            // RowFilter 变更后刷新视图（DefaultView 实例不变，无需重建列/重绑）
            LappingDataGrid.Items.Refresh();
        }
    }
    public class BindingProxy : Freezable
    {
        protected override Freezable CreateInstanceCore() => new BindingProxy();

        public object Data
        {
            get => GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        public static readonly DependencyProperty DataProperty =
            DependencyProperty.Register("Data", typeof(object), typeof(BindingProxy));
    }
}
