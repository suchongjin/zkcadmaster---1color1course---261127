using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WarpKnittingCAD.CombSClass;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// ColorHiddenWindow.xaml 的交互逻辑
    /// </summary>
    public partial class ColorHiddenWindow : Window
    {
        MainWindow mainWin;
        public List<int> color = new List<int>();
        public ColorHiddenWindow(MainWindow mainWindow)
        {
            this.mainWin = mainWindow;
            this.Owner = mainWindow;//置于mainWindow窗口上一层
            Dictionary<int, Brush> AllColorDic = new Dictionary<int, Brush>();
            //currColorDic = mainWin.standardColorDic;
            InitializeComponent();
            if (mainWin.colorHiddenInformations.Count == 0)
            {
                foreach (var pair in mainWin.standardColorDic)
                {
                    ColorProtectionInformation ColorProtectionInformation = new ColorProtectionInformation();
                    ColorProtectionInformation.colorValue = pair.Key;
                    ColorProtectionInformation.color = new SolidColorBrush(mainWin.standardColorDic[pair.Key]);
                    ColorProtectionInformation.isCheck = false;
                    //AllColorDic.Add(pair.Key, new SolidColorBrush(mainWin.standardColorDic[pair.Key]));
                    mainWin.colorHiddenInformations.Add(ColorProtectionInformation);
                }
            }
            standardColorDic2.DataContext = mainWin.colorHiddenInformations;
            foreach (var item1 in mainWin.colorHiddenInformations)
            {
                if (item1.isCheck == true)
                {
                    color.Add(item1.colorValue);
                }
            }
            CreateCommand();
        }

        private void CreateCommand()
        {
            RoutedCommand winESC = new RoutedCommand();
            winESC.InputGestures.Add(new KeyGesture(Key.Escape));// 指定ESC键为触发键

            CommandBindings.Add(new CommandBinding(winESC, Window_Close));//绑定
        }

        private void Window_Close(object sender, ExecutedRoutedEventArgs e)
        {
            this.Close();
        }

        private void ToggleButton_Checked(object sender, RoutedEventArgs e)
        {
            var currentcolor = ((ToggleButton)e.Source);
            int protectionValue = int.Parse(currentcolor.Content.ToString());
            //currentcolor.Background = new SolidColorBrush(mainWin.standardColorDic.FirstOrDefault(t => t.Key == 0).Value);
            //mainWin.colorProtectionValue.Add(protectionValue);
            if (!color.Contains(protectionValue) && currentcolor.IsChecked == true)
            {
                color.Add(protectionValue);
            }
            ExistingColorHidden.IsChecked = true;
        }

        private void ToggleButton_UnChecked(object sender, RoutedEventArgs e)
        {
            var currentcolor = ((ToggleButton)e.Source);
            int protectionValue = int.Parse(currentcolor.Content.ToString());
            //currentcolor.Background = new SolidColorBrush(mainWin.standardColorDic.FirstOrDefault(t => t.Key == 0).Value);
            //mainWin.colorProtectionValue.Add(protectionValue);
            color.Remove(protectionValue);
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item1 in mainWin.colorHiddenInformations)
            {
                item1.isCheck = false;//先全部置为false在根据有勾选的置为true
            }
            mainWin.colorHiddenValue.Clear();
            foreach (var item in color)
            {
                mainWin.colorHiddenValue.Add(item);
                foreach (var item1 in mainWin.colorHiddenInformations)
                {
                    if (item1.colorValue == item)
                    {
                        item1.isCheck = true;
                        break;
                    }
                }
            }
            mainWin.ColorHiddenCanvas.Clear();
            if (mainWin.currentJacStyleIndex != -1)
            {
                mainWin.ColorHiddenCanvas.Add(new ImageLayerItem
                {
                    Index = mainWin.currentJacStyleIndex,
                    Name = "ColorHiddenCanvas",
                    ImageSource = mainWin.GetColorHiddenCanvas(mainWin.basicImages[mainWin.seleJacIndex][mainWin.currentJacStyleIndex], mainWin.currentJacStyleIndex)
                });
            }
            else 
            {
                foreach (var expressData in mainWin.expressList)
                {
                    int imageIndex = CustomConverter.LetterToInt(expressData.letter) - 1;

                    // 添加重复项 
                    for (int r = 0; r < expressData.repeat; r++)
                    {
                        mainWin.ColorHiddenCanvas.Add(new ImageLayerItem//添加当前颜色隐藏画布
                        {
                            Index = imageIndex,
                            Name = expressData.letter,
                            ImageSource = mainWin.GetColorHiddenCanvas(mainWin.basicImages[mainWin.seleJacIndex][imageIndex], imageIndex)
                        });
                    }
                }
            }
            
            this.Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            color.Clear();
            this.Close();
        }

        private void RadioButton_CheckedChanged(object sender, RoutedEventArgs e)
        {
            foreach (var item1 in mainWin.colorHiddenInformations)
            {
                item1.isCheck = false;//先全部置为false在根据有勾选的置为true
            }
            color.Clear();
            if (AllColorHidden.IsChecked == true)
            {
                var DicColors = mainWin.ExtractColorDistributionFrombasicImages();
                foreach (var diccolor in DicColors.Keys)
                {
                    int colorIndex = mainWin.standardColorDic.FirstOrDefault(pair => pair.Value == diccolor).Key;//颜色号
                    foreach (var item1 in mainWin.colorHiddenInformations)
                    {
                        if (item1.colorValue == colorIndex)
                        {
                            item1.isCheck = true;
                            color.Add(item1.colorValue);
                            break;
                        }
                    }
                }
            }
            if (CancelAllHidden.IsChecked == true)
            {

            }
            // 刷新当前窗口的布局和视觉效果
            RefreshAllToggleButtonsInWindow();
        }


        private void CheckBox_Checked(object sender, RoutedEventArgs e)
        {
            var currentCheckBox = ((CheckBox)e.Source);
            var CheckBoxName = currentCheckBox.Name.ToString();
            if (mainWin.oddEvenProtectionSetting.Contains(CheckBoxName)) return;
            mainWin.oddEvenProtectionSetting.Add(CheckBoxName);
        }

        private void CheckBox_UnChecked(object sender, RoutedEventArgs e)
        {
            var currentCheckBox = ((CheckBox)e.Source);
            var CheckBoxName = currentCheckBox.Name.ToString();
            mainWin.oddEvenProtectionSetting.Remove(CheckBoxName);
        }
        // 刷新指定容器中所有的ToggleButton
        private void RefreshAllToggleButtons(FrameworkElement container)
        {
            // 递归查找所有子元素中的ToggleButton
            foreach (var child in FindVisualChildren<ToggleButton>(container))
            {
                // 强制单个ToggleButton重绘
                child.InvalidateVisual(); // 刷新视觉外观
                child.UpdateLayout();     // 更新布局（如果尺寸/位置变化）

                // 可选：如果需要重置状态，可手动触发绑定更新
                child.GetBindingExpression(ToggleButton.IsCheckedProperty)?.UpdateTarget();
                child.GetBindingExpression(ToggleButton.ContentProperty)?.UpdateTarget();
            }
        }

        // 辅助方法：递归查找所有子元素
        private IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) yield break;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t)
                    yield return t;

                // 递归查找子元素的子元素
                foreach (var grandchild in FindVisualChildren<T>(child))
                    yield return grandchild;
            }
        }

        // 调用示例：刷新整个窗口中的所有ToggleButton
        private void RefreshAllToggleButtonsInWindow()
        {
            RefreshAllToggleButtons(this); // "this" 指当前Window
        }
    }
}
