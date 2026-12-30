using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace WarpKnittingCAD
{
    internal enum YarnPart { Underlap, Crown, Legs, InterlockedCrown, HeldFloat }

    // Built alongside solved geometry. No conversion of large WPF paths on the UI thread.
    internal sealed class PreviewLines
    {
        internal readonly StreamGeometry Path = new StreamGeometry();
        internal double Error;
        internal int Changed, Removed;
        internal bool Accept(double deviation, int removed)
        {
            if (!(deviation <= .0225)) return false;
            Error = Math.Max(Error,deviation);
            Changed++;
            Removed += removed;
            return true;
        }
    }

    // Record a second stream only for long yarns. A section always starts on a
    // real figure boundary, never in a continuous stroke (caps and joins matter).
    internal sealed class YarnPathWriter : IDisposable
    {
        readonly ScreenStroke screen;
        readonly StreamGeometryContext full;
        readonly StreamGeometry source;
        readonly YarnLayers owner;
        readonly int limit;
        readonly List<StreamGeometry> sections;
        StreamGeometry current;
        StreamGeometryContext chunk;
        int figures;

        internal YarnPathWriter(StreamGeometry path, YarnLayers layers = null, int size = 32)
        {
            source = path;
            if (layers?.Screen != null) {
                screen = new ScreenStroke(size);
                layers.Screen.Add(path,screen);
                return;
            }
            full = path.Open();
            owner = layers;
            limit = size;
            if (owner != null) sections = new List<StreamGeometry>();
        }

        void FinishSection()
        {
            if (chunk == null) return;
            chunk.Close();
            chunk = null;
            current.Freeze();
            if (!current.Bounds.IsEmpty) sections.Add(current);
        }

        public void Dispose()
        {
            if (screen != null) { screen.Finish(); return; }
            full.Close();
            FinishSection();
            if (sections != null && sections.Count > 1)
                owner.RegisterSections(source,sections);
        }

        internal void BeginFigure(Point p, bool filled, bool closed)
        {
            if (screen != null) { screen.Move(p,filled,closed); return; }
            full.BeginFigure(p,filled,closed);
            if (owner == null) return;
            if (figures++ % limit == 0)
            {
                FinishSection();
                current = new StreamGeometry { FillRule = source.FillRule };
                chunk = current.Open();
            }
            chunk.BeginFigure(p,filled,closed);
        }

        internal void LineTo(Point p, bool stroke, bool smooth)
        {
            if (screen != null) { screen.Line(p,stroke,smooth); return; }
            full.LineTo(p,stroke,smooth);
            chunk?.LineTo(p,stroke,smooth);
        }

        internal void BezierTo(Point a, Point b, Point c, bool stroke, bool smooth)
        {
            if (screen != null) { screen.Curve(a,b,c,stroke,smooth); return; }
            full.BezierTo(a,b,c,stroke,smooth);
            chunk?.BezierTo(a,b,c,stroke,smooth);
        }

        internal void ArcTo(Point p, Size size, double angle, bool large, SweepDirection direction, bool stroke, bool smooth)
        {
            if (screen != null) { screen.Arc(p,size,angle,large,direction,stroke,smooth); return; }
            full.ArcTo(p,size,angle,large,direction,stroke,smooth);
            chunk?.ArcTo(p,size,angle,large,direction,stroke,smooth);
        }
    }

    // Paths share a coordinate system. The worker freezes them before publication.
    internal sealed partial class YarnLayers
    {
        public int MachineIndex;
        internal PreviewLines LegPreview, BridgePreview;
        Dictionary<StreamGeometry,(StreamGeometry[] paths,PreviewBounds index)> sections;

        internal void RegisterSections(StreamGeometry source,List<StreamGeometry> paths)
        {
            if (sections == null)
                sections = new Dictionary<StreamGeometry,(StreamGeometry[],PreviewBounds)>();
            sections.Add(source,(paths.ToArray(),PreviewBounds.Build(paths.Count,i => paths[i].Bounds,() => false)));
        }

        internal void ForgetSections(StreamGeometry unused)
        {
            if (unused != null) {
                sections?.Remove(unused);
                if(Screen!=null && Screen.TryGetValue(unused,out var discarded)) {
                    Screen.Remove(unused);
                    discarded.Discard();
                }
            }
        }

        internal Geometry VisiblePath(StreamGeometry source, Rect viewport, PreviewMetrics metrics)
        {
            if (sections == null || !sections.TryGetValue(source,out var set)) return source;
            metrics.Sections += set.paths.Length;
            if (viewport.Contains(source.Bounds))
            {
                metrics.FullPaths++;
                return source;
            }

            // Collect indices before allocating any WPF objects. The request owns this
            // scratch list, and a single worker consumes it in drawing order.
            var hits = metrics.SectionHits;
            hits.Clear();
            foreach (int i in set.index.Visible(viewport)) hits.Add(i);
            int skipped = set.paths.Length - hits.Count;
            metrics.CandidateSections += skipped;
            // Small selections need at most a two-child group. Larger groups
            // only paid off at high discard ratios in the 4.2.58 preview logs.
            int threshold = hits.Count <= 2 ? 60 : 75;
            if (hits.Count > 1 && 100L * skipped < (long)threshold * set.paths.Length)
            {
                metrics.FullPaths++;
                return source;
            }

            metrics.SkippedSections += skipped;
            if (hits.Count == 0) return null;
            metrics.ClippedPaths++;
            if (hits.Count == 1) return set.paths[hits[0]];
            var visible = new GeometryGroup { FillRule = source.FillRule };
            foreach (int i in hits) visible.Children.Add(set.paths[i]);
            return visible;
        }

        // The original frozen geometry remains the source for bounds, export and close views.
        internal StreamGeometry PreviewPath(YarnPart layer, StreamGeometry original, double scale,
            double width, PreviewMetrics metrics)
        {
            if (metrics == null || !(metrics.DisplayScale > 0) || width * scale >= 1.65 ||
                width * metrics.DisplayScale >= 2) return original;
            var preview = layer == YarnPart.Legs ? LegPreview :
                layer == YarnPart.Underlap ? BridgePreview : null;
            if (preview == null || preview.Changed == 0 ||
                preview.Error * Math.Max(scale,metrics.DisplayScale) > .18) return original;
            metrics.Simplified += preview.Changed;
            metrics.Removed += preview.Removed;
            metrics.MaxError = Math.Max(metrics.MaxError,preview.Error * metrics.DisplayScale);
            return preview.Path;
        }
        internal StreamGeometry Underlap;
        internal StreamGeometry VMarks;
        internal readonly StreamGeometry Crown = new StreamGeometry();
        internal readonly StreamGeometry Legs = new StreamGeometry();
        internal readonly StreamGeometry InterlockedCrown = new StreamGeometry();
        internal readonly StreamGeometry HeldFloat = new StreamGeometry();

        internal StreamGeometry PathFor(YarnPart part) => Exact(KeyFor(part));

        internal StreamGeometry KeyFor(YarnPart part)
        {
            switch (part)
            {
                case YarnPart.Crown: return Crown;
                case YarnPart.Legs: return Legs;
                case YarnPart.InterlockedCrown: return InterlockedCrown;
                case YarnPart.HeldFloat: return HeldFloat;
                default: return Underlap;
            }
        }
    }

    internal sealed class DetailPainter : IDisposable
    {
        internal readonly List<SkiaSharp.SKPath> Selected=new List<SkiaSharp.SKPath>();
        internal readonly SkiaSharp.SKPath Path=new SkiaSharp.SKPath();
        readonly SkiaSharp.SKPaint paint=new SkiaSharp.SKPaint {
            IsAntialias=true, Style=SkiaSharp.SKPaintStyle.Stroke, StrokeJoin=SkiaSharp.SKStrokeJoin.Round };
        readonly SkiaSharp.SKCanvas canvas;
        readonly Func<bool> stop;
        readonly PreviewMetrics metrics;
        internal DetailPainter(SkiaSharp.SKCanvas target,Func<bool> cancel,PreviewMetrics counters)
        { canvas=target; stop=cancel; metrics=counters; }
        internal void Stroke(Pen pen,TranslateTransform offset=null)
        {
            if(stop())return;
            var color=((SolidColorBrush)pen.Brush).Color;
            paint.Color=new SkiaSharp.SKColor(color.R,color.G,color.B,color.A);
            paint.StrokeWidth=(float)pen.Thickness;
            paint.StrokeCap=pen.StartLineCap==PenLineCap.Round ? SkiaSharp.SKStrokeCap.Round : SkiaSharp.SKStrokeCap.Butt;
            if(offset!=null){canvas.Save();canvas.Translate((float)offset.X,(float)offset.Y);}
#if ENABLE_DEBUG
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            canvas.DrawPath(Path,paint);
#if ENABLE_DEBUG
            metrics.DetailTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-start;
#endif
            metrics.Primitives++;
            if(offset!=null)canvas.Restore();
        }
        public void Dispose(){paint.Dispose();Path.Dispose();}
    }

    internal sealed class YarnSurface
    {
        private readonly Pen edge, body, core, glint, distant, hair, lightFiber, darkFiber;
        private readonly Pen[] cylinder;
        private readonly double fuzz;
        internal double Width => edge.Thickness;
        private readonly TranslateTransform lightOffset;

        private readonly Lazy<YarnSurface> flat;
        internal Pen VectorPen => distant;
        private readonly string originalSpec;
        private readonly Color originalColor;
        internal YarnSurface Scaled(double factor) => new YarnSurface(originalSpec, originalColor, Width * factor);
        internal YarnSurface FlatEnds => flat?.Value ?? this;

        internal YarnSurface(string specification, Color color, double width)
            : this(specification, color, width, false) { }

        private YarnSurface(string specification, Color color, double width, bool flatEnds)
        {
            originalSpec = specification;
            originalColor = color;
            if (!flatEnds) flat = new Lazy<YarnSurface>(() => new YarnSurface(specification, color, width, true));
            string spec = specification ?? "";
            bool mono = spec.Contains("单丝");
            bool gloss = mono || spec.Contains("有光");
            bool textured = spec.Contains("低弹") || spec.Contains("棉") || spec.Contains("短纤");
            bool satin = spec.Contains("半光") || spec.Contains("锦纶");
            double shine = mono ? .78 : gloss ? .60 : satin ? .31 : textured ? .09 : .16;
            Color Shade(double factor, double white = 0)
            {
                byte Channel(byte c) => (byte)Math.Min(255, c * factor * (1 - white) + 255 * white);
                return Color.FromRgb(Channel(color.R), Channel(color.G), Channel(color.B));
            }
            Pen Stroke(Color c, double fraction, PenLineCap cap = PenLineCap.Round)
            {
                if (flatEnds) cap = PenLineCap.Flat;
                var pen = new Pen(new SolidColorBrush(c), width * fraction)
                {
                    LineJoin = PenLineJoin.Round, StartLineCap = cap,
                    EndLineCap = cap, DashCap = PenLineCap.Round
                };
                pen.Freeze();
                return pen;
            }
            distant = Stroke(Shade(1, shine * .08), 1);
            fuzz = mono ? 0 : textured ? 1 : gloss ? .12 : satin ? .33 : .45;
            hair = Stroke(Color.FromArgb(112, color.R, color.G, color.B), .026);
            lightFiber = Stroke(Color.FromArgb(78, 255, 255, 244), .023);
            darkFiber = Stroke(Color.FromArgb(62, 8, 16, 26), .028);
            cylinder = new Pen[10];
            for (int i = 0; i < cylinder.Length; i++)
            {
                double radius = 1 - i * .098;
                double light = Math.Sqrt(1 - radius * radius);
                cylinder[i] = Stroke(Shade(.38 + .60 * light, shine * .19 * light), radius);
            }
            edge = Stroke(Shade(textured ? .67 : .52), 1, cap: PenLineCap.Flat);
            body = Stroke(Shade(.87), .82);
            core = Stroke(Shade(1, shine * .22), .56);
            glint = Stroke(Shade(1, shine), mono ? .10 : gloss ? .16 : .32);
            lightOffset = new TranslateTransform(-width * .12, -width * .10);
            lightOffset.Freeze();
        }

        internal void PaintDetail(DetailPainter target,double scale)
        {
            if(Width*scale<1.65){target.Stroke(distant);return;}
            target.Stroke(edge);
            target.Stroke(body);
            target.Stroke(core);
            target.Stroke(glint,lightOffset);
        }

        internal void Paint(DrawingContext dc, Geometry path, double scale, PreviewMetrics metrics = null)
        {
            double pixels = Width * scale;
            if (metrics != null) metrics.Primitives += pixels < 1.65 ? 1 : pixels >= 5 ? cylinder.Length + 1 : 4;
            if (pixels < 1.65)
            {
                dc.DrawGeometry(null, distant, path);
                return;
            }
            if (pixels >= 5)
            {
                foreach (var pen in cylinder) dc.DrawGeometry(null, pen, path);
            }
            else
            {
                dc.DrawGeometry(null, edge, path);
                dc.DrawGeometry(null, body, path);
                dc.DrawGeometry(null, core, path);
            }
            dc.PushTransform(lightOffset);
            dc.DrawGeometry(null, glint, path);
            dc.Pop();
        }

        // Draw in the lower yarn's tangent frame. The flattened part widens gradually
        // and the occluding yarn casts a soft shadow only across this contact.
        internal void Contact(DrawingContext dc, Point point, Vector tangent, double reach, bool shade)
        {
            double radius = Width * (.52 + .13 * fuzz);
            dc.PushTransform(new MatrixTransform(tangent.X, tangent.Y, -tangent.Y, tangent.X, point.X, point.Y));
            if (!shade)
            {
                dc.DrawEllipse(edge.Brush, null, new Point(), reach, radius);
                dc.DrawEllipse(body.Brush, null, new Point(), reach * .90, radius * .89);
            }
            else
            {
                dc.DrawEllipse(ContactShadow, null, new Point(Width * .08, 0), reach, radius);
            }
            dc.Pop();
        }

        private static readonly Brush ContactShadow = MakeShadow();
        private static Brush MakeShadow()
        {
            var brush = new RadialGradientBrush();
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(219, 1, 4, 9), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(146, 1, 4, 9), .53));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 1, 4, 9), 1));
            brush.Freeze();
            return brush;
        }

        internal void Filaments(DrawingContext dc, List<YarnScene.Span> spans, int seed, PreviewMetrics metrics = null)
        {
            if (fuzz == 0 || spans.Count == 0) return;
            uint state = 0;
            double Noise()
            {
                state = unchecked(1664525u * state + 1013904223u);
                return state / 4294967296d;
            }
            var flyaways = new StreamGeometry();
            var highlights = new StreamGeometry();
            var grooves = new StreamGeometry();
            using (var hairs = flyaways.Open())
            using (var bright = highlights.Open())
            using (var dark = grooves.Open())
            {
                foreach (var span in spans)
                {
                    state = unchecked((uint)(seed * 397 ^ span.Ordinal * 16777619));
                    double length = span.Delta.Length;
                    Vector t = span.Delta / length;
                    Vector n = new Vector(-t.Y, t.X);
                    double count = length / Width * (3 + fuzz * 11);
                    int samples = (int)(count + Noise());
                    for (int i = 0; i < samples; i++)
                    {
                        double at = Noise() * length;
                        double run = Math.Min(length - at, Width * (.5 + 2.4 * Noise()));
                        double side = Noise() < .5 ? -1 : 1;
                        bool loose = Noise() < .21 * fuzz;
                        double rise = side * Width * (loose ? .22 + .72 * Noise() : .12);
                    // Let neighbouring filaments follow the same twisting bundle.
                    double twist = Math.Sin((span.Ordinal + at / length) * 1.6 + seed % 17);
                    if (!loose) rise *= twist;
                        double offset = side * Width * (loose ? .40 : Noise() * .37);
                        Point start = span.Start + t * at + n * offset;
                        var ctx = loose ? hairs : i % 2 == 0 ? bright : dark;
                        ctx.BeginFigure(start, false, false);
                        ctx.QuadraticBezierTo(start + t * (.57 * run) + n * rise,
                            start + t * run + n * (rise * (Noise() - .18)), true, false);
                    }
                }
            }
            if (metrics != null) metrics.Primitives += 3;
            dc.DrawGeometry(null, darkFiber, grooves);
            dc.DrawGeometry(null, lightFiber, highlights);
            dc.DrawGeometry(null, hair, flyaways);
        }
    }

    // Consecutive paths are usually adjacent needle columns. A bounds tree over
    // consecutive ranges preserves the exact paint order, including repeat copies.
    internal sealed class PreviewBounds
    {
        private readonly Rect[] tree;
        private readonly int leaves;
        private PreviewBounds(int count)
        {
            leaves = 1;
            while (leaves < count) leaves *= 2;
            tree = new Rect[2 * leaves];
        }

        internal static PreviewBounds Build(int count, Func<int,Rect> bounds, Func<bool> cancelled)
        {
            var index = new PreviewBounds(count);
            for (int i=0; i<index.leaves; i++)
            {
                if ((i & 63)==0 && cancelled()) return null;
                index.tree[index.leaves+i] = i<count ? bounds(i) : Rect.Empty;
            }
            for (int i=index.leaves-1; i>0; i--)
                index.tree[i] = Rect.Union(index.tree[2*i],index.tree[2*i+1]);
            return index;
        }

        internal IEnumerable<int> Visible(Rect region)
        {
            int node = 1;
            do
            {
                if (tree[node].IntersectsWith(region))
                {
                    if (node < leaves) { node *= 2; continue; }
                    yield return node-leaves;
                }
                while ((node & 1)!=0) node >>= 1;
                node++;
            } while (node != 1);
        }
    }

    // Per preview request. Layer passes include repeated tile work.
    internal sealed class PreviewMetrics
    {
#if ENABLE_DEBUG
        readonly HashSet<YarnLayers> yarns = new HashSet<YarnLayers>();
        readonly int[] layers = new int[5], samples = new int[5];
        readonly long[] segments = new long[5];
        readonly System.Diagnostics.Stopwatch sampling = new System.Diagnostics.Stopwatch();
        double min = double.MaxValue, max;
#endif
        public long Primitives, Contacts, IndexedSpans, Simplified, Removed, ScreenCommands, ScreenInput;
        public double MaxError;
        internal readonly object DetailToken=new object();
        internal readonly HashSet<(ScreenStroke,int)> SeenSections=new HashSet<(ScreenStroke,int)>();
        public int ExactDemand,ExactResizes,ExactMemoryEvictions,ExactBypass;
        public long ExactBuilt, ExactHits, ExactEvicted;
        public long Sections, SkippedSections, CandidateSections, FullPaths, ClippedPaths;
        internal readonly List<int> SectionHits = new List<int>();
        public double DisplayScale;
        internal long DetailTicks,SelectTicks,MergeTicks,NativeSections;
        [System.Diagnostics.Conditional("ENABLE_DEBUG")]
        public void Observe(YarnLayers yarn, YarnPart layer, double width, Geometry path)
        {
#if ENABLE_DEBUG
            yarns.Add(yarn);
            min = Math.Min(min,width);
            max = Math.Max(max,width);
            int i = (int)layer;
            layers[i]++;
            // Limit WPF geometry expansion to three paths per layer.
            if (path==null || samples[i] < 0 || samples[i] >= 3) return;
            sampling.Start();
            try
            {
                long count = 0;
                foreach (var figure in PathGeometry.CreateFromGeometry(path).Figures)
                    foreach (var s in figure.Segments)
                        count += s is PolyLineSegment l ? l.Points.Count :
                            s is PolyBezierSegment b ? b.Points.Count/3 :
                            s is PolyQuadraticBezierSegment q ? q.Points.Count/2 : 1;
                segments[i] += count;
                samples[i]++;
            }
            catch (Exception) { samples[i] = -1; }
            finally { sampling.Stop(); }
#endif
        }
#if ENABLE_DEBUG

        public override string ToString()
        {
            double lo = yarns.Count == 0 ? 0 : min * DisplayScale;
            long estimate = ScreenCommands==0 ? 0 : -1;
            for (int i=0;i<layers.Length;i++)
            {
                if (samples[i] < 0) { estimate = -1; break; }
                if (samples[i] > 0) estimate += segments[i]*layers[i]/samples[i];
            }
            return FormattableString.Invariant($"yarns={yarns.Count} widthPx={lo:F3}..{max*DisplayScale:F3} underlap={layers[0]} crown={layers[1]} legs={layers[2]} interlocked={layers[3]} held={layers[4]} primitives={Primitives} contacts={Contacts} indexedSpans={IndexedSpans} segmentEstimate={estimate} samples={samples.Sum()} sampleMs={sampling.ElapsedMilliseconds} simplified={Simplified} removedSegments={Removed} maxErrorPx={MaxError:F4} exactBuilt={ExactBuilt} exactHits={ExactHits} exactEvicted={ExactEvicted} exactDemand={ExactDemand} exactResizes={ExactResizes} exactMemoryEvictions={ExactMemoryEvictions} exactBypass={ExactBypass} sections={Sections} skippedSections={SkippedSections} candidateSections={CandidateSections} fullPaths={FullPaths} clippedPaths={ClippedPaths}");
        }
#endif
    }

    internal sealed partial class YarnScene
    {
        internal int RepeatWidth;
        internal bool TechnicalBack { get; set; }
        internal bool QuickPreview { get; set; }

        // Keep the filament seed stable when viewing the other side.
        private readonly Dictionary<(bool front, int bar), List<(YarnLayers yarn, YarnSurface surface, int seed)>> groups =
            new Dictionary<(bool, int), List<(YarnLayers, YarnSurface, int)>>();
        // Share frozen centerlines only. Preserve the yarn seeds and layer order.
        internal YarnScene ForExport(double factor)
        {
            var copy = new YarnScene { RepeatWidth = RepeatWidth, TechnicalBack = TechnicalBack };
            var materials = new Dictionary<YarnSurface,YarnSurface>();
            foreach (var group in groups)
            {
                var strands = new List<(YarnLayers,YarnSurface,int)>(group.Value.Count);
                foreach (var strand in group.Value)
                {
                    if (!materials.TryGetValue(strand.surface, out var surface))
                        materials.Add(strand.surface, surface = strand.surface.Scaled(factor));
                    strands.Add((strand.yarn.ForExportLayer(),surface,strand.seed));
                }
                copy.groups.Add(group.Key,strands);
            }
            return copy;
        }

        private int nextSeed;
        private readonly Dictionary<(bool,int,YarnPart),PreviewBounds> previewBounds =
            new Dictionary<(bool,int,YarnPart),PreviewBounds>();
        private double previewWidth;
        private volatile (bool front, int bar, YarnPart layer)[] faceOrder;

        internal void Add(YarnLayers yarn, YarnSurface surface, bool front) => AddBar(yarn, surface, front, 0);

        internal void AddBar(YarnLayers yarn, YarnSurface surface, bool front, int bar)
        {
            if (yarn?.Underlap == null) return;
            if (!groups.TryGetValue((front, bar), out var group))
            {
                groups.Add((front, bar), group = new List<(YarnLayers, YarnSurface, int)>());
                faceOrder = null;
            }
            group.Add((yarn, surface, ++nextSeed * 7919));
            previewWidth = Math.Max(previewWidth,surface.Width);
            if (previewBounds.Count != 0) previewBounds.Clear();
            screenIndex.Clear();
        }

        // Draw from far to near. At a knitted joint the next eye passes through
        // the old crown. A supported float is approximated between these planes.
        // Everywhere else retain the normal machine order, including free floats.
        private (bool front, int bar, YarnPart layer)[] BuildFaceOrder()
        {
            var order = new List<(bool, int, YarnPart)>(groups.Count * 5);
            foreach (bool front in new[] { false, true })
            {
                var bars = groups.Keys.Where(g => g.front == front).Select(g => g.bar).OrderBy(i => i).ToArray();
                // Machine indices increase from front to back. Each bed has its
                // own nearest bar. Viewing the reverse then reverses the complete stack.
                if (!front) Array.Reverse(bars);
                var stack = new List<(bool, int, YarnPart)>(5 * bars.Length);
                foreach (int bar in bars) stack.Add((front, bar, YarnPart.Underlap));
                for (int i = bars.Length - 1; i >= 0; i--) stack.Add((front, bars[i], YarnPart.InterlockedCrown));
                foreach (int bar in bars) stack.Add((front, bar, YarnPart.HeldFloat));
                for (int i = bars.Length - 1; i >= 0; i--)
                {
                    stack.Add((front, bars[i], YarnPart.Crown));
                    stack.Add((front, bars[i], YarnPart.Legs));
                }
                if (!front) stack.Reverse();
                order.AddRange(stack);
            }
            return order.ToArray();
        }

        internal readonly struct Span
        {
            internal readonly Point Start;
            internal readonly Vector Delta;
            internal readonly int Owner, Ordinal;
            internal Span(Point a, Point b, int owner, int ordinal)
            {
                Start = a;
                Delta = b - a;
                Owner = owner;
                Ordinal = ordinal;
            }
        }

        private sealed class Part
        {
            internal Geometry Path;
            internal YarnSurface Surface;
            internal int Seed;
            internal readonly List<Span> Segments = new List<Span>();
            internal readonly List<(Point point, Vector tangent, double reach)> Contacts =
                new List<(Point, Vector, double)>();
        }

        // A spatial grid keeps the search local even on wide multi-bar designs.
        private static void Index(Part part, List<Part> parts, Dictionary<(int, int), List<Span>> cells,
            Rect region, double cell)
        {
            int owner = parts.Count - 1, ordinal = 0;
            void Insert(Point a, Point b)
            {
                ordinal++;
                if (!region.IntersectsWith(new Rect(a, b)) || (a - b).LengthSquared < 1e-14) return;
                var span = new Span(a, b, owner, ordinal);
                part.Segments.Add(span);
                int x0 = (int)Math.Floor(Math.Min(a.X, b.X) / cell), x1 = (int)Math.Floor(Math.Max(a.X, b.X) / cell);
                int y0 = (int)Math.Floor(Math.Min(a.Y, b.Y) / cell), y1 = (int)Math.Floor(Math.Max(a.Y, b.Y) / cell);
                for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                {
                    if (!cells.TryGetValue((x, y), out var bucket)) cells.Add((x, y), bucket = new List<Span>());
                    foreach (var lower in bucket)
                    {
                        if (lower.Owner == owner) continue;
                        double cross = Vector.CrossProduct(span.Delta, lower.Delta);
                        double sine = Math.Abs(cross) / (span.Delta.Length * lower.Delta.Length);
                        if (sine < .19) continue;
                        Vector gap = lower.Start - a;
                        double u = Vector.CrossProduct(gap, lower.Delta) / cross;
                        double v = Vector.CrossProduct(gap, span.Delta) / cross;
                        if (u <= .0001 || u >= .9999 || v <= .0001 || v >= .9999) continue;
                        Point hit = a + u * span.Delta;
                        if (Math.Floor(hit.X / cell) != x || Math.Floor(hit.Y / cell) != y) continue;
                        // Project the covering diameter along the lower yarn and leave a
                    // shoulder for the shadow on each side of the crossing.
                    double lowerWidth = parts[lower.Owner].Surface.Width;
                    double reach = Math.Min((part.Surface.Width * .75 + lowerWidth * .80) / sine,
                            Math.Min(v, 1 - v) * lower.Delta.Length);
                        if (reach < .42 * lowerWidth) continue;
                        parts[lower.Owner].Contacts.Add((hit, lower.Delta / lower.Delta.Length, reach));
                    }
                    bucket.Add(span);
                }
            }
            // WPF flattens filled figures only. The source is a frozen, stroke-only path.
            var centerlines = PathGeometry.CreateFromGeometry(part.Path);
            foreach (var figure in centerlines.Figures) figure.IsFilled = true;
            foreach (var fig in centerlines.GetFlattenedPathGeometry(part.Surface.Width * .085, ToleranceType.Absolute).Figures)
            {
                Point start = fig.StartPoint;
                foreach (var item in fig.Segments)
                {
                    if (item is PolyLineSegment poly)
                    {
                        foreach (Point end in poly.Points) { Insert(start, end); start = end; }
                    }
                    else if (item is LineSegment line) { Insert(start, line.Point); start = line.Point; }
                }
            }
        }

        internal void Draw(DrawingContext dc, double scale) => DrawRegion(dc, scale, new Rect(-1e8, -1e8, 2e8, 2e8));

        internal void DrawRegion(DrawingContext dc, double scale, Rect region, Func<bool> cancelled = null, PreviewMetrics metrics = null)
        {
            if (RepeatWidth > 0)
            {
                // Match the canvas interval used to generate periodic copies.
                dc.PushClip(new RectangleGeometry(new Rect(-YarnView.RepeatOrigin, region.Top, RepeatWidth, region.Height)));
                try { PaintRegion(dc, scale, region, cancelled, metrics); }
                finally { dc.Pop(); }
            }
            else PaintRegion(dc, scale, region, cancelled, metrics);
        }

        // One scalable stroke per yarn section, in the same face order as the preview.
        internal void VisitPaths(Action<Geometry,Pen> visit)
        {
            var order = faceOrder ?? (faceOrder = BuildFaceOrder());
            for (int i=0;i<order.Length;i++)
            {
                var (front,bar,layer) = order[TechnicalBack ? order.Length-1-i : i];
                foreach (var strand in groups[(front,bar)])
                {
                    var yarn = strand.yarn;
                    var path = yarn.PathFor(layer);
                    if (strand.surface.Width <= 0 || path.Bounds.IsEmpty) continue;
                    bool flat = front != TechnicalBack ? layer == YarnPart.HeldFloat :
                        layer == YarnPart.Underlap && !yarn.PathFor(YarnPart.HeldFloat).Bounds.IsEmpty;
                    visit(path,(flat ? strand.surface.FlatEnds : strand.surface).VectorPen);
                }
            }
        }

        private void PaintRegion(DrawingContext dc, double scale, Rect region, Func<bool> cancelled, PreviewMetrics metrics, DetailPainter detail=null)
        {
            // Keep geometry, diameter and depth order. During a drag use the
            // single-stroke distant material even at high magnification.
            double maxWidth = previewWidth;
            if (maxWidth == 0)
                foreach (var group in groups.Values)
                    foreach (var strand in group) maxWidth = Math.Max(maxWidth, strand.surface.Width);
            region.Inflate(maxWidth * 4, maxWidth * 4);
            var protectedRegion = region;
            if (metrics != null && scale > 0) protectedRegion.Inflate(2 / scale,2 / scale);
            var parts = new List<Part>();
            var cells = new Dictionary<(int, int), List<Span>>();
            // Frozen scenes can be replayed on another STA. Publish only complete arrays.
            var order = faceOrder ?? (faceOrder = BuildFaceOrder());
            bool reverse = TechnicalBack;
            for (int i = 0; i < order.Length; i++)
            {
                var (front, bar, layer) = order[reverse ? order.Length - 1 - i : i];
                var strands = groups[(front,bar)];
                PreviewBounds index = null;
                if (cancelled != null && strands.Count >= 32)
                {
                    var key = (front,bar,layer);
                    lock (previewBounds) previewBounds.TryGetValue(key,out index);
                    if (index == null)
                    {
                        index = PreviewBounds.Build(strands.Count,k => strands[k].yarn.PathBounds(layer),cancelled);
                        if (index == null) return;
                        lock (previewBounds) previewBounds[key] = index;
                    }
                }
                foreach (int k in index?.Visible(region) ?? Enumerable.Range(0,strands.Count))
                {
                    if (cancelled?.Invoke() == true) return;
                    var strand = strands[k];
                    var yarn = strand.yarn;
                    // Materialize WPF commands only for the visible strands at detail zoom.
                    if (cancelled!=null && index==null && !region.IntersectsWith(yarn.PathBounds(layer))) continue;
                    // Filament seeds depend on the original flattened ordinal. Full exports
                    // and filament views therefore keep the complete WPF path.
                    bool partialDetail = yarn.Screen!=null && metrics!=null && scale>0;
                    if(detail!=null && (!partialDetail || scale*strand.surface.Width>=3.5))
                        throw new InvalidOperationException("WPF surface required");
                    var path = partialDetail ? yarn.KeyFor(layer) : yarn.PathFor(layer);
                    int seed = strand.seed + (int)(layer == YarnPart.InterlockedCrown ? YarnPart.Crown :
                        layer == YarnPart.HeldFloat ? YarnPart.Underlap : layer) * 137;
                    if (strand.surface.Width <= 0 || (!partialDetail && index == null && !region.IntersectsWith(path.Bounds))) continue;
                    // The first pass has a round cap beneath the join. Use a flat
                    // end on the later pass so it cannot paint a dark rim across
                    // the continuous strand, even when observing the reverse.
                    bool flat = front != TechnicalBack ? layer == YarnPart.HeldFloat :
                        layer == YarnPart.Underlap && !(partialDetail ? yarn.PathBounds(YarnPart.HeldFloat) : yarn.PathFor(YarnPart.HeldFloat).Bounds).IsEmpty;
                    var surface = flat ? strand.surface.FlatEnds : strand.surface;
                    path = yarn.PreviewPath(layer,path,scale,surface.Width,metrics);
                    Geometry paintPath;
                    if(partialDetail)
                    {
                        var stroke=yarn.Screen[path];
                        if(stroke.Bounds.IsEmpty || !protectedRegion.IntersectsWith(stroke.Bounds))continue;
                        if(detail!=null)
                        {
                            if(!stroke.SelectDetail(protectedRegion,detail,metrics,cancelled))continue;
                            metrics.ScreenInput+=stroke.Commands;
                            metrics.ScreenCommands+=detail.Path.VerbCount;
                            metrics.Observe(yarn,layer,surface.Width,null);
                            surface.PaintDetail(detail,scale);
                            continue;
                        }
                        paintPath=scale*surface.Width>=5
                            ? detailSections.Get(yarn,stroke,-1,path.FillRule,metrics)
                            : stroke.Visible(yarn,detailSections,protectedRegion,path.FillRule,metrics,cancelled);
                    }
                    else if(yarn.Screen==null && metrics!=null && scale>0 && scale*surface.Width<3.5)
                        paintPath=yarn.VisiblePath(path,protectedRegion,metrics);
                    else paintPath=path;
                    if (paintPath == null) continue;
                    metrics?.Observe(yarn,layer,surface.Width,paintPath);
                    if (QuickPreview)
                    {
                        surface.Paint(dc, paintPath, 0, metrics);
                        continue;
                    }
                    var part = new Part { Path = paintPath, Surface = surface, Seed = seed };
                    parts.Add(part);
                    if (scale * strand.surface.Width >= 3.5)
                        Index(part, parts, cells, region, Math.Max(.35, maxWidth * 3));
                }
            }
            foreach (var part in parts)
            {
                if (cancelled?.Invoke() == true) return;
                foreach (var c in part.Contacts) part.Surface.Contact(dc, c.point, c.tangent, c.reach, false);
                if (metrics != null)
                {
                    metrics.Contacts += part.Contacts.Count;
                    metrics.Primitives += 3L * part.Contacts.Count;
                    metrics.IndexedSpans += part.Segments.Count;
                }
                part.Surface.Paint(dc, part.Path, scale, metrics);
                if (scale * part.Surface.Width >= 5) part.Surface.Filaments(dc, part.Segments, part.Seed, metrics);
                foreach (var c in part.Contacts) part.Surface.Contact(dc, c.point, c.tangent, c.reach, true);
            }
        }
    }

    // Vector export and the detached preview cache use the same surface renderer.
    internal sealed class YarnView : FrameworkElement
    {
        internal const double RepeatOrigin = .5;
        internal static double LeftOrigin(int repeatWidth) => repeatWidth > 0 ? RepeatOrigin : 1;
        internal readonly YarnScene Scene = new YarnScene();

        internal void AttachTo(System.Windows.Controls.Canvas parent, double cropTop, int repeatWidth)
        {
            // Keep edge loops centered within a full repeat.
            System.Windows.Controls.Canvas.SetLeft(this, LeftOrigin(repeatWidth));
            System.Windows.Controls.Canvas.SetTop(this, -cropTop);
            Scene.RepeatWidth = repeatWidth;
            Width = parent.Width;
            Height = parent.Height;
            parent.Children.Add(this);
        }
        private double renderScale = double.PositiveInfinity;
        internal void SetScale(double value)
        {
            if (renderScale == value) return;
            renderScale = value;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) => Scene.Draw(dc, renderScale);
    }
}
