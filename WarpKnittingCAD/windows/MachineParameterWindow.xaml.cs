using SqlSugar;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Reflection;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;


namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// MachineParameterWindow.xaml 的交互逻辑
    ///
    /// 弹框口径：本窗口一律走 MessageDialog.Show(this, ...)，不再用原生 MessageBox.Show——
    /// 原生框在本机(Windows 25H2)不按 owner 居中（单参写法连标题都是空的），
    /// MessageDialog 用 CenterOwner 会居中于本窗口，按钮文案取语言键（中文 是/否/取消，英文 Yes/No/Cancel）。
    /// 原来的单参 MessageBox.Show(msg) 对应 MessageDialog.Show(this, msg)（两参重载内部补标题 Prompt + 确定按钮）。
    /// </summary>
    public partial class MachineParameterWindow : Window
    {
        //private string jsonFilePath = Environment.CurrentDirectory + "\\Resources\\MachineData.json";
        private ObservableCollection<MachineData> machines = new ObservableCollection<MachineData>();

        // 存储修改过了的数据Id

        private List<long> editMachineIds = new List<long>();
        private List<long> editGuideBarIds = new List<long>();

        // 切换机型弹框中回退选中时会重入 SelectionChanged，用此标志屏蔽一次，避免递归与误弹框
        private bool handlingMachineSwitch = false;

        // 机型行参数是否已成功落库过：SaveMachinesToDb 只刷 machines 快照不碰主窗显示层
        //（主窗刷新段历史上只内联在 Save_G 尾部），故在关窗时按此标志补一次刷新；未保存过则不重画。
        private bool machineRowSaved = false;
        // 梳栉行参数是否已成功落库过：与 machineRowSaved 同理，关窗时需判断是否补刷主窗穿经页。
        private bool guideBarRowSaved = false;

        public ISqlSugarClient _db { get => DbHelper.Instance.Db; }
        private MainWindow mainWin;

        public MachineParameterWindow(MainWindow mainWindow)
        {
            InitializeComponent();
            // RT 值设定已迁移到“基本组织”页按贾卡统一设置，运行时移除该列（保留 XAML 定义便于回滚）
            var rtColumn = GuideBarDataGrid.Columns.FirstOrDefault(c => (c.Header as string) == "RT");
            if (rtColumn != null)
            {
                GuideBarDataGrid.Columns.Remove(rtColumn);
            }
            mainWin = mainWindow;
            this.Owner = mainWindow;
            LoadMachinesData();
            MachineDataGrid.ItemsSource = machines;
            if (mainWin.machine != null)
            {
                // 优先选中当前机型；按名匹配不到（如当前机型名被改过）时回退第一行，避免空引用
                var mainMachine = machines.FirstOrDefault(a => a.MachineName == mainWin.machine.MachineName)
                    ?? machines.FirstOrDefault();
                MachineDataGrid.SelectedItem = mainMachine;
                GuideBarDataGrid.ItemsSource = mainMachine?.GuideBars;
            }
            else
            {
                // 默认选中第一个机型
                MachineDataGrid.SelectedItem = machines.FirstOrDefault();
                GuideBarDataGrid.ItemsSource = machines.FirstOrDefault()?.GuideBars;
            }
            CreateCommand();
            // 打开时把当前机型滚入可视区：构造期 DataGrid 行尚未 realize，仅设 SelectedItem 不保证自动滚到该行（当前机型靠后时列表仍停在顶部）。
            // 延后到 Loaded（行已生成）再 ScrollIntoView，确保打开即定位到当前机型。
            Loaded += (s, e) =>
            {
                if (MachineDataGrid.SelectedItem != null)
                    MachineDataGrid.ScrollIntoView(MachineDataGrid.SelectedItem);
            };
        }
        private void CreateCommand()
        {
            RoutedCommand winESC = new RoutedCommand();
            winESC.InputGestures.Add(new KeyGesture(Key.Escape));

            CommandBindings.Add(new CommandBinding(winESC, Window_Close));
        }
        private void Window_Close(object sender, ExecutedRoutedEventArgs e)
        {
            this.Close();
        }

        /// <summary>
        /// 查找所有机型
        /// </summary>
        public void LoadMachinesData()
        {
            // 老库缺「机号」列时先补列再查：本窗首查即 SELECT CombGauge，缺列会整条被 MySQL 拒（SQLite 下自愈内部自动跳过）
            ProgramInitHelper.EnsureSchemaColumns();
            //本机自定义顺序优先。排序规则收口在 MachineOrderStore.SortBySavedOrder：主窗 GetMachine、
            //新建文件页也走同一个入口，三处口径必须同源，否则机型下拉与本页列表的顺序会对不上。
            var machineList = MachineOrderStore.SortBySavedOrder(
                _db.Queryable<MachineData>().Includes(a => a.GuideBars).ToList(), m => m.Id);

            machines = new ObservableCollection<MachineData>(machineList);
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
        }
        private void MachinesDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (handlingMachineSwitch) return;

            // 离开某机型时，若该机型梳栉有未落库修改，必须先结算：
            // SaveGuideBarsToDb 取的是“当前选中机型”的行作落库源，若不先结算，
            // 切换后旧机型的脏 Id 匹配不到行会被静默清空（已实证的丢数据 bug）。
            var prevMachine = e.RemovedItems.OfType<MachineData>().FirstOrDefault();
            if (prevMachine != null && editGuideBarIds.Count > 0)
            {
                GuideBarDataGrid.CommitEdit(DataGridEditingUnit.Row, true);

                var result = MessageDialog.Show(this,
                    (string)Application.Current.FindResource("PromptSaveBeforeSwitch"),
                    (string)Application.Current.FindResource("ConfirmSave"),
                    MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

                if (result == MessageBoxResult.Cancel)
                {
                    // 取消切换：回到上一机型（ItemsSource 尚未改，仍为 prev 的梳栉，无需重置）
                    RevertSelection(prevMachine);
                    return;
                }
                if (result == MessageBoxResult.Yes)
                {
                    if (!SaveGuideBarsToDb(prevMachine))
                    {
                        // 保存失败：留在上一机型让用户修正后再切
                        RevertSelection(prevMachine);
                        return;
                    }
                }
                else // 否=放弃上一机型梳栉修改：从库回读覆盖内存，避免显示值与库不一致
                {
                    ReloadGuideBars(prevMachine);
                    editGuideBarIds.Clear();
                }
            }

            if (MachineDataGrid.SelectedItem is MachineData selectMachine)
            {
                GuideBarDataGrid.ItemsSource = selectMachine.GuideBars;
            }
        }

        // 同步还原会被随后的 DataGrid 鼠标选中收尾覆盖（实测：高亮停在被点的行、右页却不跟随）。
        // 延后到输入处理完成后（Background 优先级）再回退选中，并同时把右页 ItemsSource 指回该机型，强制左右一致。
        // 回退选中会重入 SelectionChanged，用标志屏蔽一次，避免递归弹框。
        private void RevertSelection(MachineData prevMachine)
        {
            MachineDataGrid.Dispatcher.BeginInvoke(new Action(() =>
            {
                handlingMachineSwitch = true;
                MachineDataGrid.SelectedItem = prevMachine;
                GuideBarDataGrid.ItemsSource = prevMachine.GuideBars;
                handlingMachineSwitch = false;
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        // GuideBars 是 SqlSugar 导航属性且标注“禁止手动赋值”：只原地 Clear+Add 改内容，不替换列表引用
        private void ReloadGuideBars(MachineData machine)
        {
            if (machine?.GuideBars == null) return;
            var fresh = _db.Queryable<GuideBarsInfo>().Where(g => g.MachineId == machine.Id).ToList();
            machine.GuideBars.Clear();
            foreach (var f in fresh) machine.GuideBars.Add(f);
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // 存在未落库的修改时必须询问：旧逻辑点"是"并不保存（SaveData 被注释）直接退出，静默丢数据。
            // 三态语义与保存按钮一致：是=保存并退出 / 否=不保存退出 / 取消=不退出。
            // Escape 关窗同样走本处理器（Window_Close 调 this.Close()），因此 Esc 也被该确认覆盖。
            if (editMachineIds.Count > 0 || editGuideBarIds.Count > 0)
            {
                var result = MessageDialog.Show(this, (String)Application.Current.FindResource("IsExit"),
                (String)Application.Current.FindResource("ConfirmSave"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (result == MessageBoxResult.Cancel)
                {
                    e.Cancel = true;
                    return;
                }
                if (result == MessageBoxResult.Yes && !SaveAllToDb())
                {
                    // 落库失败（含乐观锁冲突/IO 异常）时不退出，避免修改被静默丢弃
                    e.Cancel = true;
                    return;
                }
            }
            // 关窗时按已落库标志刷新主窗：梳栉改动走完整链（更新模型+重建路径+穿经页），
            // 仅机型改动走轻量链（CreateConnectComb+CreateBasicComb）；两者都未存则跳过。
            if (guideBarRowSaved)
            {
                guideBarRowSaved = false;
                machineRowSaved = false;   // 梳栉刷新链已包含穿经页重建，不需再跑机型轻量链
                if (MachineDataGrid.SelectedItem is MachineData sm)
                {
                    RefreshMainWindowAfterGuideBarSave(sm.GuideBars);
                }
            }
            else
            {
                RefreshCombViewsIfMachineSaved();
            }
            mainWin.machineParameterWindow = null;
        }

        /// <summary>
        /// 机型行存过才刷主窗，刷完即清标志：同一会话多个保存出口（保存按钮/退出编辑/关窗）只重画一次；
        /// Save_G 尾部已自行刷过，那里顺手清标志避免关窗再重复一次。
        /// </summary>
        private void RefreshCombViewsIfMachineSaved()
        {
            if (!machineRowSaved) return;
            machineRowSaved = false;
            // 机型行改的不是工程在用机型时不重画：RefreshCombViewsAfterMachineParamSave 内部会 CreateConnectComb
            // 整画布重建，把用户手改的 xCombTrack 按模板初始化——改了台不相干的机型不该付这个代价。
            if (!ShouldRefreshMainWindow(MachineDataGrid.SelectedItem as MachineData, "机型行")) return;
            mainWin.RefreshCombViewsAfterMachineParamSave();
        }
        private void Save_M_Click(object sender, RoutedEventArgs e)
        {
            // 先提交正在编辑的单元格，让脏集合反映真实改动（点按钮已使单元格失焦，此处兜底行级事务）
            if (!MachineDataGrid.IsReadOnly)
            {
                MachineDataGrid.CommitEdit(DataGridEditingUnit.Row, true);
            }

            // 无任何改动：静默退出编辑态即可——不落库、不弹"是否保存"确认框（避免没改也走保存流程）
            if (editMachineIds.Count == 0)
            {
                MachineDataGrid.IsReadOnly = true;
                Edit_M.IsChecked = false;
                return;
            }

            // 当前是编辑状态，用户点击保存按钮
            MessageBoxResult result = MessageDialog.Show(this, (String)Application.Current.FindResource("SaveChangesPrompt"),
            (String)Application.Current.FindResource("ConfirmSave"), MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;

            // 退出编辑态（Commit 走绑定写回行对象）
            MachineDataGrid.IsReadOnly = true;
            Edit_M.IsChecked = false;

            if (!SaveMachinesToDb())
            {
                // SaveMachinesToDb 内部已弹出具体失败原因，此处恢复编辑态让用户有机会修正后再存
                Edit_M.IsChecked = true;
                MachineDataGrid.IsReadOnly = false;
                return;
            }
            // 保存成功即刷主窗（CommitEdit 已把单元格写回 machine 实例，此时重画读到的就是新值），
            // 不再只挂在关窗一条出口——退出编辑态等路径同样能即时看到刷新。
            RefreshCombViewsIfMachineSaved();
        }
        private void AddMachine_Click(object sender, RoutedEventArgs e)
        {
            //新建机型自带的第一把地梳。原先这里只给了 Id 与 CombBasicPath，其余字段全落在 C# 的类型默认值上，
            //于是右侧梳栉信息表出现「梳栉名空白、使用/显示/梳栉类型/右起/开口线圈/行程全 0」的一行（2026-11-03 实测截图）。
            //现与右侧「+」新增梳栉共用 ApplyGuideBarDefaults，避免同一份配置两处各写一遍再漂移。
            //新建机型 NeedleBedNum 恒为 0（见下方初始化器），链块因此走 8 元素口径，与原值一致，未改变既有行为。
            var firstGroundBar = new GuideBarsInfo
            {
                Id = SnowFlakeSingle.Instance.NextId()
            };
            ApplyGuideBarDefaults(firstGroundBar, 0);
            firstGroundBar.GuideBarName = "GB1";   //第一把按惯例带序号；「+」新增仍沿用既有的 "GB"，不改它的行为
            var newMachine = new MachineData()
            {
                MachineName = "Null",
                Usage = 1,
                Config = 0,
                NeedleBedNum = 0,
                GuideBarNum = 0,
                JacBarNum = 0,
                GndBarNum = 0,
                PtnBarNum = 0,
                FBarNum = 0,
                EL = 0,
                GuideBars = new List<GuideBarsInfo> { firstGroundBar }
            };
            newMachine.InitEntityWithId();
            //机型的雪花 Id 到上一步才生成，所以自带梳栉的 MachineId 只能在此回填（InitEntityWithId 只设 Id，不碰子集合外键）。
            //原新建机型路径压根没设过 MachineId，而本文件 AddGuideBar_Click 与 MainWindow 按文件建机都有显式回填，
            //落库后该梳的 MachineId 为 0，重开机型时按外键关联就捞不到它——与本次“默认 GB1 配置”一并补齐。
            firstGroundBar.MachineId = newMachine.Id;
            // 先落库再入列：插入失败（返回值 false）时必须明示，
            // 否则界面加了、库里没有，保存/重开后数据对不上且无任何提示
            if (!AddMachineData(newMachine))
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("MachineAddFail"));
                return;
            }
            machines.Add(newMachine);
            MachineDataGrid.ItemsSource = null;
            MachineDataGrid.ItemsSource = machines;
            MachineDataGrid.SelectedItem = newMachine;
            MachineDataGrid.ScrollIntoView(newMachine);
            MachineDataGrid.IsReadOnly = false;
            Edit_M.IsChecked = true;
        }

        /// <summary>
        /// 机型脏数据落库：以"受影响行数 ≥ 提交条数"为成功判据；无脏数据视为成功。
        /// 失败（乐观锁冲突/IO 异常/0 行）必须弹窗明示，绝不静默清脏标记。
        /// </summary>
        private bool SaveMachinesToDb()
        {
            if (editMachineIds.Count == 0) return true;
            var editMachineList = machines.Where(a => editMachineIds.Contains(a.Id)).ToList();
            try
            {
                int res = UpdateMachineData(editMachineList);
                if (res >= editMachineList.Count)
                {
                    editMachineIds.Clear();
                    //修改后的机台信息直接更新赋值给mainWin全局变量
                    mainWin.machines = new List<MachineData>(machines);
                    // mainWin.machine 与列表里是同一实例（构造期按名选中、GetMachine 取自同一快照），
                    // 行编辑经绑定已写回该实例；此处只需记下“机型行存过”，关窗时据此刷主窗。
                    machineRowSaved = true;
                    return true;
                }
                MessageDialog.Show(this, (string)Application.Current.FindResource("MachineSaveFail") + Environment.NewLine
                    + string.Format((string)Application.Current.FindResource("MachineSaveFailDetail"), editMachineList.Count, res));
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "[MachineParameter] 机型保存失败");
                MessageDialog.Show(this, (string)Application.Current.FindResource("MachineSaveFail") + Environment.NewLine + ex.Message);
            }
            return false;
        }

        /// <summary>
        /// 梳栉脏数据落库，判据与提示口径同 SaveMachinesToDb。
        /// </summary>
        private bool SaveGuideBarsToDb(MachineData selectedMachine)
        {
            if (editGuideBarIds.Count == 0) return true;
            // 权威数据就是选中行的内存列表（编辑模板绑定已实时写回），不走 ItemsSource 转型
            var sourceList = selectedMachine?.GuideBars ?? new List<GuideBarsInfo>();
            var editGuideBarList = sourceList.Where(a => editGuideBarIds.Contains(a.Id)).ToList();
            if (editGuideBarList.Count == 0)
            {
                // 有脏标记但行已不在当前机型（如编辑后切换/删除）——清空标记避免关窗反复询问
                editGuideBarIds.Clear();
                return true;
            }
            try
            {
                int res = UpdateGuideBarsInfo(editGuideBarList);
                if (res >= editGuideBarList.Count)
                {
                    // 「使用/显示」开关直接影响主窗垫纱画布上该梳层的有无，三种组合三种处理（区别在这把梳还参不参与本工程）：
                    // · Usage=0：整根不参与 → 层与节点行都撤掉；本通路不像 Save_G 尾部那样整画布重建
                    //   （RefreshMainWindowAfterGuideBarSave 只 CreatGrids，不碰 combCanvas），不主动删旧路径会一直留在屏上；
                    // · Usage=1、Show=0：只把这把梳在 combCanvas 上的彩色圆点显示开关 layerIsSHow 置 false，
                    //   下方穿经点不画且不可选中（取色处见 CombLayerRenderVisual.GetLayerBrush 的 nodeDots）；
                    //   上方垫纱线、垫纱效应与二维/三维仿真不受影响——那些侧的空穿只由 PathGeo==null 表达（用户 2026-12-17 定）；
                    //   层数据与节点行的穿经色号一概不碰，落盘结果不受显示开关影响（理由见 BlankCombRowForBar）；
                    // · Usage=1、Show=1：锁的反向——把 layerIsSHow 置回 true 让穿经点重新现形；层已存在就不新建，
                    //   画不出的按层里留存的 xCombTrack 原地取回，下方行随之恢复可点（可点判据实时读 Show，见 IsCombRowSelectable）；
                    //   只有层缺失（Usage 刚从 0 改回 1）才新建。
                    // 增删都收口在 MainWindow 里：那里同时维护 basicCombSelects、色号与 seleCombLayer 的下标对齐。
                    // 放在成功判定之后——落库失败时调用方会恢复编辑态且不刷新主窗（见 Save_G_Click），
                    // 此刻动画布等于把没进库的值烘进视图。
                    // 但只在本窗选中的就是主窗在用的机型时才动：梳名在各机型间是复用的（几乎每台都有 GB1），
                    // 按名增删会把别的机型的开关效果误加到当前工程的层上（判据见 IsEditingCurrentProjectMachine）。
                    if (IsEditingCurrentProjectMachine(selectedMachine))
                    {
                        // 关键时序修正（用户 2026-12-21 实测「使用 0→1 后梳不显示」）：
                        // 下面整批派发里的 EnsureCombLayerForBar/RemoveCombLayersForBar 会经 RestampCombLayerColors
                        // →SyncCombUsageVisibility→IsCombUnusedByName 反查 mainWin.machine.GuideBars 的 Usage 来定显隐，
                        // 而把新 Usage 挂回 mainWin.machine 的 UpdateGuideBarsData 原本在 RefreshMainWindowAfterGuideBarSave
                        // 里、跑在本派发之后。两窗通常不是同一实例（GetMachine 每次重查库重建快照），于是派发时主窗那份仍是旧值：
                        // 0→1 的梳刚被 layerIsSHow=true 现形，就被拿着旧 Usage=0 的同步压回隐藏（连导纱针黑点一并跳过），
                        // 事后 UpdateGuideBarsData 只换列表、不再回头翻开关，整把梳就永远回不来。
                        // 这里在派发前先把已落库的列表挂回主窗机型，让同步读到刚改的 Usage（同实例时是等价赋值，无害）。
                        // 落库成功判定已在上方（res>=count），失败分支不会走到这里，不会把未进库的值烘进视图。
                        mainWin.machine.GuideBars = sourceList;
                        // 取证「保存后彩色点颜色变了」：点色 = combCanvas[行的 Color].combColor，
                        // 下面整批派发前后各扫一次两个因子，哪一步动了看一眼就知道（主窗 LogCombLayerColors）。
                        mainWin.LogCombLayerColors("梳栉保存前");
                        foreach (var guidebar in editGuideBarList)
                        {
                            // 梳序取本窗的完整列表（含 Usage=0 的行），不能由主窗反查——理由见 EnsureCombLayerForBar 注释；
                            // 上一轮就是错在这里拿到 -1 默默返回，所以把梳序与两个开关一起记下来。
                            int barIndex = sourceList.IndexOf(guidebar);
                            string action;
                            if (guidebar.Usage == 0)
                            {
                                mainWin.RemoveCombLayersForBar(guidebar.GuideBarName);
                                action = "撤层撤行";
                            }
                            else if (guidebar.Show == 0)
                            {
                                mainWin.BlankCombRowForBar(sourceList, barIndex);
                                action = "隐穿经点（layerIsSHow=false，禁选；垫纱线/效应/仿真不受影响，数据不动）";
                            }
                            else
                            {
                                mainWin.EnsureCombLayerForBar(sourceList, barIndex);
                                action = "显穿经点+取回（layerIsSHow=true，缺层才新建）";
                            }
                            Probe.Info("[MachineParameter] 梳栉 {0}（梳序 {1}）使用={2} 显示={3} → {4}",
                                guidebar.GuideBarName, barIndex, guidebar.Usage, guidebar.Show, action);
                        }
                        // 来回切「使用」状态时，1→0 真删行、0→1 按层下标增量插回，会把穿经页行序切得与梳栉信息不一致。
                        // 派发完整表按机型梳序原地重排一次（幂等、自愈已有错位），保证行序恒等于梳栉信息序（用户 2026-12-21 报）。
                        mainWin.NormalizeCombOrderByGuideBars();
                        // 开关派发完再按画布实际状态重算一遍穿经信息表：使用 1→0 把层连同穿经一起撤掉，
                        // 0→1 重建出的层走的是机型默认铺法（地梳整根满穿），表那一行若还留着上一状态的式子，
                        // 就会出现「点阵满排、表却写 5*+3307A」的自相矛盾（用户 2026-12-18 报）。
                        mainWin.RefreshThreadingInfoRows();
                        mainWin.LogCombLayerColors("梳栉保存后");
                    }
                    editGuideBarIds.Clear();
                    guideBarRowSaved = true;
                    if (mainWin.machine != null)
                    {
                        if (mainWin.Simulation_2DButton.IsChecked == true)
                            mainWin.UpdateDraw2D();//保存成功后在刷新，其他地方直接不需要刷新
                    }
                    #region 重绘垫纱效应
                    if (mainWin.currentJacStyleIndex != -1)
                    {
                        mainWin.JacCombCanvasAll[mainWin.seleJacIndex][mainWin.currentJacStyleIndex] = null;//RT值改变后垫纱效应及2D仿真也会改变
                        mainWin.CreateConnectJacCombNew();
                    }
                    else
                    {
                        mainWin.ExtendedCreateConnectJacCombNew();
                    }
                    #endregion
                    return true;
                }
                MessageDialog.Show(this, (string)Application.Current.FindResource("GuideBarSaveFail") + Environment.NewLine
                    + string.Format((string)Application.Current.FindResource("GuideBarSaveFailDetail"), editGuideBarList.Count, res));
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "[MachineParameter] 梳栉保存失败");
                MessageDialog.Show(this, (string)Application.Current.FindResource("GuideBarSaveFail") + Environment.NewLine + ex.Message);
            }
            return false;
        }

        /// <summary>
        /// 本窗正在编辑的是不是主窗工程在用的机型。不是就一律不碰主窗画布：
        /// 梳名（GB1…）在不同机型之间大量重复，而 RemoveCombLayersForBar/EnsureCombLayerForBar 是按梳名匹配的，
        /// 给非工程机型改一个 GB1 就能把当前工程的 GB1 层拆掉或补上——与用户改的东西无关。
        /// 判据取 Id（雪花主键，重查库仍是同一行）；两边都还没有 Id 时退而比机型名。
        /// 不能用 ReferenceEquals 单独定成败：GetMachine 每次重查库重建 machines 快照（L12436），
        /// 主窗那份与本窗列表通常不是同一实例（但仍保留上一句 ReferenceEquals 作为同实例的快路）。
        /// </summary>
        private bool IsEditingCurrentProjectMachine(MachineData selectedMachine)
        {
            var projectMachine = mainWin?.machine;
            if (selectedMachine == null || projectMachine == null) return false;   // 未开工程：画布本就不该动
            if (ReferenceEquals(projectMachine, selectedMachine)) return true;
            if (projectMachine.Id != 0 || selectedMachine.Id != 0)
                return projectMachine.Id == selectedMachine.Id;
            return string.Equals(projectMachine.MachineName, selectedMachine.MachineName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 梳栉/机型落库后要不要整链刷主窗（GuideBars 回写 + combPaths 重建 + 整画布重画）。
        /// 只拦增量增删层不够：RefreshMainWindowAfterGuideBarSave 会把本窗机型的 GuideBars 整个挂到
        /// mainWin.machine 上（UpdateGuideBarsData），紧接着的 CreateConnectComb/CreateBasicComb 又按那份列表
        /// 重建 combCanvas——等于改了台别的机型，却把当前工程的层、穿经节点、送经量全换成那台机型的配置。
        /// 不刷时留条 Information：落库已经成功，界面却没动，不留痕迹排查时会误判成没保存。
        /// </summary>
        private bool ShouldRefreshMainWindow(MachineData selectedMachine, string sourceTag)
        {
            if (IsEditingCurrentProjectMachine(selectedMachine)) return true;
            Probe.Info("[MachineParameter] {0}：编辑的非当前工程机型（{1}），已落库但跳过主窗刷新与画布重建",
                sourceTag, selectedMachine?.MachineName);
            return false;
        }

        /// <summary>
        /// 关窗/退出编辑时的整体落库；调用方只在返回 true 后才清脏标记、退出编辑态。
        /// </summary>
        private bool SaveAllToDb()
        {
            bool ok = SaveMachinesToDb();
            ok = SaveGuideBarsToDb(MachineDataGrid.SelectedItem as MachineData) && ok;
            return ok;
        }

        /// <summary>
        /// 梳栉保存成功后对主窗口的轻量刷新（原 Save_G 尾部逻辑原样搬移，不改行为）。
        /// 注意：未开工程时 mainWin.machineName 为空，整段跳过——与旧行为一致。
        /// </summary>
        private void RefreshMainWindowAfterGuideBarSave(List<GuideBarsInfo> newGuideBarList)
        {
            if (string.IsNullOrEmpty(mainWin.machineName)) return;
            if (mainWin.machine == null) return;   // 未开工程态：machineName 有值但 machine 为 null 时防 NRE
            UpdateGuideBarsData(newGuideBarList);
            // GetBasicCombPath 只 return 不写 combPaths 字段；基本组织页读的正是 mainWin.combPaths，
            // 旧代码丢弃返回值致改完导纱针后 combPaths 仍为旧值（改贾卡名后重开基本组织仍报错）。补回写，判空防内部异常返回 null 反而清空。
            var rebuiltCombPaths = mainWin.GetBasicCombPath();
            if (rebuiltCombPaths != null) mainWin.combPaths = rebuiltCombPaths;

            // 机型"使用"已更新到 mainWin.machine.GuideBars。穿经信息不再回写 MainWindow.DrawingInTable，
            // "使用=0 → 显示 0"只在 DrawingInPage 视图层做；此处仅同步已缓存的送经量文本。
            mainWin.SyncWarpRunInfoByUsage();
            // 网格的 0 起点方向看第一根梳栉的「右起」，而这条保存通路不重建画布（不走 UpdateCanvas），
            // 不在这里跟一次的话，改完"右起"保存后粗线要等到下一次画布操作才换边。
            mainWin.CreatGrids();
        }

        /// <summary>
        /// 添加机型
        /// </summary>
        /// <param name="machine"></param>
        /// <returns></returns>
        private bool AddMachineData(MachineData machine)
        {
            return _db.InsertNav(machine).Include(a => a.GuideBars).ExecuteCommand();
        }

        /// <summary>
        /// 当前登录者是不是超级管理员——唯一被允许删出厂模板机型的角色（用户 2026-11-12 裁决，其它登录用户不支持）。
        /// 判据沿用全库既有口径（UserManagementWindow 三处、MainWindow 两处、ParameterSettingsWindow 一处都是比这个串）：
        /// UserPermissions 是用户表字段值、不是界面文案，且“超级管理员”在用户管理页的下拉里根本没有一项
        ///（只有访客/操作者/管理员），只能由出厂种子写入（见 ConfigDataBaseWindow 的 SuperAdmin），故该串稳定。
        /// 未登录时 LoggingUser 是空对象、权限为 null，比较结果为 false，不会误放开。
        /// </summary>
        private bool CurrentUserIsSuperAdmin => mainWin?.LoggingUser?.UserPermissions == "超级管理员";

        /// <summary>
        /// 删除机型
        /// </summary>
        /// <param name="machine"></param>
        /// <returns></returns>
        private bool DelMachineData(MachineData machine)
        {
            //兜底闸：模板机型不得落到库里那条 delete 语句上。UI 层(DeleteMachine_Click)已先拦并弹 TemplatePrompt，
            //这里再拦是为了以后新增别的删除入口时绕不过去；真走到这一步说明被绕过，返回 false 让调用方按“删除失败”处理。
            //例外条件必须跟 UI 层同步：只放 UI 不放这里，超管点删除会被本处挡成“删除失败”（错文案）而不是真的删不掉。
            if (machine == null) return false;
            if (machine.IsTemplate && !CurrentUserIsSuperAdmin) return false;
            return _db.DeleteNav(machine).Include(a => a.GuideBars).ExecuteCommand();
        }

        /// <summary>
        /// 更新机型信息
        /// </summary>
        /// <param name="machine"></param>
        /// <returns></returns>
        private int UpdateMachineData(List<MachineData> list)
        {
            return _db.Updateable(list).ExecuteCommand();
        }


        /// <summary>
        /// 添加梳栉信息
        /// </summary>
        /// <param name="machine"></param>
        /// <returns></returns>
        private int AddGuideBarsInfo(GuideBarsInfo guideBar)
        {
            return _db.Insertable(guideBar).ExecuteCommand();
        }

        /// <summary>
        /// 删除梳栉信息
        /// </summary>
        /// <param name="machine"></param>
        /// <returns></returns>
        private int DelGuideBarsInfo(GuideBarsInfo guideBar)
        {
            return _db.Deleteable(guideBar).ExecuteCommand();
        }

        /// <summary>
        /// 修改梳栉信息
        /// </summary>
        /// <param name="machine"></param>
        /// <returns></returns>
        private int UpdateGuideBarsInfo(List<GuideBarsInfo> list)
        {
            return _db.Updateable(list).ExecuteCommand();
        }

        /// <summary>
        /// 查找所有梳栉信息
        /// </summary>
        /// <param name="machine"></param>
        /// <returns></returns>
        private List<GuideBarsInfo> SearchGuideBarsInfo()
        {
            return _db.Queryable<GuideBarsInfo>().ToList();
        }

        private void DeleteMachine_Click(object sender, RoutedEventArgs e)
        {
            if (MachineDataGrid.SelectedItem is MachineData selectedMachine)
            {
                //出厂模板机型默认不可删除（打开工艺无机型信息时就是按这几台的名字去库里取机型，删了就拿到空机型）；
                //仅超级管理员登录后放行（用户 2026-11-12 裁决），其它账号一律弹 TemplatePrompt。
                //名单真源在 MachineData.IsTemplate / Global_TemplateMachine，不在本处内联六个机名字面量；
                //判据用实体属性而不是 MachineName 字符串，改名与删除同一条线才能共用。
                //超管放行后仍走下方通用确认框（DeleteModelConfirm），不另加文案。
                if (selectedMachine.IsTemplate && !CurrentUserIsSuperAdmin)
                {
                    MessageDialog.Show(this, (string)Application.Current.FindResource("TemplatePrompt"));
                    return;
                }

                MessageBoxResult result = MessageDialog.Show(this, (String)Application.Current.FindResource("DeleteModelConfirm"),
                (String)Application.Current.FindResource("Prompt"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    // 先落库再移除：库删失败时不能把行从界面移除（否则重启后"幽灵机型"复活）
                    if (!DelMachineData(selectedMachine))
                    {
                        MessageDialog.Show(this, (string)Application.Current.FindResource("MachineDeleteFail"));
                        return;
                    }
                    // 记住被删行索引：删除后切到相邻机型（优先下一台，删的是末行则退回上一台）
                    int removedIdx = machines.IndexOf(selectedMachine);

                    // 该机型已级联删库，其梳栉的脏 Id 一并清除，避免残留死 Id 引发后续误弹框/误标脏
                    if (selectedMachine.GuideBars != null)
                    {
                        var deadIds = selectedMachine.GuideBars.Select(g => g.Id).ToList();
                        editGuideBarIds.RemoveAll(id => deadIds.Contains(id));
                    }

                    // 下面程序化重设 ItemsSource/选中会触发 SelectionChanged，用标志屏蔽一次，避免误弹“切换保存”框
                    handlingMachineSwitch = true;
                    try
                    {
                        machines.Remove(selectedMachine);
                        if (editMachineIds.Contains(selectedMachine.Id)) editMachineIds.Remove(selectedMachine.Id);
                        MachineDataGrid.ItemsSource = null;
                        MachineDataGrid.ItemsSource = machines;
                        int nextIdx = removedIdx < machines.Count ? removedIdx : machines.Count - 1;
                        if (nextIdx >= 0)
                        {
                            var nextMachine = machines[nextIdx];
                            MachineDataGrid.SelectedItem = nextMachine;
                            GuideBarDataGrid.ItemsSource = nextMachine.GuideBars;
                        }
                        else
                        {
                            GuideBarDataGrid.ItemsSource = null;
                        }
                    }
                    finally
                    {
                        handlingMachineSwitch = false;
                    }
                }
            }
            else
            {
                MessageDialog.Show(this, (String)Application.Current.FindResource("SelectModelToDelete"));
            }
        }
        private void AddGuideBar_Click(object sender, RoutedEventArgs e)
        {
            if (MachineDataGrid.SelectedItem is MachineData selectedMachine)
            {
                if (selectedMachine.GuideBars.Count + 1 > selectedMachine.GuideBarNum)
                {
                    MessageBoxResult result = MessageDialog.Show(this, (String)Application.Current.FindResource("ExceedModelLimitConfirm"),
                    (String)Application.Current.FindResource("Prompt"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (result != MessageBoxResult.Yes) return;
                }
                var newGuideBar = new GuideBarsInfo();
                newGuideBar.InitEntityWithId();
                newGuideBar.MachineId = selectedMachine.Id;
                //默认配置改调共用方法（与新建机型自带的第一把同源）；梳栉名仍给 "GB"，保持本按钮原有行为不变。
                ApplyGuideBarDefaults(newGuideBar, selectedMachine.NeedleBedNum);
                newGuideBar.GuideBarName = "GB";

                // 先落库再入列：插入返回 0 行时必须明示，不能吞掉失败继续改 UI
                if (AddGuideBarsInfo(newGuideBar) <= 0)
                {
                    MessageDialog.Show(this, (string)Application.Current.FindResource("GuideBarAddFail"));
                    return;
                }
                selectedMachine.GuideBars.Add(newGuideBar);

                RefreshGuideBars();
                Edit_G.IsChecked = true;
                GuideBarDataGrid.IsReadOnly = false;
            }
        }
        /// <summary>
        /// 地梳（GB）默认配置的单一来源：新建机型自带的第一把与右侧「+」新增的梳栉共用，避免同一份值多处各写一遍而漂移。
        /// 不含 Id / MachineId / GuideBarName：这三项关系到“哪台机、第几把”，由调用方各自决定。
        /// 链块按针床数分流：单针床 4 元素、其余 8 元素——GetBasicCombPath 消费 CombBasicPath 时下标用到 [0..7]（双针床）
        /// 与 [4]/[5]（单针床），长度不够会当场越界，故此处不可随意给短数组。
        /// </summary>
        /// <param name="guideBar">待填默认值的梳栉记录。</param>
        /// <param name="needleBedNum">所属机型的针床数（Global_BTYPE：1=单针床，2=双针床）。</param>
        private void ApplyGuideBarDefaults(GuideBarsInfo guideBar, int needleBedNum)
        {
            guideBar.Usage = 1;
            guideBar.Show = 1;
            guideBar.GuideBarType = Global_MCBTYPE.COMB_GROUND;   //梳栉类型备注 1-地梳
            guideBar.FromRight = 1;
            guideBar.Status = "A";
            guideBar.IsOpen = 1;
            guideBar.LSL = 0;
            guideBar.MaxSL = 0;
            guideBar.MinSL = 0;
            guideBar.AccEL = 0;
            guideBar.Max_AccEL = 0;
            guideBar.Min_AccEL = 0;
            guideBar.Distance = 2;
            guideBar.MinIteration = 0;
            guideBar.CBD = 0;
            guideBar.ANB = "前";
            guideBar.RT = 0;
            guideBar.MaxFNPitch = 0;
            guideBar.MinFNPitch = 0;
            guideBar.CombBasicPath = needleBedNum == Global_BTYPE.BTYPE_SNB
                ? new[] { 1, 0, 1, 2 }
                : new[] { 1, 0, 1, 1, 1, 2, 1, 1 };
        }

        private void Save_G_Click(object sender, RoutedEventArgs e)
        {
            if (!(MachineDataGrid.SelectedItem is MachineData selectedMachine)) return;
        
            // 先提交正在编辑的单元格，让脏集合反映真实改动（点按钮已使单元格失焦，此处兜底行级事务）
            if (!GuideBarDataGrid.IsReadOnly)
            {
                GuideBarDataGrid.CommitEdit(DataGridEditingUnit.Row, true);
            }
        
            // 无任何改动：静默退出编辑态即可——不落库、不弹"是否保存"、不弹"保存成功"、不刷新主窗
            if (editGuideBarIds.Count == 0)
            {
                GuideBarDataGrid.IsReadOnly = true;
                Edit_G.IsChecked = false;
                return;
            }
        
            // 当前是编辑状态，用户点击保存按钮
            MessageBoxResult result = MessageDialog.Show(this, (String)Application.Current.FindResource("SaveChangesPrompt"),
            (String)Application.Current.FindResource("ConfirmSave"), MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
        
            // 退出编辑态（Commit 走绑定写回行对象）
            GuideBarDataGrid.IsReadOnly = true;
            Edit_G.IsChecked = false;
        
            if (!SaveGuideBarsToDb(selectedMachine))
            {
                // 落库失败：恢复编辑态，不刷新主窗（避免把未落库的值烘进效应层/仿真）
                Edit_G.IsChecked = true;
                GuideBarDataGrid.IsReadOnly = false;
                return;
            }
        
            MessageDialog.Show(this, (string)Application.Current.FindResource("SaveSuccess"));
            if (!ShouldRefreshMainWindow(selectedMachine, "保存梳栉"))
            {
                // 数据已落库，只是不该拿它刷当前工程的画布；标志照旧清，免得关窗时再补一次同样的跳过。
                machineRowSaved = false;
                guideBarRowSaved = false;
                return;
            }
            RefreshMainWindowAfterGuideBarSave(selectedMachine.GuideBars);
            if (mainWin.machine == null)
            {
                return;
            }
            //mainWin.CreateConnectComb();//少梳combCanvas已有数据这边重新调用的画就会把原有改动的初始化
            //mainWin.CreateBasicComb();//少梳节点已有数据这边这边重新调用的画就会把原有改动的初始化--------------------------已放入SaveGuideBarsToDb 保存成功时做更新
            machineRowSaved = false;   // 本路径尾部已全量刷过主窗，关窗时不再重复重画
            guideBarRowSaved = false;
        }

        private void UpdateGuideBarsData(List<GuideBarsInfo> newGuideBarList)
        {
            //mainWin.machine = mainWin.GetMachine(mainWin.machineName);//------直接重新获取机台信息就行不需重新初始化,会影响到一些已更改配置好的数据
            //mainWin.eachJacRT_list.Clear();
            //mainWin.HTinverse_list.Clear();

            //for (int i = 0; i < mainWin.machine.GuideBars.Count; i++)
            //{
            //    if (mainWin.machine.GuideBars[i].GuideBarName.ToUpper().StartsWith("JB"))
            //    {
            //        mainWin.eachJacRT_list.Add(mainWin.machine.GuideBars[i].RT);
            //        mainWin.HTinverse_list.Add(mainWin.machine.GuideBars[i].FromRight == 0 ? true : false);     //左起的贾卡H/T offcode值取反
            //    }
            //}
            mainWin.machine.GuideBars = newGuideBarList;
        }

        private void DeleteGuide_Click(Object sender, RoutedEventArgs e)
        {
            if (MachineDataGrid.SelectedItem is MachineData selectedMachine && GuideBarDataGrid.SelectedItem is GuideBarsInfo selectedGuide)
            {
                //模板机型的梳栉同样不可删：导纱针配置定的是贾卡槽数与链块口径（见 GetBasicCombPath 按针床数分支），
                //模板少一根就等价于模板废掉，后果与删机型/改机型名相同，三条破坏路径必须同闸。
                //文案复用既有的 TemplatePrompt（“当前选中为默认模板，不可删除!”），中英双语已对齐，不新加资源键。
                if (selectedMachine.IsTemplate)
                {
                    MessageDialog.Show(this, (string)Application.Current.FindResource("TemplatePrompt"));
                    return;
                }

                MessageBoxResult result = MessageDialog.Show(this, (String)Application.Current.FindResource("DeleteSelectedGuideBarConfirm"),
                (String)Application.Current.FindResource("Prompt"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    // 先落库再移除：删失败时不能把行从界面移除（否则重启后"幽灵行"复活）
                    if (DelGuideBarsInfo(selectedGuide) <= 0)
                    {
                        MessageDialog.Show(this, (string)Application.Current.FindResource("GuideBarDeleteFail"));
                        return;
                    }
                    if (editGuideBarIds.Contains(selectedGuide.Id)) editGuideBarIds.Remove(selectedGuide.Id);
                    selectedMachine.GuideBars.Remove(selectedGuide);
                }
                RefreshGuideBars();
            }
            else
            {
                MessageDialog.Show(this, (String)Application.Current.FindResource("SelectGuideBarToDelete"));
            }
        }
        private void RefreshGuideBars()
        {
            GuideBarDataGrid.ItemsSource = null;
            if (MachineDataGrid.SelectedItem is MachineData selectedMachine)
            {
                GuideBarDataGrid.ItemsSource = selectedMachine.GuideBars;
            }
        }

        // Delete 键删除“当前有键盘焦点的那块表格”的选中行，替代原删除按钮（两处理器都不碰 sender/e，KeyEventArgs 本身就是 RoutedEventArgs）。
        // 正在单元格编辑态（焦点落在输入控件）时放行给文本编辑，不删行。
        private void MachineDataGrid_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Delete) return;
            if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return;
            DeleteMachine_Click(this, e);
            e.Handled = true;
        }

        private void GuideBarDataGrid_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Delete) return;
            if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return;
            DeleteGuide_Click(this, e);
            e.Handled = true;
        }

        private void MachineDataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // 只读模式直接返回
            if (MachineDataGrid.IsReadOnly) return;

            // 获取被编辑行的Id
            var editM = MachineDataGrid.SelectedItem as MachineData;
            if (editM != null && !editMachineIds.Contains(editM.Id))
            {
                editMachineIds.Add(editM.Id);
            }
        }

        // 勾选“修改”后，单击单元格即进入编辑态，避免“选中 + 双击”两步；
        // 只读列（如 NeedleBedNum/GuideBarNum 等自动推导列）不拦截，交给 DataGrid 默认行为。
        // 翻转器列（Tag="bin:xxx"/"bau:xxx"/"rt:xxx"）直接改模型 + 刷新 CellTemplate 的 TextBlock，不进编辑态。
        // 需 Dispatcher.BeginInvoke 延后一拍：PreviewMouseLeftButtonDown 内同步 BeginEdit 会因鼠标捕获未建立而被 DataGrid 吞掉。
        //—— 机型列表自定义排序（只读态拖拽换位，顺序只存本机，见 MachineOrderStore）——
        private Point _machineDragStart;
        private MachineData _machineDragItem;
        private DataGridRow _machineDropRow;

        private void MachineDataGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            //只记“按下的那一行”做拖拽候选：真正的拖拽要等 PreviewMouseMove 里超过系统拖拽阈值才启动，
            //所以普通点选、双击、进编辑都不受影响；编辑态的单击语义仍完全交给下面的 HandleSingleClick。
            if (MachineDataGrid.IsReadOnly && e.LeftButton == MouseButtonState.Pressed)
            {
                _machineDragStart = e.GetPosition(MachineDataGrid);
                _machineDragItem = FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject)?.Item as MachineData;
            }
            HandleSingleClick(MachineDataGrid, e, editMachineIds);
        }

        private void MachineDataGrid_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_machineDragItem == null) return;
            //只读态才允许排序：编辑态单击有 BeginEdit/翻转器语义，拖拽会和它抢事件
            if (!MachineDataGrid.IsReadOnly || e.LeftButton != MouseButtonState.Pressed)
            {
                _machineDragItem = null;
                return;
            }
            Point pos = e.GetPosition(MachineDataGrid);
            if (Math.Abs(pos.Y - _machineDragStart.Y) < SystemParameters.MinimumVerticalDragDistance
                && Math.Abs(pos.X - _machineDragStart.X) < SystemParameters.MinimumHorizontalDragDistance) return;

            //列头排序是视图级临时态：一旦点过，屏幕上的先后就不再等于集合下标，而 Drop 用的是集合下标，
            //直接拖会“拖到 A 却插到 B”。先把列排序（含列头箭头）清掉，视图顺序回到集合顺序 = 自定义顺序。
            foreach (var col in MachineDataGrid.Columns) col.SortDirection = null;
            if (MachineDataGrid.Items.SortDescriptions.Count > 0) MachineDataGrid.Items.SortDescriptions.Clear();

            var dragged = _machineDragItem;
            _machineDragItem = null;   //先清掉：DoDragDrop 会阻塞到放下为止，期间不允许再次触发
            try { DragDrop.DoDragDrop(MachineDataGrid, dragged, DragDropEffects.Move); }
            finally { ClearMachineDropHighlight(); }
        }

        private void MachineDataGrid_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            if (!e.Data.GetDataPresent(typeof(MachineData))) return;

            var source = e.Data.GetData(typeof(MachineData)) as MachineData;
            //落在行上就换到该行的位置；落在空白处视为移到末尾（与“拖到列表底部”的直觉一致）
            var target = FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject)?.Item as MachineData;
            if (target != null && ReferenceEquals(target, source))
            {
                ClearMachineDropHighlight();
                return;
            }
            e.Effects = DragDropEffects.Move;
            SetMachineDropHighlight(target);
        }

        private void MachineDataGrid_Drop(object sender, DragEventArgs e)
        {
            ClearMachineDropHighlight();
            e.Handled = true;
            var source = e.Data.GetData(typeof(MachineData)) as MachineData;
            if (source == null) return;

            var target = FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject)?.Item as MachineData;
            int from = machines.IndexOf(source);
            if (from < 0) return;
            int to = target == null ? machines.Count - 1 : machines.IndexOf(target);
            if (to < 0 || to == from) return;

            machines.Move(from, to);   //Move 只发一次集合变更通知，不重建行、不丢选中
            MachineDataGrid.SelectedItem = source;
            MachineOrderStore.SaveIds(machines.Select(m => m.Id));   //落本机文件，不写数据库
        }

        /// <summary>
        /// 拖拽经过时给目标行上底色，让落点可见；只改行容器的本地值，清除时 ClearValue 原样还给样式。
        /// </summary>
        private void SetMachineDropHighlight(MachineData item)
        {
            var row = item == null ? null : MachineDataGrid.ItemContainerGenerator.ContainerFromItem(item) as DataGridRow;
            if (ReferenceEquals(row, _machineDropRow)) return;
            ClearMachineDropHighlight();
            if (row == null) return;
            row.Background = new SolidColorBrush(Color.FromRgb(0xCC, 0xE4, 0xFF));
            _machineDropRow = row;
        }

        private void ClearMachineDropHighlight()
        {
            if (_machineDropRow == null) return;
            _machineDropRow.ClearValue(DataGridRow.BackgroundProperty);
            _machineDropRow = null;
        }

        private void GuideBarDataGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            HandleSingleClick(GuideBarDataGrid, e, editGuideBarIds);
            // 机号列单击翻转（bin:CombGauge）后，把该 JB 行的 RT 拉成机号默认值（半→2/满→1）
            if (e.Handled)
            {
                var cell = FindAncestor<DataGridCell>(e.OriginalSource as DependencyObject);
                var kind = cell?.Column != null ? ColumnToggle.GetKind(cell.Column) : null;
                if (kind == "bin:CombGauge" && cell?.DataContext is GuideBarsInfo g)
                    ApplyGaugeRtDefault(g);
            }
        }

        private static void HandleSingleClick(DataGrid dg, MouseButtonEventArgs e, List<long> dirtyIds)
        {
            if (dg.IsReadOnly) return;
            if (e.ClickCount != 1) return;
            var cell = FindAncestor<DataGridCell>(e.OriginalSource as DependencyObject);
            if (cell == null || cell.Column == null || cell.Column.IsReadOnly) return;
            if (cell.IsEditing) return;

            // 翻转器列：单击直接改模型，不进入编辑态
            var tag = ColumnToggle.GetKind(cell.Column);
            if (!string.IsNullOrEmpty(tag) && TryToggleCell(cell, tag))
            {
                RegisterDirtyId(cell.DataContext, dirtyIds);
                e.Handled = true;
                return;
            }

            RegisterDirtyId(cell.DataContext, dirtyIds);
            dg.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!cell.IsFocused) cell.Focus();
                dg.BeginEdit();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private static void RegisterDirtyId(object row, List<long> dirtyIds)
        {
            var m = row as MachineData;
            if (m != null) { if (!dirtyIds.Contains(m.Id)) dirtyIds.Add(m.Id); return; }
            var g = row as GuideBarsInfo;
            if (g != null) { if (!dirtyIds.Contains(g.Id)) dirtyIds.Add(g.Id); }
        }

        private static bool TryToggleCell(DataGridCell cell, string tag)
        {
            var parts = tag.Split(':');
            if (parts.Length != 2) return false;
            var kind = parts[0];
            var propName = parts[1];
            var row = cell.DataContext;
            if (row == null) return false;
            var pi = row.GetType().GetProperty(propName, BindingFlags.Public | BindingFlags.Instance);
            if (pi == null || !pi.CanWrite) return false;
            // 模型里 Usage/Config/EL/Show/FromRight/IsOpen/RT 均为 int，仅 Status 为 string；
            // 历史翻转器经 TextBox.Text 写入靠 WPF 默认转换器自动 string↔int，
            // 本处直接写模型必须同时兼容两种类型，否则 int 列会静默失败。
            bool isInt = pi.PropertyType == typeof(int);
            bool isStr = pi.PropertyType == typeof(string);
            if (!isInt && !isStr) return false;
            string cur = isInt
                ? ((int)pi.GetValue(row)).ToString()
                : (pi.GetValue(row) as string)?.Trim();
            string next;
            switch (kind)
            {
                case "bin":
                    next = (cur == "0") ? "1" : "0";
                    break;
                case "bau":
                    if (cur == "B") next = "A";
                    else if (cur == "A") next = "U";
                    else next = "B";
                    break;
                case "rt":
                    if (cur == "0") next = "1";
                    else if (cur == "1") next = "2";
                    else if (cur == "2") next = "-2";
                    else if (cur == "-2") next = "-1";
                    else next = "0";
                    break;
                case "anb":
                    // 作用针床：前 → 后 → 前后 轮流。存量归一与循环序复用 NeedleBedDisplayConverter（单一真源），
                    // 写回的始终是中文规范值，显示时再由转换器按语言给 F/B/FB；
                    // 库里若有不认识的历史值，Next() 会归到“前”，单击一次即收敛到合法值。
                    next = NeedleBedDisplayConverter.Next(cur);
                    break;
                default:
                    return false;
            }
            if (isInt)
            {
                if (!int.TryParse(next, out int iv)) return false;
                pi.SetValue(row, iv);
            }
            else
            {
                pi.SetValue(row, next);
            }
            // 模型未实现 INotifyPropertyChanged，手动强制 TextBlock 从绑定重取目标值
            var tb = FindVisualChild<TextBlock>(cell);
            if (tb != null)
            {
                var be = BindingOperations.GetBindingExpression(tb, TextBlock.TextProperty);
                be?.UpdateTarget();
            }
            return true;
        }

        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            int n = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(parent, i);
                if (c is T) return c as T;
                var r = FindVisualChild<T>(c);
                if (r != null) return r;
            }
            return null;
        }

        private static T FindAncestor<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null && (d is T) == false)
                d = VisualTreeHelper.GetParent(d);
            return d as T;
        }

        private void GuideBarDataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // 只读模式直接返回
            if (GuideBarDataGrid.IsReadOnly) return;

            // 获取被编辑行的ID
            var editG = GuideBarDataGrid.SelectedItem as GuideBarsInfo;
            if (editG != null && !editGuideBarIds.Contains(editG.Id))
            {
                editGuideBarIds.Add(editG.Id);
            }
        }

        /// <summary>
        /// 梳栉信息区滚轮联动底部水平滚动条。
        /// 策略：垂直方向能滚时保持 WPF 默认（不干扰行浏览），
        /// 垂直到底/顶或没有垂直溢出（如当前机型梳栉数少，一屏能显示完）时，
        /// 把滚轮 Delta 转成内部 ScrollViewer 的水平偏移，让下方水平滚动条跟着动。
        /// 每格 48 像素 ≈ 系统水平滚轮步长，与手动拖动滚动条视觉一致。
        /// </summary>
        private void GuideBarDataGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var dg = sender as DataGrid;
            if (dg == null) return;
            var scroll = FindVisualChild<ScrollViewer>(dg);
            if (scroll == null) return;

            // 垂直能滚且未到达端点：交给默认逻辑走垂直
            bool canScrollVertical = scroll.ScrollableHeight > 0;
            bool atTop = scroll.VerticalOffset <= 0 && e.Delta > 0;
            bool atBottom = scroll.VerticalOffset >= scroll.ScrollableHeight && e.Delta < 0;
            if (canScrollVertical && !atTop && !atBottom) return;

            // 水平也没溢出时无事可做，保持默认（避免吞事件）
            if (scroll.ScrollableWidth <= 0) return;

            const double step = 48.0;
            double target = scroll.HorizontalOffset + (e.Delta < 0 ? step : -step);
            // ScrollToHorizontalOffset 内部会夹到 [0, ScrollableWidth]，无需再手动 clamp
            scroll.ScrollToHorizontalOffset(target);
            e.Handled = true;
        }

        private void Edit_M_Click(object sender, RoutedEventArgs e)
        {
            var sd = sender as CheckBox;
            if (sd == null) return;
            if (sd.IsChecked == true)
            {
                MachineDataGrid.IsReadOnly = false;
                return;
            }
            // 取消勾选=退出编辑态：存在未落库修改时必须先结算，否则编辑中的值留在内存、
            // 库里还是旧值，后续保存/关窗都对不上且无任何提示（静默丢数据）
            if (editMachineIds.Count > 0)
            {
                if (!SaveAllToDb())
                {
                    // 落库失败：保持在编辑态，用户可修正后再存；若坚持退出可用"否"明示丢弃
                    var r = MessageDialog.Show(this, (string)Application.Current.FindResource("ConfirmDiscardEdits"),
                        (String)Application.Current.FindResource("ConfirmSave"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (r != MessageBoxResult.Yes)
                    {
                        sd.IsChecked = true;
                        return;
                    }
                }
            }
            MachineDataGrid.CommitEdit(DataGridEditingUnit.Row, true);
            MachineDataGrid.IsReadOnly = true;
            // 退出编辑态前已把机型行落库（上面 SaveAllToDb 成功路径置了 machineRowSaved），顺手刷主窗；
            // 未落库（无脏数据或明示丢弃）时标志为 false，不会误把未存值烘进显示层。
            RefreshCombViewsIfMachineSaved();
        }

        private void Edit_G_Click(object sender, RoutedEventArgs e)
        {
            var sd = sender as CheckBox;
            if (sd == null) return;
            if (sd.IsChecked == true)
            {
                GuideBarDataGrid.IsReadOnly = false;
                return;
            }
            // 取消勾选=退出编辑态：同 Edit_M_Click，有未落库修改先结算，失败不静默退出
            bool guideBarsSaved = false;
            if (editGuideBarIds.Count > 0)
            {
                if (!SaveAllToDb())
                {
                    var r = MessageDialog.Show(this, (string)Application.Current.FindResource("ConfirmDiscardEdits"),
                        (String)Application.Current.FindResource("ConfirmSave"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (r != MessageBoxResult.Yes)
                    {
                        sd.IsChecked = true;
                        return;
                    }
                }
                else
                {
                    guideBarsSaved = true;
                }
            }
            GuideBarDataGrid.CommitEdit(DataGridEditingUnit.Row, true);
            GuideBarDataGrid.IsReadOnly = true;
            // 梳栉参数落库成功后刷新主窗穿经页（与 Save_G_Click 尾部同口径）
            if (guideBarsSaved && MachineDataGrid.SelectedItem is MachineData sm)
            {
                RefreshMainWindowAfterGuideBarSave(sm.GuideBars);
                
                machineRowSaved = false;   // 本路径已全量刷过，关窗时不再重复
                guideBarRowSaved = false;
            }
        }

        private void MachineDataGrid_RowEditEnding(object sender, DataGridRowEditEndingEventArgs e)
        {
            // 检查编辑动作是否为提交
            if (e.EditAction == DataGridEditAction.Commit)
            {
                // 获取被编辑行的Id
                var editM = e.Row.Item as MachineData;
                if (editM != null)
                {
                    editMachineIds.Add(editM.Id);
                }
            }
        }

        private void GuideBarDataGrid_RowEditEnding(object sender, DataGridRowEditEndingEventArgs e)
        {
            // 检查编辑动作是否为提交
            if (e.EditAction == DataGridEditAction.Commit)
            {
                // 获取被编辑行的数据对象
                var editG = e.Row.Item as GuideBarsInfo;

                if (editG != null)
                {
                    editGuideBarIds.Add(editG.Id);
                }
            }
        }

        private void MachineNameTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var machineNameTextBox = sender as TextBox;
            if (machineNameTextBox == null) return;

            // 获取当前行绑定的数据对象
            var MachineNameItem = machineNameTextBox.DataContext as MachineData;
            if (MachineNameItem == null) return;

            // 获取用户输入的当前文本
            string MachineNameText = machineNameTextBox.Text;

            // 不许把自建机型改成出厂模板名：模板保护（禁删/禁改名/禁删梳栉）是按机名认人的，
            // 撞名那台会被当成模板——既删不掉，下一次进编辑态连名字都被只读锁死，只能进库里救。
            // 机型重名校验原本就是下面那段注释掉的旧代码、一直没启用，这里只补真正有害的那一类撞名。
            // 占用判定走 IsReservedName 而不是 IsTemplate：大小写不同（rsj5/1）也算撞名，尾空格也算——
            // 库层按名查重是区分大小写的，抓不到变体；而 IsTemplate 只管“就是那六台本身”，不能放宽（会把存量变体锁死）。
            // “编辑前的名字”只能取 GotFocus 时的快照：Text 绑的是 UpdateSourceTrigger=PropertyChanged，
            // 用户一边打字实体 MachineName 已一边被改写，此刻再读实体必然拿到脏值。
            // 取不到快照就放行、绝不调 RestoreOriginalText——它无快照时走 Text="" 会把机名清空。
            // 第三句判“名字确实被改动过”，不判“编辑前是否已占用”：后者留了个空档——存量 rsj5/1 那格是可编辑的（IsTemplate 走 Ordinal、认它不是模板），
            // 敲成 RSJ5/1 属“占用名改成占用名”，旧写法不拦；而下面的通用重名校验是那段注释掉的旧代码、并未启用，保存链照写，
            // 库里就与真模板同名，这行当场被模板保护当成那六台之一：名字只读、非超管删不掉，只能进库里救。
            // 现在只要改动过且目标是占用名就拦，与真模板行在不在库里无关（口径同 OpenFile 建机入口的硬拦）；
            // 存量变体的自救路不受影响：把 rsj5/1 改成别的正经名连第一句都不成立、走不到本闸；原样聚焦再失焦（Trim 后同名）也不该弹错误提示。
            string nameBeforeEdit;
            if (Global_TemplateMachine.IsReservedName(MachineNameText)
                && editSnapshots.TryGetValue(machineNameTextBox, out nameBeforeEdit)
                && !string.Equals((nameBeforeEdit ?? string.Empty).Trim(), MachineNameText.Trim(), StringComparison.Ordinal))
            {
                //文案复用既有的 MachineNameExistsWarn（“已存在同名机型”，中英齐备）；此前全库无人消费。
                //回滚后立即 return：下方 FindNum / UpdateGuiBarNumBasedOnMachineName 会照机名里的数字重算针床数等派生字段，
                //不能拿被撞用的模板名去喂它们；名字已退回原值，派生字段本来就不需要动。
                MessageDialog.Show(this, (string)Application.Current.FindResource("MachineNameExistsWarn"));
                RestoreOriginalText(machineNameTextBox);
                return;
            }

            // 调用 ViewModel 的方法来获取一个唯一的名称
            //string uniqueName = GetUniqueName(MachineNameItem, MachineNameText);

            // 如果计算出的唯一名称和当前文本不一样，说明需要修正
            //if (uniqueName == "-1")
            //{
            //    MessageBox.Show("机型名称已存在或请输入正确的机型名称！");

            //    machineNameTextBox.Text = "";
            //    machineNameTextBox.CaretIndex = machineNameTextBox.Text.Length;
            //}
            //else
            //{
            Nums = FindNum(MachineNameItem);
            UpdateGuiBarNumBasedOnMachineName(MachineNameItem);
            var dataGrid = CollectionViewSource.GetDefaultView(MachineDataGrid.ItemsSource);
            MachineDataGrid.IsReadOnly = true;
            dataGrid.Refresh();
            MachineDataGrid.IsReadOnly = false;
            //}
        }

        public int adjustableMachine = 0;
        private List<int> Nums;//存放名称中所含的数字
        private void UpdateGuiBarNumBasedOnMachineName(MachineData MachineNameItem)
        {
            // 去掉贾卡针距后缀(E+数字)后再判分隔符：否则 RDJ6/2-E14/E28 里 -E14 的 dash 会命中下方 Contains("-") 的"全地梳"分支，把贾卡数误算成 0
            string combName = StripGaugeSuffix(MachineNameItem.MachineName);
            if ((MachineNameItem.MachineName != null && MachineNameItem.MachineName.Contains("K")) || MachineNameItem.MachineName.Contains("TM"))//查看是否是特里科经编机
            {
                if (MachineNameItem.MachineName.Contains("D"))
                {
                    MachineNameItem.NeedleBedNum = Global_BTYPE.BTYPE_DNB;
                    if (Nums.Count == 1)
                    {
                        MachineNameItem.GndBarNum = Nums[0];
                        MachineNameItem.GuideBarNum = MachineNameItem.GndBarNum;
                        MachineNameItem.JacBarNum = 0;
                    }
                    else
                    {
                        adjustableMachine = 1;
                    }
                }
                else
                {
                    MachineNameItem.NeedleBedNum = Global_BTYPE.BTYPE_SNB;
                    if (Nums.Count == 1)
                    {
                        MachineNameItem.GndBarNum = Nums[0];
                        MachineNameItem.GuideBarNum = MachineNameItem.GndBarNum;
                        MachineNameItem.JacBarNum = 0;
                    }
                    else
                    {
                        adjustableMachine = 1;
                    }
                }
            }
            else if (MachineNameItem.MachineName != null && MachineNameItem.MachineName.Contains("R"))//查看是否是拉舍尔经编机
            {
                if (MachineNameItem.MachineName.Contains("EL")) // 查看是否有横移
                {
                    if (MachineNameItem.MachineName.Contains("D"))
                    {
                        MachineNameItem.NeedleBedNum = Global_BTYPE.BTYPE_DNB;
                    }
                    else
                    {
                        MachineNameItem.NeedleBedNum = Global_BTYPE.BTYPE_SNB;
                    }
                    if (Nums.Count == 2)
                    {
                        if (combName.Contains("-"))
                        {
                            MachineNameItem.GuideBarNum = Nums[0];
                            MachineNameItem.JacBarNum = 0;
                            MachineNameItem.GndBarNum = Nums[0];
                            MachineNameItem.EL = 1;
                        }
                        else
                        {
                            MachineNameItem.GuideBarNum = Nums[0] - Nums[1] + Nums[1] * 2;
                            MachineNameItem.JacBarNum = Nums[1];
                            MachineNameItem.GndBarNum = Nums[0] - Nums[1];
                            MachineNameItem.EL = 1;
                        }
                    }
                    else if (Nums.Count == 1)
                    {
                        MachineNameItem.GuideBarNum = Nums[0];
                        MachineNameItem.JacBarNum = 0;
                        MachineNameItem.GndBarNum = Nums[0];
                        MachineNameItem.EL = 1;
                    }
                    else
                    {
                        adjustableMachine = 1;
                    }
                }
                else
                {
                    if (MachineNameItem.MachineName.Contains("D"))
                    {
                        MachineNameItem.NeedleBedNum = Global_BTYPE.BTYPE_DNB;
                    }
                    else
                    {
                        MachineNameItem.NeedleBedNum = Global_BTYPE.BTYPE_SNB;
                    }
                    if (Nums.Count == 2)
                    {
                        if (combName.Contains("-"))
                        {
                            MachineNameItem.GuideBarNum = Nums[0];
                            MachineNameItem.JacBarNum = 0;
                            MachineNameItem.GndBarNum = Nums[0];
                            MachineNameItem.EL = 0;
                        }
                        else
                        {
#if ENABLE_SGW
                            if(MachineNameItem.MachineName.EndsWith("_T"))
                                MachineNameItem.GuideBarNum = Nums[0] - Nums[1] + Nums[1] * 3;
                            else
#endif
                                MachineNameItem.GuideBarNum = Nums[0] - Nums[1] + Nums[1] * 2;
                            MachineNameItem.JacBarNum = Nums[1];
                            MachineNameItem.GndBarNum = Nums[0] - Nums[1];
                            MachineNameItem.EL = 0;
                        }
                    }
                    else if (Nums.Count == 1)
                    {
                        MachineNameItem.GuideBarNum = Nums[0];
                        MachineNameItem.JacBarNum = 0;
                        MachineNameItem.GndBarNum = Nums[0];
                        MachineNameItem.EL = 0;
                    }
                    else
                    {
                        adjustableMachine = 1;
                    }
                }
            }
            else
            {
                adjustableMachine = 1;
            }
        }

        private List<int> FindNum(MachineData MachineNameItem)
        {
            string pattern = @"\d+";
            Regex regex = new Regex(pattern);
            MatchCollection matches = regex.Matches(StripGaugeSuffix(MachineNameItem.MachineName));
            List<int> num = new List<int>();
            foreach (Match match in matches)
            {
                num.Add(int.Parse(match.Value));
            }
            return num;
        }

        // 机型名里「E+数字」（如 E14/E28）是贾卡针距后缀，不参与梳栉数计算（用户确认：只需配置段的前两个数字）。
        // 截到第一个「E 紧跟数字」处为止并去掉其前遗留分隔符；无此形态原样返回（RDPJ6/2、RDPJ6-2、RSE_6_EL 等存量不受影响）。
        private static string StripGaugeSuffix(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            for (int i = 0; i < name.Length - 1; i++)
            {
                if ((name[i] == 'E' || name[i] == 'e') && char.IsDigit(name[i + 1]))
                    return name.Substring(0, i).TrimEnd('-', '/', '_', ' ');
            }
            return name;
        }

        // ===== 编辑校验：失败时恢复编辑前原值，而非清空毁掉原数据 =====
        // 编辑模板 TextBox 在 GotFocus（翻转器/自动进入编辑时也会触发）时快照当前文本；
        // 此后边敲边写（UpdateSourceTrigger=PropertyChanged）已污染模型，
        // 校验失败时把文本改回快照即同步回滚模型，替代旧的 Text="" 置空逻辑。
        private readonly Dictionary<TextBox, string> editSnapshots = new Dictionary<TextBox, string>();

        private void EditingTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            var tb = sender as TextBox;
            if (tb == null) return;
            // 延后一拍：避免与绑定引擎对 Text 的写入互踩，确保取到的是"尚未被本次编辑污染"的原值
            tb.Dispatcher.BeginInvoke(new Action(() => editSnapshots[tb] = tb.Text),
                System.Windows.Threading.DispatcherPriority.Normal);
        }

        private void RestoreOriginalText(TextBox textBox)
        {
            string original;
            if (editSnapshots.TryGetValue(textBox, out original))
            {
                editSnapshots.Remove(textBox);
                textBox.Text = original;   // 经 PropertyChanged 绑定同步回滚模型字段
                textBox.CaretIndex = textBox.Text.Length;
            }
            else
            {
                // 兜底：无快照（理论不应发生）时维持旧行为，不留非法值在格内
                textBox.Text = "";
            }
        }

        private void UsageTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var textBox = sender as TextBox;
            if (textBox == null) return;

            // 获取用户输入的当前文本
            string currentText = textBox.Text;
            if (currentText.IsNullOrEmpty()) return;
            // 锦定全匹配：旧的 \b[0-1]{1}\b 不锦定，"10"、"201" 均被误判合法
            var res = new Regex("^(0|1)$").IsMatch(currentText);
            if (!res)
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidUsageValue"));
                RestoreOriginalText(textBox);
            }
        }

        private void RTTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var textBox = sender as TextBox;
            if (textBox == null) return;

            // 获取用户输入的当前文本
            string currentText = textBox.Text;
            if (currentText.IsNullOrEmpty()) return;
            var res = new Regex(@"^[-+]?(0|1|2)$").IsMatch(currentText);
            if (!res)
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidRTValue"));
                RestoreOriginalText(textBox);
            }
        }

        private void SetTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var textBox = sender as TextBox;
            if (textBox == null) return;

            // 获取用户输入的当前文本
            string currentText = textBox.Text;
            if (currentText.IsNullOrEmpty()) return;
            // 锦定全匹配，避免"15"类多位数误过
            var res = new Regex("^[0-5]$").IsMatch(currentText);
            if (!res)
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidValueRange0To5"));
                RestoreOriginalText(textBox);
            }
        }

        private void GuideBarNameTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var TextBox = sender as TextBox;
            string GuideBarNameText = TextBox.Text;
            if (TextBox == null)
                return;
            if (!GuideBarNameText.ToUpper().StartsWith("GB") && !GuideBarNameText.ToUpper().StartsWith("JB") && !GuideBarNameText.ToUpper().StartsWith("PB"))
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidGuideBarName"));
                RestoreOriginalText(TextBox);
            }
            else
            {
                var GuideBarNameItem = GuideBarDataGrid.DataContext as GuideBarsInfo;
                if (GuideBarNameItem == null) return;
                if (GuideBarNameText.ToUpper().StartsWith("JB"))
                {
                    GuideBarNameItem.RT = GuideBarNameItem.CombGauge == 1 ? 2 : 1;   // 半机号默认 RT=2（用户 2026-12-04）；满机号仍 1
                    GuideBarNameItem.Distance = 2;
                }
                else if (GuideBarNameText.ToUpper().StartsWith("GB"))
                {
                    GuideBarNameItem.RT = 0;
                    GuideBarNameItem.Distance = 2;
                }
                else
                {
                    GuideBarNameItem.RT = 0;
                    GuideBarNameItem.Distance = 1;
                }
            }
        }

        private void GuideBarTypeTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var textBox = sender as TextBox;
            if (textBox == null) return;

            // 获取用户输入的当前文本
            string currentText = textBox.Text;
            if (currentText.IsNullOrEmpty()) return;
            // 完全替换掉 Regex 那一行
            bool isValid = int.TryParse(currentText, out int number) && number >= 0 && number <= 12;

            if (!isValid)
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidGuideBarTypeRange"));
                textBox.Text = "";
                textBox.CaretIndex = textBox.Text.Length;
            }
        }

        private void StatusTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var TextBox = sender as TextBox;
            string GuideBarNameText = TextBox.Text;
            if (TextBox == null)
                return;
            if (!GuideBarNameText.ToUpper().StartsWith("U") && !GuideBarNameText.ToUpper().StartsWith("A") && !GuideBarNameText.ToUpper().StartsWith("B"))
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidStatusValue"));
                RestoreOriginalText(TextBox);
            }
        }

        private void ShogLineTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var textBox = sender as TextBox;
            if (textBox == null) return;

            // 获取用户输入的当前文本
            string currentText = textBox.Text;
            if (currentText.IsNullOrEmpty()) return;
            bool isValid = int.TryParse(currentText, out int number) && number >= 0 && number <= 100;

            if (!isValid)
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidShogLineRange"));
                RestoreOriginalText(textBox);
            }
        }

        private void TotalShogTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var textBox = sender as TextBox;
            if (textBox == null) return;

            // 获取用户输入的当前文本
            string currentText = textBox.Text;
            if (currentText.IsNullOrEmpty()) return;
            bool isValid = int.TryParse(currentText, out int number) && number >= 0 && number <= 200;

            if (!isValid)
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidTotalShogRange"));
                RestoreOriginalText(textBox);
            }
        }

        private void DistanceTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var textBox = sender as TextBox;
            if (textBox == null) return;

            // 获取用户输入的当前文本
            string currentText = textBox.Text;
            if (currentText.IsNullOrEmpty()) return;
            // 锦定全匹配："12"、"21" 等不再误判合法
            var res = new Regex("^[12]$").IsMatch(currentText);
            if (!res)
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidDistanceValue"));
                RestoreOriginalText(textBox);
            }
        }

        private void MaxSLTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var textBox = sender as TextBox;
            if (textBox == null) return;

            // 获取用户输入的当前文本
            string currentText = textBox.Text;
            if (currentText.IsNullOrEmpty()) return;
            // 锦定全匹配："77"、"70" 等不再误判合法
            var res = new Regex("^[0-7]$").IsMatch(currentText);

            if (!res)
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidMaxShogRange"));
                RestoreOriginalText(textBox);
            }
        }

        private void MinSLTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var textBox = sender as TextBox;
            if (textBox == null) return;

            // 获取用户输入的当前文本
            string currentText = textBox.Text;
            if (currentText.IsNullOrEmpty()) return;
            // 锦定全匹配："77"、"70" 等不再误判合法
            var res = new Regex("^[0-7]$").IsMatch(currentText);

            if (!res)
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidMinShogRange"));
                RestoreOriginalText(textBox);
            }
        }

        private void Shogcheck_LostFocus(object sender, RoutedEventArgs e)
        {
            var textBox = sender as TextBox;
            if (textBox == null) return;

            // 获取用户输入的当前文本
            string currentText = textBox.Text;
            if (currentText.IsNullOrEmpty()) return;
            bool isValid = int.TryParse(currentText, out int number) && number >= 0 && number <= 100 || currentText=="-";

            if (!isValid)
            {
                MessageDialog.Show(this, (string)Application.Current.FindResource("InvalidShogLineRange"));
                RestoreOriginalText(textBox);
            }
        }

        private void ZeroOrOneTb_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (Edit_M.IsChecked == false) return;

            var textBlock = sender as TextBlock;
            if (textBlock == null) return;

            string currentText = textBlock.Text;
            string newText = "0";

            if (currentText == "0")
            {
                newText = "1";
            }
            textBlock.Text = newText;

            var editM = MachineDataGrid.SelectedItem as MachineData;
            if (editM != null && !editMachineIds.Contains(editM.Id))
            {
                editM.Usage = newText.ToInt();
                editMachineIds.Add(editM.Id);
            }
        }

        private void ZeroOrOneTb1_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (Edit_M.IsChecked == false) return;

            var textBox = sender as TextBox;
            string currentText = textBox.Text;
            string newText = "0";

            if (currentText == "0")
            {
                newText = "1";
            }
            textBox.Text = newText;

            var editM = MachineDataGrid.SelectedItem as MachineData;
            if (editM != null && !editMachineIds.Contains(editM.Id))
            {
                editM.Usage = newText.ToInt();
                editMachineIds.Add(editM.Id);
            }
        }

        private void ZeroOrOneTbM_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Edit_M.IsChecked == false) return;

            var textBox = sender as TextBox;
            string currentText = textBox.Text?.Trim();
            string newText = "0";

            if (currentText == "0")
            {
                newText = "1";
            }
            textBox.Text = newText;

            // 脏标记必须登记到被翻转的行：单元格编辑不更新 SelectedItem，
            // 用 SelectedItem 会把脏标记记到别的行、保存时漏写本行
            var editM = textBox.DataContext as MachineData;
            if (editM != null && !editMachineIds.Contains(editM.Id))
            {
                editMachineIds.Add(editM.Id);
            }
        }

        private void ZeroOrOneTbG_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Edit_G.IsChecked == false) return;

            var textBox = sender as TextBox;
            string currentText = textBox.Text?.Trim();
            string newText = "0";

            if (currentText == "0")
            {
                newText = "1";
            }
            textBox.Text = newText;

            // 同 ZeroOrOneTbM：绑定已实时把新值写回被点行对象，脏标记也须取该行的 Id
            var editG = textBox.DataContext as GuideBarsInfo;
            if (editG != null && !editGuideBarIds.Contains(editG.Id))
            {
                editGuideBarIds.Add(editG.Id);
            }
        }

        private void RTTbG_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Edit_G.IsChecked == false) return;

            var textBox = sender as TextBox;
            string currentText = textBox.Text?.Trim();
            string newText = "0";

            if (currentText == "0")
            {
                newText = "1";
            }
            else if (currentText == "1")
            {
                newText = "2";
            }
            else if (currentText == "2")
            {
                newText = "-2";
            }
            else if (currentText == "-2")
            {
                newText = "-1";
            }
            else if (currentText == "-1")
            {
                newText = "0";
            }
            textBox.Text = newText;

            // 同 ZeroOrOneTbG：脏标记取被翻转单元格所在行
            var editG = textBox.DataContext as GuideBarsInfo;
            if (editG != null && !editGuideBarIds.Contains(editG.Id))
            {
                editGuideBarIds.Add(editG.Id);
            }
        }

        private void BOrAOrUTb_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Edit_G.IsChecked == false) return;

            var textBox = sender as TextBox;
            string currentText = textBox.Text?.Trim();
            string newText = "B";

            if (currentText == "B")
            {
                newText = "A";
            }
            else if(currentText == "A")
            {
                newText = "U";
            }

            textBox.Text = newText;

            // 同 ZeroOrOneTbG：脏标记取被翻转单元格所在行
            var editG = textBox.DataContext as GuideBarsInfo;
            if (editG != null && !editGuideBarIds.Contains(editG.Id))
            {
                editGuideBarIds.Add(editG.Id);
            }
        }

        // 作用针床的只读编辑框：与 A/U/B（BOrAOrUTb_MouseDoubleClick）同构。本列只能轮流切换，
        // 单击走 HandleSingleClick → TryToggleCell（直写模型），双击已进入编辑态时走这里；
        // 循环序/归一同样取自 NeedleBedDisplayConverter（单一真源）：写的是当前语言的显示态文本，
        // 经两向绑定的 ConvertBack 落成中文规范值存库，库里不会因为切了英文而多出 F/B/FB。
        private void NeedleBedTb_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Edit_G.IsChecked == false) return;

            var textBox = sender as TextBox;
            if (textBox == null) return;
            // 脏标记与取值都以被点单元格的宿主行为准（单元格编辑不会回写 SelectedItem）
            var row = textBox.DataContext as GuideBarsInfo;
            if (row == null) return;

            textBox.Text = NeedleBedDisplayConverter.DisplayOf(NeedleBedDisplayConverter.Next(row.ANB));

            if (!editGuideBarIds.Contains(row.Id))
            {
                editGuideBarIds.Add(row.Id);
            }
        }

        // 机号（CombGauge）双击翻转：0=满 ↔ 1=半。单击走 ColumnToggle 翻转器（bin 前缀，直写模型），
        // 双击进入编辑态时走这里；写显示态文本，经 TwoWay+ConvertBack 落回 int 存库（语言中立）。
        private void GaugeTb_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Edit_G.IsChecked == false) return;
            var textBox = sender as TextBox;
            var row = textBox?.DataContext as GuideBarsInfo;
            if (row == null) return;
            int next = row.CombGauge == 0 ? 1 : 0;
            textBox.Text = GaugeDisplayConverter.DisplayOf(next);
            if (!editGuideBarIds.Contains(row.Id))
            {
                editGuideBarIds.Add(row.Id);
            }
            ApplyGaugeRtDefault(row);
        }

        // 机号(CombGauge)变化后，把同一行 JB 梳的 RT 拉成机号默认值：半机号(1)→2、满机号(0)→1。
        // 依据用户 2026-12-04：机号是半/H 时 RT 默认 2。仅对 JB 把生效，GB/PB 不动；满机号沿用原默认 1。
        // RT 列无 INotifyPropertyChanged，改模型后靠 Items.Refresh 逼单元格从绑定重取（延后一拍避开当前编辑/点击）。
        private void ApplyGaugeRtDefault(GuideBarsInfo row)
        {
            if (row == null) return;
            string name = row.GuideBarName?.ToUpper();
            if (string.IsNullOrEmpty(name) || !name.StartsWith("JB")) return;
            row.RT = row.CombGauge == 1 ? 2 : 1;
            if (!editGuideBarIds.Contains(row.Id))
            {
                editGuideBarIds.Add(row.Id);
            }
            GuideBarDataGrid.Dispatcher.BeginInvoke(
                new Action(() => GuideBarDataGrid.Items.Refresh()),
                System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    /// <summary>
    /// 给 DataGridColumn 挂一个“翻转器”标记（列本身不是 FrameworkElement，无 Tag 属性），
    /// 形如 "bin:Usage" / "bau:Status" / "rt:RT" / "anb:ANB"，前缀=循环类型，后缀=行模型上要改的属性名。
    /// </summary>
    public static class ColumnToggle
    {
        public static readonly DependencyProperty KindProperty =
            DependencyProperty.RegisterAttached("Kind", typeof(string), typeof(ColumnToggle), new System.Windows.PropertyMetadata(null));

        public static string GetKind(DependencyObject obj) { return (string)obj.GetValue(KindProperty); }
        public static void SetKind(DependencyObject obj, string value) { obj.SetValue(KindProperty, value); }
    }
}
