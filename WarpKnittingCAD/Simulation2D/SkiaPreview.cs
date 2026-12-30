using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace WarpKnittingCAD
{
    // Keep original double commands for WPF. Never round-trip exports through float SKPath.
    internal sealed class ScreenStroke
    {
        SKPath Path = new SKPath();
        // Larger groups limit native allocations while retaining original MoveTo boundaries.
        readonly int screenSize;
        List<double> data = new List<double>();
        internal Rect Bounds = Rect.Empty;
        internal ScreenStroke(int sectionSize) { screenSize=2*sectionSize; }
        void P(Point p) { data.Add(p.X); data.Add(p.Y); }
        void Op(int code,bool a,bool b) => data.Add(code+(a?8:0)+(b?16:0));
        internal void Move(Point p,bool filled,bool closed)
        {
            if(figures>0 && figures%screenSize==0)
            {
                if(chunks==null)chunks=new List<(SKPath,Rect,int)>();
                FinishChunk();
                Path=new SKPath();
            }
            figures++;
            Op(1,filled,closed); P(p); Path.MoveTo((float)p.X,(float)p.Y);
        }
        internal void Line(Point p,bool stroke,bool smooth)
        {
            Op(2,stroke,smooth); P(p); Path.LineTo((float)p.X,(float)p.Y);
        }
        internal void Curve(Point a,Point b,Point c,bool stroke,bool smooth)
        {
            Op(3,stroke,smooth); P(a); P(b); P(c);
            Path.CubicTo((float)a.X,(float)a.Y,(float)b.X,(float)b.Y,(float)c.X,(float)c.Y);
        }
        internal void Arc(Point p,Size r,double angle,bool large,SweepDirection dir,bool stroke,bool smooth)
        {
            Op(4,stroke,smooth); P(p); data.Add(r.Width); data.Add(r.Height); data.Add(angle);
            data.Add(large?1:0); data.Add((int)dir);
            Path.ArcTo((float)r.Width,(float)r.Height,(float)angle,
                large?SKPathArcSize.Large:SKPathArcSize.Small,
                dir==SweepDirection.Clockwise?SKPathDirection.Clockwise:SKPathDirection.CounterClockwise,
                (float)p.X,(float)p.Y);
        }
        // Split at MoveTo only. Append selected contours into one draw so overlaps
        // retain the original stroke blending and winding order.
        List<(SKPath path,Rect bounds,int end)> chunks;
        int figures;
        internal int Commands { get; private set; }
        internal int PathCount => chunks?.Count ?? 1;
        internal long BufferBytes => (long)(data?.Capacity??0)*sizeof(double);
        void FinishChunk()
        {
            if(Path.IsEmpty)return;
            var b=Path.Bounds;
            var rect=new Rect(b.Left,b.Top,b.Width,b.Height);
            Bounds.Union(rect);
            Commands+=Path.VerbCount;
            chunks?.Add((Path,rect,data.Count));
        }
        internal void Finish()=>FinishChunk();
        internal void Discard()
        {
            if(chunks==null)Path.Dispose();
            else foreach(var c in chunks)c.path.Dispose();
        }
        internal SKPath SelectPath(Rect region,bool full,SKPath scratch,PreviewMetrics metrics)
        {
            metrics.ScreenInput+=Commands;
            if(chunks==null)return Path;
            metrics.Sections+=chunks.Count;
            bool clip=false;
            if(!full && !region.Contains(Bounds))
            {
                int hits=0;
                foreach(var c in chunks)if(c.bounds.IntersectsWith(region))hits++;
                int skip=chunks.Count-hits;
                metrics.CandidateSections+=skip;
                // Avoid filtering for small savings. All selected pieces share one draw.
                clip=skip*100L>=60L*chunks.Count;
                if(clip)
                {
                    metrics.SkippedSections+=skip;
                    metrics.ClippedPaths++;
                    if(hits==0)return null;
                }
            }
            if(!clip)metrics.FullPaths++;
            scratch.Rewind();
            foreach(var c in chunks)
                if(!clip || c.bounds.IntersectsWith(region))scratch.AddPath(c.path);
            return scratch;
        }
        // Offsets point to the original double MoveTo. SK floats are only used for culling.
        // Preserve contour order and draw all selected contours together for identical blending.
        // The scene owns each source path. Only the per-pass scratch path is rewritten.
        internal bool SelectDetail(Rect viewport,DetailPainter detail,PreviewMetrics metrics,Func<bool> stop)
        {
#if ENABLE_DEBUG
            long start=Stopwatch.GetTimestamp();
#endif
            var selected=detail.Selected;
            selected.Clear();
            if(chunks==null)selected.Add(Path);
            else
            {
                foreach(var chunk in chunks)
                    if(chunk.bounds.IntersectsWith(viewport))selected.Add(chunk.path);
                int skipped=chunks.Count-selected.Count;
                metrics.Sections+=chunks.Count;
                metrics.SkippedSections+=skipped;
                metrics.CandidateSections+=skipped;
                if(skipped>0)metrics.ClippedPaths++;else metrics.FullPaths++;
            }
#if ENABLE_DEBUG
            long merge=Stopwatch.GetTimestamp();
            metrics.SelectTicks+=merge-start;
#endif
            if(selected.Count==0)return false;
            detail.Path.Rewind();
            foreach(var contour in selected)
            {
                if(stop())return false;
                detail.Path.AddPath(contour);
                metrics.NativeSections++;
            }
#if ENABLE_DEBUG
            metrics.MergeTicks+=Stopwatch.GetTimestamp()-merge;
#endif
            return true;
        }

        internal Geometry Visible(YarnLayers owner,DetailSections cache,Rect viewport,FillRule rule,PreviewMetrics metrics,Func<bool> stop=null)
        {
            if(Bounds.IsEmpty || !viewport.IntersectsWith(Bounds))return null;
            if(chunks==null)return cache.Get(owner,this,0,rule,metrics);
            metrics.Sections+=chunks.Count;
            StreamGeometry first=null;
            GeometryGroup group=null;
            int skipped=0;
            for(int i=0;i<chunks.Count;i++)
            {
                if(!chunks[i].bounds.IntersectsWith(viewport)){skipped++;continue;}
                if(stop?.Invoke()==true)return null;
                var part=cache.Get(owner,this,i,rule,metrics);
                if(first==null)first=part;
                else
                {
                    if(group==null){group=new GeometryGroup{FillRule=rule};group.Children.Add(first);}
                    group.Children.Add(part);
                }
            }
            metrics.SkippedSections+=skipped;
            metrics.CandidateSections+=skipped;
            if(skipped>0)metrics.ClippedPaths++;else metrics.FullPaths++;
            if(group==null)return first;
            group.Freeze();
            return group;
        }
        // WPF does not expose native geometry sizes. Charge three times the encoded
        // double payload plus per-entry overhead. Source data belongs to the scene.
        internal long CacheCost(int section)
        {
            int start=section<=0 ? 0 : chunks[section-1].end;
            int end=section<0 || chunks==null ? data.Count : chunks[section].end;
            return 1024L+3L*(end-start)*sizeof(double);
        }
        internal StreamGeometry Replay(FillRule rule,int section=-1)
        {
            var g=new StreamGeometry { FillRule=rule };
            int i=section<=0 ? 0 : chunks[section-1].end;
            int end=section<0 || chunks==null ? data.Count : chunks[section].end;
            Point Next()=>new Point(data[i++],data[i++]);
            using (var w=new YarnPathWriter(g))
            while(i<end)
            {
                int op=(int)data[i++];
                bool a=(op&8)!=0,b=(op&16)!=0;
                switch(op&7)
                {
                    case 1: w.BeginFigure(Next(),a,b); break;
                    case 2: w.LineTo(Next(),a,b); break;
                    case 3: w.BezierTo(Next(),Next(),Next(),a,b); break;
                    case 4: w.ArcTo(Next(),new Size(data[i++],data[i++]),data[i++],
                        data[i++]!=0,(SweepDirection)data[i++],a,b); break;
                }
            }
            g.Freeze();
            return g;
        }

    }

    // Cache only frozen, visible WPF sections. Eviction drops the cache reference;
    // a DrawingVisual already using the geometry keeps its own reference.
    internal sealed class DetailSections
    {
        const int Minimum=2048, Maximum=8192;
        const long Budget=64L*1024*1024;
        int limit=Minimum,occupied,demand,smallFrames;
        long estimatedBytes;
        object lastRequest;

        void DropOldest(PreviewMetrics metrics)
        {
            var e=recent.Last.Value;
            occupied-=e.Weight;
            estimatedBytes-=e.Bytes;
            lookup.Remove(e.Key);
            recent.RemoveLast();
            metrics.ExactEvicted++;
        }

        void Observe((ScreenStroke,int) key,int weight,PreviewMetrics metrics)
        {
            // One viewport may be rendered in several overlapping bands.
            if(lastRequest!=metrics.DetailToken)
            {
                if(lastRequest!=null && demand*2<limit)smallFrames++;
                else smallFrames=0;
                if(smallFrames>=4 && limit>Minimum)
                {
                    limit=Math.Max(Minimum,limit/2);
                    smallFrames=0;
                    metrics.ExactResizes++;
                    while(occupied>limit)DropOldest(metrics);
                }
                demand=0;
                lastRequest=metrics.DetailToken;
            }
            if(!metrics.SeenSections.Add(key))return;
            demand+=weight;
            metrics.ExactDemand=demand;
            int desired=(int)Math.Min(Maximum,((5L*demand+1023)/1024)*256);
            if(desired>limit)
            {
                limit=desired;
                metrics.ExactResizes++;
            }
        }
        sealed class Entry
        {
            internal (ScreenStroke,int) Key;
            internal YarnLayers Owner;
            internal StreamGeometry Geometry;
            internal int Weight;
            internal long Bytes;
        }
        readonly LinkedList<Entry> recent=new LinkedList<Entry>();
        readonly Dictionary<(ScreenStroke,int),LinkedListNode<Entry>> lookup=
            new Dictionary<(ScreenStroke,int),LinkedListNode<Entry>>();
        internal StreamGeometry Get(YarnLayers owner,ScreenStroke stroke,int i,FillRule rule,PreviewMetrics metrics)
        {
            lock(recent)
            {
                var key=(stroke,i);
                int weight=i<0?stroke.PathCount:1;
                Observe(key,weight,metrics);
                if(lookup.TryGetValue(key,out var hit))
                {
                    recent.Remove(hit);
                    recent.AddFirst(hit);
                    metrics.ExactHits++;
                    return hit.Value.Geometry;
                }
                var geometry=stroke.Replay(rule,i);
                metrics.ExactBuilt++;
                // Whole paths for fibre ordinals are charged for every constituent section.
                long cost=stroke.CacheCost(i);
                if(weight>limit || cost>Budget){metrics.ExactBypass++;return geometry;}
                while(occupied+weight>limit || estimatedBytes+cost>Budget)
                {
                    if(estimatedBytes+cost>Budget)metrics.ExactMemoryEvictions++;
                    DropOldest(metrics);
                }
                occupied+=weight;
                estimatedBytes+=cost;
                lookup.Add(key,recent.AddFirst(new Entry {Key=key,Owner=owner,Geometry=geometry,Weight=weight,Bytes=cost}));
                return geometry;
            }
        }
#if ENABLE_DEBUG
        internal string Snapshot()
        {
            lock(recent)
                return $"wpfSectionYarns={recent.Select(e=>e.Owner).Distinct().Count()} wpfSectionCount={occupied} wpfWholePaths={recent.Count(e=>e.Key.Item2<0)} wpfSectionLimit={limit} wpfEstimatedBytes={estimatedBytes} wpfBudgetBytes={Budget}";
        }
#endif
    }

    internal sealed partial class YarnLayers
    {
        internal Dictionary<StreamGeometry,ScreenStroke> Screen;
        // Share immutable screen commands. Full export geometry lives only with the export scene.
        internal YarnLayers ForExportLayer() => Screen==null ? this : (YarnLayers)MemberwiseClone();
        internal bool HasExact => Screen==null || exact!=null;
        volatile Dictionary<StreamGeometry,StreamGeometry> exact;
        internal Rect PathBounds(YarnPart part)
        {
            var key=KeyFor(part);
            return Screen==null ? key.Bounds : Screen[key].Bounds;
        }
        // Export, measurement and detailed previews can request the same strand concurrently.
        internal StreamGeometry Exact(StreamGeometry key)
        {
            if (Screen==null || key==null) return key;
            if (exact==null) lock(Screen)
            {
                if (exact==null)
                {
                    var result=new Dictionary<StreamGeometry,StreamGeometry>();
                    foreach(var p in Screen)
                        if(p.Key!=LegPreview?.Path && p.Key!=BridgePreview?.Path)
                            result.Add(p.Key,p.Value.Replay(p.Key.FillRule));
                    exact=result;
                }
            }
            return exact.TryGetValue(key,out var value)?value:key;
        }
    }

    internal sealed partial class FabricDrawBatch
    {
        internal bool Skia;
        internal readonly ParallelOptions PathOptions=new ParallelOptions {
            MaxDegreeOfParallelism=Math.Max(1,Math.Min(12,Environment.ProcessorCount-1)) };
        internal Dictionary<StreamGeometry,ScreenStroke> NewScreen() =>
            Skia?new Dictionary<StreamGeometry,ScreenStroke>():null;
        internal int PeakWorkers;
        int workers;
        sealed class Lease : IDisposable
        {
            readonly FabricDrawBatch batch;
            internal Lease(FabricDrawBatch b) { batch=b; }
            public void Dispose() { lock(batch) { batch.workers--; Monitor.Pulse(batch); } }
        }
        internal IDisposable EnterPathWorker()
        {
            lock(this)
            {
                while(workers>=PathOptions.MaxDegreeOfParallelism) Monitor.Wait(this);
                PeakWorkers=Math.Max(PeakWorkers,++workers);
            }
            return new Lease(this);
        }
    }
    internal sealed partial class YarnScene
    {
        readonly Dictionary<(bool,int,YarnPart),PreviewBounds> screenIndex =
            new Dictionary<(bool,int,YarnPart),PreviewBounds>();
        // Read immutable path counts on the raster thread, without creating WPF paths.
        readonly DetailSections detailSections=new DetailSections();
#if ENABLE_DEBUG
        internal string ScreenMemory()
        {
            long pathCount=0,commands=0,bytes=0;
            int exactCount=0;
            var seen=new HashSet<YarnLayers>();
            foreach(var group in groups.Values)
            foreach(var strand in group)
            {
                var yarn=strand.yarn;
                if(!seen.Add(yarn))continue;
                if(yarn.HasExact)exactCount++;
                if(yarn.Screen==null)continue;
                foreach(var stroke in yarn.Screen.Values)
                {
                    pathCount+=stroke.PathCount;
                    commands+=stroke.Commands;
                    bytes+=stroke.BufferBytes;
                }
            }
            return $"sceneYarns={seen.Count} skiaPaths={pathCount} skiaStoredCommands={commands} doubleCapacityBytes={bytes} wpfExactYarns={exactCount} {detailSections.Snapshot()}";
        }
#endif
        internal bool ScreenReady => groups.Values.Any(g=>g.Count>0) &&
            groups.Values.All(g=>g.Count==0 || g[0].yarn.Screen!=null);
        internal bool LowScale(double scale) => previewWidth*scale<1.65;

        internal bool NativeDetail(double display,double scale) =>
            (Math.Abs(display-64)<.001 || Math.Abs(display-128)<.001) &&
            previewWidth>0 && scale>0 && previewWidth*scale<3.5 && !QuickPreview;

        internal void DrawDetail(SKCanvas canvas,Rect local,double scale,PreviewMetrics metrics,Func<bool> stop)
        {
            if(RepeatWidth>0)
                canvas.ClipRect(new SKRect((float)-YarnView.RepeatOrigin,(float)local.Top,
                    (float)(RepeatWidth-YarnView.RepeatOrigin),(float)local.Bottom));
            using var detail=new DetailPainter(canvas,stop,metrics);
            PaintRegion(null,scale,local,stop,metrics,detail);
        }

        static double Gain(double px)
        {
            if(px<=30d/293) return 1;
            if(px<=60d/293) return 1+.06*(px*293-30)/30;
            if(px<=108.7/293) return 1.06+.06*(px*293-60)/48.7;
            return 1+.12*Math.Max(0,(1-px)/(1-108.7/293));
        }
        internal double ScreenGain(double scale) =>
            groups.Values.SelectMany(g=>g).Max(p=>Gain(p.surface.Width*scale));

        internal void DrawScreen(SKCanvas canvas,Rect local,double scale,double gain,bool full,
            PreviewMetrics metrics,Func<bool> cancel,ref long indexMs)
        {
            if(RepeatWidth>0) canvas.ClipRect(new SKRect((float)-YarnView.RepeatOrigin,(float)local.Top,
                (float)(RepeatWidth-YarnView.RepeatOrigin),(float)local.Bottom));
            local.Inflate(4*previewWidth+2/scale,4*previewWidth+2/scale);
            var order=faceOrder??(faceOrder=BuildFaceOrder());
            using var scratch=new SKPath();
            using var paint=new SKPaint { IsAntialias=true,Style=SKPaintStyle.Stroke,StrokeJoin=SKStrokeJoin.Round };
            for(int j=0;j<order.Length;j++)
            {
                var key=order[TechnicalBack?order.Length-1-j:j];
                var (front,bar,part)=key;
                var strands=groups[(front,bar)];
                PreviewBounds tree=null;
                if(!full && strands.Count>=32 && !screenIndex.TryGetValue(key,out tree))
                {
                    var clock=Stopwatch.StartNew();
                    tree=PreviewBounds.Build(strands.Count,i=>strands[i].yarn.PathBounds(part),cancel);
                    if(tree==null)return;
                    screenIndex.Add(key,tree);
                    indexMs+=clock.ElapsedMilliseconds;
                }
                foreach(int i in tree?.Visible(local)??Enumerable.Range(0,strands.Count))
                {
                    if(cancel())return;
                    var (y,surface,_)=strands[i];
                    if(surface.Width<=0 || !local.IntersectsWith(y.PathBounds(part)))continue;
                    var path=y.PreviewPath(part,y.KeyFor(part),scale,surface.Width,metrics);
                    var stroke=y.Screen[path];
                    if(stroke.Bounds.IsEmpty)continue;
                    bool flat=front!=TechnicalBack ? part==YarnPart.HeldFloat :
                        part==YarnPart.Underlap && !y.PathBounds(YarnPart.HeldFloat).IsEmpty;
                    var col=((SolidColorBrush)surface.VectorPen.Brush).Color;
                    // Compensate each gauge relative to the common premultiplied output gain.
                    paint.Color=new SKColor(col.R,col.G,col.B,(byte)Math.Round(col.A*Gain(surface.Width*scale)/gain));
                    paint.StrokeWidth=(float)surface.Width;
                    paint.StrokeCap=flat?SKStrokeCap.Butt:SKStrokeCap.Round;
                    var selected=stroke.SelectPath(local,full,scratch,metrics);
                    if(selected==null)continue;
                    canvas.DrawPath(selected,paint);
                    metrics.Observe(y,part,surface.Width,null);
                    metrics.ScreenCommands+=selected.VerbCount;
                    metrics.Primitives++;
                }
            }
        }
    }

    public partial class MainWindow
    {
        private void ChangeSimRenderer(object sender,RoutedEventArgs args)
        {
            if(Simulation_2DButton.IsChecked==true)Draw2D();
        }
        private static readonly Lazy<bool> SkiaAvailable=new Lazy<bool>(()=>
        {
            try { ProbeSkia(); return true; }
#if ENABLE_DEBUG
            catch(Exception ex) { FabricBedField.WriteLog("Sim2D-performance.log","Skia unavailable "+ex); return false; }
#else
            catch(Exception ex) { Serilog.Log.Warning(ex,"Skia unavailable; using WPF"); return false; }
#endif
        });
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void ProbeSkia() { using var p=new SKPath();p.MoveTo(0,0); }
        static unsafe void ApplyScreenGain(SKBitmap map,double gain)
        {
            if(gain<=1)return;
            byte* lut=stackalloc byte[256];
            for(int i=0;i<256;i++)lut[i]=(byte)Math.Min(255,Math.Round(i*gain));
            byte* pixels=(byte*)map.GetPixels();
            int stride=map.RowBytes,bytes=map.Width*4;
            for(int y=0,h=map.Height;y<h;y++)
            {
                byte* row=pixels+y*stride;
                for(int i=0;i<bytes;i++)row[i]=lut[row[i]];
            }
            map.NotifyPixelsChanged();
        }
        // A worker owns this scratch space until BitmapSource.Create has copied every pixel.
        // No pooled array or SKBitmap is stored in the display cache.
        private sealed class PreviewScratch
        {
            const long Limit=96L*1024*1024;
            static readonly object Gate=new object();
            static PreviewScratch spare;
            static int serial;
#if ENABLE_DEBUG
            // Weak probes report managed scene lifetime, without retaining native geometry.
            static WeakReference lastScene;
            static readonly List<WeakReference> retired=new List<WeakReference>();
            static long collectedScenes,untrackedScenes;
            static string SceneStats()
            {
                collectedScenes+=retired.RemoveAll(scene=>!scene.IsAlive);
                return $"previousScenesAlive={retired.Count} scenesCollected={collectedScenes} sceneProbesDropped={untrackedScenes}";
            }
#endif
            byte[] pixels;
            SKBitmap large,small;
            int hits,allocations,surfaceHits,paddedHits,exactSizeFallbacks;
            int bucketWidth,bucketHeight;
            long Bytes => (pixels?.LongLength??0)+(large?.ByteCount??0)+(small?.ByteCount??0);

            internal static PreviewScratch Rent()
            {
                lock(Gate)
                {
                    serial++;
                    var s=spare??new PreviewScratch();
                    spare=null;
                    s.hits=s.allocations=s.surfaceHits=s.paddedHits=s.exactSizeFallbacks=0;
                    s.bucketWidth=s.bucketHeight=0;
                    return s;
                }
            }
            internal byte[] Pixels(int count)
            {
                if(pixels!=null && pixels.Length>=count)hits++;
                else
                {
                    const int quantum=1024*1024;
                    int capacity=count<=Limit?checked((count+quantum-1)/quantum*quantum):count;
                    pixels=new byte[capacity];
                    allocations++;
                }
                return pixels;
            }
            // Bucket in output pixels, so both surfaces always have the same 2:1 ratio.
            // The caller only sees a subset at the exact requested size. Padding never
            // participates in clipping, supersampling, downsampling or WPF copy-out.
            internal void Prepare(int w,int h)
            {
                int bw=checked((w+63)/64*64),bh=checked((h+63)/64*64);
                long output=pixels.LongLength;
                if(large!=null && small!=null && small.Width>=w && small.Height>=h &&
                    large.Width==small.Width*2 && large.Height==small.Height*2 &&
                    Bytes<=Limit && (long)small.Width*small.Height<=2L*bw*bh)
                {
                    bucketWidth=small.Width;
                    bucketHeight=small.Height;
                    return;
                }
                if(output+20L*bw*bh>Limit)
                {
                    bw=w; bh=h;
                    exactSizeFallbacks++;
                }
                bucketWidth=bw;
                bucketHeight=bh;
                if(small!=null && (small.Width!=bw || small.Height!=bh))
                {
                    small.Dispose();small=null;
                    large?.Dispose();large=null;
                }
            }
            internal SKBitmap Surface(int w,int h,bool downsample)
            {
                ref SKBitmap map=ref (downsample ? ref small : ref large);
                int factor=downsample?1:2;
                int bw=bucketWidth*factor,bh=bucketHeight*factor;
                if(map!=null && map.Width==bw && map.Height==bh)
                {
                    hits++;surfaceHits++;
                    if(w!=bw || h!=bh)paddedHits++;
                }
                else
                {
                    map?.Dispose();
                    map=null;
                    map=new SKBitmap(bw,bh,SKColorType.Bgra8888,SKAlphaType.Premul);
                    allocations++;
                }
                var view=new SKBitmap();
                if(map.ExtractSubset(view,new SKRectI(0,0,w,h)))return view;
                view.Dispose();
                throw new InvalidOperationException("Cannot create an exact-size preview surface.");
            }
            void Clear()
            {
                large?.Dispose(); small?.Dispose();
                large=small=null;
                pixels=null;
            }
            internal void Return(SimRasterRequest req)
            {
                long discarded=Bytes>Limit?Bytes:0;
                if(discarded>0)Clear();
                int id;
                lock(Gate)
                {
#if ENABLE_DEBUG
                    discarded+=spare?.Bytes??0;
                    var scene=req.Items?.FirstOrDefault(i=>i.Yarns!=null)?.Yarns;
                    if(scene!=null && !ReferenceEquals(lastScene?.Target,scene))
                    {
                        if(lastScene!=null)retired.Add(lastScene);
                        lastScene=new WeakReference(scene);
                        if(retired.Count>32){retired.RemoveAt(0);untrackedScenes++;}
                    }
#endif
                    spare?.Clear();
                    spare=this;
                    id=++serial;
#if ENABLE_DEBUG
                    req.BufferStats=$"{SceneStats()} bufferDiscardedBytes={discarded} bufferHits={hits} bufferAlloc={allocations} bufferRetainedBytes={Bytes} bufferLimitBytes={Limit} surfaceHits={surfaceHits} paddedHits={paddedHits} surfaceBucket={bucketWidth}x{bucketHeight} bucketFallbacks={exactSizeFallbacks}";
#endif
                }
                Schedule(id,req.Timer!=null);
            }
            // Keep the idle eviction independent of diagnostics in both builds.
            static async void Schedule(int id,bool log)
            {
                try
                {
#if ENABLE_DEBUG
                    await Task.Delay(10000).ConfigureAwait(false);
                    if(!Idle(id,10,log))return;
                    await Task.Delay(20000).ConfigureAwait(false);
#else
                    await Task.Delay(30000).ConfigureAwait(false);
#endif
                    Idle(id,30,log);
                }
                catch(Exception ex) { Debug.WriteLine(ex); }
            }
            static bool Idle(int id,int seconds,bool log)
            {
                long released=0;
                long retained;
                lock(Gate)
                {
                    if(id!=serial || spare==null)return false;
                    if(seconds==30)
                    {
                        released=spare.Bytes;
                        spare.Clear();
                        spare=null;
                    }
                    retained=spare?.Bytes??0;
                }
#if ENABLE_DEBUG
                if(log)
                {
                    string sceneStats;
                    lock(Gate) sceneStats=SceneStats();
                    using var process=Process.GetCurrentProcess();
                    FabricBedField.WriteLog("Sim2D-memory.log",
                        $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} version={SimPreviewVersion} pid={process.Id} rasterIdleSec={seconds} bufferReleasedBytes={released} bufferRetainedBytes={retained} {sceneStats} managedBytes={GC.GetTotalMemory(false)} privateBytes={process.PrivateMemorySize64} workingSetBytes={process.WorkingSet64} gc0={GC.CollectionCount(0)} gc1={GC.CollectionCount(1)} gc2={GC.CollectionCount(2)}");
                }
#endif
                return true;
            }
        }
#if ENABLE_DEBUG
        private static string PreviewMemory(SimRasterRequest req)
        {
            try
            {
                var sw=Stopwatch.StartNew();
                var scene=req.Items.FirstOrDefault(i=>i.Yarns!=null)?.Yarns;
                var geometry=scene?.ScreenMemory();
                using var process=System.Diagnostics.Process.GetCurrentProcess();
                return $"{geometry} {req.BufferStats} managedBeforeBytes={req.ManagedBefore} gc2Before={req.Gen2Before} gc2During={GC.CollectionCount(2)-req.Gen2Before} supersampleBytes={req.SupersampleBytes} resizedBytes={req.ResizedBytes} managedBytes={GC.GetTotalMemory(false)} privateBytes={process.PrivateMemorySize64} workingSetBytes={process.WorkingSet64} gc0={GC.CollectionCount(0)} gc1={GC.CollectionCount(1)} gc2={GC.CollectionCount(2)} memoryLogMs={sw.ElapsedMilliseconds}";
            }
            catch(Exception ex) { return "memoryError="+ex.GetType().Name; }
        }
#endif
        static unsafe BitmapSource RenderDetail(SimRasterRequest req)
        {
            req.Engine="SkiaSharp mode=detail ss=1 gain=1";
            var clock=Stopwatch.StartNew();
            var item=req.Items[0];
            int stride=checked(req.Pw*4);
            var pixels=req.Scratch.Pixels(checked(stride*req.Ph));
            var local=new Rect(req.Target.X-item.X,req.Target.Y-item.Y,req.Pw/req.S,req.Ph/req.S);
            // The pooled output buffer stays pinned only while the CPU canvas owns it.
            fixed(byte* ptr=pixels)
            {
                var info=new SKImageInfo(req.Pw,req.Ph,SKColorType.Bgra8888,SKAlphaType.Premul);
                using var target=SKSurface.Create(info,(IntPtr)ptr,stride)
                    ?? throw new InvalidOperationException("Skia detail surface");
                var canvas=target.Canvas;
                canvas.Clear(SKColors.Transparent);
                canvas.Scale((float)req.S);
                canvas.Translate((float)-local.X,(float)-local.Y);
                req.BitmapCreateMs+=clock.ElapsedMilliseconds;
                clock.Restart();
                item.Yarns.DrawDetail(canvas,local,req.S,req.Metrics,()=>req.Cancelled);
                req.RenderMs+=clock.ElapsedMilliseconds;
            }
            if(req.Cancelled)return null;
            req.SkiaTiles++;
            if(req.Items.Count==1)req.Tiles++;
            clock.Restart();
            var result=BitmapSource.Create(req.Pw,req.Ph,96*req.S,96*req.S,PixelFormats.Pbgra32,null,pixels,stride);
            result.Freeze();
            req.CopyMs+=clock.ElapsedMilliseconds;
            return result;
        }

        static BitmapSource RenderScreen(SimRasterRequest req)
        {
            var it=req.Items[0];
            var scene=it.Yarns;
            double gain=scene.ScreenGain(req.S);
            req.Engine=FormattableString.Invariant($"SkiaSharp ss=2 gain={gain:F4} spatial={!req.IsFull}");
            var timer=Stopwatch.StartNew();
            // Bound temporary supersample storage; keep pixel centers aligned across strips.
            int band=Math.Max(64,Math.Min(req.Pw,4194304/req.Ph));
            int stride=checked(req.Pw*4);
            var pixels=req.Scratch.Pixels(checked(stride*req.Ph));
            const int pad=4;
            for(int x=0;x<req.Pw;x+=band)
            {
                if(req.Cancelled)return null;
                int w=Math.Min(band,req.Pw-x);
                var local=new Rect(req.Target.X-it.X+(x-pad)/req.S,req.Target.Y-it.Y,
                    (w+2*pad)/req.S,req.Ph/req.S);
                req.Scratch.Prepare(w+2*pad,req.Ph);
                using var b=req.Scratch.Surface((w+2*pad)*2,req.Ph*2,false);
                req.SupersampleBytes=Math.Max(req.SupersampleBytes,b.ByteCount);
                using var canvas=new SKCanvas(b);
                canvas.Clear(SKColors.Transparent);
                canvas.Scale((float)(req.S*2));
                canvas.Translate((float)-local.X,(float)-local.Y);
                req.BitmapCreateMs+=timer.ElapsedMilliseconds;
                timer.Restart();
                scene.DrawScreen(canvas,local,req.S,gain,req.IsFull && band>=req.Pw,
                    req.Metrics,()=>req.Cancelled,ref req.IndexMs);
                if(req.Cancelled)return null;
                canvas.Flush();
                req.RenderMs+=timer.ElapsedMilliseconds;
                timer.Restart();
                using var small=req.Scratch.Surface(w+2*pad,req.Ph,true);
                if(!b.ScalePixels(small,new SKSamplingOptions(SKFilterMode.Linear)))
                    throw new InvalidOperationException("Skia preview downsample failed");
                req.ResizedBytes=Math.Max(req.ResizedBytes,small.ByteCount);
                ApplyScreenGain(small,gain);
                req.DownsampleMs+=timer.ElapsedMilliseconds;
                timer.Restart();
                var start=small.GetPixels();
                for(int y=0;y<req.Ph;y++)
                    System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(start,y*small.RowBytes+4*pad),pixels,y*stride+x*4,w*4);
                req.CopyMs+=timer.ElapsedMilliseconds;
                req.SkiaTiles++;
                if(req.Items.Count==1)req.Tiles++;
                timer.Restart();
            }
            var result=BitmapSource.Create(req.Pw,req.Ph,96*req.S,96*req.S,PixelFormats.Pbgra32,null,pixels,stride);
            result.Freeze();
            req.CopyMs+=timer.ElapsedMilliseconds;
            return result;
        }
    }
}
