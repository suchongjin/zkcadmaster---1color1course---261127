using System;
using PdfSharp.Drawing;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;

namespace WarpKnittingCAD
{
    // WIC frame writers accept complete scanlines. Preserve native slot order
    // for the interface methods we don't need to call.
    internal sealed class SimScanlines : IDisposable
    {
        [ComImport, Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Factory
        {
            void FromFile(); void FromStream(); void FromHandle(); void Info(); void Decoder();
            void CreateEncoder(ref Guid container, IntPtr vendor, out Encoder encoder);
        }
        [ComImport, Guid("00000103-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Encoder
        {
            void Initialize(IStream output, uint cache);
            void Format(); void Info(); void Contexts(); void Palette(); void Thumbnail(); void Preview();
            void CreateNewFrame(out Frame frame, out Options options);
            void Commit();
        }
        [ComImport, Guid("00000105-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Frame
        {
            void Initialize(Options options);
            void SetSize(uint width, uint height);
            void SetResolution(double x, double y);
            void SetPixelFormat(ref Guid id);
            void Contexts(); void Palette(); void Thumbnail();
            void WritePixels(uint lines, uint stride, uint bytes, IntPtr data);
            void Source(); void Commit();
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Property { public uint Type; public ushort Variant, Clip; public uint Hint; public string Name; public Guid Id; }
        [ComImport, Guid("22f55882-280b-11d0-a8a9-00a0c90c2004"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Options
        {
            void Read(); void Write(uint count, ref Property property, IntPtr value);
        }
        [DllImport("shlwapi.dll", CharSet=CharSet.Unicode, ExactSpelling=true, PreserveSig=false)]
        static extern void SHCreateStreamOnFileEx(string file, uint mode, uint attributes, int create, IntPtr template, out IStream stream);

        Factory factory;
        Encoder encoder;
        Options options;
        Frame frame;
        IStream output;
        internal PixelFormat Format { get; private set; }
        internal int Stride { get; private set; }

        void Set(string name, object value)
        {
            // Only scalar VT_R4 and VT_UI1 values, no allocated variant payload.
            var prop = new Property { Name = name };
            IntPtr p = Marshal.AllocCoTaskMem(24);
            try
            {
                Marshal.GetNativeVariantForObject(value,p);
                prop.Variant = (ushort)Marshal.ReadInt16(p);
                options.Write(1,ref prop,p);
            }
            finally { Marshal.FreeCoTaskMem(p); }
        }

        internal SimScanlines(string file, string ext, int width, int height, int dpi)
        {
            try
            {
                var container = new Guid(ext switch {
                    ".jpg" => "19e4a5aa-5662-4fc5-a0c0-1758028e1057",
                    ".png" => "1b7cfaf4-713f-473c-bbcd-6137425faeaf",
                    ".bmp" => "0af1d87e-fcfe-4188-bdeb-a7906471cbe3",
                    ".tif" => "163bcc30-e2e9-4f0b-961d-a3e9fdb788a3",
                    _ => throw new NotSupportedException(ext) });
                factory = (Factory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a")));
                factory.CreateEncoder(ref container,IntPtr.Zero,out encoder);
                SHCreateStreamOnFileEx(file,0x1011,0,1,IntPtr.Zero,out output);
                encoder.Initialize(output,2);
                encoder.CreateNewFrame(out frame,out options);
                if (ext == ".jpg")
                {
                    Set("ImageQuality",1f);
                    Set("JpegYCrCbSubsampling",(byte)3); // 4:4:4
                }
                frame.Initialize(options);
                frame.SetSize((uint)width,(uint)height);
                frame.SetResolution(dpi,dpi);
                bool alpha = ext == ".png" || ext == ".tif";
                Format = alpha ? PixelFormats.Bgra32 : PixelFormats.Bgr24;
                var requested = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc9" + (alpha ? "0f" : "0c"));
                var actual = requested;
                frame.SetPixelFormat(ref actual);
                if (actual != requested) throw new NotSupportedException(actual.ToString());
                Stride = checked(width * (alpha ? 4 : 3));
            }
            catch { Dispose(); throw; }
        }
        internal void Write(byte[] pixels, int rows)
        {
            var pin = GCHandle.Alloc(pixels,GCHandleType.Pinned);
            try { frame.WritePixels((uint)rows,(uint)Stride,(uint)checked(rows*Stride),pin.AddrOfPinnedObject()); }
            finally { pin.Free(); }
        }
        internal void Finish() { frame.Commit(); encoder.Commit(); output.Commit(0); }
        public void Dispose()
        {
            foreach (object part in new object[]{frame,options,encoder,output,factory})
                if (part != null) Marshal.ReleaseComObject(part);
            frame=null; options=null; encoder=null; output=null; factory=null;
        }
    }
}

namespace WarpKnittingCAD
{
    public partial class MainWindow
    {
        private sealed class SimExport
        {
            internal List<SimReplayItem> Items;
            internal BitmapSource Background;
            internal Color? Paper;
            internal double WidthFactor = 1;

            private SimReplayItem ScaledItem(SimReplayItem item)
            {
                var pen = item.Pen?.Clone();
                if (pen != null) pen.Thickness *= WidthFactor;
                return new SimReplayItem {
                    X = item.X, Y = item.Y, Geo = item.Geo, Fill = item.Fill,
                    Pen = pen, Yarns = item.Yarns?.ForExport(WidthFactor)
                };
            }
            internal Rect Area;
            internal int Dpi;
            internal string Extension;
            internal double Scale => Dpi / 96d;
            internal int Width => Math.Max(1,checked((int)Math.Round(Area.Width*Scale)));
            internal int Height => Math.Max(1,checked((int)Math.Round(Area.Height*Scale)));
            const int TileWidth = 4096, Guard = 4;
            // A scanline band stays under 32 MiB even for a wide selection.
            int Rows => Math.Min(Height,Math.Min(2048,Math.Max(1,8388608 / Width)));
            internal string Summary()
            {
                if (Extension == ".pdf") return (string)Application.Current.FindResource("SimPdfInfo");
                if (Extension == ".svg") return (string)Application.Current.FindResource("SimSvgInfo");
                if (Dpi <= 0 || Dpi > 4000 || Width > 8388608 ||
                    (Extension == ".jpg" && Math.Max(Width,Height)>65535) ||
                    ((Extension == ".bmp" || Extension == ".tif") && (long)Width*Height*4 >= uint.MaxValue-65536))
                    throw new InvalidOperationException((string)Application.Current.FindResource("SimExportLimit"));
                long buffers = 4L*Width*Rows + 8L*(Math.Min(Width,TileWidth)+2*Guard)*(Rows+2*Guard);
                return string.Format((string)Application.Current.FindResource("SimRasterInfo"),
                    Width,Height,Dpi,Math.Ceiling(buffers/1048576d));
            }

            internal Action<int> Report;
            private int lastPercent;
            private void Progress(long done, long total)
            {
                // The UI polls the latest value. Reserve the last 5% for
                // encoder commit, stream close and atomic replacement.
                int percent = 5 + (int)(90L * done / Math.Max(1L,total));
                if (percent <= lastPercent) return;
                lastPercent = percent;
                Report?.Invoke(percent);
            }

            internal void Save(string path)
            {
                lastPercent = 0;
                Progress(0,1);
                var original = Items;
                string tmp = Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".tmp");
                try
                {
                    if (WidthFactor != 1) Items = Items.ConvertAll(ScaledItem);
                    if (Extension == ".svg" || Extension == ".pdf") Vector(tmp);
                    else Raster(tmp);
                    if (File.Exists(path)) File.Replace(tmp,path,null);
                    else File.Move(tmp,path);
                }
                finally { Items = original; if (File.Exists(tmp)) File.Delete(tmp); }
            }

            void Raster(string file)
            {
                using var output = new SimScanlines(file,Extension,Width,Height,Dpi);
                int stride = output.Stride, bytes = output.Format.BitsPerPixel / 8;
                byte[] band = new byte[checked(stride*Rows)];
                var bg = Paper.HasValue ? new SolidColorBrush(Paper.Value) : null;
                // Keep pixel grids aligned and discard a guard border on each tile.
                for (int y=0;y<Height;y+=Rows)
                {
                    int h = Math.Min(Rows,Height-y);
                    for (int x=0;x<Width;x+=TileWidth)
                    {
                        int w = Math.Min(TileWidth,Width-x);
                        var tile = new Rect((x-Guard)/Scale,(y-Guard)/Scale,(w+2*Guard)/Scale,(h+2*Guard)/Scale);
                        var visual = new DrawingVisual();
                        using (var dc = visual.RenderOpen())
                        {
                            dc.PushTransform(new MatrixTransform(Scale,0,0,Scale,Guard-x,Guard-y));
                            if (bytes==3) dc.DrawRectangle(Brushes.White,null,tile);
                            if (bg!=null) dc.DrawRectangle(bg,null,tile);
                            if (Background!=null) dc.DrawImage(Background,new Rect(0,0,Area.Width,Area.Height));
                            foreach (var it in Items)
                            {
                                dc.PushTransform(new TranslateTransform(it.X,it.Y));
                                if (it.Yarns!=null)
                                    it.Yarns.DrawRegion(dc,Scale,new Rect(tile.X-it.X,tile.Y-it.Y,tile.Width,tile.Height));
                                else dc.DrawGeometry(it.Fill,it.Pen,it.Geo);
                                dc.Pop();
                            }
                            dc.Pop();
                        }
                        var bitmap = new RenderTargetBitmap(w+2*Guard,h+2*Guard,96,96,PixelFormats.Pbgra32);
                        bitmap.Render(visual);
                        var converted = new FormatConvertedBitmap(bitmap,output.Format,null,0);
                        converted.CopyPixels(new Int32Rect(Guard,Guard,w,h),band,stride,x*bytes);
                        // Weight the short edge tiles by their actual pixel area.
                        Progress(9L * (y*(long)Width + (x+w)*(long)h) + y*(long)Width,10L*Width*Height);
                    }
                    output.Write(band,h);
                    Progress(y+h,Height);
                }
                output.Finish();
            }

            const string Svg = "http://www.w3.org/2000/svg";
            static string Number(double n) => n.ToString("R",CultureInfo.InvariantCulture);
            static string Paint(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            static void WriteBrush(XmlWriter xml,string name,Brush brush)
            {
                if (brush == null) { xml.WriteAttributeString(name,"none"); return; }
                var solid = (SolidColorBrush)brush;
                xml.WriteAttributeString(name,Paint(solid.Color));
                xml.WriteAttributeString(name+"-opacity",Number(solid.Opacity*solid.Color.A/255d));
            }

            static void VectorPath(XmlWriter xml,Geometry geometry,Brush fill,Pen pen)
            {
                if (geometry == null || geometry.Bounds.IsEmpty) return;
                var path = PathGeometry.CreateFromGeometry(geometry);
                var data = path.ToString(CultureInfo.InvariantCulture);
                if (data.StartsWith("F1",StringComparison.Ordinal)) data = data.Substring(2);
                xml.WriteStartElement("path",Svg);
                xml.WriteAttributeString("d",data);
                xml.WriteAttributeString("fill-rule",path.FillRule==FillRule.EvenOdd?"evenodd":"nonzero");
                WriteBrush(xml,"fill",fill);
                if (pen!=null)
                {
                    WriteBrush(xml,"stroke",pen.Brush);
                    xml.WriteAttributeString("stroke-width",Number(pen.Thickness));
                    xml.WriteAttributeString("stroke-linecap",pen.StartLineCap==PenLineCap.Round?"round":"butt");
                    xml.WriteAttributeString("stroke-linejoin",pen.LineJoin==PenLineJoin.Round?"round":"miter");
                }
                xml.WriteEndElement();
            }

            static XColor PdfColor(Brush brush)
            {
                var solid = (SolidColorBrush)brush;
                var c = solid.Color;
                return XColor.FromArgb((int)Math.Round(c.A * solid.Opacity), c.R, c.G, c.B);
            }

            void Pdf(string file, long total)
            {
                using var document = new PdfSharp.Pdf.PdfDocument();
                var page = document.AddPage();
                // Same physical size as SVG (96 WPF units per inch, 72 PDF points).
                page.Width = XUnit.FromPoint(Area.Width * .75);
                page.Height = XUnit.FromPoint(Area.Height * .75);
                using var image = Background == null ? null : XImage.FromBitmapSource(Background);
                long written = 0;
                using (var g = XGraphics.FromPdfPage(page))
                {
                    g.ScaleTransform(.75);
                    if (Paper.HasValue)
                        g.DrawRectangle(new XSolidBrush(PdfColor(new SolidColorBrush(Paper.Value))),0,0,Area.Width,Area.Height);
                    if (image != null) g.DrawImage(image,0,0,Area.Width,Area.Height);

                    void Draw(Geometry geometry, Brush fill, Pen pen)
                    {
                        if (geometry != null && !geometry.Bounds.IsEmpty)
                        {
                            var path = new XGraphicsPath();
                            var source = PathGeometry.CreateFromGeometry(geometry);
                            // 【修 PdfSharp 1.50 圆弧 NRE】只把亚像素退化弧（任一半径 < 0.5）就地替换成到终点的直线段，
                            // 绕开 AppendPartialArc 对近零弧的空引用；正常弧保持矢量（本次 11022 条正常弧已验证可正常绘制）。
                            // 注：整图展平方案会让 PdfSharp 1.50 的 AddGeometry 输出空 PDF（实测 1.22KB），故不采用。
                            foreach (var fig in source.Figures)
                            {
                                var segs = fig.Segments;
                                for (int i = 0; i < segs.Count; i++)
                                    if (segs[i] is ArcSegment arc && (arc.Size.Width < 0.5 || arc.Size.Height < 0.5))
                                        segs[i] = new LineSegment(arc.Point, arc.IsSmoothJoin);
                            }
                            path.FillMode = source.FillRule == FillRule.Nonzero ? XFillMode.Winding : XFillMode.Alternate;
                            path.Internals.WpfPath.AddGeometry(source);
                            var stroke = pen == null ? null : new XPen(PdfColor(pen.Brush), pen.Thickness)
                            {
                                LineCap = pen.StartLineCap == PenLineCap.Round ? XLineCap.Round : XLineCap.Flat,
                                LineJoin = pen.LineJoin == PenLineJoin.Round ? XLineJoin.Round : XLineJoin.Miter
                            };
                            g.DrawPath(stroke, fill == null ? null : new XSolidBrush(PdfColor(fill)), path);
                        }
                        Progress(++written,total);
                    }

                    foreach (var it in Items)
                    {
                        var state = g.Save();
                        g.TranslateTransform(it.X,it.Y);
                        if (it.Yarns != null)
                        {
                            if (it.Yarns.RepeatWidth > 0)
                                g.IntersectClip(new XRect(-YarnView.RepeatOrigin,-it.Y,it.Yarns.RepeatWidth,Area.Height));
                            it.Yarns.VisitPaths((path,pen) => Draw(path,null,pen));
                        }
                        else if (it.Geo != null && !it.Geo.Bounds.IsEmpty) Draw(it.Geo,it.Fill,it.Pen);
                        g.Restore(state);
                    }
                }
                document.Save(file);
            }

            void Vector(string file)
            {
                long total = 0, written = 0;
                // Count exactly the visible paths, including held floats and
                // periodic copies, without buffering any SVG strings.
                foreach (var it in Items)
                {
                    if (it.Yarns != null) it.Yarns.VisitPaths((path,pen) => total++);
                    else if (it.Geo != null && !it.Geo.Bounds.IsEmpty) total++;
                }
                if (Extension == ".pdf") { Pdf(file,total); return; }
                using var xml = XmlWriter.Create(file,new XmlWriterSettings { Indent=false });
                xml.WriteStartElement("svg",Svg);
                xml.WriteAttributeString("width",Number(Area.Width/96)+"in");
                xml.WriteAttributeString("height",Number(Area.Height/96)+"in");
                xml.WriteAttributeString("viewBox","0 0 "+Number(Area.Width)+" "+Number(Area.Height));
                if (Paper.HasValue)
                {
                    xml.WriteStartElement("rect",Svg);
                    xml.WriteAttributeString("width","100%");
                    xml.WriteAttributeString("height","100%");
                    WriteBrush(xml,"fill",new SolidColorBrush(Paper.Value));
                    xml.WriteEndElement();
                }
                if (Background!=null)
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(Background));
                    using var stream = new MemoryStream();
                    png.Save(stream);
                    xml.WriteStartElement("image",Svg);
                    xml.WriteAttributeString("width","100%");
                    xml.WriteAttributeString("height","100%");
                    xml.WriteAttributeString("preserveAspectRatio","none");
                    xml.WriteStartAttribute("xlink","href","http://www.w3.org/1999/xlink");
                    xml.WriteString("data:image/png;base64,");
                    xml.WriteBase64(stream.GetBuffer(),0,(int)stream.Length);
                    xml.WriteEndAttribute();
                    xml.WriteEndElement();
                }
                int clip=0;
                foreach (var it in Items)
                {
                    xml.WriteStartElement("g",Svg);
                    xml.WriteAttributeString("transform","translate("+Number(it.X)+" "+Number(it.Y)+")");
                    if (it.Yarns==null)
                    {
                        if (it.Geo != null && !it.Geo.Bounds.IsEmpty)
                        {
                            VectorPath(xml,it.Geo,it.Fill,it.Pen);
                            Progress(++written,total);
                        }
                    }
                    else
                    {
                        if (it.Yarns.RepeatWidth>0)
                        {
                            string id="repeat"+(++clip);
                            xml.WriteStartElement("clipPath",Svg);
                            xml.WriteAttributeString("id",id);
                            xml.WriteStartElement("rect",Svg);
                            xml.WriteAttributeString("x",Number(-YarnView.RepeatOrigin));
                            xml.WriteAttributeString("y",Number(-it.Y));
                            xml.WriteAttributeString("width",Number(it.Yarns.RepeatWidth));
                            xml.WriteAttributeString("height",Number(Area.Height));
                            xml.WriteEndElement();
                            xml.WriteEndElement();
                            xml.WriteStartElement("g",Svg);
                            xml.WriteAttributeString("clip-path","url(#"+id+")");
                        }
                        it.Yarns.VisitPaths((path,pen) =>
                        {
                            VectorPath(xml,path,null,pen);
                            Progress(++written,total);
                        });
                        if (it.Yarns.RepeatWidth>0) xml.WriteEndElement();
                    }
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
        }
    }
}
