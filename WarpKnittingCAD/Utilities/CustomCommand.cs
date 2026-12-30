using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Input;

namespace WarpKnittingCAD.Utilities
{
    public static class CustomCommands
    {
        public static readonly RoutedUICommand HorizontalScroll = new RoutedUICommand(
            "Horizontal Scroll",
            "HorizontalScroll",
            typeof(CustomCommands));

        public static readonly RoutedUICommand VerticalScroll = new RoutedUICommand(
            "Vertical Scroll",
            "VerticalScroll",
            typeof(CustomCommands));

        static CustomCommands()
        {
            // 注册命令处理
            CommandManager.RegisterClassCommandBinding(
                typeof(ScrollViewer),
                new CommandBinding(
                    HorizontalScroll,
                    OnHorizontalScrollExecuted,
                    OnCanExecuteScroll));

            CommandManager.RegisterClassCommandBinding(
                typeof(ScrollViewer),
                new CommandBinding(
                    VerticalScroll,
                    OnVerticalScrollExecuted,
                    OnCanExecuteScroll));
        }

        private static void OnCanExecuteScroll(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = true;
        }

        private static void OnHorizontalScrollExecuted(object sender, ExecutedRoutedEventArgs e)
        {
            if (sender is ScrollViewer scrollViewer && e.Parameter is string direction)
            {
                double amount = scrollViewer.ViewportWidth * 0.8;
                scrollViewer.ScrollToHorizontalOffset(
                    direction == "Left" ?
                        Math.Max(0, scrollViewer.HorizontalOffset - amount) :
                        Math.Min(scrollViewer.ExtentWidth, scrollViewer.HorizontalOffset + amount)
                );
            }
            e.Handled = true;
        }

        private static void OnVerticalScrollExecuted(object sender, ExecutedRoutedEventArgs e)
        {
            if (sender is ScrollViewer scrollViewer && e.Parameter is string direction)
            {
                double amount = scrollViewer.ViewportHeight * 0.8;
                scrollViewer.ScrollToVerticalOffset(
                    direction == "Up" ?
                        Math.Max(0, scrollViewer.VerticalOffset - amount) :
                        Math.Min(scrollViewer.ExtentHeight, scrollViewer.VerticalOffset + amount)
                );
            }
            e.Handled = true;
        }
    }
}
