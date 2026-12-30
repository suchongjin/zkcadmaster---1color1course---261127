using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using WarpKnittingCAD.Model;

namespace WarpKnittingCAD.CombSClass
{
    /// <summary>
    /// 管理每层梳栉的路径
    /// </summary>
    public class CombLayerItem : INotifyPropertyChanged
    {
        private ObservableCollection<CombPathItem> _pathList;   //每根线
        //private List<(int, int)> _xCombTrack;                     //x坐标集合
        public List<(int, int)> xCombTrack { get; set; }         //x坐标集合
        //public ObservableCollection<(int, int)> xCombTrackObs { get; set; }        //x坐标集合
        public List<(string, List<(int, int)>)> combPaths { get; set; }     //每个梳栉的偏移数码
        public StreamGeometry streamGeometry { get; set; }      //绘制的路径
        public Color combColor { get; set; }                    //每层颜色
        public int lappingOffset { get; set; }                  //偏移量
        public string Name { get; set; }                        //层名

        public List<bool> isCS { get; set; }                    //是否穿纱
        public List<SolidColorBrush> brushList { get; set; }    //每根线的颜色
        public int cols { get; set; }                           //列数
        public int rows { get; set; }                           //行数
        private bool _layerIsSHow = true;                       //是否显示
        /// <summary>
        /// 该梳的「下方彩色圆点」画不画，权限只到这里：上方垫纱线、垫纱效应层、二维/三维仿真一概不得读它
        ///（用户 2026-12-17 定口径）——那些侧的“空穿”只由 PathGeo==null 表达，拿本开关判空穿会多出一套口径。
        /// 默认 true：各建层点（CreateConnectComb / LappingDataWindow / 少梳导入）原本都没写这个字段，
        /// 隐式默认 false，一旦拿它做门控就会全片不见（2026-12-17 踩过）。
        /// 它是机型梳栉信息「显示」列在主窗的落点：显示=0 → MainWindow.BlankCombRowForBar 置 false，
        /// 改回显示 → EnsureCombLayerForBar 置 true；取色处见 CombLayerRenderVisual.GetLayerBrush 的 nodeDots 参数。
        /// 带变更通知：链块编辑器的勾选框（UCChainLinkEditor）也写它，翻转后节点圆点要自己重画。
        /// </summary>
        public bool layerIsSHow
        {
            get { return _layerIsSHow; }
            set
            {
                _layerIsSHow = value;
                this.NotifyPropertyChanged("layerIsSHow");
            }
        }

        private bool _nameIsSHow = true;                        //穿经页右侧梳名标签是否显示
        /// <summary>
        /// 该梳在穿经点阵右侧的「梳名标签」画不画。刻意与 layerIsSHow 分开：后者权限只到彩色圆点
        ///（用户 2026-12-17 定），而机型「使用=0」要求整把梳从穿经页消失（点与标签都不留，
        /// 用户 2026-12-18 追加口径：即使显示=1 也不显示），共用一个字段会让 Show=0 误删标签。
        /// 默认 true：各建层点都不写它，隐式默认 false 会全片没标签（同 layerIsSHow 踩过的坑）。
        /// 写入处收口在 MainWindow.SyncCombUsageVisibility（按机型 Usage 刷）；行本身必须留着——
        /// MouseDown 拿 combCanvas.Count 算 y 再索 basicCombSelects[y]，删行会整体错位甚至越界。
        /// </summary>
        public bool nameIsSHow
        {
            get { return _nameIsSHow; }
            set
            {
                if (_nameIsSHow == value) return;   // 同值不发通知：本方法挂在每次重刷的收口点上，无脑写会逼标签列重排
                _nameIsSHow = value;
                this.NotifyPropertyChanged("nameIsSHow");
            }
        }

        //垫纱效应层构建时覆盖的可视范围(用于缓存复用判定，越界则作废重建)，-1表示未构建
        public int BuiltLeftX { get; set; } = -1;
        public int BuiltRightX { get; set; } = -1;
        public int BuiltTopY { get; set; } = -1;
        public int BuiltBottomY { get; set; } = -1;

        public ObservableCollection<CombPathItem> PathList      //每种线的路径集
        {
            get { return _pathList; }
            set
            {
                _pathList = value;
                this.NotifyPropertyChanged("PathList");
            }
        }

        /// <summary>
        /// 本层是否还剩可画几何：PathList 里任意一项 PathGeo 非 null 即为 true（PathList 为 null 或空表也算 false）。
        /// 只给 MainWindow.SyncLayerShowByGeometry 用：整层几何都被清成 null 时，那边把 layerIsSHow 强制置 false（只搭下方彩色圆点）；
        /// 反过来为 true 时不动这个字段（用户 2026-12-17 定的单向规则），取色处也不调它，彩色圆点的显隐只认 layerIsSHow。
        /// 粒度是「整层」而不是「某一项」：单列空穿把某项 PathGeo 置 null 是正常状态
        ///（CreateBasicComb L7640、双击空穿 L8634、右键一穿一空/批量空穿等 6 处都这么写），按项判会让每把梳都隐藏。
        /// 命中第一个非 null 就返回，正常层基本第 0 项即出，只有真全空的层才扫完整表。
        /// </summary>
        public bool HasAnyPathGeo()
        {
            var list = _pathList;
            if (list == null || list.Count == 0) return false;
            for (int i = 0; i < list.Count; i++)
                if (list[i]?.PathGeo != null) return true;
            return false;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void NotifyPropertyChanged([CallerMemberName] string name = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            //if (PropertyChanged != null)
            //    PropertyChanged(this, new PropertyChangedEventArgs(name));
        }
    }
}
