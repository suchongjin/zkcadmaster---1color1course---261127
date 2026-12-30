using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WarpKnittingCAD.Status
{
    internal class JacSelectStatus
    {
        public bool IsSelected { get; set; }
        public JacSelectMode jacSelectMode { get; set; }
        public System.Windows.Point RectLeftTop { get; set; }
        public System.Windows.Point VampLeftTop1 { get; set; }
        public System.Windows.Point VampLeftTop2 { get; set; }
    }
    public enum JacSelectMode
    {
        Rect,
        Polygon,
        Vamp1,
        None,
        Vamp2,//vamp2
        All
    }
}
