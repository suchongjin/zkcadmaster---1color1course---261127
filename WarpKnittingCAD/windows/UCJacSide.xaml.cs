using Serilog;
using SqlSugar;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarpKnittingCAD.JacTools;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// UCJacSide.xaml 的交互逻辑
    /// 贾卡包边面板（JacBinding 窗口的嵌入式版本，停靠于主窗口 LayoutAnchorablePaneGroup）
    /// </summary>
    public partial class UCJacSide : UserControl
    {
        /// <summary>主窗口引用，由 MainWindow 在 InitializeComponent 后注入</summary>
        public MainWindow MainWindowRef { get; set; }

        /// <summary>
        /// 弹框的 owner/居中基准。不能直挂 MainWindowRef：面板被拖成 AvalonDock 浮动窗后，
        /// 构造期 L50 的 `Window.GetWindow(this) as MainWindow` 会失败而留下 null。
        /// 依次兜底：主窗口 → 本控件当前所在窗口（浮动窗时即浮动窗） → 应用主窗口。形态沿用 PatternWindow.OwnerWin。
        /// </summary>
        private Window DialogOwner => MainWindowRef ?? Window.GetWindow(this) ?? Application.Current.MainWindow;

        private ISqlSugarClient _db { get => DbHelper.Instance.Db; }
        private List<JacSideTemplate> TemplateList;
        private List<JacBindingTemplate> StepList;

        // 动态网格控件字典：键为 (dx, dy) 偏移，值为 TextBox
        private Dictionary<(int dx, int dy), TextBox> condBoxes = new();
        private Dictionary<(int dx, int dy), TextBox> resBoxes = new();
        private bool _isRebuildingGrids = false; // 防止 GridXY_TextChanged 递归
        private bool _suppressTemplateSelectionSideEffects = false; // 刷新模板下拉数据源期间抑制 SelectionChanged 的重绑/清空
        private int _lastCellSize = -1;          // 面板宽度变化时用于判断是否需要重建网格

        private ObservableCollection<string> TemplateNames
        {
            get => new ObservableCollection<string>(TemplateList?.Select(a => a.SideTempName).ToList() ?? new List<string>());
        }

        public UCJacSide()
        {
            InitializeComponent();
            // 兜底：即使 MainWindow 未及时注入，Loaded 时从窗口树取主窗口
            this.Loaded += (s, e) => MainWindowRef ??= Window.GetWindow(this) as MainWindow;
            RebuildGrids(); // 初始化默认 3x3 网格
            try { LoadComboBoxData(); }
            catch { /* 启动时数据库异常不阻断主窗口构建，点“贾卡包边”时会再次加载 */ }
            this.SizeChanged += UCJacSide_SizeChanged;
        }

        private void UCJacSide_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_isRebuildingGrids) return;
            // 停靠面板尺寸可变：仅当可用宽/高算出的格子尺寸变化时才重建，容器尺寸保持不变，避免抖动
            int gx = ClampGrid(ParseGridValue(GridX?.Text));
            int gy = ClampGrid(ParseGridValue(GridY?.Text));
            int cell = CalcCellSize(gx, gy);
            if (cell != _lastCellSize)
                RebuildGrids();
        }

        #region 网格管理

        /// <summary>
        /// 根据 GridX/GridY 动态生成条件/结果网格的 TextBox（重建时保留已输入内容）
        /// </summary>
        private void RebuildGrids()
        {
            _isRebuildingGrids = true;
            try
            {
                int gx = ClampGrid(ParseGridValue(GridX?.Text));
                int gy = ClampGrid(ParseGridValue(GridY?.Text));
                int cellSize = CalcCellSize(gx, gy);
                _lastCellSize = cellSize;

                // 备份旧内容，重建后回灌，防止面板缩放导致输入丢失
                var oldCond = condBoxes.ToDictionary(kv => kv.Key, kv => kv.Value.Text);
                var oldRes = resBoxes.ToDictionary(kv => kv.Key, kv => kv.Value.Text);

                condBoxes.Clear();
                resBoxes.Clear();
                BuildGridCells(ConditionGrid, condBoxes, gx, gy, cellSize, oldCond);
                BuildGridCells(ResultGrid, resBoxes, gx, gy, cellSize, oldRes);
            }
            finally
            {
                _isRebuildingGrids = false;
            }
        }

        private void BuildGridCells(Grid container, Dictionary<(int, int), TextBox> dict, int gx, int gy, int cellSize,
            Dictionary<(int, int), string> oldContent = null)
        {
            container.Children.Clear();
            container.ColumnDefinitions.Clear();
            container.RowDefinitions.Clear();
            dict.Clear();

            var style = FindResource("CenterTextBoxStyle") as Style;

            for (int c = 0; c < gx; c++)
                container.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cellSize) });
            for (int r = 0; r < gy; r++)
                container.RowDefinitions.Add(new RowDefinition { Height = new GridLength(cellSize) });

            container.Width = gx * cellSize;
            container.Height = gy * cellSize;

            for (int y = 0; y < gy; y++)
            {
                for (int x = 0; x < gx; x++)
                {
                    var tb = new TextBox
                    {
                        Width = cellSize,
                        Height = cellSize,
                        Margin = new Thickness(0),
                        FontSize = cellSize < 30 ? 9 : 11,
                        VerticalContentAlignment = VerticalAlignment.Center,
                        HorizontalContentAlignment = HorizontalAlignment.Center
                    };

                    if (style != null) tb.Style = style;
                    tb.TextChanged += BackgroundColor_TextChanged;
                    tb.PreviewTextInput += OnlyNumber_PreviewTextInput;

                    // 回灌旧内容（TextChanged 会自动上色）
                    if (oldContent != null && oldContent.TryGetValue((x, y), out var text))
                        tb.Text = text;

                    Grid.SetColumn(tb, x);
                    Grid.SetRow(tb, y);

                    container.Children.Add(tb);
                    dict[(x, y)] = tb;
                }
            }
        }

        /// <summary>
        /// 计算格子尺寸：以 40 为上限，若网格宽度或高度超出固定容器则压缩格子，
        /// 使 gx*cell ≤ 可用宽、gy*cell ≤ 可用高。容器(GroupBox)尺寸固定，仅格子尺寸随 GridX/GridY 变化，避免画面跳动。
        /// </summary>
        private int CalcCellSize(int gx, int gy)
        {
            const int defaultCell = 40;

            double availW = MinPositive(GetAvailableWidth(ConditionGrid), GetAvailableWidth(ResultGrid));
            double availH = MinPositive(GetAvailableHeight(ConditionGrid), GetAvailableHeight(ResultGrid));

            int cell = defaultCell;
            if (availW > 0) cell = Math.Min(cell, (int)Math.Floor(availW / gx));
            if (availH > 0) cell = Math.Min(cell, (int)Math.Floor(availH / gy));
            return Math.Max(14, cell);
        }

        /// <summary>
        /// 取两个值中的正数最小值；若都非正返回 0，若仅一个为正返回该正值
        /// </summary>
        private double MinPositive(double a, double b)
        {
            if (a > 0 && b > 0) return Math.Min(a, b);
            return Math.Max(a, b); // 其中一个 <=0 时取另一个（可能仍 <=0）
        }

        /// <summary>
        /// 获取容器所在的 GroupBox 内容区实际可用宽度
        /// </summary>
        private double GetAvailableWidth(Grid container)
        {
            DependencyObject d = container;
            while (d != null)
            {
                if (d is GroupBox gb && gb.ActualWidth > 0)
                {
                    // GroupBox 自身 Border+Padding 约占 12，内部 Grid Margin 左右各 4
                    return Math.Max(0, gb.ActualWidth - 12 - 8);
                }
                d = VisualTreeHelper.GetParent(d);
            }
            return 0;
        }

        /// <summary>
        /// 获取容器所在的 GroupBox 内容区实际可用高度（扣除表头与边框、内部 Grid 上下 Margin）
        /// </summary>
        private double GetAvailableHeight(Grid container)
        {
            DependencyObject d = container;
            while (d != null)
            {
                if (d is GroupBox gb && gb.ActualHeight > 0)
                {
                    // GroupBox 表头约 22，Border+Padding 约 12，内部 Grid Margin 上下各 4
                    return Math.Max(0, gb.ActualHeight - 22 - 12 - 8);
                }
                d = VisualTreeHelper.GetParent(d);
            }
            return 0;
        }

        /// <summary>
        /// GridX/GridY 输入变更处理
        /// </summary>
        private void GridXY_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isRebuildingGrids) return;
            var tb = sender as TextBox;
            int val = ParseGridValue(tb.Text);
            if (val < 3 || val > 9)
            {
                MessageBox.Show(MainWindowRef, (string)Application.Current.FindResource("OnlyNumber2"));
                tb.Text = "3";
                return;
            }
            RebuildGrids();
        }

        private int ParseGridValue(string text)
        {
            return int.TryParse(text, out int v) ? v : 3;
        }

        private int ClampGrid(int v) => Math.Max(3, Math.Min(9, v));

        #endregion

        #region 文本框输入处理

        /// <summary>
        /// 文本框颜色更新
        /// </summary>
        private void BackgroundColor_TextChanged(object sender, TextChangedEventArgs e)
        {
            TextBox st = sender as TextBox;
            if (!Regex.IsMatch(st.Text, "^[0-9]*$"))
            {
                e.Handled = true;
                st.Text = "";
                return;
            }

            if (st.Text != "")
            {
                int i = Int32.Parse(st.Text);
                if (i < 0 || i > 63)
                {
                    MessageBox.Show(MainWindowRef, (string)Application.Current.FindResource("OnlyColorNumber1"));
                    st.Text = "";
                    return;
                }
                Color s = JacSk.SkDic[i];
                st.Background = new SolidColorBrush(s);
            }
            else
            {
                st.Background = Brushes.Transparent;
            }
        }

        /// <summary>
        /// 限制格子横列为3-9
        /// </summary>
        private void GridConstraint_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            TextBox textBox = sender as TextBox;
            if (!Regex.IsMatch(e.Text, "^[3-9]*$"))
            {
                e.Handled = true;
                return;
            }
            // 计算输入后的实际文本（有选区则替换，无选区则追加）
            string projected;
            if (textBox.SelectionLength > 0)
                projected = textBox.Text.Substring(0, textBox.SelectionStart) + e.Text
                          + textBox.Text.Substring(textBox.SelectionStart + textBox.SelectionLength);
            else
                projected = textBox.Text + e.Text;
            if (int.TryParse(projected, out int result))
            {
                if (result > 9)
                {
                    e.Handled = true;
                    MessageBox.Show(MainWindowRef, (string)Application.Current.FindResource("OnlyNumber2"));
                }
            }
        }

        /// <summary>
        /// 限制颜色文本框输入0-63
        /// </summary>
        private void OnlyNumber_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            TextBox textBox = sender as TextBox;
            if (!Regex.IsMatch(e.Text, "^[0-9]+$"))
            {
                e.Handled = true;
                return;
            }

            // 按“选区替换 + 光标插入”的真实输入结果校验，而非原简单追加口径：
            // 之前已有两位色号(如 63)时全选直接改新数字会被算成 "63x" 超限弹错，
            // 必须先清空再输入，操作繁琐；现在选中即替换、结果合法(0-63)即放行
            string projected;
            if (textBox.SelectionLength > 0)
                projected = textBox.Text.Substring(0, textBox.SelectionStart) + e.Text
                          + textBox.Text.Substring(textBox.SelectionStart + textBox.SelectionLength);
            else
                projected = textBox.Text.Insert(textBox.CaretIndex, e.Text);

            if (int.TryParse(projected, out int result) && result <= 63)
                return; // 合法输入：放行，选区内容被新字符自然替换

            // 超限/非法键入：静默拦截不再弹提示（真正越界的粘贴由 TextChanged 兜底校验）
            e.Handled = true;
        }

        #endregion

        #region 下拉框与占位符

        private void ResetStepComboBox()
        {
            SelectStepCb.ItemsSource = null;
            SelectStepCb.SelectedItem = null;
            SelectStepCb.IsEnabled = true;
            UpdateStepPlaceholder();
            ClearStepDetails();
        }

        private void SideTempListCb_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            //仅刷新模板数据源(如编辑模板窗口关闭)期间跳过重绑逻辑，
            //否则 ItemsSource/SelectedItem 变更会连锁触发 ResetStepComboBox→ClearStepDetails 清空网格
            if (_suppressTemplateSelectionSideEffects) return;

            UpdateSideTempPlaceholder();
            if (SideTempListCb.SelectedItem == null || string.IsNullOrEmpty(SideTempListCb.SelectedValue?.ToString()))
            {
                ResetStepComboBox();
                return;
            }

            var selectedName = SideTempListCb.SelectedValue.ToString();
            var selectedTemplate = TemplateList?.FirstOrDefault(s => s.SideTempName == selectedName);

            if (selectedTemplate == null || string.IsNullOrEmpty(selectedTemplate.SideStepId))
            {
                ResetStepComboBox();
                return;
            }

            StepList = _db.Queryable<JacBindingTemplate>().ToList();
            var sideStepIds = selectedTemplate.SideStepId.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            // 按 SideStepId 的逗号顺序逐个取步：Where(Contains) 返回的是数据库行序，
            // 会丢失模板定义的步骤先后次序（步骤顺序直接决定包边效果的叠加次序）
            var matchedSteps = new List<JacBindingTemplate>();
            foreach (var sid in sideStepIds)
            {
                var st = StepList.FirstOrDefault(s => s.Id.ToString() == sid && !string.IsNullOrEmpty(s.JacBindingName));
                if (st != null && !matchedSteps.Contains(st)) matchedSteps.Add(st);
            }

            if (matchedSteps.Count == 0)
            {
                ResetStepComboBox();
                return;
            }

            SelectStepCb.ItemsSource = matchedSteps;
            SelectStepCb.DisplayMemberPath = "JacBindingName";
            SelectStepCb.SelectedValuePath = "Id";
            SelectStepCb.SelectedIndex = 0;
            SelectStepCb.IsEnabled = true;
            UpdateStepPlaceholder();
        }

        private void SelectStepCb_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            //刷新数据源期间不回灌步骤网格数据，保护面板正在编辑的条件/结果内容
            if (_suppressTemplateSelectionSideEffects) return;

            UpdateStepPlaceholder();
            if (SelectStepCb.SelectedValue == null) return;

            try
            {
                var useId = SelectStepCb.SelectedValue.ToString();
                var step = StepList.FirstOrDefault(a => a.Id.ToString() == useId);
                if (step == null)
                {
                    MessageBox.Show(MainWindowRef, (string)Application.Current.TryFindResource("StepNotFound"),
                        (string)Application.Current.TryFindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // 优先使用新字段；ParseGridValue 对空串/非数字恒返回 3，原 gx<1 判定属死分支永不回退，
                // 回退条件必须直接判原字段为空
                int gx = ParseGridValue(step.GridX);
                int gy = ParseGridValue(step.GridY);
                if (string.IsNullOrEmpty(step.GridX) && !string.IsNullOrEmpty(step.NeedleNum)) gx = ParseGridValue(step.NeedleNum);
                if (string.IsNullOrEmpty(step.GridY) && !string.IsNullOrEmpty(step.NeedleNum)) gy = ParseGridValue(step.NeedleNum);
                gx = ClampGrid(gx);
                gy = ClampGrid(gy);

                GridX.Text = gx.ToString();
                GridY.Text = gy.ToString();

                // 从 JSON 恢复网格数据；若无 JSON 则回退到旧 18 列
                if (!string.IsNullOrEmpty(step.ConditionGridJson))
                {
                    var condDict = JsonSerializer.Deserialize<Dictionary<string, string>>(step.ConditionGridJson);
                    LoadDictFromJson(condBoxes, condDict);
                }
                else
                {
                    LoadLegacyConditions(step);
                }

                if (!string.IsNullOrEmpty(step.ResultGridJson))
                {
                    var resDict = JsonSerializer.Deserialize<Dictionary<string, string>>(step.ResultGridJson);
                    LoadDictFromJson(resBoxes, resDict);
                }
                else
                {
                    LoadLegacyResults(step);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(MainWindowRef, $"使用失败: {ex.Message}");
            }
        }

        public void LoadComboBoxData()
        {
            TemplateList = _db.Queryable<JacSideTemplate>().ToList();
            if (TemplateList == null || TemplateList.Count == 0)
            {
                SideTempListCb.ItemsSource = null;
                SideTempListCb.SelectedItem = null;
            }
            else
            {
                SideTempListCb.ItemsSource = TemplateNames;
                SideTempListCb.SelectedItem = null;
            }
            SideTempListCb.IsEnabled = true;
            UpdateSideTempPlaceholder();
            ResetStepComboBox();
        }

        /// <summary>
        /// 仅刷新模板下拉框数据源（编辑模板窗口关闭时调用）。
        /// 与 LoadComboBoxData 的区别：保留面板当前正在编辑的条件/结果网格内容与 GridX/GridY，
        /// 不清步骤下拉、不回灌步骤数据——原选中模板仍存在则维持选中，已被删除则只收掉步骤数据源。
        /// </summary>
        public void RefreshTemplateDropdownData()
        {
            string oldName = SideTempListCb.SelectedItem as string;
            _suppressTemplateSelectionSideEffects = true;
            try
            {
                TemplateList = _db.Queryable<JacSideTemplate>().ToList();
                SideTempListCb.ItemsSource = (TemplateList == null || TemplateList.Count == 0)
                    ? null : TemplateNames;

                if (!string.IsNullOrEmpty(oldName) && TemplateList != null
                    && TemplateList.Any(t => t.SideTempName == oldName))
                {
                    //保持原选中(仅恢复选择；SelectionChanged 已被抑制，不会加载步骤数据覆盖网格)
                    SideTempListCb.SelectedItem = oldName;

                    //步骤下拉同步刷新数据源(先置 null 再赋值，防 ComboBox 按 SelectedValuePath 回选
                    //原步骤触发 SelectionChanged 回灌网格)；不设置 SelectedIndex，网格内容保持用户正在编辑的值
                    var selectedTemplate = TemplateList.First(t => t.SideTempName == oldName);
                    SelectStepCb.ItemsSource = null;
                    if (!string.IsNullOrEmpty(selectedTemplate.SideStepId))
                    {
                        StepList = _db.Queryable<JacBindingTemplate>().ToList();
                        var sids = selectedTemplate.SideStepId.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        var steps = new List<JacBindingTemplate>();
                        foreach (var sid in sids)
                        {
                            var st = StepList.FirstOrDefault(s => s.Id.ToString() == sid && !string.IsNullOrEmpty(s.JacBindingName));
                            if (st != null && !steps.Contains(st)) steps.Add(st);
                        }
                        SelectStepCb.ItemsSource = steps.Count > 0 ? steps : null;
                    }
                }
                else
                {
                    //原选中模板已被删除：只清步骤下拉数据源，不动条件/结果网格
                    SelectStepCb.ItemsSource = null;
                    SelectStepCb.SelectedItem = null;
                }
            }
            finally
            {
                _suppressTemplateSelectionSideEffects = false;
            }
            SideTempListCb.IsEnabled = true;
            SelectStepCb.IsEnabled = true;
            UpdateSideTempPlaceholder();
            UpdateStepPlaceholder();
        }

        private void UpdateSideTempPlaceholder()
        {
            SideTempPlaceholder.Visibility = (SideTempListCb.SelectedItem == null)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateStepPlaceholder()
        {
            SelectStepPlaceholder.Visibility = (SelectStepCb.SelectedItem == null)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ClearStepDetails()
        {
            foreach (var tb in condBoxes.Values) tb.Text = "";
            foreach (var tb in resBoxes.Values) tb.Text = "";
        }

        #endregion

        #region 按钮事件

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (IsTemp.IsChecked == true)
            {
                ApplyTemp_Click(sender, e);
            }
            else
            {
                jacSide();
            }
        }

        /// <summary>
        /// 保存步骤
        /// </summary>
        private void btnSaveStep_Click(object sender, RoutedEventArgs e)
        {
            // 至少有一个条件和一个结果
            bool hasCond = condBoxes.Any(kv => !string.IsNullOrWhiteSpace(kv.Value.Text));
            bool hasRes = resBoxes.Any(kv => !string.IsNullOrWhiteSpace(kv.Value.Text));
            if (!hasCond || !hasRes)
            {
                // 走 MessageDialog 而非原生 MessageBox：后者在本机即使传 owner 仍按屏幕居中，且两参重载不传 caption 会留下空标题、
                // 按钮文案跟随系统语言（英文界面下会中文英文混排）；MessageDialog 按 owner 居中且标题/按钮均取语言键
                MessageDialog.Show(DialogOwner,
                    (string)Application.Current.FindResource("ColorChangePrompt"),
                    (string)Application.Current.FindResource("Warning"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            InputMessage inputMessage = new InputMessage();
            // InputMessage 默认 CenterOwner，Owner 为 null 会落进 WPF 的回退分支，故必须挂非 null 的宿主窗口
            inputMessage.Owner = DialogOwner;
            inputMessage.ShowDialog();
            if (inputMessage.DialogResult != true) return;

            string name = inputMessage.Tag?.ToString().Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show(MainWindowRef, (string)Application.Current.FindResource("NamePrompt"));
                return;
            }

            try
            {
                int gx = ClampGrid(ParseGridValue(GridX.Text));
                int gy = ClampGrid(ParseGridValue(GridY.Text));

                var bindingTemp = new JacBindingTemplate()
                {
                    JacBindingName = name,
                    GridX = gx.ToString(),
                    GridY = gy.ToString(),
                    ConditionGridJson = SerializeGrid(condBoxes),
                    ResultGridJson = SerializeGrid(resBoxes),
                    NeedleNum = "1", // 兼容旧数据
                };

                // 同时写旧 18 列（仅 3x3 部分，兼容旧客户端）
                SaveLegacyColumns(bindingTemp);

                var existingTemplate = _db.Queryable<JacBindingTemplate>().First(a => a.JacBindingName == name);
                if (existingTemplate != null)
                {
                    MessageBoxResult result = MessageBox.Show(
                        MainWindowRef,
                        (string)Application.Current.FindResource("TemplateName"),
                        (string)Application.Current.FindResource("ConfirmSave"),
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (result == MessageBoxResult.Yes)
                    {
                        bindingTemp.Id = existingTemplate.Id;
                        _db.Updateable(bindingTemp).ExecuteCommand();
                        LoadComboBoxData();
                    }
                    else
                    {
                        return;
                    }
                }
                else
                {
                    bindingTemp.InitEntityWithId();
                    _db.Insertable(bindingTemp).ExecuteCommand();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(MainWindowRef, $"保存失败: {ex.Message}");
            }
        }

        private void EditTemplate_Click(object sender, RoutedEventArgs e)
        {
            JacSideTempEdit jacSideTempEdit = new JacSideTempEdit(this);
            jacSideTempEdit.ShowDialog();
        }

        /// <summary>
        /// 面板模式下的"清除"：仅重置本面板编辑内容，不影响画布与撤销栈
        /// </summary>
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            ResetStepComboBox();
            SideTempListCb.SelectedItem = null;
            UpdateSideTempPlaceholder();
            GridX.Text = "3";
            GridY.Text = "3";
            RBOr.IsChecked = true;
            IsTemp.IsChecked = false;
        }

        private void ApplyTemp_Click(object sender, RoutedEventArgs e)
        {
            if (StepList == null) return;

            // 仅应用“当前所选模板”包含的步骤，而非数据库全部步骤
            var selectedName = SideTempListCb.SelectedValue?.ToString();
            var selectedTemplate = string.IsNullOrEmpty(selectedName)
                ? null
                : TemplateList?.FirstOrDefault(s => s.SideTempName == selectedName);

            List<JacBindingTemplate> stepsToApply;
            if (selectedTemplate != null && !string.IsNullOrEmpty(selectedTemplate.SideStepId))
            {
                var sideStepIds = selectedTemplate.SideStepId
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                // 按 SideStepId 顺序取步，避免 Where(Contains) 依数据库行序丢失步骤次序
                stepsToApply = new List<JacBindingTemplate>();
                foreach (var sid in sideStepIds)
                {
                    var st = StepList.FirstOrDefault(s => s.Id.ToString() == sid && !string.IsNullOrEmpty(s.JacBindingName));
                    if (st != null && !stepsToApply.Contains(st)) stepsToApply.Add(st);
                }
            }
            else
            {
                // 兜底：使用步骤下拉框当前绑定的步骤集合
                stepsToApply = SelectStepCb.ItemsSource as List<JacBindingTemplate>
                               ?? new List<JacBindingTemplate>();
            }

            // 逐步应用整体加防护：JSON 反序列化/像素写入半途抛错会留下
            // “画布已改到第 N 步、面板停在中间态”的不一致，兜住并指明失败步骤
            JacBindingTemplate currentStep = null;
            try
            {
                foreach (var step in stepsToApply)
                {
                    currentStep = step;

                    // ParseGridValue 对空串恒返回 3，原 gx<1 回退属死分支，改判原字段为空
                    int gx = ParseGridValue(step.GridX);
                    int gy = ParseGridValue(step.GridY);
                    if (string.IsNullOrEmpty(step.GridX) && !string.IsNullOrEmpty(step.NeedleNum)) gx = ParseGridValue(step.NeedleNum);
                    if (string.IsNullOrEmpty(step.GridY) && !string.IsNullOrEmpty(step.NeedleNum)) gy = ParseGridValue(step.NeedleNum);
                    gx = ClampGrid(gx);
                    gy = ClampGrid(gy);

                    GridX.Text = gx.ToString();
                    GridY.Text = gy.ToString();

                    if (!string.IsNullOrEmpty(step.ConditionGridJson))
                        LoadDictFromJson(condBoxes, JsonSerializer.Deserialize<Dictionary<string, string>>(step.ConditionGridJson));
                    else
                        LoadLegacyConditions(step);

                    if (!string.IsNullOrEmpty(step.ResultGridJson))
                        LoadDictFromJson(resBoxes, JsonSerializer.Deserialize<Dictionary<string, string>>(step.ResultGridJson));
                    else
                        LoadLegacyResults(step);

                    jacSide();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(MainWindowRef, $"应用模板失败(步骤“{currentStep?.JacBindingName}”): {ex.Message}");
            }
        }

        private void IsTemp_Checked(object sender, RoutedEventArgs e)
        {
            CheckBox checkBox = sender as CheckBox;
            if (checkBox.IsChecked == true)
                ApplyStep.Content = (string)Application.Current.FindResource("ApplyTemp");
            else
                ApplyStep.Content = (string)Application.Current.FindResource("ApplyButton");
        }
        #endregion
        #region 核心包边逻辑

        private void jacSide()
        {
            if (MainWindowRef == null || MainWindowRef.jacImage == null) return;

            // 1. 收集非空条件
            var conditions = condBoxes
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Value.Text))
                .ToDictionary(kv => kv.Key, kv => kv.Value.Text.Trim());
            if (conditions.Count == 0) return;

            // 2. 收集非空结果
            var results = resBoxes
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Value.Text))
                .ToDictionary(kv => kv.Key, kv => kv.Value.Text.Trim());
            if (results.Count == 0) return;

            // 3. 选锚点
            int gx = ClampGrid(ParseGridValue(GridX.Text));
            int gy = ClampGrid(ParseGridValue(GridY.Text));
            (int dx, int dy) anchorKey = default;
            string anchorText = null;

            // 特殊模式：网格为 3×3 + "或" + 最中心色号非空 → 以中心色作为锚点。
            // 此时候选像素即中心色的连续区域，命中判定改由"周围条件"决定，
            // 避免候选点必然命中中心而失去周围颜色的判断。
            bool isOr = RBOr.IsChecked == true;
            bool useCenterAnchor = false;
            if (gx == 3 && gy == 3 && isOr)
            {
                (int, int) centerKey = (gx / 2, gy / 2); // 3×3 → (1,1)
                if (conditions.TryGetValue(centerKey, out var centerVal))
                {
                    anchorKey = centerKey;
                    anchorText = centerVal;
                    useCenterAnchor = true;
                    goto anchorFound;
                }
            }

            // 常规：按行优先取第一个非空条件作为锚点
            for (int dy = -1; dy <= gy; dy++)
            {
                for (int dx = -1; dx <= gx; dx++)
                {
                    if (conditions.TryGetValue((dx, dy), out var val))
                    {
                        anchorKey = (dx, dy);
                        anchorText = val;
                        goto anchorFound;
                    }
                }
            }
            return; // 无非空条件
        anchorFound:

            // 4. 定位候选像素（锚点色在整张图中出现的位置）
            Color anchorWPF = JacSk.SkDic[Int32.Parse(anchorText)];
            var targetColor = System.Drawing.Color.FromArgb(anchorWPF.A, anchorWPF.R, anchorWPF.G, anchorWPF.B);

            //选框悬浮层存在(有未提交浮动内容)时，整条包边管线改在悬浮层位图局部坐标上执行(预览语义)：
            //完成即交回悬浮层显示——与悬浮层“形状替换/填充”同类分流；主图与撤销栈不动，最终由既有“完成粘贴”提交。
            bool onFloatLayer = MainWindowRef.DraggableImage != null && MainWindowRef.DraggableImage.Source != null;
            WriteableBitmap workBmp = null;
            if (onFloatLayer)
            {
                workBmp = MainWindowRef.BeginFloatLayerEdit();
                if (workBmp == null) onFloatLayer = false;     //取不到工作副本(悬浮层形态异常)则回退主图管线
            }
            int width = onFloatLayer ? workBmp.PixelWidth : (int)MainWindowRef.jacImage.Width;
            int height = onFloatLayer ? workBmp.PixelHeight : (int)MainWindowRef.jacImage.Height;

            List<System.Drawing.Point> candidates;
            if (onFloatLayer)
            {
                //悬浮层本身就是框内内容，直接在其上定位候选，无需再从主图裁切
                candidates = JacTool.FindPointPosition(workBmp, targetColor);
            }
            else if (MainWindowRef.VisibleSelectRectangle.Width > 0 && MainWindowRef.VisibleSelectRectangle.Height > 0
                     && MainWindowRef.totalViewBitmap != null)
            {
                // visRect/选框来自 UI 坐标，滚动或缩放后可能超出位图范围，裁切矩形先钳制：
                // 越界的 Int32Rect 会让 CroppedBitmap 直接抛 ArgumentException 打断包边
                int offsetX = Math.Max(0, (int)MainWindowRef.visRectLeft);
                int offsetY = Math.Max(0, (int)MainWindowRef.visRectTop);
                int cropW = Math.Min((int)MainWindowRef.VisibleSelectRectangle.Width, MainWindowRef.totalViewBitmap.PixelWidth - offsetX);
                int cropH = Math.Min((int)MainWindowRef.VisibleSelectRectangle.Height, MainWindowRef.totalViewBitmap.PixelHeight - offsetY);
                if (cropW <= 0 || cropH <= 0)
                {
                    // 选区完全滑出位图：退化为整图定位，保证包边仍可用
                    candidates = JacTool.FindPointPosition(MainWindowRef.jacImage, targetColor);
                }
                else
                {
                    CroppedBitmap cropped = new CroppedBitmap(
                        MainWindowRef.totalViewBitmap, new Int32Rect(offsetX, offsetY, cropW, cropH));
                    WriteableBitmap clipBitmap = new WriteableBitmap(cropped);
                    var localPoints = JacTool.FindPointPosition(clipBitmap, targetColor);
                    candidates = localPoints.Select(p => new System.Drawing.Point(p.X + offsetX, p.Y + offsetY)).ToList();

                    // 副作用后置：RectangleAreaButton 挂 Checked 事件，赋值 true 会走 ToggleSelect_Click
                    // 可能清空撤销栈/销毁选区，必须在裁切与候选提取完成后才同步按钮状态，
                    // 避免裁切源被自身副作用破坏；已勾选时判等不重复赋值、不重复触发
                    if (MainWindowRef.RectangleAreaButton.IsChecked != true)
                        MainWindowRef.RectangleAreaButton.IsChecked = true;
                }
            }
            else
            {
                candidates = JacTool.FindPointPosition(MainWindowRef.jacImage, targetColor);
            }
            if (candidates.Count == 0) return;

            // 5. 预解析条件颜色
            var condColors = conditions.ToDictionary(
                kv => kv.Key,
                kv => JacSk.SkDic[Int32.Parse(kv.Value)]);

            // 6. 子区域匹配
            var seleJacIndex = MainWindowRef.seleJacIndex;
            var styleIndex = MainWindowRef.currentJacStyleIndex;
            //悬浮层情形：把全局色号数组临时换成局部数组——WriteResults/ApplyColorChanges 内部经 colorDatas
            //取到的即是悬浮层上下文；全局数组本体不改动、finally 还原(悬浮层未提交前主图色号应保持原值)。
            int[] globalColorData = MainWindowRef.colorDatas[seleJacIndex][styleIndex];
            int[] localColorData = null;
            if (onFloatLayer)
            {
                localColorData = BuildFloatColorData(workBmp);
                MainWindowRef.colorDatas[seleJacIndex][styleIndex] = localColorData;
            }
            var currentColorData = onFloatLayer ? localColorData : globalColorData;
            var standardDic = MainWindowRef.standardColorDic;
            //包边写入目标：悬浮层管线落 workBmp(预览)，主图管线落 jacImage；其余逻辑两者完全一致。
            WriteableBitmap targetImage = onFloatLayer ? workBmp : MainWindowRef.jacImage;

            try
            {
                MainWindowRef.changeDataPoint = new List<(int, int)>();

                var hitOrigins = new ConcurrentBag<System.Drawing.Point>();
                Parallel.ForEach(candidates, p =>
                {
                    int ox = p.X - anchorKey.dx;
                    int oy = p.Y - anchorKey.dy;

                    bool matched = !isOr; // OR 默认 false，AND 默认 true
                    foreach (var cond in conditions)
                    {
                        // 中心锚点"或"模式：候选像素必然与中心色匹配，跳过中心条件本身，
                        // 使命中判定完全交由周围条件（任一周围条件相符即命中）决定。
                        if (useCenterAnchor && isOr && cond.Key == anchorKey) continue;

                        int px = ox + cond.Key.dx;
                        int py = oy + cond.Key.dy;
                        if (px < 0 || py < 0 || px >= width || py >= height)
                        {
                            if (isOr) continue;
                            matched = false;
                            break;
                        }
                        int colorKey = currentColorData[px + py * width];
                        bool ok = standardDic.TryGetValue(colorKey, out var ccc);
                        if (ok)
                        {
                            var target = condColors[cond.Key];
                            ok = ccc.R == target.R && ccc.G == target.G && ccc.B == target.B;
                        }
                        if (isOr && ok) { matched = true; break; }
                        if (!isOr && !ok) { matched = false; break; }
                    }
                    if (matched) hitOrigins.Add(new System.Drawing.Point(ox, oy));
                });

                // 7. 写入结果
                // 中心锚点"或"模式下，仅将"周围条件色"替换为结果色，保护中心连通区域不被改变：
                // 传入按条件色构建的来源守卫，写入位置若当前像素不等于该位置的条件色则跳过。
                if (hitOrigins.Count > 0)
                {
                    Dictionary<(int, int), Color> sourceGuard = null;
                    if (useCenterAnchor)
                        sourceGuard = new Dictionary<(int, int), Color>(condColors);
                    WriteResults(hitOrigins.ToList(), results, seleJacIndex, styleIndex, targetImage, useCenterAnchor, sourceGuard);
                }

                // 8. 特殊"或"+中心锚点模式：若结果中心色相对条件中心色发生改变，
                //    则把所有命中连通区域的中心像素整体填充为结果中心色（不只是边缘命中点）。
                if (useCenterAnchor && hitOrigins.Count > 0
                    && results.TryGetValue(anchorKey, out var resCenterText)
                    && resCenterText != anchorText)
                {
                    var regionCenters = CollectMatchedCenterRegions(
                        candidates, hitOrigins.ToList(), anchorKey, width, height);
                    if (regionCenters.Count > 0)
                    {
                        Color rc = JacSk.SkDic[Int32.Parse(resCenterText)];
                        var rcSD = System.Drawing.Color.FromArgb(rc.A, rc.R, rc.G, rc.B);
                        var bag = new ConcurrentBag<System.Drawing.Point>(regionCenters);
                        ApplyColorChanges(rc, rcSD, bag, seleJacIndex, styleIndex, targetImage);
                    }
                }

                if (onFloatLayer)
                {
                    //悬浮层写坐标是本地位图坐标，对主图消费方(垫纱效应刷新等)无意义，丢弃；效果只交回悬浮层显示。
                    MainWindowRef.changeDataPoint = new List<(int, int)>();
                    MainWindowRef.CommitFloatLayerEdit(workBmp);
                }
                else
                {
                    MainWindowRef.DoStep();
                }
            }
            finally
            {
                //无论写入/提交是否抛异常，必须还原全局色号数组，防止 colorDatas 残留悬浮层局部上下文
                if (onFloatLayer)
                    MainWindowRef.colorDatas[seleJacIndex][styleIndex] = globalColorData;
            }
        }

        /// <summary>
        /// 由悬浮层位图构建局部色号索引数组(与全局 colorDatas 同构：index = x + y*width)：
        /// 像素 RGBA 反查 standardColorDic 得色号；透明/非标准色记 -1——
        /// 匹配端 TryGetValue(-1) 必失败(不误命中)，写出的边界外像素由提交时的 PreventOverflow 过滤。
        /// </summary>
        private int[] BuildFloatColorData(WriteableBitmap bmp)
        {
            int w = bmp.PixelWidth, h = bmp.PixelHeight;
            var rgbToKey = new Dictionary<(byte, byte, byte, byte), int>();
            foreach (var kv in MainWindowRef.standardColorDic)
                rgbToKey[(kv.Value.A, kv.Value.R, kv.Value.G, kv.Value.B)] = kv.Key;

            int[] data = new int[w * h];
            byte[] pixels = new byte[w * h * 4];                    //Bgra32，与主图管线同一像素假设
            bmp.CopyPixels(pixels, w * 4, 0);
            for (int i = 0; i < w * h; i++)
            {
                var c = (pixels[i * 4 + 3], pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4]);    //(A,R,G,B)
                data[i] = rgbToKey.TryGetValue(c, out int key) ? key : -1;
            }
            return data;
        }

        /// <summary>
        /// 将结果网格的非空值写入图像对应位置
        /// </summary>
        private void WriteResults(List<System.Drawing.Point> origins,
            Dictionary<(int dx, int dy), string> results,
            int seleJacIndex, int currentJacStyleIndex, WriteableBitmap jacImage,
            bool applySourceGuard = false, Dictionary<(int dx, int dy), Color> sourceGuard = null)
        {
            int width = (int)jacImage.Width;
            int height = (int)jacImage.Height;
            var currentColorData = MainWindowRef.colorDatas[seleJacIndex][currentJacStyleIndex];
            var standardDic = MainWindowRef.standardColorDic;
            var protValue = MainWindowRef.colorProtectionValue;
            var oddEven = MainWindowRef.oddEvenProtectionSetting;
            int totalW = MainWindowRef.totalBmpWidth;
            int totalH = MainWindowRef.totalBmpHeight;

            // 预解析所有 result colors
            var resultWPFColors = new Dictionary<(int dx, int dy), Color>();
            var resultSDColors = new Dictionary<(int dx, int dy), System.Drawing.Color>();
            var resultKeys = new Dictionary<(int dx, int dy), int>();
            foreach (var kv in results)
            {
                Color wpf = JacSk.SkDic[Int32.Parse(kv.Value)];
                resultWPFColors[kv.Key] = wpf;
                resultSDColors[kv.Key] = System.Drawing.Color.FromArgb(wpf.A, wpf.R, wpf.G, wpf.B);
                int key = -1;
                foreach (var pair in standardDic)
                {
                    if (pair.Value.A == wpf.A && pair.Value.R == wpf.R && pair.Value.G == wpf.G && pair.Value.B == wpf.B)
                    {
                        key = pair.Key;
                        break;
                    }
                }
                resultKeys[kv.Key] = key;
            }

            jacImage.Lock();
            IntPtr backBuffer = jacImage.BackBuffer;
            int stride = jacImage.BackBufferStride;

            try
            {
                foreach (var origin in origins)
                {
                    foreach (var res in results)
                    {
                        int px = origin.X + res.Key.dx;
                        int py = origin.Y + res.Key.dy;
                        if (px < 0 || py < 0 || px >= width || py >= height) continue;

                        int index = px + py * width;

                        // 来源守卫：仅当该位置当前像素等于对应"条件色"时才替换。
                        // 用于保护中心连通区域(其内部邻位不满足条件色，故不会被误改)。
                        if (applySourceGuard)
                        {
                            if (sourceGuard == null || !sourceGuard.TryGetValue(res.Key, out var guardWpf))
                                continue; // 该结果位无对应条件色，特殊"或"模式下不处理
                            if (!(standardDic.TryGetValue(currentColorData[index], out var curWpf)
                                  && curWpf.R == guardWpf.R && curWpf.G == guardWpf.G && curWpf.B == guardWpf.B))
                                continue;
                        }

                        if (ImageProcessing.IsColorProtection(currentColorData[index], protValue, index, totalW, totalH, oddEven))
                            continue;

                        int targetKey = resultKeys[res.Key];
                        if (targetKey == -1) continue;

                        MainWindowRef.changeDataPoint.Add((px, py));
                        currentColorData[index] = targetKey;

                        var sdColor = resultSDColors[res.Key];
                        unsafe
                        {
                            byte* pixels = (byte*)backBuffer.ToPointer();
                            int pixelOffset = py * stride + px * 4;
                            pixels[pixelOffset] = sdColor.B;
                            pixels[pixelOffset + 1] = sdColor.G;
                            pixels[pixelOffset + 2] = sdColor.R;
                            pixels[pixelOffset + 3] = sdColor.A;
                        }
                        jacImage.AddDirtyRect(new Int32Rect(px, py, 1, 1));
                    }
                }
            }
            finally
            {
                jacImage.Unlock();
            }
        }

        /// <summary>
        /// 特殊"或"+中心锚点模式：收集所有命中(qualifying)连通区域的中心色像素。
        /// 以 4-邻接在中心色候选像素间做洪泛，命中点所在的整块区域都会被收集（含内部），
        /// 从而可将区域中心色整体替换，而非仅边缘命中点。
        /// </summary>
        private List<System.Drawing.Point> CollectMatchedCenterRegions(
            List<System.Drawing.Point> centerPixels,
            List<System.Drawing.Point> hitOrigins,
            (int dx, int dy) anchorKey,
            int width, int height)
        {
            var inSet = new HashSet<long>();
            foreach (var p in centerPixels)
                inSet.Add((long)p.Y * width + p.X);

            var visited = new HashSet<long>();
            var result = new List<System.Drawing.Point>();
            int[] ddx = { -1, 1, 0, 0 };
            int[] ddy = { 0, 0, -1, 1 };

            foreach (var o in hitOrigins)
            {
                // 命中点的实际中心像素坐标 = origin + 锚点偏移
                int sx = o.X + anchorKey.dx;
                int sy = o.Y + anchorKey.dy;
                long start = (long)sy * width + sx;
                if (!inSet.Contains(start) || !visited.Add(start)) continue;

                var stack = new Stack<long>();
                stack.Push(start);
                while (stack.Count > 0)
                {
                    long cur = stack.Pop();
                    int cx = (int)(cur % width);
                    int cy = (int)(cur / width);
                    result.Add(new System.Drawing.Point(cx, cy));

                    for (int k = 0; k < 4; k++)
                    {
                        int nx = cx + ddx[k];
                        int ny = cy + ddy[k];
                        if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                        long nk = (long)ny * width + nx;
                        if (inSet.Contains(nk) && visited.Add(nk))
                            stack.Push(nk);
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// 导出时调用自动包边_对拉工艺（硬编码 ix=1，仅 RightMid 方向）
        /// </summary>
        public void AutoJacSide()
        {
            if (MainWindowRef == null) return;
            int seleJacIndex = 0;
            int currentJacStyleIndex = 0;
            foreach (ObservableCollection<ImageSource> imageList in MainWindowRef.basicImages)
            {
                seleJacIndex++;
                currentJacStyleIndex = 0;
                if (imageList == null) continue;

                foreach (ImageSource imgSource in imageList)
                {
                    currentJacStyleIndex++;
                    if (!(imgSource is WriteableBitmap jacImage)) continue;

                    int width = (int)jacImage.Width;
                    int height = (int)jacImage.Height;

                    // 16转4
                    Color borderColor = JacSk.SkDic[20];
                    var targetBorderColor = System.Drawing.Color.FromArgb(borderColor.A, borderColor.R, borderColor.G, borderColor.B);
                    var points = JacTool.FindPointPosition(jacImage, targetBorderColor);
                    if (points.Count != 0)
                        AutoReplaceRight(points, "16", "4", width, height, seleJacIndex - 1, currentJacStyleIndex - 1, jacImage);

                    // 20转8
                    borderColor = JacSk.SkDic[16];
                    targetBorderColor = System.Drawing.Color.FromArgb(borderColor.A, borderColor.R, borderColor.G, borderColor.B);
                    points = JacTool.FindPointPosition(jacImage, targetBorderColor);
                    if (points.Count != 0)
                        AutoReplaceRight(points, "20", "8", width, height, seleJacIndex - 1, currentJacStyleIndex - 1, jacImage);
                }
            }
        }

        /// <summary>
        /// AutoJacSide 专用：将每个锚点右侧 1 格(source→target)替换
        /// </summary>
        private void AutoReplaceRight(List<System.Drawing.Point> points, string sourceText, string targetText,
            int width, int height, int seleJacIndex, int currentJacStyleIndex, WriteableBitmap jacImage)
        {
            Color c2 = JacSk.SkDic[Int32.Parse(targetText)];
            Color replacedC = JacSk.SkDic[Int32.Parse(sourceText)];
            var sourceColor = System.Drawing.Color.FromArgb(replacedC.A, replacedC.R, replacedC.G, replacedC.B);
            var targetColorSD = System.Drawing.Color.FromArgb(c2.A, c2.R, c2.G, c2.B);
            Color targetColorWPF = Color.FromArgb(c2.A, c2.R, c2.G, c2.B);

            var currentColorData = MainWindowRef.colorDatas[seleJacIndex][currentJacStyleIndex];
            var standardDic = MainWindowRef.standardColorDic;

            var needChangePoints = new ConcurrentBag<System.Drawing.Point>();
            Parallel.ForEach(points, p =>
            {
                System.Drawing.Point q1 = new System.Drawing.Point(p.X + 1, p.Y);
                if (q1.X < 0 || q1.Y < 0 || q1.X >= width || q1.Y >= height) return;
                int colorKey = currentColorData[q1.X + q1.Y * width];
                if (standardDic.TryGetValue(colorKey, out var ccc))
                {
                    if (ccc.R == sourceColor.R && ccc.G == sourceColor.G && ccc.B == sourceColor.B)
                        needChangePoints.Add(q1);
                }
            });

            ApplyColorChanges(targetColorWPF, targetColorSD, needChangePoints, seleJacIndex, currentJacStyleIndex, jacImage);
        }

        /// <summary>
        /// 像素颜色替换底层方法（颜色保护、撤销记录）
        /// </summary>
        private void ApplyColorChanges(Color targetColorWPF, System.Drawing.Color targetColorSD,
            ConcurrentBag<System.Drawing.Point> needChangePoints,
            int seleJacIndex, int currentJacStyleIndex, WriteableBitmap jacImage)
        {
            int width = (int)jacImage.Width;
            int height = (int)jacImage.Height;
            var currentColorData = MainWindowRef.colorDatas[seleJacIndex][currentJacStyleIndex];
            var standardDic = MainWindowRef.standardColorDic;
            var protValue = MainWindowRef.colorProtectionValue;
            var oddEven = MainWindowRef.oddEvenProtectionSetting;
            int totalW = MainWindowRef.totalBmpWidth;
            int totalH = MainWindowRef.totalBmpHeight;

            int targetKey = -1;
            foreach (var pair in standardDic)
            {
                if (pair.Value.A == targetColorWPF.A && pair.Value.R == targetColorWPF.R
                    && pair.Value.G == targetColorWPF.G && pair.Value.B == targetColorWPF.B)
                {
                    targetKey = pair.Key;
                    break;
                }
            }
            if (targetKey == -1) return;

            jacImage.Lock();
            IntPtr backBuffer = jacImage.BackBuffer;
            int stride = jacImage.BackBufferStride;

            try
            {
                foreach (var point in needChangePoints)
                {
                    int index = point.X + point.Y * width;
                    if (ImageProcessing.IsColorProtection(currentColorData[index], protValue, index, totalW, totalH, oddEven))
                        continue;

                    MainWindowRef.changeDataPoint.Add((point.X, point.Y));
                    currentColorData[index] = targetKey;

                    unsafe
                    {
                        byte* pixels = (byte*)backBuffer.ToPointer();
                        int pixelOffset = point.Y * stride + point.X * 4;
                        pixels[pixelOffset] = targetColorSD.B;
                        pixels[pixelOffset + 1] = targetColorSD.G;
                        pixels[pixelOffset + 2] = targetColorSD.R;
                        pixels[pixelOffset + 3] = targetColorSD.A;
                    }
                    jacImage.AddDirtyRect(new Int32Rect(point.X, point.Y, 1, 1));
                }
            }
            finally
            {
                jacImage.Unlock();
            }
        }

        #endregion

        #region 序列化与兼容辅助

        /// <summary>
        /// 将字典序列化为 JSON：{"dx,dy":"colorText", ...}
        /// </summary>
        private string SerializeGrid(Dictionary<(int dx, int dy), TextBox> dict)
        {
            var data = dict
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Value.Text))
                .ToDictionary(kv => $"{kv.Key.dx},{kv.Key.dy}", kv => kv.Value.Text.Trim());
            return JsonSerializer.Serialize(data);
        }

        /// <summary>
        /// 从 JSON 字典恢复 TextBox 内容
        /// </summary>
        private void LoadDictFromJson(Dictionary<(int, int), TextBox> dict, Dictionary<string, string> jsonData)
        {
            // 先清空
            foreach (var tb in dict.Values) tb.Text = "";
            if (jsonData == null) return;

            foreach (var kv in jsonData)
            {
                var parts = kv.Key.Split(',');
                if (parts.Length == 2 && int.TryParse(parts[0], out int dx) && int.TryParse(parts[1], out int dy))
                {
                    if (dict.TryGetValue((dx, dy), out var tb))
                        tb.Text = kv.Value;
                }
            }
        }

        /// <summary>
        /// 旧 3x3 条件数据映射到 condBoxes（NeedleNum=1 兼容）。
        /// 注意键系统一：BuildGridCells 生成 0 基键 (0..gx-1, 0..gy-1)，旧列语义的 -1..1 相对偏移
        /// 须整体 +1 映射到左上 3×3 九宫，否则 SetBox 永不命中、旧模板静默显示空白。
        /// </summary>
        private void LoadLegacyConditions(JacBindingTemplate step)
        {
            foreach (var tb in condBoxes.Values) tb.Text = "";
            SetBox(condBoxes, (0, 0), step.LeftUP);
            SetBox(condBoxes, (1, 0), step.UpMid);
            SetBox(condBoxes, (2, 0), step.RightUP);
            SetBox(condBoxes, (0, 1), step.LeftMid);
            SetBox(condBoxes, (1, 1), step.MidColor);
            SetBox(condBoxes, (2, 1), step.RightMid);
            SetBox(condBoxes, (0, 2), step.LeftDown);
            SetBox(condBoxes, (1, 2), step.DownMid);
            SetBox(condBoxes, (2, 2), step.RightDown);
        }

        private void LoadLegacyResults(JacBindingTemplate step)
        {
            foreach (var tb in resBoxes.Values) tb.Text = "";
            SetBox(resBoxes, (0, 0), step.ReLeftUP);
            SetBox(resBoxes, (1, 0), step.ReUpMid);
            SetBox(resBoxes, (2, 0), step.ReRightUP);
            SetBox(resBoxes, (0, 1), step.ReLeftMid);
            SetBox(resBoxes, (1, 1), step.ReMidColor);
            SetBox(resBoxes, (2, 1), step.ReRightMid);
            SetBox(resBoxes, (0, 2), step.ReLeftDown);
            SetBox(resBoxes, (1, 2), step.ReDownMid);
            SetBox(resBoxes, (2, 2), step.ReRightDown);
        }

        private void SetBox(Dictionary<(int, int), TextBox> dict, (int, int) key, string value)
        {
            if (dict.TryGetValue(key, out var tb) && !string.IsNullOrEmpty(value))
                tb.Text = value;
        }

        /// <summary>
        /// 保存时将 3x3 部分写入旧列（兼容旧客户端读取）。
        /// 键系统一为 0 基左上九宫（与 LoadLegacyConditions 互逆）；旧键系 -1..1 在 0 基字典上
        /// 永不命中，此前每次保存都把旧 18 列写成空串，破坏旧客户端兼容。
        /// 网格大于 3×3 时仅回写左上 3×3（旧客户端本就只能表达 3×3，完整数据以 JSON 列为准）。
        /// </summary>
        private void SaveLegacyColumns(JacBindingTemplate t)
        {
            t.LeftUP = GetBoxText(condBoxes, (0, 0));
            t.UpMid = GetBoxText(condBoxes, (1, 0));
            t.RightUP = GetBoxText(condBoxes, (2, 0));
            t.LeftMid = GetBoxText(condBoxes, (0, 1));
            t.MidColor = GetBoxText(condBoxes, (1, 1));
            t.RightMid = GetBoxText(condBoxes, (2, 1));
            t.LeftDown = GetBoxText(condBoxes, (0, 2));
            t.DownMid = GetBoxText(condBoxes, (1, 2));
            t.RightDown = GetBoxText(condBoxes, (2, 2));

            t.ReLeftUP = GetBoxText(resBoxes, (0, 0));
            t.ReUpMid = GetBoxText(resBoxes, (1, 0));
            t.ReRightUP = GetBoxText(resBoxes, (2, 0));
            t.ReLeftMid = GetBoxText(resBoxes, (0, 1));
            t.ReMidColor = GetBoxText(resBoxes, (1, 1));
            t.ReRightMid = GetBoxText(resBoxes, (2, 1));
            t.ReLeftDown = GetBoxText(resBoxes, (0, 2));
            t.ReDownMid = GetBoxText(resBoxes, (1, 2));
            t.ReRightDown = GetBoxText(resBoxes, (2, 2));
        }

        private string GetBoxText(Dictionary<(int, int), TextBox> dict, (int, int) key)
        {
            return dict.TryGetValue(key, out var tb) ? tb.Text.Trim() : "";
        }

        #endregion
    }
}
