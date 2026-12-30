using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace WarpKnittingCAD
{
    internal sealed partial class FabricBedField
    {
        // Zero nominal traverse can still follow a knitted eye on the same needle.
        // Read solved positions only, so this adds no artificial sideways load.
        internal void TraceStationaryGuide(YarnPathWriter free, YarnPathWriter held,
            FloatPlan plan, int axis, int count, int rowDiv, double bottom, bool periodic)
        {
            int needle = 2 * axis;
            Point previous = default;
            bool previousHeld = false;
            YarnPathWriter active = null;
            for (int i = 0; i <= count; i++)
            {
                int row = periodic && i == count ? 0 : i;
                double dx = 0, dy = 0;
                bool supported = false;
                if (plan.Bar != 0 && GuideEye(plan,needle,row,out _) is Node eye)
                {
                    supported = true;
                    dx = eye.Shift;
                    if (structurePreview) dy = eye.Dy / pitchHeight;
                }
                var point = new Point(axis + plan.NominalWrap(0) + dx, bottom - (i + dy) / rowDiv);
                if (i > 0)
                {
                    var target = held != null && (previousHeld || supported) ? held : free;
                    if (target != active) target.BeginFigure(previous, false, false);
                    target.LineTo(point, true, true);
                    active = target;
                }
                previousHeld = supported;
                previous = point;
            }
        }
    }

    // Indexed by course. A free span starts at an exit and ends at the next knitted entry.
    // The last-to-first edge is legal only for a full repeat.
    internal sealed class FloatPlan
    {
        // Trim in physical pitch units. Adjacent bends each consume less than half a segment.
        private static double Bend(Vector incoming, Vector outgoing, double radius,
            out Vector u, out Vector v, out double cross, out double trim)
        {
            u = incoming;
            v = outgoing;
            cross = trim = 0;
            double limit = .46 * Math.Min(u.Length, v.Length);
            if (limit < 1e-9) return 0;
            u.Normalize();
            v.Normalize();
            cross = Vector.CrossProduct(u, v);
            if (Math.Abs(cross) < 1e-8 || 1 + u * v < 1e-12) return 0;
            double tangent = Math.Abs(cross) / (1 + u * v);
            trim = Math.Min(radius * tangent, limit);
            return trim / tangent;
        }

        internal static void HeldCorner(YarnPathWriter ctx, Point prev, Point vertex, Point next,
            int rowDiv, double pitch)
        {
            double scale = rowDiv * pitch;
            Vector Physical(Vector d) => new Vector(d.X, -d.Y * scale);
            Vector Screen(Vector d) => new Vector(d.X, -d.Y / scale);
            double r = Bend(Physical(vertex-prev), Physical(next-vertex), .18 * pitch,
                out var u, out var v, out double cross, out double trim);
            if (r == 0) { ctx.LineTo(vertex, true, false); return; }
            ctx.LineTo(vertex - Screen(u * trim), true, false);
            ctx.ArcTo(vertex + Screen(v * trim), new Size(r, r / scale), 0, false,
                cross > 0 ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, true);
        }

        internal readonly int[] Steps;
        internal bool GuideOnly { get; private set; }
        // For a two-needle inlay, wrap around the two adjacent loop axes.
        // Keep the chain intact. A supported eye replaces the nominal clearance.
        private bool jacGuide;
        internal bool IsJacGuide => jacGuide;
        private sbyte[] turnSide;
        private sbyte[] wrapSide;
        internal int JacSide(int row) => Stationary ? 1 : wrapSide[row];
        internal double NominalWrap(int row) => jacGuide ? .125 * JacSide(row) : 0;
        // Keep the lower chain number on its straight-run axis. Only the
        // higher number moves inward to wrap the adjacent loop.
        private sbyte[] mixedShift;
        internal int GuideShift(int row) => mixedShift != null ? mixedShift[row] :
            (!jacGuide || turnSide?[row] == -1 ? 0 : -1);

        // Mixed columns follow the incoming chain on this bed. At equal
        // numbers retain the last exit, including across a cyclic seam.
        private void SetMixedAxes(List<(int start, int end)> laps, int first)
        {
            int n = laps.Count;
            mixedShift = new sbyte[n];
            int shift = 0;
            for (int j = 0; j < n; j++)
            {
                int i = Periodic ? (first + j) % n : j;
                var lap = laps[i];
                if (lap.start != lap.end)
                {
                    shift = lap.start > lap.end ? -1 : 0;
                    continue;
                }
                if (i != 0 || Periodic)
                {
                    int prev = laps[(i+n-1)%n].end;
                    if (lap.start != prev) shift = lap.start < prev ? -1 : 0;
                }
                mixedShift[i] = (sbyte)shift;
            }
        }

        internal double MixedX(double column, int row, int number)
        {
            int shift = GuideShift(row);
            double clearance = OnEye(row) ? (WrapOffset?[row] ?? 0) : (shift == -1 ? .06 : -.06);
            return column + 1d + shift - number + Offset(row) + clearance;
        }
        internal void AlignJacGuide(List<(int start, int end)> laps)
        {
            if (!GuideOnly) return;
            jacGuide = true;
            if (Stationary) return;
            for (int i = 0; i + 1 < laps.Count; i += 2)
            {
                int delta = laps[i+1].start - laps[i].start;
                if (Math.Abs(delta) != 2) continue;
                turnSide ??= new sbyte[laps.Count];
                turnSide[i] = (sbyte)Math.Sign(delta);
                turnSide[i+1] = (sbyte)-turnSide[i];
            }

            // Resolve the side on the actual needle axes. A straight run shares
            // the turn at either end, even across color and repeat boundaries.
            int n = laps.Count;
            wrapSide = new sbyte[n];
            int Axis(int j) => GuideShift(j % n) - laps[j % n].start;
            int first = 0;
            if (Periodic)
                while (first < n && Axis(first) == Axis(0)) first++;
            for (int k = first; k < first + n;)
            {
                int begin = k++, x = Axis(begin);
                while (k < first + n && Axis(k) == x) k++;
                int before = !Periodic && begin == 0 ? 0 : Math.Sign(x - Axis(begin+n-1));
                int after = !Periodic && k == n ? 0 : Math.Sign(x - Axis(k));
                sbyte side = (sbyte)Math.Sign(before + after);
                for (int j = begin; j < k; j++) wrapSide[j % n] = side;
            }
        }
        internal bool FixedGuide { get; private set; }
        internal bool Stationary { get; private set; }
        internal readonly double Tension;
        internal readonly double CourseHeight;

        // Solved before the parallel drawing pass. No changes to the machine lapping data.
        internal bool RearBed;
        internal double GuideRadius;
        internal double[] Displacement;
        internal double[] WrapOffset;
        internal double[] EyeHeight;
        internal bool OnEye(int i) => EyeHeight != null && !double.IsNaN(EyeHeight[i]);
        internal int[] Supports;
        internal int Bar;
        internal bool Periodic;

        internal double Offset(int row) => Displacement?[row] ?? 0;

        private FloatPlan(int count, double tension, double height)
        {
            Steps = new int[count];
            Tension = Math.Max(0, tension);
            CourseHeight = height;
        }

        internal static StreamGeometry GuideOverlay(List<(int start, int end)> laps, double column,
            double top, int div, double height, bool repeat)
        {
            var path = new StreamGeometry();
            if (laps.Count > 0)
            {
                var plan = Build(laps, 0, height, repeat);
                plan.AlignJacGuide(laps);
                double bottom = top + laps.Count / (double)div;
                using (var ctx = new YarnPathWriter(path))
                {
                    if (plan.Stationary)
                    {
                        double x = column + plan.GuideShift(0) + 1d - laps[0].start + plan.NominalWrap(0);
                        ctx.BeginFigure(new Point(x, bottom), false, false);
                        ctx.LineTo(new Point(x, top), true, false);
                    }
                    else
                        plan.TraceGuides(ctx, laps, 0, div, column, new Point(0, bottom), default, repeat);
                }
            }
            path.Freeze();
            return path;
        }

        internal static FloatPlan Build(List<(int start, int end)> laps, double tension,
            double height, bool periodic, List<(int start, int end)> paired = null, bool evenPairs = true)
        {
            int count = laps.Count;
            int first = laps.FindIndex(lap => lap.start != lap.end);
            if (first < 0)
            {
                // Keep guide coordinates on this bed even when the opposite bed
                // knits. Shoulder offsets would compress a 1-1/2-2 traverse.
                return new FloatPlan(count, tension, height)
                {
                    GuideOnly = true,
                    Periodic = periodic,
                    Stationary = laps.TrueForAll(lap => lap.start == laps[0].start),
                    FixedGuide = paired != null && paired.Exists(pair => pair.start != pair.end)
                };
            }
            FloatPlan plan = null;
            int previous = first;
            int end = periodic ? first + count + 1 : count;
            bool held = false;
            for (int i = first + 1; i < end; i++)
            {
                int row = i % count;
                if (paired != null)
                {
                    // Check the other bed in yarn order between consecutive same-bed entries.
                    int opposite = ((i - 1) % count) * 2 + (evenPairs ? 1 : 2);
                    if (periodic) opposite %= paired.Count;
                    if (opposite < paired.Count && paired[opposite].start != paired[opposite].end)
                        held = true;
                }
                if (laps[row].start == laps[row].end) continue;
                if (i - previous > 1 && !held)
                {
                    if (plan == null) plan = new FloatPlan(count, tension, height);
                    plan.Steps[previous % count] = i - previous;
                    for (int j = previous + 1; j < i; j++) plan.Steps[j % count] = -1;
                }
                previous = i;
                held = false;
            }
            // Keep a per-row contact map even for opposite-bed ties and open ends.
            if (plan == null && !laps.Exists(l => l.start == l.end)) return null;
            plan ??= new FloatPlan(count, tension, height);
            plan.Periodic = periodic;
            plan.SetMixedAxes(laps, first);
            return plan;
        }

        // Trim each corner of the original traverse / upright path. Work in needle
        // pitches on both axes so the display's unequal X/Y scales preserve circles.
        internal void TraceGuides(YarnPathWriter ctx, List<(int start, int end)> laps,
            int row, int rowDiv, double column, Point a, Point b, bool repeat,
            YarnPathWriter held = null)
        {
            int count = laps.Count;
            int span = GuideOnly ? (repeat ? count : count - 1) : Steps[row];
            double h = Math.Max(.0001, CourseHeight);
            // Shorten the no-overlap upright by one third without changing course spacing or guide pitch.
            double originalVertical = .8 * h;
            double vertical = originalVertical * (2d / 3d);
            // Restore the upper bend after shortening the centered upright.
            // Only free floats move; knitted spans must meet the loop feet.
            if (GuideOnly) a.Y -= (originalVertical - vertical) / (2 * rowDiv * h);
            // Tighten both ends equally around the existing course center.
            if (jacGuide) vertical *= .60;
            double radius = h * (FixedGuide ? .18 : .36 - .08 * Math.Min(1, Tension));
            double seam = (count - row) * h;
            double offset = 0;
            Point Map(Point p) => new Point(p.X, a.Y - (p.Y - offset) / (rowDiv * h));
            double X(int j)
            {
                int index = (row + j) % count;
                // Align free guide paths with the needle axis. Knitted spans already use loop anchors.
                if (!GuideOnly) return MixedX(column, index, laps[index].start);
                double wrap = WrapOffset?[index] ?? 0;
                if (wrap == 0) wrap = NominalWrap(index);
                return column + GuideShift(index) + 1d - laps[index].start + Offset(index) + wrap;
            }
            Point Top(int j)
            {
                int index = (row + j) % count;
                double lift = OnEye(index) ? EyeHeight[index] * h : 0;
                return new Point(X(j), j * h + lift - (GuideOnly ? vertical / 2 : 0));
            }
            // Map inverts Y. Bottom is the upper exit on screen. Keep the
            // lower vertex and the needle axis fixed at supported returns.
            bool TightExit(int j) => RearBed && (WrapOffset?[(row+j)%count] ?? 0) != 0;
            Point Bottom(int j) => new Point(X(j), Top(j).Y + vertical * (TightExit(j) ? .75 : 1));
            Point start = new Point(GuideOnly ? X(0) : a.X, 0);
            Point end = new Point(GuideOnly ? X(span) : b.X, span * h);
            var free = ctx;
            bool Supported(int j) => held != null && Supports != null && Supports[(row + j) % count] != 0;
            // Cut outside both rounded corners (trim <= 46% of either
            // adjoining straight). Leave the middle of long traverses free,
            // even when both turns bear against knitted eyes.
            void ChangePlane(bool supported, Point prev, Point next)
            {
                if (ctx == free && !supported) return;
                Vector run = next - prev;
                double reach = Math.Max(.5, vertical * .55);
                double fraction = run.Length > 2 * reach ? reach / run.Length : .5;
                void SwitchTo(YarnPathWriter target, double t)
                {
                    Point cut = Map(prev + run * t);
                    ctx.LineTo(cut, true, false);
                    ctx = target;
                    ctx.BeginFigure(cut, false, false);
                }
                if (ctx == held && (!supported || fraction < .5)) SwitchTo(free, fraction);
                if (supported && ctx != held) SwitchTo(held, 1 - fraction);
            }
            if (GuideOnly && Supported(0)) ctx = held;
            ctx.BeginFigure(Map(start), false, false);
            if (span == 0)
            {
                ctx.LineTo(Map(new Point(start.X, h)), true, false);
                return;
            }

            void Corner(Point prev, Point vertex, Point next, int guide, bool upper = false)
            {
                double bend = upper && TightExit(guide) ? .10 * h : Supported(guide) ? .18 * h : radius;
                double r = Bend(vertex-prev, next-vertex, bend,
                    out var u, out var v, out double cross, out double trim);
                if (r == 0)
                {
                    ctx.LineTo(Map(vertex), true, false);
                    if (vertex.Y == seam && seam < end.Y && offset == 0)
                    {
                        offset = count * h;
                        ctx.BeginFigure(Map(vertex), false, false);
                    }
                    return;
                }
                Point from = vertex - u * trim, to = vertex + v * trim;
                ctx.LineTo(Map(from), true, false);
                void Arc(Point point) => ctx.ArcTo(Map(point), new Size(r, r / (rowDiv * h)), 0, false,
                    cross > 0 ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, true);
                // A rounded corner at course zero straddles both ends of the repeat.
                if (from.Y < seam && to.Y > seam && offset == 0)
                {
                    Point center = from + new Vector(-u.Y, u.X) * (r * Math.Sign(cross));
                    double dy = seam - center.Y;
                    Point cut = new Point(center.X + Math.Sign(cross) * Math.Sqrt(Math.Max(0, r*r - dy*dy)), seam);
                    Arc(cut);
                    offset = count * h;
                    ctx.BeginFigure(Map(cut), false, false);
                }
                Arc(to);
            }

            if (jacGuide)
            {
                // A through course has no return bend. Join the two bounding
                // turns directly, without inserting a short vertical step.
                int Axis(int j) => GuideShift(j % count) - laps[j % count].start;
                int NextTurn(int j)
                {
                    int k = j + 1;
                    while (k < span && (Axis(k) - Axis(k-1)) * (Axis(k+1) - Axis(k)) > 0) k++;
                    return k;
                }
                int previous = 0, current = NextTurn(0);
                Corner(start, Bottom(0), Top(current), 0, true);
                while (current < span)
                {
                    int next = NextTurn(current);
                    Point before = Bottom(previous), top = Top(current), bottom = Bottom(current);
                    ChangePlane(Supported(current), before, top);
                    Corner(before, top, bottom, current);
                    Corner(top, bottom, Top(next), current, true);
                    previous = current;
                    current = next;
                }
                ChangePlane(Supported(span), Bottom(previous), Top(span));
                Corner(Bottom(previous), Top(span), end, span);
                ctx.LineTo(Map(end), true, false);
                return;
            }

            if (GuideOnly) Corner(start, Bottom(0), Top(1), 0, true);
            for (int j = 1; j < span; j++)
            {
                Point prev = j == 1 && !GuideOnly ? start : Bottom(j - 1);
                ChangePlane(Supported(j), prev, Top(j));
                Corner(prev, Top(j), Bottom(j), j);
                Corner(Top(j), Bottom(j), j + 1 == span && !GuideOnly ? end : Top(j + 1), j, true);
            }
            ChangePlane(GuideOnly && Supported(span), Bottom(span - 1), GuideOnly ? Top(span) : end);
            if (GuideOnly) Corner(Bottom(span - 1), Top(span), end, span);
            ctx.LineTo(Map(end), true, false);
        }

        // A mixed float runs taut between the knitted feet and real contact
        // points. A guide position alone cannot impose a turn or an upright.
        internal void Trace(YarnPathWriter ctx, List<(int start, int end)> laps,
            int row, int rowDiv, Point a, Point b, int column, double rowY,
            YarnPathWriter held = null)
        {
            int span = Steps[row], n = laps.Count, previous = 0;
            double period = (double)n / rowDiv;
            Point from = a;
            for (int j = 1; j <= span; j++)
            {
                int i = (row + j) % n;
                if (j < span && !OnEye(i)) continue;
                Point to = j == span ? b : new Point(MixedX(column,i,laps[i].start),
                    rowY - (j + EyeHeight[i]) / rowDiv);
                if (j == span && row + j >= n) to.Y -= period;

                // Split only for occlusion and the periodic seam. All pieces
                // remain collinear, including a free run across multiple rows.
                double seam = (double)(n - row - previous) / (j - previous);
                void Segment(YarnPathWriter target, double lo, double hi, double offset)
                {
                    if (hi <= lo) return;
                    Vector rise = new Vector(0,offset);
                    target.BeginFigure(from + (to-from)*lo + rise,false,false);
                    target.LineTo(from + (to-from)*hi + rise,true,false);
                }
                void Part(YarnPathWriter target, double lo, double hi)
                {
                    Segment(target,lo,Math.Min(hi,seam),0);
                    Segment(target,Math.Max(lo,seam),hi,period);
                }
                double reach = Math.Min(.5, .25 / (j - previous));
                double start = held != null && previous > 0 ? reach : 0;
                double end = held != null && j < span ? 1 - reach : 1;
                if (start > 0) Part(held,0,start);
                Part(ctx,start,end);
                if (end < 1) Part(held,end,1);
                previous = j;
                from = to;
            }
        }
    }
}
