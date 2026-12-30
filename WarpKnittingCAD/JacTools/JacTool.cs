using Microsoft.ML;
using Microsoft.ML.Data;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Accord.MachineLearning;


namespace WarpKnittingCAD.JacTools
{
    public static class JacTool
    {
        /// <summary>
        /// 将 ImageSource 转换为 WriteableBitmap
        /// </summary>
        /// <param name="imageSource">ImageSource</param>
        /// <returns>WriteableBitmap</returns>
        /// <exception cref="ArgumentNullException"></exception>
        public static WriteableBitmap ConvertToWriteableBitmap(this ImageSource imageSource)
        {
            if (imageSource == null)
                throw new ArgumentNullException(nameof(imageSource));

            // 创建一个 RenderTargetBitmap
            RenderTargetBitmap renderBitmap = new RenderTargetBitmap(
                (int)imageSource.Width,
                (int)imageSource.Height,
                96,
                96,
                PixelFormats.Pbgra32);

            // 创建一个 DrawingVisual 用于渲染 ImageSource
            DrawingVisual visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawImage(imageSource, new Rect(0, 0, imageSource.Width, imageSource.Height));
            }

            // 渲染 DrawingVisual 到 RenderTargetBitmap
            renderBitmap.Render(visual);

            // 创建一个新的 WriteableBitmap
            WriteableBitmap writeableBitmap = new WriteableBitmap(
                renderBitmap.PixelWidth,
                renderBitmap.PixelHeight,
                renderBitmap.DpiX,
                renderBitmap.DpiY,
                renderBitmap.Format,
                null);

            // 锁定位图的后台缓冲区
            writeableBitmap.Lock();

            // 获取后台缓冲区指针
            IntPtr targetPtr = writeableBitmap.BackBuffer;
            int stride = writeableBitmap.BackBufferStride;

            // 获取 RenderTargetBitmap 的像素数据
            byte[] pixels = new byte[renderBitmap.PixelHeight * stride];
            renderBitmap.CopyPixels(pixels, stride, 0);

            // 将像素数据复制到 WriteableBitmap
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, targetPtr, pixels.Length);

            // 解锁位图的后台缓冲区
            writeableBitmap.AddDirtyRect(new Int32Rect(0, 0, renderBitmap.PixelWidth, renderBitmap.PixelHeight));
            writeableBitmap.Unlock();

            return writeableBitmap;
        }

        public static WriteableBitmap SetNearColor(BitmapSource source, List<double[]> hsvColors, List<Color> standardColors)
        {
            if (source.Format.BitsPerPixel < 24)
            {
                MessageBox.Show("不支持低于24位的位图。", (string)Application.Current.FindResource("Error"), 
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
                        //Console.WriteLine("index=" + index);
                        //Console.WriteLine("X=" + X);
                        //Console.WriteLine("Y=" + Y);

                        if (standardColors.Contains(Color.FromRgb(data[index + 2], data[index + 1], data[index])))//如果标准颜色包含则不动
                            continue;
                        else        //不包含则根据HSV值寻找最近的颜色
                        {
                            ImageProcessing.ColorToHSV(System.Drawing.Color.FromArgb(data[index + 2], data[index + 1], data[index]), out h, out s, out v);
                            nearest = hsvColors.OrderBy(c => Math.Pow((c[0] - h) > 180 ? (360 - (c[0] - h)) : (c[0] - h), 2) + (c[1] - s) * (c[1] - s) * 10000 + (c[2] - v) * (c[2] - v) * 10000).ToList()[0];
                            Color nearColor = ImageProcessing.ColorFromHSV(nearest[0], nearest[1], nearest[2]);
                            data[index + 2] = nearColor.R;
                            data[index + 1] = nearColor.G;
                            data[index] = nearColor.B;
                        }
                    }
                }
            });
            WriteableBitmap target = new WriteableBitmap(source.PixelWidth, source.PixelHeight, 96, 96, source.Format, null);//创建可写位图来复制像素数据(为了契合网格，不用 source.DpiY)
            target.WritePixels(new Int32Rect(0, 0, source.PixelWidth, source.PixelHeight), data, stride, 0); //将像素数据写入可写位图
            return target;
        }

        public static System.Drawing.Bitmap SetNearColorClustering(System.Drawing.Bitmap source)
        {
            using (System.Drawing.Bitmap image = new System.Drawing.Bitmap(source))
            {
                // 获取图像尺寸
                int width = image.Width;
                int height = image.Height;
                // 统计所有颜色的频率
                Dictionary<System.Drawing.Color, int> colorFrequency = new Dictionary<System.Drawing.Color, int>();
                // 遍历图像中的每个像素
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        System.Drawing.Color pixelColor = image.GetPixel(x, y);
                        if (!colorFrequency.ContainsKey(pixelColor))
                        {
                            colorFrequency[pixelColor] = 0;
                        }
                        colorFrequency[pixelColor]++;
                    }
                }
                // 获取频率最高的 64*2 种颜色
                var topColors = colorFrequency.OrderByDescending(pair => pair.Value).Take(64*2).ToDictionary(pair => pair.Key, pair => pair.Value);
                // 创建新图像
                System.Drawing.Bitmap resultImage = new System.Drawing.Bitmap(width, height);
                //Parallel.ForEach(Partitioner.Create(0, height), (H) =>
                //{
                Dictionary<System.Drawing.Color, System.Drawing.Color> old2newColors = new Dictionary<System.Drawing.Color, System.Drawing.Color>();
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        System.Drawing.Color closestColor;
                        System.Drawing.Color originalColor = image.GetPixel(x, y);
                        if (old2newColors.ContainsKey(originalColor))
                        {
                            closestColor = old2newColors[originalColor];
                        }
                        else
                        {
                            System.Drawing.Color tmpColor = FindClosestColor(originalColor, topColors.Keys.ToList());
                            //转换成标准色
                            closestColor = FindClosestColor(tmpColor, JacSk.SkDic.Values.ToList());
                            old2newColors.Add(originalColor, closestColor);
                        }
                        resultImage.SetPixel(x, y, closestColor);
                    }
                }
                //});
                return resultImage;
            }
        }

        // 找到最近的颜色
        static System.Drawing.Color FindClosestColor(System.Drawing.Color originalColor, List<System.Drawing.Color> palette)
        {
            int closestIndex = 0;
            double minDistance = double.MaxValue;

            for (int i = 0; i < palette.Count; i++)
            {
                System.Drawing.Color color = palette[i];
                double distance = Math.Sqrt(
                    Math.Pow(originalColor.R - color.R, 2) +
                    Math.Pow(originalColor.G - color.G, 2) +
                    Math.Pow(originalColor.B - color.B, 2)
                );

                if (distance < minDistance)
                {
                    minDistance = distance;
                    closestIndex = i;
                }
            }

            return palette[closestIndex];
        }

        //转换成标准色
        static System.Drawing.Color FindClosestColor(System.Drawing.Color originalColor, List<Color> palette)
        {
            int closestIndex = 0;
            double minDistance = double.MaxValue;

            for (int i = 0; i < palette.Count; i++)
            {
                Color color = palette[i];
                double distance = Math.Sqrt(
                    Math.Pow(originalColor.R - color.R, 2) +
                    Math.Pow(originalColor.G - color.G, 2) +
                    Math.Pow(originalColor.B - color.B, 2)
                );

                if (distance < minDistance)
                {
                    minDistance = distance;
                    closestIndex = i;
                }
            }
            System.Drawing.Color colorFind = new System.Drawing.Color();
            colorFind = System.Drawing.Color.FromArgb(palette[closestIndex].R, palette[closestIndex].G, palette[closestIndex].B);

            return colorFind;
        }


        public static System.Drawing.Bitmap SetNearColorClustering(System.Drawing.Bitmap original, int clusterCount)
        {
            int width = original.Width;
            int height = original.Height;
            int totalPixels = width * height;

            // 提取所有像素颜色值
            double[][] data = new double[totalPixels][];
            int index = 0;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    System.Drawing.Color color = original.GetPixel(x, y);
                    data[index++] = new double[] { color.R, color.G, color.B };
                }
            }

            // 使用K-Means进行聚类
            KMeans kmeans = new KMeans(clusterCount);
            KMeansClusterCollection clusters = kmeans.Learn(data);
            int[] labels = clusters.Decide(data);
            double[][] centers = clusters.Centroids;

            // 构建输出图像
            System.Drawing.Bitmap result = new System.Drawing.Bitmap(width, height);

            index = 0;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int label = labels[index++];
                    System.Drawing.Color newColor = System.Drawing.Color.FromArgb(
                        Clamp((int)centers[label][0]),
                        Clamp((int)centers[label][1]),
                        Clamp((int)centers[label][2]));
                    result.SetPixel(x, y, newColor);
                }
            }

            return result;
        }

        private static int Clamp(int value)
        {
            return Math.Max(0, Math.Min(255, value));
        }

        /// <summary>
        /// 把System.Drawing.Bitmap对象转成BitmapImage对象
        /// </summary>
        /// <param name="ImageOriginal"></param>
        /// <returns></returns>
        public static BitmapImage ToBitmapImage(this System.Drawing.Bitmap ImageOriginal)
        {

            System.Drawing.Bitmap ImageOriginalBase = new System.Drawing.Bitmap(ImageOriginal);
            BitmapImage bitmapImage = new BitmapImage();
            using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
            {
                ImageOriginalBase.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                bitmapImage.BeginInit();
                bitmapImage.StreamSource = ms;
                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                bitmapImage.EndInit();
                bitmapImage.Freeze();
            }
            return bitmapImage;
        }
        public static List<System.Drawing.Point> FindPointPosition(WriteableBitmap jacImg, System.Drawing.Color color)
        {
            // 创建Bitmap对象来获取Canvas上的像素
            List<System.Drawing.Point> findPoints = new List<System.Drawing.Point>();            
            BitmapSource bitmapSource = jacImg;
            int width = bitmapSource.PixelWidth;
            int height = bitmapSource.PixelHeight;

            byte[] pixels = new byte[width * height * 4];           
            bitmapSource.CopyPixels(pixels, width * 4, 0);

            for (int y = 0; y < bitmapSource.PixelHeight; y++)
            {
                for (int x = 0; x < bitmapSource.PixelWidth; x++)
                {
                    int index = y * bitmapSource.PixelWidth * 4 + x * 4;
                    byte b = pixels[index];
                    byte g = pixels[index + 1];
                    byte r = pixels[index + 2];
                    //// 遍历每个像素                   

                    if (r == color.R && g == color.G && b == color.B)
                    {
                        findPoints.Add(new System.Drawing.Point(x, y));
                    }
                }
            }
            return findPoints;
        }
        // 递归查找 VisualTree 中的所有子控件
        public static IEnumerable<T> FindVisualChildren<T>(DependencyObject depObj) where T : DependencyObject
        {
            if (depObj != null)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(depObj); i++)
                {
                    var child = VisualTreeHelper.GetChild(depObj, i);
                    if (child is T t)
                    {
                        yield return t;
                    }

                    foreach (var descendant in FindVisualChildren<T>(child))
                    {
                        yield return descendant;
                    }
                }
            }
        }
    }

    public struct Vector3
    {
        public float X;
        public float Y;
        public float Z;

        public Vector3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }
    //public static class JacSk
    //{
    //    public static Color Sk0 => Colors.Gray;
    //    /// <summary>
    //    /// #FFBE0000
    //    /// </summary>
    //    public static Color Sk1 => Color.FromArgb(255, 190, 0, 0);
    //    public static Color Sk2 {
    //        get
    //        {
    //            return Colors.Yellow;
    //        } }
    //    /// <summary>
    //    /// #FFD96C00
    //    /// </summary>
    //    public static Color Sk3 => Color.FromArgb(255,217,204,0);
    //    public static Color Sk4 => Colors.Green;
    //    /// <summary>
    //    /// FF57CE51
    //    /// </summary>
    //    public static Color Sk5 => Color.FromArgb(255,87,206,81);
    //    /// <summary>
    //    /// #FFAA00AA
    //    /// </summary>
    //    public static Color Sk6 => Color.FromArgb(255,170,0,170);
    //    /// <summary>
    //    /// #FF00C0C0
    //    /// </summary>
    //    public static Color Sk7 => Color.FromArgb(255,0,192,192);
    //    /// <summary>
    //    /// FF3535FF
    //    /// </summary>
    //    public static Color Sk8 => Color.FromArgb(255,53,53,255);
    //    /// <summary>
    //    /// FF7B00F7
    //    /// </summary>
    //    public static Color Sk9 => Color.FromArgb(255,123,0,247);
    //    /// <summary>
    //    /// FF8080FF
    //    /// </summary>
    //    public static Color Sk10 => Color.FromArgb(255,128,128,255);
    //    /// <summary>
    //    /// FF404040
    //    /// </summary>
    //    public static Color Sk11 => Color.FromArgb(255,64,64,64);
    //    /// <summary>
    //    /// 
    //    /// </summary>
    //    public static Color Sk12 => Colors.White;
    //    /// <summary>
    //    /// FFDFD4FF
    //    /// </summary>
    //    public static Color Sk13 => Color.FromArgb(255,223,212,255);
    //    /// <summary>
    //    /// FFBB5C00
    //    /// </summary>
    //    public static Color Sk14 => Color.FromArgb(255, 187, 92, 0);
    //    /// <summary>
    //    /// FFEE8F00
    //    /// </summary>
    //    public static Color Sk15 => Color.FromArgb(255, 238, 143, 0);
    //    /// <summary>
    //    /// FFFA0000
    //    /// </summary>
    //    public static Color Sk16 => Color.FromArgb(255, 250, 0, 0);
    //    /// <summary>
    //    /// FFECEC00
    //    /// </summary>
    //    public static Color Sk17 => Color.FromArgb(255, 236, 236, 0);
    //    /// <summary>
    //    /// FF80FF80
    //    /// </summary>
    //    public static Color Sk18 => Color.FromArgb(255, 128, 255, 128);
    //    /// <summary>
    //    /// FF00FF80
    //    /// </summary>
    //    public static Color Sk19 => Color.FromArgb(255, 0, 255, 128);
    //    /// <summary>
    //    /// FF80FFFF
    //    /// </summary>
    //    public static Color Sk20 => Color.FromArgb(255, 128, 255, 255);
    //    /// <summary>
    //    /// FF0080FF
    //    /// </summary>
    //    public static Color Sk21 => Color.FromArgb(255, 0, 128, 255);
    //    /// <summary>
    //    /// FFFFAAFF
    //    /// </summary>
    //    public static Color Sk22 => Color.FromArgb(255, 255, 234, 255);
    //    /// <summary>
    //    /// FFFF80FF
    //    /// </summary>
    //    public static Color Sk23 => Color.FromArgb(255, 255, 128, 255);
    //    /// <summary>
    //    /// FFAA0000
    //    /// </summary>
    //    public static Color Sk24 => Color.FromArgb(255, 170, 0, 0);
    //    /// <summary>
    //    /// 
    //    /// </summary>
    //    public static Color Sk25 => Colors.Olive;
    //    /// <summary>
    //    /// FF70D400
    //    /// </summary>
    //    public static Color Sk26 => Color.FromArgb(255,112, 212, 0);
    //    /// <summary>
    //    /// FF3CD400
    //    /// </summary>
    //    public static Color Sk27 => Color.FromArgb(255, 60, 212, 0);
    //    /// <summary>
    //    ///FFF9E706
    //    /// </summary>
    //    public static Color Sk28 => Color.FromArgb(255, 249, 231, 6);
    //    /// <summary>
    //    /// FF005BB7
    //    /// </summary>
    //    public static Color Sk29 => Color.FromArgb(255, 0, 91, 183);
    //    /// <summary>
    //    /// FF5151FF     
    //    /// </summary>
    //    public static Color Sk30 => Color.FromArgb(255, 81, 81, 255);
    //    /// <summary>
    //    /// FFFF8080
    //    /// </summary>

    //    public static Color Sk31 => Color.FromArgb(255, 255, 128, 128);
    //    /// <summary>
    //    /// FFFF7878
    //    /// </summary>
    //    public static Color Sk32 => Color.FromArgb(255, 255, 120, 120);
    //    /// <summary>
    //    ///FFFFFFAA
    //    public static Color Sk33 => Color.FromArgb(255, 255, 170, 170);
    //    /// <summary>
    //    /// FF93FF93
    //    /// </summary>
    //    public static Color Sk34 => Color.FromArgb(255, 147, 255, 147);
    //    /// <summary>
    //    /// FF5BFFAD
    //    /// </summary>
    //    public static Color Sk35 => Color.FromArgb(255, 91, 255, 173);
    //    /// <summary>
    //    /// FF46FFFF
    //    /// </summary>
    //    public static Color Sk36 => Color.FromArgb(255, 70, 255, 255);

    //    ///FF0093FF
    //    public static Color Sk37 => Color.FromArgb(255, 0, 147, 255);
    //    ///
    //    /// FF6F6FFF
    //    public static Color Sk38 => Color.FromArgb(255, 111, 111, 255);
    //    /// FFFF79FF
    //    public static Color Sk39 => Color.FromArgb(255, 255, 121, 255);
    //    ///FF804040
    //    public static Color Sk40 => Color.FromArgb(255, 128, 64, 64);
    //    //FF808040
    //    public static Color Sk41 => Color.FromArgb(255, 128, 128, 64);
    //    // FF309A24
    //    public static Color Sk42 => Color.FromArgb(255, 48, 154, 36);
    //    //FF309A24
    //    public static Color Sk43 => Color.FromArgb(255, 48, 154, 36);
    //    //FF00AAAA
    //    public static Color Sk44 => Color.FromArgb(255, 0, 170, 170);
    //    //FF4242FF
    //    public static Color Sk45 => Color.FromArgb(255, 66, 66, 255);
    //    //FF6060FF
    //    public static Color Sk46 => Color.FromArgb(255, 96, 96, 255);
    //       //FFA200A2
    //    public static Color Sk47 => Color.FromArgb(255, 162, 0, 162);
    //    //FFF0C0C0
    //    public static Color Sk48 => Color.FromArgb(255, 240, 192, 192);
    //    //FFFFFFDD
    //    public static Color Sk49 => Color.FromArgb(255, 255, 255, 221);
    //    //FFBEFFBE
    //    public static Color Sk50 => Color.FromArgb(255, 190, 255, 190);
    //    //FFC2F8D3
    //    public static Color Sk51 => Color.FromArgb(255, 194, 248, 211);
    //    //FFB9FFFF
    //    public static Color Sk52 => Color.FromArgb(255, 185, 255, 255);
    //    //FF84C1FF
    //    public static Color Sk53 => Color.FromArgb(255, 132, 193, 255);
    //    //FFC1C1FF
    //    public static Color Sk54 => Color.FromArgb(255, 193, 193, 255);
    //    //FFFFE0FF
    //    public static Color Sk55 => Color.FromArgb(255, 255, 224, 255);
    //    //FFAD769E
    //    public static Color Sk56 => Color.FromArgb(255, 173, 118, 158);
    //    //FFBEBE7C
    //    public static Color Sk57 => Color.FromArgb(255, 190, 190, 124);
    //    //FF64C4A3
    //    public static Color Sk58 => Color.FromArgb(255, 100, 196, 163);
    //    //FF65B1B1
    //    public static Color Sk59 => Color.FromArgb(255, 101, 177, 177);
    //    //FF6FAEA5
    //    public static Color Sk60 => Color.FromArgb(255, 111, 174, 165);
    //    //FF6981B6
    //    public static Color Sk61 => Color.FromArgb(255, 105, 129, 182);
    //    //FF7C7CBE
    //    public static Color Sk62 => Color.FromArgb(255, 124, 124, 190);
    //    //FFB898B3
    //    public static Color Sk63 => Color.FromArgb(255, 184, 152, 179);
    //    public static Dictionary<int, Color> SkDic = new Dictionary<int, Color>()
    //    {
    //        {0,Sk0},
    //        {1,Sk1},
    //        {2,Sk2},
    //        {3,Sk3},
    //        {4,Sk4},
    //        {5,Sk5},
    //        {6,Sk6},
    //        {7,Sk7},
    //        {8,Sk8},
    //        {9,Sk9},
    //        {10,Sk10},
    //        {11,Sk11},
    //        {12,Sk12},
    //        {13,Sk13},
    //        {14,Sk14},
    //        {15,Sk15},
    //        {16,Sk16},
    //        {17,Sk17},
    //        {18,Sk18},
    //        {19,Sk19},
    //        {20,Sk20},
    //        {21,Sk21},
    //        {22,Sk22},
    //        {23,Sk23},
    //        {24,Sk24},
    //        {25,Sk25},
    //        {26,Sk26},
    //        {27,Sk27},
    //        {28,Sk28},
    //        {29,Sk29},
    //        {30,Sk30},
    //        {31,Sk31},
    //        {32,Sk32},
    //        {33,Sk33},
    //        {34,Sk34},
    //        {35,Sk35},
    //        {36,Sk36},
    //        {37,Sk37},
    //        {38,Sk38},
    //        {39,Sk39},
    //        {40,Sk40},
    //        {41,Sk41},
    //        {42,Sk42},
    //        {43,Sk43},
    //        {44,Sk44},
    //        {45,Sk45},
    //        {46,Sk46},
    //        {47,Sk47},
    //        {48,Sk48},
    //        {49,Sk49},
    //        {50,Sk50},
    //        {51,Sk51},
    //        {52,Sk52},
    //        {53,Sk53},
    //        {54,Sk54},
    //        {55,Sk55},
    //        {56,Sk56},
    //        {57,Sk57},
    //        {58,Sk58},
    //        {59,Sk59},
    //        {60,Sk60},
    //        {61,Sk61},
    //        {62,Sk62},
    //        {63,Sk63}
    //    };
    //}
    



}





