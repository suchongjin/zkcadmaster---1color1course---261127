using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarpKnittingCAD.CombSClass;

namespace WarpKnittingCAD
{
    /// <summary>
    /// 梳栉层渲染模式。
    /// </summary>
    public enum CombRenderMode
    {
        /// <summary>路径线：按 CombPathItem.Left 水平平移，用描边(Stroke)绘制共享几何。</summary>
        StrokeOffset,
        /// <summary>节点点阵：几何自带绝对坐标，用填充(Fill)绘制。</summary>
        Fill
    }

    /// <summary>
    /// 方案A：用一个自定义 FrameworkElement 替代穿经信息的内层 ItemsControl，
    /// 在 OnRender 里用一次 DrawingContext 画完整层(可达 4160 项)，
    /// 消除逐项 ContentPresenter 容器生成 + 绑定解析 + measure/arrange/draw 开销。
    /// 颜色映射复现 CombSeleColorConverter：Color 索引 -> combCanvas[idx].combColor，越界/空穿(200)则透明不画。
    /// 交互为画布级坐标反算，故本控件 IsHitTestVisible=false，鼠标事件透传到外层 Canvas。
    /// 两层均施加视口裁剪 + 远景抽稀：只画当前可见列，且每 step 列画 1 列，把渲染线程光栅化量压到视口宽度级别。
    /// </summary>
    public class CombLayerRenderVisual : FrameworkElement
    {
        private const int EmptyNodeColorIndex = 200;   // 空穿节点色号(超出层数 -> 透明)

        // ---- Layer ----
        public static readonly DependencyProperty LayerProperty = DependencyProperty.Register(
            nameof(Layer), typeof(CombLayerItem), typeof(CombLayerRenderVisual),
            new PropertyMetadata(null, OnLayerChanged));

        public CombLayerItem Layer
        {
            get { return (CombLayerItem)GetValue(LayerProperty); }
            set { SetValue(LayerProperty, value); }
        }

        // ---- Mode ----
        public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
            nameof(Mode), typeof(CombRenderMode), typeof(CombLayerRenderVisual),
            new PropertyMetadata(CombRenderMode.Fill, OnInvalidateParamChanged));

        public CombRenderMode Mode
        {
            get { return (CombRenderMode)GetValue(ModeProperty); }
            set { SetValue(ModeProperty, value); }
        }

        // ---- PenThickness(仅 StrokeOffset 用) ----
        public static readonly DependencyProperty PenThicknessProperty = DependencyProperty.Register(
            nameof(PenThickness), typeof(double), typeof(CombLayerRenderVisual),
            new PropertyMetadata(0.01, OnInvalidateParamChanged));

        public double PenThickness
        {
            get { return (double)GetValue(PenThicknessProperty); }
            set { SetValue(PenThicknessProperty, value); }
        }

        // ---- UseJacLayerColors：取色表选择。默认 false 走穿经表 combCanvas；
        //      主画布垫纱效应(ConnectCombManager)置 true，复现 JacCombSeleColorConverter 的 JacCombCanvas[idx].combColor 口径。 ----
        public static readonly DependencyProperty UseJacLayerColorsProperty = DependencyProperty.Register(
            nameof(UseJacLayerColors), typeof(bool), typeof(CombLayerRenderVisual),
            new PropertyMetadata(false, OnInvalidateParamChanged));

        public bool UseJacLayerColors
        {
            get { return (bool)GetValue(UseJacLayerColorsProperty); }
            set { SetValue(UseJacLayerColorsProperty, value); }
        }

        // ---- DotScale(仅 Fill 用)：节点圆点相对几何原始半径的放大系数，用于把偏小的圆点调大。
        //      与下方的 AnisoScaleX/AnisoScaleY 配合：后者保证正圆，DotScale 只决定圆点大小。 ----
        public static readonly DependencyProperty DotScaleProperty = DependencyProperty.Register(
            nameof(DotScale), typeof(double), typeof(CombLayerRenderVisual),
            new PropertyMetadata(1.0, OnInvalidateParamChanged));

        public double DotScale
        {
            get { return (double)GetValue(DotScaleProperty); }
            set { SetValue(DotScaleProperty, value); }
        }

        // ---- AnisoScaleX / AnisoScaleY(仅 Fill 用)：外层节点区为非等比缩放(ScaleX 跟主画布、ScaleY 固定)，
        //      圆点会被拉成椭圆。喂入两轴实际缩放后，OnRender 按 ry*AnisoScaleY/AnisoScaleX 反向补偿横向半径，
        //      使屏幕上的圆点在任意缩放下都保持正圆。默认 0 表示不补偿。 ----
        public static readonly DependencyProperty AnisoScaleXProperty = DependencyProperty.Register(
            nameof(AnisoScaleX), typeof(double), typeof(CombLayerRenderVisual),
            new PropertyMetadata(0.0, OnInvalidateParamChanged));

        public double AnisoScaleX
        {
            get { return (double)GetValue(AnisoScaleXProperty); }
            set { SetValue(AnisoScaleXProperty, value); }
        }

        public static readonly DependencyProperty AnisoScaleYProperty = DependencyProperty.Register(
            nameof(AnisoScaleY), typeof(double), typeof(CombLayerRenderVisual),
            new PropertyMetadata(0.0, OnInvalidateParamChanged));

        public double AnisoScaleY
        {
            get { return (double)GetValue(AnisoScaleYProperty); }
            set { SetValue(AnisoScaleYProperty, value); }
        }

        private bool _active;
        private CombLayerItem _observedLayer;
        private System.Collections.ObjectModel.ObservableCollection<CombPathItem> _paths;
        private readonly HashSet<CombPathItem> _tracked = new();
        private bool _sizeDirty = true;
        private Size _contentSize;   // 缓存的内容尺寸(几何包围盒)，供 MeasureOverride 用
        // Fill 节点层内容水平包围盒缓存：minL/maxL/列间距与缩放、滞动无关，只在层内容变化时重算。
        // 旧代码每次 OnRender 都遍历整层 PathList 取 .Bounds（宽花型上千列）→单次 Fill ~5-6ms，开穿经面板滞动卡顿主因。
        private bool _fillBoundsDirty = true;
        private CombLayerItem _fillBoundsLayer;
        private int _fillBoundsCount;
        private double _fillMinColX, _fillMaxColX, _fillColLogical;
        private ScrollViewer _host;  // 祖先 ScrollViewer：视口裁剪/远景抽稀需要其 ViewportWidth 与平移量
        private bool _culledLast;     // 上一次 OnRender 抽稀是否生效（决定 ScrollChanged 要不要重画）

        public CombLayerRenderVisual()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
            UseLayoutRounding = false;
            Loaded += (s, e) => UpdateActivity();
            IsVisibleChanged += (s, e) => UpdateActivity();
            Unloaded += (s, e) => Deactivate();
        }

        private void UpdateActivity()
        {
            bool active = IsLoaded && IsVisible;
            if (_active == active) return;
            if (active)
            {
                _active = true;
                EnsureScrollHook();
                BindLayer();
            }
            else Deactivate();
        }

        private void Deactivate()
        {
            _active = false;
            _culledLast = false;
            if (_host != null) { _host.ScrollChanged -= HostScrollChanged; _host = null; }
            Unsubscribe();
            if (_pendingScroll != null)
            {
                _pendingScroll.Abort();
                _pendingScroll = null;
            }
        }

        private static void OnLayerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var c = (CombLayerRenderVisual)d;
            if (c._active) c.BindLayer();
        }

        private static void OnInvalidateParamChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var c = (CombLayerRenderVisual)d;
            if (!c._active) return;
            if (e.Property == ModeProperty) c.InvalidateContentSize();
            c.InvalidateVisual();
        }

        // 只订阅当前显示的层。换层时 Layer 已是新值，解除订阅必须使用原来的对象。
        private void BindLayer()
        {
            Unsubscribe();
            _observedLayer = Layer;
            if (_observedLayer != null)
            {
                _observedLayer.PropertyChanged += LayerPropertyChanged;
                _paths = _observedLayer.PathList;
                if (_paths != null)
                {
                    _paths.CollectionChanged += PathListCollectionChanged;
                    foreach (var item in _paths) Track(item);
                }
            }
            InvalidateContentSize();
            InvalidateVisual();
        }

        private void LayerPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(CombLayerItem.PathList))
                BindLayer();
            else if (e.PropertyName == nameof(CombLayerItem.layerIsSHow) && Mode == CombRenderMode.Fill)
                InvalidateVisual();   // 显示开关翻转：只有节点圆点(Fill)层要重画——本开关不参与上方垫纱线（判据见 GetLayerBrush 的 nodeDots）。
        }

        private void ItemPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (!_active) return;
            if (e.PropertyName == nameof(CombPathItem.PathGeo) || e.PropertyName == nameof(CombPathItem.Left))
                InvalidateContentSize();
            InvalidateVisual();
        }

        private void Track(CombPathItem item)
        {
            if (_tracked.Add(item)) item.PropertyChanged += ItemPropertyChanged;
        }

        private void PathListCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                BindLayer();
                return;
            }
            if (e.OldItems != null)
                foreach (CombPathItem it in e.OldItems)
                    if (_tracked.Remove(it)) it.PropertyChanged -= ItemPropertyChanged;
            if (e.NewItems != null)
                foreach (CombPathItem it in e.NewItems) Track(it);
            InvalidateContentSize();
            InvalidateVisual();
        }

        private void Unsubscribe()
        {
            if (_observedLayer != null) _observedLayer.PropertyChanged -= LayerPropertyChanged;
            if (_paths != null) _paths.CollectionChanged -= PathListCollectionChanged;
            foreach (var item in _tracked) item.PropertyChanged -= ItemPropertyChanged;
            _tracked.Clear();
            _paths = null;
            _observedLayer = null;
        }

        // 颜色索引 -> 画刷；越界/空穿返回 null(透明，不画)。
        // useJac=true 复现 JacCombSeleColorConverter(垫纱效应层色 JacCombCanvas)，
        // false 复现 CombSeleColorConverter(穿经表 combCanvas)。
        // nodeDots：取色方是不是下方节点圆点(Fill)。只有它为 true 时 layerIsSHow 才参与取色，
        // 上方垫纱线(StrokeOffset)一律不看它——理由见下面注释。
        private static Brush GetLayerBrush(int idx, bool useJac, bool nodeDots)
        {
            if (idx < 0 || (!useJac && idx == EmptyNodeColorIndex)) return null;
            var canvas = useJac ? MainWindow.JacCombCanvas : MainWindow.combCanvas;
            if (canvas == null || idx >= canvas.Count) return null;   // 越界 -> Transparent
            var comb = canvas[idx];
            // layerIsSHow 的权限只到这里：它只管「下方彩色圆点画不画」（用户 2026-12-17 定的口径）。
            // 上方垫纱线、垫纱效应层、二维/三维仿真一概不得拿它当“空穿”用：空穿只由 PathGeo==null 表达。
            // 原先本门控不分模式共用，等于把一把梳的线和点一起抹掉，既越权也让“空穿”出现两套口径。
            // 谁能把它写成 false：机型「显示=0」(MainWindow.BlankCombRowForBar)、链块编辑器勾选框、
            // 以及「整层 PathGeo 全为 null」的强制回写(MainWindow.SyncLayerShowByGeometry，单向)。
            // useJac 走 JacCombCanvas 效应层，与本开关无关，不在此列。
            if (nodeDots && !useJac && !comb.layerIsSHow) return null;
            var b = new SolidColorBrush(comb.combColor);
            b.Freeze();
            return b;
        }

        private void InvalidateContentSize()
        {
            _sizeDirty = true;
            _fillBoundsDirty = true;   // 内容变了，Fill 包围盒缓存作废
            InvalidateMeasure();
        }

        private void ComputeContentSize()
        {
            var layer = Layer;
            if (layer == null || layer.PathList == null || layer.PathList.Count == 0)
            {
                _contentSize = new Size(0, 0);
                return;
            }
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;
            bool any = false;
            bool stroke = Mode == CombRenderMode.StrokeOffset;
            foreach (var item in layer.PathList)
            {
                var geo = item.PathGeo;
                if (geo == null) continue;
                var b = geo.Bounds;
                double offX = stroke ? item.Left : 0.0;
                any = true;
                if (b.Left + offX < minX) minX = b.Left + offX;
                if (b.Top < minY) minY = b.Top;
                if (b.Bottom > maxY) maxY = b.Bottom;
                if (b.Right + offX > maxX) maxX = b.Right + offX;
            }
            _contentSize = any ? new Size(Math.Max(0, maxX - minX), Math.Max(0, maxY - minY)) : new Size(0, 0);
        }

        // ---- 视口裁剪 + 远景抽稀 ----
        private void EnsureScrollHook()
        {
            if (!_active || _host != null) return;
            var sv = FindAncestorScrollViewer(this);
            if (sv == null) return;
            _host = sv;
            sv.ScrollChanged += HostScrollChanged;
        }

        /// <summary>滚动/缩放期间的重绘风暴节流开关：实测缩放期间 InvalidateVisual 最高 42 次/秒（12 层订阅乘性放大），
        /// 开启后合并到停手后 ContextIdle 补画一次。置 false 可回退逐次重画的旧行为（代价是缩放卡顿，收益是缩放过程中抽稀范围实时跟随）。</summary>
        public static bool ThrottleScrollInvalidate = true;
        private System.Windows.Threading.DispatcherOperation _pendingScroll;

        private void HostScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            // 仅当抽稀确实生效过才重画；否则保持旧行为(滚动/缩放不重跑 OnRender)，避免强制全画重合成拖慢。
            if (!_active || !_culledLast) return;
            // 视口裁剪只沿水平方向（可见列区间随横向偏移 / 视口宽 / 内容宽变化），纵向滚动不改变该区间：
            // 已绘几何会被 WPF 整体平移合成、无需重栅格化。若这里仍排一次重画，会让每格滚轮都对全部梳层
            // (穿经节点 Fill + 主画布垫纱线 StrokeOffset) 跑一遍整层 OnRender——这正是“梳栉穿经打开后滚轮卡顿”
            // 的主因（未开穿经时这些层尚未 realize，故流畅）。故仅在横向相关量真正变化时才补画。
            if (e.HorizontalChange == 0 && e.ViewportWidthChange == 0 && e.ExtentWidthChange == 0) return;
            if (!ThrottleScrollInvalidate) { InvalidateVisual(); return; }
            // 同一轮连续 ScrollChanged 合并为停手后一次：ContextIdle 只在消息队列排空（=停手）后执行，pending 标志挡住期间重复排队
            if (_pendingScroll != null) return;
            _pendingScroll = Dispatcher.BeginInvoke(new Action(() =>
            {
                _pendingScroll = null;
                if (_active && IsVisible) InvalidateVisual();
            }), System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private static ScrollViewer FindAncestorScrollViewer(DependencyObject o)
        {
            while (o != null)
            {
                var sv = o as ScrollViewer;
                if (sv != null) return sv;
                o = VisualTreeHelper.GetParent(o);
            }
            return null;
        }

        // 计算 Stroke 层当前应绘制的可见水平区间与抽稀步长。返回 false 表示拿不到视口(退回全画)。
        // step>=1：每 step 列只画 1 列，使绘制列数 ≤ 视口设备像素宽（一像素塞不下两条线，故视觉无损）。
        private bool TryGetStrokeView(out double vx0, out double vx1, out int step)
        {
            vx0 = double.NegativeInfinity; vx1 = double.PositiveInfinity; step = 1;
            var sv = _host;
            if (sv == null) { EnsureScrollHook(); sv = _host; }
            var layer = Layer;
            if (sv == null) return false;
            double vp = sv.ViewportWidth > 0 ? sv.ViewportWidth : sv.ActualWidth;
            if (vp <= 0) return false;
            if (layer == null || layer.PathList == null || layer.PathList.Count < 2) return false;
            try
            {
                var gt = this.TransformToVisual(sv);
                if (gt == null) return false;
                var inv = gt.Inverse;
                if (inv == null) return false;
                Point a = inv.Transform(new Point(0, 0));
                Point b = inv.Transform(new Point(vp, 0));
                double x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X);
                if (x1 <= x0) return false;

                // 列间逻辑宽度：不依赖 PathList 顺序，遍历取 Left 的 min/max 求跨度均分。
                // （实测 PathList 非按列序填充，用首末相减会 ≤0）
                double minL = double.MaxValue, maxL = double.MinValue;
                foreach (var it in layer.PathList)
                {
                    double lx = it.Left;
                    if (lx < minL) minL = lx;
                    if (lx > maxL) maxL = lx;
                }
                double colLogical = (maxL - minL) / (layer.PathList.Count - 1);
                if (colLogical <= 0) return false;

                double visibleColumns = (x1 - x0) / colLogical;
                int s = (int)Math.Ceiling(visibleColumns / vp);
                if (s < 1) s = 1;

                vx0 = x0 - colLogical;          // 左右各多留一列，避免边缘缺口
                vx1 = x1 + colLogical;
                step = s;
                return true;
            }
            catch { return false; }
        }

        // 计算 Fill 节点层当前应绘制的可见水平区间与抽稀步长。
        // 基准用最近一个“有真实宽度”的祖先(节点 Canvas)做 TransformToVisual，绕开本控件 0×0 导致的原点错乱；
        // 本控件在其 StackPanel 内竖排、X 原点与祖先一致(=0)，故祖先视口逆变换出的区间即圆点本地 x 区间。
        // 返回 false 表示拿不到可靠参数（退回全画，宁可慢不可错）。
        private bool TryGetFillView(out double vx0, out double vx1, out int step)
        {
            vx0 = double.NegativeInfinity; vx1 = double.PositiveInfinity; step = 1;
            var sv = _host;
            if (sv == null) { EnsureScrollHook(); sv = _host; }
            var layer = Layer;
            if (sv == null) return false;
            double vp = sv.ViewportWidth > 0 ? sv.ViewportWidth : sv.ActualWidth;
            if (vp <= 0) return false;
            if (layer == null || layer.PathList == null || layer.PathList.Count < 2) return false;
            try
            {
                // 内容水平包围盒(minL/maxL)与列间距 colLogical 是静态量，随缩放/滞动不变，只在 PathList 内容变化时重算并缓存。
                // 旧写法每次 OnRender 都遍历整层 PathList 取 .Bounds（宽花型上千列）→单次 Fill ~5-6ms，是开穿经面板滞动卡的主因。
                // 失效信号：显式 InvalidateContentSize(层/几何变) + 层引用变 + 列数变（三重兼底防错）。
                if (_fillBoundsDirty || !ReferenceEquals(_fillBoundsLayer, layer) || _fillBoundsCount != layer.PathList.Count)
                {
                    double bMin = double.MaxValue, bMax = double.MinValue;
                    foreach (var it in layer.PathList)
                    {
                        var g = it.PathGeo; if (g == null) continue;
                        double cx = g.Bounds.X + g.Bounds.Width / 2.0;
                        if (cx < bMin) bMin = cx;
                        if (cx > bMax) bMax = cx;
                    }
                    double bw = bMax - bMin;
                    if (bw <= 0 || layer.PathList.Count < 2) return false;   // 不可信：不缓存，退回全画
                    double cl = bw / (layer.PathList.Count - 1);
                    if (cl <= 0) return false;
                    _fillMinColX = bMin; _fillMaxColX = bMax; _fillColLogical = cl;
                    _fillBoundsLayer = layer; _fillBoundsCount = layer.PathList.Count; _fillBoundsDirty = false;
                }
                double minL = _fillMinColX, maxL = _fillMaxColX;
                double colLogical = _fillColLogical;

                // 用本控件自身做基准，使视口区间与 colX(几何本地 x)同处一个坐标系。
                // 旧写法用“有真实宽度的祖先 reff”做基准，但 reff 与本 0×0 控件的 x 原点并不总一致：
                // 穿经点阵与主画布共享滚动区、主画布被滚到极大偏移时，reff 逆变换出的区间(实测 165582)
                // 与圆点实际本地区间(0..N)完全错位 → 整层被误裁光 → 一个彩色点都不画。
                var gt = this.TransformToVisual(sv);
                var inv = gt?.Inverse;
                if (inv == null) return false;
                Point a = inv.Transform(new Point(0, 0));
                Point b = inv.Transform(new Point(vp, 0));
                double x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X);
                if (x1 <= x0) return false;

                // 视口区间与内容包围盒不相交 = 当前横向滚动位置下确实无圆点可见（本控件与圆点几何同一坐标系，判定可靠），
                // 不再退回“全画”，而是直接按该(屏外)窗口返回 true，让上面的绘制循环自然裁光、画 0 个。
                // 旧代码此处 return false 会退回全画(实测画 16550 个屏外点)，是宽花型开穿经面板滞动卡的主因。
                // 旧 reff 跨坐标空间“误裁光→一个点都不画”的坑，已因改用 this.TransformToVisual 基准而消失。
                if (x1 < minL || x0 > maxL)
                {
                    vx0 = x0; vx1 = x1; step = 1;   // 屏外窗口→循环内 colX 全部越界→自然画 0 个
                    return true;
                }

                double visibleColumns = (x1 - x0) / colLogical;
                int s = (int)Math.Ceiling(visibleColumns / vp);   // 每设备像素塞不下一列时抽稀
                if (s < 1) s = 1;
                vx0 = x0 - colLogical * 2;          // 左右各多留几列，避免边缘缺口
                vx1 = x1 + colLogical * 2;
                step = s;
                return true;
            }
            catch { return false; }
        }

        // 从本控件往上找最近一个有真实宽度的祖先（停在滚动区之前），作为可靠的变换基准。
        private Visual FindRealWidthAncestor(ScrollViewer sv)
        {
            var p = VisualTreeHelper.GetParent(this);
            while (p != null && !ReferenceEquals(p, sv))
            {
                var fe = p as FrameworkElement;
                if (fe != null && fe.ActualWidth > 0) return p as Visual;
                p = VisualTreeHelper.GetParent(p);
            }
            return null;
        }

        // 实时量取本控件到窗口根的总设备倍率：LayoutTransform 缩放 × 屏幕 DPI。
        // 拿不到(未入树/已释放)时回退 1.0，描边退回纯倍数逻辑，不影响绘制。
        private double GetDeviceScale()
        {
            try
            {
                var wnd = Window.GetWindow(this);
                if (wnd == null) return 1.0;
                // TransformToVisual 返回 GeneralTransform，转 MatrixTransform 才能拿仿射矩阵
                var mt = this.TransformToVisual(wnd) as MatrixTransform;
                if (mt == null) return 1.0;
                var m = mt.Value;
                double sx = Math.Sqrt(m.M11 * m.M11 + m.M12 * m.M12);
                var ct = PresentationSource.FromVisual(wnd)?.CompositionTarget;
                double dpi = ct != null ? ct.TransformToDevice.M11 : 1.0;
                double scale = sx * dpi;
                return scale > 1e-6 ? scale : 1.0;
            }
            catch { return 1.0; }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            // Stroke 层：上报真实内容尺寸。因其 ItemsPanel 已改为 Canvas(子项叠在 0,0)，上报尺寸不再推开兄弟层，
            // 但能给元素一个正确的布局槽位，使 TransformToVisual(祖先ScrollViewer) 的原点可靠——视口裁剪硬依赖此。
            // Fill 层：保持 0×0(其高度由显式 Height 绑定决定)，不上报宽度以免扰动节点面板布局/对齐。
            if (_active && Mode == CombRenderMode.StrokeOffset)
            {
                if (_sizeDirty)
                {
                    ComputeContentSize();
                    _sizeDirty = false;
                }
                return _contentSize;
            }
            return new Size(0, 0);
        }

        protected override void OnRender(DrawingContext dc)
        {
            _culledLast = false;
            if (!_active || !IsVisible) return;
            var layer = Layer;
            if (layer == null || layer.PathList == null) return;

            bool stroke = Mode == CombRenderMode.StrokeOffset;
            double thickness = PenThickness;

            // 按颜色索引缓存 Pen/Brush，避免 4160 项重复分配
            var brushByIndex = new Dictionary<int, Brush>();

            if (!stroke)
            {
                // 节点圆点(Fill)：整层按颜色合并成单一 GeometryGroup、每种颜色只 DrawGeometry 一次。
                // 实测：逐个 dc.DrawEllipse 会产生 ~4160/层的独立光栅化指令，milcore 合成耗时秒级；
                // 合并成一个几何(与中心黑 Path 同款做法)后光栅化代价骤降。圆点中心/半径/画刷公式与逐个画完全一致。
                // 外层非等比缩放(ScaleX 跟主画布、ScaleY 固定)，竖向半径 ry=几何半径*DotScale，
                // 横向 rx=ry*AnisoScaleY/AnisoScaleX 反向补偿，使设备两轴半径相等(正圆)。
                // 视口裁剪 + 远景抽稀：只画当前视口内的列，把渲染线程光栅化量压到视口宽度级别。
                double fvx0, fvx1; int fstep;
                bool fcull = TryGetFillView(out fvx0, out fvx1, out fstep);
                _culledLast = fcull;
                double lastFillX = double.NegativeInfinity;   // 位置抽稀：上一个已画圆点的本地 x
                var geoByColor = new Dictionary<int, GeometryGroup>();
                // 圆点中心 colX 与列下标一致（CreateBasicComb 里第 i 列节点圆点中心 x==i，实测 colX=[0,count-1]
                // 且随下标单调），而视口区间 fvx0/fvx1 也在同一局部单位，故可把遍历直接收到可见列切片：
                // 将每帧 O(花宽) 降为 O(可见列)。宽花型开穿经面板滞动时，Fill 整层重绘（本层 PathList
                // 上千项 × 6 层）就是“开穿经后滞轮卡”的主因（实测单次 Fill ~5-6ms）。放宽 1 列冗余 + 内部仍按真实 colX 复核。
                int fillTotal = layer.PathList.Count;
                int fillFrom = 0, fillTo = fillTotal - 1;
                if (fcull)
                {
                    int fs = (int)Math.Floor(fvx0) - 1; if (fs > fillFrom) fillFrom = fs;
                    int fe = (int)Math.Ceiling(fvx1) + 1; if (fe < fillTo) fillTo = fe;
                }
                for (int fillIdx = fillFrom; fillIdx <= fillTo; fillIdx++)
                {
                    var item = layer.PathList[fillIdx];
                    var geo = item.PathGeo;
                    if (geo == null) continue;

                    var b0 = geo.Bounds;
                    double colX = b0.X + b0.Width / 2.0;
                    if (fcull && (colX < fvx0 || colX > fvx1)) continue;   // 视口裁剪：屏外列不画

                    Brush brush;
                    if (!brushByIndex.TryGetValue(item.Color, out brush))
                    {
                        brush = GetLayerBrush(item.Color, UseJacLayerColors, true);    // 节点圆点：本模式受 layerIsSHow 管
                        brushByIndex[item.Color] = brush;
                    }
                    if (brush == null) continue;   // 空穿(色号200/越界)：不画

                    var b = geo.Bounds;
                    double ry = (b.Height / 2.0) * DotScale;
                    double rx = (AnisoScaleX > 0.0 && AnisoScaleY > 0.0) ? ry * AnisoScaleY / AnisoScaleX : ry;
                    var center = new Point(b.X + b.Width / 2.0, b.Y + b.Height / 2.0);

                    // 远景抽稀(位置法)：圆点设备宽=2*rx*ScaleX=2*ry*AnisoScaleY(与缩放无关的常量)，而相邻列设备间距=colLogical*ScaleX 随缩放变。
                    // 缩小时圆点大量重叠，抽到“中心相距≈一个点宽”即视觉无损；放大时点距>点宽，minGap(=rx*1.6，rx 已含缩放)自动 < 列距 -> 每列都画。
                    // 位置法天然按“真实圆点”计距、空穿列不参与，故不会像定步长那样与 JB 把“一穿一空”周期走样。
                    if (fcull)
                    {
                        double minGap = rx * 1.6;   // ≈点宽留 20% 重叠，保证连续实心带
                        if (colX - lastFillX < minGap) continue;
                        lastFillX = colX;
                    }

                    GeometryGroup gg;
                    if (!geoByColor.TryGetValue(item.Color, out gg))
                    {
                        gg = new GeometryGroup();
                        geoByColor[item.Color] = gg;
                    }
                    gg.Children.Add(new EllipseGeometry(center, rx, ry));
                }
                foreach (var kv in geoByColor)
                    dc.DrawGeometry(brushByIndex[kv.Key], null, kv.Value);
            }
            else
            {
                // 路径线(StrokeOffset)：逐项 PushTransform+DrawGeometry，但先做视口裁剪 + 远景抽稀。
                // 实测：~25000 条全画时耗时随条数线性；合并成单几何反而卡死。
                // 本控件 MeasureOverride 已对 stroke 上报真实尺寸 + ItemsPanel 改 Canvas 重叠，TransformToVisual 坐标可靠，裁剪可用。
                double vx0, vx1; int step;
                bool cull = TryGetStrokeView(out vx0, out vx1, out step);
                _culledLast = cull;
                int visIdx = 0;

                // ---- 描边底衬：用半透明黑色粗线保证任何背景上垫纱路径可见 ----
                // 前景线宽优先取每列的 pathLineSize(参数窗“垫纱宽度”，RefreshLayingStyle 会刷到各 item)，
                // 未设置(≤0)时回退 PenThickness。主画布 ConnectCombManager 已改用本控件，必须兼容宽度设置。
                // 描边宽度按设备像素兜底：量出当前总倍率(DIP→设备像素，含画布缩放与屏幕 DPI)，
                // 保证描边总比前景线两侧共多出 ≥0.8 设备像素，任意缩放下都可见。
                double deviceScale = GetDeviceScale();
                var outlineBrush = new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)); // ~23% 黑，用户反馈 90 偏暗，提亮
                outlineBrush.Freeze();

                // 按(色号,线宽)缓存前景 Pen，按线宽缓存描边 Pen，避免循环内重复 new
                var penByColorWidth = new Dictionary<(int, double), Pen>();
                var outlinePenByWidth = new Dictionary<double, Pen>();

                foreach (var item in layer.PathList)
                {
                    var geo = item.PathGeo;
                    if (geo == null) continue;

                    if (cull)
                    {
                        var gb = geo.Bounds;
                        double l = gb.Left + item.Left, r = gb.Right + item.Left;
                        if (r < vx0 || l > vx1) continue;
                        if ((visIdx++ % step) != 0) continue;
                    }

                    double w = item.pathLineSize > 0 ? item.pathLineSize : thickness;

                    Pen outlinePen;
                    if (!outlinePenByWidth.TryGetValue(w, out outlinePen))
                    {
                        double fgDeviceWidth = w * deviceScale;
                        // 描边总宽 = max(前景1.3倍, 前景+两侧共约0.8px)：用户逐轮实测逐档减细(3倍→2倍→1.6倍→1.3倍)
                        double outlineDeviceWidth = Math.Max(fgDeviceWidth * 1.3, fgDeviceWidth + 0.8);
                        outlinePen = new Pen(outlineBrush, outlineDeviceWidth / deviceScale);
                        outlinePen.Freeze();
                        outlinePenByWidth[w] = outlinePen;
                    }

                    Pen pen;
                    if (!penByColorWidth.TryGetValue((item.Color, w), out pen))
                    {
                        Brush brush;
                        if (!brushByIndex.TryGetValue(item.Color, out brush))
                        {
                            // 垫纱线：不受 layerIsSHow 影响（第三个参数 false）——线画不画只看 PathGeo 有没有几何，
                            // 机型「显示=0」的梳在这里本来就拿不到 streamGeometry，不需要开关再挡一道。
                            brush = GetLayerBrush(item.Color, UseJacLayerColors, false);
                            brushByIndex[item.Color] = brush;
                        }
                        if (brush == null) { penByColorWidth[(item.Color, w)] = null; continue; }
                        pen = new Pen(brush, w);
                        pen.Freeze();
                        penByColorWidth[(item.Color, w)] = pen;
                    }
                    if (pen == null) continue;

                    dc.PushTransform(new TranslateTransform(item.Left, 0));
                    dc.DrawGeometry(null, outlinePen, geo);   // 底衬描边
                    dc.DrawGeometry(null, pen, geo);           // 前景梳色线
                    dc.Pop();
                }
            }
        }
    }
}
