using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Newtonsoft.Json;

namespace WarpKnittingCAD
{
    // Sample the same ten logical units for rasterization, lookup and post-solve checks.
    internal readonly struct SimScreenScale
    {
        internal readonly double X,Y,Motion;
        internal SimScreenScale(Point origin,Point right,Point down)
        {
            X=Math.Abs(right.X-origin.X)/10;
            Y=Math.Abs(down.Y-origin.Y)/10;
            Motion=(right-origin).Length/10;
        }
        internal double Display => Math.Max(X,Y)>.01 ? Math.Max(X,Y) : 1;
        internal string Diagnostics => FormattableString.Invariant($"scaleX={X:F5} scaleY={Y:F5}");
    }

    // UI-thread LRU. One frozen, final raster per parameter combination.
    // No canvas, measurement, network or scene references can escape through this cache.
    internal sealed class SimParameterHistory
    {
        internal const long Limit = 64L * 1024 * 1024;
        internal sealed class Frame
        {
            internal string Key;
            internal System.Windows.Media.Imaging.BitmapSource Image;
            internal Rect Target, Region;
            internal double Scale, Display;
            internal bool Full;
            internal long Bytes => 4L * Image.PixelWidth * Image.PixelHeight;
            internal string Miss(Rect viewport, double display)
            {
                var need = Rect.Intersect(viewport, Region);
                if (!(need.Width > 0 && need.Height > 0) || !Target.Contains(need)) return "coverage";
                // Different zoom levels can change the material and renderer, even at the same DPI.
                if (Math.Abs(display - Display) > .0001) return "zoom";
                return null;
            }
        }
        private readonly List<Frame> frames = new List<Frame>();
        internal long Bytes => frames.Sum(x => x.Bytes);
        internal int Count => frames.Count;
        internal void Clear() => frames.Clear();
        internal string Store(Frame frame)
        {
            if (frame.Bytes > Limit) return "oversize";
            bool replace = frames.RemoveAll(x => x.Key == frame.Key) != 0;
            string reason = replace ? "replace" : "insert";
            while (frames.Count >= 5 || Bytes + frame.Bytes > Limit)
            {
                reason = frames.Count >= 5 ? "evictCount" : "evictBytes";
                frames.RemoveAt(0);
            }
            frames.Add(frame);
            return reason;
        }
        internal double StoredScale(string key) => frames.FirstOrDefault(x=>x.Key==key)?.Display ?? 0;
        internal Frame Find(string key, Rect viewport, double display, out string reason)
        {
            var frame = frames.FirstOrDefault(x => x.Key == key);
            reason = frame == null ? (Count == 0 ? "empty" : "parameters") : frame.Miss(viewport,display);
            if (reason != null) return null;
            frames.Remove(frame);
            frames.Add(frame);
            return frame;
        }
    }

    public partial class MainWindow
    {
        private readonly SimParameterHistory parameterHistory = new SimParameterHistory();
        private string sceneParameters, sceneSettings;
        private double sceneResponse;
        private SimParameterHistory.Frame restoringFrame;

#if ENABLE_DEBUG
        private EventHandler historyRendering;
#endif
        private long historySwapMs,historySyncStart,historyWaitMs;
        [System.Diagnostics.Conditional("ENABLE_DEBUG")]
        private void HistoryLog(string action,string reason,SimScreenScale scale=default,long elapsed=0,string extra=null)
        {
#if ENABLE_DEBUG
            var cached=parameterHistory.StoredScale(sceneParameters);
            LogSimCache(action,reason,scale.Display,extra:FormattableString.Invariant(
                $"response={sceneResponse:R} {scale.Diagnostics} cachedDisplay={cached:F5} historyEntries={parameterHistory.Count} historyBytes={parameterHistory.Bytes} historyLimit={SimParameterHistory.Limit} historyMs={elapsed} inputWaitMs={historyWaitMs} {extra}"));
#endif
        }

        [System.Diagnostics.Conditional("ENABLE_DEBUG")]
        private void CancelParameterProbe(string reason)
        {
#if ENABLE_DEBUG
            if (historyRendering!=null)
            {
                CompositionTarget.Rendering-=historyRendering;
                historyRendering=null;
            }
            if (restoringFrame!=null) HistoryLog("historyCancelled",reason);
#endif
        }

#if ENABLE_DEBUG
        private void TrackParameterFrame(SimScreenScale scale,System.Diagnostics.Stopwatch elapsed)
        {
            // Rendering is WPF's next composition callback, not a monitor presentation timestamp.
            int version=_simDataVersion;
            var proxy=_simProxy;
            historyRendering=(sender,args)=>
            {
                CompositionTarget.Rendering-=historyRendering;
                historyRendering=null;
                if (version!=_simDataVersion || !ReferenceEquals(proxy,_simProxy)) return;
                long ms=elapsed.ElapsedMilliseconds;
                HistoryLog("historyFrame","rendering",scale,ms,
                    $"swapMs={historySwapMs} swapToFrameMs={ms-historySwapMs} inputToFrameMs={historyWaitMs+ms}");
            };
            CompositionTarget.Rendering+=historyRendering;
        }
#endif

        private void ResetParameterHistory(string reason)
        {
            CancelParameterProbe(reason);
            restoringFrame=null;
            if (reason!="Draw2D."+nameof(PreviewSimParameters)) historyWaitMs=0;
            sceneParameters=sceneSettings=null;
            if (reason == "Draw2D."+nameof(PreviewSimParameters)) return;
            if (parameterHistory.Count>0) HistoryLog("historyClear",reason);
            parameterHistory.Clear();
        }

        private void BeginParameterScene(Point start,Point end,bool selected,bool skia,double margin,
                                         System.Diagnostics.Stopwatch elapsed)
        {
            var settings=SimParams.Current;
            sceneResponse=settings.Response;
            sceneSettings=JsonConvert.SerializeObject(settings);
            if (_simQuickPreview) return;
            sceneParameters=JsonConvert.SerializeObject(new {
                sceneSettings, start.X, start.Y, endX=end.X, endY=end.Y, selected, margin,
                totalBmpWidth,totalBmpHeight,designRowCourse,skia,ClsSimulation2D.SimTensionEnabled,
                rt=RTEffectToggle.IsChecked,RTbyColorFlag
            });
            bool visible=TrySimViewport(out _,out var scale);
            if (!visible || parameterHistory.Count==0)
            { HistoryLog("historyMiss",parameterHistory.Count==0?"empty":"viewport",scale,elapsed.ElapsedMilliseconds);return; }
            restoringFrame=parameterHistory.Find(sceneParameters,_simLogViewport,scale.Display,out string reason);
            if (restoringFrame==null) { HistoryLog("historyMiss",reason,scale,elapsed.ElapsedMilliseconds);return; }
            SwapInSimBitmap(restoringFrame.Image,restoringFrame.Target,restoringFrame.Scale);
            SimBurnOverlay.Visibility=Visibility.Collapsed;
#if ENABLE_DEBUG
            historySwapMs=elapsed.ElapsedMilliseconds;
            TrackParameterFrame(scale,elapsed);
            HistoryLog("historyHit","preview",scale,historySwapMs,$"swapMs={historySwapMs}");
#endif
        }

        private void StoreParameterFrame(SimRasterRequest req,System.Windows.Media.Imaging.BitmapSource image)
        {
            if (_simQuickPreview || sceneParameters==null || !HasSolvedRange || !image.IsFrozen ||
                req.Engine.Contains("fallback") || req.Version!=_simDataVersion) return;
            var reason=parameterHistory.Store(new SimParameterHistory.Frame {
                Key=sceneParameters,Image=image,Target=req.Target,Region=_simBatchRegionRect,
                Scale=req.S,Display=req.Metrics.DisplayScale,Full=req.IsFull
            });
            HistoryLog("historyStore",reason,req.ScreenScale);
        }

        private bool FinishParameterRestore(List<Canvas> source,long elapsed,string timing)
        {
            var frame=restoringFrame;
            restoringFrame=null;
            if (frame==null) return false;
            bool visible=TrySimViewport(out _,out var scale);
            string miss=!HasSolvedRange || frame.Region!=_simBatchRegionRect ? "regionChanged" :
                !visible ? "viewport" : !ReferenceEquals(_simProxy?.Source,frame.Image) ? "proxyChanged" :
                frame.Miss(_simLogViewport,scale.Display);
#if ENABLE_DEBUG
            string diagnostics=$"swapMs={historySwapMs} syncMs={elapsed-historySyncStart} afterSwapMs={elapsed-historySwapMs} {timing}";
#else
            const string diagnostics=null;
#endif
            if (miss!=null)
            {
                HistoryLog("historyRefresh",miss,scale,elapsed,diagnostics);
                return false;
            }
            // Only publish newly solved vectors. Export and measurements never read a historical scene.
            _simVectorCache=source;
            _simCacheVersion=_simDataVersion;
            if (frame.Full)
            {
                ReserveSimBitmap(frame.Image,true);
                _simFullRtb=frame.Image;
                _simFullScale=frame.Scale;
                _simFullTarget=frame.Target;
                _simFullVersion=_simDataVersion;
            }
            else RememberSimDetail(frame.Image,frame.Target,frame.Scale);
            HideSimBurnProgress();
            HistoryLog("historyReady","geometrySynced",scale,elapsed,diagnostics);
            return true;
        }

        private bool ParameterExportPending => _simQuickPreview || _simDrawInFlight ||
            (sceneSettings!=null && sceneSettings!=JsonConvert.SerializeObject(SimParams.Current));
        private void OpenSimParameters(object sender, RoutedEventArgs e)
        {
            if (!IsSimulationActive) return;
            if (SimParamsLayout.IsHidden) SimParamsLayout.Show();
            SimParamsLayout.IsSelected = true;
        }

        private void HideSimParameters()
        {
            SimParams.EndMeasurement();
            SimParams.StopPreview();
            if (!SimParamsLayout.IsHidden) SimParamsLayout.Hide();
        }

        internal bool PreviewSimParameters(bool quickPreview,long waitMs)
        {
            if (!IsSimulationActive) return true;
            // Let intermediate frames reach the canvas. On release, overlap
            // the full solve with the obsolete preview raster (version guarded).
            if (_simDrawInFlight || (_simRasterBusy && (quickPreview || !_simQuickPreview))) return false;
            historyWaitMs=waitMs;
            Draw2DCore(quickPreview);
            return true;
        }
    }

    public partial class SimParameterPanel : UserControl
    {
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly System.Diagnostics.Stopwatch previewDelay=new System.Diagnostics.Stopwatch();
        private readonly Dictionary<string, (string material, double tension, Color color)> defaults =
            new Dictionary<string, (string, double, Color)>();
        private readonly Slider tension, width, response, resistance, retraction, lengthConstraint, edgeBalance, interlock;
        private MainWindow owner;
        private SimSettings settings = new SimSettings();
        private SimSettings applied = new SimSettings();
        private readonly SimSettings original = new SimSettings();

        private void Capture()
        {
            applied = settings.Copy();
            pendingApply = false;
        }
        private bool updating, loaded, dirty, pendingApply;
        private bool dragging, dragChanged, tensionDrag;
        private SimDrawInputs dragInputs;
        private (Point start, Point end, int width, int height, int courses) dragRegion;

        // A single uninterrupted slider gesture owns the snapshot. Even a
        // same-sized selection at another origin needs different column phases.
        internal SimDrawInputs InputsForDraw(bool quick, Point start, Point end, int width, int height, int courses)
        {
            if (!quick || !dragging)
            {
                dragInputs = null;
                return new SimDrawInputs();
            }
            var region = (start, end, width, height, courses);
            if (dragInputs == null || !dragRegion.Equals(region))
            {
                dragRegion = region;
                dragInputs = new SimDrawInputs { CacheNetwork = tensionDrag };
            }
            return dragInputs;
        }
        private string Key => Bars.SelectedItem as string;
        private string FileName => string.IsNullOrWhiteSpace(owner.saveFilePath) ? null : owner.saveFilePath + ".sim2d.json";
        private string Local(string key) => (string)FindResource("Sim2D" + key);
        private string statusKey, statusDetail;

        private void SetStatus(string key, string detail = null)
        {
            statusKey = key;
            statusDetail = detail;
            Status.Text = string.IsNullOrEmpty(key) ? "" : string.Format(Local(key), detail ?? "");
        }

        private void RefreshMaterial()
        {
            Material.Text = Key != null && defaults.TryGetValue(Key, out var d)
                ? string.Format(Local("Material"), string.IsNullOrEmpty(d.material) ? "—" : d.material, d.tension)
                : "";
        }

        internal void RefreshLanguage()
        {
            RefreshMaterial();
            SetStatus(statusKey, statusDetail);
            RefreshMeasurementText();
        }

        public SimParameterPanel()
        {
            InitializeComponent();
            try
            {
                if (File.Exists(FormatFile))
                {
                    string saved = File.ReadAllText(FormatFile).Trim();
                    var match = ExportFormat.Items.Cast<ComboBoxItem>().FirstOrDefault(x => (string)x.Tag == saved);
                    if (match != null) ExportFormat.SelectedItem = match;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            UpdateFormatOptions();
            ExportFormat.SelectionChanged += (s,e) =>
            {
                UpdateFormatOptions();
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FormatFile));
                    File.WriteAllText(FormatFile, (string)((ComboBoxItem)ExportFormat.SelectedItem).Tag);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            };
            Apply.IsEnabled = Live.IsChecked != true;
            RefreshMeasurementText();
            Side.SelectedIndex = 0;
            tension = Add(BarSliders, "Sim2DTension", 0, 1, v => Bar().Tension = v);
            width = Add(BarSliders, "Sim2DWidth", .5, 2, v => Bar().Width = v);
            response = Add(FabricSliders, "Sim2DResponse", 0, 3, v => settings.Response = v);
            response.SetResourceReference(ToolTipProperty, "Sim2DResponseTip");
            resistance = Add(FabricSliders, "Sim2DResistance", .25, 2, v => settings.Resistance = v);
            lengthConstraint = Add(FabricSliders, "Sim2DLengthConstraint", 0, 1, v => settings.LengthConstraint = v);
            lengthConstraint.SetResourceReference(ToolTipProperty, "Sim2DLengthConstraintTip");
            interlock = Add(FabricSliders, "Sim2DInterlock", 0, 1, v => settings.InterlockTightness = v);
            interlock.SetResourceReference(ToolTipProperty, "Sim2DInterlockTip");
            edgeBalance = Add(FabricSliders, "Sim2DEdgeBalance", 0, 1, v => settings.EdgeBalance = v);
            edgeBalance.SetResourceReference(ToolTipProperty, "Sim2DEdgeBalanceTip");
            retraction = Add(FabricSliders, "Sim2DRetraction", 0, 1, v => settings.Retraction = v);
            timer.Tick += (s, e) =>
            {
                if (owner.PreviewSimParameters(dragChanged,previewDelay.ElapsedMilliseconds)) timer.Stop();
                else timer.Interval = TimeSpan.FromMilliseconds(40);
            };
        }

        private Slider Add(Panel host, string label, double min, double max, Action<double> set)
        {
            var line = new DockPanel { Margin = new Thickness(0, 9, 0, 3) };
            var input = new TextBox { Width = 54, Height = 23, VerticalContentAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center };
            DockPanel.SetDock(input, Dock.Right);
            line.Children.Add(input);
            var caption = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            caption.SetResourceReference(TextBlock.TextProperty, label);
            line.Children.Add(caption);
            host.Children.Add(line);
            var slide = new Slider { Minimum = min, Maximum = max, TickFrequency = .01, SmallChange = .01,
                LargeChange = .1, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true };
            host.Children.Add(slide);
            void Sync() => input.Text = slide.Value.ToString("0.00");
            void Commit()
            {
                if (double.TryParse(input.Text, out var value) && value >= min && value <= max)
                    slide.Value = Math.Round(value, 2);
                Sync();
            }
            input.LostKeyboardFocus += (s, e) => Commit();
            input.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter || e.Key == System.Windows.Input.Key.Escape)
                {
                    e.Handled = true;
                    if (e.Key == System.Windows.Input.Key.Enter) Commit(); else Sync();
                    slide.Focus();
                }
            };
            input.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding("IsEnabled") { Source = slide });
            slide.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((s, e) =>
            {
                dragging = true;
                tensionDrag = slide == tension;
                dragInputs = null;
            }), true);
            slide.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) =>
            {
                FinishDrag();
            }), true);
            slide.ValueChanged += (s, e) =>
            {
                Sync();
                if (updating || owner == null || (host == BarSliders && Key == null)) return;
                set(Math.Round(slide.Value, 2));
                if (dragging && Live.IsChecked == true) dragChanged = true;
                Changed(slide == tension);
            };
            Sync();
            return slide;
        }

        internal void Start(MainWindow window)
        {
            owner = window;
            if (!loaded)
            {
                loaded = true;
                if (FileName != null && File.Exists(FileName))
                {
                    try
                    {
                        var saved = JsonConvert.DeserializeObject<SimSettings>(File.ReadAllText(FileName));
                        saved.Validate();
                        settings = saved;
                        Capture();
                        SetStatus("Loaded");
                    }
                    catch (Exception ex) { SetStatus("LoadError", ex.Message); }
                }
            }
            defaults.Clear();
            RefreshExportBaseOption();   //面板挂上宿主后，按底图显示态初始化导出背景默认档
        }

        internal SimSettings Current => Compare.IsChecked == true ? original : applied;

        internal SimBar Resolve(string name, string material, double value, Color color)
        {
            defaults[name] = (material, value, color);
            return Current.Bars.TryGetValue(name, out var item) ? item : new SimBar();
        }

        internal void Finish()
        {
            var keys = defaults.Keys.OrderBy(FirstBarNumber)          //按梳栉首数字排：GB1,GB2,JB3.x,JB4.x,GB5…（机台物理排列）
                .ThenBy(k => k, StringComparer.Ordinal)               //同数字的槽位后缀按字序（JB3.1<JB3.2），无数字的沉底后按字序
                .ToArray();
            var previous = Key;
            if (!keys.SequenceEqual(Bars.Items.Cast<string>()))
            {
                updating = true;
                Bars.ItemsSource = keys;
                Bars.SelectedItem = keys.Contains(previous) ? previous : keys.FirstOrDefault();
                updating = false;
            }
            RefreshValues();
        }

        private SimBar Bar()
        {
            if (!settings.Bars.TryGetValue(Key, out var item)) settings.Bars[Key] = item = new SimBar();
            return item;
        }

        //提取梳栉名里第一段数字作排序键（GB1→1、JB3.1→3）；没有数字的给 int.MaxValue 沉底。
        private static int FirstBarNumber(string name)
        {
            int i = 0;
            while (i < name.Length && !char.IsDigit(name[i])) i++;
            int j = i;
            while (j < name.Length && char.IsDigit(name[j])) j++;
            return j > i && int.TryParse(name.Substring(i, j - i), out int n) ? n : int.MaxValue;
        }

        private void RefreshValues()
        {
            updating = true;
            try
            {
                RepeatWidth.IsChecked = settings.HorizontalRepeat;
                Structure.IsChecked = settings.StructurePreview;
                Side.SelectedIndex = settings.TechnicalBack ? 1 : 0;
                response.Value = settings.Response;
                resistance.Value = settings.Resistance;
                lengthConstraint.Value = settings.LengthConstraint;
                edgeBalance.Value = settings.EdgeBalance;
                interlock.Value = settings.InterlockTightness;
                EnableStructureControls();
                retraction.Value = settings.Retraction;
                YarnGroup.IsEnabled = Key != null && defaults.ContainsKey(Key);
                if (!YarnGroup.IsEnabled) return;
                var d = defaults[Key];
                if (!settings.Bars.TryGetValue(Key, out var bar)) bar = new SimBar();
                RefreshMaterial();
                tension.Value = bar.Tension ?? d.tension;
                width.Value = bar.Width;
                ShowBar.IsChecked = bar.Visible;
                Force.IsChecked = bar.Force;
                var color = bar.Tint == null ? d.color : (Color)ColorConverter.ConvertFromString(bar.Tint);
                Tint.SelectedColor = Color.FromRgb(color.R, color.G, color.B);
            }
            finally { updating = false; }
        }

        private void Changed(bool tensionOnly = false)
        {
            if (!tensionOnly) dragInputs = null;
            dirty = pendingApply = true;
            SetStatus(Live.IsChecked == true ? "UnsavedPreview" : "ApplyHint");
            if (Live.IsChecked == true) { Capture(); Schedule(); }
        }

        // Coalesce slider events without starving long drags. While a draw is
        // running the timer waits, then renders only the most recent settings.
        private void Schedule()
        {
            previewDelay.Restart();
            if (timer.IsEnabled && (!dragChanged || timer.Interval.TotalMilliseconds <= 40)) return;
            timer.Interval = TimeSpan.FromMilliseconds(dragChanged ? 25 : 120);
            timer.Start();
        }
        private void FinishDrag()
        {
            dragging = false;
            dragInputs = null;
            if (!dragChanged) return;
            // Even if the last value was already rendered, it was approximate.
            // Keep retrying behind an in-flight preview until a full draw starts.
            dragChanged = false;
            previewDelay.Restart();
            timer.Interval = TimeSpan.FromMilliseconds(1);
            timer.Start();
        }

        internal void StopPreview()
        {
            dragging = dragChanged = false;
            dragInputs = null;
            timer.Stop();
            Compare.IsChecked = false;
            Editor.IsEnabled = true;
        }
        internal void ClearProject()
        {
            StopPreview();
            EndMeasurement();
            loaded = dirty = pendingApply = false;
            applied = new SimSettings();
            settings = new SimSettings();
            defaults.Clear();
            SetStatus("");
        }
        private void EnableStructureControls() =>
            lengthConstraint.IsEnabled = edgeBalance.IsEnabled = interlock.IsEnabled = settings.StructurePreview;

        private void RepeatWidthClick(object sender, RoutedEventArgs e)
        {
            settings.HorizontalRepeat = RepeatWidth.IsChecked == true;
            Changed();
        }

        private void StructureClick(object sender, RoutedEventArgs e)
        {
            settings.StructurePreview = Structure.IsChecked == true;
            EnableStructureControls();
            Changed();
        }

        private void SideChanged(object sender, SelectionChangedEventArgs e)
        {
            if (updating || owner == null || Side.SelectedIndex < 0) return;
            settings.TechnicalBack = Side.SelectedIndex == 1;
            Changed();
        }

        private void SelectBar(object sender, SelectionChangedEventArgs e) { if (!updating) RefreshValues(); }
        private void BarClick(object sender, RoutedEventArgs e)
        {
            Bar().Visible = ShowBar.IsChecked == true;
            Bar().Force = Force.IsChecked == true;
            Changed();
        }
        private void TintChanged(object sender, RoutedPropertyChangedEventArgs<Color?> e)
        {
            if (updating || Key == null || owner == null) return;
            var rgb = e.NewValue.GetValueOrDefault();
            Bar().Tint = e.NewValue.HasValue ? $"#{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}" : null;
            Changed();
        }
        private void ResetBarClick(object sender, RoutedEventArgs e)
        {
            settings.Bars.Remove(Key);
            RefreshValues();
            Changed();
        }
        private void ResetClick(object sender, RoutedEventArgs e)
        {
            StopPreview();
            settings = new SimSettings();
            RefreshValues();
            Changed();
        }
        private void LiveClick(object sender, RoutedEventArgs e)
        {
            Apply.IsEnabled = Live.IsChecked != true;
            if (Live.IsChecked != true) FinishDrag();
            if (Live.IsChecked == true) { Capture(); Schedule(); }
        }
        private void CompareClick(object sender, RoutedEventArgs e)
        {
            Editor.IsEnabled = Compare.IsChecked != true;
            SetStatus(Editor.IsEnabled ? (dirty ? "Unsaved" : "") : "ShowingOriginal");
            Schedule();
        }
        private void ApplyClick(object sender, RoutedEventArgs e)
        {
            StopPreview();
            Capture();
            Schedule();
            SetStatus(dirty ? "Applied" : "");
        }
        private void SaveClick(object sender, RoutedEventArgs e)
        {
            if (FileName == null) { SetStatus("SaveFirst"); return; }
            try
            {
                File.WriteAllText(FileName, JsonConvert.SerializeObject(settings, Formatting.Indented));
                dirty = false;
                if (pendingApply || Compare.IsChecked == true) ApplyClick(sender, e);
                SetStatus("Saved", Path.GetFileName(FileName));
            }
            catch (Exception ex) { SetStatus("SaveError", ex.Message); }
        }

        // 从任意 json 导入方案：浏览选文件套用，顺带解决工程改名/挪位后自动恢复失效的问题
        // （自动恢复的文件名绑工程绝对路径，这里不受限）。
        private void ImportClick(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = Local("Import"),
                Filter = "JSON (*.json)|*.json|所有文件 (*.*)|*.*",   //同 PreviewWindow 先例：Filter 串直接写中文，语言表无现成键
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var imported = JsonConvert.DeserializeObject<SimSettings>(File.ReadAllText(dlg.FileName));
                imported.Validate();
                settings = imported;
                RefreshValues();
                Changed();   //与 ResetClick 同链：实时预览开着立即重绘，关着则等「应用」
                SetStatus("Imported", Path.GetFileName(dlg.FileName));
            }
            catch (Exception ex) { SetStatus("LoadError", ex.Message); }   //坏文件回退提示复用加载失败文案
        }

        // ===== 导出仿真图（格式/DPI/背景在面板内选，直接走保存对话框；独立选项窗已废弃）=====
        private Color exportCustomColor = Colors.White;
        private static string FormatFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZKCAD", "SimExportFormat.txt");

        private void UpdateFormatOptions()
        {
            var ext = (ExportFormat.SelectedItem as ComboBoxItem)?.Tag as string;
            ExportDpi.IsEnabled = ext != ".svg" && ext != ".pdf";
            bool alpha = ext != ".jpg" && ext != ".bmp";
            ((ComboBoxItem)ExportBg.Items[4]).IsEnabled = alpha;
            if (!alpha && ExportBg.SelectedIndex == 4) ExportBg.SelectedIndex = 0;
        }

        internal void RefreshExportBaseOption()
        {
            if (ExportBg == null) return;
            bool shown = owner?.BaseMapToggle?.IsChecked == true && owner.BaseImage?.Source != null;
            ((ComboBoxItem)ExportBg.Items[1]).IsEnabled = shown;
            if (!shown && ExportBg.SelectedIndex == 1) ExportBg.SelectedIndex = 0;
        }

        private void ExportBgChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ExportBgSwatch != null)
                ExportBgSwatch.Visibility = ExportBg.SelectedIndex == 5 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ExportSwatchClick(object sender, MouseButtonEventArgs e)
        {
            // 取色先例见 MaterialPage：WinForms ColorDialog
            using (System.Windows.Forms.ColorDialog colorDialog = new System.Windows.Forms.ColorDialog())
            {
                colorDialog.Color = System.Drawing.Color.FromArgb(exportCustomColor.R, exportCustomColor.G, exportCustomColor.B);
                if (colorDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    exportCustomColor = Color.FromRgb(colorDialog.Color.R, colorDialog.Color.G, colorDialog.Color.B);
                    ExportBgSwatch.Background = new SolidColorBrush(exportCustomColor);
                }
            }
        }

        private void ExportClick(object sender, RoutedEventArgs e)
        {
            if (owner == null) return;
            RefreshExportBaseOption();   // 面板打开期间底图可能被导入/切走，导出瞬间再复核一次
            int bg = ExportBg.SelectedIndex;
            var preview = (owner.MainContent.Background as SolidColorBrush)?.Color ?? Colors.Black;
            bool useBaseMap = bg == 1 || (bg == 0 && ((ComboBoxItem)ExportBg.Items[1]).IsEnabled);
            Color? bgColor = bg switch
            {
                2 => Colors.White,
                3 => Colors.Black,
                4 => (Color?)null,
                5 => exportCustomColor,
                _ => preview
            };
            double widthFactor = int.Parse((string)((ComboBoxItem)ExportWidth.SelectedItem).Tag) / 100d;
            string ext = (string)((ComboBoxItem)ExportFormat.SelectedItem).Tag;
            int dpi = int.Parse(((ComboBoxItem)ExportDpi.SelectedItem).Content.ToString());
            owner.ExportSimulationImage(ext, dpi, useBaseMap, bgColor, widthFactor);
        }
    }
}
