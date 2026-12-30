using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace WarpKnittingCAD.BasicPatternData
{
    public class BorderItem
    {
        /// <summary>
        /// colorIndex对应的实际颜色
        /// </summary>
        public string RectangleColor { get; set; }
        public int ColorIndex { get; set; }
        public int JacIndex {  get; set; }
        public string ImageName { get; set; }
        public int PanelWidth { get; set; }     //fabricPanel
        public Visibility OddNeedleVisibility { get; set; } = Visibility.Collapsed;
        public Visibility EvenNeedleVisibility { get; set; } = Visibility.Collapsed;
        public Visibility ThreeNeedleVisibility { get; set; } = Visibility.Collapsed;
        // 【2026-12-08】三个 Alignment 默认 "Center"：XAML 里直绑到 Label.HorizontalAlignment(枚举)，
        // null 会触发 EnumConverter→NotSupportedException 的 System.Windows.Data Error 23/6（F=1 信号页开启时
        // 逐色刷一次）。代码会在 RTbyColorFlag 分支里显式写 Left/Center，此处兵到与代码默认同。
        public string  OddNeedleAlignment { get; set; } = "Center";
        public string EvenNeedleAlignment { get; set; } = "Center";
        public string ThreeNeedleAlignment { get; set; } = "Center";
        //public int RTValue { get; set; }
        public int OddRTValue { get; set; }
        public int EvenRTValue { get; set; }
        public int ThreeRTValue { get; set; }
        public Visibility OddRTVisibility { get; set; } = Visibility.Collapsed;
        public Visibility EvenRTVisibility { get; set; } = Visibility.Collapsed;
        public Visibility ThreeRTVisibility { get; set; } = Visibility.Collapsed;
        public Visibility ComboOddRTVisibility { get; set; } = Visibility.Collapsed;
        public Visibility ComboEvenRTVisibility { get; set; } = Visibility.Collapsed;
        public Visibility ComboThreeRTVisibility { get; set; } = Visibility.Collapsed;

        //贾卡1全针或奇数针
        public BitmapSource ImageSrcJK1 { get; set; }
        //后针床贾卡1
        public BitmapSource ImageSrcJK1B { get; set; }
        //贾卡2全针或奇数针
        public BitmapSource ImageSrcJK2 { get; set; }
        //后针床贾卡2
        public BitmapSource ImageSrcJK2B { get; set; }
        //贾卡3全针或奇数针
        public BitmapSource ImageSrcJK3 { get; set; }
        //后针床贾卡3
        public BitmapSource ImageSrcJK3B { get; set; }
        public Visibility Jk1 { get; set; } = Visibility.Collapsed;
        public Visibility Jk1B { get; set; } = Visibility.Collapsed;

        /// <summary>
        /// 【2026-11-23 撤掉】原先这里有三个 JacName1/2/3 属性，给 BasicPatternSignalWin 每色卡片里
        /// H/T 框左侧的梳名 Label 用；用户实测反馈「色一多就把 JB3/JB4 重复几十遍」，梳名已改到该窗体
        /// 左侧独立表头 jacNameHeader（值直接取 CollectJacPrefixes，不经数据项）。旧页 BasicPatternWinNew
        /// 从未读过这三个属性，故删除零影响。
        /// </summary>
        public Visibility Jk2 { get; set; } = Visibility.Collapsed;
        public Visibility Jk2B { get; set; } = Visibility.Collapsed;
        public Visibility Jk3 { get; set; } = Visibility.Collapsed;
        public Visibility Jk3B { get; set; } = Visibility.Collapsed;
        //贾卡1偶数针
        public BitmapSource ImageSrcJK12 { get; set; }
        //后针床贾卡1偶数针
        public BitmapSource ImageSrcJK12B { get; set; }
        //贾卡2偶数针
        public BitmapSource ImageSrcJK22 { get; set; }
        //后针床贾卡2偶数针
        public BitmapSource ImageSrcJK22B { get; set; }
        //贾卡3偶数针
        public BitmapSource ImageSrcJK32 { get; set; }
        //后针床贾卡3偶数针
        public BitmapSource ImageSrcJK32B { get; set; }
        public Visibility Jk12 { get; set; } = Visibility.Collapsed;
        public Visibility Jk12B { get; set; } = Visibility.Collapsed;
        public Visibility Jk22 { get; set; } = Visibility.Collapsed;
        public Visibility Jk22B { get; set; } = Visibility.Collapsed;
        public Visibility Jk32 { get; set; } = Visibility.Collapsed;
        public Visibility Jk32B { get; set; } = Visibility.Collapsed;

        //贾卡1第三针
        public BitmapSource ImageSrcJK13 { get; set; }
        //后针床贾卡1
        public BitmapSource ImageSrcJK13B { get; set; }
        //贾卡2第三针
        public BitmapSource ImageSrcJK23 { get; set; }
        //后针床贾卡2
        public BitmapSource ImageSrcJK23B { get; set; }
        //贾卡3第三针
        public BitmapSource ImageSrcJK33 { get; set; }
        //后针床贾卡3
        public BitmapSource ImageSrcJK33B { get; set; }
        public Visibility Jk13 { get; set; } = Visibility.Collapsed;
        public Visibility Jk13B { get; set; } = Visibility.Collapsed;
        public Visibility Jk23 { get; set; } = Visibility.Collapsed;
        public Visibility Jk23B { get; set; } = Visibility.Collapsed;
        public Visibility Jk33 { get; set; } = Visibility.Collapsed;
        public Visibility Jk33B { get; set; } = Visibility.Collapsed;
    }
}
