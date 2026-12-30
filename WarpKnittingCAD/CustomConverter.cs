using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace WarpKnittingCAD
{
    #region 前端的转换器
    //反色
    public class InvertColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return new SolidColorBrush(Colors.Black);
            else
            {
                SolidColorBrush brush = (SolidColorBrush)value;
                int r = 255 - brush.Color.R;
                int g = 255 - brush.Color.G;
                int b = 255 - brush.Color.B;
                if (brush.Color.Equals(Colors.Gray))
                    r = g = b = 255;
                return new SolidColorBrush(Color.FromRgb((byte)r, (byte)g, (byte)b));//取反色
            }
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return new SolidColorBrush(Colors.Black);
            else
            {
                SolidColorBrush brush = (SolidColorBrush)value;
                int r = 255 - brush.Color.R;
                int g = 255 - brush.Color.G;
                int b = 255 - brush.Color.B;
                return new SolidColorBrush(Color.FromRgb((byte)r, (byte)g, (byte)b));
            }
        }
    }
    //可见性转布尔值
    public class VisToBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return false;
            else
            {
                Visibility visibility = (Visibility)value;
                if (visibility == Visibility.Visible)
                    return true;
                else
                    return false;
            }
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return Visibility.Hidden;
            else
            {
                bool visible = (bool)value;
                if (visible == true)
                    return Visibility.Visible;
                else
                    return Visibility.Hidden;
            }
        }
    }

    // Bool ↔ Opacity 双向转换器：用于底图开关（Opacity 变更只触发 AffectsRender，不导致 Grid/StackPanel 重排兄弟层）
    public class BoolToOpacityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is double d)
                return d > 0.0;
            return false;
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool b && b)
                return 1.0;
            return 0.0;
        }
    }

    //颜色转笔刷
    public class ColorToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return new SolidColorBrush(Colors.Transparent);
            else
            {
                //MessageBox.Show(value.ToString());

                Color color = (Color)value;
                return new SolidColorBrush(color);
            }
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return Colors.Transparent;
            else
            {
                SolidColorBrush solidColorBrush = (SolidColorBrush)value;
                return solidColorBrush.Color;
            }
        }
    }

    //颜色转笔刷
    public class IndexToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return new SolidColorBrush(Colors.Transparent);
            else
            {
                //MessageBox.Show(value.ToString());

                Color color = (Color)value;
                return new SolidColorBrush(color);
            }
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value.ToString() != "")
                return Colors.Transparent;
            else
            {
                SolidColorBrush solidColorBrush = (SolidColorBrush)value;
                return solidColorBrush.Color;
            }
        }
    }

    //将MainContent缩放的ScaleX/ScaleY换算为选择框描边宽度：5/√(Sx·Sy)
    //使选择框视觉线宽随缩放自动保持恒定（非等比缩放时用几何平均兼顾横竖边）
    public class ScaleToStrokeThicknessConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            try
            {
                double scaleX = System.Convert.ToDouble(values[0]);
                double scaleY = System.Convert.ToDouble(values[1]);
                double product = scaleX * scaleY;
                if (double.IsNaN(product) || double.IsInfinity(product) || product <= 0)
                    return 0.2;   //兜底：与原XAML默认值一致
                return 2.5 / Math.Sqrt(product);
            }
            catch
            {
                return 0.2;
            }
        }
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    //x值和saleX值互换
    public class LayoutXValueConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return 1;
            else
            {
                TransformGroup transformGroup = (TransformGroup)value;
                ScaleTransform st = (ScaleTransform)transformGroup.Children.First(tr => tr is ScaleTransform);
                return st.ScaleX;
            }
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return new TransformGroup();
            else
            {
                ScaleTransform st = new((double)value, (double)value);
                TransformGroup group = new();
                group.Children.Add(st);
                return group;
            }
        }
    }
    public class LayoutYValueConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return 1;
            else
            {
                TransformGroup transformGroup = (TransformGroup)value;
                ScaleTransform st = (ScaleTransform)transformGroup.Children.First(tr => tr is ScaleTransform);
                return st.ScaleY;
            }
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return new TransformGroup();
            else
            {
                ScaleTransform st = new((double)value, (double)value);
                TransformGroup group = new();
                group.Children.Add(st);
                return group;
            }
        }
    }

    // 反向横向缩放：节点区 ScaleX 跟主画布、ScaleY 固定(=ConverterParameter)，为非等比。
    // 文字需按 固定ScaleY / 主画布ScaleX 做 RenderTransform 反向补偿，使文字净缩放回到等比、不被横向拉宽。
    public class InvScaleXValueConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double fixedY;
            if (parameter == null || !double.TryParse(parameter.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out fixedY))
                fixedY = 1.0;
            if (value == null)
                return 1.0;
            TransformGroup transformGroup = (TransformGroup)value;
            ScaleTransform st = (ScaleTransform)transformGroup.Children.First(tr => tr is ScaleTransform);
            double sx = st.ScaleX;
            return sx > 0 ? fixedY / sx : 1.0;
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    //序号转为对应梳栉颜色
    public class CombSeleColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            try
            {
                if (value == null)
                    return new SolidColorBrush(Colors.Black);
                else
                {
                    if ((int)value < MainWindow.combCanvas.Count)
                        return new SolidColorBrush(MainWindow.combCanvas[(int)value].combColor);
                    else
                        return new SolidColorBrush(Colors.Transparent);
                }
            }
            catch
            {
                return new SolidColorBrush(Colors.Transparent);
            }
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return -1;
            else
            {
                if (((SolidColorBrush)value).Color == Colors.Transparent)
                    return -1;
                else
                {
                    for (int i = 0; i < MainWindow.combCanvas.Count; i++)
                    {
                        if (MainWindow.combCanvas[i].combColor == ((SolidColorBrush)value).Color)
                            return i;
                    }
                    return -1;
                }
            }
        }
    }
    //序号转为对应贾卡垫纱效应层颜色
    public class JacCombSeleColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            try
            {
                if (value == null)
                    return new SolidColorBrush(Colors.Black);
                else
                {
                    if ((int)value < MainWindow.JacCombCanvas.Count)
                        return new SolidColorBrush(MainWindow.JacCombCanvas[(int)value].combColor);
                    else
                        return new SolidColorBrush(Colors.Transparent);
                }
            }
            catch
            {
                return new SolidColorBrush(Colors.Transparent);
            }
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return -1;
            else
            {
                if (((SolidColorBrush)value).Color == Colors.Transparent)
                    return -1;
                else
                {
                    for (int i = 0; i < MainWindow.JacCombCanvas.Count; i++)
                    {
                        if (MainWindow.JacCombCanvas[i].combColor == ((SolidColorBrush)value).Color)
                            return i;
                    }
                    return -1;
                }
            }
        }
    }

    //新建机型类型，当为贾卡机型时，贾卡数不能为0，其他机型可为0
    public class JacValueToFalseConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value.ToString() == "0")    //贾卡
                return false;
            else
                return true;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return DependencyProperty.UnsetValue;
        }
    }

    //新建机型类型，当为少梳机型时，贾卡数只能为0
    public class FewCombValueToFalseConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value.ToString() == "1")    //少梳
                return false;
            else
                return true;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return DependencyProperty.UnsetValue;
        }
    }

    //新建机型类型，当为单针床机型时，组织数不能为1*8，当为双针床机型时，组织数不能为1*2
    public class NeedleTypeToSelectedIndexConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value.ToString() == "1")    //单针床
                return false;
            else
                return true;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return DependencyProperty.UnsetValue;
        }
    }

    //新建机型类型，切换机型时，变更贾卡数默认值
    public class CombTypeToSelectedIndexConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value.ToString() == "1")    //少梳
                return 0;
            else
                return 1;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return DependencyProperty.UnsetValue;
        }
    }

    //新建机型类型，切换机型时，切换梳栉数enable
    public class CombTypeToCombNumConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value.ToString() == "0")    //贾卡
                return false;
            else
                return true;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return DependencyProperty.UnsetValue;
        }
    }

    // 贾卡数量转可见性：当只有一个或零个贾卡时，隐藏ContextMenu
    //public class JacBarNumToVisibilityConverter : IValueConverter
    //{
    //    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    //    {
    //        if (value == null)
    //            return Visibility.Collapsed;

    //        int jacBarNum = System.Convert.ToInt32(value);
    //        // 当只有一个或零个贾卡时，隐藏菜单
    //        return jacBarNum > 1 ? Visibility.Visible : Visibility.Collapsed;
    //    }

    //    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    //    {
    //        throw new NotImplementedException();
    //    }
    //}

    // 作用针床（ANB）的双向本地化转换器，兼作该字段取值口径与循环顺序的单一真源。
    // 库里存的历来是中文字面量（新建行 MachineParameterWindow.xaml.cs L517 恒写 "前"），
    // 而列绑定直接把 ANB 当文本显示，所以英文界面下这一列整列露中文。
    // 本类只改“显示”这一层，不动存储格式也不迁移数据：Convert 按当前语言字典给显示文本（F/B/FB），
    // 规范值始终是中文，于是一列数据在中英文下看到的是同一列，写回的也始终是同一套字串，不随语言漂移。
    // 该列已改为“单击轮流切换”（见 MachineParameterWindow 的 ColumnToggle.Kind="anb:ANB" 与 TryToggleCell），
    // 用户不再能自由输入，故 Next(...) 的循环序与历史值归一也放在这里，与显示共用同一张表。
    // 历史值 F/B 本来就是英文显示值，空串与未知值一律原样透传（不改写也不清空），避免“库里有值但界面上看不见”。
    public class NeedleBedDisplayConverter : IValueConverter
    {
        /// <summary>规范值（中文，即库中存量）——与循环序同序。</summary>
        public static readonly string[] CanonicalValues = { "前", "后", "前后" };

        // 规范值 → 语言键
        private static readonly Dictionary<string, string> DisplayKeyMap = new Dictionary<string, string>
        {
            { "前", "NeedleBedF" },
            { "后", "NeedleBedB" },
            { "前后", "NeedleBedFB" },
        };

        // 任意可接受的写法 → 规范值；比较不区分大小写。
        // Fore/Back 是本列还能打字时允许的英文写法（现已改为只读轮流切换，白名单校验一并删除），
        // 库里可能已有存量，且只读编辑框写回时也走 ConvertBack，故保留归一能力。
        private static readonly Dictionary<string, string> CanonicalMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "前", "前" }, { "f", "前" }, { "fore", "前" },
            { "后", "后" }, { "b", "后" }, { "back", "后" },
            { "前后", "前后" }, { "fb", "前后" },
        };

        /// <summary>
        /// 轮流切换：前 → 后 → 前后 → 前。入参为当前存量（允许英文写法与大小写），
        /// 不认识的历史值/空串一律从第一个选项“前”起循环，保证单击总能收敛到合法值。
        /// </summary>
        public static string Next(string stored)
        {
            string canonical = Normalize(stored);
            int index = canonical == null ? -1 : Array.IndexOf(CanonicalValues, canonical);
            return CanonicalValues[(index + 1) % CanonicalValues.Length];
        }

        /// <summary>把任意可接受写法归一为中文规范值；认不出则返回 null。</summary>
        public static string Normalize(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return null;
            return CanonicalMap.TryGetValue(stored.Trim(), out string canonical) ? canonical : null;
        }

        /// <summary>取某规范值在当前语言下的显示文本（入参允许任意写法，缺键回落中文规范值，不静默置空）。</summary>
        public static string DisplayOf(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return string.Empty;
            string canonical = Normalize(stored);
            if (canonical == null) return stored;                                       //未知值透传，不藏数据
            if (!DisplayKeyMap.TryGetValue(canonical, out string key)) return canonical;
            return Application.Current.TryFindResource(key) as string ?? canonical;
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return DisplayOf(value as string);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // 用户打不进字，本方向只服务于双击翻转器：它写的是显示态文本（F/B/FB 或 前/后/前后），
            // 这里归一回中文规范值存库，保证库内存量格式不变；认不出的一律透传，不藏数据。
            string text = value as string;
            if (text == null) return string.Empty;
            return Normalize(text) ?? text;
        }
    }

    // 机号（CombGauge）的双向本地化转换器：库里存 int，0=满(Full)、1=半(Half)，默认 0。
    // 显示按当前语言资源给「满/Full」「半/Half」，写回归一为 int——语言中立，切语言不改库存。
    public class GaugeDisplayConverter : IValueConverter
    {
        /// <summary>取某机号值在当前语言下的显示文本（缺键回落中文，不静默置空）。</summary>
        public static string DisplayOf(int gauge)
        {
            string key = gauge == 1 ? "GaugeHalf" : "GaugeFull";
            return Application.Current.TryFindResource(key) as string ?? (gauge == 1 ? "半" : "满");
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            int v = value is int i ? i : 0;
            return DisplayOf(v);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // 本列只能单击/双击轮流切换，用户打不进字；此方向服务于写回：把当前语言的「半/Half」判成 1，其余一律 0（满）。
            string text = value as string;
            if (string.IsNullOrEmpty(text)) return 0;
            string t = text.Trim();
            string half = Application.Current.TryFindResource("GaugeHalf") as string;
            if ((!string.IsNullOrEmpty(half) && string.Equals(t, half, StringComparison.OrdinalIgnoreCase))
                || t == "半" || string.Equals(t, "Half", StringComparison.OrdinalIgnoreCase))
                return 1;
            return 0;
        }
    }

    #endregion

    // 贾卡梳名显示截断：只保留第一个小数点之前的部分（如 "JB3.1" → "JB3"），无小数点则原样显示。
    // 纯显示层规则，模型仍存完整梳名，供工位解析/仿真等下游按原值读取。
    public class JacStationNameDisplayConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string name = value as string;
            if (string.IsNullOrEmpty(name))
                return string.Empty;
            int idx = name.IndexOf('.');
            return idx >= 0 ? name.Substring(0, idx) : name;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public class RowToIndexConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is DataGridRow row)
            {
                // 获取当前行在DataGrid中的索引（从0开始），加1后变成序号
                return row.GetIndex() + 1;
            }
            return 0;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    //#region 后端的转换
    //class CustomConverter
    //{
    //    //列表转为表达式
    //    public static string ExpressToString(List<(string letter, int repeat)> express)
    //    {
    //        string text = "";
    //        for (int i = 0; i < express.Count; i++)
    //        {
    //            text += express[i].letter + "*" + express[i].repeat;
    //            if (i < express.Count - 1)
    //                text += "+";
    //        }
    //        return text;
    //    }
    //    //表达式转为列表
    //    public static List<(string letter, int repeat)> StringToExpress(string text)
    //    {
    //        List<(string letter, int repeat)> express = new();
    //        string[] splitexp = text.ToLower().Split('+');
    //        int reapt; string name;
    //        foreach (string str in splitexp)
    //        {
    //            if (str.Split('*').Length < 2)//只有一位
    //            {
    //                if (int.TryParse(str, out _)) continue;//为数字
    //                name = str;
    //                reapt = 1;
    //            }
    //            else
    //            {
    //                if (int.TryParse(str.Split('*')[0], out reapt))//第一个是数字
    //                {
    //                    name = str.Split('*')[1];
    //                }
    //                else//第一个不是数字
    //                {
    //                    name = str.Split('*')[0];
    //                    int.TryParse(str.Split('*')[1], out reapt);
    //                }
    //            }
    //            express.Add((name, reapt));
    //        }
    //        return express;
    //    }

    //    //字母转数字（abc→123,aa→27）
    //    public static int LetterToInt(string letter)
    //    {
    //        int retVal = 0;
    //        string col = letter.ToUpper();
    //        for (int iChar = col.Length - 1; iChar >= 0; iChar--)
    //        {
    //            char colPiece = col[iChar];
    //            int colNum = colPiece - 64;
    //            retVal += colNum * (int)Math.Pow(26, col.Length - (iChar + 1));
    //        }
    //        return retVal;//int index = char.ToUpper(c) - 64;
    //    }

    //    //数字转字母（123→abc）
    //    public static string IntToLetter(int i)
    //    {
    //        string columnString = "";
    //        decimal columnNumber = i;
    //        while (columnNumber > 0)
    //        {
    //            decimal currentLetterNumber = (columnNumber - 1) % 26;
    //            char currentLetter = (char)(currentLetterNumber + 65);
    //            columnString = currentLetter + columnString;
    //            columnNumber = (columnNumber - (currentLetterNumber + 1)) / 26;
    //        }
    //        return columnString.ToLower();
    //    }
    //}
    //#endregion

    //#region 字符串扩展处理
    //public static class StringExtensions
    //{
    //    public static string RemoveLineBreaks(this string input)
    //    {
    //        if (input == null)
    //            return null;
    //        else
    //            return Regex.Replace(input, @"[\r\n]+", "");
    //    }
    //}

    //#endregion
}
