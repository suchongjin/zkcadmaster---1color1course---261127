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
    /// WarpingWindow.xaml 的交互逻辑
    /// </summary>
    public partial class WarpingWindow : Window
    {
        private MainWindow MainWindow;
        public WarpingWindow(MainWindow mainWindow)
        {
            InitializeComponent();
            this.MainWindow = mainWindow;
            this.Owner = mainWindow;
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
    }
}
