using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarpKnittingCAD.Model.Models;

namespace WarpKnittingCAD.pages
{
    /// <summary>
    /// SwapTheJacPage.xaml 的交互逻辑
    /// </summary>
    public partial class SwapTheJacPage : Page
    {
        MainWindow MainWindow;
        public SwapTheJacPage(MainWindow mainWindow)
        {
            InitializeComponent();
            MainWindow = mainWindow;
            LoadjacBarNum();
        }

        private void LoadjacBarNum()
        {
            List<int> numList = new List<int> { 1 };
            switch (MainWindow.jacBarNum)
            {
                case 1:
                    numList = new List<int> { 1 };
                    return;
                case 2:
                    numList = new List<int> { 1, 2 };
                    break;
                case 3:
                    numList = new List<int> { 1, 2, 3 };
                    break;
                    
            }
            CBoxSourcePattern.ItemsSource = numList;
            CBoxTargetPattern.ItemsSource = numList;
        }

        private void SwapButton_Click(object sender, RoutedEventArgs e)
        {
            if (CBoxSourcePattern.SelectedValue == null || CBoxTargetPattern.SelectedValue == null)
                return;

            #region 贾1对调
            List<int[]>[] exchangeColor = new List<int[]>[MainWindow.JAC_COUNT]; //MainWindow.colorDatas;
            ObservableCollection<ImageSource>[] basicImages = new ObservableCollection<ImageSource>[MainWindow.JAC_COUNT];

            int sourcePattern = (int)CBoxSourcePattern.SelectedValue - 1;
            int targetPattern = (int)CBoxTargetPattern.SelectedValue - 1;
            if (sourcePattern == targetPattern)
            {
                return;
            }
            exchangeColor[sourcePattern] = MainWindow.colorDatas[targetPattern];
            basicImages[sourcePattern] = MainWindow.basicImages[targetPattern];
            exchangeColor[targetPattern] = MainWindow.colorDatas[sourcePattern];
            basicImages[targetPattern] = MainWindow.basicImages[sourcePattern];
            
            for (int i = 0; i < MainWindow.JAC_COUNT; i++)
            {
                if (exchangeColor[i]==null)
                {
                    exchangeColor[i] = MainWindow.colorDatas[i];
                    basicImages[i] = MainWindow.basicImages[i];
                }
            }
            MainWindow.colorDatas = exchangeColor;
            MainWindow.basicImages = basicImages;
            #endregion
            #region 颜色基本组织对调
            if (ColorBasicPatternSwap.IsChecked == true)
            {
                List<OrgCodeConfigData> backupOrgCodeList = new();
                
                foreach (var item in MainWindow.jacBasicPatternInfo.OrgCode)
                {
                    if (item.JacIndex == sourcePattern)
                    {
                        item.JacIndex = targetPattern;
                        getjacBasicPatternInfoOrgCode(item);
                        continue;
                    }
                    if (item.JacIndex == targetPattern)
                    {
                        item.JacIndex = sourcePattern;
                        getjacBasicPatternInfoOrgCode(item);
                        continue;
                    }
                    
                    
                }
                MainWindow.jacBasicPatternInfo.OrgCode = backupOrgCodeList;
                void getjacBasicPatternInfoOrgCode(OrgCodeConfigData item)
                {
                    var backupOrgCode = new OrgCodeConfigData
                    {
                        Id = item.Id,
                        JacBasicPatternId = item.JacBasicPatternId,
                        OrgColor = item.OrgColor,
                        PatternModel = item.PatternModel,
                        ColorIndex = item.ColorIndex,
                        JacIndex = item.JacIndex,
                        OddNeedle = item.OddNeedle,
                        ColorOddRT = item.ColorOddRT,
                        ColorEvenRT = item.ColorEvenRT,
                        ColorRT = item.ColorRT,
                        OffCode = item.OffCode,
                        CreateTime = item.CreateTime,
                        Ver = item.Ver,
                        Enable = item.Enable
                    };
                    backupOrgCodeList.Add(item);
                }
            }
            #endregion

            MainWindow.ViewManager.DataContext = basicImages[MainWindow.seleJacIndex];
            MainWindow.colorDatas = exchangeColor;
            MainWindow.basicImages = basicImages;
            MainWindow.UpdateCanvas(new List<(string letter, int repeat)>()
                {
                    (CustomConverter.IntToLetter(MainWindow.currentJacStyleIndex + 1), 1)
                });
            #region 通过调用 InvalidateMeasure 和 UpdateLayout 方法来强制控件重新布局
            //无此段VariableCanvasManager一直获取原有尺寸不更新前面自动增减行列部分。会导致拖拽左键合并报尺寸错误
            MainWindow.ViewManager.Items.Refresh();
            MainWindow.ViewManager.InvalidateMeasure();
            MainWindow.ViewManager.InvalidateArrange();
            MainWindow.ViewManager.UpdateLayout();

            MainWindow.MainCanvasManager.Items.Refresh();
            MainWindow.MainCanvasManager.InvalidateMeasure();
            MainWindow.MainCanvasManager.InvalidateArrange();
            MainWindow.MainCanvasManager.UpdateLayout();
            #endregion
            MainWindow.DoStep();
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            ((Window)this.Parent).Close();
        }
    }
}
