using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Media;

namespace WarpKnittingCAD.CombSClass
{
    public class ColorProtectionInformation : INotifyPropertyChanged
    {
        public int colorValue { get; set; }                  //颜色值
        public SolidColorBrush color { get; set; }                    //颜色
        public bool isCheck { get; set; }                        //是否保护
        public event PropertyChangedEventHandler PropertyChanged;
    }
}
