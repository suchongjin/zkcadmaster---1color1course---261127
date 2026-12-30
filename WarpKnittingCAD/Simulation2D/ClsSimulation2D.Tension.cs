using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace WarpKnittingCAD
{
    // One batch belongs to one Draw2D request. Only the solved fields are shared by render workers.
    internal sealed partial class FabricDrawBatch
    {
        internal readonly bool Enabled = ClsSimulation2D.SimTensionEnabled;
        internal FabricBedField Front = new FabricBedField();
        internal FabricBedField Back = new FabricBedField();
        private bool keepNetwork;
        internal bool HorizontalRepeat;

        internal void ReturnNetwork()
        {
            if (!keepNetwork) return;
            Inputs.FrontNetwork = Front;
            Inputs.BackNetwork = Back;
        }
        internal readonly List<Action> Prepare = new List<Action>();
        internal readonly List<Func<Task>> Draw = new List<Func<Task>>();

        internal readonly List<Action<YarnScene>> Compose = new List<Action<YarnScene>>();
        internal readonly YarnView View = new YarnView();
        internal SimDrawInputs Inputs = new SimDrawInputs();

        internal void Configure(SimSettings settings, bool quickPreview = false)
        {
            HorizontalRepeat = settings.HorizontalRepeat;
            keepNetwork = quickPreview && Enabled && settings.StructurePreview && Inputs.CacheNetwork;
            if (keepNetwork && Inputs.FrontNetwork != null)
            {
                Front = Inputs.FrontNetwork;
                Back = Inputs.BackNetwork;
            }
            Inputs.FrontNetwork = Inputs.BackNetwork = null;
            Front.CacheLinks = Back.CacheLinks = keepNetwork;
            // Per-request only. A regular draw always uses the full budget.
            View.Scene.QuickPreview = Front.QuickPreview = Back.QuickPreview = quickPreview;
            View.Scene.TechnicalBack = settings.TechnicalBack;
#if ENABLE_DEBUG
            Front.TraceBed = "front";
            Back.TraceBed = "back";
#endif
            Front.Configure(settings);
            Back.Configure(settings);
        }

        internal readonly System.Diagnostics.Stopwatch Timer = System.Diagnostics.Stopwatch.StartNew();
        internal string Timing;
        internal async Task RunAsync()
        {
#if ENABLE_DEBUG
            long start = Timer.ElapsedMilliseconds, prepared = 0;
#endif
            await Task.Run(() =>
            {
                Front.BeginLoads();
                Back.BeginLoads();
                foreach (var prepare in Prepare)
                {
                    Front.BeginBar();
                    Back.BeginBar();
                    prepare();
                }
#if ENABLE_DEBUG
                prepared = Timer.ElapsedMilliseconds;
#endif
                Front.SolveTogether(Back);
            });
#if ENABLE_DEBUG
            long solved = Timer.ElapsedMilliseconds;
#endif
            await Task.WhenAll(Draw.Select(draw => draw()));
#if ENABLE_DEBUG
            long drawn = Timer.ElapsedMilliseconds;
#endif
            foreach (var compose in Compose) compose(View.Scene);
#if ENABLE_DEBUG
            Timing = $"screenPaths={Skia} logicalCpu={Environment.ProcessorCount} workerLimit={PathOptions.MaxDegreeOfParallelism} peakWorkers={PeakWorkers} setupMs={start} prepareMs={prepared-start} solveMs={solved-prepared} pathsMs={drawn-solved} composeMs={Timer.ElapsedMilliseconds-drawn} front=[{Front.Metrics}] back=[{Back.Metrics}]";
#endif
        }
    }

    // Needle coordinates use half pitches so an inlay between needles does not become a knitted contact.
    internal sealed partial class FabricBedField
    {
        private sealed class Node
        {
            // Keep the fields visited by every spring next to each other.
            internal double Shift, Dy, Fx, Fy, ContactK;
            internal double IncomingX, OutgoingX, Load, Next, ContactStiffness;
            internal double LeftPull, RightPull, AxialPull, TensionStiffness, VerticalSupport;

            internal void Apply(double horizontal, double axial, double stiffness, bool outgoing, int weight = 1)
            {
                if (outgoing) OutgoingX += weight * horizontal;
                else IncomingX += weight * horizontal;
                LeftPull += weight * Math.Max(0, -horizontal);
                RightPull += weight * Math.Max(0, horizontal);
                AxialPull += weight * axial;
                TensionStiffness += weight * stiffness;
            }
            internal double PrevX, PrevY, Preload, Stiffness, Radius;
            internal bool FixedHeight;
            internal int EndRow, PreviousRow = -1;
            internal double LegRadius, InsetLeft, InsetRight, Bundle, Seat, VerticalGrip, FootInset;
            internal double BowTransfer, CurveCorrection, TakeUp, BridgeDelta;
            internal int BridgeCount;
            internal int Bar, Owner;
            internal Node Above, Below;
            internal int AboveLegs, BelowLegs;
        }

        // Preserve insertion order, leg connectivity, radii, stiffness and
        // length constraints. Each yarn owns a contiguous range of load sites.
        private struct LoadSite
        {
            internal Node From, To;
            internal int Dx, Spring;
            internal bool Vertical;
        }
        internal bool CacheLinks;
        private bool reuseLinks;
        private List<LoadSite> sites;
        private readonly List<int> ends = new List<int>();
        private int yarnIndex;

        internal void BeginLoads()
        {
            if (!CacheLinks) return;
            reuseLinks = sites != null;
            if (!reuseLinks)
            {
                sites = new List<LoadSite>();
                return;
            }
            yarnIndex = currentBar = nextBar = 0;
            floats.Clear();
            foreach (var n in nodes.Values)
            {
                n.Shift = n.Dy = n.Fx = n.Fy = n.ContactK = 0;
                n.IncomingX = n.OutgoingX = n.Load = n.Next = n.ContactStiffness = 0;
                n.LeftPull = n.RightPull = n.AxialPull = n.TensionStiffness = n.VerticalSupport = 0;
                n.BowTransfer = n.CurveCorrection = n.TakeUp = n.BridgeDelta = 0;
                n.PrevX = n.PrevY = n.Preload = n.InsetLeft = n.InsetRight = 0;
            }
        }

        private void ApplySite(LoadSite site, double tension, double height)
        {
            var a = site.From;
            var b = site.To;
            double dx = site.Dx;
            double length = site.Spring >= 0 ? springs[site.Spring].initial : Math.Sqrt(dx * dx + height * height);
            double scale = length > 0 ? Math.Max(0, tension) / length : 0;
            double fx = scale * dx, axial = scale * height, stiffness = .5 * scale;
            if (site.Vertical)
            {
                // Both legs resist lateral drift. Only part of the axial
                // load narrows the envelope of a vertical chain.
                a.VerticalSupport += 2 * stiffness;
                b.VerticalSupport += 2 * stiffness;
                axial *= .08;
            }
            if (site.Spring >= 0)
            {
                springs[site.Spring].preload = Math.Max(0, tension) * response;
                a.Preload += fx;
                b.Preload -= fx;
            }
            a.Apply(fx, axial, stiffness, outgoing: true);
            b.Apply(-fx, axial, stiffness, outgoing: false);
        }

        internal bool QuickPreview { get; set; }
        private int passes;
        private double residual;
#if ENABLE_DEBUG
        internal string Metrics => FormattableString.Invariant($"network={structurePreview} quick={QuickPreview} nodes={nodes.Count} iterations={passes} maxMove={residual:G4}");
#endif
        private int IterationLimit => QuickPreview ? 12 : 80;
        private bool structurePreview;
        private double response = SimSettings.DefaultResponse, resistance = 1, retraction = 1;
        internal void Configure(SimSettings settings)
        {
            structurePreview = settings.StructurePreview;
            response = settings.Response;
            lengthConstraint = settings.LengthConstraint;
            edgeBalance = settings.EdgeBalance;
            interlockTightness = settings.InterlockTightness;
            resistance = settings.Resistance;
            retraction = settings.Retraction;
        }

        private int currentBar, nextBar;
        internal void BeginBar() => currentBar = ++nextBar;

        private readonly Dictionary<(int needle, int course), Node> nodes =
            new Dictionary<(int, int), Node>();

        internal static int Contact(int col, int start, int end)
        {
            return 2 * (col - start) + (start == end ? 1 : start > end ? 2 : 0);
        }

        // Canonicalise only the contact identity. Yarn coordinates and
        // signed underlap distances must stay local across the seam.
        internal double YarnRadius;
        internal int RepeatWidth;
        private int Column(int col) => RepeatWidth == 0 ? col : (col % RepeatWidth + RepeatWidth) % RepeatWidth;
        private (int needle, int row) Key(int needle, int row)
        {
            int period = 2 * RepeatWidth;
            if (period > 0 && (needle < 0 || needle >= period))
                needle = (needle % period + period) % period;
            return (needle, row);
        }

        private Node At(int needle, int course)
        {
            var key = Key(needle, course);
            if (!nodes.TryGetValue(key, out var node))
                nodes.Add(key, node = new Node());
            return node;
        }

        internal double Shift(int needle, int course)
        {
            return nodes.TryGetValue(Key(needle, course), out var node) ? node.Shift : 0;
        }

        // Dimensionless, bounded compliance of the loop envelope. Opposed side pulls
        // may open the eye even when their signed resultant at a contact is zero.
        internal (double width, double crown, double leftBow, double rightBow, double rounding, double seat) LoopShape(
            int needle, int footCourse, int arcCourse)
        {
            nodes.TryGetValue(Key(needle, footCourse), out var foot);
            nodes.TryGetValue(Key(needle, arcCourse), out var arc);
            return ShapeAt(foot, arc, arcCourse);
        }

        private (double width, double crown, double leftBow, double rightBow, double rounding, double seat)
            ShapeAt(Node foot, Node arc, int arcCourse)
        {
            double left = ((foot?.LeftPull ?? 0) + (arc?.LeftPull ?? 0)) * 0.5;
            double right = ((foot?.RightPull ?? 0) + (arc?.RightPull ?? 0)) * 0.5;
            double axial = ((foot?.AxialPull ?? 0) + (arc?.AxialPull ?? 0)) * 0.5;
            // The response controls both grid displacements and the local envelope.
            axial *= response;
            double stretch = axial / (resistance + axial);
            double spread = response * Math.Min(left, right);
            // Let the legs take most of the extension. Crown is a rise ratio, not a radius.
            double width = 1 - .18 * stretch + .12 * spread / (1 + spread);
            double crown = 1 - .15 * stretch;
            double rounding = Math.Min(1, 2 * stretch);
            // The leg facing the stronger pull straightens; the opposite leg keeps its slack.
            double upper = foot?.OutgoingX ?? 0, lower = foot?.IncomingX ?? 0;
            double imbalance = response * (upper - lower) / (1 + response * (Math.Abs(upper) + Math.Abs(lower)));
            // Positive take-up tightens the head and consumes existing bow.
            // Slack is stored in the eye, never converted into compressive force.
            double take = foot?.TakeUp ?? 0;
            double transfer = foot?.BowTransfer ?? 0;
            double bow = .18 * Math.Max(0, -take);
            double keep = 1 - .65 * Math.Max(0, take);
            width *= 1 - .16 * take;
            crown *= 1 - .18 * take;
            double seat = foot != null && foot.Above == arc && foot.EndRow == arcCourse ? foot.Seat : 0;
            // Keep the plain shoulder wider than the gathered feet.
            if (!structurePreview) width *= .85;
            if (seat > 0) FitInterlock(foot, ref width, ref crown, ref rounding);
            // Keep the crown curved, but let the two endpoints alone
            // determine the slope of each axially loaded column.
            if (axial > 0 || seat > 0) return (width, crown, 0, 0, rounding, seat);
            return (width, crown, .42 * Math.Max(0, imbalance) * keep + bow + transfer,
                .42 * Math.Max(0, -imbalance) * keep + bow - transfer, rounding, seat);
        }

        private readonly Dictionary<(int, List<(int, int)>), FloatPlan> floats =
            new Dictionary<(int, List<(int, int)>), FloatPlan>();

        internal FloatPlan Floats(int col, List<(int, int)> laps)
        {
            floats.TryGetValue((Column(col), laps), out var plan);
            return plan;
        }

        // A bar excluded from the force solve can still form a visible interlock.
        private readonly HashSet<(int needle, int row)> passiveEyes = new HashSet<(int, int)>();

        internal bool HasEye(int needle, int row) =>
            (nodes.TryGetValue(Key(needle, row), out var eye) && eye.AboveLegs > 0) ||
            passiveEyes.Contains(Key(needle, row));

        internal void AddYarn(int col, List<(int start, int end)> laps, double tension,
            double courseHeightInPitches, bool periodic)
        {
            PrepareYarn(col, laps, tension, courseHeightInPitches, periodic, null, true, true);
        }

        internal void PrepareYarn(int col, List<(int start, int end)> laps, double tension,
            double courseHeightInPitches, bool periodic, List<(int, int)> paired, bool evenPairs, bool solve)
        {
            if (laps == null || laps.Count == 0) return;
            pitchHeight = Math.Max(1e-4, courseHeightInPitches);
            var plan = FloatPlan.Build(laps, tension, courseHeightInPitches, periodic, paired, evenPairs);
            if (plan != null) floats[(col, laps)] = plan;
            if (!solve)
            {
                if (reuseLinks) return;
                for (int i = 0; i < laps.Count; i++)
                {
                    var lap = laps[i];
                    int start = Contact(col, lap.start, lap.end);
                    int step = 2 * Math.Sign(lap.start - lap.end);
                    for (int j = 0; j < Math.Abs(lap.start - lap.end); j++)
                        passiveEyes.Add(Key(start + j * step, i));
                }
                return;
            }
            int bar = currentBar == 0 ? ++nextBar : currentBar;
            if (plan != null)
            {
                plan.Bar = bar;
                plan.GuideRadius = YarnRadius;
                plan.Periodic = periodic;
                if (plan.GuideOnly) return;
            }
            if (reuseLinks)
            {
                int start = yarnIndex == 0 ? 0 : ends[yarnIndex - 1];
                int end = ends[yarnIndex++];
                for (int i = start; i < end; i++) ApplySite(sites[i], tension, courseHeightInPitches);
                return;
            }
            // These indices belong to this one threaded yarn, even when several
            // bars share the same nodes or reuse the same lapping sequence.
            int firstLeg = -1, previousLeg = -1, bridge = -1;
            bool share = structurePreview && response > 0 && lengthConstraint > 0;
            for (int row = 0; row < laps.Count; row++)
            {
                int incoming = bridge;
                bridge = -1;
                int span = plan?.Steps[row] ?? 0;
                if (span < 0) continue;
                var lap = laps[row];
                int next = row + 1;
                if (periodic && next == laps.Count) next = 0;
                int first = Contact(col, lap.start, lap.end);
                int last = Contact(col, lap.end, lap.start);
                int legStart = springCount;
                // Each knitted needle connects the loop feet to its arc on the next course.
                for (int needle = Math.Min(first, last); lap.start != lap.end && needle <= Math.Max(first, last); needle += 2)
                {
                    var foot = At(needle, row);
                    var arc = At(needle, next);
                    // -1 means several bars knit at the same needle.
                    if (!structurePreview && YarnRadius > foot.LegRadius) foot.LegRadius = YarnRadius;
                    if (foot.Bar == 0) foot.Bar = bar;
                    else if (foot.Bar != bar) foot.Bar = -1;
                    if (structurePreview)
                    {
                        foot.EndRow = next;
                        Link(foot, arc, 0, courseHeightInPitches, 0, true);
                        if (span > 1 || plan?.Steps[(row + laps.Count - 1) % laps.Count] == -1)
                            foot.FixedHeight = true;
                    }
                    foot.Above = arc;
                    foot.AboveLegs++;
                    arc.Below = foot;
                    arc.BelowLegs++;
                }
                // In a multi-needle overlap, use the eyes directly touching
                // the underlap, in yarn travel order rather than needle order.
                int entryLeg = -1, exitLeg = -1;
                if (share && springCount > legStart)
                {
                    entryLeg = first <= last ? legStart : springCount - 1;
                    exitLeg = first <= last ? springCount - 1 : legStart;
                    if (row == 0) firstLeg = entryLeg;
                    ShareLength(previousLeg, incoming, entryLeg);
                }
                previousLeg = exitLeg;
                if (next == laps.Count) continue; // open crop boundary
                // The loop arc still interlocks one course above. Only its outgoing
                // float skips the intervening courses, without creating phantom loads.
                if (span > 1) continue; // resolved once other bars have registered their loops
                var following = laps[next];
                int entry = Contact(col, following.start, following.end);
                bool knitted = lap.start != lap.end && following.start != following.end;
                var site = new LoadSite
                {
                    From = At(last, row), To = At(entry, next),
                    Dx = lap.end - following.start, Spring = -1,
                    Vertical = last == entry && knitted
                };
                if (structurePreview && knitted)
                {
                    int index = springCount;
                    Link(site.From, site.To, site.Dx, courseHeightInPitches, 0, false);
                    if (springCount > index)
                    {
                        site.Spring = index;
                        if (!site.Vertical)
                            footLinks.Add((index, site.Dx, Math.Sign(lap.start - lap.end),
                                Math.Sign(following.start - following.end)));
                        if (share) bridge = index;
                    }
                }
                sites?.Add(site);
                ApplySite(site, tension, courseHeightInPitches);
            }
            if (sites != null) ends.Add(sites.Count);
            if (periodic && laps.Count > 1) ShareLength(previousLeg, bridge, firstLeg);
        }

        // A turn can bear against a loop on its inner side. A projected crossing
        // alone does not pin a float. Half-pitch inlay nodes never qualify.
        private void ResolveFloat(int col, List<(int start, int end)> laps, FloatPlan plan)
        {
            int count = laps.Count;
            double h = Math.Max(.0001, plan.CourseHeight);
            double t = plan.Tension;
            plan.Displacement = new double[count];
            plan.Supports = new int[count]; // signed half-pitch step from the guide
            double Projection(double x) => x / Math.Sqrt(x * x + h * h);
            for (int i = 0; i < count; i++)
            {
                if (!plan.GuideOnly && plan.Steps[i] != -1) continue;
                if (!plan.Periodic && (i == 0 || i == count - 1)) continue;
                int guide = laps[i].start;
                // LoadGuide already handled the exact eye. Retain the original
                // free retraction and neighbouring contact only elsewhere.
                if (plan.IsJacGuide && nodes.TryGetValue(Key(2*(col + plan.GuideShift(i) + 1 - guide),i), out var exact)
                    && exact.AboveLegs > 0 && exact.Bar != 0 && exact.Bar != plan.Bar) continue;
                double left = Projection(guide - laps[(i + count - 1) % count].end);
                double right = Projection(guide - laps[(i + 1) % count].start);
                double pull = t * (left + right);
                if (plan.GuideOnly && Math.Abs(pull) < 1e-8) continue;
                // Linearized restoring stiffness at this bend. With no support
                // its displacement is pull / k; a knitted loop adds its stiffness.
                double travel = plan.GuideOnly ? .32 : .16;
                double k = (1 + Math.Abs(pull)) / travel;
                int side = plan.GuideOnly ? Math.Sign(pull) : 1 + 2 * plan.GuideShift(i);
                int needle = Contact(col,guide,guide) + side + (plan.GuideOnly ? 2 * plan.GuideShift(i) : 0);
                if (nodes.TryGetValue(Key(needle, i), out var loop) && loop.Bar != 0 && loop.Bar != plan.Bar
                    && (plan.GuideOnly || loop.AboveLegs > 0))
                {
                    plan.Supports[i] = side;
                    if (Math.Abs(pull) >= 1e-8) loop.ContactStiffness += k;
                    // A guide-only yarn has no knitted ends. Transfer its local
                    // transverse reaction directly to the supporting loop.
                    if (plan.GuideOnly) loop.Apply(pull, 0, 0, false);
                }
                else
                {
                    // Limit travel on both sides so adjacent uprights cannot swap.
                    plan.Displacement[i] = retraction * pull / k;
                }
            }
            if (plan.GuideOnly) return;

            FloatTraction(col, laps, plan, false);
        }

        // Resolve supports once. After seating, replace only the end traction
        // whose direction changed, without counting the float load twice.
        private void FloatTraction(int col, List<(int start, int end)> laps, FloatPlan plan, bool correct)
        {
            int count = laps.Count;
            double h = Math.Max(.0001, plan.CourseHeight), t = plan.Tension;
            // Split the old end-to-end traction at actual supports. Each span
            // acts on both ends exactly once, including across a repeat boundary.
            for (int row = 0; row < count; row++)
            {
                int span = plan.Steps[row];
                if (span <= 1) continue;
                var lap = laps[row];
                int exit = Contact(col, lap.end, lap.start);
                double x = exit * .5 + .125 * Math.Sign(lap.start - lap.end);
                Node from = At(exit, row);
                double shift = correct ? -from.FootInset * Math.Sign(lap.start - lap.end) : 0;
                int last = 0;
                for (int j = 1; j <= span; j++)
                {
                    int i = (row + j) % count;
                    if (j < span && plan.Supports[i] == 0) continue;
                    var dest = laps[i];
                    int needle = Contact(col, dest.start, dest.end) + plan.Supports[i];
                    double target = j == span ? needle * .5 - .125 * Math.Sign(dest.start - dest.end)
                        : needle * .5;
                    double dx = target - x, dy = (j - last) * h;
                    double scale = t / Math.Sqrt(dx * dx + dy * dy);
                    Node to = At(needle, i);
                    double endShift = correct && j == span ? to.FootInset * Math.Sign(dest.start - dest.end) : 0;
                    if (!correct || endShift != shift)
                    {
                        if (correct)
                        {
                            from.Apply(dx * scale, dy * scale, .5 * scale, last == 0, -1);
                            to.Apply(-dx * scale, dy * scale, .5 * scale, false, -1);
                            dx += endShift - shift;
                            scale = t / Math.Sqrt(dx * dx + dy * dy);
                        }
                        from.Apply(dx * scale, dy * scale, .5 * scale, last == 0);
                        to.Apply(-dx * scale, dy * scale, .5 * scale, false);
                    }
                    shift = endShift;
                    from = to;
                    last = j;
                    x = target;
                }
            }
        }

        // Resolve against the same needle axes as the renderer, after every
        // bar on this bed has registered its eyes. Never create a missing eye.
        private FabricBedField opposite;
        private bool rearBed;

        // Use the projected needle only for a split guide with knitting
        // on the opposite bed. Local loop contact always takes precedence.
        private Node GuideEye(FloatPlan plan, int needle, int row, out FabricBedField owner)
        {
            owner = this;
            if (nodes.TryGetValue(Key(needle,row), out var eye) && eye.AboveLegs > 0 &&
                eye.Bar != 0 && eye.Bar != plan.Bar) return eye;
            if (response > 0 && plan.FixedGuide && opposite != null &&
                opposite.nodes.TryGetValue(opposite.Key(needle,row), out eye) &&
                eye.AboveLegs > 0 && eye.Bar != 0)
            {
                owner = opposite;
                return eye;
            }
            return null;
        }

        // One edge per actual span. Both beds contribute before any correction
        // is committed. Same-field preview springs already handle their spans.
        private readonly List<(Node a, Node b, double k)> transfers = new();

        private void GatherTransfers(List<(Node a, Node b, double k)> edges)
        {
            foreach (var (a,b,k) in edges)
            {
                double delta = k * (b.Shift - a.Shift);
                a.Next += delta;
                b.Next -= delta;
                a.ContactK += k;
                b.ContactK += k;
            }
        }

        private void ApplyTransfers()
        {
            void Adjust(Node n)
            {
                if (n.ContactK == 0) return;
                double support = 4 * resistance + n.VerticalSupport + n.ContactStiffness
                               + .5 * (n.AboveLegs + n.BelowLegs) + n.Stiffness;
                double dx = n.Next / (support + 2 * n.ContactK);
                double limit = Math.Min(.46 - (structurePreview ? n.Radius : 0),
                    Math.Sqrt(Math.Max(0, MaxTravel * MaxTravel - n.Dy * n.Dy)));
                limit = Math.Max(0,limit);
                n.Shift = Math.Max(-limit,Math.Min(limit,n.Shift + dx));
                n.Next = n.ContactK = 0;
            }
            foreach (var (a,b,_) in transfers) { Adjust(a); Adjust(b); }
            transfers.Clear();
        }

        private void LoadGuide(int col, List<(int start, int end)> laps, FloatPlan plan)
        {
            int count = laps.Count;
            if (count < 2 || plan.Tension <= 0) return;
            // Opposite-bed knitting anchors the yarn, but does not clamp a
            // free return on this bed. Translate each straight run as a unit.
            // UpdateFloatPositions replaces this estimate at actual loop eyes.
            if (plan.FixedGuide && plan.IsJacGuide && !plan.Stationary && response > 0 && retraction > 0)
            {
                plan.Displacement = new double[count];
                int first = 0;
                if (plan.Periodic)
                    while (first < count && Axis(first) == Axis(0)) first++;
                double Project(int d) => d / Math.Sqrt(d*(double)d + plan.CourseHeight*plan.CourseHeight);
                for (int k = first; k < first + count;)
                {
                    int begin = k++, axis = Axis(begin % count);
                    while (k < first + count && Axis(k % count) == axis) k++;
                    double pull = 0;
                    if (plan.Periodic || begin > 0) pull += Project(Axis((begin+count-1)%count)-axis);
                    if (plan.Periodic || k < count) pull += Project(Axis(k%count)-axis);
                    pull *= response * plan.Tension;
                    double shift = .32 * retraction * pull / (resistance + Math.Abs(pull));
                    for (int row = begin; row < k; row++) plan.Displacement[row%count] = shift;
                }
            }
            if (nodes.Count == 0 && (opposite == null || opposite.nodes.Count == 0)) return;
            double h = Math.Max(.0001, plan.CourseHeight);
            int Axis(int i) => col + plan.GuideShift(i) + 1 - laps[i].start;

            int x = Axis(0);
            Node a = GuideEye(plan,2*x,0,out var owner);
            for (int j=1; j<count+(plan.Periodic ? 1 : 0); j++)
            {
                int i = j == count ? 0 : j;
                int next = Axis(i);
                Node b = GuideEye(plan,2*next,i,out var nextOwner);
                double dx = next - x;
                if (a != null || b != null)
                {
                    double scale = plan.Tension / Math.Sqrt(dx*dx + h*h);
                    double fx = dx*scale, axial = h*scale;
                    // Both forces act at the eye, not at the next loop crown.
                    a?.Apply(fx, axial, 0, false);
                    b?.Apply(-fx, axial, 0, false);
                    if (a != null && b != null && a != b && plan.FixedGuide &&
                        owner != nextOwner)
                    {
                        // Tangent of T*dx / length at the nominal span.
                        transfers.Add((a,b,response * scale * h*h / (dx*dx + h*h)));
                    }
                    if (a != null && b != null && a != b && owner == nextOwner)
                    {
                        if (structurePreview)
                        {
                            owner.Link(a,b,dx,h,plan.Tension,false);
                            a.Preload += fx;
                            b.Preload -= fx;
                        }
                        else if (dx == 0 && a.Above == b)
                            a.TensionStiffness += scale;
                    }
                }
                x = next;
                owner = nextOwner;
                a = b;
            }
        }

        internal void Solve() => SolveTogether(null);

        internal void SolveTogether(FabricBedField other)
        {
            opposite = other;
            rearBed = false;
            if (other != null)
            {
                other.opposite = this;
                other.rearBed = true;
            }
            int localEdges = springCount, otherEdges = other?.springCount ?? 0;
            LoadFloats();
            other?.LoadFloats();
            RelaxBed(localEdges);
            other?.RelaxBed(otherEdges);
            if (other != null && (transfers.Count != 0 || other.transfers.Count != 0))
            {
                // The relaxation scratch fields are no longer live.
                foreach (var (a,b,_) in transfers) a.Next = b.Next = a.ContactK = b.ContactK = 0;
                foreach (var (a,b,_) in other.transfers) a.Next = b.Next = a.ContactK = b.ContactK = 0;
                GatherTransfers(transfers);
                other.GatherTransfers(other.transfers);
                ApplyTransfers();
                other.ApplyTransfers();
            }
            UpdateFloatPositions();
            other?.UpdateFloatPositions();
        }

        private void LoadFloats()
        {
            foreach (var pair in floats)
            {
                var plan = pair.Value;
                if (plan.Bar == 0 || plan.Displacement != null) continue;
                if (plan.GuideOnly && (plan.FixedGuide || plan.IsJacGuide || plan.Stationary))
                {
                    LoadGuide(pair.Key.Item1, pair.Key.Item2, plan);
                    if (!plan.FixedGuide && !plan.Stationary)
                        ResolveFloat(pair.Key.Item1, pair.Key.Item2, plan);
                }
                else
                    ResolveFloat(pair.Key.Item1, pair.Key.Item2, plan);
            }

        }

        private void RelaxBed(int baseEdges)
        {
            if (structurePreview) RelaxNetwork();
            else SolveLateral();
            // Preview cache owns only the permanent knitted links.
            while (springCount > baseEdges)
            {
                ref var e = ref springs[--springCount];
                e.a.Stiffness -= e.k;
                e.b.Stiffness -= e.k;
                e = default;
            }
        }

        private void SolveLateral()
        {
            // Relative stiffness in force units per needle pitch. Jacobi solves the anchored lateral
            // spring network; multiplicity counts actual yarns joining the same pair of contacts.
            // Resolve the two horizontal tractions on opposite ends of the loop axis.
            // Equal pulls translate both ends; opposite pulls can rotate the loop even
            // when their resultant is zero. Keep both forces on the yarn for an inlay.
            foreach (var n in nodes.Values) n.Load = n.IncomingX;
            foreach (var n in nodes.Values) (n.Above ?? n).Load += n.OutgoingX;
            double support = 4 * resistance, leg = 0.5;
            for (int pass = 0; pass < IterationLimit; pass++)
            {
                double maxChange = 0;
                foreach (var n in nodes.Values)
                {
                    // Use the same stiffness at both ends of each loop, including the repeat seam.
                    double ku = n.Above == null ? 0 : leg * n.AboveLegs + n.TensionStiffness;
                    double kd = n.Below == null ? 0 : leg * n.BelowLegs + n.Below.TensionStiffness;
                    n.Next = (response * n.Load + ku * (n.Above?.Shift ?? 0) + kd * (n.Below?.Shift ?? 0))
                        / (support + ku + kd + n.ContactStiffness + n.VerticalSupport);
                    maxChange = Math.Max(maxChange, Math.Abs(n.Next - n.Shift));
                }
                foreach (var n in nodes.Values) n.Shift = n.Next;
                passes = pass + 1;
                residual = maxChange;
                if (maxChange < 0.000001) break;
            }

            // Compress large displacements only after Jacobi converges, once per node.
            double limit = Math.Min(.46, MaxTravel);
            foreach (var n in nodes.Values)
                n.Shift = SoftLimit(n.Shift, limit);
        }

        private void UpdateFloatPositions()
        {
            foreach (var pair in floats)
            {
                var plan = pair.Value;
                if (plan.Bar == 0 || plan.Stationary) continue;
                plan.RearBed = rearBed;
                var (col, laps) = pair.Key;
                for (int i = 0; i < laps.Count; i++)
                {
                    // Match the actual needle before considering a neighbouring turn.
                    // The integral traverse remains in the path, only the solved offset is added.
                    var lap = laps[i];
                    if (lap.Item1 == lap.Item2 && GuideEye(plan,2*(col+plan.GuideShift(i)+1-lap.Item1),i,out var owner) is Node eye)
                    {
                        if (plan.EyeHeight == null)
                        {
                            plan.EyeHeight = new double[laps.Count];
                            for (int k=0;k<laps.Count;k++) plan.EyeHeight[k] = double.NaN;
                            plan.Supports ??= new int[laps.Count];
                            plan.Displacement ??= new double[laps.Count];
                        }
                        plan.Supports[i] = plan.GuideOnly ? 1 : 1 + 2 * plan.GuideShift(i);
                        plan.Displacement[i] = eye.Shift;
                        if (plan.IsJacGuide && plan.JacSide(i) != 0)
                        {
                            SetGuideWrap(plan, i, laps.Count, plan.JacSide(i), eye, owner);
                        }
                        plan.EyeHeight[i] = structurePreview ? eye.Dy / pitchHeight : 0;
                        continue;
                    }
                    if (plan.Supports == null) continue;
                    int side = plan.Supports[i];
                    if (side == 0) continue;
                    int needle = 2 * (col + (plan.GuideOnly ? plan.GuideShift(i) : 0) - laps[i].Item1) + 1 + side;
                    double limit = plan.GuideOnly ? .32 : .16;
                    plan.Displacement[i] = Math.Max(-limit, Math.Min(limit, Shift(needle, i)));
                }
                if (!plan.IsJacGuide && plan.EyeHeight != null) WrapGuideTurns(col, laps, plan);
            }
        }

        private void SetGuideWrap(FloatPlan plan, int i, int count, int side, Node eye, FabricBedField owner)
        {
            double gap = Math.Max(.04, response > 0 ? eye.LegRadius + plan.GuideRadius : 2 * eye.LegRadius);
            double width = owner.footWidth;
            if (response > 0) width *= owner.ShapeAt(eye, eye.Above, eye.EndRow).width;
            else if (!plan.IsJacGuide) width = Math.Max(width, owner.shoulderWidth);
            double factor = rearBed && owner != this ? .375 : .5;
            plan.WrapOffset ??= new double[count];
            plan.WrapOffset[i] = side * Math.Min(.45, factor * width + gap);
        }

        // Work by equal-position runs so a long upright stays on one side of the loop.
        // Needle numbers increase to the left. A local minimum turns on the right.
        private void WrapGuideTurns(int col, List<(int start, int end)> laps, FloatPlan plan)
        {
            int n = laps.Count, first = 0;
            bool At(int i, int x) => laps[i].start == x && laps[i].end == x;
            if (plan.Periodic && At(0, laps[0].start))
            {
                while (first < n && At(first, laps[0].start)) first++;
                if (first == n) return;
            }
            for (int k = first; k < first + n;)
            {
                int begin = k++, x = laps[begin % n].start;
                if (!At(begin % n, x)) continue;
                while (k < first + n && At(k % n, x)) k++;
                int incoming = begin == 0 && !plan.Periodic ? 0 : Math.Sign(laps[(begin+n-1)%n].end - x);
                int outgoing = k == n && !plan.Periodic ? 0 : Math.Sign(laps[k%n].start - x);
                int side = Math.Sign(incoming + outgoing);
                if (side == 0) continue;
                double largest = 0;
                for (int j = begin; j < k; j++)
                {
                    int i = j % n;
                    if (!plan.OnEye(i)) continue;
                    var eye = GuideEye(plan,2*(col+plan.GuideShift(i)+1-x),i,out var owner);
                    SetGuideWrap(plan, i, n, side, eye, owner);
                    largest = Math.Max(largest, Math.Abs(plan.WrapOffset[i]));
                }
                if (k - begin > 1 && largest > 0)
                    for (int j = begin; j < k; j++)
                        if (plan.OnEye(j % n)) plan.WrapOffset[j % n] = side * largest;
            }
        }
    }

    public partial class ClsSimulation2D
    {
        public static bool SimTensionEnabled { get; set; } = true;
    }
}
