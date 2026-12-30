using Accord.Math;
using ControlzEx.Standard;
using SqlSugar;
using SqlSugar.Extensions;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarpKnittingCAD.BasicPatternData;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// BasicPatternWinNew.xaml 的交互逻辑
    /// </summary>
    public partial class BasicPatternWinNew : Window, INotifyPropertyChanged
    {
        public HashSet<Color> colors { get; set; } = new HashSet<Color>();
        public Dictionary<Color, HashSet<int>> DicColors { get; set; } = new Dictionary<Color, HashSet<int>>();

        //public Dictionary<Color, ColorPosition> DicColors { get; set; } = new Dictionary<Color, ColorPosition>();
        //public OrgCodeConfig orgCodeConfig;               //当前机型的基本组织配置参数
        public int orgCodeIndex_odd = 0;                    //选中的基本组织序号_奇纵列
        public int orgCodeIndex = 0;                        //选中的基本组织序号_偶纵列 或 全纵列
        public List<bool> clickOddButtonFlag_list = new();
        public List<bool> clickEvenButtonFlag_list = new();
        public int itemIndex_oddRT = 0;
        public int itemIndex_evenRT = 0;

        List<BorderItem> items = new List<BorderItem>();
        double w1 = 2.5, w2 = 5, h1 = 14, h2 = 6;
        double needleDistance = 20;         //针间距
        string curOffStr = "1-0/1-1/1-2/1-1//";        //.当前贾卡链块 - 被选中的数据
        //string curOffStr_even = "1-0/1-1/1-2/1-1//";        //.2 第二把贾卡链块 - 被选中的数据
        //string curOffStr_Three = "1-0/1-1/1-2/1-1//";        //.2 第二把贾卡链块 - 被选中的数据
                                                            //int currentJk = 1;          //当前第几把贾卡
        int curOffCodeIndex = 2;       //默认2全针，0第二针（偶针），1 第一针（寄针），3第三针
        bool curOffCodeIsBackBedFlag = false;   //当前offcode是后针床

        int[] RTRange = new int[] { -2, -1, 0, 1, 2 };
        int orgInfo1Number = 0, orgInfo2Number = 0, orgInfo3Number = 0;
        MainWindow mainWin;
        int curJacIndex = 0;
        public string curJacXThree = "";//当前选中的基本组织的X.3把梳栉链块信息（不为空就为三工位贾卡）--三工位贾卡双贾卡以上会存在其中一把只有2个梳栉
        private System.Windows.Controls.Label[] _offCodeLabels;
        //public bool RBR_Front_12_check { get; set; }
        //public bool RBR_Back_12_check { get; set; }

        //public bool RBR_Front_22_check { get; set; }
        //public bool RBR_Back_22_check { get; set; }

        //public bool RBR_Front_32_check { get; set; }
        //public bool RBR_Back_32_check { get; set; }
        private ISqlSugarClient _db { get => DbHelper.Instance.Db; }

        private JacBasicPatternData backupJacBasicPattern = new JacBasicPatternData(); //备份基本信息
        private List<OrgCodeConfigData> backupOrgCodeList = new ();//备份HT信息
        private bool _loadingJBElText = false;    //GetJB_ELText 载入中标记：屏蔽 JBX.3 级联联动，防旧值污染

        // 【半机号预览小图按 E14 原生 1× 绘制·2026-12-04】小图是贾卡针位示意，不做机号横向拉伸：
        // 原 _jacGaugeFactor（半机号→2）已整体移除，DowithCombString 里 T 恒按 1 针叠加，避免小图拉伸溢出与假重经。
        // 垫纱效应/2D 仿真的 2× 横向间距在 MainWindow 侧另算，与本小图无关。
        public SelectedJacColorInfo CurrentSelectedColor { get; set; }     //前选中色块
        public enum CheckBox2Mode
        {
            Independent, // 独立模式：2不受1影响
            Linked       // 联动模式：1勾选则2勾选，1取消则2取消
        }

        #region INotifyPropertyChanged 实现
        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        #region 对拉工艺
        private bool _rbr_Front_12_check;
        public bool RBR_Front_12_check
        {
            get { return _rbr_Front_12_check; }
            set
            {
                if (_rbr_Front_12_check != value)
                {
                    _rbr_Front_12_check = value;
                    OnPropertyChanged(nameof(RBR_Front_12_check));
                }
            }
        }

        private bool _rbr_Back_12_check;
        public bool RBR_Back_12_check
        {
            get { return _rbr_Back_12_check; }
            set
            {
                if (_rbr_Back_12_check != value)
                {
                    _rbr_Back_12_check = value;
                    OnPropertyChanged(nameof(RBR_Back_12_check));
                }
            }
        }

        private bool _rbr_Front_22_check;
        public bool RBR_Front_22_check
        {
            get { return _rbr_Front_22_check; }
            set
            {
                if (_rbr_Front_22_check != value)
                {
                    _rbr_Front_22_check = value;
                    OnPropertyChanged(nameof(RBR_Front_22_check));
                }
            }
        }

        private bool _rbr_Back_22_check;
        public bool RBR_Back_22_check
        {
            get { return _rbr_Back_22_check; }
            set
            {
                if (_rbr_Back_22_check != value)
                {
                    _rbr_Back_22_check = value;
                    OnPropertyChanged(nameof(RBR_Back_22_check));
                }
            }
        }

        private bool _rbr_Front_32_check;
        public bool RBR_Front_32_check
        {
            get { return _rbr_Front_32_check; }
            set
            {
                if (_rbr_Front_32_check != value)
                {
                    _rbr_Front_32_check = value;
                    OnPropertyChanged(nameof(RBR_Front_32_check));
                }
            }
        }

        private bool _rbr_Back_32_check;
        public bool RBR_Back_32_check
        {
            get { return _rbr_Back_32_check; }
            set
            {
                if (_rbr_Back_32_check != value)
                {
                    _rbr_Back_32_check = value;
                    OnPropertyChanged(nameof(RBR_Back_32_check));
                }
            }
        }
        #endregion
        #endregion
        private ObservableCollection<string> BasicTemplateNames
        {
            get
            {
                return new ObservableCollection<string>(mainWin.BasicPatternInfos.Select(a => a.TemplateName).ToList());
            }
        }

        public string GenerateReversePath(string pathStr)
        {
            // 分割字符串获取所有完整块
            string[] chunks = pathStr.Split(new[] { "/" }, StringSplitOptions.RemoveEmptyEntries);

            // 组内反转：每两个块进行反转
            for (int i = 0; i < chunks.Length; i += 2)
            {
                // 确保每组有两个元素才交换
                if (i + 1 < chunks.Length)
                {
                    // 交换相邻两个块
                    string temp = chunks[i];
                    chunks[i] = chunks[i + 1];
                    chunks[i + 1] = temp;
                }
            }

            // 重新组合字符串并添加尾部双斜杠
            return string.Join("/", chunks) + "/";
        }

        /// <summary>
        /// 打开基本组织页面
        /// </summary>
        /// <param name="mainWin"></param>
        /// <param name="DicColors"></param>
        public BasicPatternWinNew(MainWindow mainWin, Dictionary<Color, HashSet<int>> DicColors)
        {
            // crosspull_list 的契约是“至少 3 条”，但库里 CrossPull 为空/格式不全时会留下不足 3 条的列表；
            // 这六行又在构造函数最前面、try 之外，越界异常会直达 Dispatcher 未处理钩子（弹框 + 退出）。
            // 改成按下标取、越界一律当 (false,false)：与 MainWindow 里那条按贾卡把数的兜底同口径。
            RBR_Front_12_check = GetCrosspullAt(mainWin.crosspull_list, 0).Item1;
            RBR_Back_12_check = GetCrosspullAt(mainWin.crosspull_list, 0).Item2;
            RBR_Front_22_check = GetCrosspullAt(mainWin.crosspull_list, 1).Item1;
            RBR_Back_22_check = GetCrosspullAt(mainWin.crosspull_list, 1).Item2;
            RBR_Front_32_check = GetCrosspullAt(mainWin.crosspull_list, 2).Item1;
            RBR_Back_32_check = GetCrosspullAt(mainWin.crosspull_list, 2).Item2;
            
            InitializeComponent();
            Loaded += (s, e) =>
            {
                // 手动绑定所有Label控件到数组
                _offCodeLabels = new[] { offCode1, offCode2, offCode3, offCode4,
                                offCode5, offCode6, offCode7, offCode8 };
#if ENABLE_SGW
                //SGW 且 _T 机型：页面加载时直接禁用对拉相关的 CheckBox 与 HT/RT 开关（仅禁交互，保留勾选状态）
                if (mainWin != null && mainWin.machine != null
                    && mainWin.machine.MachineName != null
                    && mainWin.machine.MachineName.EndsWith("_T"))
                {
                    RBR_Front_12.IsEnabled = false;
                    RBR_Back_12.IsEnabled = false;
                    RBR_Front_22.IsEnabled = false;
                    RBR_Back_22.IsEnabled = false;
                    RBR_Front_32.IsEnabled = false;
                    RBR_Back_32.IsEnabled = false;
                    HT_inverse.IsEnabled = false;
                    RT_color.IsEnabled = false;
                }
#endif
            };
            //this.colors = DicColors.Keys.ToHashSet();
            this.DicColors = DicColors;
            this.mainWin = mainWin;
            this.Owner = mainWin;
            
            DataContext = this;
            if (mainWin.jacBarNum > 0)//有贾卡时才需要备份，少梳则不用（没有贾卡信息）
            {
                BackupInfo();
            }
            try
            {
                GetJB_ELText();

                //oddEvenIndependent.IsChecked = mainWin.oddEvenIndependentFlag;
                //HT_inverse.IsChecked = mainWin.HTinverseFlag;
                //RT_color.IsChecked = mainWin.RTbyColorFlag;

                //旧页只在 F=2 打开（F=1 走 BasicPatternSignalWin），按当前 designRowCourse 过滤，避免下拉串到另一 F 的模板
                mainWin.BasicPatternInfos = _db.Queryable<JacBasicPatternData>()
                    .Where(a => a.RowCourse == mainWin.designRowCourse).ToList();

                comApplyTemplate.ItemsSource = PopulateTemplateItems(BasicTemplateNames);
                if (mainWin.basicPatternTemplate != null)
                    SelectTemplateByName(mainWin.basicPatternTemplate.TemplateName);

                InitGui(mainWin.jacBasicPatternInfo);               //文本框会自动调用该方法
                imgX.Source = ClsSimulation2D.CreateX(100, 84, mainWin.needleBedNum, false);
                CreateCommand();                        //快捷键
            }
            catch (Exception ex)
            {
                // 常态错误记录：本 catch 原先只弹框不写日志 ⇒ “文件导入失败+ex.Message”这类异常在 Serilog 里零痕迹，
                // 事后无从定位抛出点，故记一条带栈日志（堆栈本身即可定位到具体方法与行号）。
                Serilog.Log.Error(ex, "基本组织页初始化失败 machine=" + (mainWin.machine?.MachineName ?? "null")
                    + " needleBedNum=" + mainWin.needleBedNum);
                MessageBox.Show((string)Application.Current.FindResource("ErrImport") + ex.Message);
            }
        }

        /// <summary>
        /// 备份信息
        /// </summary>
        private void BackupInfo()
        {
            // 没有基本组织数据时（库里取不到该机型行、或老库缺 JB13/JB23/JB33 列使整条查询失败）
            // 备份就是空：本方法在构造函数的 try 之外被调用，原先无条件解引用 jacBasicPatternInfo
            // ⇒ 实体为 null 时把“打开页面”变成未处理异常（弹框 + 程序退出）。数据缺失不该是这个形态。
            if (mainWin.jacBasicPatternInfo == null)
                return;

            backupJacBasicPattern = new JacBasicPatternData
            {
                Id = mainWin.jacBasicPatternInfo.Id,
                TemplateName = mainWin.jacBasicPatternInfo.TemplateName,
                MachineName = mainWin.jacBasicPatternInfo.MachineName,
                PatternModel = mainWin.jacBasicPatternInfo.PatternModel,
                SelectedLayoutType = mainWin.jacBasicPatternInfo.SelectedLayoutType,
                RowCourse = mainWin.jacBasicPatternInfo.RowCourse,   //取消关闭时靠备份还原(见 L3732)，漏拷会把 F 打回默认 0，破坏 designRowCourse 不变式
                JB11 = mainWin.jacBasicPatternInfo.JB11,
                JB12 = mainWin.jacBasicPatternInfo.JB12,

                JB21 = mainWin.jacBasicPatternInfo.JB21,
                JB22 = mainWin.jacBasicPatternInfo.JB22,

                JB31 = mainWin.jacBasicPatternInfo.JB31,
                JB32 = mainWin.jacBasicPatternInfo.JB32,
#if ENABLE_SGW
                JB13 = mainWin.jacBasicPatternInfo.JB13,
                JB23 = mainWin.jacBasicPatternInfo.JB23,
                JB33 = mainWin.jacBasicPatternInfo.JB33,
#endif
                Version = mainWin.jacBasicPatternInfo.Version,
                CrossPull = mainWin.jacBasicPatternInfo.CrossPull,   //取消关闭时靠备份还原(见 L3732)，原先漏拷会把对拉串打回 null
                CreateTime = mainWin.jacBasicPatternInfo.CreateTime,
                Ver = mainWin.jacBasicPatternInfo.Ver,
                Enable = mainWin.jacBasicPatternInfo.Enable,
            };

            foreach (var item in mainWin.jacBasicPatternInfo.OrgCode ?? new List<OrgCodeConfigData>())
            {
                var backupOrgCode = new OrgCodeConfigData
                {
                    Id = item.Id,
                    JacBasicPatternId = item.JacBasicPatternId,
                    OrgColor = item.OrgColor,
                    PatternModel = item.PatternModel,
                    ColorIndex = item.ColorIndex,
                    JacIndex = item.JacIndex,
                    OddNeedle = item.OddNeedle,
                    ColorOddRT = item.ColorOddRT,
                    ColorEvenRT = item.ColorEvenRT,
                    ColorRT = item.ColorRT,
                    OffCode = item.OffCode,
                    CreateTime = item.CreateTime,
                    Ver = item.Ver,
                    Enable = item.Enable
                };
                backupOrgCodeList.Add(backupOrgCode);
            }
        }

        /// <summary>
        /// 从jacBasicPatternInfo中获取贾卡EL数据
        /// </summary>
        public void GetJB_ELText()
        {
            // 载入赋值期间屏蔽 JBX.3 联动（JBX.1 赋值会经 Opposite 写 JBX.2，若再级联 JBX.3，
            // 会用还没载入的 JBX.2 旧值污染 JBX.3；JBX.2/.3 随后都会按库值正确赋值）
            _loadingJBElText = true;
            try
            {
            // 列号（第几把贾卡）一律按梳名前缀判定，口径同 CollectJacPrefixes / MainWindow.GetJacBarLayerIndex：
            // 旧写法数的是「combPaths 里出现了几根 .1 梳」，两种真实数据都会串列——
            // ① 某把贾卡的 .3 梳被禁用（实测 RDPJ6/2_T：JB3.3 使用=0；梳榜现行是全量形态、禁用梳也在
            //    machine.GuideBars 里，旧注释写的“载入时已被 Where(Usage==1) 过滤”已不成立，但禁用梳的链块
            //    不进 combPaths，按「出现了几根 .1 梳」计数依旧会少一格），
            //    下面那段兜底就把第 2 把贾卡的 JB4.3 当成第 1 把的第三工位显示，界面两格同名；
            // ② 某根 .1 梳链块为空不进 combPaths（日志「JB4.1（第 3 根贾卡梳）基础链块为空」），计数不增，
            //    后面整把贾卡的梳名都往前一列串。
            List<string> jacPrefixes = CollectJacPrefixes();
            // 启用中的第三工位梳名（形如 "JB4.3"）：既要求机型里有这根梳，也要求它「使用」≠ 0。
            List<string> enabledThirdStations = CollectEnabledThirdStationNames();

            for (int i = 0; i < mainWin.combPaths.Count(); i++)
            {
                if (!mainWin.combPaths[i].Item1.ToUpper().StartsWith("JB"))
                {
                    continue;
                }

                string[] strParts = mainWin.combPaths[i].Item1.Split('.');

                // 防御：贾卡名必须带点(JB79.1)才能取到槽位 strParts[1]；若上游误传横线惯例名(JB79-1)，
                // 先把分隔横线还原成点再解析，仍无点则跳过该把——避免 Split('.')[1] 越界把整个基本组织页初始化打崩。
                // 空段（梳名以分隔符结尾，如 "JB3."）一并纳进来：下面 switch 要取 strParts[1] 的首字符，
                // 长度为 0 时 Substring(0, 1) 同样会抛（口径同 HasThirdStationJacBar）。
                if (strParts.Length < 2 || strParts[1].Length == 0)
                {
                    strParts = mainWin.combPaths[i].Item1.Replace('-', '.').Split('.');
                    if (strParts.Length < 2 || strParts[1].Length == 0) continue;
                }

                // 这把梳属于第几把贾卡：按前缀在机型梳榜里的次序定（JB3→0、JB4→1、JB5→2）。
                // 梳名在 combPaths 里可能已被 RebuildLappingFromChainBlock 换成横线惯例名，前缀比较走 ToUpper，
                // 标签文字仍沿用原梳名，保证界面显示与改前逐字一致。
                string jacPrefix = strParts[0].ToUpper();
                int jacCol = jacPrefixes == null ? -1 : jacPrefixes.FindIndex(p => p == jacPrefix);
                if (jacCol < 0 || jacCol > 2) continue;   //前缀不在机型梳榜（已删梳的残留列等）⇒ 该梳不占格子

                switch (strParts[1].Substring(0, 1))
                {
                    case "1":
                        if (jacCol == 0)        //第一把贾卡
                        {
                            lblJB11.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB11.Text = mainWin.jacBasicPatternInfo.JB11;
                            ControlLBLTEXTJBVisable(lblJB11, JB11);
                            ControlJB1Visable(true);
                        }
                        else if (jacCol == 1)   //第二把贾卡
                        {
                            lblJB21.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB21.Text = mainWin.jacBasicPatternInfo.JB21;
                            ControlLBLTEXTJBVisable(lblJB21, JB21);
                            ControlJB2Visable(true);
                        }
                        else if (jacCol == 2)   //第三把贾卡
                        {
                            lblJB31.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB31.Text = mainWin.jacBasicPatternInfo.JB31;
                            ControlLBLTEXTJBVisable(lblJB31, JB31);
                            ControlJB3Visable(true);
                        }
                        break;

                    case "2":
                        if (jacCol == 0)        //第一把贾卡
                        {
                            lblJB12.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB12.Text = mainWin.jacBasicPatternInfo.JB12;
                            ControlLBLTEXTJBVisable(lblJB12, JB12);
                        }
                        else if (jacCol == 1)   //第二把贾卡
                        {
                            lblJB22.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB22.Text = mainWin.jacBasicPatternInfo.JB22;
                            ControlLBLTEXTJBVisable(lblJB22, JB22);
                        }
                        else if (jacCol == 2)   //第三把贾卡
                        {
                            lblJB32.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB32.Text = mainWin.jacBasicPatternInfo.JB32;
                            ControlLBLTEXTJBVisable(lblJB32, JB32);
                        }
                        break;
#if ENABLE_SGW
                    case "3":
                        if (mainWin.machine.MachineName.EndsWith("_T")) 
                        { 
                            // 「使用=0」的 .3 梳、或机型里根本没有 .3 梳 ⇒ 不点亮这一格：该把贾卡只走 H↔T 两态。
                            // 判据与 IsCurJacThirdStationUsable / BasicPatternSignalWin.IsThirdStationUsable 的 Usage != 0 同源。
                            if (!enabledThirdStations.Contains(jacPrefix + "." + strParts[1].Substring(0, 1))) break;
                            if (jacCol == 0)        //第一把贾卡
                            {
                                lblJB13.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                                JB13.Text = mainWin.jacBasicPatternInfo.JB13;
                                ControlLBLTEXTJBVisable(lblJB13, JB13);
                            }
                            else if (jacCol == 1)   //第二把贾卡
                            {
                                lblJB23.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                                JB23.Text = mainWin.jacBasicPatternInfo.JB23;
                                ControlLBLTEXTJBVisable(lblJB23, JB23);
                            }
                            else if (jacCol == 2)   //第三把贾卡
                            {
                                lblJB33.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                                JB33.Text = mainWin.jacBasicPatternInfo.JB33;
                                ControlLBLTEXTJBVisable(lblJB33, JB33);
                            } 
                        }
                        break;
#endif
                    default:
                        break;
                }
            }
#if ENABLE_SGW
            // 【第三工位兜底点亮】上面的循环只认 combPaths，而 GetBasicCombPath 的口径是“链块为空＝这根梳还没有基础
            // 垫纱数码，不进 combPaths”（MainWindow L9138，2026-11-04 崩溃修复刻意为之）。新建三工位机型时库里没有该
            // 机型的行，InitBasicPatternInfo 退到默认模板（Id 1..4，双工位时代造的），JB13/JB23/JB33 出厂就是 NULL，
            // 于是循环永远遇不到 JBn.3 → 那一行保持 XAML 默认 Collapsed → 而这三格恰恰是唯一能补填第三工位链块的地方：
            // 空 ⇒ 不显示 ⇒ 无处填 ⇒ 永远空，死锁（本文件 L3660 的提交校验又要求 _T 机型至少填一把第三工位，
            // 按原口径这类机型根本过不了提交）。所以这里显示判据只认机型梳名（第二段以 3 开头），与链块数据无关，
            // 与 HasThirdStationJacBar 同源；数据侧一律不动。（补注：绘图侧的列周期已改成按把取，见 MainWindow.GetJacColumnPeriod ——
            // 这把贾卡没有启用的 .3 梳就按两工位铺列，正好与这里「没启用的 .3 梳就不给格子」同一判据。）
            if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
            {
                // 槽位与循环里同口径：第 N 把贾卡（jacPrefixes[N]）只认与它同前缀的那根 .3 梳，
                // 不再按「第 N 根 .3 梳」发格子——机型里只要有哪一把贾卡没有启用的 .3 梳，序号口径就会把
                // 后一把贾卡的梳名发到前一列（实测 RDPJ6/2_T 把 JB4.3 发给了第 1 把贾卡 JB3）。
                ApplyThirdStationLabel(lblJB13, JB13, mainWin.jacBasicPatternInfo?.JB13, enabledThirdStations, jacPrefixes, 0);
                ApplyThirdStationLabel(lblJB23, JB23, mainWin.jacBasicPatternInfo?.JB23, enabledThirdStations, jacPrefixes, 1);
                ApplyThirdStationLabel(lblJB33, JB33, mainWin.jacBasicPatternInfo?.JB33, enabledThirdStations, jacPrefixes, 2);
            }
#endif
            }
            finally
            {
                _loadingJBElText = false;
            }
        }

        /// <summary>
        /// 第三工位兜底点亮：机型有「这把贾卡自己的」JBn.3 这根启用梳、但上面的循环因链块为空没点亮到这一格时，
        /// 按梳名把标签与文本框显示出来供用户补填（Text 留空即“待补填”态）。已经点亮过的格子一律不动，
        /// 避免覆盖循环里那份来自链块的真实数据。slot 是第几把贾卡（0/1/2），梳名按前缀匹配，不按 .3 梳的出现次序。
        /// </summary>
        private void ApplyThirdStationLabel(System.Windows.Controls.Label lblJB, System.Windows.Controls.TextBox txtJB,
            string chainBlock, List<string> thirdStationNames, List<string> jacPrefixes, int slot)
        {
            if (lblJB == null || txtJB == null) return;
            if (txtJB.Visibility == Visibility.Visible) return;   //循环里已按 combPaths 点亮过，保留那份值
            if (thirdStationNames == null || jacPrefixes == null) return;
            if (slot < 0 || slot >= jacPrefixes.Count) return;    //机型里没有第 slot+1 把贾卡
            // 带点比较：前缀后紧跟分隔点，JB3 不会误匹上 JB33 的梳
            string name = thirdStationNames.FirstOrDefault(n => n.StartsWith(jacPrefixes[slot] + "."));
            if (name == null) return;                             //这把贾卡没有启用的 .3 梳 ⇒ 保持隐藏，按两态走
            lblJB.Content = name;
            txtJB.Text = chainBlock ?? "";
            ControlLBLTEXTJBVisable(lblJB, txtJB);
        }

        /// <summary>
        /// 滚动条
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var scrollviewer = (ScrollViewer)sender;

            if (scrollviewer == null) return;

            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                // 按下ctrl键垂直滚动
                var newOffset = scrollviewer.VerticalOffset - (e.Delta * 0.3);
                newOffset = Math.Max(0, Math.Min(newOffset, scrollviewer.ScrollableHeight));
                scrollviewer.ScrollToVerticalOffset(newOffset);
            }
            else
            {
                // 水平滚动
                var newOffset = scrollviewer.HorizontalOffset - (e.Delta * 0.3);
                newOffset = Math.Max(0, Math.Min(newOffset, scrollviewer.ScrollableWidth));
                scrollviewer.ScrollToHorizontalOffset(newOffset);

            }
            e.Handled = true;
        }

        /// <summary>
        /// 按下标取对拉设置，越界一律当 (false,false)：调用方（构造函数与模板切换处）固定读 [0][1][2]，
        /// 而 crosspull_list 的内容来自库里那行的 CrossPull 文本，格式不全时条数会不足。
        /// </summary>
        private static (bool, bool) GetCrosspullAt(List<(bool, bool)> list, int index)
        {
            if (list == null || index < 0 || index >= list.Count) return (false, false);
            return list[index];
        }

        /// <summary>
        /// 按下标取「第 jacIdx 把贾卡第 slot 个针床是否左右取反」，缺项一律返回 false（不取反）。
        /// HTinverse_list 的长度是数据派生量而非把数×2：GetBasicCombPath 每遍历到一根贾卡梳只 Add 一条，
        /// 只有提点工艺才 Add 两条（MainWindow L10959-10964），而非提点机型按 jacIdx*2+1 读就会越界。
        /// 主窗口自己读同一张表时也先判 Count（L12037），此处与它同口径；默认 false 与出厂不取反一致。
        /// </summary>
        private bool GetHTinverseAt(int jacIdx, int slot = 0)
        {
            var list = mainWin?.HTinverse_list;
            if (list == null) return false;
            int index = jacIdx * 2 + slot;
            if (index < 0 || index >= list.Count) return false;
            return list[index];
        }

        /// <summary>
        /// 按下标取某条基本组织记录的裸 RT，缺项返回 0（经 Array.IndexOf(RTRange,·) 得 2，即不过渡）。
        /// GetOrgCodeFromColor 找不到时返回 -1，而调用点只在 odd/even 的 OffCode 非空时才补 Add 并回写序号：
        /// 新建机型库里该格为空时序号就停在 -1，直接读 OrgCode[-1] 必抛。第三纵列的三处更硬——只把序号
        /// 置成 Count-1 而不 Add（见 InitGuiThree 里 orgCodeIndex 的取值），空表时同样是 -1。
        /// </summary>
        private int GetOrgCodeColorRt(int orgIdx)
        {
            var list = mainWin?.jacBasicPatternInfo?.OrgCode;
            if (list == null || orgIdx < 0 || orgIdx >= list.Count) return 0;
            return list[orgIdx].ColorRT;
        }

        /// <summary>
        /// 取标准色板的颜色文本。selectColorNumber.Content 是点色块时写进去的旧色号，而 standardColors
        /// 会随模板/机型切换而缩短（L869 同机制），残留色号直接下标会抛。
        /// 回退到当前选中色块的颜色，实在没有就黑，保证不抛。
        /// </summary>
        private string GetStandardColorHex(int colorIdx)
        {
            var list = mainWin?.standardColors;
            if (list != null && colorIdx >= 0 && colorIdx < list.Count) return list[colorIdx].ToString();
            return (CurrentSelectedColor?.Color ?? Colors.Black).ToString();
        }

        /// <summary>
        /// 整表回写「该纵列是否已被手改」标志。上界取 items 与标志表的公共长度：btnOk/btnCancel 会 Clear()
        /// 标志表而不清 items，InitGui 中途抛异常也会让两者条数不一致，而这些回写点都在无 try 的 UI 事件里。
        /// </summary>
        private void SetClickFlagsAll(List<bool> flags, bool value)
        {
            if (flags == null) return;
            int n = Math.Min(items?.Count ?? 0, flags.Count);
            for (int i = 0; i < n; i++) flags[i] = value;
        }

        /// <summary>
        /// 把选中记录的 OffCode 拆成字符数组，并按 HT 取反标志决定是否整体换 H/T。
        /// OffCode 为 null（第三工位出厂空值、或 GetOrgCodeFromColor 没命中给空对象）时
        /// .ToCharArray() 会抛 NRE；给空数组即可，后续 OffCodeSet 会按横列位数补 'H'。
        /// </summary>
        private char[] BuildOffCodeChars(Model.Models.OrgCodeConfigData orgCodeConfig)
        {
            string off = orgCodeConfig?.OffCode;
            if (string.IsNullOrEmpty(off)) return new char[0];
            bool inverse = mainWin.HTinverseFlag && (GetHTinverseAt(curJacIndex) || GetHTinverseAt(curJacIndex, 1));
            return (inverse ? SwapHTLinq(off) : off).ToCharArray();
        }

        /// <summary>
        /// 清空所有贾卡的垫纱路径（改基本组织后必须重建）。原写法外层借 basicImages.Length、内层写死 6 条，
        /// 而 JacCombCanvasAll 是 [JAC_COUNT] 的数组（2/4/6 随编译开关）、每行又是 L22325 才 new 出来的集合，
        /// 行数不保证有 6（MainWindow L29205 读它时就先判 Count）。改成按各自实际长度走，越界路径整体消失。
        /// </summary>
        private void InvalidateAllJacCombCanvas()
        {
            var all = mainWin?.JacCombCanvasAll;
            if (all == null) return;
            for (int jacnum = 0; jacnum < all.Length; jacnum++)
            {
                var row = all[jacnum];
                if (row == null) continue;
                for (int k = 0; k < row.Count; k++) row[k] = null;
            }
        }

        /// <summary>
        /// 该机型是否有第三工位（梳名第二段以 3 开头，即 JBn.3）的贾卡梳。判据取 machine.GuideBars 的
        /// 梳名而不取基本组织字段：新建三工位机型时库里没有该机型的行，InitBasicPatternInfo 会退到默认
        /// 模板（Id 1..4，双工位时代造的），JB13/JB23/JB33 出厂就是 NULL；而这三格在 XAML 里默认
        /// Visibility=Collapsed，旧判据“字段非 null 才显示”会让它们永不显示——客户既不报错、也没地方
        /// 补填第三工位，死锁。梳名口径与 GetJB_ELText 的 Split('.')[1] 取法一致，不另开一套命名约定。
        /// </summary>
        private bool HasThirdStationJacBar()
        {
            var bars = mainWin.machine?.GuideBars;
            if (bars == null) return false;
            foreach (var g in bars)
            {
                string n = g?.GuideBarName?.ToUpper();
                if (n == null || !n.StartsWith("JB")) continue;
                string[] parts = n.Split('.');
                if (parts.Length < 2 || parts[1].Length == 0) continue;
                if (parts[1][0] == '3') return true;
            }
            return false;
        }

        /// <summary>
        /// 当前选中贾卡（curJacIndex）是否拥有可用的第三工位：取该把贾卡在 UI 上展示的 JBX.3 梳名
        /// （curJacIndex 0/1/2 → lblJB13/23/33.Content），到机型梳榜表里查这根梳，存在且「使用」≠ 0 才算可用。
        /// 判据与 BasicPatternSignalWin.IsThirdStationUsable 完全一致（同名口径 + Usage != 0），
        /// 用于把 OffCode_MouseLeftButtonDown 的三态/两态门控从旧的「链块非空（curJacXThree != ""）」
        /// 改成「第三工位梳是否启用」：JBX.3 使用=0 时该把贾卡只走 H↔T 两态，不出现 T1/T2。
        /// </summary>
        private bool IsCurJacThirdStationUsable()
        {
            if (mainWin.machine?.MachineName?.EndsWith("_T") != true)
                return false;                     // 非 _T 机型不进化面三态分支
            var bars = mainWin.machine?.GuideBars;
            if (bars == null) return false;
            string combName = curJacIndex == 0 ? lblJB13?.Content?.ToString()
                            : curJacIndex == 1 ? lblJB23?.Content?.ToString()
                            : curJacIndex == 2 ? lblJB33?.Content?.ToString()
                            : null;
            if (string.IsNullOrEmpty(combName))
                return false;                     // 没拿到 JBX.3 梳名 ⇒ 无第三工位
            string key = combName.ToUpper().Replace('-', '.');
            foreach (var b in bars)
            {
                string name = b?.GuideBarName?.ToUpper()?.Replace('-', '.');
                if (name == key)
                    return b.Usage != 0;
            }
            return false;                         // 未找到 JBX.3 ⇒ 没有第三工位
        }

        private void ControlJB1Visable(bool enable)
        {
            if (enable == true)
            {
                lblDirJB12.Visibility = Visibility.Visible;
                RBR_Front_12.Visibility = Visibility.Visible;
                RBR_Back_12.Visibility = Visibility.Visible;
                orgInfo1.Visibility = Visibility.Visible;
                if (mainWin.needleBedNum != 1)
                    RBR_Back_12.IsEnabled = true;
            }
            else
            {
                lblJB11.Visibility = Visibility.Hidden;
                lblJB12.Visibility = Visibility.Hidden;
                lblDirJB12.Visibility = Visibility.Hidden;
                JB11.Visibility = Visibility.Hidden;
                JB12.Visibility = Visibility.Hidden;
                RBR_Front_12.Visibility = Visibility.Hidden;
                RBR_Back_12.Visibility = Visibility.Hidden;
                orgInfo1.Visibility = Visibility.Hidden;
#if ENABLE_SGW
                if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                {
                    lblJB13.Visibility = Visibility.Collapsed;
                    JB13.Visibility = Visibility.Collapsed;
                }
#endif
            }
        }
        private void ControlJB2Visable(bool enable)
        {
            if (enable == true)
            {
                lblDirJB22.Visibility = Visibility.Visible;
                RBR_Front_22.Visibility = Visibility.Visible;
                RBR_Back_22.Visibility = Visibility.Visible;
                orgInfo2.Visibility = Visibility.Visible;
                if (mainWin.needleBedNum != 1)
                    RBR_Back_22.IsEnabled = true;
            }
            else
            {
                lblJB21.Visibility = Visibility.Hidden;
                lblJB22.Visibility = Visibility.Hidden;
                lblDirJB22.Visibility = Visibility.Hidden;
                JB21.Visibility = Visibility.Hidden;
                JB22.Visibility = Visibility.Hidden;
                RBR_Front_22.Visibility = Visibility.Hidden;
                RBR_Back_22.Visibility = Visibility.Hidden;
                orgInfo2.Visibility = Visibility.Hidden;
#if ENABLE_SGW
                if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                {
                    lblJB23.Visibility = Visibility.Collapsed;
                    JB23.Visibility = Visibility.Collapsed;
                }
#endif
            }
        }
        private void ControlJB3Visable(bool enable)
        {
            if (enable == true)
            {
                lblDirJB32.Visibility = Visibility.Visible;
                RBR_Front_32.Visibility = Visibility.Visible;
                RBR_Back_32.Visibility = Visibility.Visible;
                orgInfo3.Visibility = Visibility.Visible;
                if (mainWin.needleBedNum != 1)
                    RBR_Back_32.IsEnabled = true;
            }
            else
            {
                lblJB31.Visibility = Visibility.Hidden;
                lblJB32.Visibility = Visibility.Hidden;
                lblDirJB32.Visibility = Visibility.Hidden;
                JB31.Visibility = Visibility.Hidden;
                JB32.Visibility = Visibility.Hidden;
                RBR_Front_32.Visibility = Visibility.Hidden;
                RBR_Back_32.Visibility = Visibility.Hidden;
                orgInfo3.Visibility = Visibility.Hidden;
#if ENABLE_SGW
                if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                {
                    lblJB33.Visibility = Visibility.Collapsed;
                    JB33.Visibility = Visibility.Collapsed;
                }
#endif
            }
        }
        private void ControlLBLTEXTJBVisable(System.Windows.Controls.Label lblJB, System.Windows.Controls.TextBox txtJB)
        {
            lblJB.Visibility = Visibility.Visible;
            txtJB.Visibility = Visibility.Visible;
        }
        private void CreateCommand()
        {
            RoutedCommand winESC = new RoutedCommand();
            winESC.InputGestures.Add(new KeyGesture(Key.Escape));

            CommandBindings.Add(new CommandBinding(winESC, Window_Close));
        }
		private void Window_Close(object sender, EventArgs e)
        {
            ControlJB1Visable(false);
            ControlJB2Visable(false);
            ControlJB3Visable(false);
            mainWin.crosspull_list = new List<(bool, bool)>
            {
                ((bool)RBR_Front_12.IsChecked,(bool)RBR_Back_12.IsChecked),
                ((bool)RBR_Front_22.IsChecked,(bool)RBR_Back_22.IsChecked),
                ((bool)RBR_Front_32.IsChecked,(bool)RBR_Back_32.IsChecked)
            };
            this.Close();
        }

        public Color GetPixelColor(WriteableBitmap writeableBitmap, int x, int y)
        {
            if (writeableBitmap == null)
            {
                throw new ArgumentNullException(nameof(writeableBitmap));
            }

            if (x < 0 || x >= writeableBitmap.PixelWidth || y < 0 || y >= writeableBitmap.PixelHeight)
            {
                throw new ArgumentOutOfRangeException("x or y", "Coordinates are outside the bounds of the WriteableBitmap.");
            }

            int pixelIndex = (y * writeableBitmap.PixelWidth + x) * (writeableBitmap.Format.BitsPerPixel / 8);
            byte[] pixelData = new byte[4];
            writeableBitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixelData, 4, 0);

            // 假设像素格式为BGRA32
            return Color.FromArgb(pixelData[3], pixelData[2], pixelData[1], pixelData[0]);
        }
        
        /// <summary>
        /// 根据颜色获取对应的贾卡列表
        /// </summary>
        public int[] GetJacIndexArrayByColor(Color targetColor)
        {
            HashSet<int> jacBar = new HashSet<int>();
            // 安全访问字典，避免KeyNotFoundException 
            if (DicColors.TryGetValue(targetColor, out jacBar))
            {
                // 将HashSet<int>转换为数组 
                return jacBar.ToArray();
            }
            // 若颜色不存在，返回空数组（而非null）
            return Array.Empty<int>();
        }

        public int GetColorIndexFromColor(Color color)
        {
            int colorIndex = 0;

            foreach (var stdColor in mainWin.standardColors)
            {
                if (stdColor == color) break;       //按照顺序找到color后，colorIndex+1即为色号
                colorIndex++;
                //Debug.Print("colorIndex=" + colorIndex);
            }
            return colorIndex;
        }
        private Border beforeBorderObj { get; set; }
        //绘制整个基本组织垫纱图
        //同一次 InitGui 内只提示一次：外层按色号、内层按贾卡逐把校验，同一处缺数据会在每个色号上
        //再弹一遍，用户要连点 N 次“确定”才进得去。收口成一次，并指名是哪一把贾卡、去哪儿补。
        private bool _jacElWarned;
        private void WarnJacElMissing(int barNo)
        {
            if (_jacElWarned) return;
            _jacElWarned = true;
            MessageBox.Show(string.Format((string)Application.Current.FindResource("JacELIsNullBar"), barNo),
                (string)Application.Current.FindResource("Error"),
                MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private void InitGui(JacBasicPatternData jacBasicPatternInfo)
        {
            _jacElWarned = false;   //每轮重建重置：一次操作最多弹一次
            if (DicColors.Keys.Count == 0)
                return;      //文本框初始化不执行
            //初始化界面
            items = new List<BorderItem>();
            clickOddButtonFlag_list = new List<bool>();
            clickEvenButtonFlag_list = new List<bool>();
            //读取图中色号
            var colorCode = new List<System.Windows.Media.Color>();
            int index = 0;      //记录items个数
            orgInfo1Number = 0; orgInfo2Number = 0; orgInfo3Number = 0;
            // 奇偶纵列H/T单独设置
            if (mainWin.oddEvenIndependentFlag || mainWin.jac1EL_oppositeFlag
    			|| mainWin.jac2EL_oppositeFlag || mainWin.jac3EL_oppositeFlag)
            {
                Independent.IsChecked = true;
                mainWin.oddEvenIndependentFlag = true;
            }
            else
            {
                Independent.IsChecked = false;
                mainWin.oddEvenIndependentFlag = false;
            }
            //按颜色设置RT值
            if (mainWin.RTbyColorFlag)
                RT_color.IsChecked = true;
            else
                RT_color.IsChecked = false;
            //设置HT反向标志位
            if (mainWin.HTinverseFlag)
                HT_inverse.IsChecked = true;
            else
                HT_inverse.IsChecked = false;

            foreach (var color in DicColors.Keys)
            {
                int colorIndex = mainWin.standardColors.IndexOf(color);
                // 当前颜色所在的贾卡位图/提点工艺有2个位图
                int[] jacIndex = GetJacIndexArrayByColor(color);
                int[] PTNMODELJacIndex = GetJacIndexArrayByColor(color);
                if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                {
                    for (int j = 0; j < jacIndex.Length; j++)
                    {
                        jacIndex[j] = jacIndex[j] / 2;
                    }
                }
                //根据当前色号 建立 基本组织显示信息(与DataTemplate数据绑定)，i为累计id
                items.Add(new BorderItem());
                items[index].RectangleColor = mainWin.standardColors[colorIndex].ToString();
                items[index].ColorIndex = colorIndex;
                // 根据上面Flag Value设置panel width
                if (mainWin.oddEvenIndependentFlag)
                {
                    items[index].PanelWidth = 250;
                    items[index].OddNeedleVisibility = Visibility.Visible;
                    items[index].EvenNeedleVisibility = Visibility.Visible;
#if ENABLE_SGW
                    if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                        {
                            items[index].PanelWidth = 375;
                            items[index].ThreeNeedleVisibility = Visibility.Visible;
                        }
#endif
                }
                else
                {
                    items[index].PanelWidth = 125;
                    items[index].OddNeedleVisibility = Visibility.Hidden;
                    items[index].EvenNeedleVisibility = Visibility.Hidden;
                }
                //按颜色设置RT值
                if (mainWin.RTbyColorFlag)
                {
                    items[index].OddNeedleAlignment = "Left";
                    items[index].OddRTVisibility = Visibility.Visible;
                    items[index].ComboOddRTVisibility = Visibility.Visible;
                    items[index].EvenNeedleAlignment = "Left";
                    items[index].EvenRTVisibility = Visibility.Visible;
                    items[index].ComboEvenRTVisibility = Visibility.Visible;
#if ENABLE_SGW
                    if (mainWin.machine.MachineName.EndsWith("_T")) 
                    {
                        items[index].ThreeRTVisibility = Visibility.Visible;
                        items[index].ComboThreeRTVisibility = Visibility.Visible;
                    }
#endif
                }
                else
                {
                    items[index].OddNeedleAlignment = "Center";
                    items[index].OddRTVisibility = Visibility.Hidden;
                    items[index].ComboOddRTVisibility = Visibility.Hidden;
                    items[index].EvenNeedleAlignment = "Center";
                    items[index].EvenRTVisibility = Visibility.Hidden;
                    items[index].ComboEvenRTVisibility = Visibility.Hidden;
                }

                
                // 遍历每个贾卡
                for (int j = 0; j < jacIndex.Length; j++)
                {
                    
                    
#if ENABLE_SGW
                    if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                    {
                        InitGuiThree(j, jacIndex, colorIndex, jacBasicPatternInfo, index, PTNMODELJacIndex);
                    }
                    else
#endif
                    {
                        InitGuiTwo(j, jacIndex, colorIndex, jacBasicPatternInfo, index, PTNMODELJacIndex);
                    }
                }
                //各颜色块工艺显示
                items[index].Jk1 = (mainWin.jacBarNum >= 1 ? Visibility.Visible : Visibility.Hidden);
                items[index].Jk2 = (mainWin.jacBarNum >= 2 ? Visibility.Visible : Visibility.Hidden);
                items[index].Jk3 = (mainWin.jacBarNum >= 3 ? Visibility.Visible : Visibility.Hidden);
                //偶数纵列
                if (mainWin.oddEvenIndependentFlag || mainWin.jac1EL_oppositeFlag
                    || mainWin.jac2EL_oppositeFlag || mainWin.jac3EL_oppositeFlag)
                {
                    items[index].Jk12 = (mainWin.jacBarNum >= 1 ? Visibility.Visible : Visibility.Hidden);
                    items[index].Jk22 = (mainWin.jacBarNum >= 2 ? Visibility.Visible : Visibility.Hidden);
                    items[index].Jk32 = (mainWin.jacBarNum >= 3 ? Visibility.Visible : Visibility.Hidden);
#if ENABLE_SGW
                    if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                    {
                        items[index].Jk13 = (mainWin.jacBarNum >= 1 ? Visibility.Visible : Visibility.Hidden);
                        items[index].Jk23 = (mainWin.jacBarNum >= 2 ? Visibility.Visible : Visibility.Hidden);
                        items[index].Jk33 = (mainWin.jacBarNum >= 3 ? Visibility.Visible : Visibility.Hidden);
                    }
#endif
                }
                if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                {
                    items[index].Jk1B = (mainWin.jacBarNum >= 1 ? Visibility.Visible : Visibility.Hidden);
                    items[index].Jk2B = (mainWin.jacBarNum >= 2 ? Visibility.Visible : Visibility.Hidden);
                    items[index].Jk3B = (mainWin.jacBarNum >= 3 ? Visibility.Visible : Visibility.Hidden);
                    items[index].Jk12B = (mainWin.jacBarNum >= 1 ? Visibility.Visible : Visibility.Hidden);
                    items[index].Jk22B = (mainWin.jacBarNum >= 2 ? Visibility.Visible : Visibility.Hidden);
                    items[index].Jk32B = (mainWin.jacBarNum >= 3 ? Visibility.Visible : Visibility.Hidden);
#if ENABLE_SGW
                    if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                    {
                        items[index].Jk13B = (mainWin.jacBarNum >= 1 ? Visibility.Visible : Visibility.Hidden);
                        items[index].Jk23B = (mainWin.jacBarNum >= 2 ? Visibility.Visible : Visibility.Hidden);
                        items[index].Jk33B = (mainWin.jacBarNum >= 3 ? Visibility.Visible : Visibility.Hidden);
                    }
#endif
                }
                clickOddButtonFlag_list.Add(true);
                clickEvenButtonFlag_list.Add(true);

                index++;
            }
            orgInfo1.Content = (string)Application.Current.FindResource("OrgInfoJac1") + orgInfo1Number.ToString();
            orgInfo2.Content = (string)Application.Current.FindResource("OrgInfoJac2") + orgInfo2Number.ToString();
            orgInfo3.Content = (string)Application.Current.FindResource("OrgInfoJac3") + orgInfo3Number.ToString();
            // 绑定数据源
            jacBP.ItemsSource = items;
            //重建后把“灰色选中框”涂回新容器：边框不是状态，是 Image_MouseDown 涂在模板 Border 上的一次性视觉，
            //ItemsSource 一换旧容器连同 beforeBorderObj 一起作废，于是点色号标题/“更新”/改 JB 文本/改 RT 等任何
            //触发整页重建的动作后框会凭空消失（用户 2026-11-11 规格：不该消失）。挂在 ItemsSource 之后⇒全部重建路径一并生效。
            //必须延后到 ContextIdle：新容器此刻还没生成，布局(LayoutManager)排在 Loaded 优先级，得等它跑完才有可视树可走。
            Dispatcher.BeginInvoke(new System.Action(RestoreSelectionBorder), System.Windows.Threading.DispatcherPriority.ContextIdle);
            LoadJacRtFromMachine();
            mainWin.loadBasicPatternInfosFlag = true;
        }

        // 收集 machine.GuideBars 中贾卡梳栉前缀（按出现顺序去重，如 JB1/JB2/JB3）
        private List<string> CollectJacPrefixes()
        {
            var result = new List<string>();
            var bars = mainWin.machine?.GuideBars;
            if (bars == null)
                return result;
            foreach (var b in bars)
            {
                if (b == null)
                    continue;
                string name = b.GuideBarName?.ToUpper();
                if (string.IsNullOrEmpty(name) || !name.StartsWith("JB"))
                    continue;
                int dot = name.IndexOf('.');
                if (dot <= 2)
                    continue;
                string prefix = name.Substring(0, dot);
                if (!result.Contains(prefix))
                    result.Add(prefix);
            }
            return result;
        }

        // 收集机型里「启用中的第三工位梳」名单（JB 开头、第二段以 3 开头且使用 ≠ 0），按梳榜出现顺序去重，元素形如 "JB4.3"。
        // 口径与 IsCurJacThirdStationUsable / BasicPatternSignalWin.IsThirdStationUsable 一致：Usage != 0 才算这一格该显示；
        // 使用=0 的 .3 梳（实测 RDPJ6/2_T 的 JB3.3）不进名单，第 1 把贾卡那一格就保持隐藏、只走 H↔T 两态。
        // 横线惯例名(JB4-3)一并还原成点，与 CollectJacPrefixes 的返回口径同为「前缀.工位号」。
        private List<string> CollectEnabledThirdStationNames()
        {
            var result = new List<string>();
            var bars = mainWin.machine?.GuideBars;
            if (bars == null)
                return result;
            foreach (var b in bars)
            {
                if (b == null || b.Usage == 0)
                    continue;
                string name = b.GuideBarName?.ToUpper()?.Replace('-', '.');
                if (string.IsNullOrEmpty(name) || !name.StartsWith("JB"))
                    continue;
                string[] parts = name.Split('.');
                if (parts.Length < 2 || parts[1].Length == 0 || parts[1][0] != '3')
                    continue;
                string thirdName = parts[0] + "." + parts[1].Substring(0, 1);
                if (!result.Contains(thirdName))
                    result.Add(thirdName);
            }
            return result;
        }

        // 取第 groupIdx 个贾卡组指定针床梳的裸 RT：back=false→JBn.1(前床)，true→JBn.2(后床)。
        // 提点若无 .2 记录则回退 .1；找不到返回 0。
        private int GetJacBedRt(List<string> prefixes, int groupIdx, bool back)
        {
            var bars = mainWin.machine?.GuideBars;
            if (bars == null || groupIdx >= prefixes.Count)
                return 0;
            string key = prefixes[groupIdx] + (back ? ".2" : ".1");
            foreach (var b in bars)
                if (b.GuideBarName?.ToUpper() == key)
                    return b.RT;
            if (back)
            {
                string key1 = prefixes[groupIdx] + ".1";
                foreach (var b in bars)
                    if (b.GuideBarName?.ToUpper() == key1)
                        return b.RT;
            }
            return 0;
        }

        // RT 裸值(-2..2) → ComboBox SelectedIndex(0..4)，越界钳位。
        private static int RtToSelIdx(int rt)
        {
            int idx = rt + 2;
            if (idx < 0) idx = 0;
            if (idx > 4) idx = 4;
            return idx;
        }

        // 从机型梳栉参数回填每组贾卡的前/后针床RT到下拉框；后针床控件仅提点工艺可见；勾选“按颜色设置RT”时置灰
        private void LoadJacRtFromMachine()
        {
            var bars = mainWin.machine?.GuideBars;
            var prefixes = CollectJacPrefixes();
            bool tiDian = mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM;
            StackPanel[] grps = { FindName("rtGrp1") as StackPanel, FindName("rtGrp2") as StackPanel, FindName("rtGrp3") as StackPanel };
            ComboBox[] combosF = { FindName("comboJac1RT") as ComboBox, FindName("comboJac2RT") as ComboBox, FindName("comboJac3RT") as ComboBox };
            ComboBox[] combosB = { FindName("comboJac1RTb") as ComboBox, FindName("comboJac2RTb") as ComboBox, FindName("comboJac3RTb") as ComboBox };
            FrameworkElement[] lblF = { FindName("lblJac1RTf") as FrameworkElement, FindName("lblJac2RTf") as FrameworkElement, FindName("lblJac3RTf") as FrameworkElement };
            FrameworkElement[] lblB = { FindName("lblJac1RTb") as FrameworkElement, FindName("lblJac2RTb") as FrameworkElement, FindName("lblJac3RTb") as FrameworkElement };
            bool editable = !mainWin.RTbyColorFlag;
            Visibility backVis = tiDian ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < grps.Length; i++)
            {
                if (grps[i] == null || combosF[i] == null)
                    continue;
                if (bars == null || i >= prefixes.Count)
                {
                    grps[i].Visibility = Visibility.Collapsed;
                    continue;
                }
                grps[i].Visibility = Visibility.Visible;
                grps[i].IsEnabled = editable;
                grps[i].Opacity = editable ? 1.0 : 0.4;
                combosF[i].SelectedIndex = RtToSelIdx(GetJacBedRt(prefixes, i, false));
                if (combosB[i] != null)
                {
                    combosB[i].Visibility = backVis;
                    if (tiDian)
                        combosB[i].SelectedIndex = RtToSelIdx(GetJacBedRt(prefixes, i, true));
                }
                if (lblF[i] != null) lblF[i].Visibility = backVis;
                if (lblB[i] != null) lblB[i].Visibility = backVis;
            }
        }

        // 将下拉框RT写回梳栉：提点工艺前下拉→JBn.1、后下拉→JBn.2（前后独立）；非提点仍把本组所有 JBn.* 写同值
        private void SaveJacRtToMachine()
        {
            var bars = mainWin.machine?.GuideBars;
            if (bars == null)
                return;
            var prefixes = CollectJacPrefixes();
            bool tiDian = mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM;
            ComboBox[] combosF = { FindName("comboJac1RT") as ComboBox, FindName("comboJac2RT") as ComboBox, FindName("comboJac3RT") as ComboBox };
            ComboBox[] combosB = { FindName("comboJac1RTb") as ComboBox, FindName("comboJac2RTb") as ComboBox, FindName("comboJac3RTb") as ComboBox };
            for (int i = 0; i < prefixes.Count && i < combosF.Length; i++)
            {
                if (combosF[i] == null || combosF[i].SelectedIndex < 0)
                    continue;
                int rtF = combosF[i].SelectedIndex - 2;
                int rtB = (tiDian && combosB[i] != null && combosB[i].SelectedIndex >= 0) ? combosB[i].SelectedIndex - 2 : rtF;
                string p = prefixes[i] + ".";
                foreach (var b in bars)
                {
                    string name = b.GuideBarName?.ToUpper();
                    if (string.IsNullOrEmpty(name) || !name.StartsWith(p))
                        continue;
                    if (tiDian)
                    {
                        if (name.EndsWith(".2"))
                            b.RT = rtB;          // 后针床
                        else
                            b.RT = rtF;          // 前针床 .1（及 .3 等回退前床）
                    }
                    else
                        b.RT = rtF;              // 非提点：整组同值
                }
            }
        }

        private void InitGuiTwo(int j, int[] jacIndex,int colorIndex, JacBasicPatternData jacBasicPatternInfo,int index, int[] PTNMODELJacIndex)
        {
            OrgCodeConfigData orgCodeConfig;
            OrgCodeConfigData odd_orgCodeConfig;
            string offStr_odd = string.Empty;      //奇JB?.1
            string offStr = string.Empty;      //偶JB?.2
            string offStr_fBed_odd = string.Empty;
            string offStr_bBed_odd = string.Empty;
            string offStr_fBed = string.Empty;
            string offStr_bBed = string.Empty;
            switch (jacIndex[j])          //当前第几把贾卡  (int)colorInJk[j]
            {
                case 0:
                    if (JB11.Text.Trim() == "" || JB12.Text.Trim() == "")
                    {
                        WarnJacElMissing(jacIndex[j] + 1);
                        break;
                    }

                    if (JB11.Text.Trim() != JB12.Text.Trim() || mainWin.oddEvenIndependentFlag)
                    {
                        //获取每一个颜色的odd_orgCodeConfig.OffCode，获取奇数纵列
                        orgCodeIndex_odd = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 1, out odd_orgCodeConfig);
                        if (orgCodeIndex_odd == -1)
                        {
                            if (odd_orgCodeConfig.OffCode != null)      //奇数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(odd_orgCodeConfig);
                                orgCodeIndex_odd = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr_odd = DowithCombString(PreviewOffCode(odd_orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 0), JB11.Text.Trim());
                        ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK1 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK1B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK1 = ClsSimulation2D.Simulation2DDrawToImg(offStr_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(j));
                        }
                        if (mainWin.RTbyColorFlag && mainWin.jacBasicPatternInfo?.OrgCode.Count> 0)
                        {
                            items[index].OddRTValue = Array.IndexOf(RTRange, mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex_odd].ColorRT);
                        }
                        //获取每一个颜色的orgCodeConfig.OffCode，获取偶数纵列
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 0, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //偶数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 0), JB12.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK12 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK12B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK12 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                        if (mainWin.RTbyColorFlag && mainWin.jacBasicPatternInfo?.OrgCode.Count> 0)
                        {
                            items[index].EvenRTValue = Array.IndexOf(RTRange, mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex].ColorRT);
                        }
                    }
                    else
                    {
                        //获取每一个颜色的orgCodeConfig.OffCode，获取全针
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 2, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //全针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }
                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 0), JB11.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);
                        if (mainWin.RTbyColorFlag)
                        {
                            items[index].OddRTValue = Array.IndexOf(RTRange, GetOrgCodeColorRt(orgCodeIndex));
                        }
                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK1 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK1B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK1 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                    }
                    items[index].JacIndex = 0;
                    orgInfo1Number++;

                    break;

                case 1:
                    if (JB21.Text.Trim() == "" || JB22.Text.Trim() == "")
                    {
                        WarnJacElMissing(jacIndex[j] + 1);
                        break;
                    }

                    if (JB21.Text.Trim() != JB22.Text.Trim() || mainWin.oddEvenIndependentFlag)
                    {
                        //获取每一个颜色的odd_orgCodeConfig.OffCode，获取奇数纵列
                        orgCodeIndex_odd = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 1, out odd_orgCodeConfig);
                        if (orgCodeIndex_odd == -1)
                        {
                            if (odd_orgCodeConfig.OffCode != null)      //奇数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(odd_orgCodeConfig);
                                orgCodeIndex_odd = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr_odd = DowithCombString(PreviewOffCode(odd_orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 1), JB21.Text.Trim());
                        ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK2 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed_odd, w1, w2,
                                    h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK2B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed_odd, w1, w2,
                                    h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK2 = ClsSimulation2D.Simulation2DDrawToImg(offStr_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }

                        //获取每一个颜色的orgCodeConfig.OffCode，获取偶数纵列
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 0, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //偶数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 1), JB22.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK22 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK22B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK22 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                    }
                    else
                    {
                        //获取每一个颜色的orgCodeConfig.OffCode，获取全针
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 2, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //全针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 1), JB21.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK2 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK2B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK2 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                    }
                    items[index].JacIndex = 1;
                    orgInfo2Number++;

                    break;

                case 2:
                    if (JB31.Text.Trim() == "" || JB32.Text.Trim() == "")
                    {
                        WarnJacElMissing(jacIndex[j] + 1);
                        break;
                    }

                    if (JB31.Text.Trim() != JB32.Text.Trim() || mainWin.oddEvenIndependentFlag)
                    {
                        //获取每一个颜色的odd_orgCodeConfig.OffCode，获取奇数纵列
                        orgCodeIndex_odd = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 1, out odd_orgCodeConfig);
                        if (orgCodeIndex_odd == -1)
                        {
                            if (odd_orgCodeConfig.OffCode != null)      //奇数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(odd_orgCodeConfig);
                                orgCodeIndex_odd = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr_odd = DowithCombString(PreviewOffCode(odd_orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 2), JB31.Text.Trim());
                        ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK3 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK3B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK3 = ClsSimulation2D.Simulation2DDrawToImg(offStr_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }

                        //获取每一个颜色的orgCodeConfig.OffCode，获取偶数纵列
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 0, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //偶数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 2), JB32.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK32 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK32B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK32 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                    }
                    else
                    {
                        //获取每一个颜色的orgCodeConfig.OffCode，获取全针
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 2, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //全针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 2), JB31.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK3 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK3B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK3 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                    }
                    items[index].JacIndex = 2;
                    orgInfo3Number++;

                    break;
            }
        }

        private void InitGuiThree(int j, int[] jacIndex, int colorIndex, JacBasicPatternData jacBasicPatternInfo, int index, int[] PTNMODELJacIndex)
        {
            // 三工位机台兼容两工位：_T 机型也可能只填 .1/.2 两个工位（第三工位 .3 为空，如 JB3.1/JB3.2 有值而 JB3.3 为空）。
            // 当前这把(jacIndex[j])的 .3 文本框为空时，直接委托两工位逻辑 InitGuiTwo：只校验/绘制 .1/.2，
            // 既避免因 .3 为空误报“贾卡空值(JacELIsNull)”，也跳过第三纵列绘制，行为与两工位机台保持一致。
            TextBox thirdStationBox = jacIndex[j] == 0 ? JB13 : (jacIndex[j] == 1 ? JB23 : JB33);
            if (thirdStationBox.Text.Trim() == "")
            {
                InitGuiTwo(j, jacIndex, colorIndex, jacBasicPatternInfo, index, PTNMODELJacIndex);
                return;
            }

            OrgCodeConfigData orgCodeConfig;
            OrgCodeConfigData odd_orgCodeConfig;
            string offStr_odd = string.Empty;      //奇JB?.1
            string offStr = string.Empty;      //偶JB?.2
            string offStr_fBed_odd = string.Empty;
            string offStr_bBed_odd = string.Empty;
            string offStr_fBed = string.Empty;
            string offStr_bBed = string.Empty;
            switch (jacIndex[j])          //当前第几把贾卡  (int)colorInJk[j]
            {
                case 0:
                    if (JB11.Text.Trim() == "" || JB12.Text.Trim() == "" || JB13.Text.Trim() == "")
                    {
                        WarnJacElMissing(jacIndex[j] + 1);
                        break;
                    }

                    if (JB11.Text.Trim() != JB12.Text.Trim() || JB11.Text.Trim() != JB13.Text.Trim() || JB13.Text.Trim() != JB12.Text.Trim() || mainWin.oddEvenIndependentFlag)
                    {
                        //获取每一个颜色的odd_orgCodeConfig.OffCode，获取奇数纵列
                        orgCodeIndex_odd = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 1, out odd_orgCodeConfig);
                        if (orgCodeIndex_odd == -1)
                        {
                            if (odd_orgCodeConfig.OffCode != null)      //奇数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(odd_orgCodeConfig);
                                orgCodeIndex_odd = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr_odd = DowithCombString(PreviewOffCode(odd_orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 0), JB11.Text.Trim());
                        ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK1 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK1B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK1 = ClsSimulation2D.Simulation2DDrawToImg(offStr_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(j));
                        }
                        if (mainWin.RTbyColorFlag && mainWin.jacBasicPatternInfo?.OrgCode.Count> 0)
                        {
                            items[index].OddRTValue = Array.IndexOf(RTRange, mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex_odd].ColorRT);
                        }
                        //获取每一个颜色的orgCodeConfig.OffCode，获取偶数纵列
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 0, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //偶数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 0), JB12.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK12 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK12B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK12 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                        if (mainWin.RTbyColorFlag && mainWin.jacBasicPatternInfo?.OrgCode.Count> 0)
                        {
                            items[index].EvenRTValue = Array.IndexOf(RTRange, mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex].ColorRT);
                        }
                        //获取每一个颜色的orgCodeConfig.OffCode，获取第三纵列
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 3, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //第三针
                            {
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }
                        if (mainWin.RTbyColorFlag && mainWin.jacBasicPatternInfo?.OrgCode.Count> 0)
                        {
                            items[index].ThreeRTValue = Array.IndexOf(RTRange, mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex].ColorRT);
                        }
                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 0), JB13.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);
                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            items[index].ImageSrcJK13 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            items[index].ImageSrcJK13B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK13 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }

                    }
                    else
                    {
                        //获取每一个颜色的orgCodeConfig.OffCode，获取全针
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 2, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //全针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }
                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 0), JB11.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);
                        if (mainWin.RTbyColorFlag && mainWin.jacBasicPatternInfo?.OrgCode.Count> 0)
                        {
                            items[index].OddRTValue = Array.IndexOf(RTRange, mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex].ColorRT);
                        }
                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK1 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK1B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK1 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                    }
                    items[index].JacIndex = 0;
                    orgInfo1Number++;

                    break;

                case 1:
                    if (JB21.Text.Trim() == "" || JB22.Text.Trim() == "" || JB23.Text.Trim() == "")
                    {
                        WarnJacElMissing(jacIndex[j] + 1);
                        break;
                    }

                    if (JB21.Text.Trim() != JB22.Text.Trim() || JB21.Text.Trim() != JB23.Text.Trim() || JB23.Text.Trim() != JB22.Text.Trim() || mainWin.oddEvenIndependentFlag)
                    {
                        //获取每一个颜色的odd_orgCodeConfig.OffCode，获取奇数纵列
                        orgCodeIndex_odd = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 1, out odd_orgCodeConfig);
                        if (orgCodeIndex_odd == -1)
                        {
                            if (odd_orgCodeConfig.OffCode != null)      //奇数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(odd_orgCodeConfig);
                                orgCodeIndex_odd = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr_odd = DowithCombString(PreviewOffCode(odd_orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 1), JB21.Text.Trim());
                        ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK2 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK2B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed_odd, w1, w2,
                                    h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK2 = ClsSimulation2D.Simulation2DDrawToImg(offStr_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }

                        //获取每一个颜色的orgCodeConfig.OffCode，获取偶数纵列
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 0, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //偶数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 1), JB22.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK22 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK22B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK22 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                        //获取每一个颜色的orgCodeConfig.OffCode，获取第三纵列
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 3, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //第三针
                            {
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }
                        if (mainWin.RTbyColorFlag && mainWin.jacBasicPatternInfo?.OrgCode.Count> 0)
                        {
                            items[index].ThreeRTValue = Array.IndexOf(RTRange, mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex].ColorRT);
                        }
                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 1), JB23.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);
                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            items[index].ImageSrcJK23 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            items[index].ImageSrcJK23B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK23 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                    }
                    else
                    {
                        //获取每一个颜色的orgCodeConfig.OffCode，获取全针
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 2, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //全针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 1), JB21.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK2 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK2B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK2 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                    }
                    items[index].JacIndex = 1;
                    orgInfo2Number++;

                    break;

                case 2:
                    if (JB31.Text.Trim() == "" || JB32.Text.Trim() == "" || JB33.Text.Trim() == "")
                    {
                        WarnJacElMissing(jacIndex[j] + 1);
                        break;
                    }

                    if (JB31.Text.Trim() != JB32.Text.Trim() || JB31.Text.Trim() != JB33.Text.Trim() || JB33.Text.Trim() != JB32.Text.Trim() || mainWin.oddEvenIndependentFlag)
                    {
                        //获取每一个颜色的odd_orgCodeConfig.OffCode，获取奇数纵列
                        orgCodeIndex_odd = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 1, out odd_orgCodeConfig);
                        if (orgCodeIndex_odd == -1)
                        {
                            if (odd_orgCodeConfig.OffCode != null)      //奇数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(odd_orgCodeConfig);
                                orgCodeIndex_odd = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr_odd = DowithCombString(PreviewOffCode(odd_orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 2), JB31.Text.Trim());
                        ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK3 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK3B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK3 = ClsSimulation2D.Simulation2DDrawToImg(offStr_odd, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }

                        //获取每一个颜色的orgCodeConfig.OffCode，获取偶数纵列
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 0, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //偶数针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 2), JB32.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK32 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK32B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK32 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                        //获取每一个颜色的orgCodeConfig.OffCode，获取第三纵列
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 3, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //第三针
                            {
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }
                        if (mainWin.RTbyColorFlag && mainWin.jacBasicPatternInfo?.OrgCode.Count> 0)//OneRTValue全针也记为第一
                        {
                            items[index].ThreeRTValue = Array.IndexOf(RTRange, mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex].ColorRT);
                        }
                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 2), JB33.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);
                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            items[index].ImageSrcJK33 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            items[index].ImageSrcJK33B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK33 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                    }
                    else
                    {
                        //获取每一个颜色的orgCodeConfig.OffCode，获取全针
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex[j], 2, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //全针
                            {
                                jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                                orgCodeIndex = jacBasicPatternInfo.OrgCode.Count - 1;
                            }
                        }

                        offStr = DowithCombString(PreviewOffCode(orgCodeConfig.OffCode, mainWin.HTinverseFlag, mainWin.HTinverse_list, 2), JB31.Text.Trim());
                        ParseOffStrings(offStr, out offStr_fBed, out offStr_bBed);

                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)  //提点工艺
                        {
                            if (PTNMODELJacIndex[j] % 2 == 0)
                                items[index].ImageSrcJK3 = ClsSimulation2D.Simulation2DDrawToImg(offStr_fBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                            else
                                items[index].ImageSrcJK3B = ClsSimulation2D.Simulation2DDrawToImg(offStr_bBed, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(jacIndex[j]));
                        }
                        else
                        {
                            items[index].ImageSrcJK3 = ClsSimulation2D.Simulation2DDrawToImg(offStr, w1, w2,
                                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(jacIndex[j]));
                        }
                    }
                    items[index].JacIndex = 2;
                    orgInfo3Number++;

                    break;
            }
        }

        internal static string ExpandSignalPairs(string signals)
        {
            var pairs = new char[signals.Length * 2];
            for (int i = 0; i < signals.Length; i++) pairs[2*i] = pairs[2*i+1] = signals[i];
            return new string(pairs);
        }

        internal static string PreviewOffCode(string raw, bool enabled, IList<bool> left, int group)
        {
            if (!enabled || string.IsNullOrEmpty(raw) || group < 0 || left == null) return raw;
            int first = group * 2;
            bool inverse = (first < left.Count && left[first]) || (first + 1 < left.Count && left[first + 1]);
            return inverse ? SwapHTLinq(raw) : raw;
        }

        internal static string SwapHTLinq(string input)
        {
            return new string(input.Select(c => c == 'H' ? 'T' : c == 'T' ? 'H' : c).ToArray());
        }

        /// <summary>
        /// 将input分解成offStr_fBed_odd，offStr_fBed_odd
        /// </summary>
        /// <param name="input"></param>
        /// <param name="offStr_fBed_odd"></param>
        /// <param name="offStr_bBed_odd"></param>
        public static void ParseOffStrings(string input,
                                            out string offStr_fBed_odd,
                                            out string offStr_bBed_odd)
        {
            // 验证输入格式
            if (string.IsNullOrEmpty(input))
            {
                offStr_fBed_odd = "//";
                offStr_bBed_odd = "//";
                return;
            }

            // 分割输入字符串
            string[] segments = input.Split('/');

            // 处理有效段（移除空项）
            var validSegments = segments.Where(s => !string.IsNullOrEmpty(s)).ToArray();

            // 准备结果字符串
            var frontSegments = new List<string>();
            var backSegments = new List<string>();

            // 遍历所有段
            for (int i = 0; i < validSegments.Length; i++)
            {
                // 奇数索引段添加到前床（索引0,2,4...）
                if (i % 2 == 0)
                {
                    frontSegments.Add(validSegments[i]);
                }
                // 偶数索引段添加到后床（索引1,3,5...）
                else
                {
                    backSegments.Add(validSegments[i]);
                }
            }

            // 构建结果字符串
            offStr_fBed_odd = string.Join("/", frontSegments) + "//";
            offStr_bBed_odd = string.Join("/", backSegments) + "//";
        }

        /// <summary>
        /// 当前机型档位下链块应含的 pair 数，口径与 DowithCombString 的实际消费严格对齐：
        /// 本页只在 designRowCourse==2 时打开（F=1 走信号页），OffCode 串长恒为基准 jacOutRow；
        /// 1*2(单针床) 与 2*2(双针床) 会在 DowithCombString L1967/L1977 把 OffCode 逐位翻倍
        /// （2→4、4→8），每 2 位吃 1 pair ⇒ 需求 = jacOutRow；其余排列不翻倍 ⇒ 需求 = jacOutRow/2。
        /// 旧公式恒取 jacOutRow/2，把 1*2/2*2 的正确链块（2/4 pair）判成非法并拦下应用
        /// （用户 2026-12-08 实测：1*2、JB2.1="1-0/1-2//" 被弹错卡住）。
        /// 异常值（0）按 1 兜底，只做守门参考，不反向修改任何数据。
        /// </summary>
        private int GetRequiredChainBlockPairs()
        {
            // 扩展判据与 DowithCombString L1967-1977 逐字同口径，两处必须同步改
            bool doubled =
                (mainWin.jacOutRow == 2 && mainWin.selectedLayoutType == LayoutType.OneByTwo && mainWin.needleBedNum == Global_BTYPE.BTYPE_SNB)
                || (mainWin.jacOutRow == 4 && mainWin.selectedLayoutType == LayoutType.TwoByTwo && mainWin.needleBedNum == Global_BTYPE.BTYPE_DNB);
            int pairs = doubled ? mainWin.jacOutRow : mainWin.jacOutRow / 2;
            return pairs < 1 ? 1 : pairs;
        }

        /// <summary>
        /// 贾卡链块号叠加贾卡信号后的横移数据
        /// </summary>
        /// <param name="offCode"></param>
        /// <param name="combString"></param>
        /// <returns></returns>
        private string DowithCombString(string offCode, string combString)
        {
            return DowithCombStringCore(mainWin, offCode, combString);
        }

        /// <summary>
        /// 与本页 DowithCombString 完全同口径的核心实现，仅把 mainWin 改为入参，
        /// 供「图案中的颜色」等只读窗口在不打开基本组织页的情况下复用同一链块叠加算法。
        /// </summary>
        internal static string DowithCombStringCore(MainWindow mainWin, string offCode, string combString)
        {
            // offCode/combString 都来自库里那条基本组织记录，第三工位（JBn.3）出厂就是 NULL，
            // 直接 .Replace 会抛 NRE；而本方法还被「颜色中的图案」等只读窗口复用（同命名空间），那里未必有 try 兜着。
            // 缺数据就原样返回链块，与主窗口“无链块的梳不进 combPaths”同口径。
            if (mainWin == null || string.IsNullOrEmpty(offCode) || string.IsNullOrEmpty(combString))
                return combString;
            offCode = offCode.Replace("-", "");
            string result = "";
            List<int> positions = new List<int>();

            // 解析输入的编号字符串
            string[] parts = combString.TrimEnd('/').Split('/');
            Dictionary<int, string> partDictionary = parts.Select((part, index) => new { Part = part, Index = index })
                                                          .ToDictionary(x => x.Index, x => x.Part);
            // 定义替换规则：键=原字符串，值=目标字符
            Dictionary<string, string> replaceRules = new Dictionary<string, string>
            {
                { "T1", "1" },
                { "T2", "2" },
                { "H", "0" },
                { "T", "1" },
            };
            string offCodeResult = offCode
                .Replace("T1", "1")   // 先替换长的
                .Replace("T2", "2")
                .Replace("T", "1")    // 再替换短的
                .Replace("H", "0");
            if ((mainWin.jacOutRow == 2 && mainWin.selectedLayoutType == LayoutType.OneByTwo && mainWin.needleBedNum == Global_BTYPE.BTYPE_SNB)
                || (mainWin.jacOutRow == 4 && mainWin.selectedLayoutType == LayoutType.TwoByTwo && mainWin.needleBedNum == Global_BTYPE.BTYPE_DNB))
                offCodeResult = ExpandSignalPairs(offCodeResult);
            // 遍历模式字符串，根据字符 'H' 或 'T' 调整编号HHTT,分别对应奇0H，2T偶1H,3T
            for (int i = 0; i < offCodeResult.Length; i += 2)
            {
                // 兜底：链块 pair 数不足（手改文本框等绕过 btnApply 守门的场景）时直接返回原链块，
                // 让下游按原数据处理，不再抛 KeyNotFoundException（RDPJ6/2_T 实锤崩溃点）
                if (i / 2 >= parts.Length)
                    return combString;
                string[] numberParts = partDictionary[i / 2].Split('-');
                // 链块格不是 "a-b" 形态（手改文本框漏了 '-'）时 numberParts[1] 越界；offCodeResult 长度为奇数
                // 时（最后一横列只写了半个针位）i+1 越界；非数字则 int.Parse 抛——三种都退回原链块，不让预览彻底失败。
                if (numberParts.Length < 2 || i + 1 >= offCodeResult.Length)
                    return combString;
                if (!int.TryParse(numberParts[0], out int firstBase) || !int.TryParse(numberParts[1], out int secondBase))
                    return combString;
                // 预览小图按 E14 原生 1× 绘制：OffCode(H=0/T=1) 直接叠加到基础链块，不乘机号系数（半机号也不放大，避免拉伸溢出与假重经）。
                int firstPart = firstBase + offCodeResult[i].ObjToInt();
                int secondPart = secondBase + offCodeResult[i + 1].ObjToInt();

                //if (offCode[i] == 'T' && offCode[i + 1] == 'H')
                //{
                //    firstPart++;
                //}
                //else if (offCode[i] == 'H' && offCode[i + 1] == 'T')
                //{
                //    secondPart++;
                //}
                //else if (offCode[i] == 'T' && offCode[i + 1] == 'T')
                //{
                //    firstPart++;
                //    secondPart++;
                //}
                partDictionary[i / 2] = $"{firstPart}-{secondPart}";
            }
            // 构建新的编号字符串
            result = string.Join("/", partDictionary.Values) + "/";
            return result;
        }

        /// <summary>
        /// 点击H/T更新基本组织数据
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OffCode_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            System.Windows.Controls.Label label = (System.Windows.Controls.Label)sender;
            string offCode = string.Empty;
            string offString = string.Empty;

#if ENABLE_SGW
            if (mainWin.machine?.MachineName?.EndsWith("_T") == true && IsCurJacThirdStationUsable())
            {
                if (label.Content.ToString() == "H")
                {
                    label.Content = "T1";
                    label.Background = Brushes.Aqua;
                }
                else if (label.Content.ToString() == "T1")
                {
                    label.Content = "T2";
                    label.Background = Brushes.Aquamarine;
                }
                else if (label.Content.ToString() == "T2")
                {
                    label.Content = "H";
                    label.Background = Brushes.Bisque;
                }
                else //"-"
                {
                    label.Content = "H";
                    label.Background = Brushes.Bisque;
                }
            }
            else 
#endif            
            { 
                if (label.Content.ToString() == "H")
                {
                    label.Content = "T";
                    label.Background = Brushes.Aqua;
                }
                else if (label.Content.ToString() == "T")
                {
                    label.Content = "H";
                    label.Background = Brushes.Bisque;
                }
                else //"-"
                {
                    label.Content = "H";
                    label.Background = Brushes.Bisque;
                }
            }
            string input_offcode = offCode1.Content.ToString() +
                        offCode2.Content.ToString() +
                        offCode3.Content.ToString() +
                        offCode4.Content.ToString() +
                        offCode5.Content.ToString() +
                        offCode6.Content.ToString() +
                        offCode7.Content.ToString() +
                        offCode8.Content.ToString();

            if (input_offcode.Replace("-", "").Length == 0)
            {
                MessageBox.Show("请先选中一个组织！", (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
            {
                if (curOffCodeIsBackBedFlag)     //后针床
                    offCode = offCode3.Content.ToString() +
                        offCode4.Content.ToString() +
                        offCode7.Content.ToString() +
                        offCode8.Content.ToString();
                else    //前针床
                    offCode = offCode1.Content.ToString() +
                        offCode2.Content.ToString() +
                        offCode5.Content.ToString() +
                        offCode6.Content.ToString();
                if (mainWin.needleBedNum == Global_BTYPE.BTYPE_SNB)
                {
                    offCode = offCode1.Content.ToString() +
                        offCode2.Content.ToString() +
                        offCode3.Content.ToString() +
                        offCode4.Content.ToString();
                    offCode = input_offcode.Replace("-", "");
                }
                offString = DowithCombString(offCode, curOffStr);
                imgX.Source = ClsSimulation2D.Simulation2DDrawToImg(offString, w1, w2, h1, h2,
                    80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(curJacIndex));
                        
            }
            else
            {
                offCode = input_offcode.Replace("-", "");
                offString = DowithCombString(offCode, curOffStr);
                imgX.Source = ClsSimulation2D.Simulation2DDrawToImg(offString, w1, w2, h1, h2,
                    80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(curJacIndex));
                
            }
            return;
        }
        System.Windows.Controls.Image s = null;
        private void Image_MouseDown(object sender, MouseButtonEventArgs e)
        {
            s = sender as System.Windows.Controls.Image;
            Color color = (Color)ColorConverter.ConvertFromString(s.Tag.ToString());
            var brushConverter = new BrushConverter();

            int colorIndex = mainWin.standardColors.IndexOf(color);
            string offStr_odd = string.Empty;
            string offStr_even = string.Empty;
            string offStr_fBed_odd = string.Empty;
            string offStr_bBed_odd = string.Empty;
            string offStr_fBed_even = string.Empty;
            string offStr_bBed_even = string.Empty;
            curOffCodeIsBackBedFlag = false;
            curOffCodeIndex = 2;//默认全针

            switch (s.Name)
            {
                case "jac_1":  //奇数针或前针床奇数针
                    curJacIndex = 0;
                    curJacXThree = JB13.Text;
                    offStr_odd = mainWin.jacBasicPatternInfo.JB11;
                    if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                    {
                        ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);
                        curOffStr = offStr_fBed_odd;
                    }
                    else
                    {
                        curOffStr = offStr_odd;
                    }
                    curOffCodeIndex = 1;
                    break;

                case "jac_1B":  //后针床奇数针
                    curJacIndex = 0;
                    curJacXThree = JB13.Text;
                    offStr_odd = mainWin.jacBasicPatternInfo.JB11;
                    ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);
                    curOffStr = offStr_bBed_odd;
                    curOffCodeIndex = 1;
                    curOffCodeIsBackBedFlag = true;
                    break;

                case "jac_12":  //偶数针或前针床偶数针
                    curJacIndex = 0;
                    curJacXThree = JB13.Text;
                    curOffCodeIndex = 0;
                    offStr_even = mainWin.jacBasicPatternInfo.JB12;
                    if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                    {
                        ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                        curOffStr = offStr_fBed_even;
                    }
                    else
                    {
                        curOffStr = offStr_even;
                    }
                    break;

                case "jac_12B":  //后针床偶数针
                    curJacIndex = 0;
                    curJacXThree = JB13.Text;
                    curOffCodeIndex = 0;
                    offStr_even = mainWin.jacBasicPatternInfo.JB12;
                    ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                    curOffStr = offStr_bBed_even;
                    curOffCodeIsBackBedFlag = true;
                    break;
#if ENABLE_SGW
                case "jac_13":  //第三针
                    curJacIndex = 0;
                    curJacXThree = JB13.Text;
                    curOffCodeIndex = 3;
                    offStr_even = mainWin.jacBasicPatternInfo.JB13;
                    if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                    {
                        ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                        curOffStr = offStr_fBed_even;
                    }
                    else
                    {
                        curOffStr = offStr_even;
                    }
                    break;

                case "jac_13B":  //第三针后针床
                    curJacIndex = 0;
                    curJacXThree = JB13.Text;
                    curOffCodeIndex = 3;
                    offStr_even = mainWin.jacBasicPatternInfo.JB13;
                    ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                    curOffStr = offStr_bBed_even;
                    curOffCodeIsBackBedFlag = true;
                    break;
#endif
                case "jac_2":  //奇数针或前针床奇数针
                    curJacIndex = 1;
                    curJacXThree = JB23.Text;
                    offStr_odd = mainWin.jacBasicPatternInfo.JB21;
                    if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                    {
                        ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);
                        curOffStr = offStr_fBed_odd;
                    }
                    else
                    {
                        curOffStr = offStr_odd;
                    }
                    curOffCodeIndex = 1;
                    break;

                case "jac_2B":  //后针床奇数针
                    curJacIndex = 1;
                    curJacXThree = JB23.Text;
                    offStr_odd = mainWin.jacBasicPatternInfo.JB21;
                    ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);
                    curOffStr = offStr_bBed_odd;
                    curOffCodeIndex = 1;
                    curOffCodeIsBackBedFlag = true;
                    break;

                case "jac_22":  //偶数针或前针床偶数针
                    curJacIndex = 1;
                    curJacXThree = JB23.Text;
                    curOffCodeIndex = 0;
                    offStr_even = mainWin.jacBasicPatternInfo.JB22;
                    if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                    {
                        ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                        curOffStr = offStr_fBed_even;
                    }
                    else
                    {
                        curOffStr = offStr_even;
                    }
                    break;

                case "jac_22B": //后针床偶数针
                    curJacIndex = 1;
                    curJacXThree = JB23.Text;
                    curOffCodeIndex = 0;
                    offStr_even = mainWin.jacBasicPatternInfo.JB22;
                    ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                    curOffStr = offStr_bBed_even;
                    curOffCodeIsBackBedFlag = true;
                    break;
#if ENABLE_SGW
                case "jac_23":  //偶数针或前针床偶数针
                    curJacIndex = 1;
                    curJacXThree = JB23.Text;
                    curOffCodeIndex = 3;
                    offStr_even = mainWin.jacBasicPatternInfo.JB23;
                    if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                    {
                        ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                        curOffStr = offStr_fBed_even;
                    }
                    else
                    {
                        curOffStr = offStr_even;
                    }
                    break;

                case "jac_23B": //后针床偶数针
                    curJacIndex = 1;
                    curJacXThree = JB23.Text;
                    curOffCodeIndex = 3;
                    offStr_even = mainWin.jacBasicPatternInfo.JB23;
                    ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                    curOffStr = offStr_bBed_even;
                    curOffCodeIsBackBedFlag = true;
                    break;
#endif
                case "jac_3":
                    curJacIndex = 2;
                    curJacXThree = JB33.Text;
                    offStr_odd = mainWin.jacBasicPatternInfo.JB31;
                    if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                    {
                        ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);
                        curOffStr = offStr_fBed_odd;
                    }
                    else
                    {
                        curOffStr = offStr_odd;
                    }
                    curOffCodeIndex = 1;
                    break;

                case "jac_3B":
                    curJacIndex = 2;
                    curJacXThree = JB33.Text;
                    offStr_odd = mainWin.jacBasicPatternInfo.JB31;
                    ParseOffStrings(offStr_odd, out offStr_fBed_odd, out offStr_bBed_odd);
                    curOffStr = offStr_bBed_odd;
                    curOffCodeIndex = 1;
                    curOffCodeIsBackBedFlag = true;
                    break;

                case "jac_32":
                    curJacIndex = 2;
                    curJacXThree = JB33.Text;
                    curOffCodeIndex = 0;
                    offStr_even = mainWin.jacBasicPatternInfo.JB32;
                    if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                    {
                        ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                        curOffStr = offStr_fBed_even;
                    }
                    else
                    {
                        curOffStr = offStr_even;
                    }
                    break;

                case "jac_32B":
                    curJacIndex = 2;
                    curJacXThree = JB33.Text;
                    curOffCodeIndex = 0;
                    offStr_even = mainWin.jacBasicPatternInfo.JB32;
                    ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                    curOffStr = offStr_bBed_even;
                    curOffCodeIsBackBedFlag = true;
                    break;
#if ENABLE_SGW
                case "jac_33":
                    curJacIndex = 2;
                    curJacXThree = JB33.Text;
                    curOffCodeIndex = 3;
                    offStr_even = mainWin.jacBasicPatternInfo.JB33;
                    if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                    {
                        ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                        curOffStr = offStr_fBed_even;
                    }
                    else
                    {
                        curOffStr = offStr_even;
                    }
                    break;

                case "jac_33B":
                    curJacIndex = 2;
                    curJacXThree = JB33.Text;
                    curOffCodeIndex = 3;
                    offStr_even = mainWin.jacBasicPatternInfo.JB33;
                    ParseOffStrings(offStr_even, out offStr_fBed_even, out offStr_bBed_even);
                    curOffStr = offStr_bBed_even;
                    curOffCodeIsBackBedFlag = true;
                    break;
#endif
            }

            //获取选中的orgCodeConfig和orgCodeIndex
            Model.Models.OrgCodeConfigData orgCodeConfig;

            if (mainWin.oddEvenIndependentFlag)
            {
                orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, curJacIndex, curOffCodeIndex, out orgCodeConfig);
            }
            else
            {
                curOffCodeIndex = 2;
                orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, curJacIndex, 2, out orgCodeConfig);
            }

            //保存当前选中对象
            CurrentSelectedColor = new SelectedJacColorInfo
            {
                JacIndex = curJacIndex,
                ColorIndex = colorIndex,
                Color = color,
                ColorHex = s.Tag.ToString(),
                curOffCodeIndex = curOffCodeIndex,
                IsBackBedFlag = curOffCodeIsBackBedFlag,
                ControlName = s.Name
            };

            char[] charArray = BuildOffCodeChars(orgCodeConfig);
            OffCodeSet(charArray, mainWin.jacOutRow, curOffCodeIsBackBedFlag);

            selectColorNumber.Content = colorIndex;
            selectColorNumber.FontSize = 20;
            //selectColorNumber.Background = (SolidColorBrush)brushConverter.ConvertFromString(s.Tag.ToString());
            selectColorRect.Fill = (SolidColorBrush)brushConverter.ConvertFromString(s.Tag.ToString());

            imgX.Source = s.Source;

            //var imgObj = sender as Image;
            var borderObj = s.Parent as Border;
            if (borderObj != null)
            {
                if (beforeBorderObj != null)
                    beforeBorderObj.BorderBrush = Brushes.Transparent;
                borderObj.BorderBrush = Brushes.Gray;
                beforeBorderObj = borderObj;
            }
        }

        /// <summary>
        /// 整页重建(InitGui)后，按 CurrentSelectedColor 已记录的“色号 + 槽位名”在新生成的可视树里找回那张图，
        /// 把它的父 Border 重新涂成灰色；身份无需新增字段——Image_MouseDown 本就把 ColorIndex 与 ControlName 存进了
        /// CurrentSelectedColor（BorderItem.ColorIndex 与它同口径，均取自 standardColors 的下标）。
        /// 该色/该槽本轮不存在（颜色被删、贾卡把数变少）时清掉 beforeBorderObj，让框随数据一起消失。
        /// 只在 ContextIdle（布局与容器生成完成）后被调用，不参与任何业务判定。
        /// </summary>
        private void RestoreSelectionBorder()
        {
            var sel = CurrentSelectedColor;
            if (jacBP == null || sel == null || string.IsNullOrEmpty(sel.ControlName))
                return;

            Border hit = null;
            var stack = new Stack<DependencyObject>();
            stack.Push(jacBP);
            while (stack.Count > 0 && hit == null)
            {
                var node = stack.Pop();
                int n = VisualTreeHelper.GetChildrenCount(node);
                for (int i = 0; i < n; i++) stack.Push(VisualTreeHelper.GetChild(node, i));
                //模板内 x:Name 在运行期会写进 Name（Image_MouseDown 的 switch(s.Name) 即依赖这一点），故按名字定位槽位
                if (node is System.Windows.Controls.Image img
                    && img.Name == sel.ControlName
                    && (img.DataContext as BorderItem)?.ColorIndex == sel.ColorIndex)
                    hit = img.Parent as Border;
            }

            if (hit != null)
            {
                hit.BorderBrush = Brushes.Gray;
                beforeBorderObj = hit;
            }
            else
            {
                beforeBorderObj = null;     //上一轮的 Border 已脱离可视树，别再持着这个孤儿引用
            }
        }

        public void OffCodeSet(char[] charArray, int jacOutRow, bool curOffCodeIsBackBedFlag)
        {
            // 两个分支都按 jacOutRow(2/4/8) 固定取 charArray[0..jacOutRow-1]，而 charArray 来自
            // orgCodeConfig.OffCode.ToCharArray()——长度是库里那条链块的实际位数，手改/旧库残留使
            // 位数不足一个横列时就直接越界（crash_log 有 OffCodeSet_DGW 实锤）。先按需要的位数补齐，
            // 补 'H' 与各分支 default 的显示口径一致（Bisque + "H"）。
            int need = (jacOutRow == 2 || jacOutRow == 4 || jacOutRow == 8) ? jacOutRow : 0;
            if (charArray == null || charArray.Length < need)
            {
                char[] padded = new char[need];
                for (int i = 0; i < need; i++)
                    padded[i] = (charArray != null && i < charArray.Length) ? charArray[i] : 'H';
                charArray = padded;
            }
            offCode1.Visibility = Visibility.Hidden;
            offCode2.Visibility = Visibility.Hidden;
            offCode3.Visibility = Visibility.Hidden;
            offCode4.Visibility = Visibility.Hidden;
            offCode5.Visibility = Visibility.Hidden;
            offCode6.Visibility = Visibility.Hidden;
            offCode7.Visibility = Visibility.Hidden;
            offCode8.Visibility = Visibility.Hidden;
#if ENABLE_SGW
            if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                OffCodeSet_SGW(charArray, jacOutRow, curOffCodeIsBackBedFlag);
            else
#endif
                OffCodeSet_DGW(charArray, jacOutRow, curOffCodeIsBackBedFlag);
        }

        public void OffCodeSet_DGW(char[] charArray, int jacOutRow, bool curOffCodeIsBackBedFlag)
        {
            if (mainWin.needleBedNum == Global_BTYPE.BTYPE_SNB)  //单针床
            {
                switch (jacOutRow)
                {
                    case 2:  //1*2
                        if (curOffCodeIsBackBedFlag)
                        {
                            offCode3.Content = charArray[0];
                            offCode7.Content = charArray[1];

                            offCode3.Background = (charArray[0] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode7.Background = (charArray[1] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode3.Visibility = Visibility.Visible;
                            offCode7.Visibility = Visibility.Visible;
                        }
                        else    //默认在前针床
                        {
                            offCode1.Content = charArray[0];
                            offCode5.Content = charArray[1];

                            offCode1.Background = (charArray[0] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode5.Background = (charArray[1] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode1.Visibility = Visibility.Visible;
                            offCode5.Visibility = Visibility.Visible;
                        }
                        break;

                    case 4:  //1*4
                        if (curOffCodeIsBackBedFlag)
                        {
                            offCode3.Content = charArray[0];
                            offCode4.Content = charArray[1];
                            offCode7.Content = charArray[2];
                            offCode8.Content = charArray[3];

                            offCode3.Background = (charArray[0] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode4.Background = (charArray[1] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode7.Background = (charArray[2] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode8.Background = (charArray[3] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode3.Visibility = Visibility.Visible;
                            offCode4.Visibility = Visibility.Visible;
                            offCode7.Visibility = Visibility.Visible;
                            offCode8.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            offCode1.Content = charArray[0];
                            offCode2.Content = charArray[1];
                            offCode5.Content = charArray[2];
                            offCode6.Content = charArray[3];

                            offCode1.Background = (charArray[0] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode2.Background = (charArray[1] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode5.Background = (charArray[2] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode6.Background = (charArray[3] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode1.Visibility = Visibility.Visible;
                            offCode2.Visibility = Visibility.Visible;
                            offCode5.Visibility = Visibility.Visible;
                            offCode6.Visibility = Visibility.Visible;
                        }
                        break;
                }
            }
            else  //双针床
            {
                if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)//提点
                {
                    switch (jacOutRow)
                    {
                        case 4:  //2*2
                            offCode1.Content = charArray[0];
                            offCode3.Content = charArray[1];
                            offCode5.Content = charArray[2];
                            offCode7.Content = charArray[3];

                            if (curOffCodeIsBackBedFlag)
                            {
                                offCode3.Background = (charArray[1] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode7.Background = (charArray[3] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode3.Visibility = Visibility.Visible;
                                offCode7.Visibility = Visibility.Visible;
                            }
                            else
                            {
                                offCode1.Background = (charArray[0] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode5.Background = (charArray[2] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode1.Visibility = Visibility.Visible;
                                offCode5.Visibility = Visibility.Visible;
                            }
                            break;

                        case 8:
                            offCode1.Content = charArray[0];
                            offCode2.Content = charArray[1];
                            offCode3.Content = charArray[2];
                            offCode4.Content = charArray[3];
                            offCode5.Content = charArray[4];
                            offCode6.Content = charArray[5];
                            offCode7.Content = charArray[6];
                            offCode8.Content = charArray[7];

                            if (curOffCodeIsBackBedFlag)
                            {
                                offCode3.Background = (charArray[2] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode4.Background = (charArray[3] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode7.Background = (charArray[6] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode8.Background = (charArray[7] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode3.Visibility = Visibility.Visible;
                                offCode4.Visibility = Visibility.Visible;
                                offCode7.Visibility = Visibility.Visible;
                                offCode8.Visibility = Visibility.Visible;
                            }
                            else
                            {
                                offCode1.Background = (charArray[0] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode2.Background = (charArray[1] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode5.Background = (charArray[4] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode6.Background = (charArray[5] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                                offCode1.Visibility = Visibility.Visible;
                                offCode2.Visibility = Visibility.Visible;
                                offCode5.Visibility = Visibility.Visible;
                                offCode6.Visibility = Visibility.Visible;
                            }
                            break;
                    }
                }
                else
                {
                    switch (jacOutRow)
                    {
                        case 4:  //2*2
                            offCode1.Content = charArray[0];
                            offCode3.Content = charArray[1];
                            offCode5.Content = charArray[2];
                            offCode7.Content = charArray[3];
                            offCode1.Background = (charArray[0] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode3.Background = (charArray[1] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode5.Background = (charArray[2] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode7.Background = (charArray[3] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode1.Visibility = Visibility.Visible;
                            offCode3.Visibility = Visibility.Visible;
                            offCode5.Visibility = Visibility.Visible;
                            offCode7.Visibility = Visibility.Visible;
                            break;

                        case 8:  //2*4
                            offCode1.Content = charArray[0];
                            offCode2.Content = charArray[1];
                            offCode3.Content = charArray[2];
                            offCode4.Content = charArray[3];
                            offCode5.Content = charArray[4];
                            offCode6.Content = charArray[5];
                            offCode7.Content = charArray[6];
                            offCode8.Content = charArray[7];
                            offCode1.Background = (charArray[0] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode2.Background = (charArray[1] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode3.Background = (charArray[2] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode4.Background = (charArray[3] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode5.Background = (charArray[4] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode6.Background = (charArray[5] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode7.Background = (charArray[6] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode8.Background = (charArray[7] == 'T' ? Brushes.Aqua : Brushes.Bisque);
                            offCode1.Visibility = Visibility.Visible;
                            offCode2.Visibility = Visibility.Visible;
                            offCode3.Visibility = Visibility.Visible;
                            offCode4.Visibility = Visibility.Visible;
                            offCode5.Visibility = Visibility.Visible;
                            offCode6.Visibility = Visibility.Visible;
                            offCode7.Visibility = Visibility.Visible;
                            offCode8.Visibility = Visibility.Visible;
                            break;
                    }
                }
            }
        }

#if ENABLE_SGW
        public void OffCodeSet_SGW(char[] charArray, int jacOutRow, bool curOffCodeIsBackBedFlag)
        {
            if (mainWin.needleBedNum == Global_BTYPE.BTYPE_SNB)  //单针床
            {
                switch (jacOutRow)
                {
                    case 2:  //1*2
                        if (curOffCodeIsBackBedFlag)
                        {
                            switch (charArray[0])
                            {
                                case 'H':
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                                case 'T':
                                    offCode3.Background = Brushes.Aqua;
                                    offCode3.Content = "T1";
                                    break;
                                case '0':
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                                case '1':
                                    offCode3.Background = Brushes.Aqua;
                                    offCode3.Content = "T1";
                                    break;
                                case '2':
                                    offCode3.Background = Brushes.Aquamarine;
                                    offCode3.Content = "T2";
                                    break;
                                default:
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                            }
                            switch (charArray[1])
                            {
                                case 'H':
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                                case 'T':
                                    offCode7.Background = Brushes.Aqua;
                                    offCode7.Content = "T1";
                                    break;
                                case '0':
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                                case '1':
                                    offCode7.Background = Brushes.Aqua;
                                    offCode7.Content = "T1";
                                    break;
                                case '2':
                                    offCode7.Background = Brushes.Aquamarine;
                                    offCode7.Content = "T2";
                                    break;
                                default:
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                            }
                            offCode3.Visibility = Visibility.Visible;
                            offCode7.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            switch (charArray[0])
                            {
                                case 'H':
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                                case 'T':
                                    offCode1.Background = Brushes.Aqua;
                                    offCode1.Content = "T1";
                                    break;
                                case '0':
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                                case '1':
                                    offCode1.Background = Brushes.Aqua;
                                    offCode1.Content = "T1";
                                    break;
                                case '2':
                                    offCode1.Background = Brushes.Aquamarine;
                                    offCode1.Content = "T2";
                                    break;
                                default:
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                            }
                            switch (charArray[1])
                            {
                                case 'H':
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                                case 'T':
                                    offCode5.Background = Brushes.Aqua;
                                    offCode5.Content = "T1";
                                    break;
                                case '0':
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                                case '1':
                                    offCode5.Background = Brushes.Aqua;
                                    offCode5.Content = "T1";
                                    break;
                                case '2':
                                    offCode5.Background = Brushes.Aquamarine;
                                    offCode5.Content = "T2";
                                    break;
                                default:
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                            }
                            offCode1.Visibility = Visibility.Visible;
                            offCode5.Visibility = Visibility.Visible;
                        }
                        break;

                    case 4:  //1*4
                        if (curOffCodeIsBackBedFlag)
                        {
                            switch (charArray[0])
                            {
                                case 'H':
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                                case 'T':
                                    offCode3.Background = Brushes.Aqua;
                                    offCode3.Content = "T1";
                                    break;
                                case '0':
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                                case '1':
                                    offCode3.Background = Brushes.Aqua;
                                    offCode3.Content = "T1";
                                    break;
                                case '2':
                                    offCode3.Background = Brushes.Aquamarine;
                                    offCode3.Content = "T2";
                                    break;
                                default:
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                            }
                            switch (charArray[1])
                            {
                                case 'H':
                                    offCode4.Background = Brushes.Bisque;
                                    offCode4.Content = "H";
                                    break;
                                case 'T':
                                    offCode4.Background = Brushes.Aqua;
                                    offCode4.Content = "T1";
                                    break;
                                case '0':
                                    offCode4.Background = Brushes.Bisque;
                                    offCode4.Content = "H";
                                    break;
                                case '1':
                                    offCode4.Background = Brushes.Aqua;
                                    offCode4.Content = "T1";
                                    break;
                                case '2':
                                    offCode4.Background = Brushes.Aquamarine;
                                    offCode4.Content = "T2";
                                    break;
                                default:
                                    offCode4.Background = Brushes.Bisque;
                                    offCode4.Content = "H";
                                    break;
                            }
                            switch (charArray[2])
                            {
                                case 'H':
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                                case 'T':
                                    offCode7.Background = Brushes.Aqua;
                                    offCode7.Content = "T1";
                                    break;
                                case '0':
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                                case '1':
                                    offCode7.Background = Brushes.Aqua;
                                    offCode7.Content = "T1";
                                    break;
                                case '2':
                                    offCode7.Background = Brushes.Aquamarine;
                                    offCode7.Content = "T2";
                                    break;
                                default:
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                            }
                            switch (charArray[3])
                            {
                                case 'H':
                                    offCode8.Background = Brushes.Bisque;
                                    offCode8.Content = "H";
                                    break;
                                case 'T':
                                    offCode8.Background = Brushes.Aqua;
                                    offCode8.Content = "T1";
                                    break;
                                case '0':
                                    offCode8.Background = Brushes.Bisque;
                                    offCode8.Content = "H";
                                    break;
                                case '1':
                                    offCode8.Background = Brushes.Aqua;
                                    offCode8.Content = "T1";
                                    break;
                                case '2':
                                    offCode8.Background = Brushes.Aquamarine;
                                    offCode8.Content = "T2";
                                    break;
                                default:
                                    offCode8.Background = Brushes.Bisque;
                                    offCode8.Content = "H";
                                    break;
                            }
                            offCode3.Visibility = Visibility.Visible;
                            offCode4.Visibility = Visibility.Visible;
                            offCode7.Visibility = Visibility.Visible;
                            offCode8.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            switch (charArray[0])
                            {
                                case 'H':
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                                case 'T':
                                    offCode1.Background = Brushes.Aqua;
                                    offCode1.Content = "T1";
                                    break;
                                case '0':
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                                case '1':
                                    offCode1.Background = Brushes.Aqua;
                                    offCode1.Content = "T1";
                                    break;
                                case '2':
                                    offCode1.Background = Brushes.Aquamarine;
                                    offCode1.Content = "T2";
                                    break;
                                default:
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                            }
                            switch (charArray[1])
                            {
                                case 'H':
                                    offCode2.Background = Brushes.Bisque;
                                    offCode2.Content = "H";
                                    break;
                                case 'T':
                                    offCode2.Background = Brushes.Aqua;
                                    offCode2.Content = "T1";
                                    break;
                                case '0':
                                    offCode2.Background = Brushes.Bisque;
                                    offCode2.Content = "H";
                                    break;
                                case '1':
                                    offCode2.Background = Brushes.Aqua;
                                    offCode2.Content = "T1";
                                    break;
                                case '2':
                                    offCode2.Background = Brushes.Aquamarine;
                                    offCode2.Content = "T2";
                                    break;
                                default:
                                    offCode2.Background = Brushes.Bisque;
                                    offCode2.Content = "H";
                                    break;
                            }
                            switch (charArray[2])
                            {
                                case 'H':
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                                case 'T':
                                    offCode5.Background = Brushes.Aqua;
                                    offCode5.Content = "T1";
                                    break;
                                case '0':
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                                case '1':
                                    offCode5.Background = Brushes.Aqua;
                                    offCode5.Content = "T1";
                                    break;
                                case '2':
                                    offCode5.Background = Brushes.Aquamarine;
                                    offCode5.Content = "T2";
                                    break;
                                default:
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                            }
                            switch (charArray[3])
                            {
                                case 'H':
                                    offCode6.Background = Brushes.Bisque;
                                    offCode6.Content = "H";
                                    break;
                                case 'T':
                                    offCode6.Background = Brushes.Aqua;
                                    offCode6.Content = "T1";
                                    break;
                                case '0':
                                    offCode6.Background = Brushes.Bisque;
                                    offCode6.Content = "H";
                                    break;
                                case '1':
                                    offCode6.Background = Brushes.Aqua;
                                    offCode6.Content = "T1";
                                    break;
                                case '2':
                                    offCode6.Background = Brushes.Aquamarine;
                                    offCode6.Content = "T2";
                                    break;
                                default:
                                    offCode6.Background = Brushes.Bisque;
                                    offCode6.Content = "H";
                                    break;
                            }
                            offCode1.Visibility = Visibility.Visible;
                            offCode2.Visibility = Visibility.Visible;
                            offCode5.Visibility = Visibility.Visible;
                            offCode6.Visibility = Visibility.Visible;
                        }
                        break;
                }
            }
            else  //双针床
            {
                if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)//提点
                {
                    switch (jacOutRow)
                    {
                        case 4:  //2*2
                            offCode1.Content = charArray[0];
                            offCode3.Content = charArray[1];
                            offCode5.Content = charArray[2];
                            offCode7.Content = charArray[3];
                            if (curOffCodeIsBackBedFlag)
                            {
                                switch (charArray[0])
                                {
                                    case 'H':
                                        offCode3.Background = Brushes.Bisque;
                                        offCode3.Content = "H";
                                        break;
                                    case 'T':
                                        offCode3.Background = Brushes.Aqua;
                                        offCode3.Content = "T1";
                                        break;
                                    case '0':
                                        offCode3.Background = Brushes.Bisque;
                                        offCode3.Content = "H";
                                        break;
                                    case '1':
                                        offCode3.Background = Brushes.Aqua;
                                        offCode3.Content = "T1";
                                        break;
                                    case '2':
                                        offCode3.Background = Brushes.Aquamarine;
                                        offCode3.Content = "T2";
                                        break;
                                    default:
                                        offCode3.Background = Brushes.Bisque;
                                        offCode3.Content = "H";
                                        break;
                                }
                                switch (charArray[2])
                                {
                                    case 'H':
                                        offCode7.Background = Brushes.Bisque;
                                        offCode7.Content = "H";
                                        break;
                                    case 'T':
                                        offCode7.Background = Brushes.Aqua;
                                        offCode7.Content = "T1";
                                        break;
                                    case '0':
                                        offCode7.Background = Brushes.Bisque;
                                        offCode7.Content = "H";
                                        break;
                                    case '1':
                                        offCode7.Background = Brushes.Aqua;
                                        offCode7.Content = "T1";
                                        break;
                                    case '2':
                                        offCode7.Background = Brushes.Aquamarine;
                                        offCode7.Content = "T2";
                                        break;
                                    default:
                                        offCode7.Background = Brushes.Bisque;
                                        offCode7.Content = "H";
                                        break;
                                }
                                offCode3.Visibility = Visibility.Visible;
                                offCode7.Visibility = Visibility.Visible;
                            }
                            else
                            {
                                switch (charArray[1])
                                {
                                    case 'H':
                                        offCode1.Background = Brushes.Bisque;
                                        offCode1.Content = "H";
                                        break;
                                    case 'T':
                                        offCode1.Background = Brushes.Aqua;
                                        offCode1.Content = "T1";
                                        break;
                                    case '0':
                                        offCode1.Background = Brushes.Bisque;
                                        offCode1.Content = "H";
                                        break;
                                    case '1':
                                        offCode1.Background = Brushes.Aqua;
                                        offCode1.Content = "T1";
                                        break;
                                    case '2':
                                        offCode1.Background = Brushes.Aquamarine;
                                        offCode1.Content = "T2";
                                        break;
                                    default:
                                        offCode1.Background = Brushes.Bisque;
                                        offCode1.Content = "H";
                                        break;
                                }
                                switch (charArray[3])
                                {
                                    case 'H':
                                        offCode5.Background = Brushes.Bisque;
                                        offCode5.Content = "H";
                                        break;
                                    case 'T':
                                        offCode5.Background = Brushes.Aqua;
                                        offCode5.Content = "T1";
                                        break;
                                    case '0':
                                        offCode5.Background = Brushes.Bisque;
                                        offCode5.Content = "H";
                                        break;
                                    case '1':
                                        offCode5.Background = Brushes.Aqua;
                                        offCode5.Content = "T1";
                                        break;
                                    case '2':
                                        offCode5.Background = Brushes.Aquamarine;
                                        offCode5.Content = "T2";
                                        break;
                                    default:
                                        offCode5.Background = Brushes.Bisque;
                                        offCode5.Content = "H";
                                        break;
                                }
                                offCode1.Visibility = Visibility.Visible;
                                offCode5.Visibility = Visibility.Visible;
                            }
                            break;

                        case 8:  //2*4
                            offCode1.Content = charArray[0];
                            offCode2.Content = charArray[1];
                            offCode3.Content = charArray[2];
                            offCode4.Content = charArray[3];
                            offCode5.Content = charArray[4];
                            offCode6.Content = charArray[5];
                            offCode7.Content = charArray[6];
                            offCode8.Content = charArray[7];
                            if (curOffCodeIsBackBedFlag)
                            {
                                switch (charArray[2])
                                {
                                    case 'H':
                                        offCode3.Background = Brushes.Bisque;
                                        offCode3.Content = "H";
                                        break;
                                    case 'T':
                                        offCode3.Background = Brushes.Aqua;
                                        offCode3.Content = "T1";
                                        break;
                                    case '0':
                                        offCode3.Background = Brushes.Bisque;
                                        offCode3.Content = "H";
                                        break;
                                    case '1':
                                        offCode3.Background = Brushes.Aqua;
                                        offCode3.Content = "T1";
                                        break;
                                    case '2':
                                        offCode3.Background = Brushes.Aquamarine;
                                        offCode3.Content = "T2";
                                        break;
                                    default:
                                        offCode3.Background = Brushes.Bisque;
                                        offCode3.Content = "H";
                                        break;
                                }
                                switch (charArray[3])
                                {
                                    case 'H':
                                        offCode4.Background = Brushes.Bisque;
                                        offCode4.Content = "H";
                                        break;
                                    case 'T':
                                        offCode4.Background = Brushes.Aqua;
                                        offCode4.Content = "T1";
                                        break;
                                    case '0':
                                        offCode4.Background = Brushes.Bisque;
                                        offCode4.Content = "H";
                                        break;
                                    case '1':
                                        offCode4.Background = Brushes.Aqua;
                                        offCode4.Content = "T1";
                                        break;
                                    case '2':
                                        offCode4.Background = Brushes.Aquamarine;
                                        offCode4.Content = "T2";
                                        break;
                                    default:
                                        offCode4.Background = Brushes.Bisque;
                                        offCode4.Content = "H";
                                        break;
                                }
                                switch (charArray[6])
                                {
                                    case 'H':
                                        offCode7.Background = Brushes.Bisque;
                                        offCode7.Content = "H";
                                        break;
                                    case 'T':
                                        offCode7.Background = Brushes.Aqua;
                                        offCode7.Content = "T1";
                                        break;
                                    case '0':
                                        offCode7.Background = Brushes.Bisque;
                                        offCode7.Content = "H";
                                        break;
                                    case '1':
                                        offCode7.Background = Brushes.Aqua;
                                        offCode7.Content = "T1";
                                        break;
                                    case '2':
                                        offCode7.Background = Brushes.Aquamarine;
                                        offCode7.Content = "T2";
                                        break;
                                    default:
                                        offCode7.Background = Brushes.Bisque;
                                        offCode7.Content = "H";
                                        break;
                                }
                                switch (charArray[7])
                                {
                                    case 'H':
                                        offCode8.Background = Brushes.Bisque;
                                        offCode8.Content = "H";
                                        break;
                                    case 'T':
                                        offCode8.Background = Brushes.Aqua;
                                        offCode8.Content = "T1";
                                        break;
                                    case '0':
                                        offCode8.Background = Brushes.Bisque;
                                        offCode8.Content = "H";
                                        break;
                                    case '1':
                                        offCode8.Background = Brushes.Aqua;
                                        offCode8.Content = "T1";
                                        break;
                                    case '2':
                                        offCode8.Background = Brushes.Aquamarine;
                                        offCode8.Content = "T2";
                                        break;
                                    default:
                                        offCode8.Background = Brushes.Bisque;
                                        offCode8.Content = "H";
                                        break;
                                }
                                offCode3.Visibility = Visibility.Visible;
                                offCode4.Visibility = Visibility.Visible;
                                offCode7.Visibility = Visibility.Visible;
                                offCode8.Visibility = Visibility.Visible;
                            }
                            else
                            {
                                switch (charArray[0])
                                {
                                    case 'H':
                                        offCode1.Background = Brushes.Bisque;
                                        offCode1.Content = "H";
                                        break;
                                    case 'T':
                                        offCode1.Background = Brushes.Aqua;
                                        offCode1.Content = "T1";
                                        break;
                                    case '0':
                                        offCode1.Background = Brushes.Bisque;
                                        offCode1.Content = "H";
                                        break;
                                    case '1':
                                        offCode1.Background = Brushes.Aqua;
                                        offCode1.Content = "T1";
                                        break;
                                    case '2':
                                        offCode1.Background = Brushes.Aquamarine;
                                        offCode1.Content = "T2";
                                        break;
                                    default:
                                        offCode1.Background = Brushes.Bisque;
                                        offCode1.Content = "H";
                                        break;
                                }
                                switch (charArray[1])
                                {
                                    case 'H':
                                        offCode2.Background = Brushes.Bisque;
                                        offCode2.Content = "H";
                                        break;
                                    case 'T':
                                        offCode2.Background = Brushes.Aqua;
                                        offCode2.Content = "T1";
                                        break;
                                    case '0':
                                        offCode2.Background = Brushes.Bisque;
                                        offCode2.Content = "H";
                                        break;
                                    case '1':
                                        offCode2.Background = Brushes.Aqua;
                                        offCode2.Content = "T1";
                                        break;
                                    case '2':
                                        offCode2.Background = Brushes.Aquamarine;
                                        offCode2.Content = "T2";
                                        break;
                                    default:
                                        offCode2.Background = Brushes.Bisque;
                                        offCode2.Content = "H";
                                        break;
                                }
                                switch (charArray[4])
                                {
                                    case 'H':
                                        offCode5.Background = Brushes.Bisque;
                                        offCode5.Content = "H";
                                        break;
                                    case 'T':
                                        offCode5.Background = Brushes.Aqua;
                                        offCode5.Content = "T1";
                                        break;
                                    case '0':
                                        offCode5.Background = Brushes.Bisque;
                                        offCode5.Content = "H";
                                        break;
                                    case '1':
                                        offCode5.Background = Brushes.Aqua;
                                        offCode5.Content = "T1";
                                        break;
                                    case '2':
                                        offCode5.Background = Brushes.Aquamarine;
                                        offCode5.Content = "T2";
                                        break;
                                    default:
                                        offCode5.Background = Brushes.Bisque;
                                        offCode5.Content = "H";
                                        break;
                                }
                                switch (charArray[5])
                                {
                                    case 'H':
                                        offCode6.Background = Brushes.Bisque;
                                        offCode6.Content = "H";
                                        break;
                                    case 'T':
                                        offCode6.Background = Brushes.Aqua;
                                        offCode6.Content = "T1";
                                        break;
                                    case '0':
                                        offCode6.Background = Brushes.Bisque;
                                        offCode6.Content = "H";
                                        break;
                                    case '1':
                                        offCode6.Background = Brushes.Aqua;
                                        offCode6.Content = "T1";
                                        break;
                                    case '2':
                                        offCode6.Background = Brushes.Aquamarine;
                                        offCode6.Content = "T2";
                                        break;
                                    default:
                                        offCode6.Background = Brushes.Bisque;
                                        offCode6.Content = "H";
                                        break;
                                }
                                offCode1.Visibility = Visibility.Visible;
                                offCode2.Visibility = Visibility.Visible;
                                offCode5.Visibility = Visibility.Visible;
                                offCode6.Visibility = Visibility.Visible;
                            }
                            break;
                    }
                }
                else
                {
                    switch (jacOutRow)
                    {
                        case 4:  //2*2
                            switch (charArray[0])
                            {
                                case 'H':
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                                case 'T':
                                    offCode1.Background = Brushes.Aqua;
                                    offCode1.Content = "T1";
                                    break;
                                case '0':
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                                case '1':
                                    offCode1.Background = Brushes.Aqua;
                                    offCode1.Content = "T1";
                                    break;
                                case '2':
                                    offCode1.Background = Brushes.Aquamarine;
                                    offCode1.Content = "T2";
                                    break;
                                default:
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                            }
                            switch (charArray[1])
                            {
                                case 'H':
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                                case 'T':
                                    offCode3.Background = Brushes.Aqua;
                                    offCode3.Content = "T1";
                                    break;
                                case '0':
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                                case '1':
                                    offCode3.Background = Brushes.Aqua;
                                    offCode3.Content = "T1";
                                    break;
                                case '2':
                                    offCode3.Background = Brushes.Aquamarine;
                                    offCode3.Content = "T2";
                                    break;
                                default:
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                            }
                            switch (charArray[2])
                            {
                                case 'H':
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                                case 'T':
                                    offCode5.Background = Brushes.Aqua;
                                    offCode5.Content = "T1";
                                    break;
                                case '0':
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                                case '1':
                                    offCode5.Background = Brushes.Aqua;
                                    offCode5.Content = "T1";
                                    break;
                                case '2':
                                    offCode5.Background = Brushes.Aquamarine;
                                    offCode5.Content = "T2";
                                    break;
                                default:
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                            }
                            switch (charArray[3])
                            {
                                case 'H':
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                                case 'T':
                                    offCode7.Background = Brushes.Aqua;
                                    offCode7.Content = "T1";
                                    break;
                                case '0':
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                                case '1':
                                    offCode7.Background = Brushes.Aqua;
                                    offCode7.Content = "T1";
                                    break;
                                case '2':
                                    offCode7.Background = Brushes.Aquamarine;
                                    offCode7.Content = "T2";
                                    break;
                                default:
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                            }
                            offCode1.Visibility = Visibility.Visible;
                            offCode3.Visibility = Visibility.Visible;
                            offCode5.Visibility = Visibility.Visible;
                            offCode7.Visibility = Visibility.Visible;
                            break;

                        case 8:  //2*4
                            switch (charArray[0])
                            {
                                case 'H':
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                                case 'T':
                                    offCode1.Background = Brushes.Aqua;
                                    offCode1.Content = "T1";
                                    break;
                                case '0':
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                                case '1':
                                    offCode1.Background = Brushes.Aqua;
                                    offCode1.Content = "T1";
                                    break;
                                case '2':
                                    offCode1.Background = Brushes.Aquamarine;
                                    offCode1.Content = "T2";
                                    break;
                                default:
                                    offCode1.Background = Brushes.Bisque;
                                    offCode1.Content = "H";
                                    break;
                            }
                            switch (charArray[1])
                            {
                                case 'H':
                                    offCode2.Background = Brushes.Bisque;
                                    offCode2.Content = "H";
                                    break;
                                case 'T':
                                    offCode2.Background = Brushes.Aqua;
                                    offCode2.Content = "T1";
                                    break;
                                case '0':
                                    offCode2.Background = Brushes.Bisque;
                                    offCode2.Content = "H";
                                    break;
                                case '1':
                                    offCode2.Background = Brushes.Aqua;
                                    offCode2.Content = "T1";
                                    break;
                                case '2':
                                    offCode2.Background = Brushes.Aquamarine;
                                    offCode2.Content = "T2";
                                    break;
                                default:
                                    offCode2.Background = Brushes.Bisque;
                                    offCode2.Content = "H";
                                    break;
                            }
                            switch (charArray[2])
                            {
                                case 'H':
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                                case 'T':
                                    offCode3.Background = Brushes.Aqua;
                                    offCode3.Content = "T1";
                                    break;
                                case '0':
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                                case '1':
                                    offCode3.Background = Brushes.Aqua;
                                    offCode3.Content = "T1";
                                    break;
                                case '2':
                                    offCode3.Background = Brushes.Aquamarine;
                                    offCode3.Content = "T2";
                                    break;
                                default:
                                    offCode3.Background = Brushes.Bisque;
                                    offCode3.Content = "H";
                                    break;
                            }
                            switch (charArray[3])
                            {
                                case 'H':
                                    offCode4.Background = Brushes.Bisque;
                                    offCode4.Content = "H";
                                    break;
                                case 'T':
                                    offCode4.Background = Brushes.Aqua;
                                    offCode4.Content = "T1";
                                    break;
                                case '0':
                                    offCode4.Background = Brushes.Bisque;
                                    offCode4.Content = "H";
                                    break;
                                case '1':
                                    offCode4.Background = Brushes.Aqua;
                                    offCode4.Content = "T1";
                                    break;
                                case '2':
                                    offCode4.Background = Brushes.Aquamarine;
                                    offCode4.Content = "T2";
                                    break;
                                default:
                                    offCode4.Background = Brushes.Bisque;
                                    offCode4.Content = "H";
                                    break;
                            }
                            switch (charArray[4])
                            {
                                case 'H':
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                                case 'T':
                                    offCode5.Background = Brushes.Aqua;
                                    offCode5.Content = "T1";
                                    break;
                                case '0':
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                                case '1':
                                    offCode5.Background = Brushes.Aqua;
                                    offCode5.Content = "T1";
                                    break;
                                case '2':
                                    offCode5.Background = Brushes.Aquamarine;
                                    offCode5.Content = "T2";
                                    break;
                                default:
                                    offCode5.Background = Brushes.Bisque;
                                    offCode5.Content = "H";
                                    break;
                            }
                            switch (charArray[5])
                            {
                                case 'H':
                                    offCode6.Background = Brushes.Bisque;
                                    offCode6.Content = "H";
                                    break;
                                case 'T':
                                    offCode6.Background = Brushes.Aqua;
                                    offCode6.Content = "T1";
                                    break;
                                case '0':
                                    offCode6.Background = Brushes.Bisque;
                                    offCode6.Content = "H";
                                    break;
                                case '1':
                                    offCode6.Background = Brushes.Aqua;
                                    offCode6.Content = "T1";
                                    break;
                                case '2':
                                    offCode6.Background = Brushes.Aquamarine;
                                    offCode6.Content = "T2";
                                    break;
                                default:
                                    offCode6.Background = Brushes.Bisque;
                                    offCode6.Content = "H";
                                    break;
                            }
                            switch (charArray[6])
                            {
                                case 'H':
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                                case 'T':
                                    offCode7.Background = Brushes.Aqua;
                                    offCode7.Content = "T1";
                                    break;
                                case '0':
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                                case '1':
                                    offCode7.Background = Brushes.Aqua;
                                    offCode7.Content = "T1";
                                    break;
                                case '2':
                                    offCode7.Background = Brushes.Aquamarine;
                                    offCode7.Content = "T2";
                                    break;
                                default:
                                    offCode7.Background = Brushes.Bisque;
                                    offCode7.Content = "H";
                                    break;
                            }
                            switch (charArray[7])
                            {
                                case 'H':
                                    offCode8.Background = Brushes.Bisque;
                                    offCode8.Content = "H";
                                    break;
                                case 'T':
                                    offCode8.Background = Brushes.Aqua;
                                    offCode8.Content = "T1";
                                    break;
                                case '0':
                                    offCode8.Background = Brushes.Bisque;
                                    offCode8.Content = "H";
                                    break;
                                case '1':
                                    offCode8.Background = Brushes.Aqua;
                                    offCode8.Content = "T1";
                                    break;
                                case '2':
                                    offCode8.Background = Brushes.Aquamarine;
                                    offCode8.Content = "T2";
                                    break;
                                default:
                                    offCode8.Background = Brushes.Bisque;
                                    offCode8.Content = "H";
                                    break;
                            }
                            offCode3.Visibility = Visibility.Visible;
                            offCode4.Visibility = Visibility.Visible;
                            offCode7.Visibility = Visibility.Visible;
                            offCode8.Visibility = Visibility.Visible;
                            offCode1.Visibility = Visibility.Visible;
                            offCode2.Visibility = Visibility.Visible;
                            offCode5.Visibility = Visibility.Visible;
                            offCode6.Visibility = Visibility.Visible;
                            break;
                    }
                }
            }
            if(curJacXThree == "")
            {
                // 无第三工位时，把第三工位展示用的 "T1" 回落为 "T"：
                // offCode1~8 是 Label，显示文本在 .Content(object) 上，须先取 .Content 转字符串再 Replace 回写。
                System.Windows.Controls.Label[] offCodes = { offCode1, offCode2, offCode3, offCode4, offCode5, offCode6, offCode7, offCode8 };
                foreach (var offCode in offCodes)
                    offCode.Content = offCode.Content?.ToString().Replace("T1", "T");
            }
        }
#endif
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            //mainWin.ResumeOrgCodes();
            itemIndex_oddRT = 0;
            itemIndex_evenRT = 0;
            clickOddButtonFlag_list.Clear();
            clickEvenButtonFlag_list.Clear();

            mainWin.jacBasicPatternInfo = backupJacBasicPattern;
            mainWin.jacBasicPatternInfo.OrgCode = backupOrgCodeList;

            this.Close();
        }

        private void btnOk_Click(object sender, RoutedEventArgs e)
        {
            if (Updata_oddEvenIndependent())
            {
                return;
            }
            // 三工位机型至少要有一把贾卡是三工位：三把的第三工位(.3)全空(如 JB13/JB23/JB33 均为空)，
            // 说明没有任何一把用到第三工位，退化成两工位机型，属配置错误——拦截并提示，避免误用 _T 机型提交。
            // 例外：机型里所有 .3 梳的「使用」都＝0 时，这一格按逻辑本就不显示（见 GetJB_ELText 里的 enabledThirdStations 门控），
            // 校验不能把它逼成“空 ⇒ 不显示 ⇒ 无处填 ⇒ 永远提交不了”的死锁——那属于机型参数配置问题，该去机型参数页改「使用」列。
            if (JB13.Text.Trim() == "" && JB23.Text.Trim() == "" && JB33.Text.Trim() == "" && mainWin.machine?.MachineName?.EndsWith("_T") == true
                && CollectEnabledThirdStationNames().Count > 0)
            {
                MessageBox.Show((string)Application.Current.FindResource("ThreeStationAtLeastOneBar"),
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            mainWin.jacBasicPatternInfo.JB11 = JB11.Text.Trim();
            mainWin.jacBasicPatternInfo.JB12 = JB12.Text.Trim();

            mainWin.jacBasicPatternInfo.JB21 = JB21.Text.Trim();
            mainWin.jacBasicPatternInfo.JB22 = JB22.Text.Trim();

            mainWin.jacBasicPatternInfo.JB31 = JB31.Text.Trim();
            mainWin.jacBasicPatternInfo.JB32 = JB32.Text.Trim();
#if ENABLE_SGW
            if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
            {
                mainWin.jacBasicPatternInfo.JB13 = JB13.Text.Trim();
                mainWin.jacBasicPatternInfo.JB23 = JB23.Text.Trim();
                mainWin.jacBasicPatternInfo.JB33 = JB33.Text.Trim();
            }
#endif
            SaveJacRtToMachine();
            mainWin.RefreshEachJacRTList();
            mainWin.SyncJacSimParamRT();
            mainWin.RebuildLappingFromChainBlock();
            InvalidateAllJacCombCanvas();
            updateLappingdataTableAndCombCanvas();
            // 与 btnApply 同口径：确定时若平面仿真开启，按新 RT/参数立即重绘（原先缺失导致确定不更新仿真）
            if (mainWin.Simulation_2DButton.IsChecked == true)
            {
                mainWin.UpdateDraw2D();
            }
            mainWin.CreateConnectJacCombNew();
            itemIndex_oddRT = 0;
            itemIndex_evenRT = 0;
            clickOddButtonFlag_list.Clear();
            clickEvenButtonFlag_list.Clear();
            this.Close();
        }

        private void btnLock_Click(object sender, RoutedEventArgs e)
        {
            if (mask.Visibility == Visibility.Collapsed)
            {
                mask.Visibility = Visibility.Visible;
                btnLock.Content = "\uE785"; // 解锁：开锁图标(Segoe MDL2 Assets Unlock)
                btnLock.ToolTip = (string)System.Windows.Application.Current.FindResource("UnlockButton"); //"解锁";
            }            
            else
            {
                mask.Visibility = Visibility.Collapsed;
                btnLock.Content = "\uE72E"; // 加锁：闭锁图标(Segoe MDL2 Assets Lock)
                btnLock.ToolTip = (string)System.Windows.Application.Current.FindResource("LockButton"); //"加锁";
            }
        }

        private void btnApply_Click(object sender, RoutedEventArgs e)
        {
            if (mainWin.jacBasicPatternInfo == null)
                return;
            // 正则表达式匹配整数-整数的格式
            string pattern = @"^(\d+-\d+/)+/$";
            //string txt = JB11.Text.Trim();
            if (Updata_oddEvenIndependent())
            {
                return;
            }
#if ENABLE_SGW
            if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
            {
                // 三工位机型至少要有一把贾卡是三工位：三把的第三工位(.3)全空(如 JB13/JB23/JB33 均为空)，
                // 说明没有任何一把用到第三工位，退化成两工位机型，属配置错误——拦截并提示，避免误用 _T 机型提交。
                // 与 btnOk 同口径：机型里没有一根启用的 .3 梳时不拦（那一格本就不显示，拦了就是死锁）。
                if (JB13.Text.Trim() == "" && JB23.Text.Trim() == "" && JB33.Text.Trim() == ""
                    && CollectEnabledThirdStationNames().Count > 0)
                {
                    MessageBox.Show((string)Application.Current.FindResource("ThreeStationAtLeastOneBar"),
                        (string)Application.Current.FindResource("Error"),
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                string[] hy_txt = new string[]
                {
                    JB11.Text.Trim(),
                    JB12.Text.Trim(),
                    JB13.Text.Trim(),
                    JB21.Text.Trim(),
                    JB22.Text.Trim(),
                    JB23.Text.Trim(),
                    JB31.Text.Trim(),
                    JB32.Text.Trim(),
                    JB33.Text.Trim(),
                };
                for (int i = 0; i < hy_txt.Length; i++)
                {
                    switch (mainWin.jacBarNum)
                    {
                        case 1:
                            if (i >= 2)
                                continue;
                            break;

                        case 2:
                            if (i >= 4)
                                continue;
                            break;

                        case 3:
                            if (i >= 6)
                                continue;
                            break;
                    }
                    if (!Regex.IsMatch(hy_txt[i], pattern))
                    {
                        if (hy_txt[i] == "") continue;
                        MessageBox.Show(string.Format((string)Application.Current.FindResource("JacDigitalFormatError"), hy_txt[i]),
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                }
                // 链块 pair 数守门（三工位 _T 机型，RDPJ6/2_T 崩溃现场所走分支）：
                // hy_txt 为 stride-3 布局（每把JB的 .1/.2/.3），截断边界 3/6/9 与索引顺序对齐；
                // 空串跳过（该床该工位未使用）。非 stride-3 的 2/4/6 会把第3把JB(index>=6)整体漏掉。
                int requiredPairsSGW = GetRequiredChainBlockPairs();
                for (int i = 0; i < hy_txt.Length; i++)
                {
                    if (hy_txt[i] == "") continue;
                    switch (mainWin.jacBarNum)
                    {
                        case 1:
                            if (i >= 3)
                                continue;
                            break;

                        case 2:
                            if (i >= 6)
                                continue;
                            break;

                        case 3:
                            if (i >= 9)
                                continue;
                            break;
                    }
                    if (hy_txt[i].TrimEnd('/').Split('/').Length != requiredPairsSGW)
                    {
                        MessageBox.Show(string.Format((string)Application.Current.FindResource("JacChainBlockPairCountError"),
                                        hy_txt[i], requiredPairsSGW),
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                }
            }
            else
#endif
            {
                string[] hy_txt = new string[]
                {
                    JB11.Text.Trim(),
                    JB12.Text.Trim(),
                    JB21.Text.Trim(),
                    JB22.Text.Trim(),
                    JB31.Text.Trim(),
                    JB32.Text.Trim(),
                };
                for (int i = 0; i < hy_txt.Length; i++)
                {
                    switch (mainWin.jacBarNum)
                    {
                        case 1:
                            if (i >= 2)
                                continue;
                            break;

                        case 2:
                            if (i >= 4)
                                continue;
                            break;

                        case 3:
                            if (i >= 6)
                                continue;
                            break;
                    }
                    if (!Regex.IsMatch(hy_txt[i], pattern))
                    {
                        MessageBox.Show(string.Format((string)Application.Current.FindResource("JacDigitalFormatError"), hy_txt[i]),
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                }
                // 链块 pair 数守门：手改文本框使链块变短/变长时，InitGui→DowithCombString 会因
                // partDictionary 缺 key 抛 KeyNotFoundException（RDPJ6/2_T 实锤：2*4 档 OffCode 8 位
                // 需 4 pair，JB11 被改成 2 pair 直接崩）。需求数 = jacOutRow/2 是机型派生量，不能写死。
                // 截断与上方格式校验同规则（2/4/6，保持既有行为，不改 hy_txt 数组结构）。
                int requiredPairs = GetRequiredChainBlockPairs();
                for (int i = 0; i < hy_txt.Length; i++)
                {
                    if (hy_txt[i] == "") continue;              //空串=该床该把JB未使用（旧数据兼容）
                    switch (mainWin.jacBarNum)
                    {
                        case 1:
                            if (i >= 2)
                                continue;
                            break;

                        case 2:
                            if (i >= 4)
                                continue;
                            break;

                        case 3:
                            if (i >= 6)
                                continue;
                            break;
                    }
                    int pairs = hy_txt[i].TrimEnd('/').Split('/').Length;
                    if (pairs != requiredPairs)
                    {
                        MessageBox.Show(string.Format((string)Application.Current.FindResource("JacChainBlockPairCountError"),
                                        hy_txt[i], requiredPairs),
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                }
            }
            mainWin.jacBasicPatternInfo.JB11 = JB11.Text.Trim();
            mainWin.jacBasicPatternInfo.JB12 = JB12.Text.Trim();
            mainWin.jacBasicPatternInfo.JB21 = JB21.Text.Trim();
            mainWin.jacBasicPatternInfo.JB22 = JB22.Text.Trim();
            mainWin.jacBasicPatternInfo.JB31 = JB31.Text.Trim();
            mainWin.jacBasicPatternInfo.JB32 = JB32.Text.Trim();
#if ENABLE_SGW
            if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
            {
                mainWin.jacBasicPatternInfo.JB13 = JB13.Text.Trim();
                mainWin.jacBasicPatternInfo.JB23 = JB23.Text.Trim();
                mainWin.jacBasicPatternInfo.JB33 = JB33.Text.Trim();
            }
#endif
            SaveJacRtToMachine();
            mainWin.RefreshEachJacRTList();
            mainWin.SyncJacSimParamRT();
            mainWin.RebuildLappingFromChainBlock();
            InitGui(mainWin.jacBasicPatternInfo);

            updateLappingdataTableAndCombCanvas();

            InvalidateAllJacCombCanvas();
            if (mainWin.Simulation_2DButton.IsChecked == true)
            {
                mainWin.UpdateDraw2D();
            }
            mainWin.CreateConnectJacCombNew();
        }

        private void updateLappingdataTableAndCombCanvas()
        {
            // 把基本组织页各 JB 文本框里的链块，按「梳名对应」回写进 combCanvas 对应层的 xCombTrack，
            // 并同步垫纱数码表 LappingdataTable 对应列。
            // 匹配判据：层 Name 以 "JB" 开头，且与本页某个 lblJBxx.Content（GetJB_ELText 写入的真实梳名，
            // 如 "JB3.1"）去掉分隔符后相等 —— 带点名与横线名(JB3-1)归一到同一口径，避免两侧命名惯例
            // 不一致时匹配不上；真正无关的梳（GB/PB 或已删梳残留列）仍不会命中。
            // 命中后取该 Label 同格的配对 TextBox 文本（链块，形如 "1-2/3-4/"），按 '/' 拆 pair、'-' 拆 Item1/Item2
            // 得到最小循环，再按全花高循环展开（i % loop.Count）填满后写回，保持全花高不变量。
            var jbLabelTextBoxPairs = new (Label lab, TextBox txt)[]
            {
                (lblJB11, JB11), (lblJB12, JB12), (lblJB13, JB13),
                (lblJB21, JB21), (lblJB22, JB22), (lblJB23, JB23),
                (lblJB31, JB31), (lblJB32, JB32), (lblJB33, JB33),
            };
            foreach (var jbLayer in MainWindow.combCanvas)
            {
                if (jbLayer?.Name == null || !jbLayer.Name.StartsWith("JB")) continue;
                var jbPair = jbLabelTextBoxPairs.FirstOrDefault(p => p.lab?.Content is string labText && labText.Replace(".", "") == jbLayer.Name.Replace("-", ""));
                if (jbPair.lab == null || jbPair.txt == null) continue;                     //没有同名 Label ⇒ 该层不处理
                string jbChain = jbPair.txt?.Text?.Trim();
                if (string.IsNullOrEmpty(jbChain)) continue;           //空链块 ⇒ 保留该层原 xCombTrack
                // 解析最小循环："1-2/3-4/" → [(1,2),(3,4)]
                var jbLoop = new List<(int, int)>();
                foreach (string seg in jbChain.TrimEnd('/').Split('/'))
                {
                    string[] ab = seg.Split('-');
                    if (ab.Length != 2) continue;
                    if (int.TryParse(ab[0], out int itemA) && int.TryParse(ab[1], out int itemB))
                        jbLoop.Add((itemA, itemB));
                }
                if (jbLoop.Count == 0) continue;

                // 定位该层在垫纱数码表里的列：表列名由 ShowData 做过 '.'→'-'，与层 Name 的点/横线惯例
                // 可能不一致，先按原名精确取，取不到再按「去分隔符」同口径找列（与本方法上方匹配 Label 同一判据）。
                // 写 Rows[] 而不是 DefaultView：与 MainWindow 手改数码后的同步（L8035-8050）一致，
                // 不受「少梳」视图 RowFilter 影响，行下标始终是原始序。
                var lapTable = mainWin.LappingdataTable;
                string lapColName = null;
                if (lapTable != null)
                {
                    if (lapTable.Columns.Contains(jbLayer.Name)) lapColName = jbLayer.Name;
                    else
                    {
                        string normLayerName = jbLayer.Name.Replace("-", "").Replace(".", "");
                        // 按下标取列：Columns[int] 索引器直接返回 DataColumn，避开本文件未 using System.Data 时
                        // foreach(var) 在只实现非泛型 IEnumerable 上被推成 object 的风险
                        for (int ci = 0; ci < lapTable.Columns.Count; ci++)
                        {
                            string colName = lapTable.Columns[ci].ColumnName;
                            if (colName != null && colName.Replace("-", "").Replace(".", "") == normLayerName)
                            {
                                lapColName = colName;
                                break;
                            }
                        }
                    }
                }
                int lapPairs = lapColName == null ? 0 : lapTable.Rows.Count / 2;   //每 pair 摊 2 行

                // 按该层现有全花高循环展开；层高缺失时用表侧全花高，再缺失才退化为一个最小循环
                int jbTargetCount = jbLayer.xCombTrack?.Count ?? 0;
                if (jbTargetCount <= 0) jbTargetCount = lapPairs > 0 ? lapPairs : jbLoop.Count;
                var jbFull = new List<(int, int)>(jbTargetCount);
                for (int n = 0; n < jbTargetCount; n++)
                    jbFull.Add(jbLoop[n % jbLoop.Count]);
                jbLayer.xCombTrack = jbFull;

                // 同步更新 MainWindow.LappingdataTable 该列：按表全花高整列循环写入，
                // 偶数行=Item1、奇数行=Item2，与 GetpathList/ShowData 的行布局一致。
                // 不能只写 jbFull 前几行：层高与表高不一致时会留下旧链块的尾行，导出 KMO(读表) 就与
                // .zkp 的 YarnDigital(读 xCombTrack) 分岔。
                if (lapPairs > 0)
                {
                    for (int p = 0; p < lapPairs; p++)
                    {
                        var lapPair = jbLoop[p % jbLoop.Count];
                        lapTable.Rows[p * 2][lapColName] = lapPair.Item1.ToString();
                        lapTable.Rows[p * 2 + 1][lapColName] = lapPair.Item2.ToString();
                    }
                }
            }
        }

        /// <summary>
        /// 统一的JB11反向逻辑处理
        /// </summary>
        private void JB11_Opposite_Checked(object sender, RoutedEventArgs e)
        {
            JB11_Opposite();

            var senderCb = sender as CheckBox;
            SetOddEvenCoupledLink(senderCb);

            if (mainWin.jacBasicPatternInfo == null)
                return;
            btnApply_Click(null,null);
            InitGui(mainWin.jacBasicPatternInfo);

            if (mainWin.RTbyColorFlag)
            {
                SetClickFlagsAll(clickOddButtonFlag_list, true);
                SetClickFlagsAll(clickEvenButtonFlag_list, true);
            }
        }

        private void JB21_Opposite_Checked(object sender, RoutedEventArgs e)
        {
            JB21_Opposite();

            var senderCb = sender as CheckBox;
            SetOddEvenCoupledLink(senderCb);

            if (mainWin.jacBasicPatternInfo == null)
                return;
            btnApply_Click(null, null);
            InitGui(mainWin.jacBasicPatternInfo);

            if (mainWin.RTbyColorFlag)
            {
                SetClickFlagsAll(clickOddButtonFlag_list, true);
                SetClickFlagsAll(clickEvenButtonFlag_list, true);
            }
        }

        private void JB31_Opposite_Checked(object sender, RoutedEventArgs e)
        {
            JB31_Opposite();

            var senderCb = sender as CheckBox;
            SetOddEvenCoupledLink(senderCb);

            if (mainWin.jacBasicPatternInfo == null)
                return;
            btnApply_Click(null, null);
            InitGui(mainWin.jacBasicPatternInfo);

            if (mainWin.RTbyColorFlag)
            {
                SetClickFlagsAll(clickOddButtonFlag_list, true);
                SetClickFlagsAll(clickEvenButtonFlag_list, true);
            }
        }

        private void JB11_Opposite()
        {
            mainWin.jac1EL_oppositeFlag = (bool)RBR_Front_12.IsChecked || (bool)RBR_Back_12.IsChecked;

            string originalText = JB11.Text;
            if (string.IsNullOrWhiteSpace(originalText)) return;

            string[] parts = (originalText).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
            {
                if (RBR_Front_12.IsChecked == true)
                    originalText = parts[1] + "/" + parts[0] + "//";
            }
            else
            {
                if (RBR_Front_12.IsChecked == true && RBR_Back_12.IsChecked == false)
                {
                    originalText = parts[2] + "/" + parts[1] + "/" + parts[0] + "/" + parts[3] + "//";
                }
                if (RBR_Front_12.IsChecked == false && RBR_Back_12.IsChecked == true)
                {
                    originalText = parts[0] + "/" + parts[3] + "/" + parts[2] + "/" + parts[1] + "//";
                }
                if (RBR_Front_12.IsChecked == true && RBR_Back_12.IsChecked == true)
                {
                    originalText = parts[2] + "/" + parts[3] + "/" + parts[0] + "/" + parts[1] + "//";
                }
            }

            JB12.Text = originalText;
#if ENABLE_SGW
            // 联动模式（未勾选纵列独立）下 JBX.3 跟随 JBX.2；载入中跳过，防覆盖还没载入的库值
            if (!_loadingJBElText && mainWin.oddEvenIndependentFlag == false
                && mainWin.machine?.MachineName?.EndsWith("_T") == true)
                JB13.Text = JB12.Text;
#endif
        }

        private void JB21_Opposite()
        {
            mainWin.jac2EL_oppositeFlag = (bool)RBR_Front_22.IsChecked || (bool)RBR_Back_22.IsChecked;

            string originalText = JB21.Text;
            if (string.IsNullOrWhiteSpace(originalText)) return;

            string[] parts = (originalText).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
            {
                if (RBR_Front_22.IsChecked == true)
                    originalText = parts[1] + "/" + parts[0] + "//";
            }
            else
            {
                if (RBR_Front_22.IsChecked == true && RBR_Back_22.IsChecked == false)
                {
                    originalText = parts[2] + "/" + parts[1] + "/" + parts[0] + "/" + parts[3] + "//";
                }
                if (RBR_Front_22.IsChecked == false && RBR_Back_22.IsChecked == true)
                {
                    originalText = parts[0] + "/" + parts[3] + "/" + parts[2] + "/" + parts[1] + "//";
                }
                if (RBR_Front_22.IsChecked == true && RBR_Back_22.IsChecked == true)
                {
                    originalText = parts[2] + "/" + parts[3] + "/" + parts[0] + "/" + parts[1] + "//";
                }
            }

            JB22.Text = originalText;
#if ENABLE_SGW
            // 联动模式（未勾选纵列独立）下 JBX.3 跟随 JBX.2；载入中跳过，防覆盖还没载入的库值
            if (!_loadingJBElText && mainWin.oddEvenIndependentFlag == false
                && mainWin.machine?.MachineName?.EndsWith("_T") == true)
                JB23.Text = JB22.Text;
#endif
        }

        private void JB31_Opposite()
        {
            mainWin.jac3EL_oppositeFlag = (bool)RBR_Front_32.IsChecked || (bool)RBR_Back_32.IsChecked;

            string originalText = JB31.Text;
            if (string.IsNullOrWhiteSpace(originalText)) return;

            string[] parts = (originalText).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
            {
                if (RBR_Front_32.IsChecked == true)
                    originalText = parts[1] + "/" + parts[0] + "//";
            }
            else
            {
                if (RBR_Front_32.IsChecked == true && RBR_Back_32.IsChecked == false)
                {
                    originalText = parts[2] + "/" + parts[1] + "/" + parts[0] + "/" + parts[3] + "//";
                }
                if (RBR_Front_32.IsChecked == false && RBR_Back_32.IsChecked == true)
                {
                    originalText = parts[0] + "/" + parts[3] + "/" + parts[2] + "/" + parts[1] + "//";
                }
                if (RBR_Front_32.IsChecked == true && RBR_Back_32.IsChecked == true)
                {
                    originalText = parts[2] + "/" + parts[3] + "/" + parts[0] + "/" + parts[1] + "//";
                }
            }

            JB32.Text = originalText;
#if ENABLE_SGW
            // 联动模式（未勾选纵列独立）下 JBX.3 跟随 JBX.2；载入中跳过，防覆盖还没载入的库值
            if (!_loadingJBElText && mainWin.oddEvenIndependentFlag == false
                && mainWin.machine?.MachineName?.EndsWith("_T") == true)
                JB33.Text = JB32.Text;
#endif
        }

        //对拉联动奇偶独立设置
        private void SetOddEvenCoupledLink(CheckBox checkBox)
        {
            if (checkBox.IsChecked == false)
            {
                bool allUnchecked = true;
                foreach (var cb in new[] { RBR_Front_12, RBR_Back_12, RBR_Front_22, RBR_Back_22, RBR_Front_32, RBR_Back_32 })
                {
                    if (cb.IsChecked == true)
                    {
                        allUnchecked = false;
                        break; // 发现有一个选中了，就不需要再判断了
                    }
                }

                if (allUnchecked && mainWin.CurrentCheckBox2Mode == CheckBox2Mode.Linked)
                {
                    Independent.IsChecked = false;
                    mainWin.oddEvenIndependentFlag = false;
                }

                if(allUnchecked && mainWin.patternModel == Global_PTNMODEL.PTNMODEL_CROSS_PULL)
                    mainWin.patternModel = Global_PTNMODEL.PTNMODEL_MESH;
            }
            else
            {
                Independent.IsChecked = true;
                mainWin.oddEvenIndependentFlag = true;
                mainWin.patternModel = Global_PTNMODEL.PTNMODEL_CROSS_PULL;
            }
        }

        private void HT_inverse_Click(object sender, RoutedEventArgs e)
        {
            if (HT_inverse.IsChecked == true)
                mainWin.HTinverseFlag = true;
            else
                mainWin.HTinverseFlag = false;

            InitGui(mainWin.jacBasicPatternInfo);
        }

        /// <summary>
        /// 全纵列RT 或 奇纵列RT
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void comboOddRT_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.RemovedItems.Count == 0) return;

            var s = sender as System.Windows.Controls.ComboBox;
            int colorIndex = (int)s.Tag;

            //if (!clickOddButtonFlag_list[itemIndex_oddRT])
            {
                Match match = Regex.Match(s.SelectedValue.ToString(), @":(.*)");
                string selectedRT = match.Success ? match.Groups[1].Value : string.Empty;
                Model.Models.OrgCodeConfigData orgCodeConfig;

                if (mainWin.oddEvenIndependentFlag)     //奇纵列
                {
                    for (int jacIndex = 0; jacIndex < mainWin.jacBarNum; jacIndex++)
                    {
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex, 1, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                        {
                            if (orgCodeConfig.OffCode != null)      //奇数针
                            {
                                orgCodeConfig.ColorRT = int.Parse(selectedRT);
                                mainWin.jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
                            }
                        }
                        else
                            mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex].ColorRT = int.Parse(selectedRT);
                    }
                }
                else    //全纵列
                {
                    for (int jacIndex = 0; jacIndex < mainWin.jacBarNum; jacIndex++)
                    {
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex, 2, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                            continue;
                        mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex].ColorRT = int.Parse(selectedRT);
                    }
                }
            }
            itemIndex_oddRT++;
            //Console.WriteLine("itemIndex_oddRT=" + itemIndex_oddRT);
            if (itemIndex_oddRT >= items.Count)   //|| !clickButtonFlag_list[itemIndex]
            {
                itemIndex_oddRT = 0;
                SetClickFlagsAll(clickOddButtonFlag_list, false);
            }
        }

        /// <summary>
        /// 奇偶纵列独立设定 已设为true
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void comboEvenRT_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.RemovedItems.Count == 0) return;

            var s = sender as System.Windows.Controls.ComboBox;
            int colorIndex = (int)s.Tag;

            //if (!clickEvenButtonFlag_list[itemIndex_evenRT])
            {
                Match match = Regex.Match(s.SelectedValue.ToString(), @":(.*)");
                string selectedRT = match.Success ? match.Groups[1].Value : string.Empty;
                Model.Models.OrgCodeConfigData orgCodeConfig;

                if (mainWin.oddEvenIndependentFlag)     //偶纵列，只有勾选奇偶纵列独立设置才会进入此函数
                {
                    for (int jacIndex = 0; jacIndex < mainWin.jacBarNum; jacIndex++)
                    {
                        orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex, 0, out orgCodeConfig);
                        if (orgCodeIndex == -1)
                            continue;
                        mainWin.jacBasicPatternInfo.OrgCode[orgCodeIndex].ColorRT = int.Parse(selectedRT);
                    }
                }
            }
            itemIndex_evenRT++;
            //Console.WriteLine("itemIndex_evenRT=" + itemIndex_evenRT);
            if (itemIndex_evenRT >= items.Count) // || !clickButtonFlag_list[itemIndex]
            {
                itemIndex_evenRT = 0;
                SetClickFlagsAll(clickEvenButtonFlag_list, false);
            }
        }

        private void comboOddRT_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {

        }

        /// <summary>
        /// 切换基本组织模板
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void comApplyTemplate_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var comboBox = sender as System.Windows.Controls.ComboBox;
            // 占位“请选择”项不参与模板查询（与组织覆盖首项同语义），保持原置空早退口径
            if (!(comboBox.SelectedItem is BasicTemplateItem selectedItem) || !selectedItem.CanDelete)
            {
                mainWin.basicPatternTemplate = null;
                return;
            }

            string selectedmachineName = selectedItem.Name;

            //主表 t_jacbasicpatterninfo 的显式列名 SELECT 带 RowCourse（2026-11-30 起该列从 t_orgcodeconfig 改挂这张表），老库缺列整条被拒；查询前幂等补列（进程内 once）
            ProgramInitHelper.EnsureSchemaColumns();
            mainWin.basicPatternTemplate = _db.Queryable<JacBasicPatternData>()
                                      .Includes(a => a.OrgCode)
                                      .First(a => a.TemplateName == selectedmachineName);

            if (mainWin.machine.JacBarNum < 3)
            {
                mainWin.basicPatternTemplate.JB31 = null;
                mainWin.basicPatternTemplate.JB32 = null;
                if (mainWin.machine.JacBarNum < 2)
                {
                    mainWin.basicPatternTemplate.JB21 = null;
                    mainWin.basicPatternTemplate.JB22 = null;
                }
            }
        }
        /// <summary>
        /// 应用选中的基本组织模板
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void btnApplyTemplate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (mainWin.jacBasicPatternInfo == null || mainWin.basicPatternTemplate == null)
                    return;
                if (mainWin.jacBasicPatternInfo == mainWin.basicPatternTemplate)
                {
                    MessageBox.Show((string)Application.Current.FindResource("NoNeedToSwitch"));
                    return;
                }

                if (mainWin.basicPatternTemplate.SelectedLayoutType != mainWin.jacBasicPatternInfo.SelectedLayoutType)
                {
                    MessageBox.Show((string)Application.Current.FindResource("CannotSwitch"));
                    return;
                }

                if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_MESH || mainWin.patternModel == Global_PTNMODEL.PTNMODEL_CROSS_PULL
                    && mainWin.basicPatternTemplate.PatternModel == Global_PTNMODEL.PTNMODEL_MESH || mainWin.basicPatternTemplate.PatternModel == Global_PTNMODEL.PTNMODEL_CROSS_PULL)
                {
                    mainWin.patternModel = mainWin.basicPatternTemplate.PatternModel;
                }
                else
                {
                    MessageBox.Show((string)Application.Current.FindResource("CannotSwitch"));
                    return;
                }

                int notEmptyCount = 0;
                if (!string.IsNullOrWhiteSpace(mainWin.basicPatternTemplate.JB11)) notEmptyCount++;
                if (!string.IsNullOrWhiteSpace(mainWin.basicPatternTemplate.JB12)) notEmptyCount++;
                if (!string.IsNullOrWhiteSpace(mainWin.basicPatternTemplate.JB21)) notEmptyCount++;
                if (!string.IsNullOrWhiteSpace(mainWin.basicPatternTemplate.JB22)) notEmptyCount++;
                if (!string.IsNullOrWhiteSpace(mainWin.basicPatternTemplate.JB31)) notEmptyCount++;
                if (!string.IsNullOrWhiteSpace(mainWin.basicPatternTemplate.JB32)) notEmptyCount++;
                if (mainWin.jacBarNum != notEmptyCount / 2)
                {
                    MessageBox.Show((string)Application.Current.FindResource("JanBarNumPrompt"));
                    return;
                }

                mainWin.jacBasicPatternInfo = mainWin.basicPatternTemplate;
                if (mainWin.jacBasicPatternInfo.CrossPull.IsNullOrEmpty())
                    mainWin.crosspull_list = new List<(bool, bool)> { (false, false), (false, false), (false, false) };
                else
                {
                    var matches = Regex.Matches(mainWin.jacBasicPatternInfo.CrossPull, @"\((true|false),\s*(true|false)\)");

                    mainWin.crosspull_list = matches.Cast<Match>()
                        .Select(m => (bool.Parse(m.Groups[1].Value), bool.Parse(m.Groups[2].Value)))
                        .ToList();
                }
                RBR_Front_12_check = GetCrosspullAt(mainWin.crosspull_list, 0).Item1;
                RBR_Back_12_check = GetCrosspullAt(mainWin.crosspull_list, 0).Item2;
                RBR_Front_22_check = GetCrosspullAt(mainWin.crosspull_list, 1).Item1;
                RBR_Back_22_check = GetCrosspullAt(mainWin.crosspull_list, 1).Item2;
                RBR_Front_32_check = GetCrosspullAt(mainWin.crosspull_list, 2).Item1;
                RBR_Back_32_check = GetCrosspullAt(mainWin.crosspull_list, 2).Item2;

                InitGui(mainWin.jacBasicPatternInfo);

                InvalidateAllJacCombCanvas();
                mainWin.CreateConnectJacCombNew();

                GetJB_ELText();
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("SaveFailure") + ex.Message);
            }

        }
        /// <summary>
        /// 保存基本组织模板
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void btnSaveTemplate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                InputMessage inputMessage = new InputMessage { Owner = this };   // 本类是 Window，居中基准取自身；InputMessage 默认 CenterOwner 故 Owner 不可缺
                inputMessage.ShowDialog();
                if (inputMessage.DialogResult != true) return;
                if (inputMessage.Tag.IsNullOrEmpty())
                {
                    MessageBox.Show((string)Application.Current.FindResource("TemplateNamePrompt"));
                    return;
                }
                string name = inputMessage.Tag.ToString();

                //不能与默认模板同名
                if (name == "1*2网孔模板"
                    || name == "1*4网孔模板"
                    || name == "2*2网孔模板"
                    || name == "2*4网孔模板"
                    || name == "1*2对拉模板"
                    || name == "1*4对拉模板"
                    || name == "2*2对拉模板"
                    || name == "2*4对拉模板")
                {
                    MessageBox.Show((String)Application.Current.FindResource("DuplicateTemplateName"),
               (String)Application.Current.FindResource("Prompt"), MessageBoxButton.YesNo, MessageBoxImage.Error);
                    return;
                }

                mainWin.jacBasicPatternInfo.MachineName = mainWin.machine.MachineName;
                mainWin.jacBasicPatternInfo.PatternModel = mainWin.patternModel;
                mainWin.crosspull_list = new List<(bool, bool)>
                {
                    ((bool)RBR_Front_12.IsChecked,(bool)RBR_Back_12.IsChecked),
                    ((bool)RBR_Front_22.IsChecked,(bool)RBR_Back_22.IsChecked),
                    ((bool)RBR_Front_32.IsChecked,(bool)RBR_Back_32.IsChecked)
                };
                mainWin.jacBasicPatternInfo.CrossPull = GetCrossPullListToString(mainWin.crosspull_list);

                mainWin.jacBasicPatternInfo.JB11 = JB11.Text.Trim();
                mainWin.jacBasicPatternInfo.JB12 = JB12.Text.Trim();

                mainWin.jacBasicPatternInfo.JB21 = JB21.Text.Trim();
                mainWin.jacBasicPatternInfo.JB22 = JB22.Text.Trim();

                mainWin.jacBasicPatternInfo.JB31 = JB31.Text.Trim();
                mainWin.jacBasicPatternInfo.JB32 = JB32.Text.Trim();
#if ENABLE_SGW
                if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                {
                    mainWin.jacBasicPatternInfo.JB13 = JB13.Text.Trim();
                    mainWin.jacBasicPatternInfo.JB23 = JB23.Text.Trim();
                    mainWin.jacBasicPatternInfo.JB33 = JB33.Text.Trim();
                }
#endif
                //判断是否包含相同模板名称
                if (_db.Queryable<JacBasicPatternData>()
                      .Where(a => a.TemplateName == name)
                      .Any())
                {
                    MessageBoxResult result = MessageBox.Show((String)Application.Current.FindResource("TemplateName"),
                   (String)Application.Current.FindResource("ConfirmSave"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (result == MessageBoxResult.Yes)
                    {
                        if (!mainWin.SaveBasicPatternToTemplate())
                        {
                            MessageBox.Show((string)Application.Current.FindResource("SaveFailure"));
                            return;
                        }
                    }
                    else
                        return;
                }
                else
                {
                    if (!mainWin.SaveAsBasicPatternToTemplate(name))
                    {
                        MessageBox.Show((string)Application.Current.FindResource("SaveFailure"));
                        return;
                    }
                }
                //更新下拉框（旧 ItemsSource=BasicTemplateNames 一行与下行 BindComboBoxData 重复，已去）
                BindComboBoxData(name);
                MessageBox.Show((string)Application.Current.FindResource("SaveSuccess"));
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("SaveFailure") + ex.Message);
            }
        }

        /// <summary>
        /// 下拉列表行内✕按下：拦截 PreviewMouseLeftButtonDown 并置 Handled——
        /// ComboBox 在左键按下时就会选中该项并准备收起下拉，若走 Click，鼠标抬起时弹出层已拆、事件多半不触发；
        /// 拦下后既不改当前选中项也不关下拉，直接按悬停行的模板名执行删除（与组织覆盖同机制）。
        /// </summary>
        private void DeleteTemplateItem_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (sender is Button btn && btn.DataContext is BasicTemplateItem item && item.CanDelete)
                DeleteTemplateByName(item.Name);
        }
        
        /// <summary>
        /// 删除基本组织模板（原 btnDeleteTemplate_Click 重构：删除入口移入下拉列表行内✕，按模板名定位）。
        /// </summary>
        private void DeleteTemplateByName(string templateName)
        {
            if (string.IsNullOrWhiteSpace(templateName))
                return;
        
            //同下 BindComboBoxData：主表全列 SELECT（含 RowCourse）前先补列（进程内 once）
            ProgramInitHelper.EnsureSchemaColumns();
            JacBasicPatternData jac = _db.Queryable<JacBasicPatternData>()
                                      .Includes(a => a.OrgCode)
                                      .First(a => a.TemplateName == templateName);
            if (jac == null)
                return;
        
            if (jac.TemplateName == "1*2网孔模板" || jac.TemplateName == "1*4网孔模板"
                || jac.TemplateName == "2*2网孔模板" || jac.TemplateName == "2*4网孔模板"
                || jac.TemplateName == "1*2对拉模板" || jac.TemplateName == "1*4对拉模板"
                || jac.TemplateName == "2*2对拉模板" || jac.TemplateName == "2*4对拉模板")
            {
                MessageBox.Show((string)Application.Current.FindResource("TemplatePrompt"));
                return;
            }

            _db.DeleteNav(jac).Include(a => a.OrgCode).ExecuteCommand();
            // 删的正是当前选中模板时清空下拉选中，让 BindComboBoxData 重挑默认项，避免旧对象悬空
            if ((comApplyTemplate.SelectedItem as BasicTemplateItem)?.Name == templateName)
                comApplyTemplate.SelectedItem = null;
            MessageBox.Show((string)Application.Current.FindResource("DeletedSuccessfully"));
            BindComboBoxData();//更新下拉框
        }
        
        /// <summary>
        /// 下拉数据源封装：模板名列表 → BasicTemplateItem，首项补“请选择”占位（CanDelete=false、不可删，
        /// 对应旧 XAML 里 IsEnabled=False 的 CompositeCollection 占位项）。占位文案随当前语言资源实时取。
        /// </summary>
        private static List<BasicTemplateItem> PopulateTemplateItems(IEnumerable<string> names)
        {
            var items = new List<BasicTemplateItem>
            {
                new BasicTemplateItem { Name = Application.Current.TryFindResource("PlsSelect") as string ?? "请选择", CanDelete = false }
            };
            items.AddRange(names.Distinct().Select(n => new BasicTemplateItem { Name = n, CanDelete = true }));
            return items;
        }
        
        /// <summary>
        /// 按模板名选中下拉项（数据源改为 BasicTemplateItem 后，字符串赋值不再命中，统一走名称匹配）。
        /// </summary>
        private void SelectTemplateByName(string name)
        {
            comApplyTemplate.SelectedItem = (comApplyTemplate.ItemsSource as IEnumerable<BasicTemplateItem>)
                                            ?.FirstOrDefault(a => a.Name == name);
        }
        
        private void BindComboBoxData(string selectedName = null)
        {
            //主实体 JacBasicPatternData 显式列名 SELECT 会带上 t_jacbasicpatterninfo 的 RowCourse（+ JB13 组），老库缺列整条被拒；查询前幂等补列（进程内 once，多处挂载不重复查库）
            ProgramInitHelper.EnsureSchemaColumns();
            mainWin.BasicPatternInfos = _db.Queryable<JacBasicPatternData>()
                                            .Includes(a => a.OrgCode)
                                            .Where(a => a.RowCourse == mainWin.designRowCourse)   //只取当前 F 的模板，与 InitBasicPatternInfo 同口径
                                            .ToList();

            var templateNameList = mainWin.BasicPatternInfos.Select(a => a.TemplateName).ToList();
            comApplyTemplate.ItemsSource = PopulateTemplateItems(templateNameList);
        
            if (!string.IsNullOrEmpty(selectedName) && templateNameList.Contains(selectedName))
            {
                SelectTemplateByName(selectedName);
                mainWin.jacBasicPatternInfo = mainWin.BasicPatternInfos.FirstOrDefault(a => a.TemplateName == selectedName);
                return; 
            }

            string targetItem = mainWin.BasicPatternInfos.FirstOrDefault(a => a.MachineName == mainWin.machine.MachineName
                                         && a.PatternModel == mainWin.patternModel
                                         && a.SelectedLayoutType == (int)mainWin.selectedLayoutType
                                         && a.RowCourse == mainWin.designRowCourse)?.TemplateName;

            if (targetItem != null)
            {
                SelectTemplateByName(targetItem);
                mainWin.jacBasicPatternInfo = mainWin.BasicPatternInfos.FirstOrDefault(a => a.TemplateName == targetItem);
            }
            else
            {
                var defaultInfo = mainWin.BasicPatternInfos.FirstOrDefault(a => a.SelectedLayoutType == (int)mainWin.selectedLayoutType
                                         && a.RowCourse == mainWin.designRowCourse);
                if (defaultInfo != null)
                {
                    mainWin.jacBasicPatternInfo = defaultInfo;
                    SelectTemplateByName(defaultInfo.TemplateName);
                }
            }
        }

        private string GetCrossPullListToString(List<(bool, bool)> crosspull_list)
        {
            string result = string.Join(",",
            crosspull_list.Select(t => $"({t.Item1.ToString().ToLower()},{t.Item2.ToString().ToLower()})")
	        );
            return result;
        }

        private void JB11ChangeBasicPattern(object sender, TextChangedEventArgs e)
        {
            if (JB11.Text.IsNullOrEmpty()) return;
            JB11_Opposite();
        }

        private void JB21ChangeBasicPattern(object sender, TextChangedEventArgs e)
        {
            if (JB21.Text.IsNullOrEmpty()) return;
            JB21_Opposite();
        }
        private void JB31ChangeBasicPattern(object sender, TextChangedEventArgs e)
        {
            if (JB31.Text.IsNullOrEmpty()) return;
            JB31_Opposite();
        }

        private void RectangleBtn_Click(object sender, RoutedEventArgs e)
        {
            if (CurrentSelectedColor.IsNullOrEmpty())
            {
                MessageBox.Show("当前未有选中项！");
                return;
            }

            //获取当前点击色块的颜色号
            var s = sender as Button;
            var colorIndex = s.Tag.ObjToInt();
            OrgCodeConfigData orgCodeConfig;
            if (mainWin.oddEvenIndependentFlag)
            {
                orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, curJacIndex, curOffCodeIndex, out orgCodeConfig);
            }
            else
            {
                orgCodeIndex = mainWin.GetOrgCodeFromColor(colorIndex, curJacIndex, 2, out orgCodeConfig);
            }
            //赋值给当前UI
            if (!orgCodeConfig.IsNullOrEmpty())
            {
                char[] charArray = BuildOffCodeChars(orgCodeConfig);
                OffCodeSet(charArray, mainWin.jacOutRow, curOffCodeIsBackBedFlag);
                //更新
                Update_HT();
            }
            else
            {
                MessageBox.Show("未找到有效信息！");
                return;
            }
        }

        private void comboThreeRT_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

        }

        private void Independent_Click(object sender, RoutedEventArgs e)
        {
            if (Independent.IsChecked == true)
            {
                mainWin.oddEvenIndependentFlag = true;
                mainWin.CurrentCheckBox2Mode = CheckBox2Mode.Independent;
            }
            else
            {
                //对拉工艺
                bool allUnchecked = true;
                foreach (var cb in new[] { RBR_Front_12, RBR_Back_12, RBR_Front_22, RBR_Back_22, RBR_Front_32, RBR_Back_32 })
                {
                    if (cb.IsChecked == true)
                    {
                        allUnchecked = false;
                        break; // 发现有一个选中了，就不需要再判断了
                    }
                }

                if (!allUnchecked)
                {
                    var confirm = MessageBox.Show((string)Application.Current.FindResource("CrossPullPrompt"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (confirm == MessageBoxResult.Yes)
                    {
                        foreach (var cb in new[] { RBR_Front_12, RBR_Back_12, RBR_Front_22, RBR_Back_22, RBR_Front_32, RBR_Back_32 })
                        {
                            if (cb.IsChecked == true)
                                cb.IsChecked = false;
                        }
                    }
                    else
                    {
                        Independent.IsChecked = true;
                        mainWin.oddEvenIndependentFlag = true;
                        return;
                    }
                }
                Independent.IsChecked = false;
                mainWin.oddEvenIndependentFlag = false;
                mainWin.CurrentCheckBox2Mode = CheckBox2Mode.Linked;
            }

            if (mainWin.jacBasicPatternInfo == null)
                return;

            InitGui(mainWin.jacBasicPatternInfo);

            if (mainWin.RTbyColorFlag)
            {
                SetClickFlagsAll(clickOddButtonFlag_list, true);
                SetClickFlagsAll(clickEvenButtonFlag_list, true);
            }
        }

        private void RT_color_Click(object sender, RoutedEventArgs e)
        {
            if (RT_color.IsChecked == true)
                mainWin.RTbyColorFlag = true;
            else
                mainWin.RTbyColorFlag = false;

            InitGui(mainWin.jacBasicPatternInfo);

            SetClickFlagsAll(clickOddButtonFlag_list, true);
            SetClickFlagsAll(clickEvenButtonFlag_list, true);
        }

        private void btnUpdate_Click(object sender, RoutedEventArgs e)
        {
            Update_HT();
        }
		
        private void Update_HT()
        {
            if (mainWin.jacBasicPatternInfo == null)
                return;

            string offString = string.Empty;
            string input_offcode = offCode1.Content.ToString() +
                        offCode2.Content.ToString() +
                        offCode3.Content.ToString() +
                        offCode4.Content.ToString() +
                        offCode5.Content.ToString() +
                        offCode6.Content.ToString() +
                        offCode7.Content.ToString() +
                        offCode8.Content.ToString();
            string offCode = input_offcode.Replace("-", "");

            int selOrgCodeIndex = 0;
            //int OddNeedle = 0;
            
#if ENABLE_SGW
            if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
            {
                offCode = offCode
                    .Replace("T1", "1")   // 先替换长的
                    .Replace("T2", "2")
                    .Replace("T", "1")    // 再替换短的
                    .Replace("H", "0");
            }
#endif
            selOrgCodeIndex = mainWin.jacBasicPatternInfo.OrgCode.FindIndex(x => x.ColorIndex == (int)selectColorNumber.Content && x.JacIndex == curJacIndex && x.OddNeedle == curOffCodeIndex);
            if (selOrgCodeIndex != -1)
            {
                mainWin.jacBasicPatternInfo.OrgCode[selOrgCodeIndex].OffCode = offCode;
            }
            else 
            {
                OrgCodeConfigData orgCodeConfig = new OrgCodeConfigData()
                {
                    OrgColor = GetStandardColorHex((int)selectColorNumber.Content),
                    ColorIndex = (int)selectColorNumber.Content,
                    JacIndex = curJacIndex,
                    OddNeedle = curOffCodeIndex,
                    ColorRT = 0,
                    ColorOddRT = 0,
                    ColorEvenRT = 0,
                    OffCode = offCode,
                    PatternModel = mainWin.patternModel
                };
                mainWin.jacBasicPatternInfo.OrgCode.Add(orgCodeConfig);
            }

            //此处原有“重查 OrgCode 取 charArray 并调用 OffCodeSet 把 OffCode 回写进 offCode1~8”的逻辑，已整段移除：本方法末尾 InitGui(jacBasicPatternInfo) 会整体重建这套控件，
            //回写属冗余；且重查的 FindIndex 只带 ColorIndex+JacIndex、缺上方写入处的 OddNeedle 条件，奇偶独立模式下同一颜色+同一梳会有奇/偶两条记录，重查轻易取到另一条的 OffCode
            //反而会用错数据覆盖用户刚输入的值——将来若确需在此就地回写，先把重查条件补齐成与写入处一致的三键（ColorIndex+JacIndex+OddNeedle）。

            if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)//提点工艺
            {
                if (curOffCodeIsBackBedFlag)     //后针床
                    offCode = offCode3.Content.ToString() +
                        offCode4.Content.ToString() +
                        offCode7.Content.ToString() +
                        offCode8.Content.ToString();
                else
                    offCode = offCode1.Content.ToString() +
                        offCode2.Content.ToString() +
                        offCode5.Content.ToString() +
                        offCode6.Content.ToString();

                offString = DowithCombString(offCode, curOffStr);
                imgX.Source = ClsSimulation2D.Simulation2DDrawToImg(offString, w1, w2,
                    h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, 1, GetHTinverseAt(curJacIndex));
            }
            offString = DowithCombString(offCode, curOffStr);
            imgX.Source = ClsSimulation2D.Simulation2DDrawToImg(offString, w1, w2,
                h1, h2, 80, 64, needleDistance, Colors.Red, 100, 84, mainWin.needleBedNum, GetHTinverseAt(curJacIndex));


            //InitGui(mainWin.jacBasicPatternInfo);
             s.Source = imgX.Source;//直接赋值图片信息直接省去InitGui的大量运算
            if (mainWin.Simulation_2DButton.IsChecked == true)
            {
                mainWin.UpdateDraw2D();
            }

            //同 btnOk/btnApply：清空范围交由 InvalidateAllJacCombCanvas 按数组与集合的实际长度走，
            //不再写死 6（编译成双贾卡时 JacCombCanvasAll 只有 4 项，本方法又无 try 包裹）。
            InvalidateAllJacCombCanvas();
            mainWin.CreateConnectJacCombNew();
        }
        
        /// <summary>
        /// 「同一把贾卡两个工位的链块串是否不一致」判据，任一侧为空就不算差异。
        /// 【为什么要跳过空串】第三工位格已按「机型有没有启用的 JBx.3 梳」决定显示（见 GetJB_ELText 里的
        /// enabledThirdStations 门控），_T 机型把 .3 梳的「使用」改成 0 后 JBx3 恒为空；而未勾选纵列独立时
        /// JBx3 又只在 .2 被编辑才跟随（见 JB11_Opposite 等对拉处理器），空串与 "1-0/1-1/" 必然不等，
        /// 会让每次「确定/应用」都弹出“同一梳的 EL 数据不同，是否启用奇偶独立”，把没用第三工位的机器误报成配置差异。
        /// 空 ⇒ 不比较，三把一致的判据就自动退回只比 .1/.2（即两工位口径）。
        /// </summary>
        private static bool IsJacElTextDifferent(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
                return false;   //任一格为空（该工位没数据 / 该格按逻辑不显示）⇒ 不参与差异判定
            return a != b;
        }

        private bool Updata_oddEvenIndependent()
        {
            bool verifyIndependent = false;
            // .3(第三工位)串差异也要触发“独立设置”提示；用 _T 运行时门限定，非 _T 机型判据逐位不变
            bool sgwDiff = false;
#if ENABLE_SGW
            if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                sgwDiff = IsJacElTextDifferent(JB11.Text, JB13.Text) || IsJacElTextDifferent(JB13.Text, JB12.Text)
                       || IsJacElTextDifferent(JB21.Text, JB23.Text) || IsJacElTextDifferent(JB23.Text, JB22.Text)
                       || IsJacElTextDifferent(JB31.Text, JB33.Text) || IsJacElTextDifferent(JB33.Text, JB32.Text);
#endif
            if ((IsJacElTextDifferent(JB11.Text, JB12.Text) || IsJacElTextDifferent(JB21.Text, JB22.Text) || IsJacElTextDifferent(JB31.Text, JB32.Text) || sgwDiff)
                && mainWin.oddEvenIndependentFlag == false)
            {
                System.Windows.Forms.DialogResult result = System.Windows.Forms.MessageBox.Show(
                    (string)Application.Current.FindResource("ELDataOfTheSame"),
                    (string)Application.Current.FindResource("Prompt"),
                    System.Windows.Forms.MessageBoxButtons.YesNo,
                    System.Windows.Forms.MessageBoxIcon.Question);
                if (result == System.Windows.Forms.DialogResult.Yes)
                {
                    mainWin.oddEvenIndependentFlag = true;
                    Independent.IsChecked = true;
                }
                else
                {
                    mainWin.oddEvenIndependentFlag = false;
                    Independent.IsChecked = false;
                }
                verifyIndependent = true;//存在奇偶不同且未勾选奇偶独立设置
                Independent_Click(null, null);
            }
            return verifyIndependent;
        }
    }

    /// <summary>
    /// comApplyTemplate 的下拉条目（与组织覆盖 PatternEditPanel.CoverTemplateItem 同构）：
    /// 不再放裸字符串，Name 供显示与删除定位，CanDelete 标记首项“请选择”不可删
    /// （XAML 悬停触发器据此隐藏行内✕）。ToString 返回 Name：收起态标题区即便走默认文本呈现也显示模板名。
    /// </summary>
    public class BasicTemplateItem
    {
        public string Name { get; set; }
        public bool CanDelete { get; set; }
        public override string ToString() => Name ?? "";
    }

    public class YourViewModelOrWindow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
    /// <summary>
    /// 当前选中的色块信息
    /// </summary>
    public class SelectedJacColorInfo
    {
        /// <summary>
        /// 组织索引 (例如 "jac_1" 对应 0)
        /// </summary>
        public int JacIndex { get; set; }

        /// <summary>
        /// 颜色号
        /// </summary>
        public int ColorIndex { get; set; }

        /// <summary>
        /// 选中的颜色对象
        /// </summary>
        public Color Color { get; set; }

        /// <summary>
        /// 颜色的十六进制
        /// </summary>
        public string ColorHex { get; set; }

        /// <summary>
        /// 是否为奇数针
        /// </summary>
        public int curOffCodeIndex { get; set; }

        /// <summary>
        /// 是否在后针床
        /// </summary>
        public bool IsBackBedFlag { get; set; }

        /// <summary>
        ///  Image 控件的名称 
        /// </summary>
        public string ControlName { get; set; }
    }
}
