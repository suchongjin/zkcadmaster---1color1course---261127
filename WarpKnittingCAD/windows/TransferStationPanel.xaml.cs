using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// 中转站槽位条（v1：静态缩略图展示）。
    /// 数据全部来自 <see cref="TransferStationStore"/>，不读任何 MainWindow 状态，保持旁路解耦。
    /// 拖拽入站（副本预览图）、Ctrl+C/Ctrl+V/Delete、右键编辑等交互已由 MainWindow 接上；面板只认槽位与自身存储。
    /// </summary>
    public partial class TransferStationPanel : UserControl
    {
        /// <summary>缩略图解码宽度上限，避免整幅大图常驻内存。</summary>
        private const int ThumbDecodeWidth = 64;

        /// <summary>悬停放大预览的解码宽度（磁盘 {Id}.png 为整块全尺寸，取此值可还原真实细节）。</summary>
        private const int ThumbBigWidth = 320;

        /// <summary>拖拽出站时 DataObject 使用的自定义格式名；MainWindow 侧 drop 引用同名常量。</summary>
        public const string DragFormat = "WarpKnittingCAD.TransferStationItem";

        /// <summary>请求把某槽位复制为“主画布待贴”态（携带条目 Id）；由 MainWindow 订阅记录待贴 id，Ctrl+V 时在主画布种子浮动粘贴态。面板不引用 MainWindow。</summary>
        public event Action<string> CopyRequested;

        /// <summary>请求清空中转站全部条目；由 MainWindow 订阅，走与右键菜单同一套“输词确认 + 落库”逻辑。
        /// 面板只发意图、不碰确认框，避免把同一套危险操作校验复制成两份。</summary>
        public event Action ClearAllRequested;

        /// <summary>请求把剪贴板里的位图入库到某一格（横条上按 Ctrl+V，携带当前选中格的显示序号）。
        /// 面板只报“落到哪一格”：取剪贴板与编码全在 MainWindow 那侧（入站编码口径全仓唯一，面板不碰 StepData/ImageProcessing），
        /// 也与 CopyRequested/ClearAllRequested 一样保持面板不引用 MainWindow 的旁路解耦。</summary>
        public event Action<StationSlotHit> PasteRequested;

        /// <summary>槽位出站拖拽结束且未被任何落点接受（Effects=None：落 A-F 被防呆闸拒、或松手在空白处）时，
        /// 在 DoDragDrop 返回之后触发——OLE 模态循环期间绝不能弹框，只能等循环退出后由主窗口决定是否补一句提示。
        /// 面板只报“这趟拖拽没落上”，拒绝原因与文案归主窗口（沙盒/无工程判据都在那边），保持不引用 MainWindow 的旁路解耦。</summary>
        public event Action SlotDragRejectedOnEnd;

        /// <summary>当前选中槽位的条目 Id（未选中、或选中的是空槽→空串）。供主窗口右键“转入 A-F（选中槽位）”在
        /// 鼠标没压在任一格上时（例如键盘 Menu 键唤起菜单）退到选中项取目标。面板依旧不引用 MainWindow。</summary>
        public string SelectedSlotId => (SlotItems.SelectedItem as TransferStationItem)?.Id ?? "";

        private TransferStationItem _dragItem;    // 按下命中的槽位条目
        private int _dropHighlightIndex = -1;     // 入站拖拽当前高亮的槽位显示序号（0 基），-1=无高亮；用于跳过同槽重复设值
        private int _downTick;                    // 按下时刻（Environment.TickCount），起拖需时+语义双门以避手抖误拖
        // 时门：短按不起拖，过滤快速点击期间的抖动。语义门（见 PreviewMouseMove）：鼠标必须越出槽位条矩形才起拖。
        // 二者合起来把"点击选中"与"拖拽进沙盒"两种意图彻底互斥；系统默认 MinimumHorizontalDragDistance≈4px 对快点击过敏感，不可用。
        private const int DragMinHoldMs = 120;

        public TransferStationPanel()
        {
            InitializeComponent();
            // v1 自给自足：面板装载时自行从存储层拉一次数据，暂不依赖 MainWindow 主动调用。
            // 装载时先跑一次性旧命名迁移（进程内幂等），再刷新，确保首屏即显示新格式「中转站-槽位-大小」。
            Loaded += (s, e) => { TransferStationStore.MigrateLegacyNames(); Refresh(); };
            // 出站拖拽：按下命中槽位、移动越过阈值后以自定义格式携带条目 Id 起拖（OLE 模态循环在面板侧发起，不与画布鼠标抢事件）。
            SlotItems.PreviewMouseLeftButtonDown += SlotItems_PreviewMouseLeftButtonDown;
            SlotItems.PreviewMouseMove += SlotItems_PreviewMouseMove;
        }

        /// <summary>
        /// 从存储层重新拉取条目并刷新显示。为每条按 Id 挂上磁盘上的 PNG 缩略图。
        /// 由 MainWindow 在合适时机（装载后、入站/删除/写回后）调用。
        /// </summary>
        public void Refresh()
        {
            // 多开可见性：先把本进程缓存刷成磁盘最新，才能看到其它 ZKCAD 实例刚存/删的条目（否则停在启动那一刻的快照）。
            TransferStationStore.ReloadFromDisk();
            List<TransferStationItem> items;
            try
            {
                items = TransferStationStore.Load();
            }
            catch
            {
                items = new List<TransferStationItem>();
            }

            foreach (var it in items)
                it.Thumb = LoadThumb(it.Id);

            // 【格号 = Order，不再假设“列表下标==格号”】存储层的 Order 现在允许有空洞（拖到第 N 格落位、删除留洞都会产空洞），
            // 所以先把可见格数抬到“至少能容下最右已占用格”，再把每条放进它自己 Order 那一格，
            // 没条目的格补 Id 置空的占位对象（与旧的末尾补空槽同一类型，处理器均对 Id 空早退，故空槽不可拖/不可删/不可写回）。
            int cap = TransferStationStore.Capacity;
            for (int n = 0; n < items.Count; n++)
                if (items[n].Order + 1 > cap) cap = items[n].Order + 1;
            //cap 不另外设下限：沿用旧口径，未设定过容量的空站就是 0 格（不凭空多出一个空槽）

            var slots = new List<TransferStationItem>(cap);
            //取选中态要趁 ItemsSource 还没被换掉：这里记的是显示格号（0 基），与下面补完空槽后的下标同口径。
            int keepSelected = SlotItems.SelectedIndex;
            for (int n = 0; n < cap; n++) slots.Add(null);
            for (int n = 0; n < items.Count; n++)
            {
                int idx = items[n].Order;
                //索引越界或撞格（只可能来自被手工改坏的 index.json）：退到第一个空格，绝不丢条目
                if (idx < 0 || idx >= cap || slots[idx] != null) idx = slots.FindIndex(s => s == null);
                if (idx < 0) continue;
                slots[idx] = items[n];
            }
            for (int n = 0; n < cap; n++)
                if (slots[n] == null) slots[n] = new WarpKnittingCAD.Model.Models.TransferStationItem { Id = "", DisplayName = "" };

            SlotItems.ItemsSource = slots;
            // 重刷后回到原来那一格：入站/粘贴都会调 Refresh，而换 ItemsSource 会把选中态刷没——不补回来就等于
            // “选中第 N 格 → Ctrl+V”一次之后选中丢失，连续往多格入库得每格重拣一次。
            if (keepSelected >= 0 && keepSelected < slots.Count) SlotItems.SelectedIndex = keepSelected;
            // 已达硬上限时置灰“＋”（不可再扩容）。
            AddSlotButton.IsEnabled = TransferStationStore.Capacity < TransferStationStore.MaxCapacity;
            // 无真实条目时置灰垃圾桶：清空对空站是静默早退（与右键菜单同口径），按钮若仍可点会让用户以为“点了没反应”。
            ClearAllButton.IsEnabled = TransferStationStore.Count > 0;
        }

        /// <summary>末尾"+"：可见槽位上限 +1（露出一个空槽）；达上限则提示。</summary>
        private void AddSlotButton_Click(object sender, RoutedEventArgs e)
        {
            if (!TransferStationStore.IncrementCapacity())
            {
                MessageBox.Show($"已达槽位上限（最多 {TransferStationStore.MaxCapacity}）。", "中转站");
                return;
            }
            Refresh();
        }

        /// <summary>⟳ 手动刷新：仅仍旧 Refresh 链路（ReloadFromDisk 仍进磁盘 index.json → 逐张 LoadThumb 仍盘 PNG）。
        /// 多开 ZKCAD 场景下用来“不关本进程”拉入其它实例刚写的条目/替换的图。不写盘、不改数据，与启动时 Loaded 回调同一入口。
        /// Refresh() 内部已处理异常（Load 那层 try/catch），这里不另外包。</summary>
        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            Refresh();
        }

        /// <summary>末尾垃圾桶图标：等价于右键菜单的“清空中转站”，仅外抛请求，确认与清空由 MainWindow 唯一实现。</summary>
        private void ClearAllButton_Click(object sender, RoutedEventArgs e)
        {
            ClearAllRequested?.Invoke();
        }

        /// <summary>滚轮横滚的一格滚动量（像素）。取定值而不按“一个条目宽”算：条目宽虽固定但含容器边距，
        /// 依赖它会让每次滚动量随容器生成时机浮动；定值好调，且与 ScrollViewer 的偏移口径直接对齐。</summary>
        private const double WheelScrollPixelsPerNotch = 120;

        /// <summary>滚轮在槽位区上滚动 = 横向浏览（不出现滚动条；“可滚”能力由 XAML 的 ScrollViewer.HorizontalScrollBarVisibility="Hidden" 提供）。
        /// 【为何自己接滚轮而不靠框架默认】WPF 默认只在“竖向不可滚且横向可滚”时才把滚轮转成横滚，那条路由属框架内部行为、
        /// 本仓又套了自定义主题，模板一变就可能失效且坏得很安静（滚轮没反应也不报错）；显式接手后行为与主题/模板无关。
        /// 两处早退都不吞事件（不改 Handled）：未溢出、或已滚到头时把滚轮原样交还上层，避免“滚轮在这条横条上卡死”。
        /// 滚动不动选中态、不动数据、不触发任何写盘，纯视图行为。</summary>
        private void SlotItems_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var sv = FindSlotScrollViewer();
            if (sv == null || sv.ScrollableWidth <= 0) return;

            double off = sv.HorizontalOffset + (e.Delta < 0 ? 1 : -1) * WheelScrollPixelsPerNotch;
            off = Math.Max(0, Math.Min(sv.ScrollableWidth, off));
            if (off == sv.HorizontalOffset) return;

            sv.ScrollToHorizontalOffset(off);
            e.Handled = true;
        }

        /// <summary>取 ListBox 模板内部的 ScrollViewer（横向偏移的唯一权威持有者）。每次现查、不缓存：
        /// 缓存会在模板重建后指到已废弃的实例，而滚轮事件频次极低、这棵小树的遍历成本可忽略。</summary>
        private ScrollViewer FindSlotScrollViewer()
        {
            if (SlotItems == null) return null;
            var queue = new Queue<DependencyObject>();
            queue.Enqueue(SlotItems);
            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                int n = VisualTreeHelper.GetChildrenCount(node);
                for (int i = 0; i < n; i++)
                {
                    var child = VisualTreeHelper.GetChild(node, i);
                    if (child is ScrollViewer sv) return sv;
                    queue.Enqueue(child);
                }
            }
            return null;
        }

        /// <summary>选中槽位后的键盘操作：Delete 批量删除当前所有选中的真实条目（Shift/Ctrl 多选）；Ctrl+C 复制选中条为主画布待贴；
        /// Ctrl+V 把剪贴板位图入库到当前选中格（只外抛落点，取图与编码在 MainWindow）。</summary>
        private void SlotItems_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Delete)
            {
                // 批量删除：遍历 SelectedItems，只取 Id 非空的真实条目（空槽占位 Id 为空自动跳过）。
                var targets = new List<TransferStationItem>();
                foreach (var obj in SlotItems.SelectedItems)
                {
                    if (obj is TransferStationItem sit && !string.IsNullOrEmpty(sit.Id) && !targets.Contains(sit))
                        targets.Add(sit);
                }
                if (targets.Count == 0) return;
                foreach (var t in targets) TransferStationStore.Remove(t.Id);
                Refresh();
                e.Handled = true;
            }
            else if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                var it = SlotItems.SelectedItem as TransferStationItem;
                if (it == null || string.IsNullOrEmpty(it.Id)) return;
                CopyRequested?.Invoke(it.Id);   // 交 MainWindow 记待贴 id；Ctrl+V 走 SeedFloatingPasteFromItem 保真贴图（不擦黑）
                e.Handled = true;
            }
            else if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                // 先无条件吃掉本次按键：主窗口的“粘贴到画布”手势注册在 CommandBindings 上，隧道 Preview 早于它求值，
                // 只有 Handled 才能保证横条上的 Ctrl+V 不会又往画布上贴一遍（与上面 Ctrl+C/Delete 靠同一机制抢占，已实测生效）。
                e.Handled = true;
                int slot = SlotItems.SelectedIndex;
                if (slot < 0)
                {
                    MessageBox.Show("先点选一个槽位，再按 Ctrl+V 入库。", "中转站");
                    return;
                }
                var sit = SlotItems.SelectedItem as TransferStationItem;
                PasteRequested?.Invoke(new StationSlotHit { SlotIndex = slot, Id = sit?.Id ?? "" });
            }
        }

        /// <summary>每格悬停×角标：删除该条真实条目（空槽无×，忽略）。</summary>
        private void DeleteSlotButton_Click(object sender, RoutedEventArgs e)
        {
            var it = (sender as FrameworkElement)?.DataContext as TransferStationItem;
            if (it == null || string.IsNullOrEmpty(it.Id)) return;
            TransferStationStore.Remove(it.Id);
            Refresh();
            e.Handled = true;
        }

        /// <summary>记录按下时刻与命中槽位（沿可视树上溯到 ListBoxItem），仅真实条目才可能起拖；显式同步 IsSelected 作保底，视觉由 ItemContainerStyle 的 IsSelected Trigger 承担。</summary>
        private void SlotItems_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragItem = null;
            _downTick = Environment.TickCount;
            DependencyObject d = e.OriginalSource as DependencyObject;
            while (d != null && !(d is ListBoxItem))
                d = VisualTreeHelper.GetParent(d);
            if (d is ListBoxItem lbi)
            {
                _dragItem = lbi.DataContext as TransferStationItem;
                // 空槽也要能选中/聚焦：Ctrl+V 入库的目标格常常正是空槽，而“空槽尚不可操作”这条早期判据在拖拽落位之后已不成立。
                // 选中空槽不会打开任何误操作入口：起拖（本方法留下的 _dragItem）、删除、Ctrl+C 三处仍各自按 Id 空早退。
                if (_dragItem != null)
                {
                    lbi.IsSelected = true;
                    SlotItems.Focus();
                }
            }
        }

        /// <summary>左键按住并越过系统最小拖拽阈值后，用自定义格式携带条目 Id 起拖；拖拽中用缩略图自定义光标跟随鼠标；拖拽结束清空命中项。</summary>
        private void SlotItems_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _dragItem == null || string.IsNullOrEmpty(_dragItem.Id)) return;
            // 时门：短按不起拖（过滤快速点击期间的抖动，120ms < 一般点击持按时长）
            if (Environment.TickCount - _downTick < DragMinHoldMs) return;
            // 语义门：拖拽=把槽位"拿出去"，鼠标必须离开槽位条矩形才起拖。
            // 留在槽位条内的任意位移一律视作点击抖动，不起拖；这样"点击选中"与"拖拽进沙盒"两种意图彻底互斥。
            Point rel = e.GetPosition(SlotItems);
            if (rel.X >= 0 && rel.X <= SlotItems.ActualWidth &&
                rel.Y >= 0 && rel.Y <= SlotItems.ActualHeight) return;

            string dragId = _dragItem.Id;
            var data = new DataObject(DragFormat, dragId);

            // 拖拽预览：用条目 PNG 缩略图造一枚跟随鼠标的彩色光标（OLE 模态循环期 MouseMove 不派发，
            // 只有拖拽光标机制能可靠渲染；构造失败则回落默认光标，纯视觉、绝不碰入站/数据）。
            // WPF 的 GiveFeedbackEventArgs.Cursor 只读，自定义拖拽光标须在其回调里设 Mouse.OverrideCursor。
            Cursor dragCursor = TryBuildDragCursor(dragId);
            GiveFeedbackEventHandler fb = (s, fe) =>
            {
                if (dragCursor != null) { Mouse.OverrideCursor = dragCursor; fe.Handled = true; }
            };
            if (dragCursor != null) DragDrop.AddGiveFeedbackHandler(SlotItems, fb);
            DragDropEffects eff;
            try
            {
                eff = DragDrop.DoDragDrop(SlotItems, data, DragDropEffects.Copy);
            }
            catch { eff = DragDropEffects.None; /* 拖拽被取消或异常：静默 */ }
            finally
            {
                Mouse.OverrideCursor = null;
                if (dragCursor != null) DragDrop.RemoveGiveFeedbackHandler(SlotItems, fb);
                dragCursor?.Dispose();   //SafeCursorHandle 拥有句柄，Dispose 触发 ReleaseHandle→DestroyIcon
            }
            _dragItem = null;
            //弹框必须留在这里（DoDragDrop 已返回=OLE 模态循环已退出、鼠标已松）：DragOver 阶段弹会压在循环里（见 MainWindow 同一 #region 的告警注释）。
            //只报“这趟拖拽没落上”，是不是该弹、弹什么由主窗口订阅方判（面板不查沙盒状态，旁路解耦）。
            if (eff == DragDropEffects.None) SlotDragRejectedOnEnd?.Invoke();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }
        [DllImport("user32.dll")] private static extern IntPtr CreateIconIndirect(ref ICONINFO icon);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateBitmap(int width, int height, int planes, int bitCount, byte[] bits);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);

        /// <summary>用槽位 PNG 缩略图按图片宽高比构造彩色跟随光标（长边封顶 32、保持比例不强扭方形）；任何失败返回 null（回落默认光标）。</summary>
        private Cursor TryBuildDragCursor(string id)
        {
            try
            {
                string path = TransferStationStore.GetThumbPath(id);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                var src = new BitmapImage();
                src.BeginInit();
                src.CacheOption = BitmapCacheOption.OnLoad;
                src.UriSource = new Uri(path, UriKind.Absolute);
                src.EndInit();
                src.Freeze();
                if (src.PixelWidth <= 0 || src.PixelHeight <= 0) return null;

                // 按图片比例等比适配到以 maxBox 为长边上限的包围盒：宽≠高、不强扭成正方形。
                const int maxBox = 32;   //系统光标常用尺寸，长边封顶于此以保证跨 DPI 稳定
                double fit = Math.Min((double)maxBox / src.PixelWidth, (double)maxBox / src.PixelHeight);
                BitmapSource scaled = new TransformedBitmap(src, new ScaleTransform(fit, fit));
                BitmapSource bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
                int pw = bgra.PixelWidth, ph = bgra.PixelHeight;   //以转换后实际尺寸为准，保证缓冲与光标尺寸一致
                int stride = pw * 4;                    //32bpp 每行天然 DWORD 对齐
                byte[] xor = new byte[stride * ph];
                bgra.CopyPixels(xor, stride, 0);
                int andStride = ((pw + 31) / 32) * 4;   //1bpp 掩码行按 DWORD 对齐（宽非 8 倍数时需补齐）
                byte[] andMask = new byte[andStride * ph];   //全 0：不额外抠透明，alpha 由 32bpp 提供

                IntPtr hXor = CreateBitmap(pw, ph, 1, 32, xor);
                IntPtr hAnd = CreateBitmap(pw, ph, 1, 1, andMask);
                if (hXor == IntPtr.Zero || hAnd == IntPtr.Zero)
                {
                    if (hXor != IntPtr.Zero) DeleteObject(hXor);
                    if (hAnd != IntPtr.Zero) DeleteObject(hAnd);
                    return null;
                }
                var ii = new ICONINFO { fIcon = false, xHotspot = pw / 2, yHotspot = ph / 2, hbmMask = hAnd, hbmColor = hXor };
                IntPtr hcur = CreateIconIndirect(ref ii);
                DeleteObject(hXor);
                DeleteObject(hAnd);
                if (hcur == IntPtr.Zero) return null;
                //WPF Cursor 的 (IntPtr,bool) 构造器是 internal，公开包装原生光标的唯一入口 CursorInteropHelper.Create 只吃 SafeHandle；
                //用自定义 SafeCursorHandle 承载句柄，交由框架在 Dispose/终结时 ReleaseHandle→DestroyIcon。
                return CursorInteropHelper.Create(new SafeCursorHandle(hcur));
            }
            catch { return null; }
        }

        /// <summary>承载一枚 Win32 光标句柄并在释放时 DestroyIcon，用于喂给 CursorInteropHelper.Create。</summary>
        private sealed class SafeCursorHandle : SafeHandle
        {
            public SafeCursorHandle(IntPtr handle) : base(IntPtr.Zero, true) { this.handle = handle; }
            public override bool IsInvalid { get { return handle == IntPtr.Zero; } }
            protected override bool ReleaseHandle() { return DestroyIcon(handle); }
        }

        /// <summary>槽位小图：按 ThumbDecodeWidth 解码。</summary>
        private static BitmapImage LoadThumb(string id) => LoadThumbById(id, ThumbDecodeWidth);

        /// <summary>按指定解码宽度读取 {Id}.png 为冻结位图；缺失/异常返回 null（槽位显示为空白底）。
        /// DecodePixelWidth 对 PNG 是“重采样解码到该宽”，小图会被放大变糊；故先只读元数据拿源宽，
        /// 源图不大于目标宽时不设解码尺寸（按原始像素出图，悬停框以实际大小显示不拉伸）。</summary>
        private static BitmapImage LoadThumbById(string id, int decodeWidth)
        {
            try
            {
                var path = TransferStationStore.GetThumbPath(id);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                var uri = new Uri(path, UriKind.Absolute);

                int naturalWidth = 0;
                try
                {
                    //DelayCreation+None：只解文件头元数据，不烧像素，代价可忽略
                    naturalWidth = BitmapFrame.Create(uri, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth;
                }
                catch { naturalWidth = 0; }   //元数据读取失败：退回旧行为，宁放大不爆内存

                var bmp = new BitmapImage();
                bmp.BeginInit();
                if (naturalWidth <= 0 || naturalWidth > decodeWidth)
                    bmp.DecodePixelWidth = decodeWidth;     //仅降采样，绝不放大
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bmp.UriSource = uri;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>悬停槽位时按需解码一张较大预览填入 ToolTip（同一 ToolTip 仅首次打开解码，避免反复 IO）。</summary>
        private void SlotThumb_Tip_Opened(object sender, RoutedEventArgs e)
        {
            if (!(sender is ToolTip tip)) return;
            var it = tip.DataContext as TransferStationItem
                     ?? (tip.PlacementTarget as FrameworkElement)?.DataContext as TransferStationItem;
            if (it == null || string.IsNullOrEmpty(it.Id)) return;
            if (!(tip.Content is StackPanel sp)) return;

            Image img = null;
            TextBlock tb = null;
            foreach (var child in sp.Children)
            {
                if (child is Image im) img = im;
                else if (child is TextBlock t) tb = t;
            }
            // 悬停框只展示图片尺寸（取显示名最后一个空格或短横之后的尺寸段，兼容新旧命名）
            if (tb != null) tb.Text = ExtractSize(it.DisplayName);
            if (img != null && img.Source == null)
                img.Source = LoadThumbById(it.Id, ThumbBigWidth);
        }

        /// <summary>从显示名里取出末尾尺寸段(W×H)。兼容两种命名：旧"… 块N W×H"(空格分隔)与新"中转站-N-W×H"(短横分隔)——
        /// 取最后一个空格或短横之后的片段；都没有时原样返回。</summary>
        private static string ExtractSize(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int i = System.Math.Max(name.LastIndexOf(' '), name.LastIndexOf('-'));
            return i >= 0 && i < name.Length - 1 ? name.Substring(i + 1) : name;
        }

        #region 入站拖拽：槽位命中与落点高亮
        /// <summary>入站落点命中结果：<see cref="SlotIndex"/> 为 0 基显示序号（与 <see cref="TransferStationStore"/> 的 Order 升序视图一致），
        /// <see cref="Id"/> 为空表示命中的是空槽。</summary>
        public struct StationSlotHit
        {
            public int SlotIndex;
            public string Id;
        }

        /// <summary>
        /// 命中一个槽位，入参 <paramref name="panelPoint"/> 必须是**本面板自己的坐标**（调用方用 e.GetPosition(TransferStationBar) 取）。
        /// 之所以不走 WPF 的 Drop 路由，是因为入站拖拽由主窗口以“元素级 Preview 鼠标事件 + Popup 跟随预览”
        /// 实现（照搬“副本拖到 A-F”的既有模式），不发起 OLE 拖拽模态循环——那会吞掉画布自己的 MouseUp、打断“点击框外提交”。
        /// 【坐标口径为何不能换成主窗口坐标】下面第一行 this.TranslatePoint(panelPoint, SlotItems) 里的 this 是本面板、
        /// 不是主窗口：传进来的点会被直接当作面板局部坐标。面板在窗口里从工具条下方才开始（窗口 Y 原点≈一整个工具条高），
        /// 而槽位只占面板局部 y≈3..53；若误传主窗口坐标，真实槽位像素落在窗口 y≈55..105，与“会被判为槽位”的 y≈3..53 完全不相交，
        /// 结果是鼠标无论停在哪个槽位上都永远判不中（实测视频录制_2026_10_30_17_47_30_787.mp4 即此现象）。
        /// 返回 false = 鼠标不在任何槽位上（含“横条上但落在槽间隙/标签/＋/垃圾桶区”）。
        /// </summary>
        public bool HitTestSlot(Point panelPoint, out StationSlotHit hit)
        {
            hit = default(StationSlotHit);
            var items = SlotItems.ItemsSource as System.Collections.IEnumerable;
            if (items == null) return false;
            Point local = this.TranslatePoint(panelPoint, SlotItems);   //入参已是本面板坐标，换到 ListBox 坐标系与容器相对它的偏移同口径比对
            int k = 0;
            foreach (var obj in items)
            {
                var container = SlotItems.ItemContainerGenerator.ContainerFromIndex(k) as ListBoxItem;
                if (container != null && container.IsVisible && container.ActualWidth > 0 && container.ActualHeight > 0)
                {
                    Point tl = container.TranslatePoint(new Point(0, 0), SlotItems);
                    Rect r = new Rect(tl.X, tl.Y, container.ActualWidth, container.ActualHeight);
                    if (r.Contains(local))
                    {
                        hit.SlotIndex = k;
                        hit.Id = (container.DataContext as TransferStationItem)?.Id ?? "";
                        return true;
                    }
                }
                k++;
            }
            return false;
        }

        /// <summary>把鼠标所在槽位套上一圈橙色高亮环（提示“松手即落到这里”）；传 -1 收起。同槽重复调用直接早退，免每帧改属性。
        /// 高亮画在独立的覆盖层 Canvas 上，而不是写 ItemContainer 的 OuterBd：OuterBd 的橙色边框由 IsSelected
        /// 模板触发器掌管，代码写上去的本地值优先级高于触发器且不可逆，那会永久弄坏“选中槽位”的橙色框（正是截图里那个）。
        /// 覆盖层只做“定位 + 显隐”，不碰槽位任何属性，也不改变布局。</summary>
        public void SetDropHighlight(int slotIndex)
        {
            if (_dropHighlightIndex == slotIndex) return;
            _dropHighlightIndex = slotIndex;
            if (DropHintRect == null) return;
            var container = slotIndex < 0 ? null : SlotItems.ItemContainerGenerator.ContainerFromIndex(slotIndex) as ListBoxItem;
            if (container == null || !container.IsVisible || container.ActualWidth <= 0 || container.ActualHeight <= 0)
            {
                DropHintRect.Visibility = Visibility.Collapsed;
                return;
            }
            //覆盖层与容器分属同格的 Canvas 与 ListBox，TranslatePoint 把容器左上角换到 Canvas 坐标系即为落点
            Point tl = container.TranslatePoint(new Point(0, 0), DropHintHost);
            Canvas.SetLeft(DropHintRect, tl.X);
            Canvas.SetTop(DropHintRect, tl.Y);
            DropHintRect.Width = container.ActualWidth;
            DropHintRect.Height = container.ActualHeight;
            DropHintRect.Visibility = Visibility.Visible;
        }

        /// <summary>拖拽结束（落槽成功或被取消）后由主窗口调用，收起落点高亮环。</summary>
        public void ClearDropHighlight() => SetDropHighlight(-1);
        #endregion
    }
}
