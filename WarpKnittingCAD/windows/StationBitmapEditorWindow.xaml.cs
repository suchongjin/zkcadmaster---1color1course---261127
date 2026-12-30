using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarpKnittingCAD.Util;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// 路B spike：独立位图编辑器（见 specs/TransferStation-Design.md §11.7 阶段1）。
    /// 编辑期完全零 colorDatas——只持一张 <see cref="WriteableBitmap"/>，全部像素工具直接作用在其 BackBuffer（Lock→unsafe→AddDirtyRect→Unlock，沿用 ImageProcessing 既有风格）。
    /// undo = 单张位图快照栈（进窗落基线、每编辑步 push 前态）。三出口编码口径与路A′ S4（SaveSandboxToStation）逐字一致，保证再次解码无损。
    /// 模态 ShowDialog 承载：编辑期主窗口不可导航，故六处导航脏闸门在路B 下自然失效（由本窗自身 Closing 承担未保存提示）。
    /// </summary>
    public partial class StationBitmapEditorWindow : Window
    {
        private enum Tool { Brush, Line, Rect, Fill, Pick, Replace }

        private readonly MainWindow _owner;
        private readonly string _itemId;
        private WriteableBitmap _bmp;

        private double _zoom = 4;                 // 显示倍率（适窗后覆盖）；Image.Width=像素×倍率，命中坐标 ÷倍率=像素
        private Color _currentColor = Colors.Black;
        private Tool _tool = Tool.Brush;

        private bool _dirty;
        private bool _dragging;
        private int _startPx, _startPy, _lastPx, _lastPy;

        private readonly Stack<byte[]> _undo = new Stack<byte[]>();
        private readonly Stack<byte[]> _redo = new Stack<byte[]>();
        private readonly Dictionary<Tool, Button> _toolButtons = new Dictionary<Tool, Button>();
        private const int UndoLimit = 64;

        public StationBitmapEditorWindow(MainWindow owner, string itemId, WriteableBitmap bmp)
        {
            _owner = owner;
            _itemId = itemId;
            _bmp = bmp;
            InitializeComponent();

            EditorImage.Source = _bmp;
            EditorImage.MouseLeftButtonDown += Editor_MouseDown;
            EditorImage.MouseMove += Editor_MouseMove;
            EditorImage.MouseLeftButtonUp += Editor_MouseUp;
            EditorImage.MouseWheel += Editor_MouseWheel;

            BuildToolRow();
            BuildPalette();
            BuildActionRow();
            SetTool(Tool.Brush);
            SetCurrentColor(_currentColor);
            UpdateImageSize();
            Loaded += (s, e) => FitToWindow();
            PreviewKeyDown += Window_PreviewKeyDown;
        }

        // —— 顶栏/色板/出口：纯代码构建，不新增 XAML 命名元素 ——
        private void BuildToolRow()
        {
            AddTool(Tool.Brush, "画笔");
            AddTool(Tool.Line, "直线");
            AddTool(Tool.Rect, "矩形");
            AddTool(Tool.Fill, "整图填充");
            AddTool(Tool.Pick, "取色");
            AddTool(Tool.Replace, "整图换色");
            ToolRow.Children.Add(new Border { Width = 1, Height = 20, Margin = new Thickness(6, 0, 6, 0), Background = Brushes.Gray });
            ToolRow.Children.Add(MakeButton("撤销", (s, e) => DoUndo()));
            ToolRow.Children.Add(MakeButton("重做", (s, e) => DoRedo()));
            ToolRow.Children.Add(new Border { Width = 1, Height = 20, Margin = new Thickness(6, 0, 6, 0), Background = Brushes.Gray });
            ToolRow.Children.Add(MakeButton("缩小", (s, e) => ZoomBy(0.5)));
            ToolRow.Children.Add(MakeButton("放大", (s, e) => ZoomBy(2)));
            ToolRow.Children.Add(MakeButton("适窗", (s, e) => FitToWindow()));
        }

        private void AddTool(Tool t, string text)
        {
            var b = MakeButton(text, (s, e) => SetTool(t));
            _toolButtons[t] = b;
            ToolRow.Children.Add(b);
        }

        private void BuildPalette()
        {
            var colors = _owner.standardColors;
            if (colors == null) return;
            foreach (var c in colors)
            {
                var cell = c;
                var sw = new Button
                {
                    Width = 20,
                    Height = 20,
                    Margin = new Thickness(1),
                    Background = new SolidColorBrush(cell),
                    ToolTip = cell.ToString(),
                    Focusable = false,
                };
                sw.Click += (s, e) => SetCurrentColor(cell);
                Palette.Children.Add(sw);
            }
        }

        private void BuildActionRow()
        {
            ActionRow.Children.Add(MakeButton("写回原槽（退出）", (s, e) => DoWriteBack()));
            ActionRow.Children.Add(MakeButton("另存为新条目（留窗）", (s, e) => DoSaveAsNew()));
            ActionRow.Children.Add(MakeButton("取消/关闭", (s, e) => Close()));
        }

        private static Button MakeButton(string text, RoutedEventHandler onClick)
        {
            var b = new Button { Content = text, Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(6, 2, 6, 2) };
            b.Click += onClick;
            return b;
        }

        private void SetTool(Tool t)
        {
            _tool = t;
            foreach (var kv in _toolButtons)
                kv.Value.Background = kv.Key == t ? Brushes.DodgerBlue : SystemColors.ControlBrush;
        }

        private void SetCurrentColor(Color c)
        {
            _currentColor = c;
            ColorSwatch.Background = new SolidColorBrush(c);
        }

        // —— 缩放：Image.Width/Height=像素×倍率；命中坐标 ÷倍率=像素 ——
        private void UpdateImageSize()
        {
            EditorImage.Width = _bmp.PixelWidth * _zoom;
            EditorImage.Height = _bmp.PixelHeight * _zoom;
        }

        private void ZoomBy(double f)
        {
            _zoom = Math.Max(0.1, Math.Min(72, _zoom * f));
            UpdateImageSize();
        }

        private void FitToWindow()
        {
            double vw = Host.ViewportWidth, vh = Host.ViewportHeight;
            if (vw <= 0 || vh <= 0 || _bmp.PixelWidth <= 0 || _bmp.PixelHeight <= 0) return;
            double fit = Math.Min(vw / _bmp.PixelWidth, vh / _bmp.PixelHeight);
            if (fit > 72) fit = 72;
            if (fit < 0.1) fit = 0.1;
            _zoom = fit;
            UpdateImageSize();
        }

        private void Editor_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            ZoomBy(e.Delta > 0 ? 1.25 : 0.8);
            e.Handled = true;
        }

        private bool TryGetPixel(MouseEventArgs e, out int px, out int py)
        {
            Point p = e.GetPosition(EditorImage);
            px = (int)Math.Floor(p.X / _zoom);
            py = (int)Math.Floor(p.Y / _zoom);
            return px >= 0 && px < _bmp.PixelWidth && py >= 0 && py < _bmp.PixelHeight;
        }

        // —— 鼠标：按下=起笔/起点；移动=画笔连续落点；抬起=直线/矩形/取色/换色的提交 ——
        private void Editor_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!TryGetPixel(e, out int px, out int py)) return;
            EditorImage.CaptureMouse();
            _startPx = _lastPx = px; _startPy = _lastPy = py;
            switch (_tool)
            {
                case Tool.Brush:
                    PushUndo(); _dragging = true; DrawPoint(px, py); break;
                case Tool.Line:
                case Tool.Rect:
                    _dragging = true; break;                       // 抬笔时提交（无橡皮筋预览，spike 从简）
                case Tool.Fill:
                    PushUndo(); FillAll(_currentColor); break;
                case Tool.Pick:
                    DoPick(px, py); break;
                case Tool.Replace:
                    PushUndo(); DoReplace(px, py); break;
            }
            e.Handled = true;
        }

        private void Editor_MouseMove(object sender, MouseEventArgs e)
        {
            if (!TryGetPixel(e, out int px, out int py)) return;
            CoordText.Text = $"({px},{py})  倍率 {_zoom:0.##}";
            if (_dragging && _tool == Tool.Brush)
            {
                DrawLineSeg(_lastPx, _lastPy, px, py, _currentColor);
                _lastPx = px; _lastPy = py;
            }
        }

        private void Editor_MouseUp(object sender, MouseButtonEventArgs e)
        {
            EditorImage.ReleaseMouseCapture();
            if (!_dragging) return;
            _dragging = false;
            if (!TryGetPixel(e, out int px, out int py)) return;
            if (_tool == Tool.Line) { PushUndo(); DrawLineSeg(_startPx, _startPy, px, py, _currentColor); }
            else if (_tool == Tool.Rect) { PushUndo(); FillRect(_startPx, _startPy, px, py, _currentColor); }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.Z) { DoUndo(); e.Handled = true; }
                else if (e.Key == Key.Y) { DoRedo(); e.Handled = true; }
            }
        }

        // —— 像素工具：全部直写 BackBuffer，绝不触碰 colorDatas ——
        private void DrawPoint(int x, int y) => DrawLineSeg(x, y, x, y, _currentColor);

        private unsafe void DrawLineSeg(int x0, int y0, int x1, int y1, Color c)
        {
            // Bresenham；本 spike 笔宽=1（像素级 CAD 编辑的常见粒度），足够坐实"无 colorDatas 可逐像素编辑"
            int w = _bmp.PixelWidth, h = _bmp.PixelHeight;
            _bmp.Lock();
            try
            {
                int stride = _bmp.BackBufferStride;
                byte* buf = (byte*)_bmp.BackBuffer.ToPointer();
                int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0);
                int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
                int err = dx + dy;
                int x = x0, y = y0;
                int minX = x, minY = y, maxX = x, maxY = y;
                while (true)
                {
                    if (x >= 0 && x < w && y >= 0 && y < h)
                    {
                        int i = 4 * x + y * stride;
                        buf[i] = c.B; buf[i + 1] = c.G; buf[i + 2] = c.R; buf[i + 3] = c.A;
                    }
                    if (x == x1 && y == y1) break;
                    int e2 = 2 * err;
                    if (e2 >= dy) { err += dy; x += sx; }
                    if (e2 <= dx) { err += dx; y += sy; }
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
                _bmp.AddDirtyRect(Clamp(minX, minY, maxX - minX + 1, maxY - minY + 1, w, h));
                MarkDirty();
            }
            finally { _bmp.Unlock(); }
        }

        private unsafe void FillRect(int x0, int y0, int x1, int y1, Color c)
        {
            int w = _bmp.PixelWidth, h = _bmp.PixelHeight;
            int left = Math.Min(x0, x1), right = Math.Max(x0, x1);
            int top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);
            left = Math.Max(0, left); top = Math.Max(0, top);
            right = Math.Min(w - 1, right); bottom = Math.Min(h - 1, bottom);
            _bmp.Lock();
            try
            {
                int stride = _bmp.BackBufferStride;
                byte* buf = (byte*)_bmp.BackBuffer.ToPointer();
                for (int y = top; y <= bottom; y++)
                    for (int x = left; x <= right; x++)
                    {
                        int i = 4 * x + y * stride;
                        buf[i] = c.B; buf[i + 1] = c.G; buf[i + 2] = c.R; buf[i + 3] = c.A;
                    }
                _bmp.AddDirtyRect(Clamp(left, top, right - left + 1, bottom - top + 1, w, h));
                MarkDirty();
            }
            finally { _bmp.Unlock(); }
        }

        private unsafe void FillAll(Color c)
        {
            int w = _bmp.PixelWidth, h = _bmp.PixelHeight;
            _bmp.Lock();
            try
            {
                int stride = _bmp.BackBufferStride;
                byte* buf = (byte*)_bmp.BackBuffer.ToPointer();
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = 4 * x + y * stride;
                        buf[i] = c.B; buf[i + 1] = c.G; buf[i + 2] = c.R; buf[i + 3] = c.A;
                    }
                _bmp.AddDirtyRect(new Int32Rect(0, 0, w, h));
                MarkDirty();
            }
            finally { _bmp.Unlock(); }
        }

        private void DoPick(int px, int py)
        {
            uint packed = GetPackedAt(px, py);
            Color raw = Color.FromArgb((byte)(packed >> 24), (byte)(packed >> 16), (byte)(packed >> 8), (byte)packed);
            SetCurrentColor(NearestStandard(raw));       // 反查最近标准色，保前景限用 standardColors
            CoordText.Text = $"取色 {raw} → 标准色 {NearestStandard(raw)}";
        }

        private unsafe void DoReplace(int px, int py)
        {
            uint src = GetPackedAt(px, py);
            uint dst = PackColor(_currentColor);
            int w = _bmp.PixelWidth, h = _bmp.PixelHeight;
            _bmp.Lock();
            try
            {
                int stride = _bmp.BackBufferStride;
                byte* buf = (byte*)_bmp.BackBuffer.ToPointer();
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = 4 * x + y * stride;
                        uint packed = (uint)(buf[i + 3] << 24 | buf[i + 2] << 16 | buf[i + 1] << 8 | buf[i]);
                        if (packed == src) { buf[i] = _currentColor.B; buf[i + 1] = _currentColor.G; buf[i + 2] = _currentColor.R; buf[i + 3] = _currentColor.A; }
                    }
                _bmp.AddDirtyRect(new Int32Rect(0, 0, w, h));
                MarkDirty();
            }
            finally { _bmp.Unlock(); }
        }

        private unsafe uint GetPackedAt(int px, int py)
        {
            _bmp.Lock();
            try
            {
                byte* buf = (byte*)_bmp.BackBuffer.ToPointer();
                int i = 4 * px + py * _bmp.BackBufferStride;
                return (uint)(buf[i + 3] << 24 | buf[i + 2] << 16 | buf[i + 1] << 8 | buf[i]);
            }
            finally { _bmp.Unlock(); }
        }

        private Color NearestStandard(Color c)
        {
            var list = _owner.standardColors;
            if (list == null || list.Count == 0) return c;
            Color best = list[0]; int bestDist = int.MaxValue;
            foreach (var s in list)
            {
                int dr = s.R - c.R, dg = s.G - c.G, db = s.B - c.B;
                int dist = dr * dr + dg * dg + db * db;
                if (dist < bestDist) { bestDist = dist; best = s; }
            }
            return best;
        }

        private static uint PackColor(Color c) => (uint)((c.A << 24) | (c.R << 16) | (c.G << 8) | c.B);

        private static Int32Rect Clamp(int x, int y, int w, int h, int imgW, int imgH)
        {
            if (x < 0) { w += x; x = 0; }
            if (y < 0) { h += y; y = 0; }
            if (x + w > imgW) w = imgW - x;
            if (y + h > imgH) h = imgH - y;
            if (w < 0) w = 0; if (h < 0) h = 0;
            return new Int32Rect(x, y, Math.Max(1, w), Math.Max(1, h));
        }

        // —— undo：单张位图快照栈（编辑前压前态；SaveToArray/WriteArrayToBitmap 逐像素无损往返）——
        private void PushUndo()
        {
            if (_undo.Count >= UndoLimit)
            {
                // 溢出：丢弃最老快照（栈底）。Stack 只能从栈顶访问，故整体转数组截断后再逆序压回。
                var all = _undo.ToArray();                 // 枚举序 = 顶→底
                Array.Resize(ref all, all.Length - 1);     // 去掉底（最老）
                _undo.Clear();
                for (int i = all.Length - 1; i >= 0; i--) _undo.Push(all[i]);
            }
            _undo.Push(ImageProcessing.SaveToArray(_bmp));
            _redo.Clear();
        }

        private void DoUndo()
        {
            if (_undo.Count == 0) return;
            _redo.Push(ImageProcessing.SaveToArray(_bmp));
            ImageProcessing.WriteArrayToBitmap(_bmp, _undo.Pop());   // WritePixels 自带脏区刷新，无需 AddDirtyRect（且在锁外）
            MarkDirty();
        }

        private void DoRedo()
        {
            if (_redo.Count == 0) return;
            _undo.Push(ImageProcessing.SaveToArray(_bmp));
            ImageProcessing.WriteArrayToBitmap(_bmp, _redo.Pop());
            MarkDirty();
        }

        private void MarkDirty()
        {
            if (_dirty) return;
            _dirty = true;
            Title = "*中转站编辑（路B）";
        }

        // —— 三出口：编码口径与路A′ S4 逐字一致（§4.4），保证再次解码无损 ——
        private (string blob, byte[] png) Encode()
        {
            int w = _bmp.PixelWidth, h = _bmp.PixelHeight;   // 编辑只改像素不改尺寸→与来源槽同尺寸
            byte[] bytes = ImageProcessing.SaveToArray(_bmp);
            var sd = new MainWindow.StepData
            {
                jacByteDatas = new List<byte[]>[] { new List<byte[]> { bytes } },
                jacSize = new List<(int, int)> { (w, h) },
            };
            string blob = MainWindow.CompressJson(JsonConvert.SerializeObject(sd));
            byte[] png;
            using (var ms = new MemoryStream())
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(_bmp));
                encoder.Save(ms);
                png = ms.ToArray();
            }
            return (blob, png);
        }

        private void DoWriteBack()
        {
            var (blob, png) = Encode();
            if (!TransferStationStore.UpdateBlob(_itemId, blob, png))
            { MessageBox.Show("来源槽位已不存在，写回失败（仍在编辑）。", "中转站"); return; }
            _owner.TransferStationBar.Refresh();
            _dirty = false; Title = "中转站编辑（路B）";
            Close();
        }

        private void DoSaveAsNew()
        {
            var (blob, png) = Encode();
            int w = _bmp.PixelWidth, h = _bmp.PixelHeight;
            //槽号取“第一个空格”，与 TransferStationStore.Add 的实际落点同一口径；Count+1 在 Order 有空洞时（拖拽落位/删除留洞）会报错格号。
            string name = string.Format("中转站-{0}-{1}×{2}", TransferStationStore.NextFreeSlotOneBased, w, h);
            string proj = string.IsNullOrEmpty(_owner.saveFilePath) ? "" : Path.GetFileNameWithoutExtension(_owner.saveFilePath);
            if (TransferStationStore.Add(blob, png, name, proj) == null)
            { MessageBox.Show("中转站已满（24 槽），另存失败（仍在编辑）。", "中转站"); return; }
            _owner.TransferStationBar.Refresh();
            _dirty = false; Title = "中转站编辑（路B）";   // 已落一份，清脏并留窗继续编辑
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_dragging) { _dragging = false; EditorImage.ReleaseMouseCapture(); }
            if (_dirty)
            {
                var r = MessageBox.Show("中转站的图片修改尚未保存，确定放弃并关闭编辑？", "中转站",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (r != MessageBoxResult.Yes) e.Cancel = true;
            }
        }
    }
}
