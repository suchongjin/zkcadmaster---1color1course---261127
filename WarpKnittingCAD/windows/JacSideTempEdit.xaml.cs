using Accord;
using SqlSugar;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// JacSideTempEdit.xaml 的交互逻辑
    /// </summary>
    public partial class JacSideTempEdit : Window
    {
        private UCJacSide jacBindingWin;
        private ISqlSugarClient _db { get => DbHelper.Instance.Db; }
        private List<JacSideTemplate> _sideTemps;         //包边模板
        private List<JacBindingTemplate> _sideSteps;      //包边步骤    
        private List<JacBindingTemplate> _sideTempsSteps = new List<JacBindingTemplate>();      //包边模板里的步骤

        private object _savedSideStepItem;
        private object _savedSideTempItem;

        public JacSideTempEdit(UCJacSide jacPanel)
        {
            InitializeComponent();
            this.jacBindingWin = jacPanel;
            // 面板嵌入主窗口后不再是独立 Window，归属窗口取面板所在的主窗口
            this.Owner = Window.GetWindow(jacPanel) ?? Application.Current.MainWindow;
            LoadDateGrid();
        }

        /// <summary>
        /// 初始化表格信息
        /// </summary>
        private void LoadDateGrid()
        {
            _sideTemps = _db.Queryable<JacSideTemplate>().ToList();
            _sideSteps = _db.Queryable<JacBindingTemplate>().ToList();
            AllSideStepDataGrid.ItemsSource = _sideSteps;
            SideTempDataGrid.ItemsSource = _sideTemps;

            //原条件 SideStepDataGrid.SelectedItem is JacSideTemplate 恒为假(取错表且类型不符)，
            //改为直接刷新：无选中模板时该调用会安全地清空模板内步骤表，保持三表状态一致
            LoadSideTempsSteps();
        }

        // 动态预览网格字典
        private Dictionary<(int dx, int dy), TextBox> _condBoxes = new();
        private Dictionary<(int dx, int dy), TextBox> _resBoxes = new();

        private void BuildPreviewGrids(Grid container, Dictionary<(int, int), TextBox> dict, int gx, int gy)
        {
            container.Children.Clear();
            container.ColumnDefinitions.Clear();
            container.RowDefinitions.Clear();
            dict.Clear();

            // 预览区较小：上限 40，下限 14，超出时按空间压缩撑满
            int cell = Math.Max(14, Math.Min(40, 180 / Math.Max(gx, gy)));

            var style = FindResource("CellTextBox") as Style;

            for (int c = 0; c < gx; c++)
                container.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cell) });
            for (int r = 0; r < gy; r++)
                container.RowDefinitions.Add(new RowDefinition { Height = new GridLength(cell) });

            container.Width = gx * cell;
            container.Height = gy * cell;

            for (int y = 0; y < gy; y++)
            {
                for (int x = 0; x < gx; x++)
                {
                    var tb = new TextBox
                    {
                        Width = cell,
                        Height = cell,
                        //Margin = new Thickness(2),
                        Background = Brushes.Transparent
                    };
                    if (style != null) tb.Style = style;

                    // 预览窗口只读，无需挂输入验证；但颜色显示逻辑要保留
                    tb.TextChanged += PreviewColor_TextChanged;

                    Grid.SetColumn(tb, x);
                    Grid.SetRow(tb, y);
                    container.Children.Add(tb);
                    dict[(x, y)] = tb;
                }
            }
        }

        private void PreviewColor_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is TextBox st)
            {
                if (int.TryParse(st.Text, out int i) && JacSk.SkDic.TryGetValue(i, out var c))
                    st.Background = new SolidColorBrush(c);
                else
                    st.Background = Brushes.Transparent;
            }
        }


        /// <summary>
        /// 加载步骤列表
        /// </summary>
        private void LoadSideTempsSteps()
        {
            _sideTempsSteps.Clear();

            if (SideTempDataGrid.SelectedItem == null)
            {
                SideStepDataGrid.ItemsSource = null;
                return;
            }

            if (!(SideTempDataGrid.SelectedItem is JacSideTemplate selectedSideTemp))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(selectedSideTemp.SideStepId))
            {
                SideStepDataGrid.ItemsSource = null;
                return;
            }

            _sideSteps = _db.Queryable<JacBindingTemplate>().ToList();
            //重查后必须同步“全部步骤”表的数据源：只换 _sideSteps 字段不重绑 ItemsSource，
            //AllSideStepDataGrid 仍指向旧列表引用，全局步骤增删后右侧表格不实时刷新
            AllSideStepDataGrid.ItemsSource = _sideSteps;

            var sideStepIds = selectedSideTemp.SideStepId.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            //按 SideStepId 的逗号顺序逐个取步：Where(Contains) 返回的是数据库行序，
            //且下方会把取到的顺序归一化回写入库——用行序会把模板定义的步骤次序冲掉
            var matchedSteps = new List<JacBindingTemplate>();
            foreach (var sid in sideStepIds)
            {
                var st = _sideSteps.FirstOrDefault(s => s.Id.ToString() == sid && !string.IsNullOrEmpty(s.JacBindingName));
                if (st != null && !matchedSteps.Contains(st)) matchedSteps.Add(st);
            }

            selectedSideTemp.SideStepId = string.Join(",", matchedSteps.Select(s => s.Id.ToString()));

            _db.Updateable(selectedSideTemp).ExecuteCommand();

            List<JacBindingTemplate> TempsSteps = new List<JacBindingTemplate>();
            TempsSteps.AddRange(matchedSteps);

            SideStepDataGrid.ItemsSource = null;
            SideStepDataGrid.ItemsSource = _sideTempsSteps = TempsSteps;
        }

        private void SideTempDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LoadSideTempsSteps();
        }

        private void AllSideStepDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selectedJacBinding = AllSideStepDataGrid.SelectedItem as JacBindingTemplate;
            SelectChanged(selectedJacBinding);
        }

        private void SideStepDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selectedJacBinding = SideStepDataGrid.SelectedItem as JacBindingTemplate;
            SelectChanged(selectedJacBinding);
        }

        private void SelectChanged(JacBindingTemplate step)
        {
            if (step == null) return;

            int gx = ParseGridValue(step.GridX);
            int gy = ParseGridValue(step.GridY);
            if (gx < 1 && !string.IsNullOrEmpty(step.NeedleNum)) gx = ParseGridValue(step.NeedleNum);
            if (gy < 1 && !string.IsNullOrEmpty(step.NeedleNum)) gy = ParseGridValue(step.NeedleNum);
            gx = ClampGrid(gx);
            gy = ClampGrid(gy);

            EdGridX.Text = gx.ToString();
            EdGridY.Text = gy.ToString();

            // 按新尺寸重建网格
            BuildPreviewGrids(EdConditionGrid, _condBoxes, gx, gy);
            BuildPreviewGrids(EdResultGrid, _resBoxes, gx, gy);

            // 优先读 JSON，无 JSON 回退旧 18 列
            if (!string.IsNullOrEmpty(step.ConditionGridJson))
                LoadDictFromJson(_condBoxes, JsonSerializer.Deserialize<Dictionary<string, string>>(step.ConditionGridJson));
            else
                LoadLegacyConditions(step);

            if (!string.IsNullOrEmpty(step.ResultGridJson))
                LoadDictFromJson(_resBoxes, JsonSerializer.Deserialize<Dictionary<string, string>>(step.ResultGridJson));
            else
                LoadLegacyResults(step);

            //NeedleNum.Text = step.NeedleNum;    兼容旧字段显示，可自行决定去留
        }
        private int ParseGridValue(string text) => int.TryParse(text, out int v) ? v : 3;
        private int ClampGrid(int v) => Math.Max(3, Math.Min(9, v));

        private void LoadDictFromJson(Dictionary<(int, int), TextBox> dict, Dictionary<string, string> jsonData)
        {
            foreach (var tb in dict.Values) tb.Text = "";
            if (jsonData == null) return;
            foreach (var kv in jsonData)
            {
                var parts = kv.Key.Split(',');
                if (parts.Length == 2 && int.TryParse(parts[0], out int dx) && int.TryParse(parts[1], out int dy))
                    if (dict.TryGetValue((dx, dy), out var tb))
                        tb.Text = kv.Value;
            }
        }

        private void LoadLegacyConditions(JacBindingTemplate step)
        {
            foreach (var tb in _condBoxes.Values) tb.Text = "";
            SetBox(_condBoxes, (-1, -1), step.LeftUP);
            SetBox(_condBoxes, (0, -1), step.UpMid);
            SetBox(_condBoxes, (1, -1), step.RightUP);
            SetBox(_condBoxes, (-1, 0), step.LeftMid);
            SetBox(_condBoxes, (0, 0), step.MidColor);
            SetBox(_condBoxes, (1, 0), step.RightMid);
            SetBox(_condBoxes, (-1, 1), step.LeftDown);
            SetBox(_condBoxes, (0, 1), step.DownMid);
            SetBox(_condBoxes, (1, 1), step.RightDown);
        }

        private void LoadLegacyResults(JacBindingTemplate step)
        {
            foreach (var tb in _resBoxes.Values) tb.Text = "";
            SetBox(_resBoxes, (-1, -1), step.ReLeftUP);
            SetBox(_resBoxes, (0, -1), step.ReUpMid);
            SetBox(_resBoxes, (1, -1), step.ReRightUP);
            SetBox(_resBoxes, (-1, 0), step.ReLeftMid);
            SetBox(_resBoxes, (0, 0), step.ReMidColor);
            SetBox(_resBoxes, (1, 0), step.ReRightMid);
            SetBox(_resBoxes, (-1, 1), step.ReLeftDown);
            SetBox(_resBoxes, (0, 1), step.ReDownMid);
            SetBox(_resBoxes, (1, 1), step.ReRightDown);
        }

        private void SetBox(Dictionary<(int, int), TextBox> dict, (int, int) key, string value)
        {
            if (dict.TryGetValue(key, out var tb) && !string.IsNullOrEmpty(value))
                tb.Text = value;
        }

        //private void BackgroundColor_TextChanged(object sender, TextChangedEventArgs e)
        //{
        //    TextBox st = sender as TextBox;
        //    if (st.Text != "")
        //    {
        //        int i = Int32.Parse(st.Text);
        //        Color s = JacSk.SkDic[i];
        //        if (st.Name == "MidColor" || st.Name == "ReMidColor")
        //        {
        //            MidColor.Background = ReMidColor.Background = new SolidColorBrush(s);
        //            MidColor.Text = ReMidColor.Text = st.Text.ToString();
        //        }
        //        else
        //        {
        //            st.Background = new SolidColorBrush(s);
        //        }
        //    }
        //    else
        //    {
        //        st.Background = Brushes.Transparent;
        //    }
        //}

        private void AddTemp_Click(object sender, RoutedEventArgs e)
        {
            InputMessage inputMessage = new InputMessage { Owner = this };   // 本类是 Window，居中基准取自身；InputMessage 默认 CenterOwner 故 Owner 不可缺  
            inputMessage.ShowDialog();

            if (inputMessage.DialogResult != true) return;

            string name = inputMessage.Tag?.ToString().Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                ShowPrompt("NamePrompt");
                return;
            }

            JacSideTemplate newTemp = new JacSideTemplate()
            {
                SideTempName = name
            };

            var existingTemp = _db.Queryable<JacSideTemplate>()
                                          .First(a => a.SideTempName == name);

            //输入名称是否与现有模板重名
            if (existingTemp != null)
            {
                ShowPrompt("DuplicateName");
                return;
            }
            else
            {
                newTemp.InitEntityWithId();
                _db.Insertable(newTemp).ExecuteCommand();

                LoadDateGrid();
            }
        }

        private void DelTemp_Click(object sender, RoutedEventArgs e)
        {
            if (SideTempDataGrid.SelectedItem is JacSideTemplate selectedSideTemp)
            {
                MessageBoxResult result = MessageDialog.Show(this, (String)Application.Current.FindResource("DelTemplate") + $"{selectedSideTemp.SideTempName}",
                                (String)Application.Current.FindResource("Prompt"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    _sideTemps.Remove(selectedSideTemp);
                    DelTempData(selectedSideTemp);
                    SideTempDataGrid.ItemsSource = null;
                    SideTempDataGrid.ItemsSource = _sideTemps;
                    LoadSideTempsSteps();
                }
            }
            else
            {
                ShowPrompt("Unselected");
            }
        }

        private void DelStep_Click(object sender, RoutedEventArgs e)
        {
            var selectedSideStep = SideStepDataGrid.SelectedItem as JacBindingTemplate;
            var sideTemplate = SideTempDataGrid.SelectedItem as JacSideTemplate ?? _savedSideTempItem as JacSideTemplate;
            if (selectedSideStep == null || sideTemplate == null)
            {
                MessageDialog.Show(this, (String)Application.Current.FindResource("Unselected"));
                return;
            }

            MessageBoxResult result = MessageDialog.Show(this, (String)Application.Current.FindResource("DelStep") + $"{selectedSideStep.JacBindingName}",
                            (String)Application.Current.FindResource("Prompt"), MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;

            // 模板内“删除步骤”仅解除关联：把该步骤 Id 从模板 SideStepId 中剔除并更新模板行。
            // 步骤本体存于全局步骤库(JacBindingTemplate 表)，可能被其它模板引用，
            // 之前直接 _db.Deleteable(step) 会把步骤数据一并物理删除，不符合“移出模板”语义；
            // 全局删步骤请走“全部步骤”表的 DelStepsBtn_Click
            var ids = (sideTemplate.SideStepId ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .ToList();
            ids.RemoveAll(id => id == selectedSideStep.Id.ToString());
            sideTemplate.SideStepId = string.Join(",", ids);
            _db.Updateable(sideTemplate).ExecuteCommand();

            //重绑模板内步骤表(List<T> 无变更通知，需重新 ItemsSource 才能实时刷新)
            LoadSideTempsSteps();
        }


        /// <summary>
        /// 删除模板
        /// </summary>
        /// <param name="machine"></param>
        /// <returns></returns>
        private bool DelTempData(JacSideTemplate SideTemp)
        {
            return _db.Deleteable(SideTemp).ExecuteCommand() > 0;
        }

        /// <summary>
        /// 删除步骤
        /// </summary>
        /// <param name="machine"></param>
        /// <returns></returns>
        private bool DelStepData(JacBindingTemplate SideStep)
        {
            return _db.Deleteable(SideStep).ExecuteCommand() > 0;
        }

        /// <summary>
        /// 本窗口提示框的统一出口：走 MessageDialog 而非原生 MessageBox。
        /// 原生单参重载会留下空标题、无图标、按屏幕居中，按钮文案还跟随系统语言（英文界面下会出现英文正文配中文“确定”）；
        /// MessageDialog 按 Owner 居中，标题与按钮均取语言字典键，故中英文界面下整套一致。
        /// </summary>
        /// <param name="messageKey">正文的语言键</param>
        /// <param name="image">图标级别，默认警示</param>
        /// <param name="titleKey">标题语言键，默认 Warning；成功类提示传 Prompt 以免把“添加成功”也画成黄三角</param>
        private void ShowPrompt(string messageKey, MessageBoxImage image = MessageBoxImage.Warning, string titleKey = "Warning")
        {
            MessageDialog.Show(this, (string)Application.Current.FindResource(messageKey),
                (string)Application.Current.FindResource(titleKey), MessageBoxButton.OK, image);
        }

        private void AddStep_Click(object sender, RoutedEventArgs e)
        {
            //添加源必须取“全部步骤”表(AllSideStepDataGrid)的选中项：原写法先取 SideStepDataGrid
            //(模板内步骤表)的旧选中项，用户在全部步骤表里新选的步骤永远轮不到，
            //表现为点“添加”无反应或误报“步骤已存在”；失焦兜底项 _savedSideStepItem 同样来自全部步骤表
            var selectedSideStep = AllSideStepDataGrid.SelectedItem as JacBindingTemplate
                                   ?? _savedSideStepItem as JacBindingTemplate;
            var sideTemplate = SideTempDataGrid.SelectedItem as JacSideTemplate ?? _savedSideTempItem as JacSideTemplate;

            if (selectedSideStep == null)
            {
                ShowPrompt("SelectAddStep"); return;
            }
            if (sideTemplate == null)
            {
                ShowPrompt("SelectAddTemplate"); return;
            }

            var stepId = selectedSideStep.Id.ToString();

            if (!sideTemplate.SideStepId.IsNullOrEmpty())
            {
                var existingIds = sideTemplate.SideStepId
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .ToList();

                if (existingIds.Contains(stepId))
                {
                    ShowPrompt("StepExists");
                    return;
                }
            }

            sideTemplate.SideStepId = string.IsNullOrEmpty(sideTemplate.SideStepId)
                ? stepId
                : $"{sideTemplate.SideStepId},{stepId}";

            //显式落库：不能只依赖 LoadSideTempsSteps 的隐式回写(其入口判空后可能提前返回不更新)
            _db.Updateable(sideTemplate).ExecuteCommand();

            //重绑模板内步骤表，添加结果实时刷新
            LoadSideTempsSteps();

            ShowPrompt("StepAddedSuccessfully", MessageBoxImage.Information, "Prompt");
        }

        private void AllSideStepDataGrid_LostFocus(object sender, RoutedEventArgs e)
        {
            if (AllSideStepDataGrid.SelectedItem != null)
                _savedSideStepItem = AllSideStepDataGrid.SelectedItem;
        }

        private void SideTempDataGrid_LostFocus(object sender, RoutedEventArgs e)
        {
            if (SideTempDataGrid.SelectedItem != null)
                _savedSideTempItem = SideTempDataGrid.SelectedItem;
        }

        private void DelStepsBtn_Click(object sender, RoutedEventArgs e)
        {
            if (AllSideStepDataGrid.SelectedItem is JacBindingTemplate selectedSideStep)
            {
                MessageBoxResult result = MessageDialog.Show(this, (String)Application.Current.FindResource("DelStep") + $"{selectedSideStep.JacBindingName}",
                                (String)Application.Current.FindResource("Prompt"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    DelStepData(selectedSideStep);
                }
                LoadDateGrid();
            }
            else
            {
                ShowPrompt("Unselected");
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // ESC 关窗：本窗口没有可标 IsCancel 的取消按钮（不同于 InputMessage），又是 ShowDialog 模态打开，
            // 不在此接管就只能靠标题栏 X 关。必须写在下面 Delete 早退之前，否则第一行就把 ESC 挡掉。
            // 无“ESC 应先取消编辑”的冲突态：三个表格走 CompactDataGrid（IsReadOnly=True）、文本框均只读。
            // 收尾也不会被绕过：刷新归属面板下拉的逻辑挂在 Closed 事件（Window_Closed），X 与 ESC 走同一条路。
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
                return;
            }

            if (e.Key != Key.Delete) return;

            // 根据当前键盘焦点判断哪个表格处于激活状态
            if (SideTempDataGrid.IsKeyboardFocusWithin)
            {
                DelTemp_Click(sender, null);
                e.Handled = true;
            }
            else if (SideStepDataGrid.IsKeyboardFocusWithin)
            {
                DelStep_Click(sender, null);
                e.Handled = true;
            }
            else if (AllSideStepDataGrid.IsKeyboardFocusWithin)
            {
                DelStepsBtn_Click(sender, null);
                e.Handled = true;
            }
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            //只刷新包边面板两个下拉框的数据源，保留条件/结果网格与 GridX/GridY 等正在编辑的内容。
            //原实现走 LoadComboBoxData：其末尾 ResetStepComboBox→ClearStepDetails 会把网格全部清空，
            //且恢复 SelectedValue 会连锁加载步骤数据覆盖面板编辑内容
            jacBindingWin.RefreshTemplateDropdownData();
        }
    }
}
