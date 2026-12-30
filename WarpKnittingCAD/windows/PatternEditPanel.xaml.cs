using System;
using System.Windows.Controls;
using System.Windows.Input;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// coverTemplateCombo 的下拉条目：不再放裸字符串，Name 供显示与删除定位，
    /// CanDelete 标记首项“请选择”不可删（XAML 悬停触发器据此隐藏行内✕）。
    /// ToString 返回 Name：收起态标题区即便走默认文本呈现也显示模板名。
    /// </summary>
    public class CoverTemplateItem
    {
        public string Name { get; set; }
        public bool CanDelete { get; set; }
        public override string ToString() => Name ?? "";
    }
    /// <summary>
    /// PatternEditPanel.xaml 的交互逻辑。
    /// 该面板从原 PatternWindow 右侧栏分离而来（组织编辑网格 + 列/行/名称/任意形状参数），
    /// 常驻于主窗口“组织覆盖”新增停靠面板的下半区。
    /// 面板本身不含业务逻辑：其内部控件通过下面的只读属性暴露给 PatternWindow，
    /// 由 PatternWindow 的既有逻辑（画格、行列、命名、任意形状等）直接驱动，事件亦由 PatternWindow 运行时挂接。
    /// </summary>
    public partial class PatternEditPanel : UserControl
    {
        public PatternEditPanel()
        {
            InitializeComponent();
        }

        /// <summary>组织编辑网格滚动容器</summary>
        public ScrollViewer EditScrollViewer => scrollViewer;
        /// <summary>颜色选择容器（纵向）：由 PatternWindow 依据主窗口当前图片实际存在的颜色(currColorDic)动态填充“颜色按钮＋组织名称框”行</summary>
        public StackPanel ColorHost => colorHost;
        /// <summary>组织编辑网格边框（承载网格背景）</summary>
        public Border EditBorder => border;
        /// <summary>组织编辑位图</summary>
        public Image GridImage => imageControl;
        /// <summary>列数输入框</summary>
        public TextBox ColBox => col;
        /// <summary>行数输入框</summary>
        public TextBox RowBox => row;

        /// <summary>编辑按钮(原 PatternWindow 移入，Click 由 PatternWindow 挂接)</summary>
        public Button UpdateButton => updateButton;
        /// <summary>新增按钮</summary>
        public Button AddFabricButton => addFabricButton;
        /// <summary>绑定按钮</summary>
        public Button BindFabricButton => bindFabricButton;
        /// <summary>复位按钮</summary>
        public Button ResetButton => resetButton;
        /// <summary>保存按钮（属性名沿用 OkButton）：确认网格绘制完成并保存到副本，图标为软盘、ToolTip 走 SaveButton 键</summary>
        public Button OkButton => okButton;
        /// <summary>方向微调十字：向上偏移，Click 由 PatternWindow 挂接(Tag="up")</summary>
        public Button UpShiftButton => upShiftButton;
        /// <summary>方向微调十字：向下偏移(Tag="down")</summary>
        public Button DownShiftButton => downShiftButton;
        /// <summary>方向微调十字：向左偏移(Tag="left")</summary>
        public Button LeftShiftButton => leftShiftButton;
        /// <summary>方向微调十字：向右偏移(Tag="right")</summary>
        public Button RightShiftButton => rightShiftButton;
        /// <summary>导出组织覆盖配置文件(Click 由 PatternWindow 挂接)</summary>
        public Button ExportCoverButton => exportCoverButton;
        /// <summary>导入组织覆盖配置文件(Click 由 PatternWindow 挂接)</summary>
        public Button ImportCoverButton => importCoverButton;
        /// <summary>“应用到原图”按钮：把预览中已确定的组织覆盖落地写回当前这块花型(Click 由 PatternWindow 挂接)</summary>
        public Button ApplyToOriginalButton => applyToOriginalButton;
        /// <summary>组织覆盖模板下拉框(数据源与 SelectionChanged 由 PatternWindow 挂接)</summary>
        public ComboBox CoverTemplateCombo => coverTemplateCombo;

        /// <summary>下拉列表行内✕请求删除(参数=模板名)；数据库删除逻辑由 PatternWindow 订阅执行，面板不碰业务。</summary>
        public event Action<string> CoverTemplateDeleteRequested;

        /// <summary>
        /// 行内删除键按下：拦截 PreviewMouseLeftButtonDown 并置 Handled——
        /// ComboBox 在左键按下时就会选中该项并准备收起下拉，若走 Click，鼠标抬起时弹出层已拆、事件多半不触发；
        /// 拦下后既不改当前选中项也不关下拉，仅按条目标记上报表删请求。
        /// </summary>
        private void CoverTemplateDeleteItem_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (sender is Button btn && btn.DataContext is CoverTemplateItem item && item.CanDelete)
                CoverTemplateDeleteRequested?.Invoke(item.Name);
        }
        /// <summary>取消(关闭)按钮</summary>
        //public Button CancelButton => cancelButton;
    }
}
