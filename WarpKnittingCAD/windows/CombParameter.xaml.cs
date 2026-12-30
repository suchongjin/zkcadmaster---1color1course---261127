using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using WarpKnittingCAD.Model.Models;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// CombParameter.xaml 的交互逻辑
    /// </summary>
    public partial class CombParameter : Window
    {
      
        public CombParameter combParameter1;
        private MainWindow MainWindow;

        public CombParameter(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            this.Owner = mainWindow;
        }
        // 形参由 ObservableCollection<GuideBarsInfo> 改为 IList<GuideBarsInfo>：调用方已不再维护
        // MainWindow.guideBars 快照，直接传 machine.GuideBars（List）。DataGrid.ItemsSource 接受 IList，
        // 本窗体是只读快照展示，不依赖集合增删通知。
        public CombParameter(IList<GuideBarsInfo> guideBars,CombParameter combParameter)
        {
            combParameter1 = combParameter;
            if (guideBars != null)
            {
                InitializeComponent();
                GuideBarDataGrid.ItemsSource = guideBars;
            }
            else
            {
                MessageBox.Show((string)Application.Current.FindResource("ErrNoMachine"));   //"找不到机型名，请先新建";
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
           combParameter1 = null;
        }
    }
}
