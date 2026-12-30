using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;

namespace WarpKnittingCAD.CombSClass
{
    public class CombPathItem : INotifyPropertyChanged
    {
        private int _left;
        private int _color;
        private Geometry _pathGeo;
        private Double _pathLineSize;
        public Geometry PathGeo
        {
            get { return _pathGeo; }
            set
            {
                _pathGeo = value;
                this.NotifyPropertyChanged("PathGeo");
            }
        }
        public int Color //选择点可能为-1表示空，>0表示对应图层色
        {
            get { return _color; }
            set
            {
                _color = value;
                this.NotifyPropertyChanged("Color");
            }
        }
        public int Left
        {
            get { return _left; }
            set
            {
                _left = value;
                this.NotifyPropertyChanged("Left");
            }
        }
        public Double pathLineSize
        {
            get { return _pathLineSize; }
            set
            {
                _pathLineSize = value;
                this.NotifyPropertyChanged("pathLineSize");
            }
        }


        public event PropertyChangedEventHandler PropertyChanged;
        private void NotifyPropertyChanged(string name)
        {
            if (PropertyChanged != null)
                PropertyChanged(this, new PropertyChangedEventArgs(name));
        }
    }
}
