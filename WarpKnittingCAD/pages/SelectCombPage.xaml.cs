using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace WarpKnittingCAD.pages
{
    /// <summary>
    /// SelectCombPage.xaml 的交互逻辑
    /// </summary>
    public partial class SelectCombPage : Page
    {
        MainWindow MainWindow;
        ObservableCollection<CombLayerState> combLayers = new ObservableCollection<CombLayerState>();
        int selectIndex;
        public SelectCombPage(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            InitializeComponent();
            GetCombLayers();
            SeleManager.DataContext = combLayers;
        }
        private void GetCombLayers()
        {
            combLayers.Clear();
            combLayers.Add(new CombLayerState() { Name = $"{Application.Current.FindResource("NoJac")}", Check = MainWindow.seleDrawComb < 0 });
            foreach (var item in MainWindow.basicCombSelects)
                combLayers.Add(new CombLayerState() { Name = item.Name, Check = MainWindow.seleDrawComb >= 0 && MainWindow.seleCombLayer == combLayers.Count - 1 });

            selectIndex = MainWindow.seleDrawComb < 0 ? -1 : MainWindow.seleCombLayer;
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < SeleManager.Items.Count; i++)
            {
                if (((CombLayerState)SeleManager.Items[i]).Check == true)
                {
                    selectIndex = i - 1;
                    break;
                }
            }

            if (selectIndex < 0)//预计不选
            {
                if (MainWindow.seleDrawComb > 0)//之前有选
                    MainWindow.ChangeCombSelect(false);
            }
            else//预计选择
            {
                if (selectIndex != MainWindow.seleCombLayer || MainWindow.seleDrawComb < 0)//选的不一致或未选
                {
                    MainWindow.seleDrawComb = MainWindow.seleDrawComb < 0 ? 1 : MainWindow.seleDrawComb;
                    MainWindow.seleCombLayer = selectIndex;
                    MainWindow.ChangeCombSelect(true, false);
                    MainWindow.ChangeCombSelect(true, true);
                }
            }

            ((Window)this.Parent).Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            ((Window)this.Parent).Close();
        }


        public class CombLayerState
        {
            public string Name { get; set; }
            public bool Check { get; set; }
        }
    }
}
