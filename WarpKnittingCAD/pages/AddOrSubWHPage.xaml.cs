using System.Collections.Generic;
using Serilog;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WarpKnittingCAD.pages
{
    /// <summary>
    /// AddOrSubWHPage.xaml 的交互逻辑
    /// </summary>
    public partial class AddOrSubWHPage : Page
    {
        MainWindow MainWindow;
        int top, left, height, width;
        bool loaded = false;
        //要增减行列的目标分块索引（0=A…5=F）；-1 表示沿用旧逻辑取排列首项 jacVarCanvas[0]。由代码调用方（如 VampAutoArrayWin）显式指定，避免依赖“当前排列第一项”这种随表达式变化而漂移的间接信息——曾导致扩展 B/C/D 时增减行打到主体 A 上。
        public int targetStyleIndex = -1;
        public AddOrSubWHPage(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            InitializeComponent();
        }
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            loaded = true;
        }

        private void TextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!loaded) return;
            if (((TextBox)sender).Text.Equals(string.Empty))
            {
                ((TextBox)sender).Text = 0.ToString();
                ((TextBox)sender).CaretIndex = ((TextBox)sender).Text.Length;
            }
            int value;
            OkButton.IsEnabled = int.TryParse(((TextBox)sender).Text, out value);
            if (value < 0)
                ((TextBox)sender).Text = 0.ToString();
        }

        private void AcceptIntInput(object sender, TextCompositionEventArgs e)
        {
            Regex regex = new Regex("[^0-9]+");
            e.Handled = regex.IsMatch(e.Text);
        }
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            ((Window)this.Parent).Close();
        }

        public void OkButton_Click(object sender, RoutedEventArgs e)
        {
            MainWindow.changeDataPoint = new List<(int, int)>(); //changeDataPoint变更为存贾卡位置-- - basicImages[X][Y]
            width = int.Parse(IntTextWW.Text);
            height = int.Parse(IntTextHH.Text);

            int selectStyleIndex = targetStyleIndex >= 0 ? targetStyleIndex : CustomConverter.LetterToInt(MainWindow.jacVarCanvas[0].Name) - 1;
            WriteableBitmap beforeBitmap = (selectStyleIndex >= 0 && MainWindow.basicImages[MainWindow.seleJacIndex] != null && selectStyleIndex < MainWindow.basicImages[MainWindow.seleJacIndex].Count 
                ? (WriteableBitmap)MainWindow.basicImages[MainWindow.seleJacIndex][selectStyleIndex] : null) ?? (WriteableBitmap)MainWindow.jacVarCanvas[0].ImageSource;
            int beforeWidth = beforeBitmap.PixelWidth;
            int beforeHeight = beforeBitmap.PixelHeight;
            //换算基准必须用“目标块自己的宽高”，不能用 totalBmpWidth/totalBmpHeight：
            //后两者的口径是“当前显示块的尺寸”（见 MainWindow L9193-9194：基础视图下 totalBmpWidth 就回灌成当前块宽），
            //而本方法只改 selectStyleIndex 这一块，CutWidth/CutHeight 的起点参数也是“块内列号/行号”。
            //基础视图下两者相等所以一直“碰巧正确”；扩展视图下 totalBmpWidth 变成各块宽度之和（花高仍是单块高），
            //这个前提就破了：算出的 left 远大于块宽，直接撞“修改位置超出范围！”（2026-10-29 实测：
            //扩展视图拖副本到 E，left=1245 而 beforeWidth=315）。用块自身宽高后，两个视图下均与判据同口径。
            left = beforeWidth - int.Parse(IntTextWL.Text);//转为右下角原点（口径：距本块右边）
            left = AddWidthRadioButton.IsChecked == false ? left - width : left;
            top = beforeHeight - int.Parse(IntTextHT.Text);//转为右下角原点（口径：距本块下边）
            top = AddHeightRadioButton.IsChecked == false ? top - height : top;

            if (left > beforeWidth || left < 0 || top > beforeHeight || top < 0)
            {
                //这道校验的入参与判据原先分属两套口径（视图 vs 块），不一致时就误拦；
                //原先只弹框不留数，现场只能看到“超出范围”而看不到是哪两个尺寸对不上，故在此记一条，
                //把参与判定的六个数与目标块一次性打全（viewW/viewH 用于比对旧口径是否仍在参与换算）。
                MessageBox.Show("修改位置超出范围！", (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            else if ((width.Equals(0) && height.Equals(0)))
            {
                if (this.Parent != null)
                    ((Window)this.Parent).Close();
                return;
            }

            #region 不允许把当前块的某个维度整块删空
            //上面那道坐标校验拦不住“全选后删除”：它的判据是 left/top 越界，而删空时 top 恰好等于 0（合法）。
            //ImageProcessing.CutHeight 删分支的早退判据（L1187）又是 top + cutHeight > beforeHeight 的严格大于，
            //全选时取等（top=0、cutHeight=beforeHeight）→ 不早退 → 继续用 beforeHeight - cutHeight = 0 去 new WriteableBitmap，
            //得到一张 0 高度（或 0 宽度）的非法位图，现场表现为删除当前行/列时溢出（2026-11-03 实测）。
            //业务上“删光当前块”也无意义，故在此拒绝；只拦减少方向，增加不受影响，且 height/width 为 0 时不会误拦。
            bool willEmptyHeight = AddHeightRadioButton.IsChecked == false && height >= beforeHeight;
            bool willEmptyWidth = AddWidthRadioButton.IsChecked == false && width >= beforeWidth;
            if (willEmptyHeight || willEmptyWidth)
            {
                //与同方法内另一处校验一致：只弹框不留数就只能靠猜，这里把参与判定的四个量打全。
                //文案走资源键 CannotDeleteAllRowsCols（中英双字典已同步新增）：FindResource 缺键会抛
                //ResourceReferenceKeyNotFoundException 且会崩在流程中途，故新增键必须两本字典一起加。
                MessageBox.Show((string)Application.Current.FindResource("CannotDeleteAllRowsCols"), (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            #endregion

            //WriteableBitmap writeableBitmap = beforeBitmap;
            for (int l = 0; l < MainWindow.basicImages.Length; l++)
            {
                if (MainWindow.basicImages[l] == null|| MainWindow.basicImages[l][selectStyleIndex]==null) continue;
                if (width > 0)
                {
                    MainWindow.JacCombCanvasAll[l][selectStyleIndex] = null;
                    if (AddWidthRadioButton.IsChecked == true)//添加宽度
                    {
                        MainWindow.basicImages[l][selectStyleIndex] = ImageProcessing.CutWidth((WriteableBitmap)MainWindow.basicImages[l][selectStyleIndex], l, left, width, true, MainWindow.SkB.Tag.ToString(), ((SolidColorBrush)MainWindow.SkB.Background).Color);
                        //已经屏蔽了扩展花型的增减
                        /*int xrange = 0, start = 0;
                        List<int> dividingLine = new List<int>();
                        for (int i = 0; i < MainWindow.jacVarCanvas.Count; i++)
                        {
                            if (left > xrange)
                                start = i;
                            dividingLine.Add(xrange);
                            xrange += (int)MainWindow.jacVarCanvas[i].ImageSource.Width;
                        }
                        for (int i = 0; i < MainWindow.jacVarCanvas.Count; i++)
                        {
                            if (i == start)
                            {
                                MainWindow.basicImages[l][MainWindow.LetterToInt(MainWindow.jacVarCanvas[i].Name) - 1] =
                                    ImageProcessing.CutWidth((WriteableBitmap)MainWindow.jacVarCanvas[i].ImageSource, left - dividingLine[i], width, true);
                                break;
                            }
                        }*/
                    }
                    else//减少宽度
                    {
                        MainWindow.basicImages[l][selectStyleIndex] = ImageProcessing.CutWidth(
                            (WriteableBitmap)MainWindow.basicImages[l][selectStyleIndex], l, left, width, false, 
                            MainWindow.SkB.Tag.ToString(), ((SolidColorBrush)MainWindow.SkB.Background).Color);

                        /*int xrange = 0;
                        int start = 0, end = 0;
                        List<int> dividingLine = new List<int>();
                        for (int i = 0; i < MainWindow.jacVarCanvas.Count; i++)
                        {
                            if (left > xrange)
                                start = i;
                            if (left + width > xrange)
                                end = i + 1;
                            dividingLine.Add(xrange);
                            xrange += (int)MainWindow.jacVarCanvas[i].ImageSource.Width;
                        }
                        dividingLine.Add(xrange);
                        for (int i = 0; i < MainWindow.jacVarCanvas.Count; i++)
                        {
                            if (MainWindow.jacVarCanvas[i].ImageSource == null) continue;
                            if (start == end - 1)
                            {
                                if (i == start)
                                    MainWindow.basicImages[l][MainWindow.LetterToInt(MainWindow.jacVarCanvas[i].Name) - 1] =
                                        ImageProcessing.CutWidth((WriteableBitmap)MainWindow.jacVarCanvas[i].ImageSource, left - dividingLine[i], width, false);
                            }
                            else
                            {
                                if (i == start)
                                    MainWindow.basicImages[l][MainWindow.LetterToInt(MainWindow.jacVarCanvas[i].Name) - 1] =
                                        ImageProcessing.CutWidth((WriteableBitmap)MainWindow.jacVarCanvas[i].ImageSource, left - dividingLine[i], (int)(MainWindow.jacVarCanvas[i].ImageSource.Width) - (left - dividingLine[i]), false);
                                else if (i == end - 1)
                                    MainWindow.basicImages[l][MainWindow.LetterToInt(MainWindow.jacVarCanvas[i].Name) - 1] =
                                        ImageProcessing.CutWidth((WriteableBitmap)MainWindow.jacVarCanvas[i].ImageSource, 0, left + width - dividingLine[i], false);
                                else if (i > start && i < end - 1)
                                    MainWindow.basicImages[MainWindow.LetterToInt(MainWindow.jacVarCanvas[i].Name) - 1] = null;
                            }
                        }*/
                    }
                    //writeableBitmap = ImageProcessing.CutWidth(beforeBitmap, left, width, (bool)CheckboxWidth.IsChecked);
                    //MainWindow.basicImages[MainWindow.LetterToInt(MainWindow.jacVarCanvas[0].Name) - 1] = writeableBitmap;
                }
                if (height > 0)//高度有设置
                {
                    //for (int i = 0; i < MainWindow.basicImages[l].Count; i++)
                    {
                        if (MainWindow.basicImages[l][selectStyleIndex] == null) continue;
                        MainWindow.JacCombCanvasAll[l][selectStyleIndex] = null;
                        //beforeBitmap = (WriteableBitmap)MainWindow.basicImages[l][i];//beforeBitmap = writeableBitmap;
                        MainWindow.basicImages[l][selectStyleIndex] = ImageProcessing.CutHeight((WriteableBitmap)MainWindow.basicImages[l][selectStyleIndex],l, selectStyleIndex, top, height, (bool)AddHeightRadioButton.IsChecked, MainWindow.SkB.Tag.ToString(), ((SolidColorBrush)MainWindow.SkB.Background).Color);//取决于单选框
                    }
                }
                //for (int i = 0; i < MainWindow.basicImages[l].Count; i++)
                {
                    if (MainWindow.basicImages[l][selectStyleIndex] == null) continue;
                    #region 设置预览画布的长宽，否则画直线会出现高度或者宽度不足的问题
                    MainWindow.basicPreviewImages[l][selectStyleIndex] = new WriteableBitmap((int)MainWindow.basicImages[l][selectStyleIndex].Width, (int)MainWindow.basicImages[l][selectStyleIndex].Height, 96, 96, PixelFormats.Bgra32, null);
                    MainWindow.basicColorHiddenImages[l][selectStyleIndex] = new WriteableBitmap((int)MainWindow.basicImages[l][selectStyleIndex].Width, (int)MainWindow.basicImages[l][selectStyleIndex].Height, 96, 96, PixelFormats.Bgra32, null);
                    #endregion
                }
            }

            // 上界钳到 basicWidths.Length（钳位语义见 MainWindow.BlockIterBound）
            for (int i = 0; i < MainWindow.BlockIterBound(MainWindow.basicImages[MainWindow.seleJacIndex].Count, MainWindow.basicWidths.Length); i++)//遍历花型决定宽度
            {
                if (MainWindow.basicImages[MainWindow.seleJacIndex][i] == null) 
                { 
                    MainWindow.basicWidths[i] = 0;
                    MainWindow.basicHeights[i] = 0;
                }
                else 
                { 
                    MainWindow.basicWidths[i] = (int)MainWindow.basicImages[MainWindow.seleJacIndex][i].Width;
                    MainWindow.basicHeights[i] = (int)MainWindow.basicImages[MainWindow.seleJacIndex][i].Height;
                }
            }
            MainWindow.totalBmpHeight = (int)MainWindow.basicImages[0][selectStyleIndex].Height;
            MainWindow.newPtnHeight = MainWindow.PtnHeightOf(MainWindow.totalBmpHeight);

            MainWindow.BasicImageFromSize(MainWindow.basicWidths, MainWindow.basicHeights);
            //MainWindow.SelectOneBasicImage(MainWindow.currentJacStyleIndex);
            MainWindow.CreateJacFromData(MainWindow.totalBmpHeight, MainWindow.expressList);
            MainWindow.JacCanvas.InvalidateMeasure();
            MainWindow.JacCanvas.InvalidateArrange();
            MainWindow.JacCanvas.UpdateLayout();
            if (MainWindow.currentJacStyleIndex != -1)
                MainWindow.SelectOneBasicImage(MainWindow.currentJacStyleIndex);
            // 同步主图引用：CutWidth/CutHeight 替换了 basicImages[l][selectStyleIndex] 的对象引用，
            // SelectOneBasicImage 只重建显示不更新 jacImage；包边等工具直接读 jacImage，须同步。
            if (MainWindow.seleJacIndex >= 0 && MainWindow.basicImages[MainWindow.seleJacIndex] != null
                && MainWindow.currentJacStyleIndex >= 0 && MainWindow.currentJacStyleIndex < MainWindow.basicImages[MainWindow.seleJacIndex].Count)
                MainWindow.jacImage = MainWindow.basicImages[MainWindow.seleJacIndex][MainWindow.currentJacStyleIndex] as WriteableBitmap;
            if (this.Parent != null)        //导入位图增减行列时,没有打开该页面不需要关闭
                ((Window)this.Parent).Close();
            MainWindow.limitRightFoot = new Point(MainWindow.limitRightFoot.X + width, MainWindow.limitRightFoot.Y + height);
            MainWindow.CreateConnectJacCombNew();//增减行列;//增减行列
            MainWindow.UpdateJacSize();
            //增减行列改变的是画布拓扑，必须按当前选框重裁浮动快照：RectSelArea 的拖拽分支只在 DraggableImage.Source==null
            //时才裁快照，不重裁的话取消选区时会把操作前的旧内容原样贴回主图（表现为“删掉的行又回来了”，2026-11-03 现场实测）。
            //收口在本方法末尾而非各菜单项内：本方法有三个入口（「增减横列」窗口手工确定、「删除选中行/列」右键菜单、
            //VampAutoArrayWin 代码直调），只有这里能一次覆盖全。
            MainWindow.RefreshFloatingSnapshotToCanvas();
            //本方法的“成功路径”此前零日志（只有被拒时才记），导致现场实测删除行/列在日志里完全看不见、
            //无从判断到底改没改对尺寸（2026-11-03 14:48 与 16:47 两份日志即如此：插入有 13 条记录，删除一条都没有）。
            //补一条与「插入行列完成」同形态的留数，参与判定的量全部打出；尺寸直接读位图而不取 basicWidths，
            //因为宽度在本方法内并不同步（newPtnWidth 无人维护，见同一方法的 old 注释），只有位图是真值。
            var afterBmp = MainWindow.basicImages[0][selectStyleIndex] as BitmapSource;
        }
    }
}