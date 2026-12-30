using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace WarpKnittingCAD
{
    public static class IconHelper
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr hwnd, int index);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr hwndInsertAfter, int x, int y, int width, int height, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        const int GWL_EXSTYLE = -20;
        const int GWL_STYLE = -16;
        const int WS_MINIMIZEBOX = 0x00020000;
        const int WS_MAXIMIZEBOX = 0x00010000;
        const int WS_EX_DLGMODALFRAME = 0x0001;
        const int SWP_NOSIZE = 0x0001;
        const int SWP_NOMOVE = 0x0002;
        const int SWP_NOZORDER = 0x0004;
        const int SWP_FRAMECHANGED = 0x0020;
        const uint WM_SETICON = 0x0080;

        public static void RemoveIcon(Window window)
        {
            //获取窗体的句柄
            IntPtr hwnd = new WindowInteropHelper(window).Handle;

            //改变窗体的样式
            int extendedStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, extendedStyle | WS_EX_DLGMODALFRAME);

            //更新窗口的非客户区，以反映变化
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE |
                    SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
        }

        /// <summary>
        /// 抹掉标题栏的最小化/最大化按钮，但保留拖边缘改窗口大小（关闭按钮与移动不受影响）。
        /// 为什么要下探 Win32：WPF 的 ResizeMode 把“可拖边”(WS_THICKFRAME) 和“可最大化”(WS_MAXIMIZEBOX)
        /// 绑在同一个枚举里——CanMinimize 会连拖边一起禁掉，ToolWindow 又把关闭按钮一并抹了。
        /// 而按钮显隐只由 WS_MINIMIZEBOX/WS_MAXIMIZEBOX 两位决定，与 WS_THICKFRAME 互不干涉，
        /// 故 XAML 仍写 ResizeMode=CanResize，这里只清这两位；不动 WS_SYSMENU，否则连关闭和 Alt+Space 都没了。
        /// 必须在窗口句柄创建之后调用（如 OnSourceInitialized），且改完要刷一次非客户区，否则按钮照旧画着。
        /// </summary>
        public static void HideMinMaxButtons(Window window)
        {
            if (window == null) return;
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;      //句柄还没建（构造阶段就调了）：静默返回，别拿异常打断开窗

            int style = GetWindowLong(hwnd, GWL_STYLE);
            SetWindowLong(hwnd, GWL_STYLE, style & ~(WS_MINIMIZEBOX | WS_MAXIMIZEBOX));

            //与 RemoveIcon 同理：样式改了必须 FRAMECHANGED 重算非客户区，标题栏才会真的少掉两个按钮
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE |
                    SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
        }
    }
}
