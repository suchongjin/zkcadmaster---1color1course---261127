using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarpKnittingCAD.Model;
using WarpKnittingCAD.windows;


namespace WarpKnittingCAD.pages
{
    /// <summary>
    /// AddPatternPage.xaml 的交互逻辑
    /// </summary>
    public partial class PatternCoverPage : Page
    {
        public static List<Color> totalColor = new List<Color>();
        Dictionary<int, Color> currColorDic = new Dictionary<int, Color>();
        MainWindow MainWindow;
        public PatternCoverPage(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            InitializeComponent();
            GetImage();
            currColorDic = MainWindow.currColorDic;
            selectColor.DataContext = currColorDic;
            totalColor = new List<Color>();
        }
        private void GetImage()
        {
            BitmapSource bitmapSource = (BitmapSource)MainWindow.DraggableImage.Source;
            PreviewImage.Source = bitmapSource;
            WriteableBitmap writeableBitmap = new WriteableBitmap((int)bitmapSource.Width, (int)bitmapSource.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null);
            DrawMethods.CopyRectangleRegion(0, 0, writeableBitmap, (BitmapSource)PreviewImage.Source);
            //MainWindow.patternWindow.editMap = writeableBitmap; 
        }
        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            ((Window)this.Parent).Close();
            if (MainWindow.patternWindow != null)
            {
                //确认覆盖
                if (totalColor != null)
                {
                    MainWindow.patternWindow.allEmptyFlag = false;
                    MainWindow.patternWindow.colors = new ObservableCollection<Color>(totalColor);
                }
                //MainWindow.EndAddPattern();
                //MainWindowModel.Instance.StatusPrompt = (String)Application.Current.FindResource("ReadyStatus");
                MainWindow.patternMovePage = new PatternMovePage(MainWindow);
                MainWindow.patternMovePage.WindowState = WindowState.Normal;
                MainWindow.PlacePatternMovePageBottomRight();
                MainWindow.patternMovePage.CoverPattern();
                MainWindow.patternMovePage.ShowDialog();
            }
            else 
			{
                //DrawMethods.SaveWritebitmap(new WriteableBitmap((BitmapSource)PreviewImage.Source), "D:\\BitmapSource58.png");
                //注意：必须用源图“像素尺寸”，不能用 DraggableImage.ActualWidth（那是含缩放/DPI 的屏幕显示尺寸），否则非 100% 缩放下拷贝/泛洪会错位
                BitmapSource previewSource = (BitmapSource)PreviewImage.Source;
                WriteableBitmap writeableTemporary = new WriteableBitmap(previewSource.PixelWidth, previewSource.PixelHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null);
                DrawMethods.CopyRectangleRegion(0, 0, writeableTemporary, (BitmapSource)PreviewImage.Source);
                //DrawMethods.SaveWritebitmap(writeableTemporary, "D:\\BitmapSource58.png");
                //MainWindow.ModifyPixels(writeableTemporary, 0, 0, (int)writeableTemporary.Width, (int)writeableTemporary.Height, totalColor[0]);
                try
                {
                    writeableTemporary.Lock();
                    unsafe
                    {
                        IntPtr pBackBuffer = writeableTemporary.BackBuffer;
                        byte* pBuff = (byte*)pBackBuffer.ToPointer();
                        int index ;
                        //四向泛洪填充，stack防止链过长溢出
                        int BitmapBackBufferStride = writeableTemporary.BackBufferStride;
                        for (int x1 = 0; x1 < writeableTemporary.PixelWidth; x1++)
                        {
                            for (int y1 = 0; y1 < writeableTemporary.PixelHeight; y1++)
                            {
                                index = 4 * x1 + (y1 * BitmapBackBufferStride);
                                Color currentColor = Color.FromArgb(pBuff[index + 3], pBuff[index + 2], pBuff[index + 1], pBuff[index]);//获取当前像素位置颜色
                                if (!totalColor.Contains(currentColor))
                                {
                                    pBuff[index] = 0;
                                    pBuff[index + 1] = 0;
                                    pBuff[index + 2] = 0;
                                    pBuff[index + 3] = 0;
                                }
                            }
                        }
                        writeableTemporary.AddDirtyRect(new Int32Rect(0, 0, writeableTemporary.PixelWidth, writeableTemporary.PixelHeight));
                        //DrawMethods.SaveWritebitmap(writeableTemporary, "D:\\writeableTemporary.png");
                        MainWindow.DraggableImage.Source = writeableTemporary;
                    }
                }
                finally
                {
                    writeableTemporary.Unlock();
                }
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            ((Window)this.Parent).Close();

            totalColor = new List<Color>();
            MainWindow.Show();
            MainWindow.Activate();
            if (MainWindow.patternWindow != null)
            {
                MainWindow.PatternLayout.Hide();   //面板化：原“最小化组织覆盖窗口”等价于临时隐藏组织覆盖面板（不清理）
                MainWindow.EndAddPattern();
                MainWindow.addPatternStateFlag = true;
                MainWindow.DragCnavasState(true);
            }
        }

        private void ReSelectButton_Click(object sender, RoutedEventArgs e)
        {
            MainWindow.patternWindow?.PatternCoverState();
            ((Window)this.Parent).Close();
        }

        private void CheckBox_Checked(object sender, RoutedEventArgs e)
        {
            CheckBox checkBox = (CheckBox)sender;
            if (checkBox.IsChecked == true)
            {
                Color color = currColorDic[int.Parse(checkBox.Content.ToString())];
                if (totalColor.Contains(color)) return;
                totalColor.Add(color);
            }
        }
        private void CheckBox_UnChecked(object sender, RoutedEventArgs e)
        {
            CheckBox checkBox = (CheckBox)sender;
            if (checkBox.IsChecked == false)
            {
                Color color = currColorDic[int.Parse(checkBox.Content.ToString())];
                totalColor.Remove(color);
            }
        }

        private void selectAll_Click(object sender, RoutedEventArgs e)
        {
            // 两个分支仅在勾选/取消布尔值上不同，合并为一个循环
            bool checkAll = selectAll.IsChecked == true;
            for (int i = 0; i < selectColor.Items.Count; i++)
            {
                DependencyObject container = selectColor.ItemContainerGenerator.ContainerFromIndex(i);
                if (container is FrameworkElement)
                {
                    Grid checkBox = VisualTreeHelper.GetChild(container, 0) as Grid;
                    ((CheckBox)checkBox.Children[0]).IsChecked = checkAll;
                }
            }
            // 按钮文本改用资源引用（保留 XAML DynamicResource 语义，语言切换时自动刷新）：
            // 不再判 CNtoENToggle.IsChecked、不再硬编码 "Clear/清空/All/全选"
            selectAll.SetResourceReference(ContentControl.ContentProperty, checkAll ? "Clear" : "SelectAll");
        } 
    }
}
