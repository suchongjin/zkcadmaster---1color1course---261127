using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace WarpKnittingCAD.Simulation3D
{
    public static class WarpKnitting3DRenderer
    {   
        private static readonly double Xdis = 1, Ydis = 1, Zdis = 1;
        private static CombInfo _info;
        private static HelixViewport3D _visualizer;
        private static PerspectiveCamera _camera = new PerspectiveCamera
        {
            Position = new Point3D(0, 0, 20),
            LookDirection = new Vector3D(0, 0, -1),
            UpDirection = new Vector3D(0, 1, 0),
        };
        private static bool _isInitialized = false;
        
        /// <summary>
        /// 完成绘制经编的列和层，并完成纵向横向重复
        /// </summary>
        /// <param name="info">CombInfo类实例</param>
        /// <param name="visualizer">HelixViewport3D实例</param>
        public static void CreatComb3D(CombInfo info, HelixViewport3D visualizer)
        {
            _info = info;
            _visualizer = visualizer;
            
            //初始化视角
            if (_isInitialized == false)
            {
                _isInitialized = true;
                _visualizer.Camera = _camera;
            }
            
            
            //先清空，并添加光线
            _visualizer.Children.Clear();
            _visualizer.Children.Add(new SunLight());
            var modelGroup1 = new Model3DGroup();
            
            //初始化长宽高
            _info.Thickness = _info.Data.Count;

            _info.InteralHeight = _info.Data[0].Count(c => c == '/') - 1;
            
            //厚度
            List<int> qaz = Enumerable.Range(0, _info.Thickness).ToList();
            qaz.RemoveAll(num => _info.HiddenIndexZ.Contains(num));

            foreach (int iGb in qaz)
            {
                var target = _info.HiddenIndexY[iGb];

                int n = _info.BoundaryWidth; // 结束的数字
                int skip = FindMaxNumber(_info.Data[iGb]) - FindMinNumber(_info.Data[iGb]);  // 间隔
                skip = 1;

                List<int> t = new List<int>();

                for (int num = 0; num < n; num += skip)
                {
                    t.Add(num); // 将每个生成的数添加到列表中
                }
                
                List<int> tt = new List<int>();
                t.RemoveAll(num => target.Contains(num));
                
                //横向重复
                for (int i = 0; i < _info.HorizontalRepet; i++)
                {
                    foreach (int num in t)
                    {
                        tt.Add(num + i * _info.BoundaryWidth);
                    }
                }

                //宽度
                double xxx = 0;
                foreach (int offsetX in tt)
                {
                    Point3DCollection oneColumn = CreatCombGeometry(_info, iGb);
                    var mb = new MeshBuilder(generateNormals:true, generateTexCoords:true);
                    mb.AddTube(oneColumn, diameter:_info.Diameter / _info.SpaceRatio, thetaDiv:8, isTubeClosed:false, frontCap:true);
                    var mesh = mb.ToMesh();
                    var material = new DiffuseMaterial(_info.Colors[iGb]);
                    var model = new GeometryModel3D(mesh, material);
                    model.Transform = new TranslateTransform3D(offsetX-xxx, 0, -iGb * _info.Diameter);
                    modelGroup1.Children.Add(model);
                    xxx += 0;
                }
            }
            
            var combinedModelVisual1 = new ModelVisual3D { Content = modelGroup1 };
            _visualizer.Children.Add(combinedModelVisual1);

        }
        
        /// <summary>
        /// 查找垫纱数码中的最大值
        /// </summary>
        /// <param name="data">垫纱数码</param>
        /// <returns>最大值</returns>
        public static int FindMaxNumber(List<string> data)
        {
            int maxNumber = int.MinValue; // 初始化为最小整数

            foreach (var item in data)
            {
                // 分割字符串，提取数字
                var numbers = item
                    .Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(num => int.TryParse(num, out int result) ? result : (int?)null)
                    .Where(num => num.HasValue)
                    .Select(num => num.Value);

                // 找到当前字符串中的最大数字
                int currentMax = FindMaxNumber(item);

                // 更新全局最大值
                if (currentMax > maxNumber)
                {
                    maxNumber = currentMax;
                }
            }

            return maxNumber;
        }
        
        public static int FindMaxNumber(string data)
        {
            // 分割字符串，提取数字
            var numbers = data
                .Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(num => int.TryParse(num, out int result) ? result : (int?)null)
                .Where(num => num.HasValue)
                .Select(num => num.Value);

            // 找到当前字符串中的最大数字
            int maxNumber = numbers.DefaultIfEmpty().Max();
            return maxNumber;
        }
        
        public static int FindMinNumber(List<string> data)
        {
            int minNumber = int.MaxValue; // 初始化为最大整数

            foreach (var item in data)
            {
                // 分割字符串，提取数字
                var numbers = item
                    .Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(num => int.TryParse(num, out int result) ? result : (int?)null)
                    .Where(num => num.HasValue)
                    .Select(num => num.Value);

                // 找到当前字符串中的最小数字
                int currentMin = FindMinNumber(item);

                // 更新全局最小值
                if (currentMin < minNumber)
                {
                    minNumber = currentMin;
                }
            }

            return minNumber;
        }
        
        public static int FindMinNumber(string data)
        {
            // 分割字符串，提取数字
            var numbers = data
                .Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(num => int.TryParse(num, out int result) ? result : (int?)null)
                .Where(num => num.HasValue)
                .Select(num => num.Value);

            // 找到当前字符串中的最小数字
            int minNumber = numbers.DefaultIfEmpty().Min();

            return minNumber;
        }

        /// <summary>
        /// Bezier算法
        /// </summary>
        /// <param name="p0">贝塞尔曲线的起始点.</param>
        /// <param name="p1">贝塞尔曲线的控制点 1.</param>
        /// <param name="p2">贝塞尔曲线的控制点 2.</param>
        /// <param name="t">参数 t 的值，范围为 0 到 1，表示在曲线上的位置.</param>
        /// <returns>返回计算得到的三维点.</returns>
        public static Point3D Bezier(Point3D p0, Point3D p1, Point3D p2, double t)
        {
            double x = (1 - t) * (1 - t) * p0.X + 2 * (1 - t) * t * p1.X + t * t * p2.X;
            double y = (1 - t) * (1 - t) * p0.Y + 2 * (1 - t) * t * p1.Y + t * t * p2.Y;
            double z = (1 - t) * (1 - t) * p0.Z + 2 * (1 - t) * t * p1.Z + t * t * p2.Z;

            return new Point3D(x, y, z);
        }
        
        /// <summary>
        /// 绘制一个完整垫纱数码
        /// </summary>
        /// <param name="info">CombInfo类实例</param>
        /// <param name="iGb">第几层</param>
        /// <returns>返回带重复的一次经编路径</returns>
        private static Point3DCollection CreatCombGeometry(CombInfo info, int iGb)
        {
            //保存经编路径
            Point3DCollection path = new Point3DCollection();
            
            //一个完整垫纱数码循环，并删除多余斜杆
            string code = info.Data[iGb];
            code = code.Remove(code.Length - 1);
            
            //垫纱数码的纵向重复
            string repeatedCode = "";
            
            //纵向重复
            for (int j = 0; j < info.VerticalRepet; j++)
            {
                repeatedCode += code;
            }
            repeatedCode = repeatedCode.EndsWith("/") ? repeatedCode : repeatedCode + "/";//部分最后一个字符没有/导致下一行代码切割字符串提取异常
            string[] codeSet = repeatedCode.Substring(0, repeatedCode.Length - 1).Split('/');
            
            //计算垫纱数码的纵向重复路径
                
            for (int j = 0; j < info.InteralHeight * info.VerticalRepet; j++)
            {
                double needleOfPos;
                double _t = 0;
                int right;
                string[] anon1 = codeSet[j].Split('-');
                
                //ab是针横移，变量名之后再想
                int a = - int.Parse(anon1[0]); int b = - int.Parse(anon1[1]);

                //计算偏移
                double xOffset = 0.1 * Xdis;
                
                //拉力, 写到这里
                double x = Math.Abs(info.Slope);
                double y = 1;
                
                
                double x_min = 0.0;
                double x_max = 0.08;
                double y_min = 1.0;
                double y_max = 0.7;
                y = y_min + (x - x_min) * (y_max - y_min) / (x_max - x_min);

                xOffset *= y;

                //线圈左移
                if (a > b)
                {
                    right = -1;
                    xOffset = -right * xOffset;
                    needleOfPos = a - 0.5 * Xdis;
                }
                
                //线圈右移
                else
                {
                    right = 1;
                    xOffset = -right * xOffset;
                    needleOfPos = a + 0.5 * Xdis;
                }
                
                for (int k = 0; k < Math.Abs(a-b); k++)
                {
                    _t = k * right + needleOfPos;
                    
                    //如果不是起始线圈
                    if (k != 0)
                    {
                        path.Add(new Point3D(_t + xOffset * 0.9, j * Ydis - 0.25 * Ydis, 0.2 * Zdis));
                        path.Add(new Point3D(_t + xOffset * 0.9, j * Ydis - 0.25 * Ydis, -0.1 * Zdis));
                    }
                    else
                    {
                        
                        //如果已经不是第一层了，添加控制点
                        if (j != 0)
                        {
                            string[] t3 = codeSet[j-1].Split('-');
                            int pre_b = - int.Parse(t3[1]);
                            if (pre_b != a)
                            {
                                path.Add(new Point3D(needleOfPos, j * Ydis - Ydis * 0.2, 0.15 * Zdis));
                                path.Add(new Point3D(needleOfPos, j * Ydis - Ydis * 0.2, -0.1 * Zdis));
                            }
                        }
                        
                        path.Add(new Point3D(_t + xOffset, j * Ydis, -0.1 * Zdis));
                    }
                    
                    //上弧
                    var p = info.Slope * Xdis * right;
                    var p1 = new Point3D(_t + 3 * xOffset + p, 0.8 * Ydis + j * Ydis, 0.1 * Zdis);
                    var p2 = new Point3D(_t + p, Ydis + j * Ydis, 0.1 * Zdis);
                    var p3 = new Point3D(_t - 3 * xOffset + p, 0.8 * Ydis + j * Ydis, 0.1 * Zdis);
                    
                    for (double f = 0; f <= 1; f += 0.2) // 生成10个采样点
                    {
                        path.Add(Bezier(p1, p2, p3, f));
                    }
                    
                    //如果不是结束线圈
                    if (k != Math.Abs(a-b)-1)
                    {
                        path.Add(new Point3D(_t - xOffset * 0.9, j * Ydis - 0.25 * Ydis, -0.1 * Zdis));
                        path.Add(new Point3D(_t - xOffset * 0.9, j * Ydis - 0.25 * Ydis, 0.2 * Zdis));
                    }
                    else
                    {
                        path.Add(new Point3D(_t - xOffset, j * Ydis - 0.25 * Ydis, -0.1 * Zdis));
                    }
                }
                path.Add(new Point3D(_t - xOffset + xOffset * 1, j * Ydis - 0.25 * Ydis, 0.2 * Zdis));
                
                if (j == _info.BoundaryHeight && _info.BoundaryHeight!= 0)
                {
                    break;
                }
            }
            return path;
        }
        
        
        /// <summary>
        /// UI交互函数，获取用户输入的垫纱数码
        /// </summary>
        /// <param name="inputTextBox">TextBox垫纱数码输入.</param>
        public static void GetLayingInYarnCode(TextBox inputTextBox)
        {
            string inputText = inputTextBox.Text;
            _info.Data.Clear();
            _info.Data.Add(inputText);
            foreach (var variable in _info.HiddenIndexY)
            {
                variable.Clear();
            }
            CreatComb3D(_info, _visualizer);
            _visualizer.InvalidateVisual();
        }
        
        
        /// <summary>
        /// UI交互函数，调节粗细
        /// </summary>
        /// <param name="e">包含事件数据的事件参数.</param>
        /// <param name="sliderValueText1">TextBlock粗细输入滑块.</param>
        public static void AdjustDiameter(RoutedPropertyChangedEventArgs<double> e,  TextBlock sliderValueText1)
        {
            if (sliderValueText1 != null) // 确保控件已初始化
            {
                sliderValueText1.Text = $"当前值: {e.NewValue * 100}"; // 显示为整数
                _info.Diameter = e.NewValue;
                CreatComb3D(_info, _visualizer);
                _visualizer.InvalidateVisual();
            }
        }
        
        
        /// <summary>
        /// UI交互函数，调节拉力
        /// </summary>
        /// <param name="e">包含事件数据的事件参数.</param>
        /// <param name="sliderValueText2">TextBlock拉力输入滑块.</param>
        public static void SetTension(RoutedPropertyChangedEventArgs<double> e, TextBlock sliderValueText2)
        {
            if (sliderValueText2 != null) // 确保控件已初始化
            {
                sliderValueText2.Text = $"当前值: {e.NewValue * 100}"; // 显示为整数
                _info.Slope = e.NewValue;
                CreatComb3D(_info, _visualizer);
                _visualizer.InvalidateVisual();
            }
        }

        public static void AdjustSpace(RoutedPropertyChangedEventArgs<double> e, TextBlock sliderValueText3)
        {
            if (sliderValueText3 != null) // 确保控件已初始化
            {
                sliderValueText3.Text = $"当前值: {e.NewValue:F2}"; // 显示为整数
                _info.SpaceRatio = e.NewValue;
                CreatComb3D(_info, _visualizer);
                _visualizer.InvalidateVisual();
            }
        }
        
        
        /// <summary>
        /// UI交互函数，纵向横向重复
        /// </summary>
        /// <param name="hRepeat">横向重复输入.</param>
        /// <param name="vRepet">纵向重复输入.</param>
        public static void Repeat(int hRepeat, int vRepet)
        {
            _info.HorizontalRepet = hRepeat;
            _info.VerticalRepet = vRepet;
            CreatComb3D(_info, _visualizer);
        }

        /// <summary>
        /// 隐藏一整层
        /// </summary>
        /// <param name="hiddenZTextBox">用户输入TextBox</param>
        public static void HiddenZ(TextBox hiddenZTextBox)
        {
            //未考虑输入不合法
            List<int> temp = new List<int>();
            string input = hiddenZTextBox.Text;
            
            // 将字符串按逗号分割并遍历每个子字符串
            foreach (string numStr in input.Split('，'))
            {
                // 尝试将子字符串转换为整数，并添加到 List temp 中
                if (int.TryParse(numStr.Trim(), out int number)) // 使用 Trim() 去除可能的空格
                {
                    temp.Add(number);
                }
            }
            _info.HiddenIndexZ.Clear();
            _info.HiddenIndexZ.AddRange(temp);
            CreatComb3D(_info, _visualizer);
        }

        /// <summary>
        /// 隐藏某一层的某一列
        /// </summary>
        /// <param name="hiddenYTextBox">用户输入TextBox</param>
        public static void HiddenY(TextBox hiddenYTextBox)
        {
            //未考虑输入不合法
            string input = hiddenYTextBox.Text;
            
            //清空List，不隐藏任何列
            foreach (var variable in _info.HiddenIndexY)
            {
                variable.Clear();
            }
            
            //写这里，一个个全添加进来
            // 将输入字符串按逗号分割
            foreach (string pair in input.Split('，'))
            {
                // 去除前后的空格，并按减号分割
                string[] parts = pair.Trim().Split('-');

                // 确保有两个部分，并且可以成功转换为整数
                if (parts.Length == 2 && 
                    int.TryParse(parts[0], out int outerIndex) && 
                    int.TryParse(parts[1], out int innerValue))
                {
                    // 确保外层索引不超过 List 的范围
                    if (outerIndex >= 0 && outerIndex < _info.HiddenIndexY.Count)
                    {
                        _info.HiddenIndexY[outerIndex].Add(innerValue);
                    }
                }
            }
            CreatComb3D(_info, _visualizer);
        }
        
        
        /// <summary>
        /// UI交互函数，截图
        /// </summary>
        /// <param name="obj">窗口对象.</param>
        public static void Screenshot(MainWindow obj)
        {
            // 创建一个 RenderTargetBitmap
            RenderTargetBitmap renderBitmap = new RenderTargetBitmap((int)obj.ActualWidth, (int)obj.ActualHeight, 96d, 96d, PixelFormats.Pbgra32);

            // 将窗口的内容渲染到 RenderTargetBitmap
            renderBitmap.Render(obj);

            // 创建一个 PngBitmapEncoder
            PngBitmapEncoder pngEncoder = new PngBitmapEncoder();
            pngEncoder.Frames.Add(BitmapFrame.Create(renderBitmap));

            // 保存为文件
            string timeStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string filePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"screenshot_{timeStamp}.png");
            using (FileStream fileStream = new FileStream(filePath, FileMode.Create))
            {
                pngEncoder.Save(fileStream);
            }

            MessageBox.Show($"截屏已保存到 {filePath}", "截屏", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}

/// <summary>
/// 经编信息类
/// </summary>
public class CombInfo
{
    public readonly List<string> Data = new List<string>();
    public List<string> Names = new List<string>();
    public readonly List<List<int>> HiddenIndexY = new List<List<int>>();
    public readonly List<int> HiddenIndexZ = new List<int>();
    public readonly List<SolidColorBrush> Colors = new List<SolidColorBrush>();
    public int InteralHeight = 0;
    public int BoundaryWidth = 0;
    public int BoundaryHeight = 0;
    public int Thickness;
    public double Diameter = 0.08;
    public double SpaceRatio = 1.1;
    public double Slope = 0;
    public int HorizontalRepet = 1;
    public int VerticalRepet = 1;
}