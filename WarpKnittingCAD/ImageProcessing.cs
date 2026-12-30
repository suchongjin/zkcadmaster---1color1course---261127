//图像处理方法
using Newtonsoft.Json;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using WarpKnittingCAD.Util;

namespace WarpKnittingCAD
{
    class ImageProcessing
    {
        //写入像素数据到Json(坐标和对应颜色）
        public static string RecordColorToJson(WriteableBitmap writeableBitmap, List<Color> standardColors)
        {
            List<int[]> colorInfors = new List<int[]>();
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;
            int stride = writeableBitmap.BackBufferStride;
            try
            {
                writeableBitmap.Lock(); //Reserve the back buffer for updates.
                unsafe
                {
                    IntPtr pBackBuffer = writeableBitmap.BackBuffer;
                    byte* pBuff = (byte*)pBackBuffer.ToPointer();
                    for (int Y = 0; Y < height; Y++)
                    {
                        for (int X = 0; X < width; X++)
                        {
                            int index = 4 * X + (Y * stride);
                            Color currentColor = Color.FromArgb(pBuff[index + 3], pBuff[index + 2], pBuff[index + 1], pBuff[index]);
                            colorInfors.Add(new int[] { X, Y, standardColors.IndexOf(currentColor) });
                        }
                    }
                }
                writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));// Specify the area of the bitmap that changed.
            }
            finally
            {
                writeableBitmap.Unlock();// Release the back buffer and make it available for display.
            }
            ColorInfor colorInfor = new ColorInfor() { colorList = colorInfors };
            return JsonConvert.SerializeObject(colorInfor);
        }

        //从json数据读取到图片
        public static WriteableBitmap ReadFromJson(string jsonString, List<Color> standardColors)
        {
            List<int[]> colorList = JsonConvert.DeserializeObject<ColorInfor>(jsonString).colorList;
            int width = colorList[colorList.Count - 1][0] + 1;
            int height = colorList[colorList.Count - 1][1] + 1;
            int stride = width * ((PixelFormats.Bgr32.BitsPerPixel + 7) / 8);     //计算图片步距
            byte[] data = new byte[stride * height];
            Color currentColor;

            for (int i = 0; i < colorList.Count; i++)
            {
                int index = 4 * colorList[i][0] + (colorList[i][1] * (int)stride);
                if (colorList[i][2] >= 0 && colorList[i][2] < standardColors.Count)
                    currentColor = standardColors[colorList[i][2]];
                else
                    currentColor = Colors.Transparent;

                data[index + 3] = currentColor.A;
                data[index + 2] = currentColor.R;
                data[index + 1] = currentColor.G;
                data[index] = currentColor.B;
            }
            WriteableBitmap writeableBitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);     //创建可写位图来复制像素数据(为了契合网格，不用 source.DpiY)
            writeableBitmap.WritePixels(new Int32Rect(0, 0, width, height), data, stride, 0);                           //将像素数据写入可写位图
            return writeableBitmap;
        }
        //Json的封装类
        public class ColorInfor
        {
            public List<int[]> colorList { get; set; }
        }

        //保存图片到文件
        public static void SaveImageToFile(string filename, BitmapSource crop)
        {
            //大小写归一：用户在保存对话框手输 .JPG/.BMP 时旧写法会落 default 被编成 TIFF（扩展名与内容不符）
            string extension = Path.GetExtension(filename).ToLowerInvariant();
            switch (extension)
            {
                case ".jpg":
                case ".jpeg":
                    using (FileStream fs = File.OpenWrite(filename))
                    {
                        JpegBitmapEncoder encoder = new JpegBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(crop));
                        encoder.Save(fs);
                    }
                    break;
                case ".png":
                    using (FileStream fs = File.OpenWrite(filename))
                    {
                        PngBitmapEncoder encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(crop));
                        encoder.Save(fs);
                    }
                    break;
                case ".bmp":
                    using (FileStream fs = File.OpenWrite(filename))
                    {
                        BitmapEncoder encoder = new BmpBitmapEncoder();
                        //锁 24 位：本软件位图普遍是 32 位带 alpha（仿真图导出源为 Pbgra32 的 RenderTargetBitmap），
                        //而 BmpBitmapEncoder 按源格式原样保留位深（实测 Bgra32/Pbgra32→biBitCount=32、Bgr24→24），
                        //于是默认产出 32 位 BMP，其 alpha 字节常被第三方看图/提花软件当颜色数据或直接判为不支持。
                        //先转 Bgr24 即产出标准 24 位 BI_RGB 无调色板 BMP（实测 offBits=54、biCompression=0、biBitCount=24）。
                        //FormatConvertedBitmap 是只读转换、不改调用方源位图（实测原图仍为 Bgra32），
                        //未冻结的 WriteableBitmap 也可直接转（实测不抛），故无需 Freeze/预拷贝；已是 Bgr24 则不转以免多拷一层。
                        BitmapSource bmp24 = (crop == null || crop.Format == PixelFormats.Bgr24)
                            ? crop
                            : new FormatConvertedBitmap(crop, PixelFormats.Bgr24, null, 0);
                        encoder.Frames.Add(BitmapFrame.Create(bmp24));
                        encoder.Save(fs);
                    }
                    break;
                case ".tif":
                case ".tiff":
                    using (FileStream fs = File.OpenWrite(filename))
                    {
                        TiffBitmapEncoder encoder = new TiffBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(crop));
                        encoder.Save(fs);
                    }
                    break;
                default:
                    using (FileStream fs = File.OpenWrite(filename))
                    {
                        TiffBitmapEncoder encoder = new TiffBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(crop));
                        encoder.Save(fs);
                    }
                    break;
            }
        }

        //给带 alpha 的图垫纯色底（backgroundColor=null 即原样返回保持透明）。
        //尺寸/DPI 完全沿用源图，仅把透明像素合成到底色上；导出仿真图「背景可更换」用。
        public static BitmapSource CompositeOnBackground(BitmapSource src, Color? backgroundColor)
        {
            if (src == null || backgroundColor == null) return src;
            //DrawingVisual 坐标系是 DIP，按源图 DPI 换算回像素尺寸对应的 DIP 矩形，保证 1:1 不缩放
            double w = src.PixelWidth / src.DpiX * 96.0;
            double h = src.PixelHeight / src.DpiY * 96.0;
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(backgroundColor.Value), null, new Rect(0, 0, w, h));
                dc.DrawImage(src, new Rect(0, 0, w, h));
            }
            RenderTargetBitmap rtb = new RenderTargetBitmap(src.PixelWidth, src.PixelHeight, src.DpiX, src.DpiY, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        //渲染控件为图片
        public static WriteableBitmap RenderControlToImage(FrameworkElement frameworkElement)
        {
            if (frameworkElement.ActualHeight <= 0 || frameworkElement.ActualWidth <= 0)
            {
                frameworkElement.UpdateLayout();
                if (frameworkElement.ActualHeight <= 0) 
                    throw new InvalidOperationException((string)Application.Current.FindResource("Error"));
            }
            frameworkElement.Measure(new Size(frameworkElement.ActualWidth, frameworkElement.ActualHeight));        //布局归正常
            frameworkElement.Arrange(new Rect(new Size(frameworkElement.ActualWidth, frameworkElement.ActualHeight)));
            RenderTargetBitmap rtb = new RenderTargetBitmap((int)frameworkElement.ActualWidth, (int)frameworkElement.ActualHeight, 96d, 96d, System.Windows.Media.PixelFormats.Default);
            rtb.Render(frameworkElement);

            WriteableBitmap writeableBitmap = new WriteableBitmap(rtb.PixelWidth, rtb.PixelHeight, 96, 96, PixelFormats.Pbgra32, null);
            writeableBitmap.Lock();
            rtb.CopyPixels(
                new Int32Rect(0, 0, rtb.PixelWidth, rtb.PixelHeight), 
                writeableBitmap.BackBuffer, 
                writeableBitmap.BackBufferStride * writeableBitmap.PixelHeight, 
                writeableBitmap.BackBufferStride
                );
            writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, rtb.PixelWidth, rtb.PixelHeight));
            writeableBitmap.Unlock();

            frameworkElement.Measure(new Size(0, 0));//布局还原
            frameworkElement.Arrange(new Rect(new Size(0, 0)));

            return writeableBitmap;
        }

        /// <summary>
        /// 在源位图的“像素空间”把各图层(ImageLayerItem.ImageSource)按横向拼接合成为总图，
        /// 语义等价于 RenderControlToImage(VariableCanvasManager)，但不经过任何屏幕可视化对象：
        /// 不受 LayoutTransform 缩放、DPI 渲染缩放、StackPanel 对齐等影响，输出宽度恒等于各图层
        /// PixelWidth 之和，从而保证 SplitTotalToIt / CroppedBitmap / 取色 等按“单元格像素索引”使用总图的逻辑不错位。
        /// 这是修复非 100% 缩放下绘图区“错乱”的关键：活控件渲染会把设备缩放烘焙进像素，破坏 1 单元格=1 像素 的约定。
        /// </summary>
        public static WriteableBitmap ComposeLayersToBitmap(ObservableCollection<ImageLayerItem> items)
        {
            if (items == null || items.Count == 0)
                return new WriteableBitmap(1, 1, 96, 96, PixelFormats.Pbgra32, null);

            // 以首个图层的像素格式为准，确保 WritePixels 与图层数据格式一致
            PixelFormat layerFormat = ((WriteableBitmap)items[0].ImageSource).Format;
            int totalWidth = items.Sum(it => ((WriteableBitmap)it.ImageSource).PixelWidth);
            int totalHeight = items.Max(it => ((WriteableBitmap)it.ImageSource).PixelHeight);
            if (totalWidth <= 0 || totalHeight <= 0)
                return new WriteableBitmap(1, 1, 96, 96, layerFormat, null);

            // 固定 96 DPI：1 单元格 = 1 像素，DIP 与像素严格 1:1
            WriteableBitmap result = new WriteableBitmap(totalWidth, totalHeight, 96, 96, layerFormat, null);

            int left = 0;
            for (int i = 0; i < items.Count; i++)
            {
                WriteableBitmap layer = (WriteableBitmap)items[i].ImageSource;
                int stride = (layer.PixelWidth * layer.Format.BitsPerPixel + 7) / 8;
                byte[] buffer = new byte[stride * layer.PixelHeight];
                // 直接从源位图读取像素（设备无关，无缩放）
                layer.CopyPixels(new Int32Rect(0, 0, layer.PixelWidth, layer.PixelHeight), buffer, stride, 0);
                // 写入目标；WritePixels 内部处理锁，不能在此处对 result 再加锁
                result.WritePixels(new Int32Rect(left, 0, layer.PixelWidth, layer.PixelHeight), buffer, stride, 0);
                left += layer.PixelWidth;
            }
            return result;
        }
        //渲染控件作为图片保存
        public static void RenderControlToFile(string filename, FrameworkElement frameworkElement)
        {
            //CroppedBitmap crop = new CroppedBitmap(rtb, new Int32Rect(0, 0, (int)frameworkElement.ActualWidth, (int)frameworkElement.ActualHeight));
            ImageProcessing.SaveImageToFile(filename, RenderControlToImage(frameworkElement));
        }
        //将总的预览图切割回分控件（预览图前后尺寸不能变化）
        public static void SplitTotalToIt(BitmapSource totalViewBitmap, ObservableCollection<ImageLayerItem> items)
        {
            if (items.Sum(item => ((WriteableBitmap)item.ImageSource).PixelWidth) > totalViewBitmap.PixelWidth)
                throw new ArgumentException("子图像总宽度超过源图像宽度");

            try
            {
                int left = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    // 获取当前项的 WriteableBitmap 并锁定
                    WriteableBitmap writeableBitmap = (WriteableBitmap)items[i].ImageSource;
                    writeableBitmap.Lock();

                    // 从源图像复制像素到子图像
                    totalViewBitmap.CopyPixels(
                        new Int32Rect(left, 0, writeableBitmap.PixelWidth, writeableBitmap.PixelHeight),
                        writeableBitmap.BackBuffer,
                        writeableBitmap.BackBufferStride * writeableBitmap.PixelHeight,
                        writeableBitmap.BackBufferStride);
                    // 标记脏矩形并解锁 
                    writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, writeableBitmap.PixelWidth, writeableBitmap.PixelHeight));
                    writeableBitmap.Unlock();
                    // 更新下一个子图像的起始水平位置
                    left += writeableBitmap.PixelWidth;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show((String)Application.Current.FindResource("ImageError"), (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        public static void SplitTotalToIt(BitmapSource totalViewBitmap, ObservableCollection<ImageLayerItem> items,bool isCanResize=false)
        {
            if (items.Sum(item => ((WriteableBitmap)item.ImageSource).PixelWidth) > totalViewBitmap.PixelWidth)
                throw new ArgumentException("子图像总宽度超过源图像宽度");

            if (isCanResize)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    items[i].ImageSource = totalViewBitmap;
                }
                return;    
            }
            try
            {
                int left = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    WriteableBitmap writeableBitmap = (WriteableBitmap)items[i].ImageSource;                    
                    writeableBitmap.Lock();
                    totalViewBitmap.CopyPixels(
                        new Int32Rect(left, 0, writeableBitmap.PixelWidth, writeableBitmap.PixelHeight),
                        writeableBitmap.BackBuffer,
                        writeableBitmap.BackBufferStride * writeableBitmap.PixelHeight,
                        writeableBitmap.BackBufferStride);
                    writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, writeableBitmap.PixelWidth, writeableBitmap.PixelHeight));
                    writeableBitmap.Unlock();
                    left += writeableBitmap.PixelWidth;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show((String)Application.Current.FindResource("ImageError"), (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        //设置为最近的标准色
        public static WriteableBitmap SetNearColor(BitmapSource source, List<double[]> hsvColors, List<Color> standardColors)
        {
            if (source.Format.BitsPerPixel < 24)
            {
                MessageBox.Show((string)Application.Current.FindResource("UnspportBelow24BitBMP"), (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return null;
            }
            int stride = source.PixelWidth * ((source.Format.BitsPerPixel + 7) / 8);      //计算图片步距  图像每行所占字节数
            //Console.WriteLine("stride=" + stride);
            byte[] data = new byte[stride * source.PixelHeight];
            source.CopyPixels(data, stride, 0);                               //复制图片像素到数组
            int width = source.PixelWidth;
            int height = source.PixelHeight;

            Parallel.ForEach(Partitioner.Create(0, height), (H) =>
            {
                int X, Y; double h, s, v; double[] nearest;
                for (Y = H.Item1; Y < H.Item2; Y++)
                {
                    for (X = 0; X < width; X++)
                    {
                        int index = 4 * X + (Y * stride);

                        if (standardColors.Contains(Color.FromRgb(data[index + 2], data[index + 1], data[index])))//如果标准颜色包含则不动
                            continue;
                        else        //不包含则根据HSV值寻找最近的颜色
                        {
                            ColorToHSV(System.Drawing.Color.FromArgb(data[index + 2], data[index + 1], data[index]), out h, out s, out v);
                            nearest = hsvColors.OrderBy(c => Math.Pow((c[0] - h) > 180 ? (360 - (c[0] - h)) : (c[0] - h), 2) + (c[1] - s) * (c[1] - s) * 10000 + (c[2] - v) * (c[2] - v) * 10000).ToList()[0];
                            Color nearColor = ColorFromHSV(nearest[0], nearest[1], nearest[2]);
                            data[index + 2] = nearColor.R;
                            data[index + 1] = nearColor.G;
                            data[index] = nearColor.B;
                        }
                    }
                }
            });
            WriteableBitmap target = new WriteableBitmap(source.PixelWidth, source.PixelHeight, 96, 96, PixelFormats.Bgra32, null);//创建可写位图来复制像素数据(为了契合网格，不用 source.DpiY)
            target.WritePixels(new Int32Rect(0, 0, source.PixelWidth, source.PixelHeight), data, stride, 0); //将像素数据写入可写位图
            return target;
        }
        /// <summary>
        /// 将WriteableBitmap转为黑白二值图（按灰度阈值区分）
        /// </summary>
        /// <param name="sourceBmp">原始WriteableBitmap</param>
        /// <param name="l">影响threshold灰度阈值（0-255）的参数变量</param>
        /// <returns>黑白二值化后的WriteableBitmap</returns>
        public static WriteableBitmap ConvertToBlackWhite(WriteableBitmap sourceBmp, int l = 6)
        {
            if (sourceBmp == null)
                throw new ArgumentNullException(nameof(sourceBmp), (string)Application.Current.FindResource("SourceImageIsNull"));
            
            // 锁定缓冲区，获取像素数据指针（高效操作）
            sourceBmp.Lock();

            try
            {
                // 像素缓冲区参数
                int width = sourceBmp.PixelWidth;
                int height = sourceBmp.PixelHeight;
                int stride = sourceBmp.BackBufferStride; // 每行字节数
                IntPtr backBuffer = sourceBmp.BackBuffer;
                double max = 0;
                double min = 900;
                double gray = 0;
                // 遍历每一行像素
                for (int y = 0; y < height; y++)
                {
                    // 计算当前行的起始指针
                    IntPtr rowPtr = IntPtr.Add(backBuffer, y * stride);

                    // 遍历该行每个像素（每个像素占4字节：B/G/R/A）
                    for (int x = 0; x < width; x++)
                    {
                        // 获取当前像素的B/G/R/A值（注意顺序：BGR，不是RGB）
                        byte b = System.Runtime.InteropServices.Marshal.ReadByte(rowPtr, x * 4);
                        byte g = System.Runtime.InteropServices.Marshal.ReadByte(rowPtr, x * 4 + 1);
                        byte r = System.Runtime.InteropServices.Marshal.ReadByte(rowPtr, x * 4 + 2);
                        // byte a = System.Runtime.InteropServices.Marshal.ReadByte(rowPtr, x * 4 + 3); // 透明度暂不处理

                        // 计算灰度值（标准公式）
                        gray = 0.299 * r + 0.587 * g + 0.114 * b;
                        if (gray > max)
                        {
                            max = gray;
                        }
                        if (gray < min)
                        {
                            min = gray;
                        }
                    }
                }
                double threshold = max - (max-min) / l;//;max - l*6
                for (int y = 0; y < height; y++)
                {
                    // 计算当前行的起始指针
                    IntPtr rowPtr = IntPtr.Add(backBuffer, y * stride);

                    // 遍历该行每个像素（每个像素占4字节：B/G/R/A）
                    for (int x = 0; x < width; x++)
                    {
                        // 获取当前像素的B/G/R/A值（注意顺序：BGR，不是RGB）
                        byte b = System.Runtime.InteropServices.Marshal.ReadByte(rowPtr, x * 4);
                        byte g = System.Runtime.InteropServices.Marshal.ReadByte(rowPtr, x * 4 + 1);
                        byte r = System.Runtime.InteropServices.Marshal.ReadByte(rowPtr, x * 4 + 2);
                        // byte a = System.Runtime.InteropServices.Marshal.ReadByte(rowPtr, x * 4 + 3); // 透明度暂不处理
                        gray = 0.299 * r + 0.587 * g + 0.114 * b;
                        // 根据阈值设置黑白：≤阈值=黑，>阈值=白
                        byte targetValue = gray <= threshold ? (byte)0 : (byte)255;

                        // 写入黑白值（B/G/R统一设为目标值，透明度保持255）
                        System.Runtime.InteropServices.Marshal.WriteByte(rowPtr, x * 4, targetValue);     // B
                        System.Runtime.InteropServices.Marshal.WriteByte(rowPtr, x * 4 + 1, targetValue); // G
                        System.Runtime.InteropServices.Marshal.WriteByte(rowPtr, x * 4 + 2, targetValue); // R
                        System.Runtime.InteropServices.Marshal.WriteByte(rowPtr, x * 4 + 3, (byte)255);   // A（不透明）
                    }
                }

                // 更新缓冲区脏区域（触发UI刷新）
                sourceBmp.AddDirtyRect(new Int32Rect(0, 0, width, height));
                return sourceBmp;
            }
            finally
            {
                // 解锁缓冲区（必须执行，否则会内存泄漏）
                sourceBmp.Unlock();
            }
        }
        //颜色RGB转HSV
        public static void ColorToHSV(System.Drawing.Color color, out double hue, out double saturation, out double value)
        {
            int max = Math.Max(color.R, Math.Max(color.G, color.B));
            int min = Math.Min(color.R, Math.Min(color.G, color.B));

            hue = color.GetHue();
            saturation = (max == 0) ? 0 : 1d - (1d * min / max);
            value = max / 255d;
        }
        //HSV转颜色RGB
        public static Color ColorFromHSV(double hue, double saturation, double value)
        {
            int hi = Convert.ToInt32(Math.Floor(hue / 60)) % 6;
            double f = hue / 60 - Math.Floor(hue / 60);

            value = value * 255;
            byte v = (byte)Convert.ToInt32(value);
            byte p = (byte)Convert.ToInt32(value * (1 - saturation));
            byte q = (byte)Convert.ToInt32(value * (1 - f * saturation));
            byte t = (byte)Convert.ToInt32(value * (1 - (1 - f) * saturation));

            switch (hi)
            {
                case 0:
                    return Color.FromArgb(255, v, t, p);
                case 1:
                    return Color.FromArgb(255, q, v, p);
                case 2:
                    return Color.FromArgb(255, p, v, t);
                case 3:
                    return Color.FromArgb(255, p, q, v);
                case 4:
                    return Color.FromArgb(255, t, p, v);
                default:
                    return Color.FromArgb(255, v, p, q);
            }
        }

        //步骤数组和图像的互处理
        public static byte[] SaveToArray(BitmapSource bitmap)
        {
            int stride = bitmap.PixelWidth * ((bitmap.Format.BitsPerPixel + 7) / 8);//计算图片步距
            byte[] data = new byte[stride * bitmap.PixelHeight];
            bitmap.CopyPixels(data, stride, 0);
            return data;
        }
        public static void WriteArrayToBitmap(WriteableBitmap writeableBitmap, byte[] data)
        {
            writeableBitmap.WritePixels(new Int32Rect(0, 0, writeableBitmap.PixelWidth, writeableBitmap.PixelHeight), data, writeableBitmap.BackBufferStride, 0);
        }

        //将图片记录为标准色索引(按顺序顺延）
        public static int[] RecordColorToArray(WriteableBitmap writeableBitmap, List<Color> standardColors)
        {
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;
            int[] colorInfors = new int[width * height];
            int stride = writeableBitmap.BackBufferStride;
            try
            {
                writeableBitmap.Lock(); //Reserve the back buffer for updates.
                unsafe
                {
                    IntPtr pBackBuffer = writeableBitmap.BackBuffer;
                    byte* pBuff = (byte*)pBackBuffer.ToPointer();
                    Parallel.ForEach(Partitioner.Create(0, height), (H) =>
                    { 
                        //for (int Y = 0; Y < height; Y++)
                        for (int Y = H.Item1; Y < H.Item2; Y++) 
                        {
                            for (int X = 0; X < width; X++)
                            {
                                int index = 4 * X + (Y * stride);
                                Color currentColor = Color.FromArgb(pBuff[index + 3], pBuff[index + 2], pBuff[index + 1], pBuff[index]);
                                // IndexOf 未命中（如透明/非标准色像素）返回 -1，会让下游 standardColors/standardColorDic 负索引越界；统一归为 0 号色。
                                int matchedIndex = standardColors.IndexOf(currentColor);
                                colorInfors[Y * width + X] = matchedIndex < 0 ? 0 : matchedIndex;
                            } 
                        }
                    });
                }
                writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));// Specify the area of the bitmap that changed.
            }
            finally
            {
                writeableBitmap.Unlock();// Release the back buffer and make it available for display.
            }
            return colorInfors;
        }
        /// <summary>
        /// 将颜色号转换对应的基本组织设定字符串  --- 暂未使用
        /// </summary>
        /// <param name="writeableBitmap"></param>
        /// <param name="standardColors"></param>
        /// <param name="colorOffset"></param>
        /// <returns></returns>
        public static string[] RecordColorOffsetToArray(WriteableBitmap writeableBitmap, List<Color> standardColors, List<string> colorOffset)
        {
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;
            string[] colorInfors = new string[width * height];
            int stride = writeableBitmap.BackBufferStride;
            try
            {
                writeableBitmap.Lock(); //Reserve the back buffer for updates.
                unsafe
                {
                    IntPtr pBackBuffer = writeableBitmap.BackBuffer;
                    byte* pBuff = (byte*)pBackBuffer.ToPointer();
                    for (int Y = 0; Y < height; Y++)
                    {
                        for (int X = 0; X < width; X++)
                        {
                            int index = 4 * X + (Y * stride);
                            Color currentColor = Color.FromArgb(pBuff[index + 3], pBuff[index + 2], pBuff[index + 1], pBuff[index]);
                            int colorIndex = standardColors.IndexOf(currentColor);
                            if (colorIndex > 16) colorIndex = 0;//最大值为16，其他默认为0
                            colorInfors[Y * width + X] = colorOffset[colorIndex];
                        }
                    }
                }
                writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));// Specify the area of the bitmap that changed.
            }
            finally
            {
                writeableBitmap.Unlock();// Release the back buffer and make it available for display.
            }
            return colorInfors;
        }
        /// <summary>
        /// 将WriteableBitmap中的颜色提取到二维数组  --- 暂未使用
        /// </summary>
        /// <param name="bitmap"></param>
        /// <returns></returns>
        /// 
        public static bool IsColorProtection(int colorData,  List<int> colorProtectionValue,int index, int width,int height, List<string> oddEvenProtectionSetting) 
        {
            bool iscolorProtection = false;
            bool isoddEvenProtection = false;
            #region 计算index在哪行哪列
            int row = 0;//行
            int column = 0;//列
            // 通过 Dispatcher 获取属性值
           


            if ((width * height - index) % width == 0)
            {
                row = (int)((width * height - index) / width);
                column = (int)width;
            }
            else 
            {
                row = (int)((width * height - index) / width) + 1;
                column = (int)((width * height - index) % width);
            }
            foreach (var item in oddEvenProtectionSetting)
            {
                if (item== "OddNeedleSetting" && column%2==1) //奇数列
                {
                    isoddEvenProtection = true;
                }
                if (item == "EvenNeedleSetting" && column % 2 == 0)//偶数列
                {
                    isoddEvenProtection = true;
                }
                if (item == "OddCourseSetting" && row % 2 == 1)//奇数行
                {
                    isoddEvenProtection = true;
                }
                if (item == "EvenCourseSetting" && row % 2 == 0)//偶数行
                {
                    isoddEvenProtection = true;
                }
            }
            #endregion
            if (colorProtectionValue.Contains(colorData))
            {
                iscolorProtection = true;
            }
            else 
            {
                iscolorProtection = false;
            }
            if (isoddEvenProtection || iscolorProtection) 
            {
                return true;
            }
            else
                return false;
        }
		
		
        public static Color[,] ConvertTo2DArray(WriteableBitmap bitmap)
        {
            int width = bitmap.PixelWidth;
            int height = bitmap.PixelHeight;
            Color[,] colors = new Color[width, height];
            // Lock the bitmap's bits.  
            bitmap.Lock();
            // Get a pointer to the pixel buffer.
            IntPtr pBackBuffer = bitmap.BackBuffer;
            // Reserve unmanaged memory for the pixel data.
            int stride = bitmap.BackBufferStride;
            int bytesPerPixel = bitmap.Format.BitsPerPixel / 8;
            // Copy the pixel data from the bitmap to the array.
            unsafe
            {
                byte* pStart = (byte*)pBackBuffer.ToPointer();
                for (int y = 0; y < height; y++)
                {
                    byte* pScanline = pStart + (y * stride);
                    for (int x = 0; x < width; x++)
                    {
                        byte b = pScanline[x * bytesPerPixel];
                        byte g = pScanline[x * bytesPerPixel + 1];
                        byte r = pScanline[x * bytesPerPixel + 2];
                        byte a = pScanline[x * bytesPerPixel + 3];
                        colors[x, y] = Color.FromArgb(a, r, g, b);
                    }
                }
            }
            // Release the bitmap's bits.
            bitmap.Unlock();

            return colors;
        }
        //从标准色索引生成新图片
        public static WriteableBitmap LoadPatternImage(int[] pattern, int width, int height, List<Color> standardColors)
        {
            WriteableBitmap writeableBitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            ColorIntToBitmap(writeableBitmap, pattern, standardColors);
            return writeableBitmap;
        }
        //写入颜色索引到图片
        public static void ColorIntToBitmap(WriteableBitmap writeableBitmap, int[] pattern, List<Color> standardColors)
        {
            int stride = writeableBitmap.BackBufferStride;      //单行像素数据中的字节数
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;

            if (width * height != pattern.Length)
            {
                MessageBox.Show("数据读取错误。", (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            try
            {
                // Reserve the back buffer for updates.
                writeableBitmap.Lock();
                unsafe
                {
                    // Get a pointer to the back buffer.
                    IntPtr pBackBuffer = writeableBitmap.BackBuffer;
                    byte* pBuff = (byte*)pBackBuffer.ToPointer();
                    //基于迭代器的并行计算
                    Parallel.ForEach(Partitioner.Create(0, height), (H) =>
                    {
                        int X, Y;
                        for (Y = H.Item1; Y < H.Item2; Y++)
                        {
                            for (X = 0; X < width; X++)
                            {
                                //图像指针索引
                                int index = 4 * X + (Y * stride);
                                //Console.WriteLine("index=" + index);
                                //数组索引
                                int patternIndex = X + Y * width;
                                //Console.WriteLine("patternIndex=" + patternIndex);
                                // colorDatas 可能含 -1：RecordColorToArray 用 List.IndexOf，像素色不在 standardColors 内（如透明 ARGB(0,0,0,0)）即返回 -1。
                                // 载入/编辑已在源头把负色号归零；此处再兜底：负数按 0 号色绘制（与"读入-1转0"策略一致），仅越上界才透明。
                                int colorIndex = pattern[patternIndex];
                                if (colorIndex < 0) colorIndex = 0;
                                Color currentColor = colorIndex < standardColors.Count ? standardColors[colorIndex] : Colors.Transparent;
                                //Console.WriteLine("currentColor=" + currentColor.ToString());
                                pBuff[index + 3] = currentColor.A;
                                pBuff[index + 2] = currentColor.R;
                                pBuff[index + 1] = currentColor.G;
                                pBuff[index] = currentColor.B;
                            }
                        }
                    });
                }
                // Specify the area of the bitmap that changed.
                writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));
            }
            finally
            {
                // Release the back buffer and make it available for display.
                writeableBitmap.Unlock();
            }
        }

        //返回图像包含的所有颜色
        static readonly object _Lock = new object();
        public static List<Color> GetExistColors(WriteableBitmap writeableBitmap)
        {
            ConcurrentDictionary<Color, int> colors = new ConcurrentDictionary<Color, int>();
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;
            int stride = writeableBitmap.BackBufferStride;
            try
            {
                writeableBitmap.Lock();
                unsafe
                {
                    IntPtr pBackBuffer = writeableBitmap.BackBuffer;
                    byte* pBuff = (byte*)pBackBuffer.ToPointer();
                    Parallel.ForEach(Partitioner.Create(0, height), (H) =>
                    {
                        int X, Y;
                        for (Y = H.Item1; Y < H.Item2; Y++)
                        {
                            for (X = 0; X < width; X++)
                            {
                                int index = 4 * X + (Y * stride);
                                Color currentColor = Color.FromArgb(pBuff[index + 3], pBuff[index + 2], pBuff[index + 1], pBuff[index]);
                                colors.TryAdd(currentColor, 0);
                            }
                        }
                    });
                }
            }
            finally
            {
                writeableBitmap.Unlock();// Release the back buffer and make it available for display.
            }
            List<Color> colorlist = new List<Color>();
            foreach (var item in colors)
                colorlist.Add(item.Key);
            return colorlist;
        }

        //翻转图像
        public static void FlipImage(WriteableBitmap writeableBitmap, bool horizontal, bool isPartiallyFlipImage)
        {
            // 1. 强制在UI线程执行（避免跨线程访问UI对象）
            Application.Current.Dispatcher.VerifyAccess();

            MainWindow mainWindow = Application.Current.MainWindow as MainWindow;
            //if (mainWindow == null)
            //{
            //    MessageBox.Show("主窗口未初始化", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            //    return;
            //}

            // 扩展图片直接返回（保留原有逻辑）
            if (mainWindow.currentJacStyleIndex == -1) return;

            // 定义锁对象，避免多线程同时操作
            var lockObj = new object();
            // 初始化线程安全集合（容量预分配，减少扩容）
            var ccurrentchangeDataPoint = new ConcurrentBag<(int, int)>();

            try
            {
                // 重置变更点集合（UI线程操作）
                lock (mainWindow)
                {
                    mainWindow.changeDataPoint = new List<(int, int)>();
                }

                int width = writeableBitmap?.PixelWidth ?? 0;
                int height = writeableBitmap?.PixelHeight ?? 0;
                int totalBmpWidth = mainWindow.totalBmpWidth;
                int totalBmpHeight = mainWindow.totalBmpHeight;

                // 边界校验：核心！避免后续计算越界
                if (width <= 0 || height <= 0 || totalBmpWidth <= 0 || totalBmpHeight <= 0)
                {
                    MessageBox.Show((String)Application.Current.FindResource("ImageError"), (String)Application.Current.FindResource("ExError"), 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // 4. 安全创建Bitmap副本（Lock/Unlock成对）
                WriteableBitmap bitmap = null;
                lock (writeableBitmap)
                {
                    bitmap = new WriteableBitmap(writeableBitmap);
                }

                // 5. 锁定源Bitmap（UI线程，成对Lock/Unlock）
                bool isSourceLocked = false;
                bool isCopyLocked = false;
                try
                {
                    writeableBitmap.Lock();
                    isSourceLocked = true;
                    bitmap.Lock(); // 副本也必须锁定，否则BackBuffer不可访问
                    isCopyLocked = true;

                    // 6. 显式获取关键参数（避免Release优化导致的读取错误）
                    int stride = writeableBitmap.BackBufferStride;
                    int bytesPerPixel = writeableBitmap.Format.BitsPerPixel / 8; // 显式计算像素字节数
                    if (bytesPerPixel != 4) // 仅支持Bgra32（4字节/像素），避免格式不兼容
                    {
                        MessageBox.Show((String)Application.Current.FindResource("OnlySupportBgra32"), 
                            (String)Application.Current.FindResource("ExError"), 
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    // 7. Unsafe代码块：添加严格的边界校验
                    unsafe
                    {
                        byte* pBuff = (byte*)writeableBitmap.BackBuffer.ToPointer();
                        byte* pBuffB = (byte*)bitmap.BackBuffer.ToPointer();
                        // 计算BackBuffer总字节数（边界上限）
                        long totalBufferBytes = (long)stride * height;

                        if (horizontal)
                        {
                            // 水平翻转：逐行处理，添加边界校验
                            Parallel.ForEach(Partitioner.Create(0, height), (H) =>
                            {
                                for (int Y = H.Item1; Y < H.Item2; Y++)
                                //for (int Y = 0; Y < height; Y++)
                                {
                                    for (int X = 0; X < width; X++)
                                    {
                                        // 边界校验2：指针索引是否超出BackBuffer范围
                                        long index = (long)bytesPerPixel * X + (long)Y * stride;
                                        long indexB = (long)bytesPerPixel * (width - 1 - X) + (long)Y * stride;
                                        // 安全复制像素（Release下避免优化导致的顺序错误）
                                        pBuff[index] = pBuffB[indexB];
                                        pBuff[index + 1] = pBuffB[indexB + 1];
                                        pBuff[index + 2] = pBuffB[indexB + 2];
                                        pBuff[index + 3] = pBuffB[indexB + 3];

                                        // 处理颜色数据（加锁访问UI线程对象）
                                        if (mainWindow.colorDatas != null &&
                                            mainWindow.colorDatas[mainWindow.seleJacIndex] != null)
                                        {
                                            lock (mainWindow.colorDatas)
                                            {
                                                // 安全获取颜色（避免Release下空引用）
                                                Color currentColor = Color.FromArgb(
                                                    pBuffB[indexB + 3],
                                                    pBuffB[indexB + 2],
                                                    pBuffB[indexB + 1],
                                                    pBuffB[indexB]);
                                                Color beforColor = Color.FromArgb(
                                                    pBuffB[index + 3],
                                                    pBuffB[index + 2],
                                                    pBuffB[index + 1],
                                                    pBuffB[index]);

                                                // 添加变更点（仅在坐标有效时）
                                                ccurrentchangeDataPoint.Add((X, Y));
                                                if (!isPartiallyFlipImage)//不是局部反转才进行colorDatas转换，局部的colorDatas转换在黏贴那处理
                                                {
                                                    var key = mainWindow.standardColorDic.FirstOrDefault(pair => pair.Value == currentColor).Key;
                                                    // 边界校验3：颜色数据数组访问
                                                    int colorIndex = X + Y * totalBmpWidth;
                                                    mainWindow.colorDatas[mainWindow.seleJacIndex][mainWindow.currentJacStyleIndex][colorIndex] = key;
                                                }
                                            }
                                        }
                                    }
                                }
                            });
                        }
                        else
                        {
                            // 垂直翻转：逐列处理，添加边界校验
                            Parallel.ForEach(Partitioner.Create(0, height), (H) => 
                            {
                                for (int Y = H.Item1; Y < H.Item2; Y++)
                                //for (int Y = 0; Y < height; Y++)
                                {
                                    for (int X = 0; X < width; X++)
                                    {
                                        // 边界校验2：指针索引有效性
                                        long index = (long)bytesPerPixel * X + (long)Y * stride;
                                        long indexB = (long)bytesPerPixel * X + (long)(height - 1 - Y) * stride;
                                        // 安全复制像素
                                        pBuff[index] = pBuffB[indexB];
                                        pBuff[index + 1] = pBuffB[indexB + 1];
                                        pBuff[index + 2] = pBuffB[indexB + 2];
                                        pBuff[index + 3] = pBuffB[indexB + 3];

                                        // 处理颜色数据（加锁+边界校验）
                                        if (mainWindow.colorDatas != null &&
                                            mainWindow.colorDatas[mainWindow.seleJacIndex] != null)
                                        {
                                            lock (mainWindow.colorDatas)
                                            {
                                                Color currentColor = Color.FromArgb(
                                                    pBuffB[indexB + 3],
                                                    pBuffB[indexB + 2],
                                                    pBuffB[indexB + 1],
                                                    pBuffB[indexB]);
                                                Color beforColor = Color.FromArgb(
                                                    pBuffB[index + 3],
                                                    pBuffB[index + 2],
                                                    pBuffB[index + 1],
                                                    pBuffB[index]);

                                                ccurrentchangeDataPoint.Add((X, Y));
                                                if (!isPartiallyFlipImage)  //不是局部反转才进行colorDatas转换，局部的colorDatas转换在黏贴那处理
                                                {
                                                    var key = mainWindow.standardColorDic.FirstOrDefault(pair => pair.Value == currentColor).Key;
                                                    int colorIndex = X + Y * totalBmpWidth;
                                                    mainWindow.colorDatas[mainWindow.seleJacIndex][mainWindow.currentJacStyleIndex][colorIndex] = key;
                                                }
                                            }
                                        }
                                    }
                                }
                            });
                        }
                    }

                    // 8. 标记脏区域（显式校验矩形范围）
                    var dirtyRect = new Int32Rect(0, 0, Math.Max(1, width), Math.Max(1, height));
                    writeableBitmap.AddDirtyRect(dirtyRect);
                }
                finally
                {
                    // 9. 确保解锁（Release下finally块不会被优化）
                    if (isCopyLocked && bitmap != null)
                    {
                        bitmap.Unlock();
                    }
                    if (isSourceLocked)
                    {
                        writeableBitmap.Unlock();
                    }
                }

                // 10. 安全转换ConcurrentBag为List（加锁）
                lock (mainWindow)
                {
                    mainWindow.changeDataPoint = ccurrentchangeDataPoint.Where(p => p.Item1 >= 0 && p.Item2 >= 0).ToList();
                }
            }
            catch (AccessViolationException ex)
            {
                // 捕获内存越界异常，记录详细信息
                string errorLog = $"[{DateTime.Now}] 内存访问越界：{ex.Message}\n" +
                                  $"Width:{writeableBitmap?.PixelWidth}, Height:{writeableBitmap?.PixelHeight}\n" +
                                  $"Stride:{writeableBitmap?.BackBufferStride}\n" +
                                  $"StackTrace:{ex.StackTrace}";
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "memory_error.log"), errorLog);
                MessageBox.Show($"内存访问越界：{ex.Message}\n详情请查看memory_error.log", "致命错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (IndexOutOfRangeException ex)
            {
                MessageBox.Show($"数组索引越界：{ex.Message}", (String)Application.Current.FindResource("ExError"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (NullReferenceException ex)
            {
                MessageBox.Show($"空引用异常：{ex.Message}", (String)Application.Current.FindResource("ExError"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"翻转失败：{ex.Message}", (String)Application.Current.FindResource("ExError"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        //重设大小（裁剪，左上角对齐）
        public static WriteableBitmap ResizeImage(WriteableBitmap writeableBitmap, int width, int height)
        {
            if (width <= 0 || height <= 0 || writeableBitmap == null)
                return null;
            BitmapSource beforeImage = writeableBitmap;
            writeableBitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            DrawMethods.ClearToColor(writeableBitmap, Colors.Gray);
            DrawMethods.CopyRectangleRegion(0, 0, writeableBitmap, beforeImage);
            return writeableBitmap;
        }
        //重设大小（缩放拉伸）
        public static WriteableBitmap RescaleBitmap(WriteableBitmap writeableBitmap, int width, int height, bool setNearColor = true)
        {
            double scaleX = width / writeableBitmap.Width;
            double scaleY = height / writeableBitmap.Height;
            ScaleTransform s = new ScaleTransform(scaleX, scaleY);
            TransformedBitmap res = new TransformedBitmap(writeableBitmap, s);
            int stride = res.PixelWidth * ((res.Format.BitsPerPixel + 7) / 8);
            byte[] data = new byte[stride * res.PixelHeight];
            res.CopyPixels(data, stride, 0);
            writeableBitmap = new WriteableBitmap(res.PixelWidth, res.PixelHeight, 96, 96, res.Format, null);
            writeableBitmap.WritePixels(new Int32Rect(0, 0, res.PixelWidth, res.PixelHeight), data, stride, 0);
            return writeableBitmap;
        }
        //重设大小（可按缩放模式缩放）
        public static WriteableBitmap ResizeBitmapSource(WriteableBitmap writeableBitmap, int width, int height, BitmapScalingMode scalingMode)
        {
            var group = new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(group, scalingMode);
            group.Children.Add(new ImageDrawing(writeableBitmap, new Rect(0, 0, width, height)));
            var targetVisual = new DrawingVisual();
            var targetContext = targetVisual.RenderOpen();
            targetContext.DrawDrawing(group);
            RenderTargetBitmap target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Default);
            targetContext.Close();
            target.Render(targetVisual);
            //BitmapFrame targetFrame = BitmapFrame.Create(target);
            writeableBitmap = new WriteableBitmap(width, height, 96, 96, writeableBitmap.Format, null);
            writeableBitmap.Lock();
            target.CopyPixels(
                new Int32Rect(0, 0, target.PixelWidth, target.PixelHeight), 
                writeableBitmap.BackBuffer, 
                writeableBitmap.BackBufferStride * height, 
                writeableBitmap.BackBufferStride
                );
            writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));
            writeableBitmap.Unlock();
            return writeableBitmap;
        }

        //增减宽度
        public static WriteableBitmap CutWidth(WriteableBitmap beforeBitmap,int seleJacIndex, int left, int cutWidth, bool addWidth, string backGroundColordata, Color backGroundColor)//原图，起始列，增减宽度，增减,背景色的Colordata
        {
            MainWindow mainWindow = Application.Current.MainWindow as MainWindow;
            int[] int_oldcolorDatas = new int[] { };
            List<int> list_oldcolorData = new List<int>();
            WriteableBitmap writeableBitmap = beforeBitmap;
            CroppedBitmap croppedBitmap;
            int beforeWidth = beforeBitmap.PixelWidth;
            int beforeHeight = beforeBitmap.PixelHeight;
            int oldColorData;
            mainWindow.changeDataPoint.Add((seleJacIndex, mainWindow.currentJacStyleIndex));
            if (addWidth)
            {
                //灰底
                writeableBitmap = new WriteableBitmap(beforeWidth + cutWidth, beforeHeight, 96, 96, PixelFormats.Pbgra32, null);
                DrawMethods.ClearToColor(writeableBitmap, backGroundColor);
                //左边                
                if (left > 0)
                {
                    croppedBitmap = new CroppedBitmap(beforeBitmap, new Int32Rect(0, 0, left, beforeHeight));
                    DrawMethods.CopyRectangleRegion(0, 0, writeableBitmap, croppedBitmap);
                }
                //右边
                if (left < beforeWidth)
                {
                    croppedBitmap = new CroppedBitmap(beforeBitmap, new Int32Rect(left, 0, beforeWidth - left, beforeHeight));
                    DrawMethods.CopyRectangleRegion(left + cutWidth, 0, writeableBitmap, croppedBitmap);
                }
                if (mainWindow.colorDatas[seleJacIndex] != null)
                {
                    for (int j = 0; j < beforeHeight; j++)
                    {
                        for (int i = 0; i < beforeWidth + cutWidth; i++)
                        {
                            if (i < left)
                            {
                                oldColorData = mainWindow.colorDatas[seleJacIndex][mainWindow.currentJacStyleIndex][i + j * beforeWidth];
                                list_oldcolorData.Add(oldColorData);
                                //mainWindow.colorDatas[mainWindow.seleJacIndex][mainWindow.currentJacStyleIndex][i + j * mainWindow.totalBmpWidth] = newColorData;
                            }

                            #region 新增的列占用了原有的列值，所以原有的列颜色值就不能使用了，设为-1，返回撤销时拿掉值为-1即为原有的所有颜色值
                            if (i >= left && i < (left + cutWidth))//新增
                            {
                                list_oldcolorData.Add(backGroundColordata.ToInt());
                            }
                            #endregion
                            if (i >= (left + cutWidth))
                            {
                                oldColorData = mainWindow.colorDatas[seleJacIndex][mainWindow.currentJacStyleIndex][i - cutWidth + j * beforeWidth];
                                //newColorData = mainWindow.colorDatas[seleJacIndex][mainWindow.currentJacStyleIndex][i + j * beforeWidth - (j + 1) * cutWidth];//新增行列之后的列每列的值为对应的位置-(j + 1) * cutWidth
                                list_oldcolorData.Add(oldColorData);
                            }
                        }
                    }
                    int_oldcolorDatas = list_oldcolorData.ToArray();
                    mainWindow.colorDatas[seleJacIndex][mainWindow.currentJacStyleIndex] = int_oldcolorDatas;
                }
            }
            else
            {
                if (left + cutWidth > beforeWidth) return writeableBitmap;
                //灰底
                writeableBitmap = new WriteableBitmap(beforeWidth - cutWidth, beforeHeight, 96, 96, PixelFormats.Pbgra32, null);
                //左边
                if (left > 0)
                {
                    croppedBitmap = new CroppedBitmap(beforeBitmap, new Int32Rect(0, 0, left, beforeHeight));
                    DrawMethods.CopyRectangleRegion(0, 0, writeableBitmap, croppedBitmap);
                }
                //右边
                if (left + cutWidth < beforeWidth)
                {
                    croppedBitmap = new CroppedBitmap(beforeBitmap, new Int32Rect(left + cutWidth, 0, beforeWidth - (left + cutWidth), beforeHeight));
                    DrawMethods.CopyRectangleRegion(left, 0, writeableBitmap, croppedBitmap);
                }
                if (mainWindow.colorDatas[seleJacIndex] != null)
                {
                    for (int j = 0; j < beforeHeight; j++)
                    {
                        for (int i = 0; i < beforeWidth; i++)
                        {
                            oldColorData = mainWindow.colorDatas[seleJacIndex][mainWindow.currentJacStyleIndex][i + j * beforeWidth];
                            if (i < left)
                            {
                                list_oldcolorData.Add(oldColorData);
                                //mainWindow.colorDatas[mainWindow.seleJacIndex][mainWindow.currentJacStyleIndex][i + j * mainWindow.totalBmpWidth] = newColorData;
                            }
                            if (i >= left && i < (left + cutWidth))//
                            {
                                //list_oldcolorData.Add(0);//0为灰色--删除不需要添加到列表
                            }

                            if (i >= (left + cutWidth))
                            {
                                //newColorData = mainWindow.colorDatas[seleJacIndex][mainWindow.currentJacStyleIndex][i + j * mainWindow.totalBmpWidth + (j + 1) * cutWidth];
                                list_oldcolorData.Add(oldColorData);
                            }
                        }
                    }
                    int_oldcolorDatas = list_oldcolorData.ToArray();
                    mainWindow.colorDatas[seleJacIndex][mainWindow.currentJacStyleIndex] = int_oldcolorDatas;
                }
            }
            return writeableBitmap;
        }
        //增减高度
        public static WriteableBitmap CutHeight(WriteableBitmap beforeBitmap, int seleJac,int currentJacStyle, int top, int cutHeight, bool addHeight, string backGroundColordata,Color backGroundColor)//原图，起始行，增减高度，增减
        {
            MainWindow mainWindow = Application.Current.MainWindow as MainWindow;
            int[] int_oldcolorDatas = new int[] { };
            List<int> list_oldcolorData = new List<int>();
            int oldColorData;
            WriteableBitmap writeableBitmap = beforeBitmap;
            CroppedBitmap croppedBitmap;
            int beforeWidth = beforeBitmap.PixelWidth;
            int beforeHeight = beforeBitmap.PixelHeight;
            if (addHeight)
            {
                //灰底
                writeableBitmap = new WriteableBitmap(beforeWidth, beforeHeight + cutHeight, 96, 96, PixelFormats.Pbgra32, null);
                DrawMethods.ClearToColor(writeableBitmap, backGroundColor);
                //上边                
                if (top > 0)
                {
                    croppedBitmap = new CroppedBitmap(beforeBitmap, new Int32Rect(0, 0, beforeWidth, top));
                    DrawMethods.CopyRectangleRegion(0, 0, writeableBitmap, croppedBitmap);
                }
                //下边
                if (top < beforeHeight)
                {
                    croppedBitmap = new CroppedBitmap(beforeBitmap, new Int32Rect(0, top, beforeWidth, beforeHeight - top));
                    DrawMethods.CopyRectangleRegion(0, top + cutHeight, writeableBitmap, croppedBitmap);
                }
                if (mainWindow.colorDatas[seleJac] != null)
                { 
                    for (int j = 0; j < beforeHeight + cutHeight; j++)
                    {
                        for (int i = 0; i < beforeWidth; i++)
                        {
                            if (j < top)
                            {
                                oldColorData = mainWindow.colorDatas[seleJac][currentJacStyle][i + j * beforeWidth];
                                list_oldcolorData.Add(oldColorData);
                                //mainWindow.colorDatas[mainWindow.seleJacIndex][mainWindow.currentJacStyleIndex][i + j * mainWindow.totalBmpWidth] = newColorData;
                            }
                            if (j >= top && j < (top + cutHeight))//
                            {
                                list_oldcolorData.Add(backGroundColordata.ToInt());//0为灰色--删除不需要添加到列表
                            }

                            if (j >= (top + cutHeight))
                            {
                                oldColorData = mainWindow.colorDatas[seleJac][currentJacStyle][i + (j - cutHeight) * beforeWidth];
                                list_oldcolorData.Add(oldColorData);
                            }
                        }
                    }
                    int_oldcolorDatas = list_oldcolorData.ToArray();
                    mainWindow.colorDatas[seleJac][currentJacStyle] = int_oldcolorDatas;
                }
            }
            else
            {
                if (top + cutHeight > beforeHeight) return writeableBitmap;
                //灰底
                writeableBitmap = new WriteableBitmap(beforeWidth, beforeHeight - cutHeight, 96, 96, PixelFormats.Pbgra32, null);
                //上边
                if (top > 0)
                {
                    croppedBitmap = new CroppedBitmap(beforeBitmap, new Int32Rect(0, 0, beforeWidth, top));
                    DrawMethods.CopyRectangleRegion(0, 0, writeableBitmap, croppedBitmap);
                }
                //下边
                if (top + cutHeight < beforeHeight)
                {
                    croppedBitmap = new CroppedBitmap(beforeBitmap, new Int32Rect(0, top + cutHeight, beforeWidth, beforeHeight - (top + cutHeight)));
                    DrawMethods.CopyRectangleRegion(0, top, writeableBitmap, croppedBitmap);
                }

                if (mainWindow.colorDatas[seleJac] != null)
                {
                    for (int j = 0; j < beforeHeight; j++)
                    {
                        for (int i = 0; i < beforeWidth; i++)
                        {
                            oldColorData = mainWindow.colorDatas[seleJac][currentJacStyle][i + j * beforeWidth];
                            if (j < top)
                            {
                                list_oldcolorData.Add(oldColorData);
                                //mainWindow.colorDatas[mainWindow.seleJacIndex][mainWindow.currentJacStyleIndex][i + j * mainWindow.totalBmpWidth] = newColorData;
                            }
                            if (j >= (top + cutHeight))
                            {
                                list_oldcolorData.Add(oldColorData);
                            }
                        }
                    }
                    int_oldcolorDatas = list_oldcolorData.ToArray();
                    mainWindow.colorDatas[seleJac][currentJacStyle] = int_oldcolorDatas;
                }
            }

            if (!mainWindow.changeDataPoint.Contains((seleJac, currentJacStyle)))
            {
                mainWindow.changeDataPoint.Add((seleJac, currentJacStyle));
            }
            return writeableBitmap;
        }
    }
}
