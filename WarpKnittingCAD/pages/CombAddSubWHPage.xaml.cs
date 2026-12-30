using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WarpKnittingCAD.pages
{
    /// <summary>
    /// CombAddSubWHPage.xaml 的交互逻辑
    /// </summary>
    public partial class CombAddSubWHPage : Page
    {
        private MainWindow MainWindow;
        private bool loaded;

        public CombAddSubWHPage(MainWindow mainWindow)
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
        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            int ww = 0, wl = 0, hh = 0, ht = 0;
            try
            {
                wl = int.Parse(IntTextWL.Text);
                ww = int.Parse(IntTextWW.Text);
                hh = int.Parse(IntTextHH.Text);
                ht = int.Parse(IntTextHT.Text);
            }
            catch
            {
                MessageBox.Show("输入值不为数字，请更改！", (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            if (hh < 0 || ww < 0 || ht < 0 || wl < 0 ||
                (CutWidthRadioButton.IsChecked == true && ww + wl >= MainWindow.totalBmpWidth) ||
                (CutHeightRadioButton.IsChecked == true && hh + ht >= MainWindow.totalBmpHeight))
            {
                MessageBox.Show("输入值超出范围，请更改！", (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            if (int.Parse(IntTextWW.Text) > 0)
                MainWindow.ResizeComb(true, (bool)AddWidthRadioButton.IsChecked, ww, wl);
            if (int.Parse(IntTextHH.Text) > 0)
                MainWindow.ResizeComb(false, (bool)AddHeightRadioButton.IsChecked, hh, ht);
            ((Window)this.Parent).Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            ((Window)this.Parent).Close();
        }
    }
}
