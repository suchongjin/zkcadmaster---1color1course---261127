using System;
using System.Windows;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace WarpKnittingCAD
{
    internal sealed partial class FabricBedField
    {
        // Physical order is independent of which side the viewer is looking at.
        private readonly Dictionary<(int needle, int row), List<(int bar, double diameter, bool participates)>> stacks =
            new Dictionary<(int, int), List<(int, double, bool)>>();
        private double pitchHeight = 1;
        internal double CoursePitch => pitchHeight;
        // One travel budget for spring integration, contact detection and final separation.
        private double MaxTravel => .38 * pitchHeight;

        // Unit slope up to the knee. Approach the cap continuously without clipping a plateau.
        private static double SoftLimit(double value, double limit)
        {
            if (limit <= 0) return 0;
            double knee = .55 * limit;
            double excess = Math.Abs(value) - knee;
            if (excess <= 0) return value;
            double u = excess / (limit - knee);
            return Math.Sign(value) * (knee + excess / Math.Sqrt(1 + u * u));
        }
        private double footWidth = .25, shoulderWidth = .5 * ClsSimulation2D.LoopLegTiltKeep;

        private double crownRadiusX = .4, crownRadiusY = 1, rowsPerUnit = 2;

        internal void SetLoopDimensions(double w1, double w2, double h1, int rowDiv)
        {
            footWidth = 2 * Math.Abs(w2 - w1);
            crownRadiusX = 2 * w2 * ClsSimulation2D.LoopLegTiltKeep;
            crownRadiusY = 4 * h1;
            rowsPerUnit = Math.Max(1, rowDiv);
            shoulderWidth = 2 * h1 * ClsSimulation2D.LoopLegTiltKeep;
        }

        internal void RegisterLoops(int col, List<(int start, int end)> laps, int bar, double diameter,
            double height, bool periodic)
        {
            RegisterYarn(col, laps, bar, diameter, height, periodic, true);
        }

        internal void RegisterYarn(int col, List<(int start, int end)> laps, int bar, double diameter,
            double height, bool periodic, bool participates)
        {
            if (reuseLinks || !structurePreview || laps == null) return;
            pitchHeight = Math.Max(1e-4, height);
            for (int row = 0; row < laps.Count; row++)
            {
                var lap = laps[row];
                int direction = Math.Sign(lap.start - lap.end);
                int first = Contact(col, lap.start, lap.end);
                for (int j = 0; j < Math.Abs(lap.start - lap.end); j++)
                {
                    int needle = first + 2 * j * direction;
                    if (!stacks.TryGetValue(Key(needle, row), out var stack))
                        stacks.Add(Key(needle, row), stack = new List<(int, double, bool)>());
                    stack.Add((bar, diameter, participates));
                    var foot = At(needle, row);
                    var arc = At(needle, periodic ? (row+1) % laps.Count : row+1);
                    if (!participates) continue;
                    arc.PreviousRow = row;
                    foot.EndRow = periodic ? (row+1) % laps.Count : row+1;
                    foot.Bundle += Math.Max(0, diameter);
                    foot.LegRadius = Math.Max(foot.LegRadius, diameter / 2);
                    foot.Radius = Math.Max(foot.Radius, diameter / 2);
                    arc.Radius = Math.Max(arc.Radius, diameter / 2);
                }
            }
        }

        internal (double inner, double depth) Nesting(int needle, int row, int previous, int bar) =>
            NestingFor(needle, row, previous, bar, false);

        private (double inner, double depth) NestingFor(int needle, int row, int previous, int bar, bool forcesOnly)
        {
            if (!structurePreview || !stacks.TryGetValue(Key(needle, row), out var stack)) return default;
            double inner = 0, own = 0, interlocked = 0;
            foreach (var yarn in stack)
            {
                if (forcesOnly && !yarn.participates) continue;
                if (yarn.bar > bar) inner += yarn.diameter;
                if (yarn.bar == bar) own = yarn.diameter;
            }
            if (stacks.TryGetValue(Key(needle, previous), out var below))
                foreach (var yarn in below)
                    if (!forcesOnly || yarn.participates) interlocked += yarn.diameter;
            return (inner, 2 * (own + inner) + interlocked);
        }

        private double interlockTightness;
        private int seatedEyes, gatheredFeet, measuredFeet;
        private double totalFootGap;
        internal double FootInset(int needle, int row) =>
            // In the plain view each endpoint moves in by 15% of the original gap.
            !structurePreview ? .15 * footWidth :
            nodes.TryGetValue(Key(needle, row), out var n) ? n.FootInset : 0;

        private double referenceRise;

        // The upper course must actually knit at the same needle. A projected
        // crossing, a passive layer or the top edge of a crop cannot bind a head.
        private void PrepareInterlocks()
        {
            seatedEyes = 0;
            double sine = crownRadiusX > 0 ? Math.Min(1, shoulderWidth / (2 * crownRadiusX)) : 0;
            referenceRise = crownRadiusY * rowsPerUnit * pitchHeight * (1 - Math.Sqrt(1 - sine*sine));
            foreach (var foot in nodes.Values)
            {
                foot.Seat = foot.VerticalGrip = 0;
                var upper = foot.Above;
                if (interlockTightness <= 0 || response <= 0 || referenceRise < 1e-9 ||
                    foot.LegRadius <= 0 || upper == null || upper.LegRadius <= 0 || upper.Above == null) continue;
                double load = .5 * response * (foot.AxialPull + upper.AxialPull);
                if (load <= 0) continue;
                // Same-needle stacks consume space on both sides of the throat.
                double clearance = Math.Max(footWidth, foot.Bundle + 2 * upper.Bundle);
                // A full throat prevents chord reduction, but may still have vertical play.
                foot.VerticalGrip = interlockTightness * (.65 + .35 * load / (load + resistance));
                if (clearance >= shoulderWidth) continue;
                foot.Seat = foot.VerticalGrip;
                seatedEyes++;
            }

            // The lower crown grips the feet of the next course. Resolve
            // after all seats are known, including the periodic seam.
            measuredFeet = gatheredFeet = 0;
            totalFootGap = 0;
            foreach (var n in nodes.Values)
            {
                n.FootInset = 0;
                if (n.Below == null || n.Bundle <= 0) continue;
                measuredFeet++;
                // The lower arc can gather the feet even when its own chord
                // cannot shrink. Nested yarns share an axis in this projection.
                double grip = n.Below.VerticalGrip;
                double minGap = Math.Max(2 * n.LegRadius, .20 * footWidth);
                if (grip > 0 && minGap < footWidth)
                {
                    double free = 1 - grip;
                    double closure = 1 - free * free * free * free * free;
                    n.FootInset = .5 * closure * (footWidth - minGap);
                    gatheredFeet++;
                }
                totalFootGap += footWidth - 2 * n.FootInset;
            }
        }

        // Project the head towards the envelope of the two captured legs.
        // Never enlarge a head that already fits more tightly. Height and
        // horizontal chord are in needle pitches, not display pixels.
        private void FitInterlock(Node foot, ref double width, ref double crown, ref double rounding)
        {
            double capturedGap = footWidth - 2 * foot.Above.FootInset;
            double chord = Math.Max(capturedGap, foot.Bundle + 2 * foot.Above.Bundle);
            double rise = .5 * (foot.Bundle + foot.Above.Bundle);
            double fit = foot.Seat * (2 - foot.Seat);
            width -= fit * Math.Max(0, width - chord / shoulderWidth);
            crown -= fit * Math.Max(0, crown - Math.Max(.32, rise / referenceRise));
            rounding += foot.Seat * (1 - rounding);
        }

        // Return course units. Leave enough crown above the next course
        // to surround its legs. Keep free heads and underlap anchors fixed.
        private double DropInCourses(Node foot, double crown)
        {
            if (foot.VerticalGrip <= 0 || foot.Above == null) return 0;
            // CrownLift already separates nested layers. Reserve only the
            // two contacting radii here so a stack is not counted twice.
            double clearance = foot.LegRadius + foot.Above.LegRadius;
            double spare = Math.Max(0, referenceRise * crown - clearance);
            double free = 1 - foot.VerticalGrip;
            double fit = 1 - free * free * free;
            return fit * Math.Min(.16, spare / pitchHeight);
        }

        internal double ShoulderDrop(int needle, int row, double crown)
        {
            if (!nodes.TryGetValue(Key(needle, row), out var foot)) return 0;
            if (structurePreview) return DropInCourses(foot, crown);
            if (foot.Above == null || foot.Above.AboveLegs == 0) return 0;

            // Plain view: lower the shoulders only at a captured head.
            // Keep at least half the arc rise above the next pair of feet.
            double sine = crownRadiusX > 0 ? Math.Min(1, shoulderWidth / (2 * crownRadiusX)) : 0;
            double rise = crownRadiusY * rowsPerUnit * (1 - Math.Sqrt(1 - sine * sine)) * crown;
            return Math.Min(.09, .5 * rise);
        }

        internal double CrownLift(double inner) => Math.Min(.32, inner / pitchHeight);

        internal double Vertical(int needle, int row) =>
            structurePreview && nodes.TryGetValue(Key(needle, row), out var n) ? n.Dy / pitchHeight : 0;

        // Avoid List<T>'s by-value copies of every 56-byte edge on each
        // iteration. The array grows only during preparation, never in Solve.
        private (Node a, Node b, double dx, double dy, double initial, double k, double preload)[] springs =
            Array.Empty<(Node, Node, double, double, double, double, double)>();
        private int springCount;
        // Preserve nominal guide displacement for cached tension previews.
        private readonly List<(int edge, int guide, int exit, int entry)> footLinks =
            new List<(int, int, int, int)>();

        private void Link(Node a, Node b, double dx, double dy, double tension, bool structural)
        {
            if (a == b) return;
            double length = Math.Sqrt(dx * dx + dy * dy);
            if (length < 1e-8) return;
            // Separate prescribed yarn traction from elastic response. This avoids
            // negative rest lengths even at the maximum preview gain.
            double preload = tension * response;
            double stiffness = structural ? 2 * resistance : 1.5;
            if (springCount == springs.Length) Array.Resize(ref springs, Math.Max(256, springCount * 2));
            springs[springCount++] = (a, b, dx, dy, length, stiffness, preload);
            a.Stiffness += stiffness;
            b.Stiffness += stiffness;
        }

        private double lengthConstraint = .5;
        private readonly List<(int from, int link, int to, double gain, double reference)> yarnSpans =
            new List<(int, int, int, double, double)>();

        private void ShareLength(int from, int link, int to)
        {
            if (from < 0 || link < 0 || to < 0 || from == to) return;
            // Each interior eye belongs to two spans. Charge half its two
            // legs to each bridge. Normalise gain gently on long underlaps.
            double reference = springs[from].initial + springs[to].initial + springs[link].initial;
            double gain = 3 * lengthConstraint * resistance / Math.Sqrt(Math.Max(1, reference));
            springs[from].a.BridgeCount++;
            springs[to].a.BridgeCount++;
            yarnSpans.Add((from, link, to, gain, reference));
        }

        private struct Extension
        {
            internal double Delta, Pull;
        }

        // A wale belongs to one worker, including both ends of every loop leg.
        // Cross-wale entries occur in both lists, in original addition order.
        // Only the owner writes its endpoint. A bridge's Pull belongs to its start.
        private sealed class Strip
        {
            internal readonly List<Node> Points = new List<Node>();
            internal readonly List<int> Edges = new List<int>();
            internal readonly List<int> Spans = new List<int>();
            internal readonly List<int> Pairs = new List<int>();
            internal double MaxMove;
        }

        private Strip[] Partition(List<LegPair> contacts, int count)
        {
            var strips = new Strip[count];
            for (int i = 0; i < count; i++) strips[i] = new Strip();
            int first = int.MaxValue, last = int.MinValue;
            foreach (var key in nodes.Keys)
            {
                first = Math.Min(first, key.needle);
                last = Math.Max(last, key.needle);
            }
            foreach (var item in nodes)
            {
                int owner = (int)(((long)item.Key.needle - first) * count / (last - (long)first + 1));
                item.Value.Owner = owner;
                strips[owner].Points.Add(item.Value);
            }
            for (int i = 0; i < springCount; i++)
            {
                ref readonly var e = ref springs[i];
                strips[e.a.Owner].Edges.Add(i);
                if (e.a.Owner != e.b.Owner) strips[e.b.Owner].Edges.Add(i);
            }
            for (int i = 0; i < yarnSpans.Count; i++)
            {
                // ShareLength connects the exit and entry legs of this bridge.
                ref readonly var bridge = ref springs[yarnSpans[i].link];
                strips[bridge.a.Owner].Spans.Add(i);
                if (bridge.a.Owner != bridge.b.Owner) strips[bridge.b.Owner].Spans.Add(i);
            }
            IndexContacts(strips, contacts);
            return strips;
        }

        private static void IndexContacts(Strip[] strips, List<LegPair> contacts)
        {
            foreach (var strip in strips) strip.Pairs.Clear();
            for (int i = 0; i < contacts.Count; i++)
            {
                var p = contacts[i];
                strips[p.Left.Owner].Pairs.Add(i);
                if (p.Left.Owner != p.Right.Owner) strips[p.Right.Owner].Pairs.Add(i);
            }
        }

        private double SpanDelta(int from, int link, int to, Extension[] state) =>
            state[from].Delta + state[to].Delta + state[link].Delta
            + .5 * (springs[from].a.CurveCorrection + springs[to].a.CurveCorrection);

        private void TransferTension(Strip strip, int owner, Extension[] state)
        {
            foreach (int index in strip.Spans)
            {
                var s = yarnSpans[index];
                // Gradient of a one-sided length penalty. Slack may be taken
                // up by a neighbour but cannot push it away.
                double excess = SpanDelta(s.from, s.link, s.to, state);
                if (excess <= 0) continue;
                double pull = s.gain * excess;
                // Include the active constraint in the explicit step's diagonal
                // stiffness estimate. With slack, retain the original time step.
                ref readonly var a = ref springs[s.from];
                ref readonly var b = ref springs[s.to];
                ref readonly var bridge = ref springs[s.link];
                if (bridge.a.Owner == owner)
                {
                    a.a.ContactK += s.gain;
                    a.b.ContactK += s.gain;
                    state[s.from].Pull += pull;
                    state[s.link].Pull += pull;
                }
                if (bridge.b.Owner == owner)
                {
                    b.a.ContactK += s.gain;
                    b.b.ContactK += s.gain;
                    state[s.to].Pull += pull;
                }
                if (bridge.a.Owner == owner) bridge.a.ContactK += s.gain;
                if (bridge.b.Owner == owner) bridge.b.ContactK += s.gain;
            }
        }

        // Lateral contact between two distinct knitted eyes on the same bed.
        // Check the straight shank endpoints and sample the short rounded shoulder.
        // The two facing legs are compared in pitches, excluding crossing underlaps.
        private struct LegPair
        {
            internal Node Left, Right;
            internal double Feet, Shoulders, Bow;

            private const double Join = ClsSimulation2D.StraightFraction;
            private const double Cap = (1 + Join) * .5;

            private (double low, double high, double joint, double cap) Samples()
            {
                double low = Feet + Left.Shift - Right.Shift;
                double high = Shoulders + Left.Above.Shift - Right.Above.Shift;
                double offset = ClsSimulation2D.JoinBow * Bow;
                double joint = low + (high - low) * Join + offset;
                // Approximate residual bow halfway through the cubic shoulder.
                double cap = .5 * (joint + high) + offset / 6;
                return (low, high, joint, cap);
            }

            internal double Overlap(out double t)
            {
                var s = Samples();
                t = s.low > s.high ? 0 : 1;
                double peak = Math.Max(s.low, s.high);
                if (s.joint > peak) { peak = s.joint; t = Join; }
                if (s.cap > peak) { peak = s.cap; t = Cap; }
                return peak;
            }

            internal void React(int owner)
            {
                double overlap = Overlap(out double t);
                if (overlap <= 0) return;
                // Split the normal reaction between the foot and shoulder anchors.
                double force = 3 * overlap;
                if (Left.Owner == owner)
                {
                    Left.ContactK += 3 * (1 - t);
                    Left.Above.ContactK += 3 * t;
                    Left.Fx -= (1 - t) * force;
                    Left.Above.Fx -= t * force;
                }
                if (Right.Owner == owner)
                {
                    Right.ContactK += 3 * (1 - t);
                    Right.Above.ContactK += 3 * t;
                    Right.Fx += (1 - t) * force;
                    Right.Above.Fx += t * force;
                }
            }

            internal void Squeeze()
            {
                // Inward motion of a shoulder changes clearance by t times that
                // motion. Maximize overlap(t)/t to clear the whole curved leg.
                var s = Samples();
                double inset = .5 * Math.Max(0, Math.Max(s.high,
                    Math.Max(s.joint / Join, s.cap / Cap)));
                Left.InsetRight = inset;
                Right.InsetLeft = inset;
            }
        }

        // Strong preload can exhaust the per-node travel budget before soft
        // reactions balance it. Resolve excess overlap simultaneously, leaving
        // a small allowance for local deformation of the facing shoulders.
        private void SeparateLegs(List<LegPair> pairs)
        {
            if (pairs.Count == 0) return;
            var active = new List<Node>();
            void Move(Node n, double amount)
            {
                if (amount == 0) return;
                if (n.ContactK == 0) active.Add(n);
                n.Next += amount;
                n.ContactK++;
            }
            foreach (var n in nodes.Values) n.ContactK = n.Next = 0;
            for (int pass = 0; pass < 10; pass++)
            {
                foreach (var p in pairs)
                {
                    double excess = p.Overlap(out double t) - .10 * (p.Left.LegRadius + p.Right.LegRadius);
                    if (excess <= 1e-6) continue;
                    double d = .5 * excess / (t*t + (1-t)*(1-t));
                    Move(p.Left, -(1-t)*d);
                    Move(p.Right, (1-t)*d);
                    Move(p.Left.Above, -t*d);
                    Move(p.Right.Above, t*d);
                }
                if (active.Count == 0) break;
                foreach (var n in active)
                {
                    double travel = Math.Sqrt(Math.Max(0, MaxTravel * MaxTravel - n.Dy * n.Dy));
                    double limit = Math.Min(travel, Math.Max(0, .46 - n.Radius));
                    n.Shift = Math.Max(-limit, Math.Min(limit, n.Shift + n.Next / n.ContactK));
                    n.ContactK = n.Next = 0;
                }
                active.Clear();
            }
            foreach (var p in pairs) p.Squeeze();
        }

        private double OuterWrap(int needle, int row)
        {
            var stack = stacks[Key(needle, row)];
            if (stack.Count < 2) return 0;
            int outer = int.MaxValue;
            foreach (var yarn in stack)
                if (yarn.participates) outer = Math.Min(outer, yarn.bar);
            var nest = NestingFor(needle, row, nodes[Key(needle, row)].PreviousRow, outer, true);
            return nest.inner * (.5 + Math.Min(.4, nest.depth));
        }

        private List<LegPair> AdjacentLegs()
        {
            var pairs = new List<LegPair>();
            if (response <= 0) return pairs;
            foreach (var item in stacks)
            {
                var (needle, row) = item.Key;
                var left = nodes[item.Key];
                if (left.Above == null || left.LegRadius <= 0 ||
                    !nodes.TryGetValue(Key(needle + 2, row), out var right) || left == right ||
                    right.Above == null || right.LegRadius <= 0) continue;
                double radii = left.LegRadius + right.LegRadius;
                var a = LoopShape(needle, row, left.EndRow);
                var b = LoopShape(needle + 2, row, right.EndRow);
                double wa = shoulderWidth * a.width, wb = shoulderWidth * b.width;
                double bow = wa * a.rightBow + wb * b.leftBow
                    + ClsSimulation2D.LegWrap(wa, OuterWrap(needle, row), a.rounding)
                    + ClsSimulation2D.LegWrap(wb, OuterWrap(needle + 2, row), b.rounding);
                var pair = new LegPair { Left = left, Right = right, Feet = radii + footWidth - left.FootInset - right.FootInset - 1,
                    // A leg may bend inward after length redistribution. Only
                    // an outward bulge can increase the contact envelope.
                    Shoulders = radii + .5 * (wa + wb) - 1, Bow = Math.Max(0, bow) };
                // Two neighbouring axes may both move towards the same gap.
                if (pair.Overlap(out _) + 2 * Math.Min(MaxTravel, .46) > 0) pairs.Add(pair);
            }
            return pairs;
        }

        internal (double left, double right) LegInsets(int needle, int row) =>
            structurePreview && nodes.TryGetValue(Key(needle,row), out var n)
                ? (n.InsetLeft, n.InsetRight) : default;

        private double edgeBalance;

        // Compare the slopes of two legs separated by one course. The intervening
        // loop must exist. The [1,-1,-1,1] stencil preserves a steady lean and
        // the normal left/right alternation of a two-course repeat. Reactions
        // sum to zero; existing underlap springs transmit them between wales.
        private void BalanceWales(List<Node> points)
        {
            if (edgeBalance <= 0) return;
            foreach (var b in points)
            {
                var a = b.Below;
                var c = b.Above;
                var d = c?.Above;
                if (a == null || d == null || a == c || b == d || b == c) continue;
                // The weakest interlock limits the number of layers moving together.
                int layers = Math.Min(b.BelowLegs, Math.Min(b.AboveLegs, c.AboveLegs));
                double k = edgeBalance * resistance * Math.Sqrt(layers);
                double x = k * ((d.Shift - c.Shift) - (b.Shift - a.Shift));
                double y = k * ((d.Dy - c.Dy) - (b.Dy - a.Dy));
                a.Fx -= x;
                a.Fy -= y;
                b.Fx += x;
                b.Fy += y;
                c.Fx += x;
                c.Fy += y;
                d.Fx -= x;
                d.Fy -= y;
                b.ContactK += k;
                c.ContactK += k;
                // A three-course repeat shares both end coefficients.
                if (a == d) a.ContactK += 4 * k;
                else { a.ContactK += k; d.ContactK += k; }
            }
        }

        // Five-point Gauss-Legendre integration. Convert vertical design units
        // to needle pitches before taking the norm, including the ellipse.
        private static double LegLength(double x, double height, double bow, double scale)
        {
            if (bow == 0) return Math.Sqrt(x*x + height*height);
            var end = new Point(x, -height / scale);
            Point join = ClsSimulation2D.LegControls(default, end, bow,
                out Point a, out Point b);
            double straight = Math.Sqrt(join.X*join.X + join.Y*join.Y*scale*scale);
            double Speed(double t)
            {
                double u = 1 - t;
                double dx = u*u*(a.X-join.X) + 2*u*t*(b.X-a.X) + t*t*(end.X-b.X);
                double dy = (u*u*(a.Y-join.Y) + 2*u*t*(b.Y-a.Y) + t*t*(end.Y-b.Y)) * scale;
                return 3 * Math.Sqrt(dx*dx + dy*dy);
            }
            return straight + .2844444444444444 * Speed(.5)
                + .2393143352496832 * (Speed(.2307653449471585) + Speed(.7692346550528415))
                + .1184634425280945 * (Speed(.0469100770306680) + Speed(.9530899229693320));
        }

        private static double CrownLength(Size radii, double width, double scale)
        {
            if (radii.Width <= 0 || radii.Height <= 0) return width;
            double angle = Math.Asin(Math.Min(1, .5 * width / radii.Width));
            double x = radii.Width, y = radii.Height * scale;
            double Speed(double t)
            {
                double sin = Math.Sin(t * angle);
                return Math.Sqrt(x*x*(1 - sin*sin) + y*y*sin*sin);
            }
            return angle * (.5688888888888889 * x + .9572573409987329 * Speed(.5384693101056831)
                + .4738537701123782 * Speed(.9061798459386640));
        }

        // Same-needle bars move together. Use the outer participating eye as
        // their envelope, without sharing yarn between different threaded ends.
        // Re-evaluate between solver stages, never inside the parallel edge loop.
        private struct CurveStats
        {
            internal int Eyes, Tight, Slack;
            internal double Left, Right, PeakLeg;
            internal int TaperSamples, Shortened;
            internal double TotalDrop;
            internal double HeadChord, JoinGap;
        }

        // One bridge per eye on a continuous yarn. Average the adjacent
        // bridge changes at a shared needle, without merging spring forces.
        private CurveStats UpdateCurves(Extension[] state)
        {
            var stats = new CurveStats();
            foreach (var span in yarnSpans)
            {
                double delta = state[span.link].Delta;
                springs[span.from].a.BridgeDelta += delta;
                springs[span.to].a.BridgeDelta += delta;
            }
            double scale = pitchHeight * rowsPerUnit;
            double restHead = CrownLength(new Size(crownRadiusX, crownRadiusY), shoulderWidth, scale);
            foreach (var item in nodes)
            {
                var foot = item.Value;
                var arc = foot.Above;
                if (foot.BridgeCount == 0) continue;
                double bridge = foot.BridgeDelta / foot.BridgeCount;
                foot.BridgeDelta = 0;
                if (arc == null || arc == foot) continue;
                stats.Eyes++;
                var (needle, row) = item.Key;
                foot.BowTransfer = foot.CurveCorrection = foot.TakeUp = 0;
                var shape = LoopShape(needle, row, foot.EndRow);
                if (shape.rounding == 0 && shape.leftBow == 0 && shape.rightBow == 0
                    && foot.Shift == arc.Shift && foot.Dy == arc.Dy && bridge == 0) continue;

                int outer = int.MaxValue;
                if (stacks.TryGetValue(item.Key, out var stack))
                    foreach (var yarn in stack)
                        if (yarn.participates) outer = Math.Min(outer, yarn.bar);
                var nest = NestingFor(needle, row, foot.PreviousRow, outer, true);
                double lift = CrownLift(nest.inner) * pitchHeight;
                double wrap = nest.inner * (.5 + Math.Min(.4, nest.depth));
                double width = shoulderWidth * shape.width;
                if (width < 1e-9) continue;
                double dx = arc.Shift - foot.Shift, dy = pitchHeight + arc.Dy - foot.Dy;
                double gapAtFoot = footWidth - 2 * foot.FootInset;
                double side = .5 * (width - gapAtFoot);
                double pad = ClsSimulation2D.LegWrap(width, wrap, shape.rounding);
                var radii = ClsSimulation2D.CrownRadii(width, crownRadiusX * shape.width,
                    crownRadiusY, shape.rounding, shape.crown);
                double legHeight = dy + lift - pitchHeight * DropInCourses(foot, shape.crown);
                double left = LegLength(dx-side, legHeight, -pad-width*shape.leftBow, scale);
                double right = LegLength(dx+side, legHeight, pad+width*shape.rightBow, scale);
                double restLeg = LegLength(.5*(shoulderWidth-gapAtFoot), pitchHeight * (1 - DropInCourses(foot, 1)) + lift,
                    ClsSimulation2D.LegWrap(shoulderWidth, wrap, shape.rounding), scale);
                double head = CrownLength(radii, width, scale);
                // Use the same seated geometry for the reference path. A
                // tighter interlock alone must not create artificial slack.
                double referenceHead = restHead;
                if (foot.Seat > 0)
                {
                    double w = 1, h = 1, round = 0;
                    FitInterlock(foot, ref w, ref h, ref round);
                    double chord = shoulderWidth * w;
                    var radius = ClsSimulation2D.CrownRadii(chord, crownRadiusX * w, crownRadiusY,
                        round, h);
                    referenceHead = CrownLength(radius, chord, scale);
                    restLeg = LegLength(.5*(chord-gapAtFoot), pitchHeight * (1 - DropInCourses(foot, h)) + lift,
                        0, scale);
                }
                double eyeDelta = left + right + head - 2 * restLeg - referenceHead;
                double error = eyeDelta + bridge;
                double gap = (right-left) / width;
                foot.BowTransfer = shape.rounding > 0 ? 0 : .28 * lengthConstraint * gap / Math.Sqrt(.02 + gap*gap);

                // Use measured surplus/deficit to distribute yarn between the
                // bridge, crown and legs. Limit changes on very shallow courses.
                double cost = .16 * referenceHead + .04 * width;
                foot.TakeUp = lengthConstraint * error / Math.Sqrt(cost*cost + error*error);
                if (foot.TakeUp != 0 || foot.BowTransfer != 0)
                {
                    var adjusted = LoopShape(needle, row, foot.EndRow);
                    width = shoulderWidth * adjusted.width;
                    side = .5 * (width - gapAtFoot);
                    pad = ClsSimulation2D.LegWrap(width, wrap, shape.rounding);
                    radii = ClsSimulation2D.CrownRadii(width, crownRadiusX * adjusted.width,
                        crownRadiusY, adjusted.rounding, adjusted.crown);
                    legHeight = dy + lift - pitchHeight * DropInCourses(foot, adjusted.crown);
                    double l = LegLength(dx-side, legHeight, -pad-width*adjusted.leftBow, scale);
                    double r = LegLength(dx+side, legHeight, pad+width*adjusted.rightBow, scale);
                    double change = (l-left) + (r-right) + CrownLength(radii, width, scale) - head;
                    // Discard an overcorrection if it increases the length
                    // error beyond the small allowance for leg redistribution.
                    if (Math.Abs(error + change) > Math.Abs(error) + .002 * width)
                        foot.TakeUp = foot.BowTransfer = 0;
                    else
                    {
                        shape = adjusted;
                        eyeDelta += change;
                        stats.Left += Math.Abs(l-left);
                        stats.Right += Math.Abs(r-right);
                        stats.PeakLeg = Math.Max(stats.PeakLeg, Math.Max(Math.Abs(l-left), Math.Abs(r-right)));
                        if (foot.TakeUp > 0) stats.Tight++;
                        if (foot.TakeUp < 0) stats.Slack++;
                    }
                }
                double drop = DropInCourses(foot, shape.crown);
                if (drop > 0) { stats.Shortened++; stats.TotalDrop += drop; }
                // Pre-contact centerline distances in pitches, paired eyes only.
                if (foot.FootInset > 0 && shape.seat > 0)
                {
                    double chord = shoulderWidth * shape.width;
                    stats.TaperSamples++;
                    stats.HeadChord += chord;
                    stats.JoinGap += gapAtFoot + ClsSimulation2D.StraightFraction * (chord - gapAtFoot);
                }
                double axisDelta = Math.Sqrt(dx*dx + dy*dy) - pitchHeight;
                foot.CurveCorrection = eyeDelta - 2 * axisDelta;
            }
            return stats;
        }

#if ENABLE_DEBUG
        internal string TraceBed;
        private static readonly object LogLock = new object();

        // Last force evaluation, before final contact projection. Count spans
        // once here, not twice for bridges spanning two parallel strips.
        private void LogLength(Extension[] state, CurveStats stats, int iterations, double ms)
        {
            int active = 0;
            double strain = 0, peak = 0, pull = 0, peakPull = 0;
            foreach (var span in yarnSpans)
            {
                double delta = SpanDelta(span.from, span.link, span.to, state);
                double ratio = Math.Abs(delta) / span.reference;
                strain += ratio;
                peak = Math.Max(peak, ratio);
                if (delta <= 0) continue;
                active++;
                double force = span.gain * delta;
                pull += force;
                peakPull = Math.Max(peakPull, force);
            }
            int spans = Math.Max(1, yarnSpans.Count), eyes = Math.Max(1, stats.Eyes);
            string line = FormattableString.Invariant(
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} bed={TraceBed} repeatWidth={RepeatWidth} quick={QuickPreview} sensitivity={response:F3} resistance={resistance:F3} length={lengthConstraint:F3} balance={edgeBalance:F3} interlock={interlockTightness:F3} seated={seatedEyes} gathered={gatheredFeet} footSamples={measuredFeet} avgFootGap={totalFootGap / Math.Max(1, measuredFeet):F5} loadedLegMode=line hookMode=429 shortened={stats.Shortened} avgDropCourses={stats.TotalDrop/Math.Max(1,stats.Shortened):F5} taperSamples={stats.TaperSamples} avgJoinGap={stats.JoinGap/Math.Max(1,stats.TaperSamples):F5} avgHeadChord={stats.HeadChord/Math.Max(1,stats.TaperSamples):F5} eyes={stats.Eyes} tight={stats.Tight} slack={stats.Slack} spans={yarnSpans.Count} active={active} activePct={100d*active/spans:F2} avgAbsPct={100*strain/spans:F4} maxAbsPct={100*peak:F4} avgLeft={stats.Left/eyes:F6} avgRight={stats.Right/eyes:F6} maxLeg={stats.PeakLeg:F6} avgPull={pull/spans:F6} maxPull={peakPull:F6} iterations={iterations} solveMs={ms:F2}");
            WriteLog("Sim2D-length.log", line);
        }

        internal static void WriteLog(string name, string line)
        {
            try
            {
                lock (LogLock)
                {
                    string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "ZKCAD", "Logs");
                    Directory.CreateDirectory(folder);
                    string path = Path.Combine(folder, name);
                    var file = new FileInfo(path);
                    if (file.Exists && file.Length >= 4 * 1024 * 1024)
                    {
                        if (File.Exists(path + ".previous")) File.Replace(path, path + ".previous", null);
                        else File.Move(path, path + ".previous");
                    }
                    File.AppendAllText(path, line + Environment.NewLine);
                }
            }
            catch (IOException ex) { Debug.WriteLine(ex.Message); }
            catch (UnauthorizedAccessException ex) { Debug.WriteLine(ex.Message); }
            catch (System.Security.SecurityException ex) { Debug.WriteLine(ex.Message); }
        }
#endif

        private void RelaxNetwork()
        {
            // Damped position Verlet, in needle pitches with positive Y up.
            // Keep the course lattice as weak support against rigid translation.
#if ENABLE_DEBUG
            var watch = TraceBed != null && nodes.Count > 0 ? Stopwatch.StartNew() : null;
#endif
            var stats = new CurveStats();
            int iterations = 0, stableSteps = 0;
            // Movement in needle pitches. Require consecutive quiet steps
            // after the last curve/contact refresh to reject Verlet reversals.
            const double stableMove = 0.00005;
            PrepareInterlocks();
            // Only change the underlap by the signed motion of its anchors.
            // Same-needle chains keep their axial support and no lateral bias.
            foreach (var link in footLinks)
            {
                ref var spring = ref springs[link.edge];
                spring.dx = link.guide + link.exit * spring.a.FootInset + link.entry * spring.b.FootInset;
            }
            if (gatheredFeet > 0)
                foreach (var pair in floats)
                    if (pair.Value.Bar != 0 && !pair.Value.GuideOnly)
                        FloatTraction(pair.Key.Item1, pair.Key.Item2, pair.Value, true);
            var contacts = AdjacentLegs();
            var state = yarnSpans.Count == 0 ? null : new Extension[springCount];
            double support = 4 * resistance;
            double travel = MaxTravel;
            int count = Math.Min(Math.Min(Environment.ProcessorCount, 4), 1 + nodes.Count / 10000);
            var strips = Partition(contacts, count);

            void Prepare(int owner)
            {
                var strip = strips[owner];
                foreach (var n in strip.Points)
                {
                    n.Fx = response * (n.IncomingX + n.OutgoingX - n.Preload)
                        - (support + n.ContactStiffness + n.VerticalSupport) * n.Shift;
                    n.ContactK = 0;
                    n.Fy = -support * n.Dy;
                }
                BalanceWales(strip.Points);
                if (state == null) return;
                foreach (int i in strip.Edges)
                {
                    ref readonly var e = ref springs[i];
                    if (e.a.Owner != owner) continue;
                    double x = e.dx + e.b.Shift - e.a.Shift, y = e.dy + e.b.Dy - e.a.Dy;
                    state[i].Delta = Math.Sqrt(x*x + y*y) - e.initial;
                    state[i].Pull = 0;
                }
            }

            void Accumulate(int owner)
            {
                var strip = strips[owner];
                foreach (int i in strip.Edges)
                {
                    ref readonly var e = ref springs[i];
                    double x = e.dx + e.b.Shift - e.a.Shift, y = e.dy + e.b.Dy - e.a.Dy;
                    double length = state == null ? Math.Sqrt(x*x + y*y) : e.initial + state[i].Delta;
                    if (length < 1e-9) continue;
                    double shared = state == null ? 0 : state[i].Pull;
                    double force = (e.preload + e.k * (length - e.initial) + shared) / length;
                    if (e.a.Owner == owner)
                    {
                        e.a.Fx += x * force;
                        e.a.Fy += y * force;
                    }
                    if (e.b.Owner == owner)
                    {
                        e.b.Fx -= x * force;
                        e.b.Fy -= y * force;
                    }
                }
                foreach (int i in strip.Pairs) contacts[i].React(owner);
            }

            void Integrate(int owner)
            {
                var strip = strips[owner];
                double max = 0;
                foreach (var n in strip.Points)
                {
                    double factor = .38 / (support + n.ContactStiffness + n.VerticalSupport + n.Stiffness + n.ContactK);
                    double x = n.Shift + .62 * (n.Shift - n.PrevX) + factor * n.Fx;
                    double y = n.FixedHeight ? 0 : n.Dy + .62 * (n.Dy - n.PrevY) + factor * n.Fy;
                    // Limit the proposed step before it becomes visible to other springs.
                    // Preserve direction and the original behaviour at small deflections.
                    double travel2 = x * x + y * y;
                    if (travel2 > .55 * .55 * travel * travel)
                    {
                        double distance = Math.Sqrt(travel2);
                        double ratio = SoftLimit(distance, travel) / distance;
                        x *= ratio;
                        y *= ratio;
                    }
                    // Keep the existing clearance for thick yarns and adjacent needle axes.
                    double limitX = Math.Max(0, .46 - n.Radius);
                    double limitY = Math.Max(0, Math.Min(.2 * pitchHeight, .5 * pitchHeight - n.Radius));
                    n.PrevX = n.Shift;
                    n.PrevY = n.Dy;
                    n.Shift = Math.Max(-limitX, Math.Min(limitX, x));
                    n.Dy = Math.Max(-limitY, Math.Min(limitY, y));
                    max = Math.Max(max, Math.Abs(n.Shift - n.PrevX) + Math.Abs(n.Dy - n.PrevY));
                }
                strip.MaxMove = max;
            }

            // Complete each stage before reading another strip's Delta, Pull
            // or position. Reuse the delegates throughout the relaxation.
            void Run(Action<int> stage)
            {
                if (count == 1) stage(0);
                else Parallel.For(0, count, stage);
            }
            Action<int> prepare = Prepare, transfer = i => TransferTension(strips[i], i, state);
            Action<int> accumulate = Accumulate, integrate = Integrate;
            for (int step = 0; step < IterationLimit; step++)
            {
                iterations++;
                Run(prepare);
                // First predict the tilt with the axial springs. Freeze the
                // curved residual for the next iterations, retaining the axial
                // derivative. Refresh once more on a converging full draw.
                if (state != null && (step == 4 || step == 12))
                {
                    stats = UpdateCurves(state);
                    contacts = AdjacentLegs();
                    IndexContacts(strips, contacts);
                }
                if (state != null) Run(transfer);
                Run(accumulate);
                Run(integrate);
                double max = 0;
                foreach (var strip in strips) max = Math.Max(max, strip.MaxMove);
                passes = iterations;
                residual = max;
                if (max < 1e-6 && (state == null || step >= 4)) break;
                if (!QuickPreview && step >= 13)
                {
                    stableSteps = max < stableMove ? stableSteps + 1 : 0;
                    if (stableSteps >= 3) break;
                }
            }
            SeparateLegs(contacts);
#if ENABLE_DEBUG
            if (watch != null) LogLength(state, stats, iterations, watch.Elapsed.TotalMilliseconds);
#endif
        }
    }
}
