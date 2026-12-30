using Serilog;
using SqlSugar;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WarpKnittingCAD.Model;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;

namespace WarpKnittingCAD
{
    /// <summary>
    /// NewCreateWindow.xaml 的交互逻辑
    /// </summary>
    public partial class NewCreateWindow : Window
    {
        MainWindow mainWin = Application.Current.MainWindow as MainWindow;
        //MainWindow mainWin;
        public bool IsOpen { get; set; } = false;   //是否打开工艺
        public List<MachineData> Machines 
        {
            get
            {
                return mainWin.machines;
            }
        }
        public ObservableCollection<GuideBarsInfo> SelectedGuideBars { get; set; }

        private ISqlSugarClient _db { get => DbHelper.Instance.Db; }

        private ObservableCollection<string> MachineNames
        {
            get
            {
                return new ObservableCollection<string>(mainWin.machines.Select(a => a.MachineName).Distinct().ToList());
            }
        }

        public ObservableCollection<MachineData> ConfigMachines { get; set; }

        /// <summary>本窗口当前生效的意匠横列数。构造时取会话现值（与 comboDesignRowCourse 的初值同源），
        /// 用户每改一次 F 就跟着更新，用来把「改 F 之前已定的行数」按新 F 折回花高。</summary>
        private int _rowCourseOnOpen = 2;
        /// <summary>打开 .bmp 时位图的像素行数（这条路径的固定量，0 表示不适用）。由构造时的 花高÷旧F 反推，
        /// 与 MainWindow L13035 的 PtnHeightOf(PixelHeight) 互为逆运算，F=1、F=2 都能精确还原原值。</summary>
        private int _bmpPixelRows;
        /// <summary>新建工艺的默认位图行数：XAML L67 把花高框写死成 20，而当时全机型默认 F=2，
        /// 按不变式 newPtnHeight == 行数 × F 反推就是 10 行。初始花高只按这个行数 × 当前 F 给值。</summary>
        private const int NewProjectDefaultRows = 10;
        public NewCreateWindow(MainWindow mainWindow)
        {
            _isCodeUpdating = true;  // 设置标志，表示接下来的更改是代码触发的
            InitializeComponent();
            this.Owner = mainWindow;
            mainWin = mainWindow;

            try
            {
                //按「机型参数配置」页调好的本机顺序取机型（规则唯一入口见 MachineOrderStore）：
                //下面 comboMachineName 的 ItemsSource 是 MachineNames，它从 mainWin.machines 实时投影，
                //所以这里排好序，机型下拉就是自定义顺序；L81/L112 的 GetMachine 也已同样排序，不会把它冲回库自然序。
                var machineDatas = MachineOrderStore.SortBySavedOrder(_db.Queryable<MachineData>().Includes(m => m.GuideBars).ToList(), x => x.Id);
            	mainWin.machines = new List<MachineData>(machineDatas);

                comboMachineName.ItemsSource = MachineNames;
                // SelectedValue may be null during initialization, guard against null and fallback to first machine name
                var selectedMachineName = comboMachineName?.SelectedValue?.ToString() ?? (mainWin.machines != null && mainWin.machines.Count > 0 ? mainWin.machines[0].MachineName : string.Empty);
                comboBarConfig.ItemsSource = ConfigMachines = new ObservableCollection<MachineData>(mainWin.machines.Where(a => a.MachineName == selectedMachineName).ToList());

                DataContext = this;
                if (mainWin.openNewFileFlag)  // && !mainWin.openBMPFileFlag
                {
                    //已打开的文件 //打开bin/dzc/szc/sc3/bmp文件
                    txtProductName.Text = mainWin.productName.RemoveLineBreaks();
                    txtGauge.Text = mainWin.machineGauge.RemoveLineBreaks();
                    txtPatternWidth.Text = mainWin.newPtnWidth.ToString();
                    txtPatternHeight.Text = mainWin.newPtnHeight.ToString();

                    if (mainWin.openBMPFileFlag)
                    {
                        comboMachineName.SelectedIndex = 0;
                        mainWin.needleBedNum = Global_BTYPE.BTYPE_SNB;
                    }
                    else
                    {
                        mainWin.GetMachine(mainWin.machineName);
                    	if (mainWin.machine.IsNullOrEmpty()) return;
                        comboMachineName.ItemsSource = MachineNames;
                        if (mainWin.machine.MachineName == "")
                        {
                            comboMachineName.SelectedIndex = 0;
                            mainWin.needleBedNum = Global_BTYPE.BTYPE_SNB;
                        }
                        else
                            comboMachineName.SelectedItem = mainWin.machineName = mainWin.machine.MachineName;
                    }
                    if (mainWin.openBINFileFlag)
                        patternModel.IsEnabled = false;

                    if (mainWin.needleBedNum == Global_BTYPE.BTYPE_SNB)
                        comboJacFabricInfo.SelectedIndex = 0;
                    else
                        comboJacFabricInfo.SelectedIndex = 3;

                    txtWalesDensity.Text = mainWin.horDensity.ToString();
                    txtCoursesDensity.Text = mainWin.verDensity.ToString();
                }
                else if (mainWin.checkPtnSetFlag)
                {
                    txtProductName.Text = mainWin.productName;
                    txtGauge.Text = mainWin.machineGauge;
                    txtPatternWidth.Text = mainWin.newPtnWidth.ToString();
                    txtPatternHeight.Text = mainWin.newPtnHeight.ToString();
                    txtPatternWidth.IsEnabled = false;
                    txtPatternHeight.IsEnabled = false;

                    mainWin.GetMachine(mainWin.machineName);
                	if (mainWin.machine.IsNullOrEmpty()) return;

                    comboMachineName.ItemsSource = MachineNames;
                    comboMachineName.SelectedItem = mainWin.machine.MachineName;
                    comboBarConfig.SelectedIndex = mainWin.machineBarConfig;
                    patternModel.SelectedIndex = mainWin.patternModel;
                    switch (mainWin.jacFabricInfo)                               //贾卡工艺输出横列数 （0, 1：单针床/2, 3：双针床）
                    {
                        case "1*2": //
                            mainWin.jacOutRow = 2;
                            mainWin.selectedLayoutType = LayoutType.OneByTwo;
                            comboJacFabricInfo.SelectedIndex = 0;
                            break;

                        case "1*4": //
                            mainWin.jacOutRow = 4;
                            mainWin.selectedLayoutType = LayoutType.OneByFour;
                            comboJacFabricInfo.SelectedIndex = 1;
                            break;

                        case "2*2": //
                            mainWin.jacOutRow = 4;
                            mainWin.selectedLayoutType = LayoutType.TwoByTwo;
                            comboJacFabricInfo.SelectedIndex = 2;
                            break;

                        case "2*4": //
                            mainWin.jacOutRow = 8;
                            mainWin.selectedLayoutType = LayoutType.TwoByFour;
                            comboJacFabricInfo.SelectedIndex = 3;
                            break;
                    }
                    mainWin.jacBasicPatternInfo.SelectedLayoutType = (int)mainWin.selectedLayoutType;
                    txtCoursesDensity.Text = mainWin.verDensity.ToString();
                    txtWalesDensity.Text = mainWin.horDensity.ToString();
                    comboMachineName.IsEnabled = false;
                    patternModel.IsEnabled = false;
                    comboJacFabricInfo.IsEnabled = false;
                    // “花型参数设定”只改密度等展示参数，不动花高/位图结构；改意匠横列数会重定义已有位图行数，
                    // 而本阶段换算点位尚未接入（specs/DesignRowCourse-Design.md §4），故这里置灰，避免选了不生效的误解。
                    comboDesignRowCourse.IsEnabled = false;
                }
                else
                {
                    if (mainWin.baseImage != null)
                    {
                        _isCodeUpdating = false;
                        txtPatternWidth.Text = ((int)(mainWin.baseImage.PixelWidth / mainWin.baseImage.DpiX * 2.54 * txtWalesDensity.Text.ToDouble())).ToString();
                        int height = 0;
                        height = (int)(mainWin.baseImage.PixelHeight / mainWin.baseImage.DpiY * 2.54 * txtCoursesDensity.Text.ToDouble());
                        height = height % 2 == 0 ? height : height + 1;
                        txtPatternHeight.Text = height.ToString();
                        _isCodeUpdating = true;
                    }
                }
                // 意匠横列数：初值取工程当前 designRowCourse（默认 2，即下拉选中第二项）。
                // 本轮只做参数录入，换算点位尚未接入，故不反推已有文件的 F（见 specs/DesignRowCourse-Design.md §9）。
                comboDesignRowCourse.SelectedIndex = mainWin.designRowCourse == 1 ? 0 : 1;
                // 记下改 F 之前的基准：F 取会话现值（与上面 SelectedIndex 同一条式子），行数只在打开 .bmp 时才有固定量。
                _rowCourseOnOpen = mainWin.designRowCourse == 1 ? 1 : 2;
                if (mainWin.openNewFileFlag && mainWin.openBMPFileFlag)
                    _bmpPixelRows = _rowCourseOnOpen == 1 ? mainWin.newPtnHeight : (mainWin.newPtnHeight + 1) / 2;
                // 新建工艺的初始花高必须跟着 F 给（用户 2026-12-02 实测：会话里 F 残留为 1 时框里停在 XAML 的 20）：
                // 默认行数 10 × F ⇒ F=1 得 10、F=2 得 20，与不变式同源。只管新建这一条：打开 .bmp/.bin 那族的花高
                // 由文件自带，导入底图新建走上面那条 DPI 换算，花型参数设定页的花高框本就禁用。
                if (!mainWin.openNewFileFlag && !mainWin.checkPtnSetFlag && mainWin.baseImage == null)
                    txtPatternHeight.Text = (NewProjectDefaultRows * _rowCourseOnOpen).ToString();
                UpdateRowCourseHint();

                _isCodeUpdating = false;  // 重置标志，表示接下来的更改是用户触发的
            }
            catch (Exception ex)
            {
                Log.Error(ex, (String)Application.Current.FindResource("ExError"));
            }
        }

        /// <summary>下拉当前选中的意匠横列数，只允许 1 / 2；任何异常值一律回落到 2（既有全机型默认口径）。</summary>
        private int SelectedDesignRowCourse()
        {
            if (comboDesignRowCourse?.SelectedItem is ComboBoxItem item
                && int.TryParse(item?.Content?.ToString(), out int f) && f == 1)
                return 1;
            return 2;
        }

        /// <summary>右列只读提示随选择切换，让用户直接看到花高与位图高的关系。</summary>
        private void UpdateRowCourseHint()
        {
            // InitializeComponent 里 SelectedIndex="1" 会先于右侧提示 Label 触发 SelectionChanged，此时字段还为 null
            if (lblRowCourseHint == null) return;
            lblRowCourseHint.SetResourceReference(ContentProperty,
                SelectedDesignRowCourse() == 1 ? "RowCourseHintOne" : "RowCourseHintTwo");
        }

        /// <summary>
        /// 按「意匠横列数 + 机型名是否含 D」定花型档位（用户改 F 或需要重算时调用）：
        /// 含 D（双针床系）恒取 2*4；不含 D 时 F=1 取 1*4、F=2 取 1*2。
        /// 下标对照 comboJacFabricInfo：0=1*2、1=1*4、2=2*2、3=2*4。
        /// </summary>
        private void ApplyFabricFromRowCourseAndMachine()
        {
            if (comboJacFabricInfo == null || comboDesignRowCourse == null) return;
            string machineName = comboMachineName?.SelectedItem?.ToString() ?? mainWin.machine?.MachineName ?? string.Empty;
            bool hasD = machineName.IndexOf("D", StringComparison.OrdinalIgnoreCase) >= 0;
            bool fOne = comboDesignRowCourse.SelectedIndex == 0;
            comboJacFabricInfo.SelectedIndex = hasD ? 3            // 2*4
                                     : (fOne ? 1 /*1*4*/ : 0 /*1*2*/);
        }

        private void DesignRowCourse_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 初始化/机型回显期间不自动改花型：那时 comboJacFabricInfo 已由针床数/文件定好（构造 L99/L127），
            // 这里若再按 F 覆写会把机型回显冲掉。仅用户真正改动 F 时才联动。
            if (!_isCodeUpdating)
            {
                ApplyFabricFromRowCourseAndMachine();
                RecalcPatternHeightByRowCourse();
            }
            UpdateRowCourseHint();
        }

        /// <summary>
        /// 用户改「意匠横列数」后按新 F 重算花高。两条路径两种固定量，与 MainWindow L314-324 写死的不变式
        /// newPtnHeight == totalBmpHeight * designRowCourse 同源：
        /// ①打开 .bmp —— 位图像素行数固定，花高 = 行数 × 新F；
        /// ②新建工艺 —— 以框里已输入的花高为基数，先按旧 F 折出行数再乘新 F（F 往返时数值可逆）。
        /// 其余路径刻意不参与：.bin/.dzc/.szc 等平铺工艺文件的花高由文件自带；「花型参数设定」页的 F 下拉本就置灰，
        /// 这里再挡一道，防止日后放开置灰时把已有工程的花高按换算盖掉。
        /// </summary>
        private void RecalcPatternHeightByRowCourse()
        {
            if (mainWin.checkPtnSetFlag) return;
            int newF = SelectedDesignRowCourse();
            if (newF == _rowCourseOnOpen) return;
            int rows;
            if (_bmpPixelRows > 0)
                rows = _bmpPixelRows;                                     //打开 bmp：像素高是固定依据
            else if (mainWin.openNewFileFlag)
                return;                                                   //平铺工艺文件：花高由文件定，不换算
            else if (int.TryParse(txtPatternHeight.Text?.Trim(), out int input) && input > 0)
                rows = (input + _rowCourseOnOpen - 1) / _rowCourseOnOpen;  //新建：按旧 F 把输入值折成行数
            else
                return;                                                    //框里还是空/非法值，不猜
            txtPatternHeight.Text = (rows * newF).ToString();
            _rowCourseOnOpen = newF;
        }

        private int patternModelSelectedIndex(string jacFabricInfo)
        {
            return jacFabricInfo switch
            {
                "1*2" => 0,
                "1*4" => 1,
                "2*2" => 2,
                "2*4" => 3,
                _ => 0 // 使用 _ 处理所有其他情况，确保总有返回值
            };
        }

        public static bool CheckCode(string input)
        {
            // 空值直接返回 false
            if (string.IsNullOrWhiteSpace(input))
                return false;

            // 正则：^ 开头 = E或e，\d{2} = 两位数字，$ 结束 = 严格3位
            // (?i) 表示忽略大小写
            return Regex.IsMatch(input, @"^(?i)E\d{2}$");
        }

        /// <summary>
        /// 基本组织数据取不到时的统一出口，调用方紧邻 SetLayoutTypeNewWindow 之前判一次、返回 true 就立刻 return。
        /// 起因（2026-11-05 客户机日志，一上午 15 次新建全部失败）：InitBasicPatternInfo 把「库表缺列」这类
        /// MySqlException 记完日志后 catch 成 null（见该方法末尾的 catch），这个 null 一路走到
        /// SetLayoutTypeNewWindow 末尾对 .SelectedLayoutType 的赋值，抛 NullReferenceException，再被本窗口
        /// OkButton_Click 末尾的 catch 拼成「文件格式有误! 未将对象引用设置到对象的实例。」——那句文案与
        /// 数据库缺列毫无关系，现场据此完全找不到方向，只能反复点确定、反复重启。
        /// 这里不新增任何业务判定：只把同一件事（中止本次确定）的汇报换成指名表名与缺失列的提示。
        /// 用 Warning 图标而非常见的 Error：这不是用户填错了什么，而是环境需要维护，图标先把责任人分开。
        /// </summary>
        /// <param name="stage">仅用于日志区分两条调用链（新建工程 / 花型参数设定），不进界面文案。</param>
        private bool WarnIfBasicPatternMissing(string stage)
        {
            if (mainWin.jacBasicPatternInfo != null || mainWin.jacBarNum <= 0)//少梳没有贾卡信息
                return false;
            //Log.Warning("新建中止（{Stage}）：jacBasicPatternInfo 为 null——t_jacbasicpatterninfo 取不到该机型的基本组织数据。" +
            //    "最常见原因是该库缺实体 JacBasicPatternData 已声明的 JB13/JB23/JB33 列（老库升三工位后未补列；" +
            //    "补列要走的 CreatTable 挂在两个 Visibility=Hidden 的按钮上，现场点不到），" +
            //    "具体原因见同一时刻上一条 MySqlException 堆栈。机型={Machine}", stage, mainWin.machineName);
            MessageBox.Show((string)Application.Current.FindResource("BasicPatternMissingInDb"),
                (string)Application.Current.FindResource("Error"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return true;
        }

        public bool SetLayoutTypeNewWindow(int selectedIndex)
        {
            bool notMatchFlag = false;
            switch (selectedIndex)
            {
                case 0:
                    if (mainWin.needleBedNum != Global_BTYPE.BTYPE_SNB)
                        notMatchFlag = true;
                    else
                    {
                        mainWin.jacOutRow = 2;
                        mainWin.selectedLayoutType = LayoutType.OneByTwo;
                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                            notMatchFlag = true;
                    }
                    break;
                case 1:
                    if (mainWin.needleBedNum != Global_BTYPE.BTYPE_SNB)
                        notMatchFlag = true;
                    else
                    {
                        mainWin.jacOutRow = 4;
                        mainWin.selectedLayoutType = LayoutType.OneByFour;
                        if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM)
                            notMatchFlag = true;
                    }
                    break;
                case 2:
                    if (mainWin.needleBedNum != Global_BTYPE.BTYPE_DNB)
                        notMatchFlag = true;
                    else
                    {
                        mainWin.jacOutRow = 4;
                        mainWin.selectedLayoutType = LayoutType.TwoByTwo;
                    }
                    break;
                case 3:
                    if (mainWin.needleBedNum != Global_BTYPE.BTYPE_DNB)
                        notMatchFlag = true;
                    else
                    {
                        mainWin.jacOutRow = 8;
                        mainWin.selectedLayoutType = LayoutType.TwoByFour;
                    }
                    break;
                default:
                    break;
            }
            if (mainWin.jacBarNum > 0)
            {
                mainWin.jacBasicPatternInfo.SelectedLayoutType = (int)mainWin.selectedLayoutType;
            }
            return notMatchFlag;
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            bool notMatchFlag = false;
            try
            {
                if (mainWin.checkPtnSetFlag)
                {
                    mainWin.productName = txtProductName.Text.Trim();                       //产品名
                    mainWin.machineGauge = txtGauge.Text.Trim();                            //机号
                    mainWin.verDensity = float.Parse(txtCoursesDensity.Text.Trim());        //纵密
                    mainWin.horDensity = float.Parse(txtWalesDensity.Text.Trim());          //横密
                    (mainWin.DataContext as MainWindowModel)?.RefreshPatternSize();          //花宽/花高没变，密度变了要主动刷新任务栏上的实际长度
                    mainWin.patternModel = patternModel.SelectedIndex;                      //模板类型
                    mainWin.jacFabricInfo = comboJacFabricInfo.Text;
                    if (WarnIfBasicPatternMissing("花型参数设定"))
                        return;
                    notMatchFlag = SetLayoutTypeNewWindow(comboJacFabricInfo.SelectedIndex);        //贾卡工艺输出横列数 （0, 1：单针床/2, 3：双针床）

                    if (notMatchFlag)
                    {
                        notMatchFlag = false;
                        MessageBox.Show((string)Application.Current.FindResource("Mismatch"), 
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);        //("贾卡意匠信息与机型针床不匹配", "提示");
                        return;
                    }
                    else
                    {
                        //横密/纵密改变后，按新密度刷新位图显示比例：复用“最佳尺寸”逻辑重算 st.ScaleX/ScaleY 并重绘标尺，
                        //仅影响显示比例，不改动花宽/花高(newPtnWidth/newPtnHeight/totalBmp*)
                        mainWin.OptimalSizeButton_Click(null, null);
                        //暂不支持修改其他参数
                        this.Close();
                    }
                }
                else
                {
                    mainWin.CloseAll();
                    mainWin.productName = txtProductName.Text.Trim();                       //产品名
                    if (CheckCode(txtGauge.Text.Trim()))
                        mainWin.machineGauge = txtGauge.Text.Trim();                        //机号
                    else
                    {
                        MessageBox.Show((String)Application.Current.FindResource("ErrGauge"),
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                    mainWin.totalBmpWidth = mainWin.newPtnWidth = int.Parse(txtPatternWidth.Text.Trim());           //花宽纵列数
                    mainWin.machineName = comboMachineName.Text;
                    mainWin.patternModel = patternModel.SelectedIndex;
                    //意匠横列数先落值，再按 F 校花高：F=2 一个组织由 2 横列构成、花高必须偶数；
                    //F=1 一格即一横列，花高允许奇数（specs/DesignRowCourse-Design.md 决策 D4）。
                    mainWin.designRowCourse = SelectedDesignRowCourse();
                    int ptnHeightInput = int.Parse(txtPatternHeight.Text.Trim());
                    if (mainWin.designRowCourse == 1 || (ptnHeightInput & 1) == 0)
                        mainWin.newPtnHeight = ptnHeightInput;
                    else
                    {
                        MessageBox.Show((string)Application.Current.FindResource("ErrPatternHeight"), 
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        // MessageBox.Show("花高必须为偶数(一个组织由2个横列构成)!", "提示");
                        return;
                    }

                    if (mainWin.machines.IsNullOrEmpty())
                    {
                        mainWin.GetMachine(mainWin.machineName);
                        if (mainWin.machine.IsNullOrEmpty()) return;
                    }
                    else
                        mainWin.machine = Machines.FirstOrDefault(a => a.MachineName == comboMachineName.Text && a.Config == comboBarConfig.Text.ToInt());

                    if ((mainWin.openBMPFileFlag && mainWin.machine.JacBarNum == 0))
                    {
                        MessageBox.Show((String)Application.Current.FindResource("SwitchMachineNotSupported"),
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    //mainWin.machineID = comboMachineName.SelectedIndex;
                    mainWin.machineName = mainWin.machine.MachineName;                      //机型名
                    mainWin.machineBarConfig = comboBarConfig.SelectedIndex;                //梳栉配置
                    mainWin.needleBedNum = mainWin.machine.NeedleBedNum;                    //针床数（1：单针床/2：双针床）
                                                                                            // mainWin.halfType = bool.Parse(HalfTypeCheckBox.IsChecked.ToString());      //半机号
                    mainWin.jacBarNum = mainWin.machine.JacBarNum;                          //贾卡梳
                    mainWin.gndBarNum = mainWin.machine.GndBarNum;                          //地梳
                    mainWin.ptnBarNum = mainWin.machine.PtnBarNum;                          //花梳
                    mainWin.fBarNum = mainWin.machine.FBarNum;                              //衬经梳

                    mainWin.verDensity = float.Parse(txtCoursesDensity.Text.Trim());          //纵密
                    mainWin.horDensity = float.Parse(txtWalesDensity.Text.Trim());            //横密
                    (mainWin.DataContext as MainWindowModel)?.RefreshPatternSize();            //刷新任务栏花宽/花高后的织物实际长度
                    mainWin.jacFabricInfo = comboJacFabricInfo.Text;
                    mainWin.selectedLayoutType = (LayoutType)patternModelSelectedIndex(mainWin.jacFabricInfo);                      //模板类型
                    if (mainWin.jacBarNum > 0)//贾卡梳等于0时为少梳不需要贾卡信息
                    {
                        mainWin.jacBasicPatternInfo = mainWin.InitBasicPatternInfo(mainWin.machine);
                    }
                    

                    if (mainWin.jacBarNum > MainWindow.JAC_COUNT / 2)
                    {
                        MessageBox.Show((String)Application.Current.FindResource("MachineNotSupported"),
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                    if (WarnIfBasicPatternMissing("新建工程"))
                        return;
                    notMatchFlag = SetLayoutTypeNewWindow(comboJacFabricInfo.SelectedIndex);

                    // 换流前先删掉上一个文档的撤销流（内容是工程内容的可还原明文）及其宿主目录，否则每新建一次就多一份 %TEMP% 残留
                    mainWin.CleanupDoStepTempStream();
                    mainWin.tmpDoStepPath = FileRWProcess.CreateDirectory() + "//" + mainWin.GetRandomChar(8) + ".tmp";
                    mainWin.GetbackgroundImageRadioButton();//可选择的背景图
                    if (notMatchFlag)
                    {
                        notMatchFlag = false;
                        MessageBox.Show((string)Application.Current.FindResource("Mismatch"), 
                            (string)Application.Current.FindResource("Error"), 
                            MessageBoxButton.OK, MessageBoxImage.Error);        //("贾卡意匠信息与机型针床不匹配", "提示");
                        return;
                    }
                    else
                    {
                        if (!mainWin.openNewFileFlag)
                            mainWin.CreateNewFile();
                        IsOpen = true;
                        this.Close();
                    }
                    mainWin.UpdateJacSize();
                }
                mainWin.RebuildCombPathsForOpen("新建工程");//获取基本组织链块（内部 null 时回退空列表，不把 combPaths 刷成 null）
                //上一行换掉了原先的 mainWin.combPaths = mainWin.GetBasicCombPath()：本路径就是把 combPaths 刷成 null 的元凶。
                //新建三工位机型 RSJ5/1_T 时 GetBasicCombPath 内部越界/空值抛异常，其 catch 记完日志后 return null，
                //直接赋值使下游 BasicPatternWinNew.GetJB_ELText 的 combPaths.Count() 抛 ArgumentNullException（2026-11-03 17:14 实测）。
                //状态栏贾卡信息
                //MainWindowModel viewModel = new MainWindowModel();     //model类
                //if (mainWin.patternModel == Global_PTNMODEL.PTNMODEL_MESH || mainWin.patternModel == Global_PTNMODEL.PTNMODEL_CROSS_PULL)   //网孔工艺或对拉工艺
                //    mainWin.JacInfoPrompt.Value = (String)Application.Current.FindResource("JacquardText") + (mainWin.seleJacIndex + 1);
                //else
                //{
                //    if (mainWin.seleJacIndex % 2 != 0)
                //        mainWin.JacInfoPrompt.Value = (String)Application.Current.FindResource("JacquardText") + (mainWin.seleJacIndex / 2 + 1)
                //            + (String)Application.Current.FindResource("Back");
                //    else
                //        mainWin.JacInfoPrompt.Value = (String)Application.Current.FindResource("JacquardText") + (mainWin.seleJacIndex / 2 + 1)
                //               + (String)Application.Current.FindResource("Front");
                //}
                mainWin.CreateConnectComb();
                mainWin.CreateBasicComb();
                mainWin.LoadJacInfoPrompt();
            }
            catch(Exception ex)
            {
                Log.Error(ex, (String)Application.Current.FindResource("ExError"));
                MessageBox.Show((String)Application.Current.FindResource("InvalidFileFormat") + ex.Message, 
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void MachineName_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.AddedItems.Count > 0)
            {
                var newlySelectedItem = e.AddedItems[0].ToString();
                if (comboMachineName != null)
                {
                    var MachineName = newlySelectedItem;
                    var config = comboBarConfig.Text.ToInt();
                    mainWin.GetMachine(MachineName, config);
                }
#if ENABLE_SGW
#else
                if(mainWin.machine.MachineName.EndsWith("_T"))
                {
                    MessageBox.Show((String)Application.Current.FindResource("MachineNotSupported"),
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                    comboMachineName.SelectedIndex = 0;
                    return;
                }
#endif
                comboBarConfig.ItemsSource = ConfigMachines = new ObservableCollection<MachineData>(mainWin.machines.Where(a => a.MachineName == comboMachineName.SelectedValue.ToString()).ToList());
                comboBarConfig.SelectedIndex = 0;

                comboJacFabricInfo.IsEnabled = true;
                patternModel.IsEnabled = true;
                //是否少梳机型
                if (newlySelectedItem.Contains("_EL"))
                {
                    patternModel.IsEnabled = false;
                }
                // 单针选项数据
                var BTYPE_SNBpatternDatas = new List<string>() { 
                    (string)Application.Current.FindResource("MeshModel"), 
                    (string)Application.Current.FindResource("CrossPull") 
                };
                var BTYPE_SNBjacFabricInfos = new List<string>() { "1*2", "1*4" };

                // 是否单针
                bool isBTYPE_SNB = true;
                if (mainWin.machine.NeedleBedNum == Global_BTYPE.BTYPE_SNB)// 单针床
                {
                    comboJacFabricInfo.SelectedIndex = 0;   //1*2
                    isBTYPE_SNB = true;
                }
                else
                {
                    comboJacFabricInfo.SelectedIndex = 3;   //2*4
                    isBTYPE_SNB = false;
                }
                foreach (var item in patternModel.Items)
                {
                    var cbItem = item as ComboBoxItem;
                    if (isBTYPE_SNB && !BTYPE_SNBpatternDatas.Contains((string)cbItem.Content)) //当前若选择单针床 即 将不是单针床的选项禁用
                    {
                        cbItem.IsEnabled = false;
                    }
                    else
                    {
                        cbItem.IsEnabled = true;
                    }
                }
                foreach (var item in comboJacFabricInfo.Items)
                {
                    var cbItem = item as ComboBoxItem;
                    if (BTYPE_SNBjacFabricInfos.Contains((string)cbItem.Content)) // 单针床
                    {
                        cbItem.IsEnabled = isBTYPE_SNB;
                    }
                    else
                    {
                        cbItem.IsEnabled = !isBTYPE_SNB;
                    }
                }
            }
        }

        private void TxtPatternWidth_LostFocus(object sender, RoutedEventArgs e)
        {
            int result;
            result = IntgerValidCheck(txtPatternWidth.Text);    //花宽

            if (result == 1)
                MessageBox.Show((String)Application.Current.FindResource("PatternWidthPositiveInteger"), 
                    (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);        //花宽应为大于0的整数
            else if (result == 2)
                MessageBox.Show((String)Application.Current.FindResource("PatternWidthInteger"), 
                    (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);        //花宽应为整数

            if (result != 0)
                txtPatternWidth.Text = "20";
        }

        private void TxtPatternHeight_LostFocus(object sender, RoutedEventArgs e)
        {
            int result;
            result = IntgerValidCheck(txtPatternHeight.Text);    //花高

            if (result == 1)
                MessageBox.Show((String)Application.Current.FindResource("PatternHeightPositiveInteger"), 
                    (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);        //花高应为大于0的整数
            else if (result == 2)
                MessageBox.Show((String)Application.Current.FindResource("PatternHeightInteger"), 
                    (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);        //花高应为整数

            if (result != 0)
                txtPatternHeight.Text = "12";
        }

        private void TxtCoursesDensity_LostFocus(object sender, RoutedEventArgs e)
        {
            int result;
            result = IntgerValidCheck(txtCoursesDensity.Text);    //纵密

            if (result == 1)
                MessageBox.Show((String)Application.Current.FindResource("CourseDensityPositiveInteger"), 
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            //纵密应为大于0的整数
            else if (result == 2)
                MessageBox.Show((String)Application.Current.FindResource("CourseDensityInteger"), 
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            //纵密应为整数

            if (result != 0)
                txtCoursesDensity.Text = "18";
        }

        private void TxtWalesDensity_LostFocus(object sender, RoutedEventArgs e)
        {
            int result;
            result = IntgerValidCheck(txtWalesDensity.Text);    //横密

            if (result == 1)
                MessageBox.Show((String)Application.Current.FindResource("WaleDensityPositiveInteger"), 
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            //横密应为大于0的整数
            else if (result == 2)
                MessageBox.Show((String)Application.Current.FindResource("WaleDensityInteger"), 
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            //横密应为整数
            if (result != 0)
                txtWalesDensity.Text = "16";
        }

        private void TxtPatternWidth_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            // 检查输入的字符是否为数字
            if (!char.IsDigit(e.Text, e.Text.Length - 1))
            {
                e.Handled = true; // 如果不是数字，则阻止输入
            }
        }

        private void TxtPatternHeight_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            // 检查输入的字符是否为数字
            if (!char.IsDigit(e.Text, e.Text.Length - 1))
            {
                e.Handled = true; // 如果不是数字，则阻止输入
            }
        }

        public int IntgerValidCheck(string txtInput)
        {
            int result;
            if (int.TryParse(txtPatternWidth.Text.Trim(), out int num))                     //花宽
            {
                if (num <= 0)
                    result = 1;
                else
                    result = 0;
            }
            else
                result = 2;

            return result;
        }

        private bool _isCodeUpdating = false;
        private void TxtCoursesDensity_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (sender is not TextBox textBox) return;

            // 当前输入的字符
            string input = e.Text;
            // 规则1：允许数字
            if (char.IsDigit(input, 0))
            {
                _isCodeUpdating = false;
                return;
            }

            // 规则2：允许输入**一个**小数点
            if (input == ".")// && !textBox.Text.Contains("."))
            {
                // 获取去除掉“当前被选中文字”后的真实文本，防止选中覆盖时的误判
                string currentText = textBox.Text;
                if (textBox.SelectionLength > 0)
                {
                    currentText = currentText.Remove(textBox.SelectionStart, textBox.SelectionLength);
                }

                // 如果没有小数点，标记状态并放行
                if (!currentText.Contains("."))
                {
                    _isCodeUpdating = false;
                    return;
                }
            }
            // 其他所有字符都禁止输入
            e.Handled = true;
        }

        private void TxtWalesDensity_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (sender is not TextBox textBox) return;

            // 当前输入的字符
            string input = e.Text;
            // 规则1：允许数字
            if (char.IsDigit(input, 0))
            {
                _isCodeUpdating = false;
                return;
            }

            // 规则2：允许输入**一个**小数点
            if (input == ".")// && !textBox.Text.Contains("."))
            {
                // 获取去除掉“当前被选中文字”后的真实文本，防止选中覆盖时的误判
                string currentText = textBox.Text;
                if (textBox.SelectionLength > 0)
                {
                    currentText = currentText.Remove(textBox.SelectionStart, textBox.SelectionLength);
                }

                // 如果没有小数点，标记状态并放行
                if (!currentText.Contains("."))
                {
                    _isCodeUpdating = false;
                    return;
                }
            }
            // 其他所有字符都禁止输入
            e.Handled = true;
        }

        public class JacRowItems : INotifyPropertyChanged
        {
            private string _rowItems;

            public string RowItems
            {
                get { return _rowItems; }
                set
                {
                    if (_rowItems != value)
                    {
                        _rowItems = value;
                        OnPropertyChanged(nameof(RowItems));
                    }
                }
            }

            public event PropertyChangedEventHandler PropertyChanged;

            protected virtual void OnPropertyChanged(string propertyName)
            {
                // 展示数据变化
                //MessageBox.Show($"属性更改: {propertyName}");
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            mainWin.checkPtnSetFlag = false;
            if (!IsOpen)
            {
                mainWin.openNewFileFlag = false;
                mainWin.openBINFileFlag = false;
                mainWin.openBMPFileFlag = false;
            }
        }

        private void txtCoursesDensity_Change(object sender, TextChangedEventArgs e)
        {
            if (_isCodeUpdating) return;    // 如果是代码触发的，直接忽略
            if (!txtPatternHeight.IsEnabled) return;    // 花高输入框被禁用（如“花型参数设定”模式）时，改纵密不回写花高

            // 1. 安全解析文本，并自动去除首尾空格
            if (mainWin.baseImage != null && double.TryParse(txtCoursesDensity.Text.Trim(), out double density))
            {
                // 2. 拆分计算逻辑，提高可读性
                double heightInCm = mainWin.baseImage.PixelHeight / mainWin.baseImage.DpiY * 2.54;
                double rawHeight = heightInCm * density;

                // 3. 先进行标准的四舍五入
                int height = (int)Math.Round(rawHeight, 0);

                // 4. 向上取偶数（如果是奇数则加1）
                if (height % 2 != 0)
                {
                    height += 1;
                }

                txtPatternHeight.Text = height.ToString();
            }
        }

        private void txtWalesDensity_Change(object sender, TextChangedEventArgs e)
        {
            if (_isCodeUpdating) return;    // 如果是代码触发的，直接忽略
            if (!txtPatternWidth.IsEnabled) return;    // 花宽输入框被禁用（如“花型参数设定”模式）时，改横密不回写花宽
            // 1. 使用 double.TryParse 安全地解析文本，防止用户输入字母或空格导致程序崩溃
            if (mainWin.baseImage != null && double.TryParse(txtWalesDensity.Text.Trim(), out double density))
            {
                // 2. 提取计算逻辑，让代码更清晰易读
                double widthInCm = mainWin.baseImage.PixelWidth / mainWin.baseImage.DpiX * 2.54;
                double result = widthInCm * density;

                // 3. 使用 Math.Round 进行真正的四舍五入（而不是 (int) 的暴力截断）
                txtPatternWidth.Text = Math.Round(result, 0).ToString();
            }
        }
    }
}
