using Serilog;
using System;
using System.Windows;
using System.Windows.Controls;

namespace WarpKnittingCAD.pages
{
    /// <summary>
    /// InsertRowColPage.xaml 的交互逻辑
    /// 虚线选区右键菜单「插入行/列」面板：四个方向各一行，每行行尾一个 ✓，
    /// 点一次只按该行的数量插入该方向，面板保持打开以便接着操作其它方向。
    /// 因此每点一次就是一次独立提交，也就各记一步撤销。
    /// 本类只做数量采集与校验，真正的位图插入在 MainWindow.InsertRowsColumns。
    /// </summary>
    public partial class InsertRowColPage : Page
    {
        MainWindow MainWindow;
        //上限用于挡住手输的超长数字，避免下层按位图尺寸计算时溢出；下限由 NumericUpDown 的 ▼ 与 Clamp 双重保证
        const int MaxInsertCount = 65535;

        public InsertRowColPage(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            InitializeComponent();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            //按要求把初始焦点给【关闭】：本面板每行都是“点 ✓ 就生效”，不存在“提交前改错”的确认环节，
            //故默认落点选在退出口而不是第一个数量框——误按回车/空格时关掉面板比静默插一次更安全。
            if (PageCloseButton != null)
                PageCloseButton.Focus();
        }

        private void InsertRowsAbove_Click(object sender, RoutedEventArgs e)
        {
            Commit(Clamp(NumRowsAbove.Value), 0, 0, 0);
        }

        private void InsertRowsBelow_Click(object sender, RoutedEventArgs e)
        {
            Commit(0, Clamp(NumRowsBelow.Value), 0, 0);
        }

        private void InsertColsLeft_Click(object sender, RoutedEventArgs e)
        {
            Commit(0, 0, Clamp(NumColsLeft.Value), 0);
        }

        private void InsertColsRight_Click(object sender, RoutedEventArgs e)
        {
            Commit(0, 0, 0, Clamp(NumColsRight.Value));
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            CloseHostWindow();
        }

        /// <summary>
        /// 提交单个方向的插入量，其余三个方向传 0。
        /// 数量为 0 时静默忽略：既不改动花型也不写撤销记录，面板保持打开——此处弹提示会打断"连续点几个方向"的用法。
        /// 执行后数量不清零，方便对同一方向再点一次；代价是误连点会多插，实测后如需改为"执行后置 1"只动本方法。
        /// </summary>
        private void Commit(int rowsAbove, int rowsBelow, int colsLeft, int colsRight)
        {
            try
            {
                if (rowsAbove == 0 && rowsBelow == 0 && colsLeft == 0 && colsRight == 0)
                    return;

                MainWindow.InsertRowsColumns(rowsAbove, rowsBelow, colsLeft, colsRight);
            }
            catch (Exception ex)
            {
                Log.Error(ex, (String)Application.Current.FindResource("ExError"));
            }
        }

        private static int Clamp(int value)
        {
            //NumericUpDown 的 ▼ 会把值钳到 0，但模板内 TextBox 允许键入负数（Text↔Value 双向绑定不做范围校验），故再钳一次
            if (value < 0) return 0;
            if (value > MaxInsertCount) return MaxInsertCount;
            return value;
        }

        /// <summary>
        /// 关闭承载本 Page 的窗口。本页也可能被直接实例化用于无界面调用（此时 Parent 为 null），故必须判空。
        /// </summary>
        private void CloseHostWindow()
        {
            Window host = this.Parent as Window;
            if (host != null)
                host.Close();
        }
    }
}
