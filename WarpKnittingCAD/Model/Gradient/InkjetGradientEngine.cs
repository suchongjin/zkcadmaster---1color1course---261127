using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WarpKnittingCAD.Model.Gradient
{
    /// <summary>
    /// 喷墨渐变引擎：MainWindow.Gradient 的性能版实现，输出与迁移前逐分支对齐（含各处历史口径，未顺手"纠正"）。
    ///
    /// 迁移前每一格像素都要付一次这些固定开销，是"大图一点就卡"的根因：
    ///  • standardColorDic.FirstOrDefault 反查色号——每格对 64 项字典做一次线性扫描；
    ///  • colorDatas[贾卡][块][x + y*(int)jacImage.Width] 写色号——三层索引，且每格读一次 Width 依赖属性；
    ///  • 全局分支每格调一次 changeColors，内含一对 WriteableBitmap.Lock/Unlock；
    ///  • 连通域用 HashSet&lt;Point&gt; + Queue&lt;Point&gt;（每格 16 字节键、进出各一次哈希），百万级区域轻松吃掉数百 MB；
    ///  • "据边界渐变"的到边界距离是 O(区域格数 × 边界格数) 的双层循环，大图直接假死；
    ///  • 每格一次 Math.Pow / Math.Sin。
    ///
    /// 现在：色号、色号数组、行基址在循环外一次算好；连通域改成"字节掩码 + 扫描段"；边界距离改成
    /// "按列有序边界表 + 格内二分"（O(n log n)）；比率一律查表——线向按轴精确建表（零误差），
    /// 距离/区间向按 1/16384 量化（密度误差 &lt; 0.007，而落笔判定本身按 1/100 取整，误差远小于抖动粒度）；
    /// 格数够大时按行分带多核落笔（段与段的像素互不相交，色号数组同理，无共享写）。
    /// </summary>
    internal static unsafe class InkjetGradientEngine
    {
        /// <summary>量化查表分辨率（t∈[0,tMax] 的等分份数）</summary>
        private const int LUT_N = 16384;

        /// <summary>单次渐变格数超过该值才按行分带并行：小图线程调度开销大于收益</summary>
        private const int ParallelMinPixels = 200000;

        /// <summary>每格几何比例 t 的来源。只决定"t 从哪来"，同色过滤/保护/抖动落笔/写色号各模式共用一套。</summary>
        private enum FieldMode
        {
            /// <summary>t 只随 x 变：按 x 精确建表，索引 = x - OriginX</summary>
            AxisX,
            /// <summary>t 只随 y 变：按 y 精确建表，一行一个值</summary>
            AxisY,
            /// <summary>到外接框/整幅中心的距离：量化表</summary>
            Center,
            /// <summary>到同列最近边界点的距离：距离为整数，按距离精确建表</summary>
            BoundaryDistance,
            /// <summary>在本列纵向区间内的位置：量化表，锚点与缩放按 x 预置</summary>
            ColumnRange,
            /// <summary>在本行横向区间内的位置：量化表，锚点与缩放按 y 预置（一行一组）</summary>
            RowRange,
        }

        /// <summary>一次落笔所需的全部预置量（原先散在各分支循环体里逐格重算的东西）</summary>
        private sealed class Job
        {
            // 位图
            public byte* Ptr;
            public int Stride;
            public int Width, Height;
            // 落笔颜色（迁移前逐字节写 B/G/R/A，这里合成一次 4 字节写）
            public byte B, G, R, A;
            public uint Argb;
            /// <summary>迁移前"水波纹 + 据边界 + 线向"两处只写 B/G/R 不写 A，保留该口径</summary>
            public bool WriteAlpha = true;
            /// <summary>迁移前同上两处用 (int)(maxDensity*ratio) 截断密度，保留该口径</summary>
            public bool Truncate;
            public int MaxDensity;
            /// <summary>本遍在双向渐变里的序号（0/1），只参与抖动随机序列的行种子混合，
            /// 保证两遍图案不逐格对齐、且同一格的结果与线程数/分带方式无关。</summary>
            public int PassIndex;
            // 色号数据
            public int ColorKey;
            public int[] ColorData;
            /// <summary>迁移前写色号用 (int)jacImage.Width 作行跨</summary>
            public int DataStride;
            /// <summary>迁移前 changeColors 读保护色索引用 (int)writeableBitmap.Width 作行跨，与写色号并不同源，逐字保留</summary>
            public int ProtectStride;
            public bool SameStride;
            /// <summary>迁移前只有全局分支(changeColors)会先判 changeDataPoint.Contains；区域分支从不判，故仅在整幅分支置位</summary>
            public bool DataGuard;
            public List<(int, int)> ChangePoints;
            /// <summary>changeDataPoint 非空时把它一次性建成哈希集，替代迁移前每格一次的 List.Contains 线性扫描</summary>
            public HashSet<(int, int)> ChangePointSet;
            // 颜色保护（迁移前只有全局分支用；两项设置为空时保护恒假，逐格调用直接省掉）
            public bool Protection;
            public List<int> ProtectedColors;
            public List<string> OddEven;
            public int TotalW, TotalH;
            // 同色过滤（整幅分支且未勾"全局渐变"时，只处理与点击色相同的格）
            public bool TestColor;
            public uint TestBgr;
            /// <summary>基准色 alpha 非 255 时，迁移前的 Color.FromRgb 比对恒不相等 → 整幅不出图</summary>
            public bool TestNeverMatches;
            // 扫描段：待处理像素按行切成互不重叠的闭区间段
            public int[] RunY, RunX0, RunX1;
            public int RunCount;
            public long PixelCount;
            // 比率场
            public FieldMode Mode;
            public float[] Lut;
            public int OriginX, OriginY;
            public float Cx, Cy, InvDivisor, TScale;
            public int[] RangeAnchor;
            public float[] RangeScale;     // 带符号：t*LUT_N = (坐标 - 锚点) × Scale；0 表示该列/行区间长度为 0
            public int[] ColStart, ColEnd; // BoundaryDistance：每列边界 y 在 BoundaryYs 中的区间
            public int[] BoundaryYs;
            /// <summary>据边界+列向：迁移前把落笔与写色号都写在 range!=0 的 else 里，区间为 0 的列整格不动
            /// （行向无此口径，区间为 0 时比率取 1 并照常落笔）。</summary>
            public bool SkipFlagColumnZero;
        }

        /// <summary>同色连通域：字节掩码 + 扫描段 + 行/列极值</summary>
        private sealed class Region
        {
            public byte[] Mask;
            public int MinX, MaxX, MinY, MaxY;
            public int[] RunY, RunX0, RunX1;
            public int RunCount;
            public long PixelCount;
            public int[] RowMinX, RowMaxX, ColMinY, ColMaxY;
        }

        /// <summary>与原 Random.Next(100) 同分布（0..99 均匀）的轻量发生器。
        /// 原实现每格一次 Random 调用（十几条指令），是像素循环里仅次于查表的一项固定开销。
        /// xorshift32 + 取模，取模偏差量级 1e-8，远小于抖动噪声本身。</summary>
        private struct FastRand
        {
            private uint _s;
            public FastRand(uint seed) { _s = seed == 0 ? 0x9E3779B9u : seed; }
            public int Next100()
            {
                uint x = _s;
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
                _s = x;
                return (int)(x % 100u);
            }
        }

        /// <summary>单向渐变（等价于迁移前 MainWindow.Gradient 的一次调用）</summary>
        public static void Apply(MainWindow mainWindow, Color gradientColor, int maxDensity, string direction,
            string gradientScope, WriteableBitmap writeableBitmap, string gradientType, bool isGlobalGradient,
            Color targetColor, Point startPoint, double parameter, double phaseShift)
        {
            ApplyPasses(mainWindow, gradientColor, new[] { (maxDensity, direction) }, gradientScope,
                writeableBitmap, gradientType, isGlobalGradient, targetColor, startPoint, parameter, phaseShift);
        }

        /// <summary>
        /// 双向渐变（上/下、左/右、中心/边缘两侧密度）：两遍在同一次 Lock 内连续落笔，
        /// 且单色范围与据边界范围的连通域只在落笔前扫描一次、两遍共用。
        ///
        /// 为什么要共用：分开调用两次单向渐变时，第二遍是在"已被第一遍刷过的位图"上重新做同色洪泛。
        /// 点击点落在第一遍的密集侧，种子格自己多半已变成渐变颜色，第二遍取到的区域就塌缩成一堆零散色块，
        /// 把已经上色的格子再刷一遍同色，表现为"另一侧密度设了却没效果"；只有点击点落在稀疏侧时才勉强正常。
        /// 共用区域后两遍覆盖同一几何范围，与整幅分支的天然口径一致：
        /// 某格最终被刷中的概率 = 1-(1-d1)(1-d2)（重复刷到已上色格不改变颜色，等价于只补第一遍漏下的格）。
        /// </summary>
        public static void ApplyTwoPass(MainWindow mainWindow, Color gradientColor,
            int density1, string direction1, int density2, string direction2,
            string gradientScope, WriteableBitmap writeableBitmap, string gradientType, bool isGlobalGradient,
            Color targetColor, Point startPoint, double parameter, double phaseShift)
        {
            ApplyPasses(mainWindow, gradientColor, new[] { (density1, direction1), (density2, direction2) },
                gradientScope, writeableBitmap, gradientType, isGlobalGradient, targetColor, startPoint,
                parameter, phaseShift);
        }

        private static void ApplyPasses(MainWindow mainWindow, Color gradientColor,
            (int density, string direction)[] passes, string gradientScope, WriteableBitmap writeableBitmap,
            string gradientType, bool isGlobalGradient, Color targetColor, Point startPoint,
            double parameter, double phaseShift)
        {
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;

            // ---------- 循环不变量：迁移前这些都是"每格一遍"，现在一次算好 ----------
            // ① 色号反查：原先每格对标准色字典做一次 FirstOrDefault 线性扫描；查不到回落 key=0，与迁移前一致
            int colorKey = 0;
            if (mainWindow.standardColorDic != null)
            {
                foreach (var item in mainWindow.standardColorDic)
                {
                    if (item.Value == gradientColor) { colorKey = item.Key; break; }
                }
            }
            // ② 色号数组：原先每格三层索引 + 读一次 jacImage.Width 依赖属性。
            //    容器缺失按"本次不写色号"处理（迁移前在这里会抛 NRE，但整幅分支零命中时并不会走到写，故不再新增异常）；
            //    数组过短仍照旧越界抛出，让 colorDatas 与位图尺寸不同步的问题继续暴露。
            int[] colorData = null;
            var colorDataList = mainWindow.colorDatas != null
                && mainWindow.seleJacIndex >= 0 && mainWindow.seleJacIndex < mainWindow.colorDatas.Length
                ? mainWindow.colorDatas[mainWindow.seleJacIndex] : null;
            if (colorDataList != null && mainWindow.currentJacStyleIndex >= 0
                && mainWindow.currentJacStyleIndex < colorDataList.Count)
            {
                colorData = colorDataList[mainWindow.currentJacStyleIndex];
            }

            var job = new Job
            {
                Width = width,
                Height = height,
                ColorKey = colorKey,
                ColorData = colorData,
                DataStride = (int)mainWindow.jacImage.Width,
                ProtectStride = (int)writeableBitmap.Width,
                B = gradientColor.B,
                G = gradientColor.G,
                R = gradientColor.R,
                A = gradientColor.A,
                Argb = (uint)(((uint)gradientColor.A << 24) | ((uint)gradientColor.R << 16) | ((uint)gradientColor.G << 8) | gradientColor.B),
                ChangePoints = mainWindow.changeDataPoint,
                ProtectedColors = mainWindow.colorProtectionValue,
                OddEven = mainWindow.oddEvenProtectionSetting,
                TotalW = mainWindow.totalBmpWidth,
                TotalH = mainWindow.totalBmpHeight,
            };

            job.SameStride = job.DataStride == job.ProtectStride;

            bool areaScope = gradientScope == "monochromeBtn" || gradientScope == "BoundaryGradientBtn";

            writeableBitmap.Lock();
            try
            {
                job.Ptr = (byte*)writeableBitmap.BackBuffer;
                job.Stride = writeableBitmap.BackBufferStride;

                Region region = null;
                if (areaScope)
                {
                    // 连通域在落笔之前扫描一次，各遍共用（原因见 ApplyTwoPass 的说明）
                    region = BuildRegion(job.Ptr, job.Stride, width, height, startPoint);
                    // 迁移前 areaToProcess.Count == 0 直接 return，连脏矩形都不标（此处 nothing 已改，等价）
                    if (region == null) return;

                    job.RunY = region.RunY;
                    job.RunX0 = region.RunX0;
                    job.RunX1 = region.RunX1;
                    job.RunCount = region.RunCount;
                    job.PixelCount = region.PixelCount;
                    job.OriginX = region.MinX;
                    job.OriginY = region.MinY;
                }
                else
                {
                    // 全局/全部单色：整幅逐格处理。未勾"全局渐变"时只处理与点击色相同的格——
                    // 迁移前用 Color.FromRgb 参与比对，等效于忽略位图 alpha 只比 BGR；
                    // 而基准色自身 alpha≠255 时（例如取到 Transparent）恒不命中，整幅不出图，该口径一并保留。
                    job.TestColor = !isGlobalGradient;
                    job.TestBgr = (uint)(((uint)targetColor.R << 16) | ((uint)targetColor.G << 8) | targetColor.B);
                    job.TestNeverMatches = targetColor.A != 255;
                    job.DataGuard = job.ChangePoints != null && job.ChangePoints.Count > 0;
                    if (job.DataGuard)
                    {
                        // 迁移前每格 List.Contains 线性扫描；本循环不会改动该列表，故一次性建集
                        job.ChangePointSet = new HashSet<(int, int)>(job.ChangePoints);
                    }
                    job.Protection = (job.ProtectedColors != null && job.ProtectedColors.Count > 0)
                        || (job.OddEven != null && job.OddEven.Count > 0);
                    BuildFullImageRuns(job);
                }

                // 逐遍落笔：区域/扫描段/整幅行段都是共用的，只有密度和场函数按本遍的方向重建
                for (int p = 0; p < passes.Length; p++)
                {
                    ResetField(job);
                    job.MaxDensity = passes[p].density;
                    string direction = passes[p].direction;
                    if (areaScope)
                    {
                        if (gradientScope == "monochromeBtn")
                        {
                            // 单色范围：场函数用外接框尺寸 + 相对坐标（与迁移前传给 GetPositionRatio 的一组一致）
                            BuildAxisOrCenterField(job, region.MaxX - region.MinX + 1, region.MaxY - region.MinY + 1,
                                direction, gradientType, parameter, phaseShift);
                        }
                        else
                        {
                            BuildBoundaryField(job, region, direction, gradientType, parameter, phaseShift);
                        }
                    }
                    else
                    {
                        BuildAxisOrCenterField(job, width, height, direction, gradientType, parameter, phaseShift);
                    }

                    PaintAll(job, p);
                }

                // 脏矩形：连通域分支只标外接框（大图重传显存的开销按实际改动范围收小），整幅分支照旧标全图
                Int32Rect dirty = areaScope
                    ? new Int32Rect(job.OriginX, job.OriginY, RunWidth(job), RunHeight(job))
                    : new Int32Rect(0, 0, width, height);
                if (dirty.X < 0) { dirty.Width += dirty.X; dirty.X = 0; }
                if (dirty.Y < 0) { dirty.Height += dirty.Y; dirty.Y = 0; }
                if (dirty.X + dirty.Width > width) dirty.Width = width - dirty.X;
                if (dirty.Y + dirty.Height > height) dirty.Height = height - dirty.Y;
                if (dirty.Width > 0 && dirty.Height > 0)
                    writeableBitmap.AddDirtyRect(dirty);
            }
            finally
            {
                writeableBitmap.Unlock();
            }
        }

        /// <summary>清掉上一遍留下的场参数与各遍相关的落笔标志，免得后一遍读到残留
        /// （例如上一遍置了 SkipFlagColumnZero，这一遍换成行向却仍按列跳过）。
        /// OriginX/OriginY 不在其列：它由区域外接框（或整幅的 0,0）定一次，各遍与脏矩形共用。</summary>
        private static void ResetField(Job job)
        {
            job.Mode = FieldMode.AxisX;
            job.Lut = null;
            job.Cx = job.Cy = job.InvDivisor = job.TScale = 0f;
            job.RangeAnchor = null;
            job.RangeScale = null;
            job.ColStart = job.ColEnd = null;
            job.BoundaryYs = null;
            job.WriteAlpha = true;
            job.Truncate = false;
            job.SkipFlagColumnZero = false;
        }

        private static int RunWidth(Job job)
        {
            int min = int.MaxValue, max = int.MinValue;
            for (int r = 0; r < job.RunCount; r++)
            {
                if (job.RunX0[r] < min) min = job.RunX0[r];
                if (job.RunX1[r] > max) max = job.RunX1[r];
            }
            return max < min ? 0 : max - min + 1;
        }

        private static int RunHeight(Job job)
        {
            // 扫描段按行升序生成，首末段行号即行跨度
            if (job.RunCount == 0) return 0;
            return job.RunY[job.RunCount - 1] - job.RunY[0] + 1;
        }

        #region 连通域

        /// <summary>扫描线洪水填充取同色连通域：字节掩码 + 按行升序的扫描段 + 行/列极值。
        /// 取代迁移前的 HashSet&lt;Point&gt; + Queue&lt;Point&gt;（每格 16 字节键、进出各一次哈希）。
        /// 比对口径与迁移前一致：忽略位图 alpha，只比 BGR（种子色就是种子格的 BGR）。</summary>
        private static Region BuildRegion(byte* ptr, int stride, int width, int height, Point startPoint)
        {
            int sx = (int)startPoint.X, sy = (int)startPoint.Y;
            // 迁移前这里不判界，种子点落在图外会直接读越界指针；改为按"无连通域"返回，交上层提前退出
            if (sx < 0 || sx >= width || sy < 0 || sy >= height) return null;

            byte* seed = ptr + (long)sy * stride + sx * 4;
            uint target = (*(uint*)seed) & 0xFFFFFFu;
            var mask = new byte[width * height];
            mask[sy * width + sx] = 1;

            // 段栈：每条 3 个 int（行、起始列、结束列）。段内像素在入栈时就已认领(mask=1)，
            // 因此每格至多入栈一次，弹栈后左右补全只会补到本段真正的外延，不会重复计格。
            int[] seg = new int[64];
            int sp = 0;
            seg[sp++] = sy; seg[sp++] = sx; seg[sp++] = sx;

            int minX = sx, maxX = sx, minY = sy, maxY = sy;
            while (sp > 0)
            {
                sp -= 3;
                int y = seg[sp], x0 = seg[sp + 1], x1 = seg[sp + 2];
                int rowBase = y * width;
                uint* row = (uint*)(ptr + (long)y * stride);
                while (x0 > 0 && mask[rowBase + x0 - 1] == 0 && (row[x0 - 1] & 0xFFFFFFu) == target) { mask[rowBase + --x0] = 1; }
                while (x1 < width - 1 && mask[rowBase + x1 + 1] == 0 && (row[x1 + 1] & 0xFFFFFFu) == target) { mask[rowBase + ++x1] = 1; }

                if (x0 < minX) minX = x0;
                if (x1 > maxX) maxX = x1;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;

                for (int d = -1; d <= 1; d += 2)
                {
                    int ny = y + d;
                    if (ny < 0 || ny >= height) continue;
                    int nb = ny * width;
                    uint* nrow = (uint*)(ptr + (long)ny * stride);
                    int x = x0;
                    while (x <= x1)
                    {
                        if (mask[nb + x] == 0 && (nrow[x] & 0xFFFFFFu) == target)
                        {
                            mask[nb + x] = 1;
                            int a = x;
                            while (a > 0 && mask[nb + a - 1] == 0 && (nrow[a - 1] & 0xFFFFFFu) == target) { mask[nb + --a] = 1; }
                            int c = x;
                            while (c < width - 1 && mask[nb + c + 1] == 0 && (nrow[c + 1] & 0xFFFFFFu) == target) { mask[nb + ++c] = 1; }
                            if (sp + 3 > seg.Length) Array.Resize(ref seg, seg.Length * 2);
                            seg[sp++] = ny; seg[sp++] = a; seg[sp++] = c;
                            x = c + 1;
                        }
                        else x++;
                    }
                }
            }

            // 重扫外接框：按行升序切出扫描段，顺带得到行/列极值。段互不重叠，合起来就是连通域像素全集。
            var runY = new List<int>();
            var runX0 = new List<int>();
            var runX1 = new List<int>();
            var rowMinX = new int[height];
            var rowMaxX = new int[height];
            var colMinY = new int[width];
            var colMaxY = new int[width];
            for (int i = 0; i < height; i++) { rowMinX[i] = -1; rowMaxX[i] = -1; }
            for (int i = 0; i < width; i++) { colMinY[i] = height; colMaxY[i] = -1; }

            long pixels = 0;
            for (int y = minY; y <= maxY; y++)
            {
                int rowBase = y * width;
                int x = minX;
                while (x <= maxX)
                {
                    if (mask[rowBase + x] == 0) { x++; continue; }
                    int a = x;
                    while (x < maxX && mask[rowBase + x + 1] != 0) x++;
                    runY.Add(y); runX0.Add(a); runX1.Add(x);
                    pixels += x - a + 1;
                    if (rowMinX[y] < 0) rowMinX[y] = a;
                    rowMaxX[y] = x;
                    for (int cx = a; cx <= x; cx++)
                    {
                        if (y < colMinY[cx]) colMinY[cx] = y;
                        if (y > colMaxY[cx]) colMaxY[cx] = y;
                    }
                    x++;
                }
            }
            if (pixels == 0) return null;

            return new Region
            {
                Mask = mask,
                MinX = minX,
                MaxX = maxX,
                MinY = minY,
                MaxY = maxY,
                RunY = runY.ToArray(),
                RunX0 = runX0.ToArray(),
                RunX1 = runX1.ToArray(),
                RunCount = runY.Count,
                PixelCount = pixels,
                RowMinX = rowMinX,
                RowMaxX = rowMaxX,
                ColMinY = colMinY,
                ColMaxY = colMaxY,
            };
        }

        /// <summary>整幅分支：每行一段（0 .. width-1），与区域分支共用同一条落笔管线</summary>
        private static void BuildFullImageRuns(Job job)
        {
            int height = job.Height, width = job.Width;
            job.RunY = new int[height];
            job.RunX0 = new int[height];
            job.RunX1 = new int[height];
            for (int y = 0; y < height; y++) { job.RunY[y] = y; job.RunX0[y] = 0; job.RunX1[y] = width - 1; }
            job.RunCount = height;
            job.PixelCount = (long)width * height;
            job.OriginX = 0;
            job.OriginY = 0;
        }

        #endregion

        #region 比率查表

        /// <summary>类型自身的变换，与迁移前三个比率函数体内的表达式逐条对齐。</summary>
        private static float TypeRatio(float t, string gradientType, double parameter, double phaseShift)
        {
            switch (gradientType)
            {
                case "Reciprocal":
                    return (float)(1.0f / (1.0f + (float)parameter * t));
                case "Ripple":
                    return (float)((Math.Sin(t * 2 * Math.PI * parameter + phaseShift) + 1.0) / 2.0);
                default:   // 指数渐变
                    return (float)Math.Pow(t, parameter);
            }
        }

        /// <summary>线向的原始线性比例 t。迁移前"倒数/水波纹/指数"三套方向映射互不相同
        /// （倒数与另两者左右反向、指数与水波纹上下反向），这里逐条保留，不做顺手纠正。</summary>
        private static float AxisRaw(int i, int span, string direction, string gradientType)
        {
            float lin = i / (float)span;
            bool takeLin = gradientType switch
            {
                "Reciprocal" => direction == "RightToLeftRbtn" || direction == "BottomToTopRbtn",
                "Ripple" => direction == "LeftToRightRbtn" || direction == "BottomToTopRbtn",
                _ => direction == "LeftToRightRbtn" || direction == "TopToBottomRbtn",
            };
            return takeLin ? lin : 1.0f - lin;
        }

        /// <summary>单色/整幅共用：线向按轴精确建表（每格零误差），中心向按距离量化建表。</summary>
        private static void BuildAxisOrCenterField(Job job, int spanX, int spanY, string direction,
            string gradientType, double parameter, double phaseShift)
        {
            bool xAxis = direction == "LeftToRightRbtn" || direction == "RightToLeftRbtn";
            bool yAxis = direction == "BottomToTopRbtn" || direction == "TopToBottomRbtn";
            if (xAxis || yAxis)
            {
                int span = xAxis ? spanX : spanY;
                if (span < 1) span = 1;
                var lut = new float[span];
                for (int i = 0; i < span; i++)
                    lut[i] = TypeRatio(AxisRaw(i, span, direction, gradientType), gradientType, parameter, phaseShift);
                job.Mode = xAxis ? FieldMode.AxisX : FieldMode.AxisY;
                job.Lut = lut;
                return;
            }

            // 中心向：倒数/指数以角点距离归一（t∈[0,1]）；水波纹以 spanX/2 归一，t 可以大于 1，
            // 迁移前不夹取，所以量化表必须覆盖到真实最大值，否则高频水波纹会被整体削平。
            float cx = spanX / 2f, cy = spanY / 2f;
            float maxD = (float)Math.Sqrt(cx * cx + cy * cy);
            float divisor = gradientType == "Ripple" ? spanX / 2f : maxD;
            if (!(divisor > 0f)) divisor = 1f;
            float rawMax = maxD / divisor;
            if (!(rawMax > 0f)) rawMax = 1f;
            bool invertBefore = gradientType switch
            {
                "Reciprocal" => direction != "centerBtn",   // centerBtn1 及其余取 1 - d/maxD
                "Ripple" => false,
                _ => direction == "centerBtn",              // 指数：centerBtn 取 pow(1-t, e)
            };
            var q = new float[LUT_N + 1];
            for (int i = 0; i <= LUT_N; i++)
            {
                float raw = (float)i / LUT_N * rawMax;
                q[i] = TypeRatio(invertBefore ? 1.0f - raw : raw, gradientType, parameter, phaseShift);
            }
            job.Mode = FieldMode.Center;
            job.Lut = q;
            job.Cx = cx;
            job.Cy = cy;
            job.InvDivisor = 1f / divisor;
            job.TScale = LUT_N / rawMax;
        }

        /// <summary>据边界渐变：中心向走"到同列最近边界点距离"，线向走"本列/本行区间内的位置"。</summary>
        private static void BuildBoundaryField(Job job, Region region, string direction,
            string gradientType, double parameter, double phaseShift)
        {
            // 迁移前该分支判的是 direction == "centerBtn" || direction == "centerBtn1"，其余一律按行向处理
            if (direction == "centerBtn" || direction == "centerBtn1")
            {
                BuildBoundaryDistanceField(job, region, direction, gradientType, parameter, phaseShift);
                return;
            }

            bool vertical = direction == "BottomToTopRbtn" || direction == "TopToBottomRbtn";
            // 锚点取区间的那一端，使 t = |坐标 - 锚点| / 区间 与迁移前每个分支的写法一一对应：
            //  列向：倒数/水波纹 BottomToTop 取(colMin)、TopToBottom 取(colMax)；指数相反。
            //  行向：倒数/水波纹 RightToLeft 取(rowMin)、LeftToRight 取(rowMax)；指数相反。
            bool anchorAtMin = vertical
                ? ((gradientType == "Reciprocal" || gradientType == "Ripple") ? direction == "BottomToTopRbtn" : direction == "TopToBottomRbtn")
                : ((gradientType == "Reciprocal" || gradientType == "Ripple") ? direction == "RightToLeftRbtn" : direction != "RightToLeftRbtn");

            if (vertical)
            {
                BuildRangeField(job, region, true, anchorAtMin, gradientType, parameter, phaseShift);
                // 迁移前列向把落笔与写色号都写在 range!=0 的 else 里：区间为 0 的列整格跳过（含不写色号）
                job.SkipFlagColumnZero = true;
            }
            else
            {
                BuildRangeField(job, region, false, anchorAtMin, gradientType, parameter, phaseShift);
                // 迁移前行向 range==0 时把 ratio 直接置 1，且照常落笔与写色号
            }

            // 迁移前"水波纹 + 据边界 + 线向"两处既不写 alpha，又按 (int) 截断密度，保留该口径
            if (gradientType == "Ripple")
            {
                job.WriteAlpha = false;
                job.Truncate = true;
            }
        }

        /// <summary>据边界 + 中心向：每格取"到同列最近边界点"的距离；距离是整数 → 按距离精确建表。</summary>
        private static void BuildBoundaryDistanceField(Job job, Region region, string direction,
            string gradientType, double parameter, double phaseShift)
        {
            int width = job.Width, height = job.Height;
            byte[] mask = region.Mask;

            // 边界点：四邻域有一个不在域内即为边界（迁移前每格做 4 次 HashSet<Point>.Contains）。
            // 贴图边的格，越界那一侧必然不在域内 → 直接算边界，与迁移前一致。
            var colStart = new int[width + 1];
            for (int r = 0; r < region.RunCount; r++)
            {
                int y = region.RunY[r], rowBase = y * width;
                bool edgeRow = y == 0 || y == height - 1;
                for (int x = region.RunX0[r]; x <= region.RunX1[r]; x++)
                    if (IsBoundary(mask, rowBase + x, x, width, edgeRow)) colStart[x + 1]++;
            }
            for (int x = 0; x < width; x++) colStart[x + 1] += colStart[x];
            var colEnd = new int[width];
            Array.Copy(colStart, 1, colEnd, 0, width);
            var boundaryYs = new int[colStart[width]];
            var cursor = new int[width];
            Array.Copy(colStart, cursor, width);
            // 按 y 升序投递 → 每列的边界 y 表天然有序，格内二分即可取最近
            for (int r = 0; r < region.RunCount; r++)
            {
                int y = region.RunY[r], rowBase = y * width;
                bool edgeRow = y == 0 || y == height - 1;
                for (int x = region.RunX0[r]; x <= region.RunX1[r]; x++)
                    if (IsBoundary(mask, rowBase + x, x, width, edgeRow)) boundaryYs[cursor[x]++] = y;
            }
            job.ColStart = colStart;
            job.ColEnd = colEnd;
            job.BoundaryYs = boundaryYs;

            // 归一化用的最大距离 = 迁移前 distanceMap.Values.Max()（所有格最近边界距离的最大值）
            int maxDistance = MaxBoundaryDistance(job);
            // 单列必有边界格（该列首/末格必露边），故迁移前"整列无边界→float.MaxValue"的分支实际取不到；
            // 这里仍加一道上限钳制，避免异常数据撑爆查表。
            if (maxDistance < 0 || maxDistance > height) maxDistance = Math.Max(0, height);
            bool invertAfter = gradientType switch
            {
                "Reciprocal" => direction == "centerBtn",   // 倒数：centerBtn 取 1 - 1/(1+p·t)
                "Ripple" => false,
                _ => direction == "centerBtn1",             // 指数：centerBtn1 取 1 - t^e
            };
            var lut = new float[maxDistance + 1];
            // 迁移前 maxDistance 为 0 时 t = 0/0 = NaN → 比率 NaN → 落笔判定恒假但色号照写，此处同口径
            float invMax = maxDistance > 0 ? 1f / maxDistance : 0f;
            for (int d = 0; d <= maxDistance; d++)
            {
                float t = maxDistance > 0 ? d * invMax : float.NaN;
                float v = TypeRatio(t, gradientType, parameter, phaseShift);
                lut[d] = invertAfter ? 1.0f - v : v;
            }
            job.Mode = FieldMode.BoundaryDistance;
            job.Lut = lut;
        }

        /// <summary>本格的四邻域是否有一个不在连通域内。cellBase 必须是本格下标（y*width+x），
        /// 贴图边的格由前两个条件先行返回，因此下面四个偏移不会越出掩码。</summary>
        private static bool IsBoundary(byte[] mask, int cellBase, int x, int width, bool edgeRow)
        {
            if (edgeRow || x == 0 || x == width - 1) return true;
            return mask[cellBase - width] == 0 || mask[cellBase + width] == 0
                || mask[cellBase - 1] == 0 || mask[cellBase + 1] == 0;
        }

        /// <summary>遍历区域格求"到同列最近边界点"的最大值。迁移前是 O(区域格数 × 边界格数)，
        /// 这里按列二分 → O(区域格数 × log 单列边界数)，并按行分带多核归约。</summary>
        private static int MaxBoundaryDistance(Job job)
        {
            int bands = BandCount(job.PixelCount);
            if (bands <= 1)
            {
                int m = 0;
                ScanMaxDistance(job, 0, job.RunCount, ref m);
                return m;
            }
            PartitionRuns(job, bands, out int[] from, out int[] to);
            var local = new int[bands];
            Parallel.For(0, bands, i =>
            {
                int m = 0;
                ScanMaxDistance(job, from[i], to[i], ref m);
                local[i] = m;
            });
            int max = 0;
            for (int i = 0; i < bands; i++) if (local[i] > max) max = local[i];
            return max;
        }

        private static void ScanMaxDistance(Job job, int from, int to, ref int max)
        {
            for (int r = from; r < to; r++)
            {
                int y = job.RunY[r];
                for (int x = job.RunX0[r]; x <= job.RunX1[r]; x++)
                {
                    int d = NearestBoundaryDistance(job, x, y);
                    if (d > max) max = d;
                }
            }
        }

        /// <summary>同列有序边界 y 表中与 y 最近者的距离。</summary>
        private static int NearestBoundaryDistance(Job job, int x, int y)
        {
            int lo = job.ColStart[x], hi = job.ColEnd[x];
            if (lo >= hi) return int.MaxValue;   // 整列无边界格（实际取不到），给大值而不是除零
            int l = lo, h = hi;
            while (l < h)
            {
                int mid = (l + h) >> 1;
                if (job.BoundaryYs[mid] < y) l = mid + 1;
                else h = mid;
            }
            int best = int.MaxValue;
            if (l < hi) best = job.BoundaryYs[l] - y;
            if (l > lo)
            {
                int d = y - job.BoundaryYs[l - 1];
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>据边界 + 线向：t×LUT_N = (坐标 - 锚点) × 带符号缩放，锚点与缩放按列（x）或按行（y）预置。</summary>
        private static void BuildRangeField(Job job, Region region, bool byColumn, bool anchorAtMin,
            string gradientType, double parameter, double phaseShift)
        {
            var q = new float[LUT_N + 1];
            for (int i = 0; i <= LUT_N; i++)
                q[i] = TypeRatio((float)i / LUT_N, gradientType, parameter, phaseShift);

            int count = byColumn ? job.Width : job.Height;
            var anchor = new int[count];
            var scale = new float[count];
            int[] mins = byColumn ? region.ColMinY : region.RowMinX;
            int[] maxs = byColumn ? region.ColMaxY : region.RowMaxX;
            for (int i = 0; i < count; i++)
            {
                int min = mins[i], max = maxs[i];
                anchor[i] = anchorAtMin ? min : max;
                int range = max - min;
                scale[i] = range > 0 ? (anchorAtMin ? 1f : -1f) * (LUT_N / (float)range) : 0f;
            }
            job.Lut = q;
            job.RangeAnchor = anchor;
            job.RangeScale = scale;
            job.Mode = byColumn ? FieldMode.ColumnRange : FieldMode.RowRange;
        }

        #endregion

        #region 落笔

        private static int BandCount(long pixels)
        {
            if (pixels < ParallelMinPixels) return 1;
            int bySize = (int)(pixels / 100000);
            return Math.Max(2, Math.Min(Environment.ProcessorCount, bySize));
        }

        private static void PartitionRuns(Job job, int bands, out int[] from, out int[] to)
        {
            from = new int[bands];
            to = new int[bands];
            for (int i = 0; i < bands; i++)
            {
                from[i] = (int)((long)job.RunCount * i / bands);
                to[i] = (int)((long)job.RunCount * (i + 1) / bands);
            }
        }

        private static void PaintAll(Job job, int pass)
        {
            job.PassIndex = pass;
            int bands = BandCount(job.PixelCount);
            if (bands <= 1)
            {
                PaintRuns(job, 0, job.RunCount);
                return;
            }
            PartitionRuns(job, bands, out int[] from, out int[] to);
            Parallel.For(0, bands, i => PaintRuns(job, from[i], to[i]));
        }

        /// <summary>抖动随机序列的段种子：由"行 + 段起始列 + 遍次"混合而来，再做一次 finalizer 打散
        /// （不打散的话相邻段的种子只差几个低位，xorshift 开头若干次抽样会高度相关，分带/分行边界上会看出图案突变）。
        /// 关键是种子只能由坐标决定，不能由分带序号或 TickCount 决定：
        /// ① 与线程数无关——换机器（核数不同、分带数不同）同一张图必须出同一个样；
        /// ② 遍次必须参与——两遍若共用一条序列，抖动图案会逐格对齐，并集密度退化成 max(d1,d2)。</summary>
        private static uint Seed(int y, int x, int pass)
        {
            uint h = unchecked((uint)y * 2654435761u + (uint)x * 40503u
                + (uint)pass * 2246822519u + 0x9E3779B1u);
            h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16;
            return h;
        }

        /// <summary>逐段落笔：先按模式把本段比率填进一行缓存，再走同一条"抖动→写像素→写色号"管线。
        /// 分成两步是为了让落笔内层只剩局部变量（迁移前那 12 处循环体里满是逐格解引用与字典扫描）。</summary>
        private static void PaintRuns(Job job, int from, int to)
        {
            var ratios = new float[Math.Max(16, job.Width)];
            byte* ptr = job.Ptr;
            int stride = job.Stride;
            int[] colorData = job.ColorData;
            int dataStride = job.DataStride;
            int key = job.ColorKey;
            int maxDensity = job.MaxDensity;
            uint argb = job.Argb;
            byte b = job.B, g = job.G, r = job.R;
            bool writeAlpha = job.WriteAlpha, truncate = job.Truncate;
            bool testColor = job.TestColor, neverMatch = job.TestNeverMatches;
            uint testBgr = job.TestBgr;
            bool protection = job.Protection;
            bool dataGuard = job.DataGuard;
            var changePoints = job.ChangePointSet;
            int[] runY = job.RunY, runX0 = job.RunX0, runX1 = job.RunX1;
            int protStride = job.ProtectStride;
            bool sameStride = job.SameStride;
            // 据边界+列向的“区间为 0 则整格不动”单独判定：不能拿负比率当哨兵，
            // 因为 parameter 为负时 1/(1+p·t) 本身就可能为负，迁移前那种情况仍会写色号。
            bool skipZeroRange = job.SkipFlagColumnZero && job.Mode == FieldMode.ColumnRange;
            float[] colScale = skipZeroRange ? job.RangeScale : null;

            for (int i = from; i < to; i++)
            {
                int y = runY[i];
                int x0 = runX0[i], x1 = runX1[i];
                // 每条扫描段一条独立随机序列，种子取自段的坐标：
                // 分带数量（跟线程数走）变化时同一格的判定不变，不会在分带边界留下横向条带
                var rnd = new FastRand(Seed(y, x0, job.PassIndex));
                FillRatios(job, y, x0, x1, ratios);

                byte* row = ptr + (long)y * stride;
                int dataIdx = y * dataStride + x0;
                for (int x = x0; x <= x1; x++, dataIdx++)
                {
                    if (colScale != null && colScale[x] == 0f) continue;   // 迁移前列向区间为 0：既不落笔也不写色号
                    float ratio = ratios[x];

                    byte* px = row + x * 4;
                    if (testColor)
                    {
                        // 迁移前用 Color.FromRgb 比对，等效于忽略位图 alpha 只比 BGR；基准色 alpha≠255 时恒不命中
                        if (neverMatch) continue;
                        if (((*(uint*)px) & 0xFFFFFFu) != testBgr) continue;
                    }
                    if (protection && colorData != null
                        && ImageProcessing.IsColorProtection(colorData[sameStride ? dataIdx : y * protStride + x],
                            job.ProtectedColors, dataIdx, job.TotalW, job.TotalH, job.OddEven))
                        continue;

                    float density = maxDensity * ratio;
                    if (truncate ? rnd.Next100() < (int)density : rnd.Next100() < density)
                    {
                        if (writeAlpha) *(uint*)px = argb;
                        else { px[0] = b; px[1] = g; px[2] = r; }
                    }

                    if (colorData != null && (!dataGuard || !changePoints.Contains((x, y))))
                        colorData[dataIdx] = key;
                }
            }
        }

        /// <summary>把本段每格的比率填进缓存（按模式取对应查表，逐格不再做任何公式计算）。</summary>
        private static void FillRatios(Job job, int y, int x0, int x1, float[] ratios)
        {
            float[] lut = job.Lut;
            switch (job.Mode)
            {
                case FieldMode.AxisX:
                {
                    int origin = job.OriginX;
                    for (int x = x0; x <= x1; x++)
                    {
                        int idx = x - origin;
                        ratios[x] = idx < 0 ? lut[0] : (idx < lut.Length ? lut[idx] : lut[lut.Length - 1]);
                    }
                    return;
                }
                case FieldMode.AxisY:
                {
                    int idx = y - job.OriginY;
                    idx = idx < 0 ? 0 : (idx < lut.Length ? idx : lut.Length - 1);
                    Fill(ratios, x0, x1, lut[idx]);
                    return;
                }
                case FieldMode.Center:
                {
                    float cx = job.Cx, cy = job.Cy;
                    float invDivisor = job.InvDivisor, scale = job.TScale;
                    int originX = job.OriginX, originY = job.OriginY;
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x - originX - cx, dy = y - originY - cy;
                        float raw = (float)Math.Sqrt(dx * dx + dy * dy) * invDivisor;
                        ratios[x] = lut[Clamp(raw * scale)];
                    }
                    return;
                }
                case FieldMode.BoundaryDistance:
                {
                    int last = lut.Length - 1;
                    for (int x = x0; x <= x1; x++)
                    {
                        int d = NearestBoundaryDistance(job, x, y);
                        ratios[x] = lut[d > last ? last : (d < 0 ? 0 : d)];
                    }
                    return;
                }
                case FieldMode.ColumnRange:
                {
                    int[] anchor = job.RangeAnchor;
                    float[] scale = job.RangeScale;
                    for (int x = x0; x <= x1; x++)
                    {
                        float s = scale[x];
                        // 区间长度为 0 的列不会落笔（由 PaintRuns 按 colScale 跳过），此处填什么值都无所谓
                        if (s == 0f) { ratios[x] = 1f; continue; }
                        ratios[x] = lut[Clamp((y - anchor[x]) * s)];
                    }
                    return;
                }
                default:   // RowRange
                {
                    float s = job.RangeScale[y];
                    if (s == 0f) { Fill(ratios, x0, x1, 1f); return; }   // 迁移前：ratio 直接置 1，照常落笔
                    int anchor = job.RangeAnchor[y];
                    for (int x = x0; x <= x1; x++)
                        ratios[x] = lut[Clamp((x - anchor) * s)];
                    return;
                }
            }
        }

        private static void Fill(float[] ratios, int x0, int x1, float value)
        {
            for (int x = x0; x <= x1; x++) ratios[x] = value;
        }

        private static int Clamp(float v)
        {
            int i = (int)(v + 0.5f);
            if (i < 0) return 0;
            return i > LUT_N ? LUT_N : i;
        }

        #endregion
    }
}
