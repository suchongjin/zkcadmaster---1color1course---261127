using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Collections.Immutable;
using System.Diagnostics;


namespace WarpKnittingCAD.JacTools
{
    public static class VampAreaSelect
    {
        /// <summary>
        /// 提取由指定三种颜色包围的区域
        /// </summary>
        /// <param name="writeableBitmap">输入图像</param>
        /// <param name="color1">颜色1</param>
        /// <param name="color2">颜色2</param>
        /// <param name="color3">颜色3</param>
        /// <returns>包围区域的矩形列表</returns>
        public static List<Rectangle> ExtractSelectedRegions(WriteableBitmap writeableBitmap, Color color1, Color color2, Color color3)
        {
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;

            // 创建一个二值图像
            Bitmap binaryBitmap = CreateBinaryBitmap(writeableBitmap, color1, color2, color3);

            // 进行连通组件分析
            List<Rectangle> regions = FindConnectedComponents(binaryBitmap);

            // 清理资源
            binaryBitmap.Dispose();

            return regions;
        }

        /// <summary>
        /// 创建一个二值图像
        /// </summary>
        /// <param name="writeableBitmap">输入图像</param>
        /// <param name="color1">颜色1</param>
        /// <param name="color2">颜色2</param>
        /// <param name="color3">颜色3</param>
        /// <returns>二值图像</returns>
        static Bitmap CreateBinaryBitmap(WriteableBitmap writeableBitmap, Color color1, Color color2, Color color3)
        {
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;
            Bitmap binaryBitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);

            byte[] pixels = new byte[width * height * 4];
            writeableBitmap.CopyPixels(pixels, width * 4, 0);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = (y * width + x) * 4;
                    Color pixelColor = Color.FromArgb(pixels[index + 3], pixels[index], pixels[index + 1], pixels[index + 2]);

                    if (pixelColor == color1 || pixelColor == color2 || pixelColor == color3)
                    {
                        binaryBitmap.SetPixel(x, y, Color.White);
                    }
                    else
                    {
                        binaryBitmap.SetPixel(x, y, Color.Black);
                    }
                }
            }

            return binaryBitmap;
        }

        /// <summary>
        /// 进行连通组件分析
        /// </summary>
        /// <param name="binaryBitmap">二值图像</param>
        /// <returns>连通区域的矩形列表</returns>
        static List<Rectangle> FindConnectedComponents(Bitmap binaryBitmap)
        {
            int width = binaryBitmap.Width;
            int height = binaryBitmap.Height;

            List<Rectangle> regions = new List<Rectangle>();

            bool[,] visited = new bool[width, height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!visited[x, y] && binaryBitmap.GetPixel(x, y) == Color.White)
                    {
                        Rectangle region = FindComponent(binaryBitmap, x, y, visited);
                        if (region.Width > 0 && region.Height > 0)
                        {
                            regions.Add(region);
                        }
                    }
                }
            }

            return regions;
        }

        /// <summary>
        /// 查找连通组件
        /// </summary>
        /// <param name="binaryBitmap">二值图像</param>
        /// <param name="x">起始点X坐标</param>
        /// <param name="y">起始点Y坐标</param>
        /// <param name="visited">访问标志数组</param>
        /// <returns>连通区域的矩形</returns>
        static Rectangle FindComponent(Bitmap binaryBitmap, int x, int y, bool[,] visited)
        {
            int width = binaryBitmap.Width;
            int height = binaryBitmap.Height;

            int minX = width;
            int minY = height;
            int maxX = 0;
            int maxY = 0;

            Queue<Point> queue = new Queue<Point>();
            queue.Enqueue(new Point(x, y));
            visited[x, y] = true;

            while (queue.Count > 0)
            {
                Point current = queue.Dequeue();
                int cx = current.X;
                int cy = current.Y;

                minX = Math.Min(minX, cx);
                minY = Math.Min(minY, cy);
                maxX = Math.Max(maxX, cx);
                maxY = Math.Max(maxY, cy);

                foreach (Point neighbor in GetNeighbors(cx, cy))
                {
                    int nx = neighbor.X;
                    int ny = neighbor.Y;

                    if (nx >= 0 && nx < width && ny >= 0 && ny < height &&
                        binaryBitmap.GetPixel(nx, ny) == Color.White && !visited[nx, ny])
                    {
                        queue.Enqueue(new Point(nx, ny));
                        visited[nx, ny] = true;
                    }
                }
            }

            return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        /// <summary>
        /// 获取相邻的四个点
        /// </summary>
        /// <param name="x">当前点X坐标</param>
        /// <param name="y">当前点Y坐标</param>
        /// <returns>相邻点列表</returns>
        static List<Point> GetNeighbors(int x, int y)
        {
            return new List<Point>
            {
                new Point(x - 1, y),
                new Point(x + 1, y),
                new Point(x, y - 1),
                new Point(x, y + 1)
            };
        }

        /// <summary>
        /// 绘制并保存选定区域
        /// </summary>
        /// <param name="writeableBitmap">原始图像</param>
        /// <param name="regions">选定区域列表</param>
        /// <param name="outputImagePath">输出图像路径</param>
        public static void DrawAndSaveSelectedRegions(WriteableBitmap writeableBitmap, List<Rectangle> regions, string outputImagePath)
        {
            int width = writeableBitmap.PixelWidth;
            int height = writeableBitmap.PixelHeight;

            byte[] pixels = new byte[width * height * 4];
            writeableBitmap.CopyPixels(pixels, width * 4, 0);

            using (Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            {
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int index = (y * width + x) * 4;
                        bitmap.SetPixel(x, y, Color.FromArgb(pixels[index + 3], pixels[index], pixels[index + 1], pixels[index + 2]));
                    }
                }

                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    Pen redPen = new Pen(Color.Red, 2);

                    foreach (Rectangle region in regions)
                    {
                        graphics.DrawRectangle(redPen, region);
                    }

                    bitmap.Save(outputImagePath, ImageFormat.Png);
                }
            }
        }
        /// <summary>
        /// 在Canvas上绘制选定区域    暂未使用
        /// </summary>
        /// <param name="regions">选定区域列表</param>
        public static void DrawSelectedRegionsOnCanvas(Canvas canvasVamp, List<Rectangle> regions)
        {
            if (canvasVamp == null)
            {
                throw new InvalidOperationException("找不到名为 'canvasVamp' 的 Canvas 控件");
            }

            foreach (Rectangle region in regions)
            {
                // 创建一个新的矩形
                System.Windows.Shapes.Rectangle rect = new System.Windows.Shapes.Rectangle
                {
                    Width = region.Width,
                    Height = region.Height,
                    Stroke = System.Windows.Media.Brushes.White,
                    StrokeThickness = 1,
                    StrokeDashArray = { 5, 1, 5 },
                    Fill = System.Windows.Media.Brushes.Transparent
                };
                // 设置矩形的位置
                Canvas.SetLeft(rect, region.X);
                Canvas.SetTop(rect, region.Y);
                // 将矩形添加到Canvas上
                canvasVamp.Children.Add(rect);
            }
        }
        /// <summary>
        /// 遍历writeableBitmap区域，记录所有范围内的合法坐标
        /// </summary>
        /// <param name="writeableBitmap"></param>
        /// <param name="left"></param>
        /// <param name="top"></param>
        /// <param name="width"></param>
        /// <param name="height"></param>
        /// <param name="colors"></param>
        /// <returns></returns>
        public static List<System.Windows.Point> ExtractBoundaryPoints(WriteableBitmap writeableBitmap,
            int left, int top, int width, int height, List<System.Windows.Media.Color> colors)
        {
            List<System.Windows.Point> boundaryPoints = new List<System.Windows.Point>();
            // 遍历选择的矩形区域
            try
            {
                for (int y = top; y < top + height; y++)
                {
                    for (int x = left; x < left + width; x++)
                    {
                        System.Windows.Media.Color pixelColor = writeableBitmap.GetPixel(x, y);
                        if (IsBoundaryPoint(writeableBitmap, x, y, left, top, width, height, colors))
                        {
                            boundaryPoints.Add(new System.Windows.Point(x, y));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("提取边界点时出错: " + ex.Message);
            }
            return boundaryPoints;
            //DrawBoundaryPolygon(boundaryPoints);
        }

        public static bool IsBoundaryPoint(WriteableBitmap writeableBitmap, int x, int y,
            int left, int top, int width, int height, List<System.Windows.Media.Color> colors)
        {
            System.Windows.Media.Color pixelColor = writeableBitmap.GetPixel(x, y);
            if (colors.Contains(pixelColor)) return false;
            return IsSurroundedByThreeColors(writeableBitmap, x, y, pixelColor, left, top, width, height, colors);
        }

        public static bool IsSurroundedByThreeColors(WriteableBitmap writeableBitmap,
            int x, int y,
            System.Windows.Media.Color centerColor,
            int left, int top, int width, int height,
            List<System.Windows.Media.Color> colors
            )
        {
            HashSet<System.Windows.Media.Color> surroundingColors = new HashSet<System.Windows.Media.Color>();

            // 检查周围的像素
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;

                    int nx = x + dx;
                    int ny = y + dy;

                    if (nx >= left && nx < left + width && ny >= top && ny < top + height)
                    {
                        System.Windows.Media.Color neighborColor = writeableBitmap.GetPixel(nx, ny);
                        if (neighborColor != centerColor)
                        {
                            surroundingColors.Add(neighborColor);
                        }
                    }
                }
            }
            // 检查是否与三种颜色之一相邻且本身不是这三种颜色之一
            return surroundingColors.Contains(colors[0]) || surroundingColors.Contains(colors[1]) || surroundingColors.Contains(colors[2]);
        }
        public static List<System.Windows.Point> VampRect(List<System.Windows.Point> pts)
        {
            List<System.Windows.Point> points = new List<System.Windows.Point>();
            double X1, Y1, X2, Y2;
            X1 = pts.Min(p => p.X);
            Y1 = pts.Min(p => p.Y);
            X2 = pts.Max(p => p.X);
            Y2 = pts.Max(p => p.Y);
            points.Add(new System.Windows.Point(X1, Y1));
            points.Add(new System.Windows.Point(X2, Y1));
            points.Add(new System.Windows.Point(X2, Y2));
            points.Add(new System.Windows.Point(X1, Y2));
            return points;
        }
        public static void DrawBoundaryPolygon(List<System.Windows.Point> boundaryPoints, System.Windows.Shapes.Polygon boundaryPolygon)
        {
            boundaryPolygon.Points = new System.Windows.Media.PointCollection(boundaryPoints);
            boundaryPolygon.Visibility = System.Windows.Visibility.Visible;
        }    
        public static void CopySelectedImageToDragLayer(List<System.Windows.Shapes.Rectangle> selectionRects,System.Drawing.Image image)
        {
            foreach(var rect in selectionRects)
            {
                // 将选中的矩形区域复制到拖动层
                Bitmap selectedImage = new Bitmap((int)rect.Width, (int)rect.Height);
                //using (Graphics g = Graphics.FromImage(selectedImage))
                //{
                //    g.DrawImage(panelJAC.Image, new Rectangle(0, 0, rect.Width, selectionRect.Height), selectionRect, GraphicsUnit.Pixel);
                //}

                //DraggableImage draggableImage = new DraggableImage
                //{
                //    Image = selectedImage,
                //    Location = new Point(10 + i * 150, 10) // 初始位置
                //};

            }
        }
        #region 凸包计算
        public static List<System.Windows.Point> ComputeConvexHull(List<System.Windows.Point> points)
        {
            if (points.Count < 3)
            {
                return points;
            }

            // 找到最左下角的点
            System.Windows.Point start = points.OrderBy(p => p.Y).ThenBy(p => p.X).First();

            //// 按极角排序
            //points.Sort((p1, p2) =>
            //{
            //    double angle1 = Angle(start, p1);
            //    double angle2 = Angle(start, p2);
            //    if (angle1 == angle2)
            //    {
            //        return Distance(start, p1).CompareTo(Distance(start, p2));
            //    }
            //    return angle1.CompareTo(angle2);
            //});

            // 构建凸包
            // 按 x 和 y 坐标排序
            //points.Sort((p1, p2) =>
            //{
            //    if (p1.X == p2.X)
            //    {
            //        return p1.Y.CompareTo(p2.Y);
            //    }
            //    return p1.X.CompareTo(p2.X);
            //});

            // 构建直角多边形
            List<System.Windows.Point> polygon = new List<System.Windows.Point>();
            polygon.Add(start);
            //上右下查找
            bool foundUp = false;
            bool foundRight = false;
            bool foundDown = false;
            bool foundLeft = false;
            bool found = false;
            int count = 0;
            while (true)
            {
                System.Windows.Point current = polygon.Last();
                count++;
                if(count>points.Count*2) break; 
               
                if (!foundLeft)
                {
                    found = FindRight(current, polygon, points);
                    if (found)
                    {
                        foundRight = true;
                         foundUp = foundDown = false;
                        continue;
                    }
                    
                    //System.Windows.Point nextRight = new System.Windows.Point(current.X + 1, current.Y);
                    //if (nextRight == start) break;
                    //if (points.Contains(nextRight))
                    //{
                    //    polygon.Add(nextRight);
                    //    foundRight = true;
                    //    foundUp = false;
                    //    foundDown = false;
                    //    continue;
                    //}
                }
               
                if (!foundUp)
                {
                    found = FindDown(current, polygon, points);
                    if (found)
                    {
                        foundDown = true;
                        foundLeft = foundRight = false;
                        continue;
                    }
                 
                    //System.Windows.Point nextDown = new System.Windows.Point(current.X, current.Y + 1);
                    //if (nextDown == start) break;
                    //if (points.Contains(nextDown))
                    //{
                    //    polygon.Add(nextDown);
                    //    foundRight = false;
                    //    foundLeft=false;
                    //    foundDown = true;
                    //    continue;
                    //}
                }
                if (!foundRight)
                {
                    found = FindLeft(current, polygon, points);
                    if (found)
                    {
                        foundLeft = true;
                        foundUp = foundDown = false;
                        continue;
                    }
                  
                    //System.Windows.Point nextLeft = new System.Windows.Point(current.X - 1, current.Y);
                    //if (nextLeft == start) break;
                    //if (points.Contains(nextLeft))
                    //{
                    //    polygon.Add(nextLeft);
                    //    foundLeft = true;
                    //    foundUp = foundDown = false;
                    //    continue;
                    //}
                }
                if (!foundDown)
                {
                    found = FindUp(current, polygon, points);
                    if (found)
                    {
                        foundUp = true;
                        foundLeft = foundRight = false;
                        continue;
                    }

                    //System.Windows.Point nextUp = new System.Windows.Point(current.X, current.Y - 1);
                    //if (nextUp == start) break;
                    //if (points.Contains(nextUp))
                    //{
                    //    polygon.Add(nextUp);
                    //    foundUp = true;
                    //    foundLeft = foundRight = false;
                    //    continue;
                    //}
                }

            }


            //int currentIndex = points.IndexOf(start);
            //int nextIndex = (currentIndex + 1) % points.Count;

            //while (nextIndex != currentIndex)
            //{
            //    System.Windows.Point current = points[currentIndex];
            //    System.Windows.Point next = points[nextIndex];

            //    if (current.X == next.X || current.Y == next.Y)
            //    {
            //        polygon.Add(next);
            //        currentIndex = nextIndex;
            //    }

            //    nextIndex = (nextIndex + 1) % points.Count;
            //}

            return polygon;
        }
        private static bool FindUp(System.Windows.Point current, List<System.Windows.Point> polygon, List<System.Windows.Point> points)
        {
            bool found = false;
            System.Windows.Point up = new System.Windows.Point(current.X, current.Y - 1);
            while (points.Contains(up))
            {
                found = true;
                if(!polygon.Contains(up)) polygon.Add(up);
                up = new System.Windows.Point(up.X, up.Y - 1);
            }
            return found;
        }
        private static bool FindDown(System.Windows.Point current, List<System.Windows.Point> polygon, List<System.Windows.Point> points)
        {
            bool found = false;
            System.Windows.Point down = new System.Windows.Point(current.X, current.Y + 1);
            while (points.Contains(down))
            {
                found = true;
                if(!polygon.Contains(down)) polygon.Add(down);
                down = new System.Windows.Point(down.X, down.Y + 1);
            }
            return found;
        }
        private static bool FindRight(System.Windows.Point current, List<System.Windows.Point> polygon, List<System.Windows.Point> points)
        {
            bool found = false;
            System.Windows.Point right = new System.Windows.Point(current.X + 1, current.Y);
            while (points.Contains(right))
            {
                found = true;
                if(!polygon.Contains(right)) polygon.Add(right);
                right = new System.Windows.Point(right.X + 1, right.Y);
            }
            return found;
        }
        private static bool FindLeft(System.Windows.Point current, List<System.Windows.Point> polygon, List<System.Windows.Point> points)
        {
            bool found = false;
            System.Windows.Point left = new System.Windows.Point(current.X - 1, current.Y);
            while (points.Contains(left))
            {
                found = true;
                if(!polygon.Contains(left)) polygon.Add(left);
                left = new System.Windows.Point(left.X - 1, left.Y);
            }
            return found;
        }

        private static double Angle(System.Windows.Point p1, System.Windows.Point p2)
        {
            return Math.Atan2(p2.Y - p1.Y, p2.X - p1.X);
        }

        private static double Distance(System.Windows.Point p1, System.Windows.Point p2)
        {
            return Math.Sqrt(Math.Pow(p2.X - p1.X, 2) + Math.Pow(p2.Y - p1.Y, 2));
        }

        private static bool IsCounterClockwise(System.Windows.Point p1, System.Windows.Point p2, System.Windows.Point p3)
        {
            return (p2.X - p1.X) * (p3.Y - p1.Y) - (p2.Y - p1.Y) * (p3.X - p1.X) > 0;
        }
        #endregion
    }
}
