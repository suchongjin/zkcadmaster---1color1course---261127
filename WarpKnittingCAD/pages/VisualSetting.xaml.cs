using System.Windows;
using System.Windows.Controls;

namespace WarpKnittingCAD
{
    /// <summary>
    /// VisualSetting.xaml 的交互逻辑
    /// </summary>
    public partial class VisualSetting : Page
    {
        private MainWindow MainWindow;

        public VisualSetting(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            InitializeComponent();
            OpacitySlider.Value = (int)(MainWindow.JacCanvas.Opacity * 100);
            JacBrightnessSlider.Value = 100 - (int)(MainWindow.JacBrightRect.Opacity * 100);
            BackBrightnessSlider.Value = 100 - (int)(MainWindow.BaseBrightRect.Opacity * 100);
        }

        private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            MainWindow.JacCanvas.Opacity = (float)((Slider)sender).Value / (float)100;
        }

        private void JacBrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            MainWindow.JacBrightRect.Opacity = 1 - (float)((Slider)sender).Value / (float)100;
        }

        private void BackBrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            MainWindow.BaseBrightRect.Opacity = 1 - (float)((Slider)sender).Value / (float)100;
        }
    }
}
