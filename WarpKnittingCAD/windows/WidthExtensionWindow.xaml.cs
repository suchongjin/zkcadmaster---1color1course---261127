using System;
using System.Collections.Generic;
using System.Data;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ControlzEx.Standard;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// WidthExtensionWindow.xaml 的交互逻辑
    /// </summary>
    public partial class WidthExtensionWindow : Window
    {
        public bool loadedFlag = false;
        /// <summary>
        /// 豁免"排列引用块被归 0"的前置校验（OKButton_Click 内）。默认 false＝界面路径照常校验。
        /// 本处理器还被 PasteCopyToColumn 与 VampAutoArrayWin 以代码直调（headless：Window_Loaded + loadedFlag=true +
        /// 直接 OKButton_Click(null,null)，窗口从未 Show 过），那条校验是给"手工把花宽改成 0"设计的；
        /// 自动化路径只会把目标列宽度灌成 &gt;0、从不删块，套上去只会误伤，故由调用方显式声明豁免。
        /// 新增校验前务必先 grep 本处理器有无代码直调点（项目既有教训）。
        /// </summary>
        public bool skipUsedBlockGuard = false;
        private MainWindow MainWindow;
        DataTable dt = new DataTable();         //用于计算表达式
        private List<string> inputValid = new List<string>() { "a", "b", "c", "d", "e", "f", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "+", "*" };
        private int height;

        /// <summary>
        /// 本次「确定」是否真的改动了工程数据；由调用方（MainWindow.WidthExtensionButton_Click）决定要不要记步。
        /// 判据＝开窗时快照 vs 确定后的四项 live 字段：basicWidths / basicHeights / expressList / fullWidth 全等即视为未改。
        /// 快照必须取字段本体、不能取控件初值：Window_Loaded 回填花宽用的是位图宽（见本方法内 basicImages[..].Width），
        /// 而 OKButton_Click 写回的是 basicWidths 数组，两者不同源——以初值为准时，一旦某块「位图宽≠basicWidths」，
        /// 用户开窗后原样点确定也会静默改写 basicWidths，却被判成「没改」而漏记步（漏记步比多打一个 * 严重得多）。
        /// 快照没取到（Window_Loaded 未跑过）时保守判「已改」，退回旧行为。
        /// </summary>
        public bool Applied { get; private set; }
        private int[] snapWidths;               //开窗时的 basicWidths 副本
        private int[] snapHeights;              //开窗时的 basicHeights 副本
        private string snapExpress;             //开窗时的排列（与 ExpressionText 同一序列化口径）
        private int snapFullWidth;              //开窗时的门幅

        public WidthExtensionWindow(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            this.Owner = mainWindow;
            InitializeComponent();
        }

        public void Window_Loaded(object sender, RoutedEventArgs e)
        {
            loadedFlag = true;
            if (MainWindow.jacVarCanvas.Count > 0)
                height = (int)MainWindow.totalBmpHeight;
            // 上界钳到 WidthUni.Children.Count，只填 A-F、忽略草稿位（钳位语义见 MainWindow.BlockIterBound）
            for (int i = 0; i < MainWindow.BlockIterBound(MainWindow.basicImages[MainWindow.seleJacIndex].Count, WidthUni.Children.Count); i++)
            {
                if (MainWindow.basicImages[MainWindow.seleJacIndex][i] == null)
                    ((TextBox)WidthUni.Children[i]).Text = 0.ToString();
                else
                    ((TextBox)WidthUni.Children[i]).Text = MainWindow.basicImages[MainWindow.seleJacIndex][i].Width.ToString();
            }
            //花高只读列：取各块权威高度 basicHeights[i]（int[6]，空块为 0），仅展示不可改
            for (int i = 0; i < MainWindow.basicHeights.Length && i < HeightUni.Children.Count; i++)
                ((TextBlock)HeightUni.Children[i]).Text = MainWindow.basicHeights[i].ToString();
            ExpressionText.Text = CustomConverter.ExpressToString(MainWindow.expressList);
            FullWidthText.Text = MainWindow.fullWidth.ToString();          //回显门幅
            //留一份「开窗时」的数据快照，作为 OKButton_Click 末尾 Applied 的比较基准（取字段本体，理由见 Applied 注释）
            snapWidths = MainWindow.basicWidths == null ? null : (int[])MainWindow.basicWidths.Clone();
            snapHeights = MainWindow.basicHeights == null ? null : (int[])MainWindow.basicHeights.Clone();
            snapExpress = CustomConverter.ExpressToString(MainWindow.expressList);
            snapFullWidth = MainWindow.fullWidth;
        }
        private void UpdateText(object sender, TextChangedEventArgs e)
        {
            if (((TextBox)sender).Text.Equals(string.Empty))
            {
                ((TextBox)sender).Text = "";
                ((TextBox)sender).CaretIndex = ((TextBox)sender).Text.Length;
            }
            CalculateWidth();
        }
        private bool CalculateWidth()
        {
            if (!loadedFlag || ExpressionText.Text.Length == 0) return false;

            string last = ExpressionText.Text.Substring(ExpressionText.Text.Length - 1);
            //if (!int.TryParse(last, out _) && !Regex.IsMatch(last.ToLower(), @"[a-f]"))         //结尾不为数字也不为变量
            //    return false;//有底下inputValid.Contains(current.ToLower())  判断就够了

            bool alphabetFlag = false;
            for (int i = 0; i < ExpressionText.Text.Length; i++)
            {
                string current = ExpressionText.Text[i].ToString();

                if (!inputValid.Contains(current.ToLower()))
                    return false;

                if (Regex.IsMatch(current.ToLower(), @"[a-f]"))         //变量前后不为运算则返回
                {
                    alphabetFlag = true;
                    if (i - 1 >= 0 && !ExpressionText.Text[i - 1].ToString().Equals("*") && !ExpressionText.Text[i - 1].ToString().Equals("+"))
                        return false;
                    if (i + 1 < ExpressionText.Text.Length && !ExpressionText.Text[i + 1].ToString().Equals("*") && !ExpressionText.Text[i + 1].ToString().Equals("+"))
                        return false;
                }
                else if (current.Equals("*") || current.Equals("+"))    //运算前后是运算则返回
                {
                    if (current.Equals("+"))
                    {
                        if (!alphabetFlag)
                            return false;
                        else
                            alphabetFlag = false;
                    }
                    if (i - 1 >= 0 && (ExpressionText.Text[i - 1].ToString().Equals("*") || ExpressionText.Text[i - 1].ToString().Equals("+")))
                        return false;
                    if (i + 1 < ExpressionText.Text.Length && (ExpressionText.Text[i + 1].ToString().Equals("*") || ExpressionText.Text[i + 1].ToString().Equals("+")))
                        return false;
                }
                if (i == ExpressionText.Text.Length - 1)
                {
                    if (!alphabetFlag)
                        return false;
                    else
                        alphabetFlag = false;
                }
            }
            string expression = ExpressionText.Text.ToLower().Replace("a", ((TextBox)WidthUni.Children[0]).Text)
                .Replace("b", ((TextBox)WidthUni.Children[1]).Text)
                .Replace("c", ((TextBox)WidthUni.Children[2]).Text)
                .Replace("d", ((TextBox)WidthUni.Children[3]).Text)
                .Replace("e", ((TextBox)WidthUni.Children[4]).Text)
                .Replace("f", ((TextBox)WidthUni.Children[5]).Text);
            try
            {
                TotalWidthText.Text = dt.Compute(expression, null).ToString();
                //beforeRight = ExpressionText.Text;
                return true;
            }
            catch
            {
                //TotalWidthText.Text = (string)Application.Current.FindResource("Err_CalcFail");   
				TotalWidthText.Text = (String)Application.Current.FindResource("CalculationError");
                return false;
            }
        }
        /*private void ExpressionText_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            string last = ExpressionText.Text.Substring(ExpressionText.Text.Length - 1);
            if (!inputValid.Contains(e.Text.ToLower()) ||
                ((last.Equals("*") || last.Equals("+")) && (e.Text.Equals("*") || e.Text.Equals("+"))) ||
                (!last.Equals("*") && !last.Equals("+") && Regex.IsMatch(e.Text.ToLower(), @"[a-f]")) ||
                (Regex.IsMatch(e.Text.ToLower(), @"[a-f]") && int.TryParse(last, out _)))//如果不包含指定字符/运算符前为运算符/变量前不为运算/数字前为变量
            {
                e.Handled = true;//不作数
                ExpressionText.Text = beforeRight;
                ExpressionText.CaretIndex = ExpressionText.Text.Length;
            }
        }*/

        private void AcceptIntInput(object sender, TextCompositionEventArgs e)
        {
            Regex regex = new Regex("[^0-9]+");
            e.Handled = regex.IsMatch(e.Text);
            //if (e.Handled) ((TextBox)sender).CaretIndex = ((TextBox)sender).Text.Length;
        }
        //不需要导入图片进行扩展
        //private void ImportButtonClick(object sender, RoutedEventArgs e)
        //{
        //    Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog() { Filter = "图片(*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.png;*.jpeg;*.bmp" };
        //    if (openFileDialog.ShowDialog() == true)
        //    {
        //        BitmapImage bitmapSource = new BitmapImage(new Uri(openFileDialog.FileName));
        //        if (height == 0 || height == bitmapSource.PixelHeight)
        //        {
        //            int index = int.Parse(((Button)sender).Tag.ToString());
        //            ((TextBox)WidthUni.Children[index]).Text = bitmapSource.PixelWidth.ToString();
        //            ((Image)((Border)ImageUni.Children[index]).Child).Source = bitmapSource;
        //            height = bitmapSource.PixelHeight;
        //        }
        //        else
        //        {
        //            MessageBox.Show("花高不符合！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        //        }
        //    }
        //}
        public void OKButton_Click(object sender, RoutedEventArgs e)
        {
            if (!CalculateWidth() && loadedFlag)
                TotalWidthText.Text = (string)Application.Current.FindResource("ErrExprInvalid");// TotalWidthText.Text = "请检查表达式是否合法！";
            MainWindow.changeDataPoint = new List<(int, int)>();
            if (!CalculateWidth())
            {
				  MessageBox.Show((String)Application.Current.FindResource("WidthOrExpressionError"), 
                      (string)Application.Current.FindResource("Prompt"), 
                      MessageBoxButton.OK, 
                      MessageBoxImage.Warning);
                return;
            }
            //删除贾卡块前的引用校验（用户裁决：删块之前先判断排列公式是否还在使用该块）。
            //把某块花宽改成 0 等于删块：BasicImageFromSize 会把 basicImages[..][i] 置 null，而
            //CreateJacFromData 仍按 expressList 为那个字母建图层，图层 ImageSource 就成了 null，
            //ComposeLayersToBitmap 首行强转 items[0].ImageSource 取 Format 当场 NRE
            //（实测日志：GetWholeImageColors → ComposeLayersToBitmap ImageProcessing.cs:175，表现为点"确定"后报程序异常）。
            //只拦"该块本来有内容、本次被归 0、且排列在引用它"这一真删除场景：历史遗留的"排列引用 0 宽块"
            //不在本次改动范围，一并拦会把用户锁死在本窗口（既改不动也关不掉）。
            //headless 直调方（副本粘贴、鞋面自动排列）只灌宽不删块，按 skipUsedBlockGuard 豁免。
            if (!skipUsedBlockGuard)
            {
                string referencedLetters = Regex.Replace(ExpressionText.Text ?? "", "[^a-zA-Z]+", "").ToLowerInvariant();
                for (int i = 0; i < 6 && i < WidthUni.Children.Count; i++)
                {
                    if (referencedLetters.IndexOf((char)('a' + i)) < 0) continue;           //排列没用到这块，归 0 随便
                    if (!int.TryParse(((TextBox)WidthUni.Children[i]).Text, out int newWidth)) continue;
                    if (newWidth > 0 || MainWindow.basicWidths[i] <= 0) continue;           //没归 0 / 本来就是空块，都不算删
                    MessageBox.Show(string.Format((String)Application.Current.FindResource("WidthInUseByExpression"), (char)('A' + i)),
                        (string)Application.Current.FindResource("Prompt"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }
            }
            //此处不做门幅（总花宽 ≥ 门幅×机号）校验：鞋面自动排列 VampAutoArrayWin 会直接调本方法把各列位置（B~F）建成扩展花宽，
            //单个位置的宽度天然远小于整机全幅针数，在此拦截属误报（且 return 会让 basicWidths 写入与后续重建全部不执行，表现为“弹错且位置没建成”）；
            //门幅校验统一放在导出上机工艺文件时（MainWindow.ExportButtonCore，项目文件 .zkp 不参与）。
            int.TryParse(FullWidthText.Text.Trim(), out int fullWidth);
            if (fullWidth > 0)
                MainWindow.fullWidth = fullWidth;               //保存门幅，KMO导出mc_breite_zoll用
            for (int i = 0; i < 6; i++)
            {
                MainWindow.basicWidths[i] = int.Parse(((TextBox)WidthUni.Children[i]).Text);
                if (MainWindow.basicHeights[i]==0 && MainWindow.basicWidths[i]!=0) 
                {
                    MainWindow.basicHeights[i] = MainWindow.basicHeights[0];
                }
            }
            //花高一致性检查：判据已抽到 MainWindow.FindExpressHeightMismatch，与工具栏「扩展页面」按钮共用同一口径。
            //调用位置不动：仍必须在 basicWidths/basicHeights 写回之后、expressList 写回之前——
            //比的是「新高度 × 文本框里待写入的公式」，换个位置就变成拿旧高度或旧公式去比，判据会失真。
            string heightMismatch = MainWindow.FindExpressHeightMismatch(ExpressionText.Text, MainWindow.basicHeights);
            if (heightMismatch != null)
            {
                MessageBox.Show(heightMismatch + (String)Application.Current.FindResource("HeightMismatchMergeNotAllowed"),
                  (string)Application.Current.FindResource("Prompt"),
                  MessageBoxButton.OK,
                  MessageBoxImage.Warning);
                return;
            }

            MainWindow.expressList = MainWindow.DeepCopy(CustomConverter.StringToExpress(ExpressionText.Text));
            MainWindow.ExpressTextbox.Text = CustomConverter.ExpressToString(MainWindow.expressList);
            MainWindow.BasicImageFromSize(MainWindow.basicWidths, MainWindow.basicHeights);
            //MainWindow.CreateJacFromData(MainWindow.totalBmpHeight, MainWindow.expressList);
            //if (MainWindow.currentJacStyleIndex != -1)//沿用之前的主体花型
            //    MainWindow.SelectOneBasicImage(MainWindow.currentJacStyleIndex);
            MainWindow.ShowAllBasicImage();             //自动切换为扩展花型
            MainWindow.SetScaleRatio(MainWindow.verDensity, MainWindow.horDensity);//重新设置宽高比后居中
            if (MainWindow.Simulation_2DButton.IsChecked == true)
            {
                MainWindow.UpdateDraw2D();
            }
            MainWindow.UpdateJacSize();
            MainWindow.ExtendedCreateConnectJacCombNew();
            //只有真改了数据才让调用方记步。开窗后原样点确定（四项字段没动）时，上面的重建与切扩展页照旧执行
            //（用户裁决：保留既有动线，本次只摘「记步/打标题 *」这一件事），仅 Applied=false 使调用方跳过 DoStep。
            Applied = !DataUnchanged();
            this.Close();
        }

        /// <summary>四项 live 字段与开窗时快照是否完全一致；任何一项取不到、长度不符或不等都返回 false（保守算「已改」）。</summary>
        private bool DataUnchanged()
        {
            if (snapWidths == null || snapHeights == null) return false;
            if (MainWindow.basicWidths == null || MainWindow.basicHeights == null) return false;
            if (snapWidths.Length != MainWindow.basicWidths.Length) return false;
            if (snapHeights.Length != MainWindow.basicHeights.Length) return false;
            for (int i = 0; i < snapWidths.Length; i++)
                if (snapWidths[i] != MainWindow.basicWidths[i]) return false;
            for (int i = 0; i < snapHeights.Length; i++)
                if (snapHeights[i] != MainWindow.basicHeights[i]) return false;
            if (snapExpress != CustomConverter.ExpressToString(MainWindow.expressList)) return false;
            if (snapFullWidth != MainWindow.fullWidth) return false;
            return true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            //取消不改任何 live 字段（只 Close），Applied 保持初值 false → 调用方不记步、不打 *
            this.Close();
        }
        /*
        private int GetCorrespondInt(string letter)
        {
            switch (letter)
            {
                case "a":
                    return int.Parse(((TextBox)WidthUni.Children[0]).Text);
                case "b":
                    return int.Parse(((TextBox)WidthUni.Children[1]).Text);
                case "c":
                    return int.Parse(((TextBox)WidthUni.Children[2]).Text);
                case "d":
                    return int.Parse(((TextBox)WidthUni.Children[3]).Text);
                case "e":
                    return int.Parse(((TextBox)WidthUni.Children[4]).Text);
                case "f":
                    return int.Parse(((TextBox)WidthUni.Children[5]).Text);
                default:
                    return 0;
            }
        }*/

    }
}
