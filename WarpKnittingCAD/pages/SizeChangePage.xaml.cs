using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WarpKnittingCAD.pages
{
    /// <summary>
    /// SizeChangePage.xaml 的交互逻辑
    /// </summary>
    public partial class SizeChangePage : Page
    {
        MainWindow MainWindow;
        int beforeWidth, beforeHeight;
        double factor, scalex, scaley = 1;
        bool _syncing;   //宽高锁定联动的重入保护，避免相互回写把正在输入的框清成 0（导致 040）
        public SizeChangePage(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            InitializeComponent();
            if (mainWindow.jacVarCanvas.Count < 1) return;
            beforeWidth = mainWindow.totalBmpWidth;
            beforeHeight = (int)mainWindow.jacVarCanvas[0].ImageSource.Height * 2;
            factor = (double)beforeWidth / (double)beforeHeight;
            BeforeSize.Content = (string)Application.Current.FindResource("FullSize") +string.Format("{0}×{1}", beforeWidth, beforeHeight);
            WidthTextBox.Text = beforeWidth.ToString();
            HeightTextBox.Text = beforeHeight.ToString();
        }
        private void AcceptIntInput(object sender, TextCompositionEventArgs e)
        {
            Regex regex = new Regex("[^0-9]+");
            e.Handled = regex.IsMatch(e.Text);
        }
        private void WidthTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            //允许清空后重新输入：空/非法值仅按 0 参与换算，绝不回写文本，从根本上消除 20→40 变成 040 的前导 0（是否合法由“确认”统一校验）
            double w = double.TryParse(WidthTextBox.Text, out double pw) ? pw : 0;
            scalex = w / (double)beforeWidth;
            WidthScaleLabel.Content = (100 * scalex).ToString("f0") + "%";
            if (LockCheckBox.IsChecked == true && !_syncing)
            {
                _syncing = true;                                     //联动改高时置位，阻止 Height 处理再回写 Width 把输入清成 0
                HeightTextBox.Text = (w / factor).ToString("f0");
                _syncing = false;
            }
        }

        private void HeightTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            //同 Width：空/非法值按 0 参与换算且不回写文本，避免前导 0；合法性在 OkButton_Click 统一拦截
            double h = double.TryParse(HeightTextBox.Text, out double ph) ? ph : 0;
            scaley = h / (double)beforeHeight;   //高度缩放比，与 scalex 对称，供 A 方案按等比缩放基本图高度
            HeightScaleLabel.Content = (100 * scaley).ToString("f0") + "%";
            if (LockCheckBox.IsChecked == true && !_syncing)
            {
                _syncing = true;                                     //联动改宽时置位，阻止 Width 处理再回写 Height
                WidthTextBox.Text = (factor * h).ToString("f0");
                _syncing = false;
            }
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            //输入校验：编辑期允许为空，仅在点击“确认”时拦截空/非法输入（文案取自语言字典，支持中英文切换）
            if (!int.TryParse(WidthTextBox.Text, out int widthValue) || widthValue <= 0)
            {
                MessageBox.Show((string)Application.Current.FindResource("PatternWidthPositiveInteger"), (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            if (!int.TryParse(HeightTextBox.Text, out int heightValue))
            {
                MessageBox.Show((string)Application.Current.FindResource("PatternHeightPositiveInteger"), (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            if ((heightValue & 1) != 0)   //奇数
            {
                MessageBox.Show((string)Application.Current.FindResource("ErrPatternHeight"), (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            // 花高横列数
            scalex = (double)widthValue / (double)beforeWidth;   //以确认时的实际输入为准，避免与联动过程中的瞬时值不一致
            MainWindow.newPtnHeight = heightValue;

            if (MainWindow.newPtnHeight <= 0)
            {
                MessageBox.Show((string)Application.Current.FindResource("PatternHeightPositiveInteger"), (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            for (int l = 0; l < MainWindow.basicImages.Length; l++)//改变大小只改变所有贾卡的当前图(ABCDEF),例卡1A,2A,3A
            {
                if (MainWindow.basicImages[l] == null) continue;
                //for (int i = 0; i < MainWindow.basicImages[l].Count; i++)
                {
                    if (MainWindow.basicImages[l][MainWindow.currentJacStyleIndex] != null)
                    {
                        MainWindow.basicWidths[MainWindow.currentJacStyleIndex] = (int)Math.Round(scalex * MainWindow.basicImages[l][MainWindow.currentJacStyleIndex].Width);
                        MainWindow.basicHeights[MainWindow.currentJacStyleIndex] = (int)Math.Round(scaley * MainWindow.basicImages[l][MainWindow.currentJacStyleIndex].Height);   //A 方案：高度同步缩放并写回 basicHeights（UpdateCanvas 的画布高度取自此字段），避免只放大宽度导致比例失真、还原视图后整体变小
                        //MainWindow.basicImages[l][i] = ImageProcessing.SetNearColor(
                        //    ImageProcessing.RescaleBitmap((WriteableBitmap)MainWindow.basicImages[l][i], MainWindow.widths[i], height), MainWindow.hsvColors, MainWindow.standardColors);
                        MainWindow.basicImages[l][MainWindow.currentJacStyleIndex] = ImageProcessing.ResizeBitmapSource((WriteableBitmap)MainWindow.basicImages[l][MainWindow.currentJacStyleIndex], MainWindow.basicWidths[MainWindow.currentJacStyleIndex], MainWindow.basicHeights[MainWindow.currentJacStyleIndex], System.Windows.Media.BitmapScalingMode.NearestNeighbor);//临近色缩放
                        var colorArray = ImageProcessing.RecordColorToArray((WriteableBitmap)MainWindow.basicImages[l][MainWindow.currentJacStyleIndex], MainWindow.standardColors);//通过位图转换为colorDatas
                        MainWindow.colorDatas[l][MainWindow.currentJacStyleIndex] = colorArray;
                        MainWindow.JacCombCanvasAll[l][MainWindow.currentJacStyleIndex] = null;
                        MainWindow.basicPreviewImages[l][MainWindow.currentJacStyleIndex] = new WriteableBitmap((int)MainWindow.basicImages[l][MainWindow.currentJacStyleIndex].Width, MainWindow.BmpRowsOf(MainWindow.newPtnHeight), 96, 96, PixelFormats.Bgra32, null);
                        MainWindow.basicColorHiddenImages[l][MainWindow.currentJacStyleIndex] = new WriteableBitmap((int)MainWindow.basicImages[l][MainWindow.currentJacStyleIndex].Width, MainWindow.BmpRowsOf(MainWindow.newPtnHeight), 96, 96, PixelFormats.Bgra32, null);
                        if (MainWindow.currentJacStyleIndex < MainWindow.previewCanvas.Count)
                            MainWindow.previewCanvas[MainWindow.currentJacStyleIndex] = null;
                    }
                    else 
                    {
                        MainWindow.basicWidths[MainWindow.currentJacStyleIndex] = 0;
                        MainWindow.basicHeights[MainWindow.currentJacStyleIndex] = 0;
                    }
                }
            }
            //缩放后重建位图行数：走 BmpRowsOf，不再写死偶/奇分支（F=2 时与原式逐位等价）
            MainWindow.totalBmpHeight = MainWindow.BmpRowsOf(MainWindow.newPtnHeight);

            //MainWindow.BasicImageFromSize(MainWindow.basicWidths, MainWindow.basicHeights);
            MainWindow.CreateJacFromData(MainWindow.totalBmpHeight, MainWindow.expressList);
            //MainWindow.UpdateExpressCanvas(MainWindow.widths, height, MainWindow.expressList[MainWindow.seleJacIndex]);
            if (MainWindow.currentJacStyleIndex != -1)
                MainWindow.SelectOneBasicImage(MainWindow.currentJacStyleIndex);
            // 同步主图引用：ResizeBitmapSource 替换了 basicImages[l][currentJacStyleIndex] 的对象引用，
            // SelectOneBasicImage 只重建显示不更新 jacImage；包边等工具直接读 jacImage，须同步。
            if (MainWindow.seleJacIndex >= 0 && MainWindow.basicImages[MainWindow.seleJacIndex] != null
                && MainWindow.currentJacStyleIndex >= 0 && MainWindow.currentJacStyleIndex < MainWindow.basicImages[MainWindow.seleJacIndex].Count)
                MainWindow.jacImage = MainWindow.basicImages[MainWindow.seleJacIndex][MainWindow.currentJacStyleIndex] as WriteableBitmap;
            MainWindow.OptimalSizeButton_Click(sender, e);//还原视图
            ((Window)this.Parent).Close();
            MainWindow.UpdateJacSize();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            ((Window)this.Parent).Close();
        }
    }
}
