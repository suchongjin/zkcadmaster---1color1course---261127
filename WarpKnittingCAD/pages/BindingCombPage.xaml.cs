using SqlSugar;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;

namespace WarpKnittingCAD.pages
{
    /// <summary>
    /// BindingCombPage.xaml 的交互逻辑
    /// </summary>
    public partial class BindingCombPage : Page
    {
        private MainWindow MainWindow;

        public ISqlSugarClient _db { get => DbHelper.Instance.Db; }  // 数据库操作对象 

        public BindingCombPage(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            InitializeComponent();
        }

        private void SetButton(ToggleButton button)
        {
            if (button.Tag?.ToString() != "0")//查看是否设置了组织
            {
                MessageBoxResult messageBoxResult = MessageBox.Show((string)Application.Current.FindResource("ErrIsBinded"), 
                    (string)Application.Current.FindResource("Prompt"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (messageBoxResult == MessageBoxResult.No) return; // 如果用户选择不覆盖，则退出函数
            }

            Image image = new Image();
            image.Source = new WriteableBitmap(MainWindow.patternWindow.selectPattern.previewBitmapSource);
            button.Content = image;
            button.Tag = "1" + "/" + MainWindow.patternWindow.selectPattern.Id.ToString();
            SaveCoverButton();

            ((Window)this.Parent).Close();
        }

        private void SaveCoverButton()
        {
            int colorInt = int.Parse(colorNum.Text);
            long coverPatternDataId = MainWindow.patternWindow.selectPattern.Id;
            var convarButton = _db.Queryable<MainCoverButton>().First(a => a.CoverButtonNum == colorInt);
            if (convarButton != null)
            {
                // 修改
                convarButton.CoverId = coverPatternDataId;
                _db.Updateable(convarButton).ExecuteCommand();
            }
            else
            {
                // 新增
                convarButton = new MainCoverButton()
                {
                    CoverId = coverPatternDataId,
                    CoverButtonNum = colorInt
                };
                convarButton.InitEntityWithId();
                _db.Insertable(convarButton).ExecuteCommand();
            }
        }
        private void OK_Click(object sender, RoutedEventArgs e)
        {
            // 验证输入是否为空
            if (string.IsNullOrWhiteSpace(colorNum.Text))
            {
                MessageBox.Show((string)Application.Current.FindResource("PleaseEnterIndex"),
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            // 验证输入是否为有效的整数
            if (!int.TryParse(colorNum.Text, out int colorInt))
            {
                MessageBox.Show((string)Application.Current.FindResource("InputError"),
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            // 验证色号范围是否有效
            if (colorInt < 1 || colorInt > 20)
            {
                MessageBox.Show((string)Application.Current.FindResource("OnlyNumber3"), 
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            // 获取对应编号的按钮
            ToggleButton targetButton = MainWindow.GetCoverBtn(colorInt);
            if (targetButton == null)
            {
                MessageBox.Show((string)Application.Current.FindResource("ErrNoIndex") + colorInt, 
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (MainWindow.patternWindow.selectPattern.previewBitmapSource.IsNullOrEmpty())
            {
                MessageBox.Show((string)Application.Current.FindResource("AddThenBind"), 
                    (string)Application.Current.FindResource("Prompt"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                ((Window)this.Parent).Close();
                return;
            }

            SetButton(targetButton);
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
           ((Window)this.Parent).Close();
        }
    }
}
