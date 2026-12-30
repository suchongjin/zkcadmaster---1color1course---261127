using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Markup;
using WarpKnittingCAD.CombSClass;
using WarpKnittingCAD.Util;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// JacSimulationParameterSetting.xaml 的交互逻辑
    /// </summary>
    public partial class JacSimulationParameterSetting : Window
    {
        MainWindow MainWindow;
        public JacSimulationParameterSetting(MainWindow mainWindow)
        {
            InitializeComponent();
            this.Owner = mainWindow;
            MainWindow = mainWindow;

            // 按贾卡把数收起多余票卡：单贾卡留第1张、双贾卡留前2张、三贾卡留3张（Jac1 恒留）。
            // 放在模型复用分支之前、每次构造都执行——模型复用时下面的 switch 不跑，只写在 switch 里重开会漏收。
            Jac2.Visibility = mainWindow.jacBarNum >= 2 ? Visibility.Visible : Visibility.Collapsed;
            Jac3.Visibility = mainWindow.jacBarNum >= 3 ? Visibility.Visible : Visibility.Collapsed;

            if (MainWindow.jacParameterModel == null)
            {
                if (mainWindow.jacBarNum != 0)
                {
                    MainWindow.jacParameterModel = new JacParameterModel();
                }
                // 梳清单以“机型梳栉结构”为准：machine.GuideBars 就是 GetBasicCombPath 遍历的同一个集合（L8980），
                // 判据 StartsWith("JB") 与建列时取的名字 GuideBarName（L9053/L9056）逐字一致，顺序也一致。
                // 原先取 combPaths 是拿“有链块数据的梳”当“机型的梳”：新建三工位机型时库里没有该机型的行，
                // InitBasicPatternInfo 退默认模板，JB13/JB23/JB33 出厂为 NULL（甚至整把都空），这些梳不进 combPaths，
                // 于是本页漏行漏名；等工程存盘重开、链块从 .zkp 回到 combPaths 才显示齐全——“仿真该显示几把几行”
                // 与本梳有没有填过链块无关，故换源。tuple 形态沿用 combPaths 的 (string, List<(int,int)>)，
                // 下面 20 处 .Item1 取值零改动，第二项仅为占位（本页不读它）。
                var jacBarsForSim = MainWindow.machine?.GuideBars;
                var strParts = jacBarsForSim == null
                    ? new List<(string, List<(int, int)>)>()
                    : jacBarsForSim
                        .Where(g => g?.GuideBarName?.ToUpper().EndsWith(".1") == true)
                        .Select(g => (g.GuideBarName, new List<(int, int)>()))
                        .ToList();
                if (strParts.Count == 0) return;
                switch (mainWindow.jacBarNum)
                {
                    case 0:
                        MainWindow.jacParameterModel.IsJac1LoopFChecked = false;
                        MainWindow.jacParameterModel.IsJac1LoopBChecked = false;
                        MainWindow.jacParameterModel.IsJac1LoopFEnabled = false;
                        MainWindow.jacParameterModel.IsJac1LoopBEnabled = false;
                        MainWindow.jacParameterModel.IsJac1VPointFChecked = false;
                        MainWindow.jacParameterModel.IsJac1VPointBChecked = false;
                        MainWindow.jacParameterModel.IsJac1VPointEnabled = false;
                        MainWindow.jacParameterModel.SelectedJac1RTEnabled = false;

                        MainWindow.jacParameterModel.IsJac2LoopFChecked = false;
                        MainWindow.jacParameterModel.IsJac2LoopBChecked = false;
                        MainWindow.jacParameterModel.IsJac2LoopFEnabled = false;
                        MainWindow.jacParameterModel.IsJac2LoopBEnabled = false;
                        MainWindow.jacParameterModel.IsJac2VPointFChecked = false;
                        MainWindow.jacParameterModel.IsJac2VPointBChecked = false;
                        MainWindow.jacParameterModel.IsJac2VPointEnabled = false;
                        MainWindow.jacParameterModel.SelectedJac2RTEnabled = false;

                        MainWindow.jacParameterModel.IsJac3LoopFChecked = false;
                        MainWindow.jacParameterModel.IsJac3LoopBChecked = false;
                        MainWindow.jacParameterModel.IsJac3LoopFEnabled = false;
                        MainWindow.jacParameterModel.IsJac3LoopBEnabled = false;
                        MainWindow.jacParameterModel.IsJac3VPointFChecked = false;
                        MainWindow.jacParameterModel.IsJac3VPointBChecked = false;
                        MainWindow.jacParameterModel.IsJac3VPointEnabled = false;
                        MainWindow.jacParameterModel.SelectedJac3RTEnabled = false;
                        break;
                    case 1:
                        MainWindow.jacParameterModel.Jac1Name = strParts[0].Item1;
                        MainWindow.jacParameterModel.IsJac1LoopFEnabled = true;
                        MainWindow.jacParameterModel.IsJac1LoopBEnabled = true;
                        MainWindow.jacParameterModel.IsJac1VPointEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac1RTEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac1RT = (mainWindow.GetJacSimFrontRT(0) + 2).ToString();
                        MainWindow.jacParameterModel.SelectedJac2RT = "2";
                        MainWindow.jacParameterModel.SelectedJac3RT = "2";

                        //默认勾选必须与 Enabled 同步置 true（旧版默认勾线圈两工位）：全 false 会被 Draw2D 的 simAllOff 整把跳过，仿真不出贾卡
                        MainWindow.jacParameterModel.IsJac1LoopFChecked = true;
                        MainWindow.jacParameterModel.IsJac1LoopBChecked = true;

                        MainWindow.jacParameterModel.IsJac2LoopFChecked = false;
                        MainWindow.jacParameterModel.IsJac2LoopBChecked = false;
                        MainWindow.jacParameterModel.IsJac2LoopFEnabled = false;
                        MainWindow.jacParameterModel.IsJac2LoopBEnabled = false;
                        MainWindow.jacParameterModel.IsJac2VPointFChecked = false;
                        MainWindow.jacParameterModel.IsJac2VPointBChecked = false;
                        MainWindow.jacParameterModel.IsJac2VPointEnabled = false;
                        MainWindow.jacParameterModel.SelectedJac2RTEnabled = false;

                        MainWindow.jacParameterModel.IsJac3LoopFChecked = false;
                        MainWindow.jacParameterModel.IsJac3LoopBChecked = false;
                        MainWindow.jacParameterModel.IsJac3LoopFEnabled = false;
                        MainWindow.jacParameterModel.IsJac3LoopBEnabled = false;
                        MainWindow.jacParameterModel.IsJac3VPointFChecked = false;
                        MainWindow.jacParameterModel.IsJac3VPointBChecked = false;
                        MainWindow.jacParameterModel.IsJac3VPointEnabled = false;
                        MainWindow.jacParameterModel.SelectedJac3RTEnabled = false;
                        if (MainWindow.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                        {
                            //提点工艺默认勾 V 点（对齐旧版两工位都勾；反面项对单针床无副作用，Draw2D 闸门有 BTYPE_SNB 守卫）
                            MainWindow.jacParameterModel.IsJac1VPointFChecked = true;
                            MainWindow.jacParameterModel.IsJac1VPointBChecked = true;
                        }
                        break;
                    case 2:
                        MainWindow.jacParameterModel.Jac1Name = strParts[0].Item1;
                        MainWindow.jacParameterModel.IsJac1LoopFEnabled = true;
                        MainWindow.jacParameterModel.IsJac1LoopBEnabled = true;
                        MainWindow.jacParameterModel.IsJac1VPointEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac1RTEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac1RT = (mainWindow.GetJacSimFrontRT(0) + 2).ToString();

                        MainWindow.jacParameterModel.Jac2Name = strParts[1].Item1;
                        MainWindow.jacParameterModel.IsJac2LoopFEnabled = true;
                        MainWindow.jacParameterModel.IsJac2LoopBEnabled = true;
                        MainWindow.jacParameterModel.IsJac2VPointEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac2RTEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac2RT = (mainWindow.GetJacSimFrontRT(1) + 2).ToString();
                        MainWindow.jacParameterModel.SelectedJac3RT = "2";

                        //默认勾选与 Enabled 同步（同 case 1，Jac3 本把未启用保持 false）
                        MainWindow.jacParameterModel.IsJac1LoopFChecked = true;
                        MainWindow.jacParameterModel.IsJac1LoopBChecked = true;
                        MainWindow.jacParameterModel.IsJac2LoopFChecked = true;
                        MainWindow.jacParameterModel.IsJac2LoopBChecked = true;

                        MainWindow.jacParameterModel.IsJac3LoopFChecked = false;
                        MainWindow.jacParameterModel.IsJac3LoopBChecked = false;
                        MainWindow.jacParameterModel.IsJac3LoopFEnabled = false;
                        MainWindow.jacParameterModel.IsJac3LoopBEnabled = false;
                        MainWindow.jacParameterModel.IsJac3VPointFChecked = false;
                        MainWindow.jacParameterModel.IsJac3VPointBChecked = false;
                        MainWindow.jacParameterModel.IsJac3VPointEnabled = false;
                        MainWindow.jacParameterModel.SelectedJac3RTEnabled = false;
                        if (MainWindow.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                        {
                            //提点工艺默认勾 V 点（对齐旧版两工位都勾，口径同 case 1）
                            MainWindow.jacParameterModel.IsJac1VPointFChecked = true;
                            MainWindow.jacParameterModel.IsJac1VPointBChecked = true;
                            MainWindow.jacParameterModel.IsJac2VPointFChecked = true;
                            MainWindow.jacParameterModel.IsJac2VPointBChecked = true;
                        }
                        break;
                    case 3:
                        MainWindow.jacParameterModel.Jac1Name = strParts[0].Item1;
                        MainWindow.jacParameterModel.IsJac1LoopFEnabled = true;
                        MainWindow.jacParameterModel.IsJac1LoopBEnabled = true;
                        MainWindow.jacParameterModel.IsJac1VPointEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac1RTEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac1RT = (mainWindow.GetJacSimFrontRT(0) + 2).ToString();

                        MainWindow.jacParameterModel.Jac2Name = strParts[1].Item1;
                        MainWindow.jacParameterModel.IsJac2LoopFEnabled = true;
                        MainWindow.jacParameterModel.IsJac2LoopBEnabled = true;
                        MainWindow.jacParameterModel.IsJac2VPointEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac2RTEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac2RT = (mainWindow.GetJacSimFrontRT(1) + 2).ToString();

                        MainWindow.jacParameterModel.Jac3Name = strParts.Count > 2 ? strParts[2].Item1 : null;
                        MainWindow.jacParameterModel.IsJac3LoopFEnabled = true;
                        MainWindow.jacParameterModel.IsJac3LoopBEnabled = true;
                        MainWindow.jacParameterModel.IsJac3VPointEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac3RTEnabled = true;
                        MainWindow.jacParameterModel.SelectedJac3RT = (mainWindow.GetJacSimFrontRT(2) + 2).ToString();

                        //默认勾选与 Enabled 同步（同 case 1/2，三把全启用全默认勾）
                        MainWindow.jacParameterModel.IsJac1LoopFChecked = true;
                        MainWindow.jacParameterModel.IsJac1LoopBChecked = true;
                        MainWindow.jacParameterModel.IsJac2LoopFChecked = true;
                        MainWindow.jacParameterModel.IsJac2LoopBChecked = true;
                        MainWindow.jacParameterModel.IsJac3LoopFChecked = true;
                        MainWindow.jacParameterModel.IsJac3LoopBChecked = true;
                        if (MainWindow.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                        {
                            //提点工艺默认勾 V 点（对齐旧版两工位都勾，口径同 case 1/2）
                            MainWindow.jacParameterModel.IsJac1VPointFChecked = true;
                            MainWindow.jacParameterModel.IsJac1VPointBChecked = true;
                            MainWindow.jacParameterModel.IsJac2VPointFChecked = true;
                            MainWindow.jacParameterModel.IsJac2VPointBChecked = true;
                            MainWindow.jacParameterModel.IsJac3VPointFChecked = true;
                            MainWindow.jacParameterModel.IsJac3VPointBChecked = true;
                        }
                        break;
                }
                if (mainWindow.needleBedNum == Global_BTYPE.BTYPE_SNB)//单针床
                {
                    MainWindow.jacParameterModel.IsJac1VPointEnabled = false;
                    MainWindow.jacParameterModel.IsJac1LoopBEnabled = false;
                    MainWindow.jacParameterModel.IsJac2VPointEnabled = false;
                    MainWindow.jacParameterModel.IsJac2LoopBEnabled = false;
                    MainWindow.jacParameterModel.IsJac3VPointEnabled = false;
                    MainWindow.jacParameterModel.IsJac3LoopBEnabled = false;
                }

                // F/B 勾选持久化回显（应用级 UiPreference.json，与“中转站”开关同存）：
                // 仅当用户至少点过一次“确定”存过(JacSimCheckedSaved)才用盘上值覆盖，否则保留上面 switch 的默认
                // （含提点工艺自动勾 V点F），避免首次运行把提点默认勾冲掉。写回的 Checked 只是数据，
                // 与 Enabled（已按机型/SNB 判定）互不干扰：禁用的勾选即便为 true 也不参与仿真取数。
                var simPref = UiPreferenceStore.Load();
                if (simPref.JacSimCheckedSaved)
                {
                    var m = MainWindow.jacParameterModel;
                    m.IsJac1LoopFChecked = simPref.JacSim1LoopF;
                    m.IsJac1LoopBChecked = simPref.JacSim1LoopB;
                    m.IsJac1VPointFChecked = simPref.JacSim1VPointF;
                    m.IsJac1VPointBChecked = simPref.JacSim1VPointB;
                    m.IsJac2LoopFChecked = simPref.JacSim2LoopF;
                    m.IsJac2LoopBChecked = simPref.JacSim2LoopB;
                    m.IsJac2VPointFChecked = simPref.JacSim2VPointF;
                    m.IsJac2VPointBChecked = simPref.JacSim2VPointB;
                    m.IsJac3LoopFChecked = simPref.JacSim3LoopF;
                    m.IsJac3LoopBChecked = simPref.JacSim3LoopB;
                    m.IsJac3VPointFChecked = simPref.JacSim3VPointF;
                    m.IsJac3VPointBChecked = simPref.JacSim3VPointB;
                    // 子贾卡工位勾选回显
                    m.IsJac11LChecked = simPref.JacSim11L;
                    m.IsJac12LChecked = simPref.JacSim12L;
                    m.IsJac13LChecked = simPref.JacSim13L;
                    m.IsJac11VChecked = simPref.JacSim11V;
                    m.IsJac12VChecked = simPref.JacSim12V;
                    m.IsJac13VChecked = simPref.JacSim13V;
                    m.IsJac21LChecked = simPref.JacSim21L;
                    m.IsJac22LChecked = simPref.JacSim22L;
                    m.IsJac23LChecked = simPref.JacSim23L;
                    m.IsJac21VChecked = simPref.JacSim21V;
                    m.IsJac22VChecked = simPref.JacSim22V;
                    m.IsJac23VChecked = simPref.JacSim23V;
                    m.IsJac31LChecked = simPref.JacSim31L;
                    m.IsJac32LChecked = simPref.JacSim32L;
                    m.IsJac33LChecked = simPref.JacSim33L;
                    m.IsJac31VChecked = simPref.JacSim31V;
                    m.IsJac32VChecked = simPref.JacSim32V;
                    m.IsJac33VChecked = simPref.JacSim33V;
                }
            }
            // 计算子工位表头文本与第3子工位可见性
            PopulateSubStationHeaders(MainWindow.jacParameterModel, MainWindow);
            this.DataContext = MainWindow.jacParameterModel;
            CreateCommand();
        }

        /// <summary>
        /// 从贾卡梳名中提取工位编号（如 "JB3.1" → "3"，"JB79-1" → "79"）。
        /// </summary>
        private static string ExtractStationNumber(string jacName)
        {
            if (string.IsNullOrEmpty(jacName)) return "";
            string baseName = jacName;
            int dotIdx = baseName.IndexOf('.');
            if (dotIdx < 0) dotIdx = baseName.IndexOf('-');
            if (dotIdx >= 0) baseName = baseName.Substring(0, dotIdx);
            // 去掉 "JB" 前缀
            if (baseName.Length > 2 && baseName.Substring(0, 2).ToUpper() == "JB")
                baseName = baseName.Substring(2);
            return baseName;
        }
        
        /// <summary>
        /// 判断指定贾卡是否有第3子工位（在 machine.GuideBars 中查找对应的 ".3" 变种）。
        /// 如 jacName="JB3.1" 则查找 "JB3.3"。
        /// </summary>
        private static bool HasThirdStation(string jacName, MainWindow mainWindow)
        {
            if (string.IsNullOrEmpty(jacName) || mainWindow?.machine?.GuideBars == null) return false;
            int lastDot = jacName.LastIndexOf('.');
            int lastDash = jacName.LastIndexOf('-');
            int sepIdx = Math.Max(lastDot, lastDash);
            if (sepIdx < 0) return false;
            char sep = sepIdx == lastDot ? '.' : '-';
            string thirdName = jacName.Substring(0, sepIdx) + sep + "3";
            return mainWindow.machine.GuideBars.Any(g =>
                string.Equals(g?.GuideBarName, thirdName, StringComparison.OrdinalIgnoreCase));
        }
        
        /// <summary>
        /// 填充子工位表头文本与第3工位可见性到模型。
        /// </summary>
        private static void PopulateSubStationHeaders(JacParameterModel model, MainWindow mainWindow)
        {
            if (model == null) return;
        
            string num1 = ExtractStationNumber(model.Jac1Name);
            model.Jac11Header = num1 + ".1";
            model.Jac12Header = num1 + ".2";
            model.Jac13Header = num1 + ".3";
            model.IsJac13Station = HasThirdStation(model.Jac1Name, mainWindow);
        
            string num2 = ExtractStationNumber(model.Jac2Name);
            model.Jac21Header = num2 + ".1";
            model.Jac22Header = num2 + ".2";
            model.Jac23Header = num2 + ".3";
            model.IsJac23Station = HasThirdStation(model.Jac2Name, mainWindow);
        
            string num3 = ExtractStationNumber(model.Jac3Name);
            model.Jac31Header = num3 + ".1";
            model.Jac32Header = num3 + ".2";
            model.Jac33Header = num3 + ".3";
            model.IsJac33Station = HasThirdStation(model.Jac3Name, mainWindow);
        }
        
        /// <summary>
        /// 从贾卡梳名清单里取第 barIdxWant 把（0 基）的第三工位 .3 梳名，取不到返回 null。
        /// 分把与判工位号的口径与本文件 case 2/3 的遍历分配逐字一致：把前缀变化即进入下一把，工位号取第二段
        /// 首字符；先按点切，切不出再按横线惯例名（JB79-1）容错。只在 _T 分支被调用，故不加条件编译。
        /// </summary>
        private static string GetThirdStationName(List<(string, List<(int, int)>)> strParts, int barIdxWant)
        {
            int barIdx = -1;
            string curPrefix = null;
            foreach (var part in strParts)
            {
                string name = part.Item1;
                string[] seg = name.Split('.');
                if (seg.Length < 2)
                {
                    seg = name.Replace('-', '.').Split('.');
                    if (seg.Length < 2) continue;
                }
                if (seg[0] != curPrefix) { curPrefix = seg[0]; barIdx++; }
                if (barIdx == barIdxWant && seg[1].Length > 0 && seg[1][0] == '3') return name;
            }
            return null;
        }

        private void CreateCommand()
        {
            RoutedCommand winESC = new RoutedCommand();
            winESC.InputGestures.Add(new KeyGesture(Key.Escape));// 指定ESC键为触发键

            CommandBindings.Add(new CommandBinding(winESC, Window_Close));//绑定
        }

        private void Window_Close(object sender, ExecutedRoutedEventArgs e)
        {
            this.Close();
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            // 确定时把本页设定的 RT 反写回 machine.GuideBars[].RT + eachJacRT_list，
            // 使重开基本组织页与垫纱效应/文件导出按新 RT 联动（取消不回写）。
            MainWindow.ApplySimParamRTToMachine();

            // F/B 勾选状态持久化到应用级 UiPreference.json（与“中转站”开关同存），跨重启记忆。
            // 只在“确定”路径落盘、取消不写（与上面 RT 只在确定回写同口径）；CheckBox 是 TwoWay 绑定，
            // 点击确定时各勾选值已即时写回模型，此处直接读模型即为最新态。
            var fbModel = MainWindow.jacParameterModel;
            if (fbModel != null)
            {
                var pref = UiPreferenceStore.Load();
                pref.JacSimCheckedSaved = true;
                pref.JacSim1LoopF = fbModel.IsJac1LoopFChecked;
                pref.JacSim1LoopB = fbModel.IsJac1LoopBChecked;
                pref.JacSim1VPointF = fbModel.IsJac1VPointFChecked;
                pref.JacSim1VPointB = fbModel.IsJac1VPointBChecked;
                pref.JacSim2LoopF = fbModel.IsJac2LoopFChecked;
                pref.JacSim2LoopB = fbModel.IsJac2LoopBChecked;
                pref.JacSim2VPointF = fbModel.IsJac2VPointFChecked;
                pref.JacSim2VPointB = fbModel.IsJac2VPointBChecked;
                pref.JacSim3LoopF = fbModel.IsJac3LoopFChecked;
                pref.JacSim3LoopB = fbModel.IsJac3LoopBChecked;
                pref.JacSim3VPointF = fbModel.IsJac3VPointFChecked;
                pref.JacSim3VPointB = fbModel.IsJac3VPointBChecked;
                // 子贾卡工位勾选持久化
                pref.JacSim11L = fbModel.IsJac11LChecked;
                pref.JacSim12L = fbModel.IsJac12LChecked;
                pref.JacSim13L = fbModel.IsJac13LChecked;
                pref.JacSim11V = fbModel.IsJac11VChecked;
                pref.JacSim12V = fbModel.IsJac12VChecked;
                pref.JacSim13V = fbModel.IsJac13VChecked;
                pref.JacSim21L = fbModel.IsJac21LChecked;
                pref.JacSim22L = fbModel.IsJac22LChecked;
                pref.JacSim23L = fbModel.IsJac23LChecked;
                pref.JacSim21V = fbModel.IsJac21VChecked;
                pref.JacSim22V = fbModel.IsJac22VChecked;
                pref.JacSim23V = fbModel.IsJac23VChecked;
                pref.JacSim31L = fbModel.IsJac31LChecked;
                pref.JacSim32L = fbModel.IsJac32LChecked;
                pref.JacSim33L = fbModel.IsJac33LChecked;
                pref.JacSim31V = fbModel.IsJac31VChecked;
                pref.JacSim32V = fbModel.IsJac32VChecked;
                pref.JacSim33V = fbModel.IsJac33VChecked;
                UiPreferenceStore.Save(pref);
            }

            this.Close();
            if (MainWindow.Simulation_2DButton.IsChecked == true)
            {
                MainWindow.UpdateDraw2D();
            }
            MainWindow.CreateConnectJacCombNew();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
            // CheckBox 是 TwoWay 绑定，勾选变化在点击瞬间已写回模型，"取消"并不回滚数据——
            // 作废仿真重锁定缓存，保证下次缩放防抖回退 Draw2D 按新参数刷新（与旧链路滚轮兜底同构）
            MainWindow.InvalidateSimCache();
        }
    }
}
