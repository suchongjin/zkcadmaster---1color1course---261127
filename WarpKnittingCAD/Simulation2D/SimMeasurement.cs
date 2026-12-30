using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WarpKnittingCAD
{
    internal sealed class HoleSample
    {
        internal Rect Bounds;
        internal double Area;
        internal BitmapSource Mask;
    }

    internal sealed partial class YarnScene
    {
        // Measure the projected yarn bodies only. Shadows and flyaway fibres do not close a pore.
        internal HoleSample Measure(Point p, int rows)
        {
            const int size = 768, sx = 64, mid = size / 2;
            double sy = sx * (double)rows;
            var region = new Rect(p.X - mid / (double)sx, p.Y - mid / sy, size / (double)sx, size / sy);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new MatrixTransform(sx, 0, 0, sy, -region.X * sx, -region.Y * sy));
                foreach (var group in groups.Values)
                foreach (var strand in group)
                {
                    double w = strand.surface.Width;
                    if (w <= 0) continue;
                    var clip = region;
                    clip.Inflate(w, w);
                    if (strand.yarn.Screen!=null && !Enum.GetValues(typeof(YarnPart)).Cast<YarnPart>()
                        .Any(part=>clip.IntersectsWith(strand.yarn.PathBounds(part)))) continue;
                    Pen pen = null;
                    void Stroke(Geometry path)
                    {
                        if (path == null || !clip.IntersectsWith(path.Bounds)) return;
                        if (pen == null) pen = new Pen(Brushes.Black, w) {
                            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                        dc.DrawGeometry(null, pen, path);
                    }
                    Stroke(strand.yarn.PathFor(YarnPart.Underlap));
                    Stroke(strand.yarn.PathFor(YarnPart.Crown));
                    Stroke(strand.yarn.PathFor(YarnPart.InterlockedCrown));
                    Stroke(strand.yarn.PathFor(YarnPart.HeldFloat));
                    Stroke(strand.yarn.PathFor(YarnPart.Legs));
                }
                dc.Pop();
            }
            var raster = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            raster.Render(visual);
            var pixels = new int[size * size];
            raster.CopyPixels(pixels, size * 4, 0);
            int seed = mid * size + mid;
            if (pixels[seed] < 0) return null; // alpha >= 128
            int left = mid, right = mid, top = mid, bottom = mid;
            var queue = new int[pixels.Length];
            int count = 0;
            void Visit(int i)
            {
                if (pixels[i] < 0) return;
                pixels[i] = -1;
                queue[count++] = i;
            }
            Visit(seed);
            for (int j = 0; j < count; j++)
            {
                int i = queue[j], x = i % size, y = i / size;
                if (x == 0 || y == 0 || x == size-1 || y == size-1) return null;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
                Visit(i-1); Visit(i+1); Visit(i-size); Visit(i+size);
            }
            int width = right-left+1, height = bottom-top+1;
            var mask = new int[width * height];
            for (int j = 0; j < count; j++)
            {
                int i = queue[j];
                mask[(i / size - top) * width + i % size - left] = 0x78006a78;
            }
            return new HoleSample {
                Bounds = new Rect(region.X + left / (double)sx, region.Y + top / sy, width / (double)sx, height / sy),
                Area = count / (sx * sy),
                Mask = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, mask, width * 4)
            };
        }

        internal bool HasBed(bool front) => groups.Keys.Any(g => g.front == front);
    }

    internal sealed partial class FabricBedField
    {
        internal double CourseBottom;

        internal void CollectPull(PullOverlay overlay, Rect bounds, int rows, Brush brush)
        {
            bounds.Inflate(1, 1d / rows);
            for (int i = (int)Math.Floor(bounds.Left * 2) - 2; i <= bounds.Right * 2 + 2; i++)
            for (int r = (int)Math.Floor((CourseBottom - bounds.Bottom) * rows) - 1;
                 r <= (CourseBottom - bounds.Top) * rows + 1; r++)
            {
                if (!nodes.TryGetValue(Key(i, r), out var n) || n.AboveLegs == 0) continue;
                // Applied traction before spring reactions, not the residual after relaxation.
                double pull = response * (structurePreview ? n.IncomingX + n.OutgoingX : n.Load);
                if (Math.Abs(pull) < 1e-6) continue;
                var start = new Point(i * .5 + n.Shift, CourseBottom - (r + Vertical(i, r)) / rows);
                if (!bounds.Contains(start)) continue;
                overlay.Add(start, pull, brush);
            }
        }
    }

    // Keep only local scalar samples. Never retain a live solver across draws.
    internal sealed class PullOverlay
    {
        private readonly List<(Point start, double pull, Brush brush)> samples =
            new List<(Point, double, Brush)>();

        internal void Add(Point start, double pull, Brush brush) => samples.Add((start, pull, brush));

        // Fixed scale across frames and both beds. Saturate below half a pitch.
        internal static double Length(double pull) => .09 + .37 * (Math.Abs(pull) / (.35 + Math.Abs(pull)));

        internal void Draw(DrawingContext dc, Rect hole, int rows, bool magnitude, bool numbers)
        {
            var center = new Point(hole.Left + hole.Width / 2, hole.Top + hole.Height / 2);
            var labels = numbers ? new List<Rect>() : null;
            foreach (var sample in samples.OrderBy(s => (s.start - center).LengthSquared).Take(48))
            {
                var start = sample.start;
                double length = magnitude ? Length(sample.pull) : .34;
                int sign = Math.Sign(sample.pull);
                double head = Math.Min(.11, length * .42);
                var tip = start + new Vector(sign * length, 0);
                var pen = new Pen(sample.brush, .042);
                dc.DrawLine(pen, start, tip);
                dc.DrawLine(pen, tip, tip + new Vector(-sign * head, head / rows));
                dc.DrawLine(pen, tip, tip + new Vector(-sign * head, -head / rows));
                if (!numbers || labels.Count >= 8) continue;

                string value = Math.Abs(sample.pull) < .005
                    ? (sign > 0 ? "+<0.01" : "−<0.01")
                    : sample.pull.ToString("+0.00;-0.00", CultureInfo.InvariantCulture);
                var text = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 13, sample.brush, 1);
                double scale = Math.Min(.01, .022 / rows);
                var box = new Rect((start.X + tip.X - (text.Width + 6) * scale) * .5,
                    start.Y - head / rows - (text.Height + 5) * scale,
                    (text.Width + 6) * scale, (text.Height + 2) * scale);
                if (labels.Any(b => b.IntersectsWith(box))) continue;
                labels.Add(box);
                dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, box.X, box.Y));
                dc.DrawRoundedRectangle(Brushes.Black, null, new Rect(0, 0, text.Width + 6, text.Height + 2), 3, 3);
                dc.DrawText(text, new Point(3, 1));
                dc.Pop();
            }
        }
    }

    internal sealed class HoleOverlay : FrameworkElement
    {
        internal DrawingGroup Drawing = new DrawingGroup();
        protected override void OnRender(DrawingContext dc) => dc.DrawDrawing(Drawing);
    }

    public partial class MainWindow
    {
        private void PickSimHole(object sender, MouseButtonEventArgs e)
        {
            if (!IsSimulationActive) return;
            e.Handled = true;
            SimParams.Pick(e.GetPosition(MeasurementOverlay));
        }

        private void RefreshSimHole(FabricDrawBatch batch)
        {
            if (SimParams.MeasureHole.IsChecked != true) return;
            MeasurementOverlay.Children.Clear();
            if (!(batch.View.Parent is Canvas parent)) { SimParams.MissingHole(); return; }
            var offset = new Vector(Canvas.GetLeft(parent) + Canvas.GetLeft(batch.View),
                                    Canvas.GetTop(parent) + Canvas.GetTop(batch.View));
            SimParams.RefreshHole(batch, offset, Math.Max(1, designRowCourse), horDensity, verDensity);
        }
    }

    public partial class SimParameterPanel
    {
        private Point? pick;
        private double referenceArea;
        private PullOverlay pulls;
        private HoleSample measured;
        private Vector measuredOffset;
        private int measuredRows;
        private bool measuredQuick;
        private string holeMessage = "PickHint";
        private bool metricUnits;
        private double measuredWidth, measuredHeight, measuredArea, areaChange;

        internal void EndMeasurement()
        {
            MeasureHole.IsChecked = false;
            pick = null;
            measured = null;
            pulls = null;
            HoleResult.Text = Local(holeMessage = "PickHint");
            if (owner?.MeasurementOverlay == null) return;
            owner.MeasurementOverlay.Children.Clear();
            owner.MeasurementOverlay.Visibility = Visibility.Collapsed;
        }

        private void MeasureClick(object sender, RoutedEventArgs e)
        {
            if (MeasureHole.IsChecked == true) owner.MeasurementOverlay.Visibility = Visibility.Visible;
            else EndMeasurement();
        }

        private void PullClick(object sender, RoutedEventArgs e)
        {
            if (measured != null) DrawMeasurement();
        }

        internal void Pick(Point point)
        {
            measured = null;
            pulls = null;
            pick = point;
            referenceArea = 0;
            owner.MeasurementOverlay.Children.Clear();
            HoleResult.Text = Local(holeMessage = "Measuring");
            Schedule();
        }

        internal void PendingParameterMeasurement()
        {
            if (pick==null || MeasureHole.IsChecked!=true) return;
            measured=null;
            pulls=null;
            owner.MeasurementOverlay.Children.Clear();
            HoleResult.Text=Local(holeMessage="Measuring");
        }

        internal void MissingHole()
        {
            measured = null;
            pulls = null;
            HoleResult.Text = Local(holeMessage = "Missing");
        }

        internal void RefreshHole(FabricDrawBatch batch, Vector offset, int rows, double horizontal, double vertical)
        {
            if (!pick.HasValue) return;
            var scene = batch.View.Scene;
            var hole = scene.Measure(pick.Value - offset, rows);
            if (hole == null) { MissingHole(); return; }
            var b = hole.Bounds;
            if (referenceArea == 0) referenceArea = hole.Area * rows;
            double delta = hole.Area * rows / referenceArea - 1;
            bool metric = horizontal > 0 && vertical > 0;
            double dx = metric ? 10 / horizontal : 1, dy = rows * (metric ? 10 / vertical : 1);
            metricUnits = metric;
            measuredWidth = b.Width * dx;
            measuredHeight = b.Height * dy;
            measuredArea = hole.Area * dx * dy;
            areaChange = delta;
            measured = hole;
            measuredRows = rows;
            measuredOffset = offset;
            measuredQuick = scene.QuickPreview;
            pulls = new PullOverlay();
            if (scene.HasBed(true)) batch.Front.CollectPull(pulls, b, rows, Brushes.Gold);
            if (scene.HasBed(false)) batch.Back.CollectPull(pulls, b, rows, Brushes.HotPink);
            DrawMeasurement();
        }

        private void RefreshMeasurementText()
        {
            if (measured == null) { HoleResult.Text = Local(holeMessage); return; }
            string text = string.Format(Local(metricUnits ? "Metric" : "Grid"), measuredWidth, measuredHeight, measuredArea)
                + "\n" + string.Format(Local("Change"), areaChange.ToString("+0.0%;-0.0%;0.0%"));
            if (ShowPull.IsChecked == true)
            {
                text += "\n" + Local("Beds");
                if (PullNumbers.IsChecked == true) text += "\n" + Local(measuredQuick ? "Release" : "Sign");
            }
            HoleResult.Text = text;
        }

        private void DrawMeasurement()
        {
            var b = measured.Bounds;
            var offset = measuredOffset;
            RefreshMeasurementText();
            owner.MeasurementOverlay.Children.Clear();
            var layer = new HoleOverlay { Width = owner.MeasurementOverlay.ActualWidth, Height = owner.MeasurementOverlay.ActualHeight };
            using (var dc = layer.Drawing.Open())
            {
                dc.PushTransform(new TranslateTransform(offset.X, offset.Y));
                dc.DrawImage(measured.Mask, b);
                dc.DrawRectangle(null, new Pen(Brushes.Cyan, .018), b);
                if (ShowPull.IsChecked == true)
                {
                    bool values = PullNumbers.IsChecked == true;
                    pulls.Draw(dc, b, measuredRows, PullMagnitude.IsChecked == true, values && !measuredQuick);
                }
                dc.Pop();
            }
            owner.MeasurementOverlay.Children.Add(layer);
        }
    }
}
