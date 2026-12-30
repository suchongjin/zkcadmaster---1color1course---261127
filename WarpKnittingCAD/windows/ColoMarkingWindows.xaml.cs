using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// ColoMarkingWindows.xaml 的交互逻辑
    /// </summary>
    public partial class ColoMarkingWindows : Window
    {
        MainWindow mainWin;
        Dictionary<int, Brush> currColorDic = new Dictionary<int, Brush>();
        public ColoMarkingWindows(MainWindow mainWin)
        {
            InitializeComponent();
            this.mainWin = mainWin;
            this.Owner = mainWin;//置于mainWindow窗口上一层
            mainWin.Getcanvascolor();
            InitializeComponent();
            foreach (var pair in mainWin.currColorDic)
            {
                currColorDic.Add(pair.Key, new SolidColorBrush(mainWin.standardColorDic[pair.Key]));

            }
            ColorMarkingDic.DataContext = currColorDic;
        }


        private void CheckBox_Checked(object sender, RoutedEventArgs e)
        {
           //画布 totalViewBitmap;
        }

        private void CheckBox_UnChecked(object sender, RoutedEventArgs e)
        {

        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {

        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}
