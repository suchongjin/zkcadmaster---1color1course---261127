using PatternWindow.Model;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarpKnittingCAD.Status;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// PatternMovePage.xaml 的交互逻辑
    /// </summary>
    public partial class PatternMovePage : Window
    {
        private MainWindow MainWindow;
        public SelectPatternItem selectPatternItem = new SelectPatternItem(); //替换原本的selectPatterns
        public DefaultPatternItem selectPattern = new DefaultPatternItem(); //选择显示/修改的pattern
        public int rectWidth;//用于保存主窗口传过来的矩形选取高宽
        public int rectHeight;
        private Point startPoint = new Point(0, 0);

        // ===== 快速覆盖一致性保障：取消时还原位图 + 应用时同步缓存 =====
        /// <summary>调用方在 ShowDialog 前赋值，标识本次覆盖所使用的组织库条目 Id。</summary>
        public long CoverPatternId;
        private bool _applied;                       // ApplyButton_Click 置 true
        private int[] _origPixels;                   // CoverPattern 时快照，取消则还原
        private int _origW, _origH;

        //public CheckBox checkBox = new CheckBox();
        public PatternMovePage(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            this.Owner = mainWindow;
            InitializeComponent();
            //checkBox = mainWindow.patternWindow.coverAll;
            selectPatternItem = mainWindow.patternWindow.selectPatternItem;
            selectPattern = mainWindow.patternWindow.selectPattern;
        }

        // ===== 方案A：组织覆盖预览期间对真实数据 colorDatas 的写入改为“暂存”，仅在“应用”时落库；取消/关闭整体丢弃 =====
        // 预览函数按 Parallel.ForEach 多单元格写入，用并发字典；键=线性索引 X + Y * totalBmpWidth，值=目标色号 key。
        private static System.Collections.Concurrent.ConcurrentDictionary<int, int> pendingCdWrites;

        // 逐块跨块铺（快速矩形/椭圆）专用暂存：外层键=分块序号 blockIndex，内层键=该块自身色号数组的线性索引 X+Y*块宽。
        // 与 pendingCdWrites 分开维护，通用(泛洪/单块)路径完全不受影响；仅“应用”时随 FlushPendingCdWrites 落库，取消/关闭整体丢弃。
        private static System.Collections.Concurrent.ConcurrentDictionary<int, System.Collections.Concurrent.ConcurrentDictionary<int, int>> _perBlockCdWrites;

        // 暂存某块某格的色号写入（不触碰真实数组）
        private static void SetPerBlockCd(int blockIndex, int localIdx, int key)
        {
            var outer = _perBlockCdWrites;
            if (outer == null) return;
            var inner = outer.GetOrAdd(blockIndex, _ => new System.Collections.Concurrent.ConcurrentDictionary<int, int>());
            inner[localIdx] = key;
        }

        // 安全取当前贾卡/样式的色号数组（口径照搬 MainWindow.IsPointColorProtected 里的逐层校验）：
        // colorDatas 是 List<int[]>[JAC_COUNT]，开新档/关档时被重建为全 null 元素，而 currentJacStyleIndex
        // 会随针床图/提点工艺拆分前后变化，两者一度对不上号；裸写 colorDatas[sele][style] 就是 NRE / 越界。
        private static int[] ResolveColorData(MainWindow mw)
        {
            var all = mw.colorDatas;
            if (all == null) return null;
            int sele = mw.seleJacIndex;
            if (sele < 0 || sele >= all.Length) return null;
            var styles = all[sele];
            if (styles == null) return null;
            int style = mw.currentJacStyleIndex;
            if (style < 0 || style >= styles.Count) return null;
            return styles[style];
        }

        // 某单元格“当前应视为”的色号：优先本会话暂存，否则取真实数组原值（与旧“即时写 colorDataArr”的读取结果一致）
        // 越界一律当作“无色号信息”(-1) 而不抛异常：本方法跑在预览内层的 Parallel 逐像素循环里，
        // 一处抛出就会让整次覆盖半途而废——预览只画了一半、真实层里还留着没被替换掉的临时单色矩形（实测偶发故障）。
        // -1 不是合法色号，后面的按色保护判定自然不命中；奇/偶保护只依赖索引，不受影响。
        private static int CdValue(int linearIdx, int[] colorDataArr)
        {
            var p = pendingCdWrites;
            if (p != null && p.TryGetValue(linearIdx, out int v)) return v;
            if (colorDataArr == null || (uint)linearIdx >= (uint)colorDataArr.Length) return -1;
            return colorDataArr[linearIdx];
        }

        // 暂存一次 colorDatas 写入（不触碰真实数组）
        private static void CdSet(int linearIdx, int key)
        {
            if (pendingCdWrites == null)
                pendingCdWrites = new System.Collections.Concurrent.ConcurrentDictionary<int, int>();
            pendingCdWrites[linearIdx] = key;
        }

        // 提交：把本会话暂存落回真实 colorDatas 数组（仅在“应用”时调用）
        private void FlushPendingCdWrites()
        {
            var p = pendingCdWrites;
            pendingCdWrites = null;
            if (p != null && p.Count > 0)
            {
                var arr = MainWindow.colorDatas?[MainWindow.seleJacIndex]?[MainWindow.currentJacStyleIndex];
                if (arr != null)
                    foreach (var kv in p)
                        if ((uint)kv.Key < (uint)arr.Length)
                            arr[kv.Key] = kv.Value;
            }
            // 逐块跨块铺：按分块序号写回各自 colorDatas[sele][blockIndex]（currentJacStyleIndex 只是其中一块，不能用单数组口径）
            var pb = _perBlockCdWrites;
            _perBlockCdWrites = null;
            if (pb != null && pb.Count > 0)
            {
                var list = MainWindow.colorDatas?[MainWindow.seleJacIndex];
                if (list != null)
                {
                    foreach (var bk in pb)
                    {
                        if (bk.Key < 0 || bk.Key >= list.Count) continue;
                        var barr = list[bk.Key];
                        if (barr == null) continue;
                        foreach (var kv in bk.Value)
                            if ((uint)kv.Key < (uint)barr.Length)
                                barr[kv.Key] = kv.Value;
                    }
                }
            }
        }

        // ===== “单元移动/翻转”六个按钮的共同前置 =====
        // 覆盖源位图可能为 null：CoverPattern 自己就写着“bitmapSource == null 就 continue”，也就是说空源是被允许的中间态
        // （快速覆盖勾选的组织后来被从组织库里删掉时，入口按 Id 反查就拿到 null）。而原先这六个处理程序直接
        // (WriteableBitmap) 强转并解引用，一旦空源/异类型源就抛出，且这条链上没有任何 try/catch——异常落到
        // App.DispatcherUnhandledException，用户看到的是“应用程序遇到致命错误”并被迫退出。
        // 这里统一取“可写的源位图”，取不到就什么也不做（只记一条警告），覆盖对话框本身仍可正常取消。
        private WriteableBitmap CoverSourceOrNone()
        {
            var src = selectPatternItem?.bitmapSource as WriteableBitmap;
            if (src == null)
                Serilog.Log.Warning("组织覆盖：当前无可用组织源（bitmapSource={Src}），已忽略本次单元移动/翻转",
                    selectPatternItem?.bitmapSource?.GetType().Name ?? "null");
            return src;
        }

        public void CoverPattern()
        {
            // 新会话开始：重置暂存，避免上一次未提交的写入残留
            pendingCdWrites = new System.Collections.Concurrent.ConcurrentDictionary<int, int>();
            _perBlockCdWrites = new System.Collections.Concurrent.ConcurrentDictionary<int, System.Collections.Concurrent.ConcurrentDictionary<int, int>>();
            MainWindow.patternWindow.applyDic.Clear();
            _applied = false;

            // 快照原始像素，供取消时还原 OffsetBitmap 造成的原地偏移
            var srcSnap = selectPatternItem?.bitmapSource as WriteableBitmap;
            if (srcSnap != null && srcSnap.PixelWidth > 0 && srcSnap.PixelHeight > 0)
            {
                _origW = srcSnap.PixelWidth;
                _origH = srcSnap.PixelHeight;
                _origPixels = new int[_origW * _origH];
                srcSnap.CopyPixels(_origPixels, _origW * 4, 0);
            }
            else
            {
                _origPixels = null;
            }

            if (MainWindow.patternWindow.allEmptyFlag) return;
            //把要替换的颜色记录下来
            for (int i = 0; i < MainWindow.patternWindow.colors.Count; i++)
            {
                //如果是生成的图片而不是空图片
                if (selectPatternItem.bitmapSource == null) continue;
                if (selectPatternItem.bitmapSource.GetType() == typeof(WriteableBitmap))
                    MainWindow.patternWindow.applyDic.Add(MainWindow.patternWindow.colors[i], selectPatternItem.bitmapSource);//颜色和对应花型
            }
            SetPatternToPreview();
            //默认焦点落在“应用”键（原先落在 UpMoveButton，需多一步才能回车提交）；
            //方向键移动预览靠 MoveGrid 的 ComponentCommands.CommandBinding，焦点在 ApplyButton 上照样冒泡触发，不受影响。
            ApplyButton.Focus();
        }
        
        //void SetPatternToPreviewMove()
        //{
        //  int selectStyleIndex = CustomConverter.LetterToInt(MainWindow.jacVarCanvas[0].Name) - 1;
        //  if (MainWindow.basicImages[MainWindow.seleJacIndex] == null) return;
        //  if (MainWindow.basicImages[MainWindow.seleJacIndex][selectStyleIndex] == null) return;

        //  if (startPoint.X > MainWindow.basicImages[MainWindow.seleJacIndex][selectStyleIndex].Width - rectWidth)
        //       startPoint.X = MainWindow.basicImages[MainWindow.seleJacIndex][selectStyleIndex].Width - rectWidth;
        // if (startPoint.Y > MainWindow.basicImages[MainWindow.seleJacIndex][selectStyleIndex].Height - rectHeight)
        //       startPoint.Y = MainWindow.basicImages[MainWindow.seleJacIndex][selectStyleIndex].Height - rectHeight;
        //   ReplaceColors(
        //      (WriteableBitmap)MainWindow.basicPreviewImages[MainWindow.seleJacIndex][selectStyleIndex],
        //      (WriteableBitmap)MainWindow.basicImages[MainWindow.seleJacIndex][selectStyleIndex],
        //      MainWindow.patternWindow.applyDic);
        //}

        //"组织覆盖"功能的预览渲染核心：把当前选定的花型按规则实时画到预览层 basicPreviewImages 上，让用户在真正应用前看到覆盖效果。
        //它是非破坏性的——只写预览层 basicPreviewImages，不动真实数据：basicImages 要等点"应用"时由 ApplyButton_Click 从预览层拷回去；
        //对每像素色号 colorDatas 的改动也只暂存到 pendingCdWrites，同样在"应用"时(FlushPendingCdWrites)才落库，取消/关闭则整体丢弃。
        //“覆盖全部(coverAll)”开关已移除：组织覆盖默认铺满整幅图中所有同色区域。
        private void SetPatternToPreview()
        {
            //MainWindow.changeDataPoint = new List<(int, int)>();
            //以下索引/强转原先全是裸的：jacVarCanvas 为空、分块数不够、块位图不是 WriteableBitmap 都会抛出，
            //而这些异常会一路跑到全局兜底（致命弹窗+退出）。本方法在“方向键/翻转”与“初次覆盖”都会被调，
            //统一在入口把“拿不到可写的预览块”当作“本次无预览”，不拿异常当控制流。
            if (MainWindow.jacVarCanvas == null || MainWindow.jacVarCanvas.Count == 0) return;
            if (MainWindow.patternWindow == null) return;
            int sele = MainWindow.seleJacIndex;
            if (sele < 0 || sele >= MainWindow.basicImages.Length) return;
            if (MainWindow.basicImages[sele] == null || MainWindow.basicPreviewImages[sele] == null) return;
            // 逐块跨块铺（快速矩形/椭圆）：走专用的多块渲染，不进入下方“首块 + 泛洪/几何掩码”单块口径。
            if (MainWindow.patternWindow.coverPerBlock)
            {
                SetPatternToPreviewPerBlock();
                return;
            }
            int selectStyleIndex = CustomConverter.LetterToInt(MainWindow.jacVarCanvas[0].Name) - 1;
            if (selectStyleIndex < 0) return;
            //预览层与真实层是分开的两个集合，扩展/收缩时两边数量可能不相等（与 ApplyButton_Click 用 BlockIterBound 钳位同一原因）
            if (selectStyleIndex >= MainWindow.basicImages[sele].Count
                || selectStyleIndex >= MainWindow.basicPreviewImages[sele].Count) return;
            if (MainWindow.basicImages[sele][selectStyleIndex] == null) return;
            WriteableBitmap previewBmp = MainWindow.basicPreviewImages[sele][selectStyleIndex] as WriteableBitmap;
            WriteableBitmap beforeBmp = MainWindow.basicImages[sele][selectStyleIndex] as WriteableBitmap;
            if (previewBmp == null || beforeBmp == null) return;

            //if (checkBox.IsChecked == true)
            //{
                CreatePatternPreview(previewBmp, beforeBmp, MainWindow.patternWindow.applyDic);
            //}
            //else if (checkBox.IsChecked == false)
            //{
            //    startPoint = new Point(MainWindow.visRectLeft, MainWindow.visRectTop);
            //    rectWidth = (int)MainWindow.VisibleSelectRectangle.Width;
            //    rectHeight = (int)MainWindow.VisibleSelectRectangle.Height;

            //    if (MainWindow.basicImages[MainWindow.seleJacIndex] == null) return;
            //    if (MainWindow.basicImages[MainWindow.seleJacIndex][selectStyleIndex] == null) return;
            //    CreatePatternPreviewRect(
            //        (WriteableBitmap)MainWindow.basicPreviewImages[MainWindow.seleJacIndex][selectStyleIndex],
            //        (WriteableBitmap)MainWindow.basicImages[MainWindow.seleJacIndex][selectStyleIndex],
            //        MainWindow.patternWindow.applyDic,
            //        startPoint,
            //        rectWidth,
            //        rectHeight);
            //}
        }

        // ===== 逐块跨块铺（仅 coverPerBlock=true：快速矩形/椭圆）=====
        // 把所选组织按“块原点局部相位”铺进形状途经的每一个分块预览位图：
        // ①对每块用块自身尺寸/色号数组（colorDatas[sele][blockIndex]，stride=块宽）单独渲染，平铺从块原点起 → 相位逐块重置，与 TryDrawQuickCoverLivePreview 一致；
        // ②落笔范围掩码：矩形取全局几何框平移到块内 (x-left)，椭圆用外接框在块内做 (x-m)²/a²+(y-n)²/b²≤1 判定；再叠加“原像素==临时覆盖色”，
        //   与既有 CreatePatternPreview 的落笔判据保持“形状∩同色∩未保护”同一集合（临时色由各块已画的 DrawMultiCanvas* 保证）；
        // ③色号回写进 _perBlockCdWrites（分块感知），仅“应用”时落库。
        private void SetPatternToPreviewPerBlock()
        {
            var pw = MainWindow.patternWindow;
            var patterns = pw.applyDic;
            if (patterns == null || patterns.Count == 0) return;
            int sele = MainWindow.seleJacIndex;
            if (sele < 0 || sele >= MainWindow.basicImages.Length) return;
            if (MainWindow.basicImages[sele] == null || MainWindow.basicPreviewImages[sele] == null) return;
            if (MainWindow.jacVarCanvas == null || MainWindow.jacVarCanvas.Count == 0) return;
            var reals = MainWindow.basicImages[sele];
            var previews = MainWindow.basicPreviewImages[sele];
            var cdList = MainWindow.colorDatas?[sele];
            if (reals == null || previews == null) return;

            Rect g = pw.coverGeometricRect;
            if (g == System.Windows.Rect.Empty) return;
            int gxMin = (int)g.X;
            int gyMin = (int)g.Y;
            int gxMax = (int)g.Right - 1;    // Rect.Right=X+Width，闭区间右界取 -1，与 BeginRectangleCover/BeginEllipseCover 的 inclusive 边界一致
            int gyMax = (int)g.Bottom - 1;
            if (gxMax <= gxMin || gyMax <= gyMin) return;
            bool isEllipse = pw.coverShapeEllipse;

            // 关键：按 canvas 逐项(幅/重复项)推进，同一分块位图会被多幅共用（见 UpdateCanvas）。跨幅形状在 DrawMultiCanvas*
            // 里被拆进同一张位图的多个本地段，只有逐项铺 mask 才能把接缝外那幅的段也覆盖到，否则残留单色。
            // left 累加口径与 TryDrawQuickCoverLivePreview / DrawMultiCanvasRectangle 逐字一致（(int)ImageSource.Width）。
            int left = 0;
            for (int i = 0; i < MainWindow.jacVarCanvas.Count; i++)
            {
                var it = MainWindow.jacVarCanvas[i];
                if (it == null || it.ImageSource == null) continue;
                int itemW = (int)it.ImageSource.Width;
                int blockIndex = it.Index;
                if (blockIndex < 0 || blockIndex >= reals.Count || blockIndex >= previews.Count) { left += itemW; continue; }
                WriteableBitmap beforeBmp = reals[blockIndex] as WriteableBitmap;
                WriteableBitmap previewBmp = previews[blockIndex] as WriteableBitmap;
                int[] colorDataArr = (cdList != null && blockIndex < cdList.Count) ? cdList[blockIndex] : null;
                if (beforeBmp == null || previewBmp == null || colorDataArr == null) { left += itemW; continue; }
                int width = beforeBmp.PixelWidth, height = beforeBmp.PixelHeight;

                byte[] mask = BuildBlockShapeMask(gxMin, gxMax, gyMin, gyMax, left, width, height, isEllipse);
                left += itemW;
                if (mask == null) continue;  // 本幅与形状无交集

                CreatePatternPreviewForBlock(previewBmp, beforeBmp, patterns, colorDataArr, mask, blockIndex);
            }
        }

        // 构造某块内的形状掩码（块内局部坐标）：全局形状 [gxMin..gxMax]×[gyMin..gyMax] 平移 -blockLeft（Y 跨块共用）。
        // 与 TryDrawQuickCoverLivePreview 的钳位/公式逐字同口径：椭圆用未钳边的块内原始边界推 a/b/m/n。返回 null 表示本块无交集。
        private static byte[] BuildBlockShapeMask(int gxMin, int gxMax, int gyMin, int gyMax, int blockLeft, int width, int height, bool isEllipse)
        {
            int loXmin = gxMin - blockLeft, loXmax = gxMax - blockLeft;
            int xMin = Math.Max(0, loXmin), xMax = Math.Min(width - 1, loXmax);
            int yMin = Math.Max(0, gyMin), yMax = Math.Min(height - 1, gyMax);
            if (xMax < xMin || yMax < yMin) return null;
            byte[] mask = new byte[width * height];
            if (!isEllipse)
            {
                for (int y = yMin; y <= yMax; y++)
                    for (int x = xMin; x <= xMax; x++)
                        mask[y * width + x] = 1;
            }
            else
            {
                double a = (loXmax - loXmin) * 0.5, b = (gyMax - gyMin) * 0.5;
                double m = (loXmax + loXmin) * 0.5, n = (gyMax + gyMin) * 0.5;
                if (a <= 0 || b <= 0) return null;
                double a2 = a * a, b2 = b * b;
                for (int y = yMin; y <= yMax; y++)
                {
                    double dy = y - n;
                    for (int x = xMin; x <= xMax; x++)
                    {
                        double dx = x - m;
                        if (dx * dx / a2 + dy * dy / b2 > 1) continue;   // 与 DrawSolidEllipsePointer 同式：边界(=1)保留
                        mask[y * width + x] = 1;
                    }
                }
            }
            return mask;
        }

        // 单块渲染核心：把平铺整图 bitmap 中与掩码/同色/未保护都命中的像素写进本块预览位图，色号暂存到 _perBlockCdWrites[blockIndex]。
        // 判据与 CreatePatternPreview 逐字一致，仅把“色号数组/写入桶”换成块感知版本（colorDataArr 由调用方按块传入）。
        private static void CreatePatternPreviewForBlock(WriteableBitmap writeableBitmap, WriteableBitmap beforeBitmap,
            Dictionary<Color, BitmapSource> patterns, int[] colorDataArr, byte[] regionMask, int blockIndex)
        {
            MainWindow mainWindow = Application.Current.MainWindow as MainWindow;
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;
            WriteableBitmap bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            int tw = mainWindow.totalBmpWidth, th = mainWindow.totalBmpHeight;
            int cdStride = width;   // 该块色号数组以块自身宽度为 stride（RecordColorToArray 按 width*height 分配）

            var colorToKey = BuildColorToKey(mainWindow);
            var pf = GetParityFlags(mainWindow);
            bool pNone = pf.none, pOddCol = pf.oddCol, pEvenCol = pf.evenCol, pOddRow = pf.oddRow, pEvenRow = pf.evenRow;
            var protColorSet = mainWindow.colorProtectionValue != null ? new HashSet<int>(mainWindow.colorProtectionValue) : new HashSet<int>();
            bool IsProtected(int colorData, int X, int Y, int cdIdx)
            {
                if (pNone) return false;
                int col, rw;
                if (cdStride == tw || tw <= 0) { col = tw - X; rw = th - Y; }
                else
                {
                    int v = tw * th - cdIdx;
                    if (v % tw == 0) { rw = v / tw; col = tw; }
                    else { rw = v / tw + 1; col = v % tw; }
                }
                bool colOdd = (col & 1) != 0, rwOdd = (rw & 1) != 0;
                if ((pOddCol && colOdd) || (pEvenCol && !colOdd) || (pOddRow && rwOdd) || (pEvenRow && !rwOdd)) return true;
                return protColorSet.Contains(colorData);
            }

            try
            {
                writeableBitmap.Lock();
                for (int i = 0; i < patterns.Count; i++)
                {
                    TileImage(bitmap, patterns.ElementAt(i).Value);   // 从块原点平铺 → 逐块局部相位
                    int stride = writeableBitmap.BackBufferStride;
                    uint colorPacked = PackColor(patterns.ElementAt(i).Key);
                    unsafe
                    {
                        byte* pBuff = (byte*)writeableBitmap.BackBuffer.ToPointer();
                        byte* pBuffN = (byte*)bitmap.BackBuffer.ToPointer();
                        byte* pBuffB = (byte*)beforeBitmap.BackBuffer.ToPointer();
                        Parallel.ForEach(Partitioner.Create(0, height), (H) =>
                        {
                            for (int Y = H.Item1; Y < H.Item2; Y++)
                            {
                                for (int X = 0; X < width; X++)
                                {
                                    if (regionMask[Y * width + X] == 0) continue;
                                    int cdIdx = X + Y * cdStride;
                                    int curCd = (cdIdx >= 0 && cdIdx < colorDataArr.Length) ? colorDataArr[cdIdx] : -1;
                                    if (IsProtected(curCd, X, Y, cdIdx)) continue;
                                    int index = 4 * X + (Y * stride);
                                    if (((uint)(pBuffB[index + 3] << 24 | pBuffB[index + 2] << 16 | pBuffB[index + 1] << 8 | pBuffB[index])) == colorPacked)
                                    {
                                        pBuff[index] = pBuffN[index];
                                        pBuff[index + 1] = pBuffN[index + 1];
                                        pBuff[index + 2] = pBuffN[index + 2];
                                        pBuff[index + 3] = pBuffN[index + 3];
                                        uint tPacked = (uint)(pBuffN[index + 3] << 24 | pBuffN[index + 2] << 16 | pBuffN[index + 1] << 8 | pBuffN[index]);
                                        colorToKey.TryGetValue(tPacked, out int key);
                                        SetPerBlockCd(blockIndex, cdIdx, key);
                                    }
                                }
                            }
                        });
                    }
                    writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));
                }
            }
            finally
            {
                writeableBitmap.Unlock();
            }
        }

        private void ApplyButton_Click(object sender, RoutedEventArgs e)
        {
            /*
            //镂空部分忽略，印到原图
            DrawMethods.CopyRectangleRegion(0, 0, totalViewBitmap, totalPreviewBitmap, true);
            ImageProcessing.SplitTotalToIt(totalViewBitmap, MainWindow.jacVarCanvas);
            foreach (var preview in MainWindow.basicPreviewImages[MainWindow.seleJacIndex])
            {
                if (preview != null)
                    DrawMethods.ClearToColor((WriteableBitmap)preview, Colors.Transparent);
            }
            */
            for (int index = 0; index < MainWindow.basicImages.Length; index++)
            {
                if (MainWindow.basicImages[index] == null) continue;
                // 上界钳到预览层自身 Count（钳位语义见 MainWindow.BlockIterBound）
                for (int i = 0; i < MainWindow.BlockIterBound(MainWindow.basicImages[index].Count, MainWindow.basicPreviewImages[index].Count); i++)
                {
                    if (MainWindow.basicImages[index][i] == null) continue;
                    //MainWindow.basicImages[index][i]= MainWindow.basicPreviewImages[index][i];
                    DrawMethods.CopyRectangleRegion(0, 0, (WriteableBitmap)MainWindow.basicImages[index][i], (BitmapSource)MainWindow.basicPreviewImages[index][i], true);
                    DrawMethods.ClearToColor((WriteableBitmap)MainWindow.basicPreviewImages[index][i], Colors.Transparent);
                }
            }

            // 提交预览期间暂存的 colorDatas 写入（预览阶段刻意不改真实数据，仅“应用”时才落库）
            FlushPendingCdWrites();
            MainWindow.DoStep();
            MainWindow.JacCombCanvasAll[MainWindow.seleJacIndex][MainWindow.currentJacStyleIndex] = null;
            MainWindow.CreateConnectJacCombNew();//组织覆盖
            
            // 覆盖已落地到原图：当前作用域的 _confirmed（含锚点掩码）引用的旧色号/位置已失效，
            // 不清除会导致下次打开组织覆盖面板时副本预览用旧掩码铺贴，覆盖换色等后续修改的结果。
            MainWindow.CurrentCoverScope().Clear();

            // 同步快速覆盖缓存：保证 patternWindow 关闭后 ResolveQuickCoverSource 回退到 _coverPatternUnitCache 时拿到已偏移版本
            _applied = true;
            if (CoverPatternId > 0 && selectPatternItem?.bitmapSource != null)
                MainWindow.UpdateCoverPatternUnitCache(CoverPatternId, selectPatternItem.bitmapSource);

            //MainWindow.currColorDic.Clear();
            // 关闭后的清预览 / 恢复主窗口 / 清选择 UI 等善后统一在 Window_Closing 处理，避免与本处重复执行
            this.Close();
        }

        private void CancelButton2_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        } 
        private void UpMoveButton_Click(object sender, RoutedEventArgs e)
        {
            var coverSource = CoverSourceOrNone();
            if (coverSource == null) return;
            DrawMethods.OffsetBitmap(coverSource, "up");
            //if (checkBox.IsChecked == true)
            //{
                SetPatternToPreview();
            //}
            //else
            //{
            //    SetPatternToPreviewMove();
            //}
        }

        private void DownMoveButton_Click(object sender, RoutedEventArgs e)
        {
            var coverSource = CoverSourceOrNone();
            if (coverSource == null) return;
            DrawMethods.OffsetBitmap(coverSource, "down");
            //if (checkBox.IsChecked == true)
            //{
                SetPatternToPreview();
            //}
            //else
            //{
            //    SetPatternToPreviewMove();
            //}
        }

        private void LeftMoveButton_Click(object sender, RoutedEventArgs e)
        {
            var coverSource = CoverSourceOrNone();
            if (coverSource == null) return;
            DrawMethods.OffsetBitmap(coverSource, "left");
            //if (checkBox.IsChecked == true)
            //{
                SetPatternToPreview();
            //}
            //else
            //{
            //    SetPatternToPreviewMove();
            //}
        }

        private void RightMoveButton_Click(object sender, RoutedEventArgs e)
        {
            var coverSource = CoverSourceOrNone();
            if (coverSource == null) return;
            DrawMethods.OffsetBitmap(coverSource, "right");
            //if (checkBox.IsChecked == true)
            //{
                SetPatternToPreview();
            //}
            //else
            //{
            //    SetPatternToPreviewMove();
            //}
        }
        private void HorizontalFlip_Click(object sender, RoutedEventArgs e)
        {
            var coverSource = CoverSourceOrNone();
            if (coverSource == null) return;
            ImageProcessing.FlipImage(coverSource, true, false);
            //if (checkBox.IsChecked == true)
            //{
                SetPatternToPreview();
            //}
            //else
            //{
            //    SetPatternToPreviewMove();
            //}
        }

        private void VerticalFlip_Click(object sender, RoutedEventArgs e)
        {
            var coverSource = CoverSourceOrNone();
            if (coverSource == null) return;
            ImageProcessing.FlipImage(coverSource, false, false);
            //if (checkBox.IsChecked == true)
            //{
                SetPatternToPreview();
            //}
            //else
            //{
            //    SetPatternToPreviewMove();
            //}
        }

        //创建图案预览
        public static void CreatePatternPreview(WriteableBitmap writeableBitmap, WriteableBitmap beforeBitmap, Dictionary<Color, BitmapSource> patterns)
        {
            MainWindow mainWindow = Application.Current.MainWindow as MainWindow;
            //writeableBitmap为预览层,beforeBitmap为基础背景层
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;
            //var ccurrentchangeDataPoint = new ConcurrentBag<(int, int)>();//内部计数器竞争导致元素存储位置错误
            //var ccurrentchangeColorDatas = new ConcurrentBag<(int, int)>();//内部计数器竞争导致元素存储位置错误需使用线程安全集合
            WriteableBitmap bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);//内存图（不做显示）

            // ===== 性能优化：预取颜色/保护判定所需数据，避免内层逐像素调用 IsColorProtection / LINQ FirstOrDefault =====
            int tw = mainWindow.totalBmpWidth;
            int th = mainWindow.totalBmpHeight;
            // 与 MainWindow.IsPointColorProtected 同口径的安全取表：分块列表为 null、或条数不够
            //（关档重置会把 colorDatas 重建为全 null 数组）都返回 null。
            // 原先这里是裸的 colorDatas[sele][style] 双索引，贾卡/样式索引不对号时直接 NRE 或越界。
            int[] colorDataArr = ResolveColorData(mainWindow);
            if (colorDataArr == null)
            {
                //取不出色号表就无法判定颜色保护，也无法回写色号：宁可本次不覆盖，也不能把“应被保护”的像素铺掉
                Serilog.Log.Warning("组织覆盖预览中止：当前贾卡/样式尚无色号表 jac={Jac} style={Style}",
                    mainWindow.seleJacIndex, mainWindow.currentJacStyleIndex);
                return;
            }
            // colorDatas[sele][style] 以“该分块位图自身宽度”为 stride 存放：RecordColorToArray 按 width*height 分配，
            // DrawSolidRectanglePointer/DrawSolidEllipsePointer 落笔时也一律用 writeableBitmap.PixelWidth 做 stride。
            // 而 totalBmpWidth 仅在“当前块即整幅”时与之相等：扩展态会把它改成 MainCanvasManager.Width（多块总宽）。
            // 用 tw 做 stride 时只要 tw > 块宽，Y*tw 就会在底部行推出数组末尾 → 内层 Parallel 抱 IndexOutOfRange。
            int cdStride = width;
            if (cdStride != tw)
                Serilog.Log.Warning("组织覆盖预览口径不一致：块宽={BlockW} totalBmpWidth={Tw} 块高={BlockH} totalBmpHeight={Th} jac={Jac} style={Style}",
                    width, tw, height, th, mainWindow.seleJacIndex, mainWindow.currentJacStyleIndex);

            var colorToKey = BuildColorToKey(mainWindow);
            var pf = GetParityFlags(mainWindow);
            bool pNone = pf.none, pOddCol = pf.oddCol, pEvenCol = pf.evenCol, pOddRow = pf.oddRow, pEvenRow = pf.evenRow;
            var protColorSet = mainWindow.colorProtectionValue != null ? new HashSet<int>(mainWindow.colorProtectionValue) : new HashSet<int>();
            // 与 ImageProcessing.IsColorProtection 语义完全一致的快速判定：该函数用 (width*height - index) 反推 row/column，
            // width/height 取总幅尺寸。常见态 cdStride==tw 时反推结果就是 column=tw-X、row=th-Y，与旧快判定逐位相同（零行为变化）；
            // 口径不一致时回到原式用 cdIdx 反推，保证与落笔判定同解。
            bool IsProtected(int colorData, int X, int Y, int cdIdx)
            {
                if (pNone) return false;
                int col, rw;
                if (cdStride == tw || tw <= 0)
                {
                    col = tw - X; rw = th - Y;
                }
                else
                {
                    int v = tw * th - cdIdx;
                    if (v % tw == 0) { rw = v / tw; col = tw; }
                    else { rw = v / tw + 1; col = v % tw; }
                }
                bool colOdd = (col & 1) != 0, rwOdd = (rw & 1) != 0;
                if ((pOddCol && colOdd) || (pEvenCol && !colOdd) || (pOddRow && rwOdd) || (pEvenRow && !rwOdd)) return true;
                return protColorSet.Contains(colorData);
            }

            // ===== 掩码限定落笔范围，两种模式：①本区域(种子同色泛洪)；②几何矩形(拖出的矩形框内全部落笔) =====
            // 掩码与落笔使用同一 width/stride，天然对齐
            byte[] regionMask = null;
            var maskWin = mainWindow.patternWindow;
            bool floodMode = maskWin != null && maskWin.coverRegionMode;
            bool rectMode = maskWin != null && !floodMode && maskWin.coverGeometricRect != System.Windows.Rect.Empty;
            // 注：rect 掩码不在本方法内消费置空——方向移动/翻转会在同一会话里反复重预览，置空会丢失限幅；
            // 统一在 Window_Closing（会话边界）回收。
            if (floodMode || rectMode)
            {
                regionMask = new byte[width * height];
                if (rectMode)
                {
                    // 纯几何判定不碰 colorDatas，天然规避多分块时按总宽取索引的口径问题
                    int rxMin = Math.Max(0, (int)maskWin.coverGeometricRect.X);
                    int ryMin = Math.Max(0, (int)maskWin.coverGeometricRect.Y);
                    int rxMax = Math.Min(width - 1, (int)maskWin.coverGeometricRect.Right);
                    int ryMax = Math.Min(height - 1, (int)maskWin.coverGeometricRect.Bottom);
                    for (int my = ryMin; my <= ryMax; my++)
                        for (int mx = rxMin; mx <= rxMax; mx++)
                            regionMask[my * width + mx] = 1;
                }
                else
                {
	                int seedX = (int)maskWin.coverSeedPoint.X;
	                int seedY = (int)maskWin.coverSeedPoint.Y;
	                int maskStride = writeableBitmap.BackBufferStride;
	                if (seedX >= 0 && seedX < width && seedY >= 0 && seedY < height)
	                {
	                    unsafe
	                    {
	                        byte* pSeed = (byte*)beforeBitmap.BackBuffer.ToPointer();
	                        int sIdx = 4 * seedX + (seedY * maskStride);
	                        Color seedColor = Color.FromArgb(pSeed[sIdx + 3], pSeed[sIdx + 2], pSeed[sIdx + 1], pSeed[sIdx]);

	                        bool BlockedAt(int x1, int y1)
	                        {
	                            int cdIdx = x1 + y1 * cdStride;
	                            return IsProtected(CdValue(cdIdx, colorDataArr), x1, y1, cdIdx);
	                        }

	                        // 与 FillInRegion 一致的四向泛洪：颜色保护会阻断连通，种子点同样需通过判定
	                        Stack<int> stackX = new Stack<int>();
	                        Stack<int> stackY = new Stack<int>();
	                        stackX.Push(seedX);
	                        stackY.Push(seedY);
	                        void TryVisit(int x1, int y1)
	                        {
	                            if (x1 < 0 || x1 >= width || y1 < 0 || y1 >= height) return;
	                            int mIdx = y1 * width + x1;
	                            if (regionMask[mIdx] != 0) return;               // 已访问
	                            if (BlockedAt(x1, y1)) return;                   // 颜色保护阻断
	                            int pIdx = 4 * x1 + (y1 * maskStride);
	                            Color cur = Color.FromArgb(pSeed[pIdx + 3], pSeed[pIdx + 2], pSeed[pIdx + 1], pSeed[pIdx]);
	                            if (cur != seedColor) return;                     // 非同色不连通
	                            regionMask[mIdx] = 1;
	                            stackX.Push(x1);
	                            stackY.Push(y1);
	                        }
	                        while (stackX.Count > 0)
	                        {
	                            int cx = stackX.Pop();
	                            int cy = stackY.Pop();
	                            TryVisit(cx, cy);
	                            TryVisit(cx + 1, cy);
	                            TryVisit(cx - 1, cy);
	                            TryVisit(cx, cy + 1);
	                            TryVisit(cx, cy - 1);
	                        }
	                    }
	                }
                }
            }

            try
            {
                writeableBitmap.Lock();
                for (int i = 0; i < patterns.Count; i++)
                {
                    TileImage(bitmap, patterns.ElementAt(i).Value);//平铺覆盖-->bitmap为得到跟位图大小一致的组织覆盖整图
                    int stride = writeableBitmap.BackBufferStride;
                    Color color = patterns.ElementAt(i).Key;
                    uint colorPacked = PackColor(color);
                    unsafe
                    {
                        byte* pBuff = (byte*)writeableBitmap.BackBuffer.ToPointer();//生成效果
                        byte* pBuffN = (byte*)bitmap.BackBuffer.ToPointer();//平铺整张
                        byte* pBuffB = (byte*)beforeBitmap.BackBuffer.ToPointer();//原图

                        Parallel.ForEach(Partitioner.Create(0, height), (H) =>
                        {
                            int X, Y;
                            for (Y = H.Item1; Y < H.Item2; Y++)
                            {
                                for (X = 0; X < width; X++)
                                {
                                    if (regionMask != null && regionMask[Y * width + X] == 0) continue; // 掩码限定：仅在连通区域/几何矩形内落笔

                                    int cdIdx = X + Y * cdStride;
                                    if (IsProtected(CdValue(cdIdx, colorDataArr), X, Y, cdIdx)) continue;
                                    int index = 4 * X + (Y * stride);
                                    if (((uint)(pBuffB[index + 3] << 24 | pBuffB[index + 2] << 16 | pBuffB[index + 1] << 8 | pBuffB[index])) == colorPacked)//原图符合颜色的区域（打包比较，免构造 Color）
                                    {
                                        pBuff[index] = pBuffN[index];//生成颜色为平铺颜色
                                        pBuff[index + 1] = pBuffN[index + 1];
                                        pBuff[index + 2] = pBuffN[index + 2];
                                        pBuff[index + 3] = pBuffN[index + 3];
                                        uint tPacked = (uint)(pBuffN[index + 3] << 24 | pBuffN[index + 2] << 16 | pBuffN[index + 1] << 8 | pBuffN[index]);
                                        colorToKey.TryGetValue(tPacked, out int key);
                                        CdSet(cdIdx, key);
                                    }
                                }
                            }
                        });
                    }
                    writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));// Specify the area of the bitmap that changed.
                }
            }
            finally
            {
                writeableBitmap.Unlock();// Release the back buffer and make it available for display.
            }
        }

        public static void CreatePatternPreviewRect(WriteableBitmap writeableBitmap, WriteableBitmap beforeBitmap, Dictionary<Color, BitmapSource> patterns, Point startPoint, int iwidth, int iheight)
        {
            MainWindow mainWindow = Application.Current.MainWindow as MainWindow;
            //writeableBitmap为预览层,beforeBitmap为基础背景层
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;
            WriteableBitmap bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);//内存图（不做显示）

            // ===== 性能优化：预取颜色/保护判定所需数据，避免内层逐像素调用 IsColorProtection / LINQ FirstOrDefault =====
            int tw = mainWindow.totalBmpWidth;
            int th = mainWindow.totalBmpHeight;
            int[] colorDataArr = ResolveColorData(mainWindow);
            if (colorDataArr == null)
            {
                //与 CreatePatternPreview 同口径：无色号表时无法判保护、也无法回写色号，本次不覆盖
                Serilog.Log.Warning("组织覆盖矩形预览中止：当前贾卡/样式尚无色号表 jac={Jac} style={Style}",
                    mainWindow.seleJacIndex, mainWindow.currentJacStyleIndex);
                return;
            }
            // 与 CreatePatternPreview 同口径：colorDatas 数组以分块自身宽度为 stride（详见那边注释）。
            int cdStride = width;
            var colorToKey = BuildColorToKey(mainWindow);
            var pf = GetParityFlags(mainWindow);
            bool pNone = pf.none, pOddCol = pf.oddCol, pEvenCol = pf.evenCol, pOddRow = pf.oddRow, pEvenRow = pf.evenRow;
            var protColorSet = mainWindow.colorProtectionValue != null ? new HashSet<int>(mainWindow.colorProtectionValue) : new HashSet<int>();
            bool IsProtected(int colorData, int X, int Y, int cdIdx)
            {
                if (pNone) return false;
                int col, rw;
                if (cdStride == tw || tw <= 0)
                {
                    col = tw - X; rw = th - Y;
                }
                else
                {
                    int v = tw * th - cdIdx;
                    if (v % tw == 0) { rw = v / tw; col = tw; }
                    else { rw = v / tw + 1; col = v % tw; }
                }
                bool colOdd = (col & 1) != 0, rwOdd = (rw & 1) != 0;
                if ((pOddCol && colOdd) || (pEvenCol && !colOdd) || (pOddRow && rwOdd) || (pEvenRow && !rwOdd)) return true;
                return protColorSet.Contains(colorData);
            }

            try
            {
                writeableBitmap.Lock();
                for (int i = 0; i < patterns.Count; i++)
                {
                    DrawMethods.TileImage(bitmap, patterns.ElementAt(i).Value);//平铺覆盖

                    int stride = writeableBitmap.BackBufferStride;
                    Color color = patterns.ElementAt(i).Key;
                    uint colorPacked = PackColor(color);
                    unsafe
                    {
                        byte* pBuff = (byte*)writeableBitmap.BackBuffer.ToPointer();//生成效果
                        byte* pBuffN = (byte*)bitmap.BackBuffer.ToPointer();//平铺整张
                        byte* pBuffB = (byte*)beforeBitmap.BackBuffer.ToPointer();//原图

                        Parallel.ForEach(Partitioner.Create(0 + (int)startPoint.Y, (int)startPoint.Y + iheight), (H) =>
                        {
                            int X, Y;

                            for (Y = H.Item1; Y < H.Item2; Y++)
                            {
                                for (X = 0 + (int)startPoint.X; X < (int)startPoint.X + iwidth; X++)
                                {
                                    int cdIdx = X + Y * cdStride;
                                    if (IsProtected(CdValue(cdIdx, colorDataArr), X, Y, cdIdx)) continue;
                                    int index = 4 * X + (Y * stride);
                                    if (((uint)(pBuffB[index + 3] << 24 | pBuffB[index + 2] << 16 | pBuffB[index + 1] << 8 | pBuffB[index])) == colorPacked)//原图符合颜色的区域（打包比较，免构造 Color）
                                    {
                                        pBuff[index] = pBuffN[index];//生成颜色为平铺颜色
                                        pBuff[index + 1] = pBuffN[index + 1];
                                        pBuff[index + 2] = pBuffN[index + 2];
                                        pBuff[index + 3] = pBuffN[index + 3];
                                        uint tPacked = (uint)(pBuffN[index + 3] << 24 | pBuffN[index + 2] << 16 | pBuffN[index + 1] << 8 | pBuffN[index]);
                                        colorToKey.TryGetValue(tPacked, out int key);
                                        CdSet(cdIdx, key);
                                    }
                                }
                            }
                        });
                    }
                    writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));// Specify the area of the bitmap that changed.
                }
            }
            finally
            {
                writeableBitmap.Unlock();// Release the back buffer and make it available for display.
            }
        }
        // 将 Color 打包为 BGRA 序 uint（A<<24|R<<16|G<<8|B），与缓冲区 index(+0=B,+1=G,+2=R,+3=A) 读取一致
        private static uint PackColor(Color c)
        {
            return (uint)((c.A << 24) | (c.R << 16) | (c.G << 8) | c.B);
        }

        // 预构建 颜色打包值 -> 标准色 key 的反查字典，替代逐像素 standardColorDic.FirstOrDefault 线性搜索。
        // TryAdd 保留首个 key，与原 FirstOrDefault 命中“首个匹配”一致；未命中时 TryGetValue 使 key 回落为 0，与原实现 default(Key).Key 一致。
        private static Dictionary<uint, int> BuildColorToKey(MainWindow mw)
        {
            var map = new Dictionary<uint, int>();
            var dic = mw.standardColorDic;
            if (dic != null)
            {
                foreach (var kv in dic)
                {
                    uint packed = PackColor(kv.Value);
                    if (!map.ContainsKey(packed)) map[packed] = kv.Key;//保留首个 key，等价 FirstOrDefault 命中首个匹配
                }
            }
            return map;
        }

        // 预计算奇偶保护开关（等价于 IsColorProtection 中对 oddEvenProtectionSetting 的遍历）。
        private static (bool none, bool oddCol, bool evenCol, bool oddRow, bool evenRow) GetParityFlags(MainWindow mw)
        {
            bool oddCol = false, evenCol = false, oddRow = false, evenRow = false;
            var set = mw.oddEvenProtectionSetting;
            if (set != null)
            {
                foreach (var s in set)
                {
                    if (s == "OddNeedleSetting") oddCol = true;
                    else if (s == "EvenNeedleSetting") evenCol = true;
                    else if (s == "OddCourseSetting") oddRow = true;
                    else if (s == "EvenCourseSetting") evenRow = true;
                }
            }
            bool none = !oddCol && !evenCol && !oddRow && !evenRow
                        && (mw.colorProtectionValue == null || mw.colorProtectionValue.Count == 0);
            return (none, oddCol, evenCol, oddRow, evenRow);
        }

        //平铺图案
        public static void TileImage(WriteableBitmap writeableBitmap, BitmapSource source)
        {
            if (source == null || source.PixelWidth <= 0 || source.PixelHeight <= 0) return;
            int dstW = writeableBitmap.PixelWidth, dstH = writeableBitmap.PixelHeight;
            int sw = source.PixelWidth, sh = source.PixelHeight;
            int bpp = source.Format.BitsPerPixel;
            int srcStride = (sw * bpp + 7) / 8;
            byte[] src = new byte[srcStride * sh];
            source.CopyPixels(src, srcStride, 0);//源像素只提取一次，后续各 tile 复用

            int xCycle = (int)Math.Ceiling((double)dstW / sw);
            int yCycle = (int)Math.Ceiling((double)dstH / sh);
            for (int yc = 0; yc < yCycle; yc++)
            {
                int top = yc * sh;
                int ch = Math.Min(sh, dstH - top);
                if (ch <= 0) continue;
                for (int xc = 0; xc < xCycle; xc++)
                {
                    int left = xc * sw;
                    int cw = Math.Min(sw, dstW - left);
                    if (cw <= 0) continue;
                    if (cw == sw && ch == sh)//整块平铺，直接写源缓冲，零裁剪拷贝
                    {
                        writeableBitmap.WritePixels(new Int32Rect(left, top, sw, sh), src, srcStride, 0);
                    }
                    else//右/下越界，仅裁剪该行/列一次
                    {
                        int wStride = (cw * bpp + 7) / 8;
                        byte[] dst = new byte[wStride * ch];
                        for (int r = 0; r < ch; r++)
                            Buffer.BlockCopy(src, r * srcStride, dst, r * wStride, wStride);
                        writeableBitmap.WritePixels(new Int32Rect(left, top, cw, ch), dst, wStride, 0);
                    }
                }
            }
        }

        private void ReplaceColors(WriteableBitmap originalBitmap, WriteableBitmap colorBlockBitmap, Dictionary<Color, BitmapSource> patterns)
        {
            // 替换指定区域的颜色
            int width = originalBitmap.PixelWidth;
            int height = originalBitmap.PixelHeight;
            originalBitmap.Lock();//预览图
            WriteableBitmap bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);//内存图（不做显示）用于组织平铺
            for (int i = 0; i < patterns.Count; i++)
            {
                DrawMethods.TileImage(bitmap, patterns.ElementAt(i).Value);//平铺覆盖
                int stride = originalBitmap.BackBufferStride;
                Color color = patterns.ElementAt(i).Key;//选中的在原图上要替换的颜色
                unsafe
                {
                    byte* pBuff = (byte*)originalBitmap.BackBuffer.ToPointer();//生成效果
                    byte* pBuffN = (byte*)bitmap.BackBuffer.ToPointer();//平铺整张
                    byte* pBuffB = (byte*)colorBlockBitmap.BackBuffer.ToPointer();//原图

                    // Parallel.ForEach(Partitioner.Create(0, height), (H) =>
                    // {
                    int X, Y;
                    // for (Y = H.Item1; Y < H.Item2; Y++)
                    for (Y = (int)startPoint.Y; Y < (int)startPoint.Y + rectHeight; Y++)
                    {
                        for (X = (int)startPoint.X; X < (int)startPoint.X + rectWidth; X++)
                        {
                            if (ImageProcessing.IsColorProtection(CdValue(X + Y * width, MainWindow.colorDatas[MainWindow.seleJacIndex][MainWindow.currentJacStyleIndex]), 
							    MainWindow.colorProtectionValue, X + Y * width, MainWindow.totalBmpWidth, MainWindow.totalBmpHeight, MainWindow.oddEvenProtectionSetting))
                            {
                                continue;
                            }
                            int index = 4 * X + (Y * stride);
                            if (Color.FromArgb(pBuffB[index + 3], pBuffB[index + 2], pBuffB[index + 1], pBuffB[index]) == color)//原图符合颜色的区域
                            {
                                pBuff[index] = pBuffN[index];//生成颜色为平铺颜色
                                pBuff[index + 1] = pBuffN[index + 1];
                                pBuff[index + 2] = pBuffN[index + 2];
                                pBuff[index + 3] = pBuffN[index + 3];
                                Color tagerColor = Color.FromArgb(pBuffN[index + 3], pBuffN[index + 2], pBuffN[index + 1], pBuffN[index]);
                                var key = MainWindow.standardColorDic.FirstOrDefault(pair => pair.Value == tagerColor).Key;
                                CdSet(X + Y * MainWindow.totalBmpWidth, key);
                            }
                        }
                    }
                    // });
                }
                originalBitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));// Specify the area of the bitmap that changed.
            }

            originalBitmap.Unlock();
        }

        public PatternMovePage()
        {
            InitializeComponent();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // 关闭时丢弃未提交的预览暂存：未点“应用”则 colorDatas 保持原值（取消 / 点X / 关软件均回到覆盖前）
            pendingCdWrites = null;
            _perBlockCdWrites = null;
        
            // 取消/关闭时还原 OffsetBitmap 对组织源位图的原地修改，避免残留偏移影响后续点绘
            if (!_applied && _origPixels != null)
            {
                var src = selectPatternItem?.bitmapSource as WriteableBitmap;
                if (src != null && src.PixelWidth == _origW && src.PixelHeight == _origH)
                    src.WritePixels(new Int32Rect(0, 0, _origW, _origH), _origPixels, _origW * 4, 0);
            }
            _origPixels = null;
        
            // 会话边界：回收矩形快速覆盖的几何限幅，防止泄漏给下一次其它覆盖路径（本会话内的重预览需要它，故不在预览里置空）
            if (MainWindow?.patternWindow != null)
            {
                MainWindow.patternWindow.coverGeometricRect = System.Windows.Rect.Empty;
                // 逐块跨块铺标志同为会话级信号，统一在此复位，避免泄漏给下一次通用覆盖入口（它们默认应为单块泛洪）。
                MainWindow.patternWindow.coverPerBlock = false;
                MainWindow.patternWindow.coverShapeEllipse = false;
            }
            // 关闭整个软件时，作为 Owner 的 MainWindow 会先行关闭；此时其拥有的本窗口才触发 Closing，
            // 若再对已关闭的 MainWindow 调用 Show/Activate 会抛 InvalidOperationException。
            // 因此仅在应用仍在运行、MainWindow 仍可显示时，才做清预览与恢复主窗口的动作。
            if (MainWindow == null || !MainWindow.IsLoaded)
                return;

            var previews = MainWindow.basicPreviewImages;
            int sele = MainWindow.seleJacIndex;
            if (previews != null && sele >= 0 && sele < previews.Length && previews[sele] != null)
            {
                foreach (var preview in previews[sele])
                {
                    if (preview != null)
                        DrawMethods.ClearToColor((WriteableBitmap)preview, Colors.Transparent);
                }
            }

            //MainWindow.Show();
            MainWindow.Activate();
            MainWindow.addPatternStateFlag = true;
            MainWindow.DragCnavasState(true);
            MainWindow.ClearSelectionUI(JacSelectMode.Rect, true);
        }
    }
}
