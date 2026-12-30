using SqlSugar;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// OpenFile.xaml 的交互逻辑
    /// </summary>
    public partial class OpenFile : Window
    {
        MainWindow mainWin;

        // 库里已找到该机型（由 GetMachine 的「找到」分支传 true）：「新建机型」置灰；
        // 「贾卡选择」保持可用，但只有被改动时才走改名/按名重查（见 _initialJacSelectIndex）。
        private readonly bool _machineFoundInDb;
        // 找到机型时回显的贾卡选择下标：btnOK 用它判断用户是否真的动过「贾卡选择」。
        // 没动 → 跳过改名与按名重查，保住 GetMachine 判好的 machine / isTripleStation；
        // 动了 → 走与"没找到"同一条流程（machineName 三段赋值 + _T 判定 + 按名查库），选择即生效。
        private int _initialJacSelectIndex = -1;

        public ISqlSugarClient _db { get => DbHelper.Instance.Db; }   // 数据库操作对象

        public OpenFile(MainWindow mainWindow, bool machineFoundInDb = false)
        {
            this.mainWin = mainWindow;
            this._machineFoundInDb = machineFoundInDb;
            this.Owner = mainWindow;
            InitializeComponent();
            ShowMachineName();
            //comboPatternInfoList();
            // 贾卡选择默认值（用户 2026-11-12 裁决）：.szc 默认双贾卡，.pj3/.sc3/.sjk 默认三贾卡
            //（这三类按扩展名就是“双针床三贾卡”口径，见 LoadSpecialFileCore 对各扩展的注释），其余格式仍默认单贾卡。
            // 只比扩展名、一律用下标定选项：下拉项是界面文案，按文字匹配的话切到另一种语言就全部落空。
            // 0/1/2 与下面 btnOK_Click 已有的 SelectedIndex==0/1/2 → RSJ5/1·RDPJ5/1 / RSJ6/2·RDPJ6/2 / RSJ7/3·RDPJ7/3 分支严格同序。
            comboJacSelect.SelectedIndex = mainWin.extension switch
            {
                ".szc" => 1,                                    //双贾卡
                ".pj3" or ".sc3" or ".sjk" => 2,                //三贾卡
                // .jzc 的片数写在文件里（贾卡分区有几个就是几片），按它定默认；读到 1 或意外值仍回单贾卡
                ".jzc" => mainWin._jzcImportJacBarNum switch
                {
                    2 => 1,
                    3 => 2,
                    _ => 0
                },
                _ => 0                                          //单贾卡
            };
            // 三工位/还原SZC 只对 .szc 有意义：其它格式整框收起。两项同在一行，都收起后该行随 Auto 行高归零，不会留空隙。
            Visibility szcOnlyVisibility = mainWin.extension == ".szc" ? Visibility.Visible : Visibility.Collapsed;
            chkStationTriple.Visibility = szcOnlyVisibility;
            chkRestoreSzc.Visibility = szcOnlyVisibility;
            // 工位选择：三工位仅 #if ENABLE_SGW 构建下可勾；未定义该宏时禁用（灰显、无法勾选，等价于双工位）。
#if ENABLE_SGW
            chkStationTriple.IsEnabled = true;
#else
            chkStationTriple.IsEnabled = false;
#endif
            // 还原SZC：.szc 可见且可勾；其它格式已整框收起，这里同时禁用，防止有代码路径把看不见的框勾上再提交。
            chkRestoreSzc.IsEnabled = mainWin.extension == ".szc";
            // 声明式建机型（仅 .kmo）：预填文件机型名（此刻 mainWin.machineName 仍是文件里的真名，
            // .kmo 由 GetKMOELFile 写入，还没被选模板机那段覆写）
            newMachineNameTb.Text = mainWin.machineName ?? "";
            // 能按文件建机的只给 .kmo：它带 CombSet.combType，构与机号都能从文件/用户选择里落定。
            // .zkp 以前也放过（CombInfo.CombNames 就是上次保存时 machine.GuideBars[].GuideBarName 的原样清单，
            // 写侧 FileRWProcess L264/L284，名出自 CreateBasicComb L7229），但文件带不出「机号」——
            // GuideBarsInfo.CombGauge 是机型库专属列、不随工程文件读写，按文件新建的机型恒满机号，
            // 半机号工程会被静默画成满机号（用户 2026-12-08 裁决：.zkp 不支持自动新建，只提示机名并拒开）。
            // MC 等文件不带可直填的结构（GetMcCombData 未被消费且“花梳待完善”），勾了也是空转。
            // 收起的行只改可见性，不在这里手工改行高/窗高：窗高已由 XAML 的 SizeToContent=Height 按内容算出。
            // 原先写死的 200/290 是给“建机型行”预留的余量，该行收起后余量就成了卡片底部的一块死白。
            // 该行已拆成同一栅格第 4 行的两个元素（复选框 + 机型名框），收起要同时置两个。
            if (mainWin.extension != ".kmo")
            {
                chkCreateMachine.Visibility = Visibility.Collapsed;
                declareMachineNameBox.Visibility = Visibility.Collapsed;
            }
            // 意匠信息候选与默认值：优先按**识别出来的机型针床数**定（用户 2026-11-26 裁决）——
            // 双针床只留 2*2 / 2*4 且默认 2*4；单针床只留 1*2 / 1*4 且默认 1*4。
            // 本框弹在 GetMachine 里，「已找到机型」那一路 machine 已赋好值，所以直接读 machine.NeedleBedNum；
            // 旧写法只按扩展名分组，.kmo/.mc 不在名单里 → 四项全留、默认落到第 0 档 1*2，
            // 双针床机型（如 RDPJ_6/2）打开时显示的就是这个错档位（用户实测截图）。
            // 机型识别不出来时（库里查无此机，或库里命中但那台的 NeedleBedNum 为 0）：.zk/.zkp 改用文件机名的前缀推针床数
            // （见下面 bedHint），推不出则四项全留、只把默认定在 1*4（用户 2026-12-08 裁决）；其它格式仍回到按扩展名分组的老判据。
            // 分组口径来自 LoadSpecialFileCore 里对各扩展的既有注释：.dzc=1*2 or 1*4 单针床；
            // .szc=2*2 or 2*4 双针床；.sjk/.sc3/.pj3=2*4 双针床三贾卡。
            // 用「从列表移除」而不是设 Collapsed：藏掉首项会让下拉选中一个不可见项、框内显示空白。
            // 要掉的档位同样用下标表达（0=1*2、1=1*4、2=2*2、3=2*4，与 XAML 四项同序），不比文字。
            // 【只认「本次在库里命中」的那条 machine】查无此机时 mainWin.machine 还是上一个工程的残值——
            // GetMachine 的未找到分支（L11752 起）不清 machine，全仓只有取消（L11813）、清空花型（L16614）、
            // 本框提交（下方 L331）三处会动它；拿那台的 NeedleBedNum 决本文件的候选档位，就是用一个工程定下一个
            // 工程（用户 2026-12-08 明令禁止）。所以查无此机一律置 0，让判据往下走两条正当来源：
            // 本文件自带的机名（.zk/.zkp）或扩展名既有分组（.dzc/.szc/.sjk/.sc3/.pj3/.jzc）。
            int bedHint = _machineFoundInDb ? (mainWin.machine?.NeedleBedNum ?? 0) : 0;
            // 查无此机且机名推不出时也不读 mainWin.needleBedNum：它同样是上一个工程的残值（.kmo 要等 FileRWProcess L1467、
            // .zk 要等按文件回填，都在弹框之后），改用已经落好的文件机名去推针床数。
            // 放开 .zk/.zkp（用户 2026-12-08 定）：这两族都是自带机名的自有格式，机名前缀比残值可靠；
            // 其它格式另有按扩展名的既有判据（.szc/.sjk/.sc3/.pj3 收双针床、.dzc 收单针床），一并顶掉是真回归。
            // 【.zkp 会弹本框只剩一种】老工程压根没记机名（空）→ 走 GetMachine 的「未找到」分支弹框手选。
            // 机名非空且库里能查到那一路，.zkp 不置 _openFilePromptArmed、也不补弹；
            // 机名非空但库里查无此机那一路，MainWindow 在 GetMachine 之前就拒开了（提示里点名那台机名），根本轮不到弹框：
            // 本族无建机入口（文件带不出机号 CombGauge）、又不允许拿别的机型顶上，弹了也只能拒，不如不弹。
            // 能弹到的那一种此时 machineName 是空或文件里的值，所以本族的弹框恒走下面机名推。
            bool defaultToOneByFour = false;                //推不出针床数时的第三条路：四项全留，默认选 1*4
            if (bedHint <= 0 && (mainWin.extension == ".zk" || mainWin.extension == ".zkp"))
            {
                //机名不带 RSJ/RDPJ 前缀（老 .zkp 压根没记机名、用户自建机型是任意文本）→ 不收窄候选：
                //本文件可能其实是双针床，摘掉 2*2/2*4 就再也选不回来了。用户 2026-12-08 裁决「四项全留，只是默认 1*4」。
                bedHint = Global_TemplateMachine.NeedleBedByName(mainWin.machineName);
                defaultToOneByFour = bedHint == 0;
            }
            // .sjk 意匠信息四档全放开（用户 2026-12-14 裁决）：不论机型针床是否识别，
            // 1*2/1*4/2*2/2*4 四项全留给用户选，不进下面机型针床/扩展名分组的收窄。
            int[] toRemove = mainWin.extension == ".sjk"
                ? null
                : bedHint switch
                {
                    Global_BTYPE.BTYPE_DNB => new[] { 1, 0 },                 //双针床：去掉 1*4 / 1*2
                    Global_BTYPE.BTYPE_SNB => new[] { 3, 2 },                 //单针床：去掉 2*4 / 2*2
                    _ => mainWin.extension switch                             //机型未知时按扩展名
                    {
                        ".dzc" => new[] { 3, 2 },                             //去掉 2*2 / 2*4
                        ".szc" or ".pj3" or ".sc3" => new[] { 1, 0 },         //去掉 1*2 / 1*4
                        // .jzc 的针床写在基本信息分区里（1=单、2=双），按它收窄；没解析到（库内机型已识别时根本不走这里）就四项全留
                        ".jzc" => mainWin._jzcImportNeedleBed switch
                        {
                            Global_BTYPE.BTYPE_DNB => new[] { 1, 0 },
                            Global_BTYPE.BTYPE_SNB => new[] { 3, 2 },
                            _ => null
                        },
                        _ => null
                    }
                };
            if (toRemove != null)
            {
                foreach (int idx in toRemove)                             //待删下标已按递减排出，不会因前面的删除而漂移
                    comboPatternInfo.Items.RemoveAt(idx);
                //默认选中值（用户 2026-11-12 裁决）：单针床默认 1*4、双针床默认 2*4。
                //上一轮一律回到第 0 档，打开文件默认拿到的是 1*2 / 2*2。
                //XAML 里每组的写法都是“行数少的在前”（1*2,1*4 / 2*2,2*4），1*4 与 2*4 恒为收窄后的最后一档。
                comboPatternInfo.SelectedIndex = comboPatternInfo.Items.Count - 1;
            }
            else if (mainWin.extension == ".sjk")
            {
                // .sjk 四档全留（见上面 toRemove 闸），默认 2*4（下标 3，与 XAML 四项同序 0=1*2/1=1*4/2=2*2/3=2*4）。
                // 用户 2026-12-14 裁决：默认值应为 2*4，而非 XAML 第 0 档 1*2。
                comboPatternInfo.SelectedIndex = 3;
            }
            else if (defaultToOneByFour)
            {
                //四项全留时不能用「最后一档」（那是 2*4），直接按下标定 1*4（0=1*2、1=1*4、2=2*2、3=2*4）。
                //不收窄也不影响 btnOK：用户只要选了四档之一，下面 L180 那段就会按档位把 needleBedNum 写定，
                //拼模板机名那里的 needleBedNum switch 撞不到 _ 分支的 throw。
                comboPatternInfo.SelectedIndex = 1;
            }
            // 意匠横列数：除 .zkp 之外一律给这一行（用户 2026-11-26 裁决：「打开 szc 等文件时，还没有看到意匠横列数选项」，
            // 并选定「可选且生效」）。.zkp 排除的理由不变：它的 F 由文件自带（MainWindow L12476），且读文件在弹框之前，
            // 选了会把文件值盖掉。
            // 平铺那族（.bin/.dzc/.szc/.sjk/.sc3/.pj3）此前被我按"改了不生效"收起，现已让读侧配合生效：
            // LoadSpecialFileCore 不再恒复位 2、行数除数与导出侧同样走 jacSignalRow（F=2 时逐位不变）。
            bool showRowCourse = mainWin.extension != ".zkp";
            if (!showRowCourse)
                designRowCoursePanel.Visibility = Visibility.Collapsed;
            // 库里已找到机型：「新建机型」置灰（用户 2026-11-26 明确要的），本次不再按文件新建。
            // 「贾卡选择」按用户 2026-11-26 裁决**不置灰**：照常可选，但只有用户真的动了它才生效
            // （见 btnOK 里的 _initialJacSelectIndex 判据）——不动时沿用 GetMachine 判好的那条记录，
            // 免得默认回显走一遍改名流程后被同名模板机顶掉（梳栉/密度/RT 全跟着换）。
            // 默认选中当前机型的贾卡把数：jacBarNum 要到 GetMachine 收尾（MainWindow L11596 那段）才回填，
            // 而本框正是在回填之前弹的，所以直接读 machine；不这样处理下拉会停在缺省的「单贾卡」，与机型不符。
            if (_machineFoundInDb)
            {
                chkCreateMachine.IsEnabled = false;
                // 已找到机型时仍按机型把数回显，**不用文件的片数**：下面 btnOK 的“没动就把数就跳过重查”早退
                // 意味着显示值必须等于 machine.JacBarNum，否则框里显示文件片数、提交的却还是库里那台——
                // 两者不符时 LoadSpecialFileCore 的把数闸门会拒一个看起来已经对齐的选项。
                // 文件片数与机型不符时，用户看到机型的把数、自己动手改一下就走上重查（按新把数选模板机）。
                comboJacSelect.SelectedIndex = mainWin.machine?.JacBarNum switch
                {
                    2 => 1,
                    3 => 2,
                    _ => 0
                };
                _initialJacSelectIndex = comboJacSelect.SelectedIndex;
            }
            // 意匠横列数的默认值（用户 2026-12-08 裁决）：文件里带 F 就按文件的，取不到就 2。
            // 全仓只有 .zkp（ZKP_FileInfo.DesignRowCourse，MainWindow L12797 读）和 .zk（ZK_JacInfo.RowCourse，
            // L13950-13952 读）两族自带 F，且两处复位都在弹框之前（.zkp 在 L12841 的 GetMachine 前、.zk 在
            // 免弹那段里，只有「库里查无此机」那一路还会弹一次，此时 mainWin.designRowCourse 已是文件值）
            // ⇒ 这两族读现值就是读文件值。其余格式（.kmo/平铺那族/.jzc）文件里压根没这个字段，
            // 此时的 mainWin.designRowCourse 是上一个工程的残值 ⇒ 一律回到 2（XAML 自带的默认档）。
            // btnOK 那边不用改：它对非 .zkp 无条件把框里的值落回 designRowCourse，用户不动就是 2。
            bool fCarriedByFile = mainWin.extension == ".zkp" || mainWin.extension == ".zk";
            comboDesignRowCourse.SelectedIndex = fCarriedByFile && mainWin.designRowCourse == 1 ? 0 : 1;    //下标 0=「1」、1=「2」，与 XAML 两项同序
        }

        /// <summary>下拉当前选中的意匠横列数，只允许 1 / 2；任何异常值一律回落到 2（既有全机型默认口径，同 NewCreateWindow）。</summary>
        private int SelectedDesignRowCourse()
        {
            if (comboDesignRowCourse?.SelectedItem is ComboBoxItem item
                && int.TryParse(item?.Content?.ToString(), out int f) && f == 1)
                return 1;
            return 2;
        }

        /// <summary>
        /// 显示机型名称
        /// </summary>
        private void ShowMachineName()
        {
            if (mainWin.machineName.IsNullOrEmpty())
                machineNametb.Text = "未包含机型名称信息！";
            else
                machineNametb.Text = mainWin.machineName;
        }

        private void btnOK_Click(object sender, RoutedEventArgs e)
        {
            switch (comboPatternInfo.Text)
            {
                case "1*2":
                    mainWin.jacFabricInfo = "1*2";
                    mainWin.jacOutRow = 2;
                    mainWin.selectedLayoutType = LayoutType.OneByTwo;
                    mainWin.needleBedNum = Global_BTYPE.BTYPE_SNB;
                    break;

                case "1*4":
                    mainWin.jacFabricInfo = "1*4";
                    mainWin.jacOutRow = 4;
                    mainWin.selectedLayoutType = LayoutType.OneByFour;
                    mainWin.needleBedNum = Global_BTYPE.BTYPE_SNB;
                    break;

                case "2*2":
                    mainWin.jacFabricInfo = "2*2";
                    mainWin.jacOutRow = 4;
                    mainWin.selectedLayoutType = LayoutType.TwoByTwo;
                    mainWin.needleBedNum = Global_BTYPE.BTYPE_DNB;
                    break;

                case "2*4":
                    mainWin.jacFabricInfo = "2*4";
                    mainWin.jacOutRow = 8;
                    mainWin.selectedLayoutType = LayoutType.TwoByFour;
                    mainWin.needleBedNum = Global_BTYPE.BTYPE_DNB;
                    break;
            }

            // 意匠横列数落值。时机够用即可：各格式的高度换算（PtnHeightOf / BmpRowsOf、平铺那路的
            // rowHeight / jacSignalRow）都在 GetMachine 返回之后，也就是本方法关窗之后，这里写一定赶得上。
            // 不收 .zkp 之外的任何格式（判据与构造函数里 showRowCourse 那一行严格同源）。
            if (mainWin.extension != ".zkp")
                mainWin.designRowCourse = SelectedDesignRowCourse();

            // 库里已找到机型、且用户没动「贾卡选择」：本页不参与"用哪台机型"，机名、machine 对象、
            // isTripleStation 都保持 GetMachine 定好的值，下面那三段机名赋值 + _T 后缀 + 按名重查整段跳过
            // ——那些分支是按「贾卡选择」把 machineName 覆写成模板机名（RSJ6/2·RDPJ6/2 之类）再按名重查，
            // 默认回显也走一遍的话等于把用户自己的机型换成同名模板机，梳栉/密度/RT 全跟着换。
            // 用户真改了把数（下标与回显不同）就不再跳过：改动即生效，走与"没找到"完全同一条流程。
            // isTripleStation 特别值得留在原值：GetMachine 已按机名后缀 _T 判过（L11544/L11552），
            // 而下面那句 #else 分支会把它无条件写回 false。
            // 还原SZC 仍然要读：它只在 .szc 可见，与用哪台机型无关。
            if (_machineFoundInDb && comboJacSelect.SelectedIndex == _initialJacSelectIndex)
            {
                mainWin.restoreSzc = chkRestoreSzc.IsChecked == true;
                mainWin.IsOpenFile = true;
                Mouse.OverrideCursor = Cursors.Wait;   // 交回加载期的忙碌光标，口径与正常提交一致
                mainWin.CreateBasicComb();   // 读文件后立即建梳栉，保证后续 LoadSpecialFileCore 能拿到梳栉数据（.dzc/.szc/.sjk/.sc3/.pj3 平铺那族）
                this.Close();
                return;
            }

            if (comboJacSelect.SelectedIndex == 0)   //单贾卡
            {
                mainWin.machineName = mainWin.needleBedNum switch
                {
                    Global_BTYPE.BTYPE_SNB => "RSJ5/1",
                    Global_BTYPE.BTYPE_DNB => "RDPJ5/1",
                    _ => throw new NotImplementedException()
                };

            }
            else if(comboJacSelect.SelectedIndex == 1)  //双贾卡
            {
                mainWin.machineName = mainWin.needleBedNum switch
                {
                    Global_BTYPE.BTYPE_SNB => "RSJ6/2",
                    Global_BTYPE.BTYPE_DNB => "RDPJ6/2",
                    _ => throw new NotImplementedException()
                };
            }
            else if(comboJacSelect.SelectedIndex == 2)   //三贾卡
            {
                mainWin.machineName = mainWin.needleBedNum switch
                {
                    Global_BTYPE.BTYPE_SNB => "RSJ7/3",
                    Global_BTYPE.BTYPE_DNB => "RDPJ7/3",
                    _ => throw new NotImplementedException()
                };
            }
            //else    //少梳或花梳-无贾卡
            //{
            //    mainWin.machineName = mainWin.needleBedNum switch
            //    {
            //        Global_BTYPE.BTYPE_SNB => "RSE_6_EL",
            //        Global_BTYPE.BTYPE_DNB => "RDSE_6_EL",
            //        _ => throw new NotImplementedException()
            //    };
            //}

            // 工位选择：三工位机台规则 = 机台名末尾追加 _T（仅 #if ENABLE_SGW 构建可勾选三工位，否则强制双工位）。
            // 必须在下方模板机查询之前完成，machineName 才能带 _T 命中三工位模板机。
#if ENABLE_SGW
            mainWin.isTripleStation = chkStationTriple.IsChecked == true;
#else
            mainWin.isTripleStation = false;
#endif
            if (mainWin.isTripleStation)
                mainWin.machineName += "_T";

            // 还原SZC：非 .szc 文件时该框已禁用、勾不上，自然为 false。
            mainWin.restoreSzc = chkRestoreSzc.IsChecked == true;

            //声明式建机型：勾选即把机名声明给主窗，加载末尾按声明静默完成建机。
            //此处不可回退 mainWin.machineName——它刚被上面的模板选择分支覆写成模板名，回退等于拿模板机名建机；
            //输入框为空时构造函数已预填的文件真名被用户清空，视为无效声明不触发（XAML 旁预填同源）
            if (chkCreateMachine.IsChecked == true)
            {
                string declared = newMachineNameTb.Text.Trim();
                //声明名不许占用出厂模板名（大小写变体也算）：建机链路的查重是按名走库的，
                //SQLite 的 = 区分大小写、抓不到 rsj5/1 这类变体；而它一落库就会被模板保护当成那六台之一
                //（禁删、名字只读），用户既删不掉也改不动，只能进库里救。占用口径见 Global_TemplateMachine.IsReservedName。
                //当场拦下且不关窗：可改个名、也可取消勾选改走模板机。文案与输入框旁的 dupNameWarn 同键。
                if (declared.Length > 0 && Global_TemplateMachine.IsReservedName(declared))
                {
                    MessageBox.Show((String)Application.Current.FindResource("MachineNameExistsWarn"),
                        (string)Application.Current.FindResource("Error"),
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                mainWin._kmoDeclareCreateName = declared.Length > 0 ? declared : null;
            }
            else
                mainWin._kmoDeclareCreateName = null;

            if (mainWin.jacBarNum > MainWindow.JAC_COUNT / 2)
            {
                MessageBox.Show((String)Application.Current.FindResource("MachineNotSupported"),
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            //赋值
            //模板机型名单真源见 Global_TemplateMachine（机型参数页据此禁删/禁改名/禁删梳栉），本处只按名取机型。
            mainWin.machine = _db.Queryable<MachineData>().Includes(m => m.GuideBars).First(m => m.MachineName == mainWin.machineName);

            //查不到机型必须当场停住：原先无条件往下置 IsOpenFile=true 并关窗，空机型带进加载后表现为一长串
            //与真因无关的报错（模板机型被删或被改名就是这条路径），用户既看不懂也没法自救。
            //这里故意不关窗：可改选别的档位，也可点取消放弃。文案复用既有双语键 MachineNotFound（“机型参数不存在！”）。
            if (mainWin.machine == null)
            {
                MessageBox.Show((String)Application.Current.FindResource("MachineNotFound"),
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            mainWin.IsOpenFile = true;
            Mouse.OverrideCursor = Cursors.Wait;   // 全局强制忙碌光标：Mouse.SetCursor 会被 WPF 光标同步立即覆盖而失效
            mainWin.CreateBasicComb();   // 读文件后立即建梳栉，保证后续 LoadSpecialFileCore 能拿到梳栉数据（.dzc/.szc/.sjk/.sc3/.pj3 平铺那族）
            this.Close();
        }

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        // 声明式建机型：勾选联动输入框可用性，并立即做撞库检查（仅提示不拦截，完成时降级为“只选中不新建”）
        private void chkCreateMachine_Changed(object sender, RoutedEventArgs e)
        {
            bool isChecked = chkCreateMachine.IsChecked == true;
            newMachineNameTb.IsEnabled = isChecked;
            if (isChecked) CheckDuplicateName();
            else dupNameWarn.Visibility = Visibility.Collapsed;
        }

        private void newMachineNameTb_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (chkCreateMachine.IsChecked == true) CheckDuplicateName();
        }

        private void CheckDuplicateName()
        {
            string name = newMachineNameTb.Text.Trim();
            // 带机名入参：防输入中途按残留 machineName 假报重名；空串不查
            // 模板名单独判一道：库层按名查重区分大小写，rsj5/1 这类变体查不出来，
            // 但一建机就会撞上模板保护——故在输入阶段就把预警亮出来（与 btnOK_Click 的硬拦同一判据）。
            dupNameWarn.Visibility = (!string.IsNullOrEmpty(name) &&
                (Global_TemplateMachine.IsReservedName(name) ||
                _db.Queryable<MachineData>().Any(m => m.MachineName == name)))
                ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
