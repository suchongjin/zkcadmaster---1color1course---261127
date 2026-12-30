using System;
using System.Collections.Generic;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WarpKnittingCAD.pages;

namespace WarpKnittingCAD
{
    /// <summary>
    /// SmallSettingWindow.xaml 的交互逻辑
    /// </summary>
    public partial class SmallSettingWindow : Window
    {
        MainWindow MainWindow;
        public SmallSettingWindow(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            this.Owner = mainWindow;
            InitializeComponent();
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

        public void ShowVisualSetting()
        {
            VisualSetting visualpage = new VisualSetting(MainWindow);
            ShowPage(visualpage);
        }
        public void ShowPatternCover()
        {
            //局部变量不可与类型同名：写成 "PatternCoverPage PatternCoverPage = new PatternCoverPage(...)" 时，
            //new 后面的简单名会优先解析成那个局部变量，编译器报 CS0118「是变量，但此处被当做类型来使用」。
            //改名与同文件其它 ShowXXX 方法(如 sizeChangePage)保持一致的驼峰风格。
            PatternCoverPage patternCoverPage = new PatternCoverPage(MainWindow);
            ShowPage(patternCoverPage);
        }
        public void ShowSizeChange()
        {
            SizeChangePage sizeChangePage = new SizeChangePage(MainWindow);
            ShowPage(sizeChangePage);
        }
        public void ShowAddOrSubtract()
        {
            AddOrSubWHPage addOrSubWHPage = new AddOrSubWHPage(MainWindow);
            ShowPage(addOrSubWHPage);
        }
        /// <summary>
        /// 虚线选区右键菜单「插入行/列」的面板：四个方向各一行，每行行尾一个 ✓ 各自立即生效。
        /// 与“增减横列”分开：后者的输入语义是“从块右边/下边数的起始位置 + 增减量”，
        /// 而本面板输入的是“从选区上/下/左/右边缘往里插入多少”，两者不可共用同一个界面。
        /// </summary>
        public void ShowInsertRowCol()
        {
            InsertRowColPage insertRowColPage = new InsertRowColPage(MainWindow);
            ShowPage(insertRowColPage);
        }
        public void ShowCombAddSubtract()
        {
            CombAddSubWHPage combAddSubWHPage = new CombAddSubWHPage(MainWindow);
            ShowPage(combAddSubWHPage);
        }
        public void ShowCombSelePage()
        {
            SelectCombPage selectCombPage = new SelectCombPage(MainWindow);
            ShowPage(selectCombPage);
        }
        public void ShowBindingCombPage()
        {
            BindingCombPage bindingCombPage = new BindingCombPage(MainWindow);
            ShowPage(bindingCombPage);
        }
        public void ShowWarpRunInPage()
        {
            WarpRunIn warpRunIn = new WarpRunIn(MainWindow);
            ShowPage(warpRunIn);
        }
        public void ShowDrawingInPage(DataTable DrawingInTable)
        {
            DrawingInPage drawingInPage = new DrawingInPage(MainWindow);
            drawingInPage.SetDrawingInTable(DrawingInTable);
            DataColumn DrawingColumn = DrawingInTable.Columns["穿经信息"];
            ShowPage(drawingInPage);
        }
        public void ShowMaterialPage()
        {
            MaterialPage materialPage = new MaterialPage(MainWindow);

            ShowPage(materialPage);
        }
        public void ShowSwapTheJacPage()
        {
            SwapTheJacPage swapTheTwoJacPage = new SwapTheJacPage(MainWindow);

            ShowPage(swapTheTwoJacPage);
        }
        public void ShowPage(Page page)
        {
            this.Content = page;
            this.Height = page.Height + 40;
            this.Width = page.Width + 30;
            this.Title = page.Title;
        }
    }
}
