using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WarpKnittingCAD.BasicPatternData;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util.Helper;
using SqlSugar;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// 意匠横列数 designRowCourse = 1 时的基本组织页：不画垫纱效果，只在原垫纱图位置显示 H/T 叠加框。
    /// 由 MainWindow 的两处入口按 F 分派（F=2 仍走 BasicPatternWinNew，旧页零改动）。
    /// 规格见 specs/DesignRowCourse-Design.md §8。
    ///
    /// 【本轮范围＝界面 + OffCode 读写 + 导出横列数折算（乙案）】叠加框是**一列 N 行**，
    /// N = mainWin.jacSignalRow = F=1 时基准 jacOutRow 的一半 ⇒ 1*2→1、1*4→2、2*2→2、2*4→4 个字母
    /// （用户 2026-11-23 定档：「一格颜色代表一个横列的信号…原来一格对应 8 个信号，现在需要上下 2 格凑成
    /// 8 格信号」＋「只要一列就可以了」＋「jacOutRow 也需要跟着 DesignRowCourse 修改」）。
    /// **1 个字母 = 1 个 OffCode 字符 = 1 个贾卡信号**，串长与库里、与导出、与页面三方 1:1；
    /// 基准 jacOutRow（2/4/8）保持不动，只作机型档位判据，减半量一律走 jacSignalRow（见 MainWindow L310 注释）。
    /// 点一个信号格＝只换它自己那一个字符（用户 2026-11-23：「点一格字母 只换 它自己那格字符」），
    /// 双工位 H⇄T、三工位 H→T1→T2→H；一横列的多态串由逐格点击组合得到。
    /// 【行序与框宽（用户 2026-11-23 实测两条）】行序**从下往上**——最下一行 = char[0]，越往上下标越大（与导出侧
    /// 自下而上扫描意匠行同向）；框宽 64 → **32**（「改为现有宽度一半」），列宽 68 与卡片宽 68／136／204 未动。
    /// 【历史】上一版按「上下两格 = 两个横列 + 一字母绑 2 字符、串长仍 = jacOutRow」实现，
    /// 用户实测「库里 8 个信号、页面只显示 4 个，这样怎么能取正确」——显示只取组内首字符（丢一半）、
    /// 点击整组同写（越权改掉第二个数字），量纲确实错位；串长减半后该版作废。
    /// 底部 JBx.n 基础链块行与对拉等参数按旧页既有判据点亮、取值，关窗时回写 crosspull_list，「确定」时把
    /// JBx.n 写回 jacBasicPatternInfo；【2026-12-08】RT 写回已接（SaveJacRtToMachine 三连，见 btnApply/btnOk），
    /// 仍留 TODO 的处理器：模板相关已接通、RebuildLappingFromChainBlock（链块号→数码表连带重算）口径未定。
    /// 贾卡梳名不再进卡片，只写在左侧表头 jacNameHeader 一遍。
    /// </summary>
    public partial class BasicPatternSignalWin : Window
    {
        MainWindow mainWin;
        Dictionary<Color, HashSet<int>> DicColors;
        List<BorderItem> items = new List<BorderItem>();

        // 模板下拉/应用/另存/删除要直连库（口径同旧页 BasicPatternWinNew._db）
        private ISqlSugarClient _db { get => DbHelper.Instance.Db; }

        /// <summary>
        /// 本页的「纵列单独设置」显示态。初值取 mainWin.oddEvenIndependentFlag，
        /// 但勾选时只改本页字段并重排卡片——本轮不回写全局标志，避免在数据链路未接通前
        /// 连带影响旧页、导出与机型配置。
        /// </summary>
        bool _oddEvenIndependent;

        /// <summary>三工位机型（机型名以 _T 结尾）才有第三纵列，口径同旧页。</summary>
        bool IsThreeWorkstation
        {
            get
            {
#if ENABLE_SGW
                return mainWin.machine?.MachineName?.EndsWith("_T") == true;
#else
                return false;
#endif
            }
        }

        public BasicPatternSignalWin(MainWindow mainWin, Dictionary<Color, HashSet<int>> DicColors)
        {
            InitializeComponent();
            this.mainWin = mainWin;
            this.DicColors = DicColors;
            // XAML 是 CenterOwner，Owner 必须给，否则居中无基准（口径同旧页构造函数）
            this.Owner = mainWin;

            // 三个复选框只回填显示态（初值来源与旧页同：主窗体的工艺标志位），处理器本轮不改数据
            _oddEvenIndependent = mainWin.oddEvenIndependentFlag
                || mainWin.jac1EL_oppositeFlag || mainWin.jac2EL_oppositeFlag || mainWin.jac3EL_oppositeFlag;
            Independent.IsChecked = _oddEvenIndependent;
            RT_color.IsChecked = mainWin.RTbyColorFlag;
            HT_inverse.IsChecked = mainWin.HTinverseFlag;

            InitItems();

            // JBx.n 基础链块文本框与对拉行按旧页同一判据点亮（combPaths 里的 JB 名 → 第几把梳），
            // 参数值一律取 mainWin 现成字段，本页不新造判据。
            InitCrosspullFromList();
            GetJB_ELText();
            LoadTemplateList();   //填模板下拉并按当前模板高亮（不改 jacBasicPatternInfo，入口已按 F 定好）
            CreateCommand();
        }

        /// <summary>
        /// 装配每色卡片：色块 + 叠加框。框按「纵列 × 贾卡梳」两级铺开，顺序与旧页 jac_1/jac_2/jac_3 一致，
        /// 纵列数 1 / 2 / 3（普通＝1 列、纵列单独设置＝2 列、三工位＝3 列）、每列内梳数按 jacBarNum 1/2/3。
        /// 卡片宽 68／136／204（旧页 125/250/375 是给 120 宽的垫纱图让位，本页一列只放 32 宽的框）。
        /// 装配完还要排一次左侧表头的梳名（UpdateJacNameHeader），它依赖卡片容器已经生成。
        /// </summary>
        private void InitItems()
        {
            if (DicColors == null || DicColors.Keys.Count == 0)
                return;

            items = new List<BorderItem>();

            // 每把贾卡的真实梳名（JB3/JB4/JB5…）只取一份，落到左侧表头（UpdateJacNameHeader），不再进卡片数据项。
            // 口径：CollectJacPrefixes 按 machine.GuideBars 里 JB 梳的出现顺序去重，与 jacIndex（DicColors 的 value、
            // basicImages 第一维、OrgCode.JacIndex）同序 —— 该同序关系由旧页 LoadJacRtFromMachine 用 rtGrp1~3 的下标 i
            // 直接索引 prefixes[i] 坐实（i 就是贾卡 1/2/3）。
            // 刻意不用 combPaths 的下标：那条口径是「链块为空的梳不进列表」（GetBasicCombPath，旧页 L440-443 注释），
            // 会跳号，拿它当 jacIndex 就错位。
            _jacNames = CollectJacPrefixes();

            foreach (var color in DicColors.Keys)
            {
                int colorIndex = mainWin.standardColors.IndexOf(color);
                if (colorIndex < 0)
                    continue;

                var item = new BorderItem
                {
                    RectangleColor = mainWin.standardColors[colorIndex].ToString(),
                    ColorIndex = colorIndex
                };

                if (_oddEvenIndependent)
                {
                    item.PanelWidth = IsThreeWorkstation ? 204 : 136;
                    item.OddNeedleVisibility = Visibility.Visible;
                    item.EvenNeedleVisibility = Visibility.Visible;
                    if (IsThreeWorkstation)
                        item.ThreeNeedleVisibility = Visibility.Visible;
                }
                else
                {
                    item.PanelWidth = 68;
                    // 旧页 L789-790 用的是 Hidden（保留占位）而非 Collapsed，本页照旧，避免 RT 行高度跳动
                    item.OddNeedleVisibility = Visibility.Hidden;
                    item.EvenNeedleVisibility = Visibility.Hidden;
                }

                // 按颜色设置RT：显隐判据照旧页 InitGui L793-817。勾上才在每列里出现该色的 RT 下拉，
                // 同时把纵列标号 1/2/3 挪到左边给下拉腾位；三工位段旧页用 #if ENABLE_SGW 包，
                // 本页统一用 IsThreeWorkstation（含义相同：机型名以 _T 结尾）。
                if (mainWin.RTbyColorFlag)
                {
                    item.OddNeedleAlignment = "Left";
                    item.OddRTVisibility = Visibility.Visible;
                    item.ComboOddRTVisibility = Visibility.Visible;
                    item.EvenNeedleAlignment = "Left";
                    item.EvenRTVisibility = Visibility.Visible;
                    item.ComboEvenRTVisibility = Visibility.Visible;
                    if (IsThreeWorkstation)
                    {
                        // 【2026-12-08】与上面 Odd/Even 同口径：勾上按色 RT 时把标号“3”挤到左边，
                        // 给右边 ComboBox 腾位。旧写法只写了可见性没写对齐，BorderItem.ThreeNeedleAlignment 默认 null
                        // 会触发 XAML 绑定的 EnumConverter 报错(见 BorderItem 注释)。
                        item.ThreeNeedleAlignment = "Left";
                        item.ThreeRTVisibility = Visibility.Visible;
                        item.ComboThreeRTVisibility = Visibility.Visible;
                    }
                }
                else
                {
                    item.OddNeedleAlignment = "Center";
                    item.OddRTVisibility = Visibility.Hidden;
                    item.ComboOddRTVisibility = Visibility.Hidden;
                    item.EvenNeedleAlignment = "Center";
                    item.EvenRTVisibility = Visibility.Hidden;
                    item.ComboEvenRTVisibility = Visibility.Hidden;
                }

                // 框只出现在「该色所属的那几把贾卡」的位置上：颜色→贾卡的检索沿用旧页 GetJacIndexArrayByColor（见下方同名方法）。
                // 不属于的位子用 Hidden 而不是 Collapsed —— 旧页那里是一张没有内容的空白图（Jk* 无条件按 jacBarNum 置 Visible、
                // ImageSrc 留 null），用 Collapsed 会让下面的框上移，破坏「一行 = 一把贾卡」的上下对齐。
                var jacSet = GetJacIndexSetByColor(color);
                //【导出兜底：这里必须建记录】.zk/.kmo 写盘前 MainWindow 会 new 一个本页但不 Show（L15823），
                //框的 Loaded 只有显示时才触发，所以 SignalBox_Loaded → ReadOffCode 那条惰性路径在导出时一次都不跑，
                //OrgCode 只能靠这里补齐；缺一个键，导出侧 GetJac16radix 的 FindIndex 就命中 -1、紧接着
                //OrgCode[-1] 抛 ArgumentOutOfRangeException（用户 2026-12-07 实测 .zk 导出即崩在 L1948）。
                //键必须与导出侧同口径（FileRWProcess.GetJac16radix L1894/L1945）：非独立态恒查 OddNeedle=2，
                //独立态按列奇偶查 1/0；且看的是 mainWin 的全局标志——导出只认它，与本页 _oddEvenIndependent
                //（可被 oppositeFlag 单独点亮）不是同一个开关，不能用后者代判。
                //传 needleBedNum 是错的：那是针床数（0/1/2），单针床机型会建出 OddNeedle=1，导出仍查不到。
                foreach (var jac in jacSet)
                {
                    if (jac < 0 || jac >= mainWin.jacBarNum)
                        continue;          //超过本机把数的梳槽导出根本不遍历，建了只是游离记录
                    if (mainWin.oddEvenIndependentFlag)
                    {
                        ResolveOrgCode(colorIndex, jac, 1);
                        ResolveOrgCode(colorIndex, jac, 0);
                    }
                    else
                        ResolveOrgCode(colorIndex, jac, 2);
                }
                bool hasJac1 = mainWin.jacBarNum >= 1 && jacSet.Contains(0);
                bool hasJac2 = mainWin.jacBarNum >= 2 && jacSet.Contains(1);
                bool hasJac3 = mainWin.jacBarNum >= 3 && jacSet.Contains(2);

                item.Jk1 = hasJac1 ? Visibility.Visible : Visibility.Hidden;
                item.Jk2 = hasJac2 ? Visibility.Visible : Visibility.Hidden;
                item.Jk3 = hasJac3 ? Visibility.Visible : Visibility.Hidden;
                // 偶数纵列、第三纵列与奇数列同属一把贾卡（奇偶只是同一把梳的两种针法），故显隐跟着同一把梳走。
                // 旧页每梳有前床+后床两张图（Jk1 与 Jk1B），本页一个框已含前/后两段，故只取不带 B 的那组。
                if (_oddEvenIndependent)
                {
                    item.Jk12 = item.Jk1;
                    item.Jk22 = item.Jk2;
                    item.Jk32 = item.Jk3;
                    if (IsThreeWorkstation)
                    {
                        item.Jk13 = item.Jk1;
                        item.Jk23 = item.Jk2;
                        item.Jk33 = item.Jk3;
                    }
                }

                items.Add(item);
            }
            jacBP.ItemsSource = items;

            // RT 行的点亮与回填挂在 ItemsSource 之后，时机与旧页一致（旧页 InitGui L888 就在绑定数据源下一行）
            LoadJacRtFromMachine();

            // 表头的梳名要等 ItemsControl 生成卡片容器、并把框排到各自行上之后才量得到位置，
            // 所以挂到 Dispatcher 的 Loaded 优先级；同步调用会拿到空视觉树，表头一个字都不会出。
            Dispatcher.BeginInvoke(new Action(UpdateJacNameHeader), DispatcherPriority.Loaded);
        }

        /// <summary>三把贾卡的真实梳名（JB3/JB4/JB5…），按 jacIndex 同序，只喂给左侧表头用。</summary>
        List<string> _jacNames = new List<string>();

        /// <summary>
        /// 左侧表头：把贾卡梳名只写一遍，取代原先「每色卡片每行都写一遍」的 Label（色一多就重复几十遍，
        /// 是噪声不是信息，用户 2026-11-23 要求撤到左侧独立区域）。
        /// 纵向位置一律实测、不靠推算：卡片里框的 Y 由「色块条 16 + RT 行 + 6 边距」叠出来，
        /// 勾没勾「按颜色设置RT」都会改变 RT 行内容，任何硬编码都会在某个勾选态下错位。
        /// 取第一张卡片的 boxOdd1/2/3（奇数列在任何模式下都在，同一梳在各纵列同高），
        /// 用 TransformToVisual 换算到表头 Canvas，再按框的实际高度居中对齐。
        /// Jk* 用的是 Hidden 不是 Collapsed，所以「这色不属这把梳」时框仍占位、Y 不会漂。
        /// </summary>
        private void UpdateJacNameHeader()
        {
            if (jacNameHeader == null)
                return;

            jacNameHeader.Children.Clear();
            if (_jacNames == null || _jacNames.Count == 0 || jacBP.Items.Count == 0)
                return;

            double headerWidth = jacNameHeader.ActualWidth > 0 ? jacNameHeader.ActualWidth : 60;
            for (int jac = 0; jac < 3 && jac < _jacNames.Count; jac++)
            {
                if (string.IsNullOrEmpty(_jacNames[jac]))
                    continue;

                ContentControl box = FindFirstCardBox(jac);
                if (box == null || box.ActualHeight <= 0)
                    continue;

                Point origin;
                try
                {
                    origin = box.TransformToVisual(jacNameHeader).Transform(new Point(0, 0));
                }
                catch (InvalidOperationException)
                {
                    continue;   // 还没进同一棵视觉树（极端时序下容器刚重建），这一轮不画，下次 InitItems 会再来
                }

                TextBlock label = new TextBlock
                {
                    Text = _jacNames[jac],
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x42, 0x55, 0x6A))
                };
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(label, Math.Max(0, (headerWidth - label.DesiredSize.Width) / 2));
                Canvas.SetTop(label, origin.Y + (box.ActualHeight - label.DesiredSize.Height) / 2);
                jacNameHeader.Children.Add(label);
            }
        }

        /// <summary>
        /// 在第一张卡片的视觉树里找「梳号|0」那个框。
        /// 不能直接用 XAML 里的 boxOdd1 字段：它在 DataTemplate 内，同名控件每色一个，字段只绑到其中一个；
        /// 且模板内控件不在窗体的 FindName 名字作用域里，所以走 ItemContainerGenerator + 视觉树遍历。
        /// </summary>
        private ContentControl FindFirstCardBox(int jacIndex)
        {
            DependencyObject container = jacBP.ItemContainerGenerator.ContainerFromIndex(0) as DependencyObject;
            string tag = jacIndex + "|0";
            return FindDescendant<ContentControl>(container, b => (b.Tag as string) == tag);
        }

        private static T FindDescendant<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject
        {
            if (root == null)
                return null;

            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is T typed && match != null && match(typed))
                    return typed;

                T found = FindDescendant<T>(child, match);
                if (found != null)
                    return found;
            }
            return null;
        }

        /// <summary>
        /// 该色出现在哪几把贾卡：DicColors 的 value 就是贾卡索引集合，判据逐条照搬旧页 GetJacIndexArrayByColor（L680-691），
        /// 色不存在时返回空集合（旧页返回空数组而非 null）。
        /// 提点工艺下集合里存的是「梳号×2＋针床」（0..5），旧页 InitGui L761-767 先 /2 归一到梳号，本页同样处理——
        /// 因为本页一把梳只有一个框（内含前/后两段），同一把梳的前后床两项归并成一个梳号即可。
        /// </summary>
        private HashSet<int> GetJacIndexSetByColor(Color color)
        {
            var jacBars = new HashSet<int>();
            if (DicColors == null || !DicColors.TryGetValue(color, out var raw) || raw == null)
                return jacBars;

            bool tiDian = mainWin.patternModel == Global_PTNMODEL.PTNMODEL_2COLOR_CUSTOM;
            foreach (int v in raw)
                jacBars.Add(tiDian ? v / 2 : v);

            return jacBars;
        }

        // 收集 machine.GuideBars 中贾卡梳栉前缀（按出现顺序去重，如 JB1/JB2/JB3）。逐条照搬旧页 CollectJacPrefixes（L893-912）。
        private List<string> CollectJacPrefixes()
        {
            var result = new List<string>();
            var bars = mainWin.machine?.GuideBars;
            if (bars == null)
                return result;
            foreach (var b in bars)
            {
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

        /// <summary>
        /// 第 jacIndex 把贾卡是否拥有可用的第三工位。判据：机型梳栉表里存在名为 "JBX.3" 的梳且其「使用」≠ 0。
        /// 不存在或使用=0 都视为「无第三工位」 ⇒ 该把贾卡的信号格只在 H ↔ T 两态之间切换，不出现 T1/T2。
        /// 口径与旧页 BasicPatternWinNew.OffCode_MouseLeftButtonDown 用 curJacXThree 门控三态循环一致（L2040），
        /// 但旧页只判「存不存在」，新页额外加「Usage != 0」（机型参数配置里可以显式把 JBX.3 的使用改为 0）。
        /// 梳名统一走 "JBX" + '.' + '3'，并对旧数据里的 '-' 分隔做容错。
        /// </summary>
        private bool IsThirdStationUsable(int jacIndex)
        {
            if (!IsThreeWorkstation) return false;                     // 非 _T 机型此页也不进三态分支，直接给 false
            var bars = mainWin.machine?.GuideBars;
            if (bars == null) return false;
            if (jacIndex < 0 || jacIndex >= _jacNames.Count) return false;
            string key = _jacNames[jacIndex] + ".3";
            foreach (var b in bars)
            {
                string name = b?.GuideBarName?.ToUpper()?.Replace('-', '.');
                if (name == key)
                    return b.Usage != 0;
            }
            return false;                                             // 未找到 JBX.3 ⇒ 没有第三工位
        }

        // 取第 groupIdx 个贾卡组指定针床梳的裸 RT：back=false→JBn.1(前床)，true→JBn.2(后床)。
        // 提点若无 .2 记录则回退 .1；找不到返回 0。照搬旧页 GetJacBedRt（L916-933）。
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

        // RT 裸值(-2..2) → ComboBox SelectedIndex(0..4)，越界钳位。同旧页 RtToSelIdx（L936-942）。
        private static int RtToSelIdx(int rt)
        {
            int idx = rt + 2;
            if (idx < 0) idx = 0;
            if (idx > 4) idx = 4;
            return idx;
        }

        // 从机型梳栉参数回填每组贾卡的前/后针床RT到下拉框；后针床控件仅提点工艺可见；勾选“按颜色设置RT”时置灰。
        // 照搬旧页 LoadJacRtFromMachine（L945-979）：rtGrp1~3 与 comboJacNRT(NRTb) 都是 FindName 取的，
        // 不是直接引用控件名——这也是我上一版误判「rtGrp 没有任何赋值点」的原因。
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
        
        /// <summary>
        /// 将下拉框RT写回梳栉：提点工艺前下拉→JBn.1、后下拉→JBn.2（前后独立）；非提点仍把本组所有 JBn.* 写同值。
        /// 逐字符照旧页 SaveJacRtToMachine（BasicPatternWinNew L1001-1033）。旧写法本页没有这一步
        /// （类头注释里「RT 写回…仍是空实现 + TODO」），改 RT 点应用/确定后 machine.GuideBars 里还是旧值，
        /// 重开窗口 LoadJacRtFromMachine 从 GuideBars 回填 → 显示回到改前的值（用户 2026-12-08 实测 RT 改 0 重开仍显示 1）。
        /// </summary>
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

        // H=不偏移→白底黑字；T=偏移→红底白字。字母和底色是同一个信号的两面，必须一起翻（用户 2026-11-21 规格）。
        // 红值与 XAML 里段2 的 #FFD40000 同源，改一处两处都要跟着改。
        private static readonly Brush SegmentHBackground = Brushes.White;
        private static readonly Brush SegmentTBackground = new SolidColorBrush(Color.FromRgb(0xD4, 0x00, 0x00));
        private static readonly Brush SegmentHForeground = Brushes.Black;
        private static readonly Brush SegmentTForeground = Brushes.White;
        // 段间 1px 分隔线，与原先 XAML 里写死的那条同值（#FFBFBFBF）；改成动态生成段后由代码加。
        private static readonly Brush SegmentDividerBrush = new SolidColorBrush(Color.FromRgb(0xBF, 0xBF, 0xBF));

        /// <summary>
        /// 三工位 T1/T2 的底色照旧页左面板原色（BasicPatternWinNew L2001-2007：T1=Aqua、T2=Aquamarine），
        /// 两种都是浅底，故字色沿用黑（旧页也只改 Background、没动前景）。H 那一态仍用本页定档的白底黑字。
        /// </summary>
        private static readonly Brush SegmentT1Background = Brushes.Aqua;
        private static readonly Brush SegmentT2Background = Brushes.Aquamarine;

        /// <summary>
        /// 框里的字母数＝一个意匠格（颜色）持有的贾卡信号数＝mainWin.jacSignalRow
        /// ⇒ 1*2→1、1*4→2、2*2→2、2*4→4（用户 2026-11-23 定档：F=1 一格颜色代表**一个横列**的信号，
        /// 信号数是 F=2 的一半；1 个字母 = 1 个 OffCode 字符 = 1 个信号，与库里串长 1:1 对照）。
        /// 框就是一列 N 行（用户 2026-11-23：「只要一列就可以了」），不再拆上下两格。
        /// 【历史】前两版分别按「每格 jacOutRow/2 个字母横排」和「上下 2 格 × 每格 pair 数、一字母绑 2 字符」画，
        /// 前者被实测指出「2*4 不该 8 个」、后者被指出「库里 8 个信号只显示 4 个，取不正」；
        /// 根因是当时把串长钉死在基准 jacOutRow 上。串长减半（jacSignalRow）后这两版一并作废。
        /// </summary>
        private int SignalCount
        {
            get { return mainWin.jacSignalRow; }
        }

        /// <summary>框宽，与 XAML 里 SignalBox 样式的 Width 同源（改一处须改两处）；一列排布下即每行字母条的宽度。
        /// 2026-11-23 用户「改为现有宽度一半」⇒ 64 → 32；列宽 68 未动，框在列内居中。</summary>
        private const double BoxWidth = 32;
        /// <summary>一个信号行的高度，沿用原先「一段 24」的口径；框高 = SignalCount × 24。</summary>
        private const double CellHeight = 24;

        /// <summary>
        /// 框所在纵列 → OrgCodeConfigData.OddNeedle。口径逐条照旧页：奇数列 1（L1038）、偶数列 0（L1074）、
        /// 第三纵列 3（L1488）；不勾选「纵列单独设置」时旧页走 else 分支一律取「全针」2（L1113/L1230/L1345/L1523），
        /// 所以非独立态下三列都按 2 取——那时页面上本来也只亮奇数列那一列。
        /// </summary>
        private int GetOddNeedleFromColumn(int columnIndex)
        {
            if (!_oddEvenIndependent)
                return 2;
            switch (columnIndex)
            {
                case 0: return 1;
                case 1: return 0;
                default: return 3;
            }
        }

        /// <summary>
        /// 这个框位子上到底有没有「该色·该梳」的数据：与 InitItems 点亮 Jk1/Jk2/Jk3（以及跟着同值的
        /// Jk*2/Jk*3）用的是同一条判据 —— 梳槽号在 machine 的贾卡把数内，且该色出现在这把梳的位图里。
        /// 判据本身沿用旧页（GetJacIndexArrayByColor 的集合 + jacBarNum 上界），本页不新造第二套。
        /// 供 SignalBox_Loaded 掐掉 Hidden 框的取数动作：Hidden 只影响渲染，不影响 Loaded 是否触发，
        /// 不加这道判据就会为不存在的梳槽凭空补记录（详见 SignalBox_Loaded 内那段实测数据）。
        /// </summary>
        private bool IsBoxRealized(int colorIndex, int jacIndex)
        {
            if (mainWin.standardColors == null || colorIndex < 0 || colorIndex >= mainWin.standardColors.Count)
                return false;
            if (jacIndex < 0 || jacIndex >= mainWin.jacBarNum)
                return false;

            return GetJacIndexSetByColor(mainWin.standardColors[colorIndex]).Contains(jacIndex);
        }

        /// <summary>
        /// 取某色·某梳·某纵列对应的 OrgCode 记录。
        /// -1 那段必须照旧页 L1039-1044 处理：GetOrgCodeFromColor 找不到时会 new 一条游离记录（返回 -1），
        /// 直接改它的 OffCode 是写不进数据的，得先 Add 进 OrgCode 列表。
        /// </summary>
        private OrgCodeConfigData ResolveOrgCode(int colorIndex, int jacIndex, int oddNeedle)
        {
            if (mainWin.jacBasicPatternInfo == null || mainWin.jacBasicPatternInfo.OrgCode == null)
                return null;

            int orgIndex = mainWin.GetOrgCodeFromColor(colorIndex, jacIndex, oddNeedle, out OrgCodeConfigData cfg);
            if (orgIndex == -1 && cfg != null && cfg.OffCode != null)
                mainWin.jacBasicPatternInfo.OrgCode.Add(cfg);

            return cfg;
        }

        /// <summary>
        /// 认框身份 = 「色号 + 梳号 + 纵列号」，两个来源：
        /// 梳号|纵列号 取自 XAML 里写死的**字面量** Tag；色号取自 box.DataContext（BorderItem.ColorIndex）。
        /// 【2026-11-22 改】原先三段全靠 XAML 的 StringFormat={}{0}|0|0 拼，实测（用户日志 tag='12'、tagOk=false）
        /// 标记扩展解析会把 '|' 之后的内容整个吞掉，只剩色号 → 9 个框一律在此早退、一段都不生成。
        /// 字面量字符串不经过标记扩展，'|' 才安全；色号本就在数据项里，也不必再拼进 Tag。
        /// </summary>
        private static bool TryResolveBoxIdentity(ContentControl box, out int colorIndex, out int jacIndex, out int columnIndex)
        {
            colorIndex = -1;
            jacIndex = -1;
            columnIndex = -1;

            if (box == null)
                return false;

            BorderItem item = box.DataContext as BorderItem;
            if (item == null)
                return false;
            colorIndex = item.ColorIndex;

            string[] parts = (box.Tag as string)?.Split('|');
            if (parts == null || parts.Length != 2)
                return false;

            return int.TryParse(parts[0], out jacIndex) && int.TryParse(parts[1], out columnIndex);
        }

        /// <summary>取该框对应的 OffCode（按色·梳·纵列定位记录）。
        /// 【注意】本方法会写数据，不是纯读：走到 ResolveOrgCode，表里没有这个「色+梳+针别」的键时会 new 一条
        /// 并 Add 进 OrgCode 列表（那是点击路径要的语义）。所以调用方必须自己先过 IsBoxRealized 判据，
        /// 否则 Hidden 的空位子也会被凭空补上记录（2026-11-24 实测过一次，注释原先写的「只读，不改数据」是错的）。
        /// </summary>
        private string ReadOffCode(int colorIndex, int jacIndex, int columnIndex)
        {
            OrgCodeConfigData cfg = ResolveOrgCode(colorIndex, jacIndex, GetOddNeedleFromColumn(columnIndex));
            return cfg?.OffCode;
        }

        /// <summary>
        /// 某个字符是 H 才算不偏移。【只服务双工位】——三工位的串存的是数字工位号（'0'=H、'1'=T1、'2'=T2），
        /// 用这个判据会把 '0' 读成偏移，故 _T 一律走下面的 ReadStations / StationLabel。
        /// </summary>
        private static bool GetCharIsH(string offCode, int charIndex)
        {
            if (string.IsNullOrEmpty(offCode) || charIndex >= offCode.Length)
                return true;
            return offCode[charIndex] == 'H';
        }

        /// <summary>
        /// 把 OffCode 拆成「每字符一个工位号」：0=H（不偏移）、1=T1、2=T2；不足按 0 补、多余尾部忽略。
        /// 调用方按信号下标 1:1 取（1 字母 = 1 字符 = 1 信号，串长 = mainWin.jacSignalRow）。
        /// 数字串正好逐字符对上；标签串 "T1"/"T2" 一字母吃两个字符，与减半后的数字串长不匹配，
        /// 这是 _T 存量标签串的已知遗留（本页写回一律写数字工位号，新数据不会再长成标签串）。
        /// 两种存量写法都认，判据全部取自旧页，不新造：
        ///  · 数字串 '0'/'1'/'2' —— 三工位的默认串就是数字（GetDefaultOffCodeAndLayout 的 "00"/"0000"/"00000000"），
        ///    2D 侧对 _T 也是逐字符读数字（MainWindow L10344 `c=='0'?0:c=='1'?1:2`）；
        ///  · 标签串 "H"/"T"/"T1"/"T2" —— 旧页左面板拼串用的写法（BasicPatternWinNew L2039-2046），
        ///    导出前会被 Replace 成数字（MainWindow L12011-12014、FileRWProcess L1220-1224），
        ///    "T" 与 "T1" 同义即来自那张替换表（L1928-1932）。
        /// 其余字符（'-'、未选中）按 0=H，与原「空/短一律算 H」的口径一致。
        /// </summary>
        private static int[] ReadStations(string offCode, int letterCount)
        {
            int[] stations = new int[letterCount];
            if (string.IsNullOrEmpty(offCode))
                return stations;

            int i = 0;
            for (int k = 0; k < letterCount; k++)
            {
                if (i >= offCode.Length)
                    break;              // 串已用尽，剩下的字母保持 H(0)

                char c = offCode[i];
                if (c == 'T' && i + 1 < offCode.Length && (offCode[i + 1] == '1' || offCode[i + 1] == '2'))
                {
                    stations[k] = offCode[i + 1] - '0';
                    i += 2;             // "T1"/"T2" 是一个字母的两个字符
                }
                else if (c == 'T')
                {
                    stations[k] = 1;
                    i += 1;
                }
                else
                {
                    stations[k] = (c >= '0' && c <= '2') ? c - '0' : 0;
                    i += 1;
                }
            }
            return stations;
        }

        /// <summary>工位号 → 页面标签文字：0→H、1→T1、2→T2（旧页 L1999-2013 的三个显示态）。</summary>
        private static string StationLabel(int station)
        {
            if (station == 1) return "T1";
            if (station == 2) return "T2";
            return "H";
        }

        /// <summary>存量串短于应有长度时按 H 补齐（老库/异常数据兜底）；长出来的尾部原样保留、不截断。</summary>
        private static char[] EnsureOffCodeLength(string offCode, int length)
        {
            char[] chars = (offCode ?? "").ToCharArray();
            if (chars.Length >= length)
                return chars;

            char[] padded = new string('H', length).ToCharArray();
            Array.Copy(chars, 0, padded, 0, chars.Length);
            return padded;
        }

        /// <summary>
        /// 点一个信号格＝**只换它自己那一个字符**（1 字母 = 1 字符 = 1 信号），同色其它格都不动
        /// （用户 2026-11-23 定档：「点一格字母 只换 它自己那格字符」）。
        /// 双工位 H⇄T；三工位（_T）沿 H→T1→T2→H 三值轮流前进一档（判据同旧页 L1999-2013），
        /// 写回的是数字工位号 '0'/'1'/'2'，不是旧页面板那种 "T1"/"T2" 标签串——标签串一个信号占两个字符以上，
        /// 会把「1 字母 = 1 字符」这条对照破掉，且 _T 的 2D 侧是逐字符读数字的（L10344），'T' 会被读成工位 2。
        /// 写完串长 = SignalCount = mainWin.jacSignalRow（F=1 时 1/2/2/4，正是 F=2 的一半）。
        /// </summary>
        private void CycleSignalCell(int colorIndex, int jacIndex, int columnIndex, int signalIndex)
        {
            if (signalIndex < 0 || signalIndex >= SignalCount)
                return;

            int oddNeedle = GetOddNeedleFromColumn(columnIndex);   //提出来成局部：本方法内多处要用同一个针别判据，不能各算一次
            OrgCodeConfigData cfg = ResolveOrgCode(colorIndex, jacIndex, oddNeedle);
            if (cfg == null)
                return;

            int total = SignalCount;

            if (IsThreeWorkstation)
            {
                int[] stations = ReadStations(cfg.OffCode, total);
                if (IsThirdStationUsable(jacIndex))
                    stations[signalIndex] = (stations[signalIndex] + 1) % 3;         // 三态: H → T1 → T2 → H
                else
                    stations[signalIndex] = stations[signalIndex] == 0 ? 1 : 0;      // JBX.3 使用=0/缺失 ⇒ 两态: H ↔ T（存量 '2' 点击后归为 H）
                cfg.OffCode = new string(stations.Select(s => (char)('0' + s)).ToArray());
                return;
            }

            char[] charsBuf = EnsureOffCodeLength(cfg.OffCode, total);
            charsBuf[signalIndex] = charsBuf[signalIndex] == 'H' ? 'T' : 'H';

            cfg.OffCode = new string(charsBuf);
        }

        /// <summary>
        /// 框初始化：生成**一列 N 行**（N = SignalCount = mainWin.jacSignalRow ⇒ 1*2→1、1*4→2、2*2→2、2*4→4），
        /// 一行一个信号格、独占框宽 32（用户 2026-11-23：「只要一列就可以了」），行间补 1px 浅灰分隔线，
        /// 最后按 OffCode 落字母与底色。
        /// 【行序从下往上】用户 2026-11-23：「数据是从下往上排列，不是从上往下」⇒ 循环变量 cell 是从顶部数第几行，
        /// 写进 Tag 的信号下标要反过来取 rows - 1 - cell，于是**最下一行 = char[0] = 第 0 个信号**、越往上下标越大，
        /// 与导出侧自下而上扫描意匠行的方向同向（FileRWProcess 的 for (hei = totalBmpHeight - 1; hei >= 0; hei--)）。
        /// 行 Grid.Tag 与信号格 Border.Tag 存的都已经是「信号下标」（= 字符下标，1:1），落色与点击两侧都只读这个 Tag，
        /// 所以反转只影响视觉排布，读写判据一行没动。Border 兜一层 Background 才有整块命中区，不然只有字那一小块能点。
        /// 保留每行一层 UniformGrid(Columns=1) 是刻意的：点击命中链（Border → UniformGrid → Grid →
        /// StackPanel(segmentHost) → TemplatedParent）与旧版逐字不变，减少回归面。
        /// </summary>
        private void SignalBox_Loaded(object sender, RoutedEventArgs e)
        {
            ContentControl box = sender as ContentControl;

            if (!TryResolveBoxIdentity(box, out int colorIndex, out int jacIndex, out int columnIndex))
                return;

            StackPanel host = box.Template?.FindName("segmentHost", box) as StackPanel;
            if (host == null)
                return;

            int rows = SignalCount;
            if (rows <= 0)
                return;

            double fontSize = LetterFontSize(1, IsThreeWorkstation);     // 一列排布：每格独占框宽

            host.Children.Clear();
            for (int cell = 0; cell < rows; cell++)
            {
                int signalIndex = rows - 1 - cell;      // 自下往上：底部那一行才是第 0 个信号
                Grid row = new Grid { Width = BoxWidth, Height = CellHeight, Background = SegmentHBackground, Tag = signalIndex };

                UniformGrid signalRow = new UniformGrid { Rows = 1, Columns = 1 };
                TextBlock text = new TextBlock
                {
                    Text = "H",
                    FontSize = fontSize,
                    Foreground = SegmentHForeground,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Border signalHost = new Border
                {
                    Background = SegmentHBackground,
                    Child = text,
                    Tag = signalIndex
                };
                signalHost.MouseLeftButtonUp += SignalCell_MouseLeftButtonUp;
                signalRow.Children.Add(signalHost);
                row.Children.Add(signalRow);

                if (cell < rows - 1)
                    row.Children.Add(new Border
                    {
                        BorderBrush = SegmentDividerBrush,
                        BorderThickness = new Thickness(0, 0, 0, 1),
                        Height = 1,
                        VerticalAlignment = VerticalAlignment.Bottom
                    });

                host.Children.Add(row);
            }

            // 【Hidden 框不取数、也就不建记录】上面生成行的动作照做（UpdateJacNameHeader 要靠这些框量梳名行的
            // 纵向位置，撤掉行会破坏「一行 = 一把贾卡」的对齐），只掐掉最后这一步「读 OffCode」。
            // 为什么必须掐：XAML 每色卡片固定铺 9 个框（梳槽 0/1/2 × 纵列 0/1/2），不属于本机的梳槽在 InitItems
            // 里给的是 Hidden 而不是 Collapsed，Hidden 照样触发 Loaded ⇒ 原先无条件走 ReadOffCode →
            // ResolveOrgCode → GetOrgCodeFromColor，查不到就 new 一条游离记录并 Add 进表。
            // 实测佐证（用户 2026-11-24 导的 261124-1.csv，25 条）：16 条来自模板（Id 21-36、JacBasicPatternId=4、
            // 全 jac=0、全 8 字符）+ 9 条运行时新建（Id=0、JacBasicPatternId=0、全 4 字符），而这 9 条正好等于
            // 「4 色 × 3 把梳槽 − 模板已存在的 3 条（色 4/12/1 的 jac=0）」；其中 4 条 jac=2 落在本机根本没有的
            // 第三把贾卡上（RDPJ6/2 双贾卡，jacBarNum=2），另 3 条（色 4/12 的 jac=1、色 2 的 jac=0）落在
            // 「该色不在这把梳的位图里」的位子上——页面上这些位子本来就是空的，记录却已经进表。
            // 判据一律复用 InitItems 点亮 Jk* 显隐那三条（梳槽号 < jacBarNum 且该色归属这把梳），本页不另造口径。
            // 与旧页对照：旧页按 GetJacIndexArrayByColor 只遍历该色真正所属的梳，RT 侧循环上界是 jacBarNum 且
            // orgCodeIndex==-1 时 continue 不 Add，所以旧页不会多建 ⇒ 这条差异是新页引入的，本改动把它改回同构。
            // 影响面：这些垃圾记录不参与导出（导出按 jacBarNum 只取 jac=0/1），但会随 .zkp 落盘、让组织数据表虚增。
            // 已经存进旧工程的垃圾条目本改动不负责清理（只停止继续增殖）。
            // F=2 走的是旧页（MainWindow 按 designRowCourse 分流，L15318/L18403），本文件不参与 ⇒ F=2 行为逐位不变。
            if (!IsBoxRealized(colorIndex, jacIndex))
                return;

            ApplyOffCodeToBox(box, ReadOffCode(colorIndex, jacIndex, columnIndex), IsThirdStationUsable(jacIndex));
        }

        /// <summary>
        /// 字母字号：一列排布下每格独占框宽 32 ⇒ 双工位 16 号、三工位（要写 "T1"/"T2" 两字符）14 号。
        /// 形参 signals 保留是给「一格要横向铺几个信号」的旧口径留位，本页现已恒传 1。
        /// </summary>
        private static double LetterFontSize(int signals, bool threeStation = false)
        {
            if (signals >= 2) return threeStation ? 11 : 13;
            return threeStation ? 14 : 16;
        }

        /// <summary>
        /// 按 OffCode 重落框内每一行的文字 / 字色 / 底色：行 Grid.Tag 里的信号下标 = 字符下标（1 字母 = 1 字符 = 1 信号，
        /// 与库里串长 mainWin.jacSignalRow 1:1，不再出现「显示取首字符、丢后半」的量纲错位）；
        /// 行序自下往上，故最下一行吃 char[0]。三样一起落，避免调用方只改文字漏掉颜色。双工位落 H/T 两态，三工位落 H/T1/T2 三态。
        /// threeState=false（且为 _T 数字串）⇒ 本把贾卡无可用第三工位，非零位一律归为 "T"，不出现 T2。
        /// </summary>
        private void ApplyOffCodeToBox(ContentControl box, string offCode, bool threeState)
        {
            StackPanel host = box?.Template?.FindName("segmentHost", box) as StackPanel;
            if (host == null)
                return;

            // 三工位先把整串拆成工位号（数字串/标签串都认），避免逐格重复扫描
            int[] stations = IsThreeWorkstation ? ReadStations(offCode, SignalCount) : null;

            foreach (Grid row in host.Children.OfType<Grid>())
            {
                if (!(row.Tag is int signalIndex))
                    continue;

                UniformGrid signalRow = row.Children.OfType<UniformGrid>().FirstOrDefault();
                if (signalRow == null)
                    continue;

                for (int j = 0; j < signalRow.Children.Count; j++)
                {
                    Border signalHost = signalRow.Children[j] as Border;
                    TextBlock text = signalHost?.Child as TextBlock;
                    if (text == null)
                        continue;

                    int charIndex = signalIndex;

                    if (stations != null)
                    {
                        int station = stations[charIndex];
                        if (threeState)
                        {
                            text.Text = StationLabel(station);
                            text.Foreground = SegmentHForeground;   // Aqua/Aquamarine 是浅底，黑字（同旧页面板）
                            signalHost.Background = station == 0 ? SegmentHBackground
                                                  : station == 1 ? SegmentT1Background : SegmentT2Background;
                        }
                        else
                        {
                            // 无可用第三工位：与双工位同款渲染，非零一律归为 "T" 红底白字，不引入 T2。
                            bool isT = station != 0;
                            text.Text = isT ? "T" : "H";
                            text.Foreground = isT ? SegmentTForeground : SegmentHForeground;
                            signalHost.Background = isT ? SegmentTBackground : SegmentHBackground;
                        }
                        continue;
                    }

                    bool isH = GetCharIsH(offCode, charIndex);
                    text.Text = isH ? "H" : "T";
                    text.Foreground = isH ? SegmentHForeground : SegmentTForeground;
                    signalHost.Background = isH ? SegmentHBackground : SegmentTBackground;
                }
            }
        }

        /// <summary>
        /// 点某一个信号格：只换该信号的字符写回 OffCode，再按新串重落本框（以数据为准刷新，不让视图与库里脱节）。
        /// 格的身份 = 所在框的「色号（DataContext）+ 梳号|纵列号（Tag 字面量）」+ 生成时写进本格 Border.Tag 的全局信号下标。
        /// 命中链：信号格 Border → 本横列 UniformGrid → 行 Grid → StackPanel(segmentHost) → TemplatedParent（框）。
        /// 写回只落到 OrgCodeConfigData.OffCode，仿真/垫纱侧重建（旧页那套 RefreshEachJacRTList / RebuildLapping）
        /// 仍由主流程在关窗后统一走，本页不在点击时机触发。
        /// </summary>
        private void SignalCell_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            Border signalHost = sender as Border;
            Grid row = (signalHost?.Parent as UniformGrid)?.Parent as Grid;
            StackPanel host = row?.Parent as StackPanel;
            ContentControl box = host?.TemplatedParent as ContentControl;
            if (box == null || !(signalHost.Tag is int signalIndex))
                return;

            if (!TryResolveBoxIdentity(box, out int colorIndex, out int jacIndex, out int columnIndex))
                return;

            CycleSignalCell(colorIndex, jacIndex, columnIndex, signalIndex);
            ApplyOffCodeToBox(box, ReadOffCode(colorIndex, jacIndex, columnIndex), IsThirdStationUsable(jacIndex));
        }

        /// <summary>
        /// 对拉初值：按下标取 mainWin.crosspull_list，越界一律当 (false,false)。
        /// 口径同旧页构造函数（旧页经 RBR_*_check 属性 + DataContext 绑定落到控件，本页没有那层，直接写控件）。
        /// </summary>
        private void InitCrosspullFromList()
        {
            var first = GetCrosspullAt(mainWin.crosspull_list, 0);
            RBR_Front_12.IsChecked = first.Item1;
            RBR_Back_12.IsChecked = first.Item2;
            var second = GetCrosspullAt(mainWin.crosspull_list, 1);
            RBR_Front_22.IsChecked = second.Item1;
            RBR_Back_22.IsChecked = second.Item2;
            var third = GetCrosspullAt(mainWin.crosspull_list, 2);
            RBR_Front_32.IsChecked = third.Item1;
            RBR_Back_32.IsChecked = third.Item2;
        }

        /// <summary>crosspull_list 的契约是「至少 3 条」，但库里 CrossPull 格式不全时条数会不足，故越界当 (false,false)。</summary>
        private static (bool, bool) GetCrosspullAt(List<(bool, bool)> list, int index)
        {
            if (list == null || index < 0 || index >= list.Count) return (false, false);
            return list[index];
        }

        /// <summary>ESC 关窗，注册方式与旧页 CreateCommand 一致。</summary>
        private void CreateCommand()
        {
            RoutedCommand winESC = new RoutedCommand();
            winESC.InputGestures.Add(new KeyGesture(Key.Escape));
            CommandBindings.Add(new CommandBinding(winESC, Window_Close));
        }

        /// <summary>
        /// 底部 JBx.n 基础链块行与对拉行的点亮：梳名取自 mainWin.combPaths，按第二段首字符 1/2/3 分槽，
        /// 值取自 mainWin.jacBasicPatternInfo 的 JB11…JB33。列号按梳名前缀定、.3 格额外过「使用」≠0，
        /// 口径与旧页 GetJB_ELText（2026-12-10 改后）一致；横线惯例名仍先还原成点再解析。
        /// 两处有意不搬：
        /// 1) 旧页点亮时还会显示左栏的 orgInfo1~3，本页左栏已整块删除；
        /// 2) 旧页末尾那段「第三工位兜底点亮」（ApplyThirdStationLabel）不搬——本页 JBx.3 的写回还没接通，
        ///    兜底点亮只会给出一个填了也不生效的格子，等 P4-b 与主循环一并补。
        /// </summary>
        public void GetJB_ELText()
        {
            if (mainWin.combPaths == null || mainWin.jacBasicPatternInfo == null)
                return;

            // 列号按梳名前缀在机型梳榜里的次序定（JB3→0、JB4→1、JB5→2），不再数「combPaths 里出现了几根 .1 梳」：
            // 旧写法只要某根 .1 梳链块为空没进 combPaths（GetBasicCombPath 的「缺数据不进表」口径），
            // 后面整把贾卡就会往前串一列，格子里的梳名与它实际读写的 JB 字段对不上。
            List<string> jacPrefixes = CollectJacPrefixes();
            for (int i = 0; i < mainWin.combPaths.Count(); i++)
            {
                if (!mainWin.combPaths[i].Item1.ToUpper().StartsWith("JB"))
                {
                    continue;
                }

                string[] strParts = mainWin.combPaths[i].Item1.Split('.');
                if (strParts.Length < 2)
                {
                    strParts = mainWin.combPaths[i].Item1.Replace('-', '.').Split('.');
                    if (strParts.Length < 2) continue;
                }

                // 这把梳属于第几把贾卡：按前缀定列（口径同本页 IsThirdStationUsable 用的 _jacNames）；
                // 前缀不在机型梳榜（已删梳的残留列等）⇒ 这根梳不占格子。
                string jacPrefix = strParts[0].ToUpper();
                int jacCol = jacPrefixes == null ? -1 : jacPrefixes.FindIndex(p => p == jacPrefix);
                if (jacCol < 0 || jacCol > 2) continue;

                switch (strParts[1].Substring(0, 1))
                {
                    case "1":
                        if (jacCol == 0)
                        {
                            lblJB11.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB11.Text = mainWin.jacBasicPatternInfo.JB11;
                            ControlLBLTEXTJBVisable(lblJB11, JB11);
                            ControlJB1Visable(true);
                        }
                        else if (jacCol == 1)
                        {
                            lblJB21.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB21.Text = mainWin.jacBasicPatternInfo.JB21;
                            ControlLBLTEXTJBVisable(lblJB21, JB21);
                            ControlJB2Visable(true);
                        }
                        else if (jacCol == 2)
                        {
                            lblJB31.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB31.Text = mainWin.jacBasicPatternInfo.JB31;
                            ControlLBLTEXTJBVisable(lblJB31, JB31);
                            ControlJB3Visable(true);
                        }
                        break;

                    case "2":
                        if (jacCol == 0)
                        {
                            lblJB12.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB12.Text = mainWin.jacBasicPatternInfo.JB12;
                            ControlLBLTEXTJBVisable(lblJB12, JB12);
                        }
                        else if (jacCol == 1)
                        {
                            lblJB22.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                            JB22.Text = mainWin.jacBasicPatternInfo.JB22;
                            ControlLBLTEXTJBVisable(lblJB22, JB22);
                        }
                        else if (jacCol == 2)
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
                            // 「使用=0」的 .3 梳、或机型里根本没这根梳 ⇒ 不点亮这一格（与本页 IsThirdStationUsable 的两态门控同源）。
                            if (!IsThirdStationUsable(jacCol)) break;
                            if (jacCol == 0)
                            {
                                lblJB13.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                                JB13.Text = mainWin.jacBasicPatternInfo.JB13;
                                ControlLBLTEXTJBVisable(lblJB13, JB13);
                            }
                            else if (jacCol == 1)
                            {
                                lblJB23.Content = strParts[0] + "." + strParts[1].Substring(0, 1);
                                JB23.Text = mainWin.jacBasicPatternInfo.JB23;
                                ControlLBLTEXTJBVisable(lblJB23, JB23);
                            }
                            else if (jacCol == 2)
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
        }

        private void ControlLBLTEXTJBVisable(System.Windows.Controls.Label lblJB, System.Windows.Controls.TextBox txtJB)
        {
            lblJB.Visibility = Visibility.Visible;
            txtJB.Visibility = Visibility.Visible;
        }

        /// <summary>第 1 把贾卡的标签/文本框/对拉行显隐（旧页同名方法，去掉左栏 orgInfo1 那一行）。</summary>
        private void ControlJB1Visable(bool enable)
        {
            if (enable == true)
            {
                lblDirJB12.Visibility = Visibility.Visible;
                RBR_Front_12.Visibility = Visibility.Visible;
                RBR_Back_12.Visibility = Visibility.Visible;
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
#if ENABLE_SGW
                if (mainWin.machine?.MachineName?.EndsWith("_T") == true)
                {
                    lblJB33.Visibility = Visibility.Collapsed;
                    JB33.Visibility = Visibility.Collapsed;
                }
#endif
            }
        }

        /// <summary>
        /// 「纵列独立设置」：行为照旧页 Independent_Click（L4642-4699）—— 回写全局 oddEvenIndependentFlag 与
        /// CurrentCheckBox2Mode；取消勾选时若对拉还有勾着的，先弹确认，用户不同意就退回勾选态并保留独立标志。
        /// 重排卡片用本页 InitItems（旧页是 InitGui，本页卡片内容只由显示态决定，二者等价）。
        /// </summary>
        private void Independent_Click(object sender, RoutedEventArgs e)
        {
            if (Independent.IsChecked == true)
            {
                mainWin.oddEvenIndependentFlag = true;
                mainWin.CurrentCheckBox2Mode = BasicPatternWinNew.CheckBox2Mode.Independent;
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
                mainWin.CurrentCheckBox2Mode = BasicPatternWinNew.CheckBox2Mode.Linked;
            }

            if (mainWin.jacBasicPatternInfo == null)
                return;

            // 显示态与旧页 InitGui L733-738 同判据：对拉标志任一为真也算独立
            _oddEvenIndependent = mainWin.oddEvenIndependentFlag
                || mainWin.jac1EL_oppositeFlag || mainWin.jac2EL_oppositeFlag || mainWin.jac3EL_oppositeFlag;
            InitItems();
        }

        /// <summary>锁定：只切遮罩显隐。TODO(P4-b)：与旧页一致地禁用各行编辑。</summary>
        private void btnLock_Click(object sender, RoutedEventArgs e)
        {
            mask.Visibility = mask.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }

        // ---- 以下处理器本轮一律留空：控件已在 XAML 中就位，行为待接数据阶段实现 ----

        private void RectangleBtn_Click(object sender, RoutedEventArgs e)
        {
            // 方案 1 取消了「选中色 + 更新」，点色块不再需要选中语义
        }

        private void comboOddRT_SelectionChanged(object sender, SelectionChangedEventArgs e) { }
        private void comboOddRT_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) { }
        private void comboEvenRT_SelectionChanged(object sender, SelectionChangedEventArgs e) { }
        private void comboThreeRT_SelectionChanged(object sender, SelectionChangedEventArgs e) { }
        /// <summary>
        /// JBx.1 文本被手改后重算对拉链块串，判据照旧页 JB11/JB21/JB31ChangeBasicPattern（L4580-4595）。
        /// 只写 JBx.2，JBx.2 自身没挂 TextChanged，不会来回触发。
        /// 旧页那三行用的是 SqlSugar.Extensions 里的 string.IsNullOrEmpty() 扩展，本页没引那个 using，
        /// 改用等价的 string.IsNullOrEmpty(...)，判空语义不变。
        /// </summary>
        private void JB11ChangeBasicPattern(object sender, TextChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(JB11.Text)) return;
            JB11_Opposite();
        }
        private void JB21ChangeBasicPattern(object sender, TextChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(JB21.Text)) return;
            JB21_Opposite();
        }
        private void JB31ChangeBasicPattern(object sender, TextChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(JB31.Text)) return;
            JB31_Opposite();
        }
        /// <summary>
        /// 「按颜色设置RT」：照旧页 RT_color_Click（L4701-4715）回写 RTbyColorFlag 后重建 ——
        /// 重建里 InitItems 会把每列的 RT 下拉放出来/收回，LoadJacRtFromMachine 会据此把按梳的 RT 组置灰。
        /// 旧页末尾那两行 clickOdd/clickEvenButtonFlag_list 的重置本页没有对应字段（它服务于垫纱图的逐色刷新判定），不搬。
        /// </summary>
        private void RT_color_Click(object sender, RoutedEventArgs e)
        {
            mainWin.RTbyColorFlag = RT_color.IsChecked == true;
            InitItems();
        }

        /// <summary>
        /// 「H/T 反向」：照旧页 HT_inverse_Click（L4147-4155）回写 HTinverseFlag 后重建。
        /// 重建会重走 InitItems → 模板重载 → SignalSegment_Loaded 回读 OffCode，所以框显的是库里的真值。
        /// 要说清的一处：旧页的反向是拿 SwapHTLinq 去改喂给垫纱图的串，OffCode 本身不动；本页不画垫纱图，
        /// 故这里只落全局标志（供旧页、仿真与导出侧读取），不改 OffCode。
        /// </summary>
        private void HT_inverse_Click(object sender, RoutedEventArgs e)
        {
            mainWin.HTinverseFlag = HT_inverse.IsChecked == true;
            InitItems();
        }
        /// <summary>
        /// 对拉勾选（Checked/Unchecked 共用一个处理器，XAML 里两个都挂了）：重算本把梳的 JBx.2。
        /// 旧页同名处理器（BasicPatternWinNew L3953-4017）在此之后还做了三件事，本轮没搬：
        /// SetOddEvenCoupledLink（顺带改 oddEvenIndependentFlag 与 patternModel）、btnApply_Click + InitGui（全量应用重建）、
        /// RTbyColorFlag 下重置 clickOdd/clickEvenButtonFlag_list（那两字段本页没有）。
        /// 搬前两条会在工作表未接的阶段改到导出用的全局标志，故先只落"链块号显示"这一条。
        /// </summary>
        private void JB11_Opposite_Checked(object sender, RoutedEventArgs e) => JB11_Opposite();
        private void JB21_Opposite_Checked(object sender, RoutedEventArgs e) => JB21_Opposite();
        private void JB31_Opposite_Checked(object sender, RoutedEventArgs e) => JB31_Opposite();

        private void JB11_Opposite()
        {
            mainWin.jac1EL_oppositeFlag = (bool)RBR_Front_12.IsChecked || (bool)RBR_Back_12.IsChecked;
            ApplyCrosspullChainBlockText(RBR_Front_12, RBR_Back_12, JB11, JB12);
        }

        private void JB21_Opposite()
        {
            mainWin.jac2EL_oppositeFlag = (bool)RBR_Front_22.IsChecked || (bool)RBR_Back_22.IsChecked;
            ApplyCrosspullChainBlockText(RBR_Front_22, RBR_Back_22, JB21, JB22);
        }

        private void JB31_Opposite()
        {
            mainWin.jac3EL_oppositeFlag = (bool)RBR_Front_32.IsChecked || (bool)RBR_Back_32.IsChecked;
            ApplyCrosspullChainBlockText(RBR_Front_32, RBR_Back_32, JB31, JB32);
        }

        /// <summary>
        /// 拿 JBx.1 的链块串按「前/后针床」勾选状态重排出 JBx.2，逐字符照旧页 JB11/JB21/JB31_Opposite
        /// （BasicPatternWinNew L4019-4113，那三份只差控件名，这里合并成一个带参的）。
        /// 单针床（2 pair）只有前针床一种重排；双针床（4 pair）三种勾选组合各一种；
        /// 两个都没勾时旧页 else 里没有 (false,false) 分支，落到"不赋值"= JBx.2 等于 JBx.1 原串，此处保持一致。
        /// 与旧页的唯一差别：旧页 else 直接取 parts[2]/parts[3]，串里 pair 数不是 4（比如只有 1 段）时会越界抛异常，
        /// 这里改成 parts.Length 不足 4 就不动 —— 只把"崩溃"换成"保持原样"，四个分支本身一字未改。
        /// </summary>
        private static void ApplyCrosspullChainBlockText(CheckBox front, CheckBox back, TextBox source, TextBox target)
        {
            string originalText = source.Text;
            if (string.IsNullOrWhiteSpace(originalText)) return;

            string[] parts = originalText.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            bool isFront = front.IsChecked == true;
            bool isBack = back.IsChecked == true;

            if (parts.Length == 2)
            {
                if (isFront)
                    originalText = parts[1] + "/" + parts[0] + "//";
            }
            else if (parts.Length >= 4)
            {
                if (isFront && !isBack)
                    originalText = parts[2] + "/" + parts[1] + "/" + parts[0] + "/" + parts[3] + "//";
                if (!isFront && isBack)
                    originalText = parts[0] + "/" + parts[3] + "/" + parts[2] + "/" + parts[1] + "//";
                if (isFront && isBack)
                    originalText = parts[2] + "/" + parts[3] + "/" + parts[0] + "/" + parts[1] + "//";
            }

            target.Text = originalText;
        }
        // ===================== 模板下拉/应用/另存/删除（接通版，口径对齐旧页 BasicPatternWinNew）=====================

        /// <summary>
        /// 装载模板下拉：主实体 SELECT 带 RowCourse(+JB13 组) 先幂等补列；只取当前 designRowCourse 的模板，
        /// 与 InitBasicPatternInfo 同口径，避免 F=1 页串到 F=2 的模板。仅填充+高亮，绝不整体替换 jacBasicPatternInfo
        /// （入口已按 F 定好，构造期重挑会覆盖用户在别处刚载的数据）。
        /// </summary>
        private void LoadTemplateList(string selectName = null)
        {
            ProgramInitHelper.EnsureSchemaColumns();
            mainWin.BasicPatternInfos = _db.Queryable<JacBasicPatternData>()
                .Includes(a => a.OrgCode)
                .Where(a => a.RowCourse == mainWin.designRowCourse)
                .ToList();
            comApplyTemplate.ItemsSource = PopulateTemplateItems(mainWin.BasicPatternInfos.Select(a => a.TemplateName));
            string cur = selectName ?? mainWin.jacBasicPatternInfo?.TemplateName;
            if (!string.IsNullOrEmpty(cur))
                SelectTemplateByName(cur);
        }

        /// <summary>切换基本组织模板：按名查库落到 mainWin.basicPatternTemplate（供「应用」使用），并按机型把数裁掉不存在的梳。
        /// 不改 jacBasicPatternInfo，真正套用是「应用」按钮。口径照旧页 L4266-4294。</summary>
        private void comApplyTemplate_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var comboBox = sender as ComboBox;
            // 占位“请选择”项不参与查询（CanDelete=false），保持置空早退口径
            if (!(comboBox?.SelectedItem is BasicTemplateItem selectedItem) || !selectedItem.CanDelete)
            {
                mainWin.basicPatternTemplate = null;
                return;
            }

            ProgramInitHelper.EnsureSchemaColumns();
            mainWin.basicPatternTemplate = _db.Queryable<JacBasicPatternData>()
                                      .Includes(a => a.OrgCode)
                                      .First(a => a.TemplateName == selectedItem.Name);
            if (mainWin.basicPatternTemplate == null || mainWin.machine == null)
                return;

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

        /// <summary>应用选中模板：判据逐条照旧页 L4300-4379（同排版、同工艺、把数匹配），命中后把模板套到当前数据并重建。</summary>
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
                // 按模板 CrossPull 重解对拉串；空/格式不全按 3 个 (false,false) 兜底（条数契约同旧页，页面固定读 [0..2]）
                var matches = Regex.Matches(mainWin.jacBasicPatternInfo.CrossPull ?? string.Empty, @"\((true|false),\s*(true|false)\)");
                mainWin.crosspull_list = matches.Cast<Match>()
                    .Select(m => (bool.Parse(m.Groups[1].Value), bool.Parse(m.Groups[2].Value))).ToList();
                if (mainWin.crosspull_list.Count < 3)
                    mainWin.crosspull_list = new List<(bool, bool)> { (false, false), (false, false), (false, false) };

                InitCrosspullFromList();       //对拉勾选回填控件
                InitItems();                   //重建卡片：OffCode 从新模板 OrgCode 回读
                GetJB_ELText();                //重亮链块行
                RefreshLappingEffectAndSim();  //作废垫纱缓存并全量重建
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("SaveFailure") + ex.Message);
            }
        }

        /// <summary>另存/覆盖模板：先提交链块文本，落 MachineName/PatternModel/CrossPull，重名走覆盖确认，最后刷新下拉。
        /// 判据照旧页 L4385-4474；存盘走 MainWindow 的 Save/SaveAs（已按 designRowCourse 落 RowCourse）。</summary>
        private void btnSaveTemplate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (mainWin.jacBasicPatternInfo == null)
                    return;

                InputMessage inputMessage = new InputMessage { Owner = this };
                inputMessage.ShowDialog();
                if (inputMessage.DialogResult != true) return;
                string name = inputMessage.Tag?.ToString();
                if (string.IsNullOrEmpty(name))
                {
                    MessageBox.Show((string)Application.Current.FindResource("TemplateNamePrompt"));
                    return;
                }
                // 不能与默认模板同名
                if (IsDefaultTemplateName(name))
                {
                    MessageBox.Show((String)Application.Current.FindResource("DuplicateTemplateName"),
                        (String)Application.Current.FindResource("Prompt"), MessageBoxButton.YesNo, MessageBoxImage.Error);
                    return;
                }

                CommitChainBlockText();   //把底部链块文本框落回 jacBasicPatternInfo（等价旧页在此逐条读 JB*.Text）
                mainWin.jacBasicPatternInfo.MachineName = mainWin.machine.MachineName;
                mainWin.jacBasicPatternInfo.PatternModel = mainWin.patternModel;
                mainWin.crosspull_list = new List<(bool, bool)>
                {
                    ((bool)RBR_Front_12.IsChecked,(bool)RBR_Back_12.IsChecked),
                    ((bool)RBR_Front_22.IsChecked,(bool)RBR_Back_22.IsChecked),
                    ((bool)RBR_Front_32.IsChecked,(bool)RBR_Back_32.IsChecked)
                };
                mainWin.jacBasicPatternInfo.CrossPull = GetCrossPullListToString(mainWin.crosspull_list);

                if (_db.Queryable<JacBasicPatternData>().Where(a => a.TemplateName == name).Any())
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
                LoadTemplateList(name);   //刷新下拉并高亮刚保存的模板
                MessageBox.Show((string)Application.Current.FindResource("SaveSuccess"));
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("SaveFailure") + ex.Message);
            }
        }

        /// <summary>下拉行内✕按下：拦截 PreviewMouseLeftButtonDown 并置 Handled，直接按悬停行模板名删除（与旧页同机制）。</summary>
        private void DeleteTemplateItem_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (sender is Button btn && btn.DataContext is BasicTemplateItem item && item.CanDelete)
                DeleteTemplateByName(item.Name);
        }

        /// <summary>按模板名删除（含 OrgCode 级联）。默认模板不可删；删的是当前选中项则清选中，随后刷新下拉。口径照旧页 L4491-4519。</summary>
        private void DeleteTemplateByName(string templateName)
        {
            if (string.IsNullOrWhiteSpace(templateName))
                return;

            ProgramInitHelper.EnsureSchemaColumns();
            JacBasicPatternData jac = _db.Queryable<JacBasicPatternData>()
                .Includes(a => a.OrgCode)
                .First(a => a.TemplateName == templateName);
            if (jac == null)
                return;

            if (IsDefaultTemplateName(jac.TemplateName))
            {
                MessageBox.Show((string)Application.Current.FindResource("TemplatePrompt"));
                return;
            }

            _db.DeleteNav(jac).Include(a => a.OrgCode).ExecuteCommand();
            if ((comApplyTemplate.SelectedItem as BasicTemplateItem)?.Name == templateName)
                comApplyTemplate.SelectedItem = null;
            MessageBox.Show((string)Application.Current.FindResource("DeletedSuccessfully"));
            LoadTemplateList();   //刷新下拉
        }

        /// <summary>8 个内置默认模板名（网孔/对拉各 1*2/1*4/2*2/2*4），占用同名保护，与旧页字面量一致。</summary>
        private static bool IsDefaultTemplateName(string name)
        {
            return name == "1*2网孔模板" || name == "1*4网孔模板" || name == "2*2网孔模板" || name == "2*4网孔模板"
                || name == "1*2对拉模板" || name == "1*4对拉模板" || name == "2*2对拉模板" || name == "2*4对拉模板";
        }

        /// <summary>下拉数据源封装：模板名列表 → BasicTemplateItem，首项补“请选择”占位（CanDelete=false）。同旧页。</summary>
        private static List<BasicTemplateItem> PopulateTemplateItems(IEnumerable<string> names)
        {
            var items = new List<BasicTemplateItem>
            {
                new BasicTemplateItem { Name = Application.Current.TryFindResource("PlsSelect") as string ?? "请选择", CanDelete = false }
            };
            items.AddRange(names.Where(n => !string.IsNullOrEmpty(n)).Distinct().Select(n => new BasicTemplateItem { Name = n, CanDelete = true }));
            return items;
        }

        /// <summary>按模板名选中下拉项（数据源是 BasicTemplateItem，统一走名称匹配）。同旧页。</summary>
        private void SelectTemplateByName(string name)
        {
            comApplyTemplate.SelectedItem = (comApplyTemplate.ItemsSource as IEnumerable<BasicTemplateItem>)
                                            ?.FirstOrDefault(a => a.Name == name);
        }

        /// <summary>crosspull_list → "((a,b),(c,d),(e,f))" 去外层括号后的串，格式与旧页解析判据一致。同旧页。</summary>
        private string GetCrossPullListToString(List<(bool, bool)> list)
        {
            return string.Join(",", list.Select(t => $"({t.Item1.ToString().ToLower()},{t.Item2.ToString().ToLower()})"));
        }
        /// <summary>
        /// 「应用」：不关窗，把本页已即时写回的 OffCode 落到垫纱效应图与 2D 仿真。
        /// 旧页对应的是「更新」按钮（UpdateButton → btnUpdate_Click → Update_HT，L4717-4820），
        /// 本页 XAML 里这颗叫「应用」且原先是空壳，所以改完 H/T 点它画面不动。
        /// 【2026-12-08】补上旧页 btnUpdate 同口径的 RT 写回三连：SaveJacRtToMachine → RefreshEachJacRTList
        /// → SyncJacSimParamRT，使底部每梳 RT 下拉的修改即时落回 GuideBars/导出列表/仿真参数；
        /// RebuildLappingFromChainBlock 仍按原计划不接（链块号口径未定，与 btnOk 那条是同一件事）。
        /// </summary>
        private void btnApply_Click(object sender, RoutedEventArgs e)
        {
            SaveJacRtToMachine();
            mainWin.RefreshEachJacRTList();
            mainWin.SyncJacSimParamRT();
            // 链块文本框 → combCanvas.xCombTrack + 垫纱数码表（与旧页 btnApply 同口径）。必须在重绘之前，
            // CreateConnectJacCombNew 读的正是 xCombTrack；本页仍不接 RebuildLappingFromChainBlock，见方法注释。
            updateLappingdataTableAndCombCanvas();
            RefreshLappingEffectAndSim();
        }

        /// <summary>
        /// 收口口径逐字符照旧页 Update_HT 末尾（L4801-4819）：仿真开着先 UpdateDraw2D，再把六把梳的
        /// 垫纱效应缓存整组作废、调 CreateConnectJacCombNew 全量重建。
        /// 本页不需要旧页那段 offCode1~8 拼串：H/T（及三工位值）的写回是即时的（ToggleSignal 直接落 cfg.OffCode），
        /// 这里只负责"让画面跟上模型"。旧页的小预览图 imgX 本页没有（左栏放大区已删），故不搬。
        /// </summary>
        private void RefreshLappingEffectAndSim()
        {
            if (mainWin.Simulation_2DButton.IsChecked == true)
                mainWin.UpdateDraw2D();

            for (int i = 0; i < 6; i++)//改变基本组织后所有的垫纱清空
            {
                if (mainWin.JacCombCanvasAll[i] == null) continue;
                for (int j = 0; j < 6; j++)
                {
                    if (mainWin.JacCombCanvasAll[i][j] != null)
                        mainWin.JacCombCanvasAll[i][j] = null;
                }
            }
            mainWin.CreateConnectJacCombNew();
        }

        /// <summary>
        /// 「确定」：先把底部链块文本框落回 mainWin.jacBasicPatternInfo，再关窗。
        /// 写回这七行逐字符照旧页 btnOk_Click L3753-3768 —— 原先本页只 Close()，用户在 JBx.n 里改的链块号
        /// 出了窗口就丢（模型里还是旧值），是纯漏接，不是口径未定。
        /// 旧页 btnOk 在此之前的两项校验只搬了「三把 .3 全空」那条（L3746-3752）；Updata_oddEvenIndependent
        /// 未搬，它顺带改导出用的 oddEvenIndependentFlag/patternModel，与对拉处理器里没搬的那条是同一件事。
        /// 旧页紧随其后的 SaveJacRtToMachine / RefreshEachJacRTList / SyncJacSimParamRT /
        /// RebuildLappingFromChainBlock 一条都没接（F=1 下口径未定，属 P4-b 写回批次），
        /// 所以确定后链块号已进模型、会随工程存盘，但垫纱数码表不会立刻按新链块重算。
        /// UpdateDraw2D / CreateConnectJacCombNew 这两条已接（2026-11-23 用户实测：改完 H/T 点确定，垫纱效应不重绘）：
        /// 走「应用」同一收口 RefreshLappingEffectAndSim()，覆盖 H/T 改动；链块号改动要连带重算数码表仍待 P4-b。
        /// ESC / 标题栏关闭（Window_Close）仍旧页口径不写回，只回写 crosspull_list。
        /// </summary>
        private void btnOk_Click(object sender, RoutedEventArgs e)
        {
            // 三工位机型至少要有一把贾卡是三工位（照旧页 L3744-3752）：三把的 .3 全空说明没用到第三工位，
            // 属配置错误，拦下来别让它带着错的链块提交。非 _T 机型该判断无意义，故一并跳过。
            if (mainWin.machine?.MachineName?.EndsWith("_T") == true
                && JB13.Text.Trim() == "" && JB23.Text.Trim() == "" && JB33.Text.Trim() == "")
            {
                MessageBox.Show((string)Application.Current.FindResource("ThreeStationAtLeastOneBar"),
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            CommitChainBlockText();
            // 【2026-12-08】RT 写回三连，与上方 btnApply 同一口径：不接的话改完 RT 点确定，
            // GuideBars 仍是旧值，重开窗口又回填成改前的数（用户实测 RT 改 0 重开显示 1）。
            SaveJacRtToMachine();
            mainWin.RefreshEachJacRTList();   // 同步 eachJacRT_list，导出与工程存盘(JacSetting.EachJacRT)才拿得到新值
            mainWin.SyncJacSimParamRT();      // 仿真参数页跟随，与旧页 btnOk 同口径
            updateLappingdataTableAndCombCanvas();  // 链块号 → combCanvas.xCombTrack + 垫纱数码表，需早于下面的重绘
            RefreshLappingEffectAndSim();   // 关窗前把本页改动落到垫纱效应与 2D 仿真（旧页 btnOk 同口径的最后两条）
            Close();
        }

        /// <summary>
        /// 把 JBx.1 / JBx.2（三工位再加 JBx.3）写回 jacBasicPatternInfo。
        /// 没有的梳对应文本框是 Hidden 且内容为空，写回会把它在模型里的值刷成 ""，与旧页同口径
        /// （旧页 btnOk 也是无条件整组赋值），那几项本就只对存在的梳有意义。
        /// </summary>
        private void CommitChainBlockText()
        {
            if (mainWin.jacBasicPatternInfo == null)
                return;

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
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e) => Close();

        /// <summary>
        /// 把本页底部各 JB 链块文本框的内容，按「梳名对应」回写进 combCanvas 对应层的 xCombTrack，
        /// 并同步垫纱数码表 LappingdataTable 对应列。逻辑与旧页 BasicPatternWinNew 同名方法一致（F=2 页）。
        /// 旧页那边另有 RebuildLappingFromChainBlock 先按链块重算表，本页没接它（链块号→数码表连带重算
        /// 的口径未定），所以表与 xCombTrack 全靠这里补齐，否则改完链块点确定/应用，导 KMO（读表）
        /// 与存 .zkp 的 YarnDigital（读 xCombTrack）两边还是旧值。
        /// 匹配判据：层 Name 以 "JB" 开头，且与本页某个 lblJBxx.Content（GetJB_ELText 写入的真实梳名，
        /// 如 "JB3.1"）去掉分隔符后相等 —— 带点名与横线名(JB3-1)归一到同一口径；真正无关的梳（GB/PB
        /// 或已删梳残留列）仍不会命中。
        /// </summary>
        private void updateLappingdataTableAndCombCanvas()
        {
            // 本页控件名与旧页同构（XAML L288-343），一组 Label 与同格 TextBox 配对
            var jbLabelTextBoxPairs = new (System.Windows.Controls.Label lab, System.Windows.Controls.TextBox txt)[]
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
                // 可能不一致，先按原名精确取，取不到再按「去分隔符」同口径找列。注意 Replace 必须传
                // 两个字符串：('.' 配 "") 那种 (char,string) 无重载，引入 Accord.Math 的页里会误绑扩展方法。
                // 写 Rows[] 而不是 DefaultView：与 MainWindow 手改数码后的同步一致，不受视图 RowFilter 影响。
                var lapTable = mainWin.LappingdataTable;
                string lapColName = null;
                if (lapTable != null)
                {
                    if (lapTable.Columns.Contains(jbLayer.Name)) lapColName = jbLayer.Name;
                    else
                    {
                        string normLayerName = jbLayer.Name.Replace("-", "").Replace(".", "");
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

                // 同步更新 LappingdataTable 该列：按表全花高整列循环写入，偶数行=Item1、奇数行=Item2，
                // 与 GetpathList/ShowData 的行布局一致。不能只写 jbFull 前几行，否则层高≠表高时
                // 会留下旧链块的尾行，表与 xCombTrack 分岔。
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
        /// 首帧渲染完成后再量一次表头。构造函数里 InitItems 已经排了一次 Loaded 优先级的调度，
        /// 但那时 ItemsControl 可能还没走完 arrange（量不到框的真实 Y），这里兜一次，两次都是先清空再画，幂等。
        /// </summary>
        private void Window_ContentRendered(object sender, EventArgs e)
        {
            UpdateJacNameHeader();
        }

        /// <summary>
        /// 关窗：先把各行收回 Hidden、再把对拉状态回写 mainWin.crosspull_list，口径同旧页 Window_Close。
        /// crosspull_list 是既有链路（仿真与导出都读它），本页控件与旧页同名同语义，故照搬回写。
        /// </summary>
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

        /// <summary>滚轮行为与旧页一致：Ctrl+滚轮纵向、普通滚轮横向，位移系数 0.3 并钳制在可滚范围内。</summary>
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
    }
}
