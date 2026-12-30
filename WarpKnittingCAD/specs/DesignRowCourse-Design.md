# 意匠横列数（designRowCourse）功能设计规格

> 状态：设计已定稿（含作用域边界），待实现。本轮**只做 UI 与 designRowCourse 变量抽取**，不改导入/导出、不改数据库结构、不做 F 的持久化恢复。
> 范围：把散落在源码里写死的「花高 = 位图高 × 2」口径抽成可配置字段 `designRowCourse`（只允许 1 / 2）；新建工艺页增加「意匠横列数」独立下拉；意匠图在 F=1 时按位图行翻倍显示；新开一个基本组织信号页（只显示 H/T，不画垫纱图）。
> 前提：现有全部机型与工艺均为 `designRowCourse = 2`。本设计的硬性验收条件是 **F=2 行为逐位不变（零回归）**。

## 1. 需求与决策记录

原始需求三条：

1. 新建工艺页增加「意匠横列数」选项，并给出布局改法；
2. F=1 时花高与位图高度相等，现有贾卡意匠图的一格改为两格显示；
3. 基本组织只设定一个横列的数据，重新设计页面，不再绘制垫纱效果，只显示 H/T 信号。

讨论过程中定下的决策（逐条对应，实现时不得自行扩展）：

| # | 决策 | 说明 |
|---|---|---|
| D1 | 本功能**不影响导出数据格式** | F=1 只是「一个颜色对应一个横列」，每个颜色对应的贾卡信息少一半；`rowHeight` 不是花高，不参与本次换算 |
| D2 | 变量名 `designRowCourse`，只允许 1 / 2 | 源码中「花高与位图高相差的 2」全部改为该字段 |
| D3 | 新建页**单独加一个 ComboBox**；机型参数页**不加列**，保持原有数据结构 | 不动 `t_machinedata`、不动 `MachineData`、不动 `MachineParameterWindow` |
| D4 | F=1 时花高**允许奇数** | 撤掉新建页「花高必须偶数」的强制校验 |
| D5 | 标尺**按位图格数绘制**，F=1/2 都跟格数走，不做任何改动 | 不引入「格号 × F」的刻度口径 |
| D6 | 基本组织新页：H/T 叠加框画在**原垫纱图位置**；**左栏（含左栏下部）全部删除** | 不在左栏放大区绘制 |
| D7 | 本轮**不动导入/导出数据**，只改 UI 与 designRowCourse 相关变量抽取 | 见 §10 已知不闭环 |
| D8 | 新页交互采用**方案 1**：叠加框可直接点击切 H ⇄ T（每色每段独立）；底部 JB 文本框语义改为「批量设定，对所有颜色生效」，取消「选中色 + 更新」 | 见 §8.5 |
| D9 | F 的重开恢复**本轮不实现**（无现网数据可验证反推公式），只留只读埋点日志 | 见 §9 |

## 2. 术语与不变式

| 名称 | 含义 | 真值来源 |
|---|---|---|
| `newPtnHeight` | **花高**（横列数），用户在参数设定页输入的值 | MainWindow.xaml.cs L294 |
| `totalBmpHeight` | **位图高**（意匠图行数，1 像素 = 1 格） | 由花高除以 F 得到 |
| `basicHeights[i]` | 第 i 块（A~F）的位图行数 | `UpdatebasicHeights()` L29168-29175 |
| `jacSize[i].ptnHeight` | 第 i 块存储的高度，**存的是花高** | `UpdateJacSize()` L29145-29166 |
| `designRowCourse`（F） | 每个意匠格包含的横列数，∈ {1, 2}，默认 2 | 本次新增 |
| `jacOutRow` | 贾卡工艺输出横列数（2/4/8），由 `jacFabricInfo`/`SelectedLayoutType` 决定 | **与 F 无关，不参与本次改造** |

**核心不变式**（改动后任何时刻都必须成立）：

```
newPtnHeight == totalBmpHeight * designRowCourse
jacSize[i].ptnHeight == basicHeights[i] * designRowCourse
```

## 3. 字段与两个换算 helper

在 `MainWindow` 新增字段（放在 `newPtnHeight` 附近，L294 区域）：

```csharp
public int designRowCourse = 2;   // 意匠横列数：每个意匠格包含的横列数，只允许 1 / 2
```

所有换算**只走这两个 helper**，禁止在业务代码里再出现裸 `2` 或裸 `/ designRowCourse`：

```csharp
/// 位图行 → 花高
public int PtnHeightOf(int bmpRows) => bmpRows * designRowCourse;

/// 花高 → 位图行（向上取整，等价现有「偶数 /2、奇数 /2+1」）
public int BmpRowsOf(int ptnHeight)
    => ptnHeight > 0 ? (ptnHeight + designRowCourse - 1) / designRowCourse : 0;
```

> 必须写成 ceil 形式：现有代码在 4 处都是「偶数 `/2`、奇数 `/2+1`」（L11225-11228、SizeChangePage L124-127 等）。直接换成 `/ designRowCourse` 会在奇数花高时少一行位图，而 D4 要求 F=1 允许奇数花高。

赋值入口只有一个：新建工艺页的下拉（§6）。其余路径全部是**读取**。

## 4. 变量抽取点位清单（实施期编号，原 18 处 + 实测补 4 处）

> 实施状态：**P1 已完成**（2026-11-20），F=2 零回归待 §12 实测确认。下表「状态」列为落地结果。

| # | 位置 | 现写法 | 改为 |
|---|---|---|---|
| 1 | MainWindow.xaml.cs L294 | 字段注释「花高-横列数」 | 注明 `= totalBmpHeight × designRowCourse` |
| 2 | MainWindow.xaml.cs L5067-5068（插入行列完成） | `newPtnHeight = totalBmpHeight * 2` | `PtnHeightOf(totalBmpHeight)` |
| 3 | MainWindow.xaml.cs L11225-11228（`CreateNewFile`） | `%2` / `/2` / `/2+1` 三分支 | `totalBmpHeight = BmpRowsOf(newPtnHeight)` |
| 4 | MainWindow.xaml.cs L11287（`SetScaleRatio`） | `scaleRatio = vdEff / (hdEff * 2)` | `vdEff / (hdEff * designRowCourse)` |
| 5 | MainWindow.xaml.cs L12447（打开 .zkp） | `totalBmpHeight = newPtnHeight / 2` | `BmpRowsOf(newPtnHeight)` |
| 6 | MainWindow.xaml.cs L12690（导入 BMP） | `newPtnHeight = bitmapImage.PixelHeight * 2` | `PtnHeightOf(...)` |
| 7 | MainWindow.xaml.cs L13234-13235（打开 BIN） | `newPtnHeight = totalBmpHeight * 2` | `PtnHeightOf(...)` |
| 8 | MainWindow.xaml.cs L13429（打开 .zk） | `totalBmpHeight = newPtnHeight / 2` | `BmpRowsOf(...)` |
| 9 | MainWindow.xaml.cs L13963、L13985（`ExtractJacByteDatas` / `ProcessJacRowData` 行数上界） | `JacSize[0].ptnHeight/2 * jacOutRow` | **未改**，理由见 §4.2 |
| 10 | MainWindow.xaml.cs L27273、L27280（撤销/中转站恢复） | `ptnHeight / 2`、`(…)/2` | `BmpRowsOf(...)` |
| 11 | MainWindow.xaml.cs L29154（**`UpdateJacSize`**） | `basicHeights[i] * 2` | `PtnHeightOf(basicHeights[i])` |
| 12 | MainWindow.xaml.cs L29173（**`UpdatebasicHeights`**） | `jacSize[i].ptnHeight / 2` | `BmpRowsOf(...)` |
| 13 | MainWindow.xaml.cs L9326（`GetBasicCombPath` 垫纱 Distance） | `Math.Max(1, newPtnHeight / 2)` | `Math.Max(1, newPtnHeight / designRowCourse)`，注释改「designRowCourse 个横列为组织最小单位」 |
| 14 | MainWindowModel.cs L606-607（状态栏花高） | `patternHeight = TotalBmpHeight * 2` | `× designRowCourse` |
| 15 | SizeChangePage.xaml.cs L124-127 | `%2` / `/2` / `/2+1` | `BmpRowsOf(...)` |
| 16 | AddOrSubWHPage.xaml.cs L221-222 | `totalBmpHeight * 2` | `PtnHeightOf(...)` |
| 17 | VampAutoArrayWin.xaml.cs L1930-1931 | `totalBmpHeight * 2` | `PtnHeightOf(...)`（L1925-1927 注释同步） |
| 18 | FileRWProcess.cs L433 / L1880 / L1936 / L2126 / L2213-2214 | `* 2`、`/ 2` 各一处 | 依次用 `PtnHeightOf` / `BmpRowsOf` |

### 4.1 实施中新发现的同类点位（原清单遗漏，已一并接入）

| # | 位置 | 现写法 | 改为 | 为什么要改 |
|---|---|---|---|---|
| 19 | MainWindow.xaml.cs L18578（`LappingDataWindow` 入口补建垫纱表） | `Math.Max(1, newPtnHeight / 2)` | `/ designRowCourse` | 与第 13 处同口径的两个独立构造点，不改就一个跟 F、一个不跟 |
| 20 | SizeChangePage.xaml.cs L112-113 | `new WriteableBitmap(w, MainWindow.newPtnHeight / 2, …)` 预览层/颜色隐藏层 | `MainWindow.BmpRowsOf(…)` | 缩放后重建辅助位图的高度，必须等于位图行，否则与 `totalBmpHeight` 不一致 |
| 21 | MainWindowModel.cs L734（`UpdateRectSize`） | `(int)Math.Round(RectHeight) * 2` | `* DesignRowCourse` | 状态栏选区高度与花高同源，只改第 14 处会让两者在 F=1 下打架 |
| 22 | MainWindow.xaml.cs L27300-27301（`UpdateAllFromRecord`） | `newPtnHeight = avg; totalBmpHeight = avg / 2;` | 引入局部 `ptnHeightAvg`，位图行走 `BmpRowsOf` | 原写法把 `totalBmpHeight` 复用成「花高之和」再除二，语义含混；拆开后 F=2 逐位等价 |
| 23 | MainWindow.xaml.cs L26034、L26040（**`BuildStepData`**，undo 快照） | `basicHeights[index] * 2` | `PtnHeightOf(basicHeights[index])` | 第 22 处只改了**恢复侧**，快照侧是把第 11 处 `UpdateJacSize` 的换算复制了一份、当时漏改。F=1 下往返不自洽：存 2× 花高、读回不除 ⇒ 撤销/重做把块高与 `totalBmpHeight` 翻倍（详见 §9.2.4） |

`MainWindowModel` 取 F 的方式：新增 `private int DesignRowCourse` 属性（内部 `FindMainWindow()`，口径同 `GetMachineDensity`，主窗体未就绪时回落 2），第 14/21 两点共用，不在模型里另存一份 F。

### 4.2 登记未改（有理由，不是遗漏）

| 位置 | 不改的理由 |
|---|---|
| MainWindow.xaml.cs L13982、L14004（`ExtractJacByteDatas` / `ProcessJacRowData`） | 两方法是 `static`，进不了实例 helper；且属 `.zk` 导入链路（D7）。改造需连带调用方 `GetZKJacData` 一起动签名传参，已在这两处上方留《待导入阶段改造》注释 |
| MainWindow.xaml.cs L7153 `combPaths[0].Item2.Count >= totalBmpHeight * 2` | 在 `jacBarNum <= 0` 少梳分支内，用户明确少梳不动 |
| MainWindow.xaml.cs L22699 `Draw2DCanvasManager.Height = totalBmpHeight * 2 + 2 * simM` | 2D 仿真画布，属用户「暂不动」项；且该 `2` 是否为横列语义尚未取证，待仿真阶段先澄清再定 |
| MainWindow.xaml.cs L23469 `new Rect(0, totalBmpHeight / 2.0, …)` | 浮点几何偏移（双针床下半区起点），不是花高↔位图行换算 |
| L6846、L6906、L6950、L7327、L15874、L19704、L19757、L19846、L22424 | 均在已注释掉的旧状态栏代码块内，不参与运行 |

注释文字同步（不改逻辑）：MainWindow.xaml.cs L13898、L27938、L28086-28089 里「横列数固定是 bmp 高度的 2 倍」「高度存 ×2 横列数」等表述改为按 `designRowCourse` 描述；L9392 的死变量注释 `//int count = newPtnHeight / 2;` 一并更正（已改为 `/ designRowCourse`）。

## 5. 明确**不改**的点（实现时禁止顺手改）

| 位置 | 不改的理由 |
|---|---|
| FileRWProcess.cs L1092 `rowHeight = totalBmpHeight * jacOutRow` | 导出条数，不是花高（D1） |
| FileRWProcess.cs L1795 `byte[] bytes = new byte[jacOutRow*2]` | 导出位宽，本轮不动导出（D7） |
| MainWindow.xaml.cs L9395 `lappingTargetUnits = newPtnHeight * (needleBedNum == 2 ? 2 : 1)` | 该 `2` 是**每横列的 pair 单元数（双针床 2、单针床 1）**，由针床数决定；公式已用花高本身，F=1/2 都成立。改成 F 会把「针床数」与「横列数」两个量纲焊死 |
| MainWindow.xaml.cs L9306-9308 `ordcode.Length / 2` | 链块串拆 pair（每 pair 2 个值），与横列数无关 |
| MainWindow.xaml.cs L9414 兜底 `combPairs >= newPtnHeight` | 用花高，天然正确 |
| MainWindow.xaml.cs L6852 `combTrack[0].Count / 2` | 少梳路径，**不改动**（已确认） |
| MainWindow.xaml.cs L8042 `totalBmpHeight ± length` | 按行增减，行数变化自动跟随 |
| MainWindow.xaml.cs L21733-21797 `DrawRuler_Add` | 标尺按位图格数绘制，F=1/2 都跟格数走（D5），**一行不改** |
| `t_machinedata` / `MachineData` / `MachineParameterWindow.xaml` | D3：不加列、不改数据结构 |
| `jacFabricInfo`（1\*2 / 1\*4 / 2\*2 / 2\*4）与 `jacOutRow` | 全仓到处 switch/Contains 解析，混入横列数会引发大面积解析扩散；F 独立成字段 |

## 6. 需求 1：新建工艺页布局

页面：`windows/NewCreateWindow.xaml`（标题「花型参数设定」，绝对定位布局）。

| 元素 | 现状 | 改为 |
|---|---|---|
| Window | `Height="345" Width="435" ResizeMode="NoResize"` | `Height="380"`，宽不变 |
| 上框 Border1 | 380×130 @ (20,15) | 不变 |
| 下框 Border2 | 380×95 @ (20,155) | **380×130** @ (20,155) |
| 新增行（下框第 3 行） | — | `意匠横列数` Label @ (25,246) W70 右对齐 + **独立 ComboBox** `comboDesignRowCourse` @ (95,247) W90，项 = `1` / `2`，`TabIndex="10"` |
| 右列提示 | — | 只读 Label @ (285,247)：实时显示「花高 = 位图高 × 1/2」 |
| 确定 / 取消按钮 | y = 265 | **y = 300** |

行为：

- 默认选中 2；选定后写 `mainWin.designRowCourse`，随即刷新右列提示与花高校验。
- **校验放开（D4）**：`NewCreateWindow.xaml.cs` L330-339 现在强制 `(height & 1) == 0`，报 `ErrPatternHeight`。改为按 F 判定：F=2 时仍要求偶数（保持现状），F=1 时任意正整数都通过。
- 本地化：`Language\Chinese.xaml`、`Language\English.xaml` 各新增一条资源键（建议 `DesignRowCourse` = 「意匠横列数」/「Design Courses」），页面用 `FindResource` 取，不硬编码中文。
- 机型参数页、机型表：**零改动**。

## 7. 需求 2：意匠图显示与标尺

结构上不需要「拆格」代码，三处口径换完，行数自然翻倍：

1. `totalBmpHeight = BmpRowsOf(花高)` → F=1 时行数 = 花高（原来 = 花高/2）；
2. `MainCanvasManager.Width/Height = totalBmpWidth/totalBmpHeight`（L6836-6837、L6901-6902、L19745）已是按行赋值，自动跟随；
3. `scaleRatio = 纵密 / (横密 × designRowCourse)`（L11287）→ F=1 时格高减半，同一物理花高下正好容纳两倍格数，即「原来的一格改两格显示」。

标尺按 D5 不动。纵向标尺本来就是 `totalBmpHeight × st.ScaleY` + 按格取刻度，行数翻倍即刻度自动翻倍。

代价（提前知会，非阻塞）：位图行数翻倍 ⇒ 单块位图内存与 undo 快照约 ×2（1144 高 × 1040 宽单块约 4.7MB）。

## 8. 需求 3：基本组织信号页（新窗口）

### 8.1 入口分派

新建一对文件 `windows/BasicPatternSignalWin.xaml` + `.xaml.cs`，构造签名与旧页一致 `(MainWindow, DicColors)`。现有两处入口按 F 分派，旧页一行不改：

- MainWindow.xaml.cs L15185 `new BasicPatternWinNew(this, DicColors)`
- MainWindow.xaml.cs L18266 `new BasicPatternWinNew(this, DicColors)`

```csharp
// designRowCourse == 1 → BasicPatternSignalWin；否则维持 BasicPatternWinNew
```

### 8.2 页面结构：删什么、留什么

以旧页 `BasicPatternWinNew.xaml` 为底（7 行 Grid）。

**整块删除**（旧页 L33-137 的左栏 230 宽面板，含左栏下部）：
`selectColorRect`、`selectColorNumber`、`imgX`、`offCode1`~`offCode8`、`lblUpdate`/`btnUpdate`、`lblOrgInfo`/`orgInfo1`、`orgInfo2Number`/`orgInfo2`、`orgInfo3Number`/`orgInfo3`，以及 `ColorNumber_MouseLeftButtonUp` 选中色机制。`ColumnDefinition Width="230"` 撤掉，Row0 变单列，`jacBP` 占满整宽。

**删除**（旧页 L218-306 每色卡片内的 18 张垫纱图）：
`jac_1`…`jac_33B` 全部 `Image` 及所属三列 `StackPanel` 的图位；不再调用 `ClsSimulation2D.Simulation2DDrawToImg`。

**原样保留**：色块条（130×20）+ 色号 TextBlock、每色 RT 三组下拉、Row1~Row5（JBx.1/JBx.2/JBx.3 文本框行、RT 组、对拉、H/T 反向）、Row6 模板行（`comApplyTemplate` / `btnApplyTemplate` / `btnSaveTemplate`）、底部 `btnLock`/`btnApply`/`btnOk`/`btnCancel`。

### 8.2.1 取证更正（P4 开工前读 code-behind 后修正，原 §8.3/§8.6 的假设作废）

原设计把旧页每列的 6 张图理解成「3 个组织段 × 前后床」，**错了**。逐处读到的是：

| 事实 | 证据 |
|---|---|
| 每列的 6 张图 = **3 把贾卡梳 × 前/后床**，不是 3 段 | `items[index].Jk1/Jk2/Jk3 = (mainWin.jacBarNum >= 1/2/3 ? Visible : Hidden)`（L837-839）——`Jk1/Jk2/Jk3` 按**梳数**显隐 |
| 每列代表一个**纵列**，列内 `jac_1`=JB1 该纵列前床、`jac_1B`=JB1 后床、`jac_2`=JB2 前床… | `Image_MouseDown` 的 `case "jac_1"` 取 `JB11` 前床串、`case "jac_1B"` 取同梳 `offStr_bBed_odd` 并置 `curOffCodeIsBackBedFlag = true`（L2109-2133） |
| 卡片**列数只有 1 / 2 / 3**，没有 4 | `PanelWidth` 三档：不独立奇偶 = 125（1 列）、独立 = 250（2 列）、独立且 `_T` = 375（3 列）（L773-790） |
| H/T 信号在旧页已做成 8 个可点 Label | 左栏 `offCode1`~`offCode8` + `OffCode_MouseLeftButtonDown`（L1990），点图只是切换 `curOffStr`/`curOffCodeIndex`/`curOffCodeIsBackBedFlag` 三个状态 |

由此更正 §8.3 与 §8.6（**列数与框数按用户 2026-11-20 裁决定稿，不沿用上述取证推论**）：

- 纵列数：普通机型 **1 列**；勾「纵列单独设置」2 列；三工位贾卡 3 列；
- 每列的框数 = **贾卡梳把数**（`jacBarNum` 1/2/3），从上到下即贾卡1/贾卡2/贾卡3，位置本身就代表梳子。
  > 我此前把用户的「普通机型只有一个纵列」记成「每列只 1 个框」，并写下「不再按 JB1/JB2/JB3 拆成 3 个框」——**这条作废错了**。纵列数（奇偶/三工位）与贾卡梳数是两个正交维度，用户 2026-11-21 实测指出「0 号色属于贾卡1 和贾卡2，但显示位置没有区分」，按旧页 `jac_1/jac_2/jac_3` 的纵向顺序补回梳维度。
- 首版沿用旧页列宽出成 120×240（窗口 560），用户实测反馈「H/T 框太大，颜色栏也可以改窄些，之前是为了显示垫纱图宽才需要」→ 2026-11-20 定档：框 60×80（每段 37 高、字号 16）、色块条 60×16、卡片宽 68/136/204、窗口 `Height` 420；再反馈「白红两块改成与 H/T 字母差不多」→ 2026-11-21 定档：**每段 24×24、整框 24×50（外扩横线已删）、列内居中**（色块条与卡片宽未动，用户没提）。窗口高度我自作主张降过 420→320，用户明确要求「窗体大小应该与旧窗体相同」→ **回到 `Height="700"`、`Width="1250"`，与旧页一致**。

框内白/红两段各自代表什么数据，UI 阶段用户曾明确「先不管，这步只负责设计 UI」；2026-11-21 已给出规格并接完（见 §8.4）。底部 JBx.n 基础链块与对拉等参数用户要求「保留」，已按旧页既有判据接上显示与回写（见 §8.3 末）。

### 8.3 叠加框控件规格（画在原垫纱图位置）

每色卡片由「1/2/3 个纵列 × 每列 6 张 120×120 图」改为「**纵列 × 贾卡梳** 两级铺开的叠加框」。旧页每列内是 `jac_1`(贾卡1前床) → `jac_1B`(贾卡1后床) → `jac_2` → `jac_2B` → `jac_3` → `jac_3B`（L218-246），**从上到下就是贾卡 1/2/3**；本页一个框把该色在该梳下的信号收在一起，**每梳只剩 1 个框**，位置仍代表梳子。

**框内结构（2026-11-23 第五轮定档，取代同日第四轮「恒上下两格 × 每格 `SignalPerCell` 个信号格、一字母绑 `CharsPerSignal` 个字符」）**：框是**一列 N 行**，N = `SignalCount = mainWin.jacSignalRow` ⇒ 1\*2→1、1\*4→2、2\*2→2、2\*4→4 行；**一行 = 一个贾卡信号 = 一个 OffCode 字符**（1:1，「每格几个信号 / 一字母吃几个字符」那套分组量已删）。**行序从下往上**（用户 2026-11-23：「数据是从下往上排列，不是从上往下」）：最下一行 = `char[0]` = 第 0 个信号，越往上下标越大，与导出侧自下而上扫描意匠行（`for (hei = totalBmpHeight - 1; hei >= 0; hei--)`）同向。框宽 32（同日由 64 减半，用户「改为现有宽度一半」）、行高 24 ⇒ 框高 = N × 24（2\*4 为 96）；列宽 68 与卡片宽 68／136／204 未动，框在列内居中。字号恒取单字母档 16（三工位 14，要写 "T1"/"T2" 两字符）。**命中单位 = 一行**，点它只换 `OffCode[signalIndex]` 一个字符。

RDPJ6/2（双针床双贾卡，基准 `jacOutRow = 8`、`jacSignalRow = 4`）F=1 的框，库里串 4 字符（示例 `HHTT`）：

```
JB3 ─┐ ┌──────┐  最上行 = char[3] = 'T' → 红底白字
     │ ├──────┤  ← 1px 浅灰分隔线
     │ │      │  第 3 行 = char[2] = 'T' → 红底白字
     │ ├──────┤
     │ │      │  第 2 行 = char[1] = 'H' → 白底黑字
     │ ├──────┤
     │ │      │  最下行 = char[0] = 'H' → 白底黑字   ← 串的第一个字符落在最底行
     │ └──────┘
     │    ↕ 6px
JB4 ─┤ ┌──────┐  下一把贾卡梳的框（同样一列 N 行、同样自下往上）
     │ └──────┘
```

梳名（JB3 / JB4 / …）**不在卡片里**，写在色卡片左侧一条 60 宽的独立表头上、整页只出现一遍（用户 2026-11-23 问题 1）。

框顶/底的**外扩横线已于 2026-11-21 删除**（用户问「方框上的横线是什么、能否去除」）。它是最初照参考图加的一对 `Path`，超框宽 8px、两端 2px 竖头，用来标记信号框上下边界；框缩到 24 宽后反而像多余杂线，故整对删掉，模板里只剩外框 `Border` + 一个**空的** `segmentHost`（行与行间那条 1px 分隔线由 code-behind 逐行补，不在模板里）。

- 外框 `Border BorderThickness="1"` 深灰；`SignalBox` 样式 `Width` 24 → 64 → **32**（2026-11-23 用户「改为现有宽度一半」；列宽 68 未动，框在列内居中）、`Height="Auto"`；模板内只留一个**空的** `StackPanel x:Name="segmentHost"`（`Orientation=Vertical`），框内内容全部由 code-behind 的 `SignalBox_Loaded` 生成——**一列 N 行**，N = `SignalCount = mainWin.jacSignalRow` ⇒ 1\*2→1、1\*4→2、2\*2→2、2\*4→4 行；每行一个 `Grid` 32×24，内含一条 `UniformGrid`（`Rows=1, Columns=1`）+ 一个 `Border`/`TextBlock` 信号格，非末行补 1px 底部分隔线；**行序从下往上**：写进 `Tag` 的信号下标 = `rows - 1 - cell`，故最下一行是 `char[0]`（用户 2026-11-23「数据是从下往上排列，不是从上往下」），落色与点击两侧都只读这个 `Tag`，反转不影响读写判据；保留这层 `UniformGrid` 是为了让命中链与上一版逐字相同（`Border` → `UniformGrid` → `Grid` → `StackPanel(segmentHost)` → `TemplatedParent`），缩小回归面；框高 = N × 24（2\*4 为 96，第五轮起比原来高 48）；整框在列内 `HorizontalAlignment="Center"`
- **底色就是信号本身**（用户 2026-11-21 规格）：`H` = 不偏移 → 白底黑字；`T` = 偏移 → 红底白字。落一个信号时它的字母、字色、底色三者一起落，集中在 `ApplyOffCodeToBox()` 里按串重落，调用方无法只改文字漏掉颜色。
  > 我此前实现成「底色是段身份（上段恒白=前床、下段恒红=后床），只有文字变」，并写下「禁止实现成红底=有信号」——**这条作废错了**。段的身份由**上下位置**表达，与颜色无关；颜色只表达 H/T。且这个上下位置在 F=1 下（第五轮口径）代表的是**一框一横列、一行一个贾卡信号**（RDPJ6/2 = 一列 4 行 4 个信号，行数 = `jacSignalRow`），**不再「横跨两个横列与前/后针床」**——那是第四轮「上下两格」的解读，随串长减半一并作废；也与旧页 `jac_1`/`jac_1B` 那种「一列一图」的前床/后床无关（用户 2026-11-21 RDPJ6/2 实测）。
- 列宽 68；纵列数按机型 1（普通）/ 2（纵列单独设置）/ 3（三工位），卡片宽 68/136/204；色块条 60×16
- **显隐是两级、沿用旧页 `Jk*` 口径**（`BorderItem` 18 个属性现成，未加字段）：奇数列 `Jk1/Jk2/Jk3`、偶数列 `Jk12/Jk22/Jk32`、第三列 `Jk13/Jk23/Jk33`，由 `InitItems()` 按 `jacBarNum >= 1/2/3` × 纵列模式赋值；带 `B` 的那组（后针床独立图）本页不用
- 尺寸与梳位两轮返工：首版照旧页列宽出 120×240 → 用户「框太大」→ 60×80 → 用户「白红两块改成与 H/T 字母差不多」→ 24×24 每段 → 用户「没区分贾卡1和贾卡2」→ **每列补成按梳纵向排列**（我此前把「普通机型只有一个纵列」误当成「每列只 1 个框」，纵列数与梳数是两个正交维度）
- **命中单位 = 一个信号行（整行可点）**：信号格用 `Border` 兜住 `Background` 才有整块命中区（`TextBlock` 只有字那一小块能点），点一个信号 = 只换 `OffCode[signalIndex]` **这一个字符**（1 字母 = 1 字符 = 1 信号，串长 = `jacSignalRow`）、同一横列其它信号与其它横列都不动，并写回 `OffCode`（双工位该字符 H⇄T；三工位该字符 `H→T1→T2→H` 三值轮流、写回数字 `'0'/'1'/'2'`；信号下标同时存在行 `Grid.Tag` 与信号格 `Border.Tag` 里，**信号下标 = 字符下标（1:1），行序自下往上 ⇒ 最下一行是 `char[0]`**；见 §8.4）。字号也按这个量纲定：一列排布每行独占框宽 32 ⇒ `LetterFontSize(1, …)` 恒取单字母档（双工位 16 / 三工位 14）。**2026-11-23 第五轮更正**：第四轮那版「只换它自己那 `CharsPerSignal` 个字符、全局信号下标 = `格号 × SignalPerCell + 格内序号`、首字符下标 = `信号下标 × CharsPerSignal`」随三个分组量一并作废；再早的「点一整个横列格 = 该格 `LetterPerCell` 个字母齐翻」「点段 ↔ 只改第 i 个字符」同样作废
- **贾卡梳名独立表头**（2026-11-23，用户问题 1）：`ScrollViewer` 内容改成「`Canvas jacNameHeader`(60 宽) + `ItemsControl jacBP`」两个横向兄弟；梳名由 `UpdateJacNameHeader()` 实测第一张卡片的 `boxOdd1/2/3` 位置后用 `Canvas.SetLeft/SetTop` 落 `TextBlock`，随 `InitItems()`（`DispatcherPriority.Loaded`）与 `ContentRendered` 各刷一次。取第一张卡片里的框走 `ItemContainerGenerator.ContainerFromIndex(0)` + 视觉树遍历（模板内控件不进 window NameScope，`FindName` 取不到）

已落地（P4-a + 实测反馈一轮，`windows/BasicPatternSignalWin.xaml` + `.xaml.cs`）：

- 框做成 `Window.Resources` 里的 `SignalBox` Style（三列共用一个 `ControlTemplate`，避免重复 XAML；首版那对顶/底外扩横线 `Path` 已删）；
- 数据源复用现成的 `BasicPatternData.BorderItem`，未新建类；列显隐绑 `Jk1`/`Jk12`/`Jk13`（旧页同一批字段）；
- `this.Owner = mainWin` 必须有（XAML 是 `CenterOwner`），口径同旧页构造函数 L244；
- 旧页 Row5 对拉 CheckBox 上那 6 个 `IsChecked="{Binding RBR_*_check}"` 依赖 `DataContext = this` + `INotifyPropertyChanged`，新页没有那层，**已删掉这 6 个死绑定**，改为 `InitCrosspullFromList()` 直接写控件（值仍取 `mainWin.crosspull_list`，越界当 `(false,false)`，同旧页 `GetCrosspullAt`）；关窗 `Window_Close` 照旧页回写 `crosspull_list`；
- **JBx.n 基础链块行与对拉行已点亮**：`GetJB_ELText()` 逐条照搬旧页判据（`combPaths` 里以 JB 开头的名字 → 按第二段首字符 1/2/3 分槽、横线惯例名先还原成点再解析；值取 `jacBasicPatternInfo.JB11…JB33`），`ControlJB1/2/3Visable` 同旧页但**去掉左栏 `orgInfo1~3` 那几行**（本页无左栏）。两处有意不搬：旧页末尾的「第三工位兜底点亮 `ApplyThirdStationLabel`」——本页 JBx.3 写回未接通，兜底点亮只会给出一个填了也不生效的格子，留 P4-b；
- **颜色→贾卡归属检索已接**（用户 2026-11-21 指出「贾卡1 中没有绿色、贾卡2 中没有黄色，你是不是没按旧的检索方法检索颜色块」——确实没接）：`GetJacIndexSetByColor(color)` 照搬旧页 `GetJacIndexArrayByColor`（L680-691），直接取 `DicColors[color]` 这个 `HashSet<int>`（value 就是该色出现的贾卡索引集合）；提点工艺下集合里是「梳号×2＋针床」，同旧页 InitGui L761-767 先 `/2` 归一到梳号。不属于该梳的位置用 **`Hidden` 占位**而非 `Collapsed`——旧页那里是一张 `ImageSrc` 为 null 的空白图（`Jk*` 无条件按 jacBarNum 置 Visible），`Collapsed` 会让下面的框上移、破坏「一行 = 一把贾卡」的上下对齐。
- **三个勾选项已照旧页接上**（用户要求「功能与旧页面相同」）：
  - `Independent_Click` 照旧页 L4642-4699：回写 `oddEvenIndependentFlag` + `CurrentCheckBox2Mode`；**取消勾选时先扫 6 个对拉框**，有勾着的弹 `CrossPullPrompt` 确认，同意则弹起对拉、拒绝则退回勾选态并保留独立标志；末尾保留旧页的 `jacBasicPatternInfo == null` 早退。`CheckBox2Mode` 是 `BasicPatternWinNew` 的嵌套枚举，本页须写全限定名 `BasicPatternWinNew.CheckBox2Mode.*`（裸用报 CS0103）。
  - `RT_color_Click` 照旧页 L4701-4715：回写 `RTbyColorFlag` 后重建；配套把旧页 InitGui L793-817 的**每色 RT 下拉显隐**也搬进 `InitItems`（勾上才出下拉、标号 1/2/3 左移让位），三工位段旧页用 `#if ENABLE_SGW` 包、本页统一用 `IsThreeWorkstation`。
  - `HT_inverse_Click` 照旧页 L4147-4155：回写 `HTinverseFlag` 后重建。
  - 旧页 `InitGui` L789-790 的 `OddNeedleVisibility/EvenNeedleVisibility` 在非独立态是 **`Hidden`**（占位），本页原先没设、落到 `BorderItem` 默认的 `Collapsed`，已按旧页补成 `Hidden`。
- **RT 行（Row4 `rtGrp1~3`）已点亮**：搬旧页 `LoadJacRtFromMachine()`（L945-979）+ 其三个依赖 `CollectJacPrefixes`（L893-912）/`GetJacBedRt`（L916-933）/`RtToSelIdx`（L936-942），调用时机同旧页（`ItemsSource` 绑定之后，旧页 InitGui L888）。判据原样：前床下拉取 `JBn.1` 的 `GuideBar.RT`，提点工艺才显示后床 `JBn.2`（无 .2 回退 .1），勾「按颜色设置RT」则整组置灰 0.4 透明度。

  > 我上一版判定「`rtGrp` 没有任何赋值点、故保持 Collapsed」是**错的**：旧页这组控件全部走 `FindName("rtGrp1") as StackPanel` 装进数组再赋值，按控件名 grep `rtGrp1.Visibility` 必然零命中。教训——查显隐控制点时，`FindName`/字符串取名这条路径必须一并搜。
- **RT 写回未接**：旧页 `SaveJacRtToMachine()`（L982+）挂在提交流程里（L3769、L3929，紧随 `jacBasicPatternInfo.JBxx` 落值 + `RefreshEachJacRTList` + `SyncJacSimParamRT` + `RebuildLappingFromChainBlock`），属 P4-b 的写回批次；本轮下拉能选、关窗不生效。
- 滚轮行为照搬旧页（Ctrl=纵向、普通=横向，系数 0.3 且钳制），首版我自己写成了「仅 Ctrl 横向」，与旧页不同，已纠正；
- `CreateCommand()` 注册 ESC 关窗，同旧页；
- 入口分派两处（`MainWindow.xaml.cs` L15204 导入 BMP、L18285 基本组织按钮）：`designRowCourse == 1` → 信号页，否则旧页，**旧页零改动**；
- 资源键全部沿用旧页现有项（`BasicFabricButton`/`Independent`/`HT_inverse`/`CrossPull`…），未新增中英 xaml 键。

### 8.4 数据链路与写回（OffCode 已接，口径 2026-11-23 第五轮＝乙案定档）

**数据源＝用户 2026-11-23 第五轮口径**：「一格颜色代表一个横列的信号……原来一格对应 8 个信号，现在需要上下 2 格凑成 8 格信号」＋「jacOutRow 也需要跟着 DesignRowCourse 修改」⇒ **F=1 时横列数（= OffCode 串长）减半**，回到 11-21 那版「串长减半」并把 `jacOutRow` 一起折算；同日第四轮那版「串长不变、一字母绑 2 字符」被用户实测「库里 8 个信号、页面只显示 4 个，这样怎么能取正确」推翻，作废。

| 机型 | 针床 | 基准 `jacOutRow`（档位判据，不随 F 变） | **`jacSignalRow` = F=1 串长 = 字母数 = 行数** | F=1 缺省串 | F=2 串长（逐位不变） |
|---|---|---|---|---|---|
| 1\*2 | 单 | 2 | **1** | `H` | 2 |
| 1\*4 | 单 | 4 | **2** | `HH` | 4 |
| 2\*2 | 双 | 4 | **2** | `HH` | 4 |
| 2\*4 | 双 | 8 | **4** | `HHHH` | 8 |

- 恒等式：**串长 = 字母数 = 框内行数 = `jacSignalRow`**，`jacSignalRow = designRowCourse == 1 ? jacOutRow / 2 : jacOutRow`；**1 个字母 = 1 个字符 = 1 个贾卡信号 = 链块第 `k/2` 个 pair 的第 `k%2` 个数字**（`DowithCombString` 按 `i += 2` 把 `char[2k]`/`char[2k+1]` 喂给第 `k` 个 pair 的两个数字，见 `BasicPatternWinNew` L1959-1979）。
- 「格数 / 每格信号数 / 每信号字符数」这套分组量（第四轮的 `CellCount`×`SignalPerCell`×`CharsPerSignal`）**整体删除**：F=1 一框只表示一个横列，不再拆上下两格，也不再有「一字母吃几个字符」。
- **两个量各管各的**（这是乙案与「直接把 `jacOutRow` 减半」的分界）：`jacOutRow` 继续充当**机型档位判据**（`GetDefaultOffCodeAndLayout` 里 `jacOutRow == 2/4` 认 1\*2/1\*4/2\*2/2\*4、`DowithCombString` 的 1\*2→1\*4 与 2\*2→2\*4 翻倍分支、`NewCreateWindow`/`OpenFile`/`SetJacOutRow` 的机型赋值），减半会让这些硬比较**静默走错分支**（2\*4 F=1 得 4 会命中「2\*2」那条翻倍）；`jacSignalRow` 只管**横列数量**（OffCode 串长、页面行数、导出按横列循环/分配字节）。
- 自洽校验（本轮唯一能算的硬依据）：导出 `rowHeight = totalBmpHeight × jacSignalRow`，而 `totalBmpHeight = 花高 / F` ⇒ F=1「花高 × `jacOutRow`/2」与 F=2「(花高/2) × `jacOutRow`」**恒等**，工艺文件的总横列规模不变，只是每意匠行的横列数减半、意匠行数翻倍——与「一格颜色 = 一个横列」对齐，也不违背用户 11-23「导出最终工艺数据和原来的一样」那句（那说的是规模，不是串长）。

| 环节 | 落法 |
|---|---|
| 串总长 | `SignalCount = mainWin.jacSignalRow` ⇒ 1 / 2 / 2 / 4。基准 `jacOutRow`（2/4/8）是**机型量**、不随 F 变 |
| 缺省串（该色该梳没有记录时） | `GetDefaultOffCodeAndLayout`（`MainWindow` L12094）**只在 `OffCode == null` 时兜底**（调用点 L12053-12055），不是建工程批量生成器。F=1 分支给「整串不偏移」＝ `'H' × jacSignalRow`（`H`/`HH`/`HH`/`HHHH`）、三工位 `_T` 机型 `'0' × jacSignalRow`；档位仍按 `jacOutRow == 2/4` 判（**不改成减半量**，理由见上）。机型模板串（`HT`/`HHTT`/`HTHT`/`HHTTHHTT`）属「应用模板」流程，不在这个兜底里 |
| 框内行数 | `SignalCount`（1/2/2/4），**一列 N 行**、每行一个信号格独占框宽 32（2026-11-23 由 64 减半，列宽 68 未动）、行高 24 ⇒ 框高 = N × 24（2\*4 为 4 行 96）。**行序从下往上**：最下一行 = 第 0 个信号。~~格数恒 2~~（第四轮）作废 |
| 一格取哪些字符 | 行 `Grid.Tag` 里的信号下标 = 字符下标，**1:1**，不再出现「显示取组内首字符、丢后半」的错位（`ApplyOffCodeToBox` 里 `charIndex = signalIndex`）；生成行时下标取 `rows - 1 - cell` ⇒ 视觉从上到下对应 `char[N-1] … char[0]` |
| 信号的语义（RDPJ6/2 = 2\*4） | 自下往上数第 k 个字母 = `char[k]` = 链块第 `k/2` 个 pair 的第 `k%2` 个数字 ⇒ k=0/1 落在 pair0 的两个数字、k=2/3 落在 pair1；4 字符只偏移链块**前 2 个 pair** |
| 判 H/T | **双工位**：该字符是 `H` 判 H；其它任何字符判 T。串为空、或长度不足该下标 → 按 H 兜底，不猜内容。**三工位 `_T` 走另一条路**（`ReadStations`）：把串按「每字符一个工位号」拆成 0/1/2，`0`=H、`1`=T1、`2`=T2；数字串与旧页面板的 `"T1"/"T2"` 标签串两种写法都认，未知字符（`-`）与超出串长的部分按 0=H。用 `GetCharIsH` 判数字串会把 `'0'` 误判成偏移，故 `_T` 一律不走它 |
| 取记录 | `mainWin.GetOrgCodeFromColor(colorIndex, jacIndex, oddNeedle, out OrgCodeConfigData)`（L12035，返回 `FindIndex` 结果）。`oddNeedle` 按**框所在纵列**取：奇数列 1（旧页 L1038）、偶数列 0（L1074）、第三列 3（L1488）、**非独立态一律 2「全针」**（L1113/L1230/L1345/L1523 的 else 分支）。我原先按奇偶硬分成 1/0，与旧页在非独立态的取法不符，已改 |
| 找不到记录 | 返回 `-1` 时 `GetOrgCodeFromColor` 给的是**游离新对象**（`_configList.Add`，不在 `jacBasicPatternInfo.OrgCode` 里），直接改它的 `OffCode` 写不进数据。照旧页 L1039-1044：先 `OrgCode.Add(cfg)` 再改（落进 `ResolveOrgCode()`） |
| 点击写回 | **命中单位 = 一个信号格**（用户 2026-11-23：「点一格字母 只换 它自己那格字符」）——只改 `OffCode[signalIndex]` **这一个字符**，其它字符原样不动（`CycleSignalCell(colorIndex, jacIndex, columnIndex, signalIndex)`）。<br>**双工位＝该字符 `H ⇄ 非 H`**（`EnsureOffCodeLength` 兜住短串按 `H` 补齐到 `jacSignalRow`，长出来的尾部不截断）。<br>**三工位＝该字符三值轮流** `H→T1→T2→H`（判据同旧页 `OffCode_MouseLeftButtonDown`，`BasicPatternWinNew` L1999-2013）：`stations[signalIndex] = (s + 1) % 3`。**写回数字 `'0'/'1'/'2'`**，不写 `"T1"/"T2"` 标签串——标签串一个信号占两字符以上，会破掉「1 字母 = 1 字符」，且 `_T` 的 2D 侧逐字符读数字（`MainWindow` L10344），`'T'` 会落到 `:2` 分支被读成工位 2 |
| 框的身份 | `Tag` = 「梳号\|纵列号」两段**字面量**（色号由 code-behind 从 `box.DataContext` 的 `BorderItem.ColorIndex` 取——实测标记扩展解析会把 `\|` 之后的内容吞掉，2026-11-22 踩过）。模板内控件不进 window NameScope、`FindName` 取不到实例，故把 `Loaded` 挂在**框** `ContentControl` 上（`SignalBox_Loaded`）统一生成行并回读；模板内的 `segmentHost` 用 `box.Template.FindName("segmentHost", box)` 取，反向认身份用「信号格 `Border` → `Parent as UniformGrid` → `Parent as Grid`（行，`Tag` 存信号下标）→ `Parent as StackPanel` → `TemplatedParent as ContentControl`」；每行仍保留一层 `UniformGrid(Columns=1)`，为的是让点击命中链与旧版逐字相同、缩小回归面 |
| 存储结构 | **不动表结构**。用户提过「给表加 `DesignRowCourse` 字段」，实测不需要：F 已经随 `.zkp` 持久化（写 `FileRWProcess` L125 `DesignRowCourse = mainWin.designRowCourse`，读 `ReadDesignRowCourse` L321-324，老文件缺键按 2），而 `OrgCodeConfigData` 的 `OffCode` 列只要按当次会话的 `jacSignalRow` 存对应长度即可；且该实体定义在受保护的 `ExtraFunc.dll` 内，本工作区改不了。合 D1 零格式变更 |
| `HTinverseFlag` | 只落全局标志，不改 `OffCode`。旧页的反向是拿 `SwapHTLinq` 改喂给垫纱图的串、库里的串不动；本页不画垫纱图，口径保持一致 |

**导出侧本轮接入的四处**（都是「横列数量」类消费点，F=2 时 `jacSignalRow == jacOutRow` ⇒ 逐位不变）：

| 点位 | 改法 | F=2 等价性 |
|---|---|---|
| `WriteBINFile`（`FileRWProcess` L1104-1140） | 新增 `jacExportRow = mainWin.jacSignalRow`，`rowHeight = totalBmpHeight × jacExportRow`，并把它当「横列数」实参传给 `MakeBinFromimgIndexData`；`_T` 分支按 D9 甲继续传基准 `jacOutRow`（三工位语义本轮一行未动） | 实参数值不变 ⇒ 两个导出函数内部（`totalBmpHeight = rowHeight / jacOutRow`、`new byte[jacOutRow]`、`GetBytesListFromStrOffCode(offCode, jacOutRow)`、RT 的 `for/switch (jacOutRow)`）逐位与改前一致 |
| 提点工艺前后床分组（`MakeSGWBinFromimgIndexData` 与 `MakeBinFromimgIndexData` 各一份） | 交织**粒度**改看基准档位 `mainWin.jacOutRow`（2\*2＝逐字符交替、2\*4＝逐 pair 交替），交织**长度**看形参（已是 `jacSignalRow`）；补 F=1 两档：2\*2 取 2 位、2\*4 取 4 位 | F=2 时形参恒等于基准，四条判据与改前的「`==4` / `==8`」两条逐字等价；顺带修掉 2\*2 F=1（形参 2）原先两条判据都落空、沿用上一列 `offCode` 的静默错 |
| 双贾卡后针床对调判据 `OffCode.Length == 8`（两函数各 2 处） | 提取局部 `doubleJacFullLen = mainWin.jacOutRow == 8 ? mainWin.jacSignalRow : 8` 比较 | 非 2\*4 档恒为 8、2\*4 F=2 恒为 8 ⇒ 与 `== 8` 逐字等价；否则 2\*4 F=1 的 4 字符串永远不触发对调。**2026-11-24 实测推翻本行的取舍前提**：判据折算成 4 后确实放行了短串，但被调方 `RWFile.ReorderString` 只认 8 字符（离线反射实测：4 字符/2 字符均抛 `IndexOutOfRangeException`，8 字符返回 8 字符），于是「永远不触发（静默不对调）」变成「一触发就崩」——见 §9.2.5 |
| 新页 `SignalCount` / 缺省串长 | 一律取 `jacSignalRow` | 本页只在 F=1 打开，F=2 走旧页，不存在等价性问题 |

**旧页 `BasicPatternWinNew` 一行未改**：F=2 仍走旧页，其 8 个 `offCode` Label 与 `charArray[0..7]` 的 1:1 关系（L2600-2608）不受本轮影响。

**仍未闭环（诚实标注，缺的是数据不是我偷懒）**：

- **F=1 全链路无一次真机实测**。上表「导出侧四处」中前两条的 F=1 结果（每意匠行 4 横列、提点 4 位逐 pair 交替）是按「与 F=2 同构外推」写的，没有对照文件可验；判 H/T、点击写回、`rowHeight` 恒等式只有算术证据。
- **RT 规则随减半的横列数换档**：2\*4 在 F=1 时 `switch (jacOutRow)` 会从 `case 8`（同时右移四行）落到 `case 4`（右移两行）。这与「横列数真的少一半」自洽，但**没有工艺侧确认**。
- ~~**链块 pair 数与减半串长的匹配**：F=1 的 4 字符只偏移链块前 2 个 pair……**未定档**~~ —— **第七轮（用户 11-23）已定档**：1 字符 = 1 横列 = 链块 2 个 pair（前床+后床），每格推进链块 `串长/2` 个 pair；F=1 的 2\*4 每格吃 2 个 pair、两格走完一次链块。JBx.n 的文本本身仍不缩，只是按格循环。详见 §8.4 条目 11。
- **2D / 仿真侧的 `realJacOutRow`**（`MainWindow` L10582-10584、L10758-10764、L10866-10869，及其 `switch (realJacOutRow) case 2/4/8`）**本轮未动**：它由基准 `jacOutRow × 2`（仅 1\*2/2\*2）推「实际输出横列数」，与 F 怎么叠没有实测依据。~~`GetconnectLst` 的 `_T` 逐字符翻倍（L10335）同理~~ —— 效应侧那处的翻倍判据第七轮已改挂 `jacSignalRow`（F=2 恒等、F=1 仍翻倍），但 `DrawColumnConect` L10933 与 `GetOffset` L10983-10992（2D 仿真 / RT / 导出取数用的颜色版链路）照旧写死 `2z / 2z+1` 与 `str[0..7]`，**F=1 下同样会越界**，本轮按「只动用户点的垫纱效应」未改。这几处若也要按 F 折算，需要你先用 F=1 真机文件与机器侧对一次。
- **外购工艺导入**（`.szc`/`.sjk`/KMO 的 `totalBmpHeight = rowHeight / jacOutRow`，`FileRWProcess` L1894/L2141、`MainWindow` L13294，以及 `GetStrOffCodeFromIntOffsetInBin` 回读出的串长）：导入的 `rowHeight` 是别人写的，F 该取会话值还是从文件反推，**未定档**，按 D7 本轮范围外。
- `_T` 存量**标签串**与减半串长的下标错位（`ReadStations` 一字母吃两字符）仍在，新写回数据都是数字工位号，不会再长成标签串。
- ~~导出侧要按 `designRowCourse` 另开分支~~ —— 第四轮曾按「串长不变」认定导出侧一行未动；**第五轮（乙案）已推翻**：串长减半后导出必须按 `jacSignalRow` 折算，接入点见上表「导出侧本轮接入的四处」。用户 11-23「导出最终工艺数据和原来的一样」这句在第五轮读作**总横列规模相同**（`rowHeight` 恒等式已证），不是串长相同。

**仍真实存在的缺口**：

- ~~三工位 `_T` 的页面显示与写回口径未定档~~ → **已于 2026-11-23 接通**（见本节末「第三轮落地」）。`GetDefaultOffCodeAndLayout` 的 F=1 分支给 `_T` 的缺省串 = `jacOutRow` 个 `'0'`，与信号页新的工位号读法同一种格式，不再是「页面把 `'0'` 读成 T、点一下写成 H/T」。
  **仍未实测**：`_T` + F=1 全链路（点格三态轮转、存盘重开、2D/3D 仿真按工位号取数）一例都没跑过；`_T` 的 `1*2`/`2*2` 在 2D 侧还会做一次逐字符 doubling（`MainWindow` L10335-10342：`1*2` 且串长 2、`2*2` 且串长 4 时每位翻倍），F=1 给的串长恰好落进这条分支，行为是否与 F=2 等价需现场核对。
- dll 侧 `RWFile.GetStrOffCodeFromIntOffset(jacOffset, jacOutRow)`（`MainWindow` L14166 / L14261）在 F=1 下该传什么长度——**第五轮按串长减半推定应传 `jacSignalRow`**，本轮未动（这两处产出的是喂给垫纱/仿真的串，不是 OffCode 落库），仍需实测确认。
- 提点工艺（`PTNMODEL_2COLOR_CUSTOM`）下后床信号的记录归属：导出侧的前后床交织已按「粒度看档位、长度看 F」补齐（见上表），但**页面上**一把梳只有一个框（一列 N 行），`GetJacIndexSetByColor` 把「梳号×2＋针床」`/2` 归并成梳号，后床那一半在 UI 上要不要单独露一格仍未定档。

**2026-11-23 落地三项（与上表口径无关，均为纯接旧页判据）**：

1. **对拉链块号联动**：`JBn1_Opposite_Checked` / `JBn1ChangeBasicPattern` 原为空桩，现按旧页 `JB11/JB21/JB31_Opposite`（L4019-4113，三份只差控件名）合并成一个带参的 `ApplyCrosspullChainBlockText(front, back, source, target)`：2 pair 且勾前床 → `parts[1]/parts[0]//`；≥4 pair 按勾选三种重排（仅前 `2/1/0/3`、仅后 `0/3/2/1`、都勾 `2/3/0/1`），末尾统一补 `//`；都不勾不动。与旧页唯一差别是 pair 不足 4 时不越界（旧页直接取 `parts[2]/parts[3]` 会抛）。用户期望串 `1-2/1-1/1-0/1-1//` 与「仅前」分支逐字符吻合。**同一处理器里旧页还做的 `SetOddEvenCoupledLink`（改 `oddEvenIndependentFlag` 与 `patternModel`）、`btnApply_Click` + `InitGui`、`RTbyColorFlag` 下重置 click 标志 —— 有意未搬**，前两条会在工作表未接的阶段动到导出用的全局标志。
2. **每行左侧标真实梳名**：`BorderItem` 加 `JacName1/2/3`，`InitItems` 用 `CollectJacPrefixes()` 按 `machine.GuideBars` 里 JB 梳出现顺序赋值，XAML 9 个框各套一层 `Grid` + 左侧 `Label`（`Visibility` 绑该行同一个 `Jk*`，故空行不孤零零留字）。同序判据（不是猜的）：`DicColors` 的 value = `ExtractColorDistributionFrombasicImages` 里 `jacBar.Add(i)` 的 `basicImages` 第一维；旧页 `LoadJacRtFromMachine`（L945-979）用 `rtGrp1~3` 的下标 `i` 直接索引 `prefixes[i]` ⇒ 贾卡组序号 = `CollectJacPrefixes` 下标。**刻意不用 `combPaths` 下标**：`GetBasicCombPath`（L9114）跳过链块为空的梳（旧页 L440-443 注释）会跳号。
3. **「确定」写回链块号**：`btnOk_Click` 原先只 `Close()`，JBx.n 里改的链块号出窗即丢。现补 `CommitChainBlockText()`，七行赋值逐字符照旧页 L3753-3768（含 `#if ENABLE_SGW` 的 `_T` 机型 `.3` 三项），并照搬旧页「三把 `.3` 全空」拦截（L3746-3752）。旧页紧随其后的 `SaveJacRtToMachine` / `RefreshEachJacRTList` / `SyncJacSimParamRT` / `RebuildLappingFromChainBlock` / `UpdateDraw2D` / `CreateConnectJacCombNew` 一条未接（F=1 下这些重建链的口径未定）⇒ 确定后链块号已进模型、随工程存盘，但垫纱数码表与 2D 仿真不会立刻按新链块重绘。`Updata_oddEvenIndependent` 校验同样未搬（理由同第 1 项）。ESC / 标题栏关闭仍旧页口径不写回。
- 仿真/垫纱侧重建（旧页 `RefreshEachJacRTList` / `SyncJacSimParamRT` / `RebuildLappingFromChainBlock`）不在点击时机触发；RT 写回链、模板应用与 `btnApply` 仍未接（JB 文本框写回已于 2026-11-23 接入「确定」，见上第 3 项）。

**2026-11-23 第二轮落地三项（按用户当日的机型对照表 + 三条实测问题）**：

4. **格模型改成恒 2 格**：`SegmentCount` 删除，换 `CellCount = 2`（常量）+ `LetterPerCell = jacOutRow / 2`；`SignalBox_Loaded` 生成「上下两格、每格一条 `UniformGrid` 字母带」，字母带按框宽 64 均分（1\*2 一格 1 个字母占满 64，2\*4 一格 4 个字母各 16），字号随字母数收缩（1→16、2→13、4→10），字母小格间补 1px 竖线；`GetSignalIsH(offCode, i)` 换成 `GetCharIsH(offCode, 格号 × LetterPerCell + 格内序号)`，`WriteSegmentSignal` 换成 `FlipCellSignal`（整组逐位翻转；该方法已于同日第三轮改名 `CycleCellSignal` 并补三工位分支），点击后统一走 `ApplyOffCodeToBox` **以库里的新串重落视图**，不让视图与数据各翻各的。`SignalBox` 样式 `Width` 24 → 64。
   > **2026-11-23 第四轮更正**：本条的 `LetterPerCell`（把「每格字符数」当成「每格字母数」）与「一整个横列格 = 命中单位」已被同日第四轮取代（见第 8 条）；`CellCount = 2`、框宽 64、「以库里的新串重落视图」三条不变。
5. **梳名移到左侧独立表头**（用户问题 1）：XAML 里 9 个框的 `Grid` 包装与 `Label` 全撤、恢复裸 `ContentControl`（行间 6px 间距移回框的 `Margin`）；`ScrollViewer` 内横向 `StackPanel` 最前面加 `Canvas x:Name="jacNameHeader" Width="60"`（原红框空白带，宽 60 + 右 6 边距）。梳名不再进 `BorderItem`（`JacName1/2/3` 三个属性已删，旧页从未读过，删除零影响），改由窗体字段 `_jacNames` 持有，`UpdateJacNameHeader()` 取**第一张卡片**的 `boxOdd1/2/3` 用 `TransformToVisual(jacNameHeader)` 实测 Y 与 `ActualHeight` 后居中落字。**为什么不硬算 Y**：卡片里框的 Y = 色块条 16 + RT 行 + 6 边距叠出来的，勾「按颜色设置RT」会给 RT 行加下拉，任何常量都会在某个勾选态下错位。**已知代价**：表头在横向滚动区内部，色卡很多、横向滚动时它会跟着移动。调用时机两处：`InitItems()` 末尾挂 `DispatcherPriority.Loaded`（同步取容器会拿到 null），以及 `ContentRendered`（`ItemsControl` 可能还没走完 arrange）—— 两者都先清空再画，幂等。
6. **`designRowCourse` 落盘 + 开档复位**（用户问题 2、3，同一个根）：详见 §9。

**2026-11-23 第三轮落地（三工位 `_T` 的三态轮转，按用户规格「点击 H 切换为 T1、T2、H，三个值轮流切换」）**：

7. **信号页支持 `_T` 的 H/T1/T2 三态**，下列每条都取自旧页现成判据、不新造：
   - **读**：新增 `ReadStations(offCode, letterCount)` 把串拆成「每字母一个工位号」0/1/2。两种存量写法都认 —— 数字串（`GetDefaultOffCodeAndLayout` 给 `_T` 的缺省串就是 `"00"/"0000"/"00000000"`；2D 侧 `MainWindow` L10344 逐字符读数字）与旧页面板的标签串 `"H"/"T"/"T1"/"T2"`（拼串见 `BasicPatternWinNew` L2039-2046，导出前 `Replace` 成数字见同文件 L1928-1937、`MainWindow` L12011-12014、`FileRWProcess` L1220-1224，`"T"` 与 `"T1"` 同义即出自那张替换表）。串短/未知字符一律按 0=H。
   - **写**：`FlipCellSignal` 改名 `CycleCellSignal`，双工位分支（H⇄T 整组翻转）**一行未动**；`_T` 分支该格每个字母 `(s + 1) % 3` 轮流前进，**写回数字 `'0'/'1'/'2'`**（不写标签串，理由见上表「点击写回」）。
     > 第四轮：该方法再改名 `CycleSignalCell(..., signalIndex)`，命中单位由「一整个横列格」收到「一个信号」，数字写回与三值轮流判据不变。
   - **显示**：`StationLabel` 0/1/2 → `H`/`T1`/`T2`；底色 H = 本页定档的白底黑字，T1 = `Brushes.Aqua`、T2 = `Brushes.Aquamarine`（旧页 L2001-2007 原色，浅底配黑字——旧页也只改 `Background`、没动前景）。`ApplyOffCodeToBox` 里三工位先把整串拆一次工位号，再按同一套「格号 × LetterPerCell + 格内序号」下标落（第四轮改为「(格号 × SignalPerCell + 格内序号) × CharsPerSignal」），双工位仍走 `GetCharIsH`。
   - **字号**：`LetterFontSize(letters, threeStation)`，`_T` 且每格 4 字母（2\*4）时降到 9，因为那一档要写两个字符、16 宽小格放不下；1、2 字母档沿用双工位。
     > 第四轮：入参改为**每格信号数**（1 或 2），档位 16/13（双工位）与 14/11（三工位）——每格最多 2 个信号、各 32 宽，不再有 4 字母 16 宽那一档。
   - **判据来源**：`IsThreeWorkstation`（本页早已有之，`#if ENABLE_SGW` 里判 `MachineName.EndsWith("_T")`，非 SGW 编译常量下恒 false）——本轮没加新判据，Release|x64（未定义 `ENABLE_SGW`）下三态分支自然退化成双工位口径。
   - **已知取舍**：点击是**整组**动作 ⇒ 从全 `0`（缺省串）出发只能点出「整格同值」的串（`1111`、`2222`），设不出 `0011` 这种格内混合（旧页左面板是 8 个 Label 各点各的，能设）。已有的混合串不会被抹平——换档是**逐字母** `(s+1)%3`，形态保留。双工位整组翻转同理（模板给的 `HHTT` 翻成 `TTHH`）。要按字母单独点得先改命中层。
     > 第四轮已把命中层改到「一个信号」，本条前半段随之更新：现在能逐信号设出「同横列两个信号不同值」（2\*2 的 `HT`、2\*4 的 `HTHT`），但**一个信号内部**那 1~2 个字符仍是齐刷写同一个值；存量组内不一致的混合串，点该信号一下会被整组归一（显示取首字符，故页面所见与归一后同态）。
   - 编译：`/t:Rebuild /p:Configuration=Debug /p:Platform=x64` → 0 错误 / 42 警告（与基线同数），`ZKCAD.exe` 19:09:44 晚于源码 19:09:27。**页面渲染与点击轮转尚无一次真机实测。**

**2026-11-23 第四轮落地（显示量纲按贾卡信号重排 + 点击粒度收到一个信号，按用户实测两问）**：

8. **显示量纲按「贾卡信号」重排 + 点击粒度收到一个信号**（用户 2026-11-23 实测两问：「2\*4 机型，F=1，应该是 4 个信号」、「点一格字母 只换 它自己那格字符」）：
   - **根因**：第三轮把 `LetterPerCell = jacOutRow / 2`（每格**字符**数）当成每格**字母**数，2\*4 一框画出 8 个字母。正确量纲是**一个字母 = 链块的一个 pair**，pair 数由针床决定（单针床 2、双针床 4），取证 `MainWindow` L12945 注释 + L12950 `minLoopPairs = needleBedNum == 1 ? 2 : 4`，摊到上下 2 个横列 ⇒ 每格 1（单）/ 2（双）个信号。
   - **属性**：删 `LetterPerCell`，新增 `SignalPerCell`（`mainWin.needleBedNum == 1 ? 1 : 2`）、`SignalCount`（`CellCount × SignalPerCell`）、`CharsPerSignal`（`jacOutRow / SignalCount`）。恒等式换成 `SignalCount × CharsPerSignal = jacOutRow` ⇒ 串长不变，导出/仿真侧仍然零分流。
   - **生成**：`SignalBox_Loaded` 里 `UniformGrid Columns = SignalPerCell`，每个信号格自带 `Border`（`Background` 兜整块命中区、`Tag` = 全局信号下标）并自己挂 `MouseLeftButtonUp`；行 `Grid` 上原先那个整格处理器撤掉。双针床时一横列内补 1px 竖线分开前/后床两个信号。
   - **落色**：`ApplyOffCodeToBox` 字符下标 = `(格号 × SignalPerCell + 格内序号) × CharsPerSignal`，**显示取组内首字符**；双工位走 `GetCharIsH`、三工位走 `ReadStations` 后取同一位置。
   - **写回**：`CycleCellSignal` → `CycleSignalCell(colorIndex, jacIndex, columnIndex, signalIndex)`，`start = 信号下标 × CharsPerSignal`，该信号那几个字符整组写同一个值；命中链改为「`Border` → `UniformGrid` → `Grid` → `StackPanel` → `TemplatedParent`」。字号入参改为信号数（1→16/14、2→13/11）。
   - **四档自检**（新模型逐条复现用户 11-23 对照表的横列两态）：1\*2 `H↔T`、1\*4 `HH↔TT`、2\*2 `HT↔TH`（改点第 2 个信号）、2\*4 `HHTT↔TTHH`；每框显示字母数 1\*2→2、1\*4→2、2\*2→4、2\*4→4。
   - **同步改写**：`BasicPatternSignalWin.xaml` 头部结构注释与 `SignalBox` 样式注释、类级文档、`GetCharIsH`/`ReadStations` 注释口径全部按「信号」表述。`ReadStations` 实现一行未动（它本就是「每字符一个工位号」），只是调用方传的长度改为 `SignalCount × CharsPerSignal`。
   - **已知遗留（未修，诚实标注）**：`_T` 存量若是旧页面板拼出的**标签串**（`BasicPatternWinNew` L2039-2046 直接把 8 个 Label 内容相加，`"T1"/"T2"` 各占 2 字符），当 `CharsPerSignal == 2`（1\*4、2\*4）时，`ReadStations` 按「字母」推进、调用方按「字符下标」取，两者只在数字串（每字母 1 字符）下等价 ⇒ 标签串的后半信号会落到数组补 0 的位置、显示成 H。新页写回的是数字串，点一遍即归正；这条只在「同一记录先用旧页 F=2 设过 `_T` 标签串、再切 F=1 显示」时出现，**尚无实测**。
   - 编译：`/t:Rebuild /p:Configuration=Debug /p:Platform=x64` → 0 错误 / 42 警告（与基线同数），`ZKCAD.exe` 19:35:17。**新布局与点击轮转仍无一次真机实测**：RDPJ6/2（2\*4）应看到上下各 2 个字母、共 4 个。
     > **2026-11-23 第五轮更正（本条整体作废）**：第四轮把「2\*4 应该是 4 个信号」读成「整框 4 个字母」，于是让一字母绑一个 pair 的两个字符、并把串长钉死在 `jacOutRow`。用户随后指出「数据库里是 8 个信号，但我们只显示 4 个，这样怎么能取正确」——该实现确实有两处真错：**读**只取组内首字符（同 pair 第二个数字在页面上永远看不见）、**写**整组同写（点一格会越权改掉另一个数字）。量纲根因是「串长不减半」这条前提，不是分组方式。

**2026-11-23 第五轮落地（乙案：`jacSignalRow` 派生量 + 串长减半 + 导出横列数折算，按用户给出的核心模型）**：

9. **F=1 的信号长度整体减半，但基准 `jacOutRow` 不动**（用户原话「一格颜色代表一个横列的信号……原来一格对应 8 个信号，现在需要上下 2 格凑成 8 格信号」＋「jacOutRow 也需要跟着 DesignRowCourse 修改，当 DesignRowCourse=1 时 1\*2→1、1\*4→2、2\*2→2、2\*4→4」＋「只要一列就可以了」）：
   - **方案选择（用户裁决「先按照乙的方案修改」）**：甲＝直接把 `mainWin.jacOutRow` 减半；乙＝`jacOutRow` 保持机型基准（2/4/8）继续当档位判据，另立派生量 `jacSignalRow` 只承担「横列数量」。选乙的硬理由：`jacOutRow` 被 25+ 处当档位判据硬比较（`GetDefaultOffCodeAndLayout` 的 `== 2/4`、`DowithCombString` 的 `== 2/4` 翻倍分支、`SetJacOutRow`/`NewCreateWindow`/`OpenFile` 的机型赋值），减半后这些比较会**静默走错分支**（2\*4 F=1 得 4 会命中「2\*2」那条翻倍、把 4 字符又翻倍成 8），错得不报错。
   - **新派生量**：`MainWindow.jacSignalRow => designRowCourse == 1 && jacOutRow >= 2 ? jacOutRow / 2 : jacOutRow`（紧邻 `jacOutRow` 声明处 L310，注释含判据与恒等式）。**F=2 时恒等于基准 ⇒ 本轮所有引用点的 F=2 行为逐位不变**，这是全案唯一的安全边界。
   - **新页量纲**：`SignalCount = mainWin.jacSignalRow`，`CellCount` / `SignalPerCell` / `CharsPerSignal` 三个分组属性删除；`SignalBox_Loaded` 生成**一列 N 行**（`UniformGrid Columns=1`，行 `Tag` = 信号下标），`ApplyOffCodeToBox` 的 `charIndex = signalIndex`（1:1），`CycleSignalCell` 只改 `OffCode[signalIndex]` 一个字符；`LetterFontSize` 形参保留、调用处恒传 1（一列排布每行独占框宽 64）；缺省串长改为 `new string(idleCourse, jacSignalRow)`（档位判据仍用 `jacOutRow == 2/4`，不动）。
   - **导出**：`WriteBINFile` 里 `jacExportRow = mainWin.jacSignalRow`（`_T` 分支保持基准），`rowHeight = totalBmpHeight × jacExportRow` 并作为「横列数」实参传给 `MakeBinFromimgIndexData`；函数内部的 `GetBytesListFromStrOffCode`、`new byte[jacOutRow]`、RT 的 `for/switch (jacOutRow)` 自动同步。提点工艺前后床交织改为「粒度看基准档位、长度看形参」并补 F=1 两档；双贾卡 `OffCode.Length == 8` 提为 `doubleJacFullLen`。逐点位与 F=2 等价性论证见 §8.4 表「导出侧本轮接入的四处」。
   - **关键恒等式（本轮唯一的算术证据）**：`rowHeight = totalBmpHeight × jacSignalRow`，而 `totalBmpHeight = BmpRowsOf(newPtnHeight) = 花高 / F` ⇒ F=1「花高 × 基准/2」＝ F=2「(花高/2) × 基准」，**工艺文件总横列规模不变**。
   - **表结构不动**：用户提的「给表加 `DesignRowCourse`」经取证不需要——F 已随 `.zkp` 持久化（`FileRWProcess` L125 写、`ReadDesignRowCourse` L321-324 读），且 `OrgCodeConfigData` 在受保护的 `ExtraFunc.dll` 内、本工作区改不了。
   - **四档自检**（页面字母数 = 串长 = 行数）：1\*2→1、1\*4→2、2\*2→2、2\*4→4。RDPJ6/2（2\*4）F=1 应看到**一列 4 个字母**、库里的串应是 4 字符。
   - 编译：`/t:Rebuild /p:Configuration=Debug /p:Platform=x64` → **0 错误 / 42 警告**（与基线同数），最后一次全量 `Rebuild` 出 `ZKCAD.exe` 4930048 字节 / 20:31:35，晚于 `MainWindow` 20:16:30、`FileRWProcess` 20:22:08、`BasicPatternSignalWin.xaml.cs` 20:22:23、`BasicPatternSignalWin.xaml` 20:30:40（末两处是本节口径注释同步）。**渲染与导出的 F=1 结果仍无一次真机实测**（缺的是 F=1 实测对照文件，不是代码取证）。

**2026-11-23 第六轮落地（信号页观感与行序两处修正，按用户实测截图两问）**：

10. **框宽减半 + 行序改「从下往上」**（用户原话「H/T 的方框宽度调整一下，改为现有宽度一半。且 数据是从下往上排列，不是从上往下」）：
   - **框宽 64 → 32**：`SignalBox` 样式的 `Width`（XAML）与 code-behind 的 `BoxWidth` 两处同源同改，注释已标「改一处须改两处」。**列宽 68、卡片宽 68／136／204、行高 24、字号档（双工位 16 / 三工位 14）一律未动**——用户只提框宽；框在列内居中，两侧各留 18px 空白。
   - **行序反转**：`SignalBox_Loaded` 生成行时写进行 `Grid.Tag` 与信号格 `Border.Tag` 的信号下标由 `cell` 改为 `rows - 1 - cell` ⇒ **最下一行 = `char[0]`**，视觉自上而下是 `char[N-1] … char[0]`。落色（`ApplyOffCodeToBox` 读行 `Tag`）与点击（`SignalCell_MouseLeftButtonUp` 读格 `Tag` → `CycleSignalCell`）两侧都只用这个下标，**读写判据一行未动**，改的只是「下标落在哪一行」；分隔线条件 `cell < rows - 1` 仍按视觉行号判断，不受影响。
   - 方向判据的出处（不是猜的）：导出侧意匠行本来就自下而上扫描——`FileRWProcess` 的 `for (hei = totalBmpHeight - 1; hei >= 0; hei--)`（`MakeSGWBinFromimgIndexData` L1181、`MakeBinFromimgIndexData` 同构处）；旧页 `BasicPatternWinNew` 也是按同一方向把串喂给链块。此前「顶行 = `char[0]`」是我按数组顺序铺行的默认写法，无任何数据支持。
   - 截图对照（RDPJ6/2、F=1、12 号色那框改前自上而下 `T T H H`）：反转后同一份数据应显示为自上而下 `H H T T`。该串是 `TTHH`（`char[0]='T'`、`char[1]='T'`、`char[2]='H'`、`char[3]='H'`），顶部那行是 `char[3]`、最底行是 `char[0]`。
     > 本条初版把这几个下标写反了（写成 `char[0]='H'`、`char[1]='H'`…），实测截图回来后发现并更正；「显示应变成 H H T T」这个预测本身是对的、也已验中。
   - 编译：`/t:Rebuild Debug|x64` → **0 错误 / 42 警告**（与基线同数），`ZKCAD.exe` 4930048 字节 / 20:52:53。
   - **用户 2026-11-23 实测确认「显示正常了」**（第二张截图）：框已变窄；12 号色那框自上而下变成 `H H T T`（与上面预测逐字吻合，即库里串 `TTHH` 的 `char[0]` 现在落在最底行），其余各框全 `H`。⇒ 框宽与行序两处**已闭环**；F=1 的**导出产物**仍无一次真机对照。
   - 踩坑一条：XAML 注释里写 `hei--)` 会让 XML 注释含连续两个减号 ⇒ `error MC3000「XML 注释中不能包含"--"」`，整项目编译失败（`Rebuild` 已删旧产物、当场没有 exe）。注释里引用代码要避开 `--`，改成文字叙述后通过。

**2026-11-23 第七轮落地（垫纱效应绘制改「一格 1 个横列」，按用户定档的叠加口径）**：

11. **每格画线条数 = `designRowCourse`**（用户原话「垫纱效应 绘制 还是按照 一格2个横列在绘制，应该改为 一格1个横列绘制」，并定档：「当F=1时，位图从下往上走，第一格的数据 叠加到 `1-0/1-1/` 第一个横列；第二格的数据 叠加到 `1-2/1-1//` 第二个横列；以上 … 是实例，非写死」）：
   - **口径**：一个链块 pair 的起针/终针两个数字吃串里**相邻两个字符** ⇒ **2 个 pair = 1 个横列**。于是「每格 pair 数 = 串长 / 2」：F=2 串长 = 基准（2\*4 为 8）⇒ 每格 4 个 pair = 2 个横列；F=1 串长减半（4）⇒ 每格 2 个 pair = 1 个横列。链块按格连续推进（`z = k % 链块pair数`），走完链块循环一次；链块内容不写死。
   - **`GetconnectLst`（L10334 起，垫纱效应专用）**三处改动：①循环开头把 F=1 的串截到 `jacSignalRow`（旧文件带的基准长 8 字符串不截就还是每格 4 个 pair，画出来照旧 2 条线）；②`ExtendOffcode` 翻倍判据（**终态，用户 2026-11-23 追问「这行没判 F=1 是否有漏洞」后加固**）：先试改成 `Length == jacSignalRow`，随后按用户批准换成**不依赖 `jacOutRow`** 的写法——循环外 `int doubleBaseLen = jacFabricInfo == "2*2" ? 4 : 2;`（即原写死的那两个常量），判据 `Length == doubleBaseLen || Length == doubleBaseLen / 2`（后者 = F=1 减半后的串长）。取 `jacSignalRow` 的毛病是把正确性押在「`jacOutRow` 与 `jacFabricInfo` 同步」这条外部不变量上（`jacOutRow` 在 `NewCreateWindow`/`OpenFile`/`SetJacOutRow` 三处赋值），一旦漂移就**静默漏翻倍**（每格 pair 数算少、效应线少一半、不报错）；档位自己算长度则自证。**长度门必须留着**：RT 分支（L10097 起）会对同一批串二次调用本函数，第一次已翻倍的串（2\*2 → 8）既不等于 4 也不等于 2，天然不会被二次翻倍。此行**不需要** `designRowCourse` 门——档位门已在 `jacFabricInfo` 上，而翻倍在 F=1、F=2 下都要发生；与①的不对称是有意的（截断只在 F=1 才有意义）。F=2 正常串长下逐位等价（2\*2→4、1\*2→2 命中第一支，与改前常量相同）；③内层循环上界由 `currentBasicPath.Count` 改为 `pairsPerGrid = Max(1, 串长/2)`，字符下标由链块下标 `z*2 / z*2+1` 改为本格内位置 `c = (k % pairsPerGrid)*2` 与 `c+1`。**F=2 时 `pairsPerGrid == currentBasicPath.Count` ⇒ `c == z*2`，逐位与改前相同**；F=1 时旧写法会冲到 `offcode[4..7]` 而串只有 4 个字符（越界后被 `CreateConnectJacCombNew` L10225 的 catch 吞成一条 `Log.Error`，表现为效应图不更新）。
   - **`CreateOneJacCombRight`（L8712 起）**：纵向三处 `(xlist.Count + limitLeftTop.Y * 2 ± 0.5) / 2` 的 `2` 全改为 `designRowCourse`（F=2 ⇒ /2 不变；F=1 ⇒ /1，一格一条线）。同函数内 `0.1/2`、`0.2/2` 这类弧/衬纬的微观偏移**未动**（用户只提线条密度）；`CreateOneJacCombLeft`（L8878，唯一调用点 L10108 已被注释掉，是死代码）与地梳侧 `CreateOneJac`（L7881-7882 那句「一行画一个变成画两个」的 `/2`）都**未动**。
   - **为什么除数用 F 而不是直接算出来的条数**：截断之后 F=1 恒有「每格折半后 1 个条目」，F=2 恒有 2 个（2\*4/2\*2 经 `SplitFrontAndBack` 前后床折半、1\*4/1\*2 不折半但每格本就 2 个）⇒ 除数 = 每格横列数 = `designRowCourse` 四档通用。
   - 编译：初版（判据取 `jacSignalRow`）`/t:Rebuild Debug|x64` → **0 错误 / 42 警告**（两趟共 84 行，与基线同数），`ZKCAD.exe` 4930560 字节 / 21:52:59 > `MainWindow.xaml.cs` 21:52:42。判据加固为 `doubleBaseLen` 后再建一次：同样 **0 错误 / 84 警告行**，`ZKCAD.exe` 4930560 字节 / 22:12:00 > 源码 22:11:35。
   - **加固带来的唯一行为差异（只碰异常数据）**：F=2 会话里若读到 F=1 时期写的短串（2\*2 为 2 字符、1\*2 为 1 字符），新判据第二支会把它翻倍，改前则不翻。两条路都不会越界（`c + 1 >= offcodeList.Count` 的兜底在），差别只在每格画 1 条还是 2 条线——本来就属于 F 与串长不匹配、无正确答案的场合。F 已随 `.zkp` 持久化，正常开档不会遇到。
   - **仍是推论**：本轮只证到「算术自洽 + 编译通过」，**效应图 F=1 一格一条线还没有一次实机目测**；另外上一条（第六轮交付时）推出的「当前工程内存里的 OffCode 串仍是 8 字符」也没直接取到数（判据是间接的：按 4 字符走旧代码必越界、而当日日志 `[ERR]` 为零且图仍画满 20 行）。截断那五行正是为这种存量数据兜的底，实机若仍见每格 2 条线，就说明串长判据另有出处。

### 8.5 交互规则（D8 方案 1）

- **点框 = 单色微调**：只改该色·该梳·该纵列·**该信号**的那**一个字符** `OffCode[signalIndex]`（`signalIndex` = 行 `Tag` = 字符下标，串长 = `jacSignalRow`；行序自下往上，最下一行是 `char[0]`；同一横列其它信号、其它横列都不动），也不反写底部 JB 文本框。
- **底部 JB 文本框 = 批量设定**：`LostFocus` 触发，对**所有颜色**重算一次框值（等价旧页「选中色 + 点更新」的循环版，去掉色过滤）。
- **优先级**：批量设定是一次性动作，执行后会覆盖所有框值；点框是之后的局部微调。页面底部放一行灰色说明文字讲清这一点，避免用户误以为点框能存进链块。
- 旧页的「选中色 → 更新」链路在新页不存在，相关 `selectColorIndex` 状态字段在新页 code-behind 里不引入。

### 8.6 窗口尺寸

- Window `Height="700"`、`Width="1250"`，**与旧页 `BasicPatternWinNew` 完全相同**（旧页 XAML L10 即 700/1250）；`ResizeMode="NoResize"`、`WindowStartupLocation="CenterOwner"`、`ShowInTaskbar="False"` 与 7 行 `RowDefinitions`（`*`/30/30/Auto/30/30/50）也一致。
- 演变（含一次返工）：首版按每列 1 个 240 高框推算出 560 → 我按「框变小则窗口该跟着缩」自行降到 420、再降到 320 → 用户裁决「窗体大小应该与旧窗体相同」，回到 700。**结论：本页窗口尺寸不随框尺寸推算，一律对齐旧页。**
- 左栏撤掉的 230 宽全部让给色卡片横向区，根 `Grid` 的 `ColumnDefinitions` 已随之删除（`mask` 上的 `Grid.ColumnSpan="2"` 一并去掉）。

## 9. F 的持久化：已落地（D9 于 2026-11-23 由「只留埋点」升级为「真落盘 + 开档复位」）

### 9.1 为什么必须落盘（现场日志钉死的根因，非静态推断）

用户实测：新建一个 F=1 工程后关闭、再打开已有的 F=2 工程 → 报错、意匠图显示不出来。`designRowCourse` 的**唯一赋值点**是 `NewCreateWindow.xaml.cs` L363（新建工艺页），开档路径一行都不复位，于是上一个工程的 F 残留到下一个文件上。

`bin\x64\Debug\Logging\MyAppLog-3204020261123.txt` 里同一个文件 `20251031-3-TEST0713-1.zkp` 的两条记录是决定性证据：

| 时刻 | `curF` | `derivedBmpRows` |
|---|---|---|
| 15:03:22 | 2 | 6 |
| 15:04:41 | 1 | **12** |

行数翻倍 ⇒ `BmpRowsOf(newPtnHeight)`（`MainWindow` L12489，开档路径第一处吃 F 的点）往后的建图/裁剪全部越界。`UpdatebasicHeights()` 紧跟其后，同样受影响。

### 9.2 路线：`ZKP_FileInfo.DesignRowCourse` 真字段（2026-11-23 用户在 ExtraFunc.dll 内加好，字符串 hack 已删）

**曾经的做法（已废）**：`ZKPFile`/`ZKP_FileInfo` 在受保护 dll 内、反射验明 14 个属性全在用无空闲可借，于是在 `WriteZKPToJson()` 产出的 json **根对象开头插一个附加键**、读侧扫头部 256 字节。用户随后自行给 dll 加了真属性，这套 hack 于 2026-11-23 全部删除（`DesignRowCourseKey` 常量与 `ReadDesignRowCourse(string)` 头部扫描均已不存在）。

**新 dll 的字段事实**（`packages\ExtraFunction\protected\ExtraFunc.dll`，102912 字节 / 2026-11-23 17:32:15 / `ExtraFunc, Version=2.1.0.1`；反射 + 离线序列化实测）：

| 项 | 实测 |
|---|---|
| 属性 | `WarpKnittingCAD.ZKP_FileInfo.DesignRowCourse : Int32`，可读写，**不带任何自定义特性**（无 `JsonProperty` / `DefaultValue`） |
| `ZKP_FileInfo` 属性数 | 14 → **15**，新属性排在 `FullWidth` 之后＝`FileInfo` 对象的最后一个键 |
| 全 dll 含 `DesignRow*` 的类型 | **只有 `ZKP_FileInfo`**；`ZK_FileInfo`（`.zk`）15 个属性里没有 ⇒ `.zk` 仍不携带 F |
| 序列化 | 离线 `JsonConvert.SerializeObject(new ZKP_FileInfo{DesignRowCourse=1}, Indented)` 输出末行 `"DesignRowCourse": 1` |
| 反序列化缺键 | 老 json 没这个键 → 得 **0**；显式 `"DesignRowCourse":2` → 得 2 |

三处代码：

- 写侧 `FileRWProcess.WriteZKPToJson()`：`ZKP_FileInfo` 初始化表末尾加 `DesignRowCourse = mainWin.designRowCourse`（L125），不再动 json 字符串；
- 读侧 `FileRWProcess.ReadDesignRowCourse(ZKPFile)`（L319）：**只认 1**，0（老文件缺键）与 2 一律返回 2。函数体内**不判空**（2026-11-23 用户指出那两行是死分支，已删）：唯一调用点在 `zkpFile == null` 时早于 L12364 中止，且 L12396 已经解过 `zkpFile.FileInfo.Provider`，`FileInfo` 为空根本轮不到这里。
- 开档 `MainWindow` L12411（紧跟 `patternModel = zkpFile.FileInfo.PatternModel;`、**早于** L12489 的 `BmpRowsOf`）`designRowCourse = FileRWProcess.ReadDesignRowCourse(zkpFile);`。

兼容性：

1. 老版本程序读带这个键的新文件：Newtonsoft 默认 `MissingMemberHandling.Ignore`，忽略、不报错、不改行为。
2. 新版本读老文件：缺键 → 0 → 按 2 解释（离线实测），与老文件本来就是 F=2 一致。
3. **代价（回归门槛要跟着改）**：属性是 `int` 且无 `NullValueHandling` ⇒ Newtonsoft **恒写**这个键，F=2 的 `.zkp` 也会在 `FileInfo` 末尾多出一行 `"DesignRowCourse": 2`。P0 的「黄金工程 MD5 逐字节一致」从本次起不再成立，改判为**语义一致**（除 `CreationDate` 与该键外应逐字节相同）。连带：自动保存的 diff（`MainWindow` L1119-1127，`Regex` 剥掉 `CreationDate` 后比字符串）在打开老工程后会判「内容变了」而多落一次盘，一次性、属预期。
   > 要保住产物逐字节不变，唯一干净做法是把该属性改成 `int?` + `[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]`（F=2 留 null 不落键）。本轮按用户已交付的 `int` 实现。
4. 过渡期文件：16:23~17:38 那两版之间存过的 F=1 工程，键落在 **json 根对象**上而非 `FileInfo` 内，新读法取不到 ⇒ 重开按 F=2 解释，需重设 F=1 再存一次。

**`.zk` 定档（用户 2026-11-23 裁决）**：`.zk` 是**上下机文件**（给贾卡机器/从机器取的业务工艺文件），**不携带 `designRowCourse`**，`ZK_FileInfo` 里也就没有这个属性，导入路径 **L13478 的 `BmpRowsOf(newPtnHeight)` 前面一律不加复位**。这与「`.zkp` 开档必须复位」不矛盾：开 `.zkp` 工程是**换工程**，F 必须跟着文件走；导入 `.zk` 是**在当前工程里换工艺数据**，沿用会话现值即为期望行为（当前工程是 F=1 就按 F=1 反推行数）。原先在此处记为「同类残留缺口」的判断作废。
   > 「导入 `.zk` 沿用会话现值即为期望行为」这半句是我的解释，用户当日只给了「`.zk` 是上机文件，不需要补 designRowCourse」一句；若实际期望是「导入 `.zk` 也要按 F=2 反推行数」，改法就是在 L13478 前补一行 `designRowCourse = 2;`。

### 9.2.1 落地状态

`/t:Rebuild /p:Configuration=Debug /p:Platform=x64` → 0 错误 / 42 警告（与基线同数），整解决方案 `Build` 亦 0 错误；`bin\x64\Debug\ExtraFunc.dll` 已是新的（17:32:15），`ZKCAD.exe` 17:38:10 晚于全部改动。能编译过本身就反证属性名与类型（`ZKP_FileInfo.DesignRowCourse`、`int`）与反射读数一致。

同日晚些时候（删掉 `ReadDesignRowCourse` 的死判空 + 三工位三态）再跑一次同样的 `Rebuild`：0 错误 / 42 警告，`ZKCAD.exe` 19:09:44 > 源码 19:09:27。

第四轮（显示量纲按贾卡信号 + 点击粒度收到一个信号）之后同样 `/t:Rebuild Debug|x64`：0 错误 / 42 警告，`ZKCAD.exe` 19:35:17。F=2 走的仍是旧页 `BasicPatternWinNew`（本轮一行未动），故「黄金工程逐位不变」的回归风险只在新页侧。

第五轮（乙案 `jacSignalRow` + 串长减半 + 导出横列数折算，改了 `MainWindow` / `FileRWProcess` / `BasicPatternSignalWin` 三个文件）之后：0 错误 / **42 警告**（与基线同数，未新增警告即未引入新的未赋值/未使用点），`ZKCAD.exe` 4930048 字节 / 20:23:58，晚于 `MainWindow` 20:16:30、`FileRWProcess` 20:22:08、`BasicPatternSignalWin.xaml.cs` 20:22:23。本轮改到了导出主路径，故 F=2 回归面从「只在新页」扩大到「导出四件事」——但逐点等价性可算：F=2 时 `jacSignalRow == jacOutRow`，`doubleJacFullLen == 8`，提点工艺四条判据退化为改前的 `==4 / ==8` 两条。仍需用黄金工程导出文件做逐字节对照才算实证。

第六轮（框宽 32 + 行序自下往上，只改 `BasicPatternSignalWin.xaml(.cs)`）之后：`/t:Rebuild Debug|x64` → 0 错误 / 42 警告，`ZKCAD.exe` 4930048 字节 / 20:52:53。中途因 XAML 注释含 `--` 触发过一次 `MC3000` 编译失败（`Rebuild` 已删产物、当场无 exe），改文字叙述后重建通过——导出与数据链路一行未动，F=2 侧零影响。

第七轮（垫纱效应一格一条线，只改 `MainWindow.xaml.cs` 的 `GetconnectLst` + `CreateOneJacCombRight`）之后：`/t:Rebuild Debug|x64` → 0 错误 / 42 警告（两趟共 84 行，与基线同数、未新增警告），`ZKCAD.exe` 4930560 字节 / 21:52:59 > 源码 21:52:42。F=2 等价性逐点可算：`pairsPerGrid == currentBasicPath.Count ⇒ c == z*2`、翻倍判据 `jacSignalRow == 基准`、截断分支 `designRowCourse == 1` 恒不触发、除数仍是 2 —— 四刀全部退化为改前写法。导出与信号页一行未动。

同日用户追问「翻倍那行没判 F=1 就取 `jacSignalRow` 是否有漏洞」，据此把判据加固为不依赖 `jacOutRow` 的 `doubleBaseLen`（2\*2→4、1\*2→2，命中基准或其一半都翻倍），`_T` 支与普通支同源同改；再跑一次 `/t:Rebuild Debug|x64` → 0 错误 / 84 警告行，`ZKCAD.exe` 4930560 字节 / 22:12:00 > 源码 22:11:35。判据形式变了、触发集合对正常数据不变（唯一的差异只出现在「F=2 会话读 F=1 短串」这种 F 与串长不匹配的异常场合，且两条路都不越界）。

### 9.2.2 第九轮（2026-11-23 晚）：编辑颜色不刷新 + F=1 平面仿真，两处新缺陷的取证与一处对齐

用户实测反馈两条：①「垫纱效应的数据正确了，但编辑颜色后垫纱效应不实时更新，F=2 也复现」；②「F=1 时平面仿真的数据也不正确」。

**平面仿真与垫纱效应是同一条取数路**：`Draw2D()` 的贾卡分支（L23072-23077）调的就是第七轮改过的 `GetconnectHTList` + `GetconnectLst`（不是 `GetOffset`/`DrawColumnConect`——那条只服务 `ConnectLstRT` 与颜色版重载，实测日志里 F=1 全程没有触发它们的串长告警）。⇒ 条目表两侧同源，**不同源的是纵向换算**：`ClsSimulation2D` 另写了一份并且写死 2 —— V 点 `y = totalBmpHeight - k/2 - 1`、线圈 `y = (xlist.Count + limitLeftTop.Y*2 - index)/2`，而效应侧已改为除 `designRowCourse`。F=1 下仿真的行号推进只剩效应侧的一半 ⇒ 线圈/V 点整体压到下半幅。本轮把这两处改为同源（`rowDiv = (Application.Current.MainWindow as MainWindow)?.designRowCourse ?? 2`）：F=2 时 `rowDiv == 2`，两个表达式与改前逐字符等价 ⇒ 零回归。同文件里的死代码 `CreateOneJacCombLeft`（无调用点）与地梳（GB）分支的 `/2` 一律不动，后者属 §10 已知不闭环。

**编辑颜色不刷新与 F 无关，且不是「没调重建」**：绘制提交的通用出口 `MainContent_MouseUp`（L21436-21441，笔刷/点/矩形/椭圆/直线都走这条）确实会调 `CreateConnectJacCombNew()`。真正的闸口在该方法首段守卫 `currentJacStyleIndex == -1 || colorDatas[seleJacIndex] == null || st.ScaleX < 3 || JacYarnLayingEffect.IsChecked == false` ⇒ 命中任一即整段 return，其中 `st.ScaleX < 3` 会让低倍率下的改色永远刷不出来（两档位同表现，与用户描述吻合）。22:32 那轮日志（pid 29704）与此相容：F=2 那次重建 `changePts=0 / cacheHit=false`、F=1 那次 `changePts=49 / effectOn=false`，且全篇无 `[ERR]`。本轮**没有改任何业务逻辑**，只把埋点补到 4 条：`effect-rebuild gate`（闸门四个输入 + 结论）、`paint-commit`（工具 + 当时的变更点数 + ScaleX）、`effect-rebuild done`（全量重建是否真出了新层、前 3 列条目数与首串长）、`sim2d col0`（仿真首列的条数/LTY/F/位图高/前 4 个 pair）。`/t:Rebuild Debug|x64` → 0 错误 / 84 警告行（两趟各 42，与基线同数），`ZKCAD.exe` 4935680 字节 / 22:42:56。定责后再决定闸门该怎么放开（`st.ScaleX < 3` 是既有设计：低倍率不画效应线，改动会牵动所有档位的观感，须单独裁决）。

第十轮（同日，用户实测两条 + 一份新日志 pid 37496/21796）把上一轮的假设钉死并推翻了一半：

- **`st.ScaleX < 3` 那条嫌疑被实测推翻**：改色后每次重建的 gate 都记到 `ScaleX=36.00 / 72.00`，判据结论全是「继续重建」，`effect-rebuild done` 也确实出了新层（`列数=21/24 前3列条目=[24,24,24] 首串长=8`）。
- **真断点在绘制出口本身**：`paint-commit` 埋点**一条都没出现** ⇒ `MainContent_MouseUp` 那个通用提交出口（L21436 的 `sSelectDrawingButton != "-1" && sSelectButtonNumber != "-1" && allowDraw && …`）在改色松手时压根没进去，所以重建不是被闸门拦的、是**没被调用**；用户看到的"缩放时才重绘"正是缩放路径（L21675 那条 `st.ScaleX > 3` 分支）顺带补的。`changePts` 在多次重建之间只增不减（3→4→5→7）也与此相容：全量重建路径不消费 `changeDataPoint`。本轮在 `DowithMousUp` 入口与 `MainContent_MouseUp` 出口判据前各加一条只读埋点（工具标志 + 四个判据实际值），一次复现即可点名是哪一条判据拦的。
- **仿真侧我引入了一处真回归**：`CreateOneJacCombRight` 里那句 `(Application.Current.MainWindow as MainWindow)?.designRowCourse` 在 `Parallel` 后台线程上读 `Application.Current`（DispatcherObject）⇒ `InvalidOperationException：调用线程无法访问此对象`，F=1/F=2 点平面仿真都弹「用户未处理的异常」；同轮埋点读 `mainCanvas.Name` 是第二个同类越界（日志里两条 `sim2d 埋点取数失败`）。已改为在 `Simulation2DDrawCS` 的 UI 线程段取一次 `int rowDiv = mainWindow?.designRowCourse ?? 2`，V 点处直接闭包捕获、画线函数改为形参传入，埋点改读 `CanvasName` 局部量。教训：**从 Parallel/Task.Run 里取任何 WPF 对象（含 `Application.Current`、控件 `Name`）都必须在进线程池前落到局部变量**，普通 int 字段可以跨线程读、DependencyObject 属性不行。
- F=1 那轮日志只有 `effect-rebuild enter/gate`（`effectOn=false ⇒ 早退`）⇒ 用户当时只开仿真没开效应，F=1 的效应刷新尚无数据。

### 9.2.3 第十一轮：垫纱效应不刷新的真断点 = 工具名缓存与按钮勾选态脱钩

pid 13616（23:05–23:08，F=2 与 F=1 各一次）两条新埋点直接点名：

```
23:05:11.681 mouseup-draw: sender=Image point=true … allowDraw=true changePts=0
23:05:11.687 mouseup-tail gate: tool=-1 color=Sk8 allowDraw=true changePts=1 => 不重建
```

整轮 12 次点绘全是这个形状：**点绘按钮勾着（`point=true`）、色卡选中（`color=Sk8/Sk4`）、`allowDraw=true`、`changeDataPoint` 在长**，唯独 `sSelectDrawingButton == "-1"` ⇒ `MainContent_MouseUp` 的绘制提交出口（`tool != "-1" && color != "-1" && allowDraw && tool != ColorPickButton`）判不进，`CreateConnectJacCombNew()` 从未被调；日志里 `paint-commit` 依旧零命中。用户看到的"只有缩放才重绘"= 缩放分支自己补的那次重建（23:05:16 / 23:05:17 的 `effect-rebuild enter` 就是缩放触发的，`changePts=2` 是攒下来的）。

`sSelectDrawingButton` 只是"当前工具名"的**缓存串**，靠 `DrawButton_Click`（L24890）在用户点击时写入；而 `Image_MouseRightButtonDown` 的兜底（右键取色后若所有工具都未勾选则 `PointButton.IsChecked = true`）是**程序化赋值，不触发 Click**，缓存串就永远停在 `"-1"`。落笔判定用的却是按钮勾选态（`PointButton.IsChecked == true`，L21301/L21459/L20875）⇒ 两套真源可以各走各的。

本轮两处改动：

- 出口判据按实际勾选态兜底回退：`effDrawingTool = sSelectDrawingButton != "-1" ? sSelectDrawingButton : (PointButton.IsChecked == true ? "PointButton" : "-1")`，其余工具的行为逐字不变。附带效果：出口里的 `allowDraw = false` 现在对点绘也执行了，正是 L3697 那句注释「MainContent_MouseUp 为最后一个 MouseUp 赋值 false 即可」本来的意图。
- 兜底处补上同口径的一次赋值（`sSelectDrawingButton = PointButton.Name`），把脱钩的源头也关掉。

**F=1 平面仿真线圈偏小**（用户问"是否需要人工介入"）：不是数据口径问题，是观感常数。取数已自洽（`sim2d col0: count=20 LTY=0 F=1 totalBmpHeight=20 first4=[1-0,1-2,1-0,2-3]` ⇒ 20 条 pair 铺满 20 行，纵向不再压缩）。尺寸来自 `Draw2D` 里写死的 `w1=2.5/20、w2=0.25、h1=0.25`（L22965-22967），线圈弧高 = `4*h1` = 1 格，而这一格在 F=2 正好装 2 个横列、在 F=1 只装 1 个横列 ⇒ 同尺寸在 F=1 显得小。改法放在 `ClsSimulation2D` 的调用点：`CanvasName == "JB" ? h1 * 2.0 / Math.Max(1, rowDiv) : h1`（F=2 系数恒为 1 ⇒ 逐位不变；地梳纵向口径本轮未动故不跟着放大，免得画散）。同一函数里还有写死的 `y-0.5 / y-0.4` 两处纵向偏移没跟着放大，若 F=1 线圈形状散了，下一步就动那两处。

`/t:Rebuild Debug|x64` → 0 错误 / 84 警告行（两趟各 42，基线同数），`ZKCAD.exe` 4936704 字节 / 23:18:43。

**收尾（同日第十二轮，用户实测回执）**：①「垫纱效应可以实时更新了」⇒ 上面那两处改动（出口判据按勾选态兜底 + 兜底处补缓存串赋值）实测闭环，F=1/F=2 都刷得动。②「F=1 仿真线圈改太大了，不好看，还是由人工介入吧，修改回去」⇒ 线圈尺寸系数 `2/rowDiv` **已退回基线**（`CreateOneJacCombRight` 仍收原样 `h1=0.25`），定档为：**纵向位置口径跟 `designRowCourse`，纵向尺寸常数不跟，尺寸交人工定标**。退回后重新构建 0 错误 / 84 警告行，`ZKCAD.exe` 4930560 字节 / 23:28:42。

### 9.2.4 第十三轮：基本组织页（F=1）不重绘效应 + undo/redo 快照侧 `*2` 漏项

用户反馈两条：①「基本组织页面 F=1，改完 H/T 点**更新**和**确认**都不重绘垫纱效应；F=2 点更新已经重绘；而 F=1 没有更新按钮」；②「F=1 时 undo/redo 也有问题，评估分析」。

**①的取证与定性（静态即钉死，非推断）**：F=1 走新页 `BasicPatternSignalWin`，XAML L138 其实**有**这颗按钮，只是文案取 `ApplyButton`=「应用」（旧页那颗是 `UpdateButton`=「更新」，Chinese.xaml L313/L317），所以用户认不出它＝更新；更关键的是它的处理器 `btnApply_Click` 原先是**空壳** `{ }`（同文件一批「控件已就位、行为待接数据阶段实现」的空处理器之一）。本页改 H/T 是**即时写模型**的（`ToggleSignal` L600/L607 直接落 `cfg.OffCode`），缺的只是「让画面跟上模型」那一步；`btnOk_Click` 的文档注释也自己写着：旧页 `btnOk` 末尾的 `UpdateDraw2D / CreateConnectJacCombNew` 一条都没接（当时记为 P4-b 口径未定）。

**改法**（只动新页，旧页零改动）：按旧页 `Update_HT` 末尾 L4801-4819 的收口原样做一个 `RefreshLappingEffectAndSim()`——仿真开着先 `UpdateDraw2D()`，再把 `JacCombCanvasAll[6][6]` 整组作废、`CreateConnectJacCombNew()` 全量重建；「应用」调它（不关窗），「确定」在 `CommitChainBlockText()` 之后、`Close()` 之前调它。旧页那段 offCode1~8 拼串与小预览图 `imgX` 不搬（本页无左栏放大区，且写回已是即时）。`SaveJacRtToMachine / RebuildLappingFromChainBlock` 等**仍未接**，链块号改动要连带重算数码表还是 P4-b。

**②的评估结论（已定位到唯一硬伤并修）**：undo 流是「`DoStep` 抓快照 → 落 `StepData.jacSize` → `UnDoStep/ReDoStep` 经 `UpdateAllFromRecord` 回灌」。恢复侧早已按 F 对齐（L27402 `basicHeights[i] = BmpRowsOf(jacSize[i].ptnHeight)`、L27411 `totalBmpHeight = BmpRowsOf(ptnHeightAvg)`，注释还写着「不再写死 /2」），**但快照侧 `BuildStepData` L26034/L26040 仍是裸 `basicHeights[index] * 2`** —— 这正是 §4 点位清单的漏项：它把 `UpdateJacSize`（L29285，已改 `PtnHeightOf`）的换算复制了一份，改 `UpdateJacSize` 时没同步到这里。后果可静态判定：F=1 时 `basicHeights` 就是花高，快照存成 **2× 花高**，恢复时 `BmpRowsOf(2×花高)`（F=1 除 1）→ 块高与 `totalBmpHeight` **翻倍**，且 `BasicImageFromByteData` 拿 2× 行数去索引按真行数存的字节数组 → 越界/画错。F=2 下 `PtnHeightOf` 恒为 ×2，逐位不变。TransferStation spec §4.3 步骤 6 里那句「DoStep 走 undo 口径存 basicHeights*2，与 UpdateAllFromRecord 的 /2 自洽」记的是旧口径，现已同时改成 F 化，仍自洽。

**其余 undo/redo 疑点（仍是推论，缺实测）**：`StepData` 不含 `designRowCourse`，会话中途在参数页改 F 后，旧步快照是按旧 F 存的 → 撤销会跨档；正常用法（一个工程一个 F）不受影响，无数据前不改。

构建：`/t:Rebuild Debug|x64` → 0 错误、CS 警告 84 条（与基线同数；顺带核实上轮我用的 `'warning '` 计数会误纳 diagnostic 元数据行，正确口径是 `warning CS\d+`，而 `: error` 命中的 2 行是 `ErrorText=` / `ErrorIfLinkFailsForCopyFilesToOutputDirectory=` 这类 MSBuild 属性行，不是编译错误）。`ZKCAD.exe` 4931072 字节 / 23:47:12。

**收尾（同日实测回执）**：用户回报「F=1，undo 和 redo 功能测试正常；基本组织页面修改 H/T 后，应用 和 确定 也能实时更新垫纱效应图」⇒ ①②两条本轮闭环。据实分层：效应侧有实测回执；undo/redo 侧用户当初只报了"有问题"、未给具体形态，所以**修复前的"尺寸翻倍"仍是静态推论**，闭环证据只有"两侧同走 designRowCourse 之后往返正常"这一条。`BuildStepData` 的复制件已补进 §4.1 漏项表（第 23 行）。仍未实测的：会话中途改 F 后撤销跨档（`StepData` 不含 F，正常用法不触发）、链块号改动连带重算数码表（P4-b）、F=1 导出产物真机对照。

### 9.2.5 F=1 双贾卡（2\*4）导出 .szc 崩溃：判据折算放行了 dll 吃不下的短串（2026-11-24）

用户实测：`261124-一个一横列-RDPJ6-2.zkp` 导出 .szc 弹「导出失败索引超出了数组界限。」。本轮**只分析、未改码**。

**证据链（全部取到，无推论）**：

1. 日志 `MyAppLog-3349620261124.txt` 08:35:50 埋点行：`PtnHeight=20, derivedBmpRows=20, jacSize0ptnHeight=20, blocks=6, curF=1` ⇒ F=1 在该工程正常生效，位图行=花高（不是 20/2）。
2. 同日志 08:45:13 与 08:46:59 两条 `IndexOutOfRangeException` 堆栈（用户点了两次导出）：
   `RWFile.<>c__DisplayClass12_0.<ReorderString>b__0(Int32 idx)` ← `Enumerable.ToArray` ← `RWFile.ReorderString(String offcode)` ← `FileRWProcess.MakeBinFromimgIndexData(...) FileRWProcess.cs:行号 1619` ← `WriteBINFile(...) 行号 1130` ← `MainWindow.ExportButtonCore(...) 行号 15555`。
   `ExportButtonCore` 的 `.dzc/.szc/.sc3` case（L15571-15590）catch 里 `Log.Error(ex, ExError)` + `ExportFailed + ex.Message` ⇒ 弹框文案与堆栈一一对应。
3. `FileRWProcess.cs` L1619 原文：`if (jacIndex == 1 && jacBarNum == 2 && orgCodeConfig.OffCode.Length == doubleJacFullLen) offCode = RWFile.ReorderString(orgCodeConfig.OffCode);`，L1521 定义 `doubleJacFullLen = mainWin.jacOutRow == 8 ? mainWin.jacSignalRow : 8`。RDPJ6/2＝2\*4 双针床双贾卡 ⇒ `jacOutRow=8`、F=1 ⇒ `jacSignalRow=4` ⇒ 判据期望值＝4，而 F=1 的 `OffCode` 串长正是 4 ⇒ **判据命中，短串被送进 `ReorderString`**。
4. 离线反射实测（`ExtraFunc.dll` v2.1.0.1，`WarpKnittingCAD.RWFile`，临时脚本已删）：
   - `ReorderString` 为 `public static string ReorderString(string)`，**只接受 8 字符**：`"HTHT"`(4)、`"HT"`(2)、`"0101"`(4) 全部抛 `IndexOutOfRangeException`；8 字符正常返回 8 字符。
   - 8 字符的映射是「按 2 字符一组、每半串内相邻两组互换」，即 `out = in[2],in[3],in[0],in[1],in[6],in[7],in[4],in[5]`（三组样本互证：`HHTTHHTT→TTHHTTHH`、`HTHTHTHT→HTHTHTHT`、`00001111→00001111`）。
5. 同批实测顺手否掉了「第二颗雷」的猜测：`GetBytesListFromStrOffCode(string, int)` 的契约是**串长必须等于第二实参**，短则返回 `null`（`"HTHT"`+8→null，`"HTHT"`+4→4 字节）。但 L1116-1130 已把「横列数」实参折算为 `jacSignalRow`=4，与串长相等 ⇒ 该调用在 F=1 下**不越界也不返 null**，本轮这一条无问题（L1112 那句注释经实测成立）。

**定性**：第五轮把 `== 8` 改成 `== doubleJacFullLen` 时，只核了判据侧（目的是让 2\*4 F=1 也能触发后针床对调），没核被调方能否吃短串 ⇒ 行为从「F=1 静默不对调」变成「F=1 触发即崩」。这是我引入的回归，责任在调用侧折算，不在 dll。

**修法候选（未裁决，缺一条数据）**：
- 甲：F=1 不触发对调（判据退回只在串长 8 时调用）。立即不崩，代价是 2\*4 F=1 的后针床数据不做对调，回到第五轮之前的静默状态。
- 乙：F=1 先把 4 字符按「每字符重复一次」展开成 8 字符（＝F=2 的 1 信号 2 字符形态）→ 调 `ReorderString` → 结果折回 4 字符（取每对首字符）。与第 4 点实测的 pair 级互换语义严格等价（结果＝`[c1,c0,c3,c2]`），且把置换的真相继续留给 dll 当唯一口径，不手写置换。
- **裁决所需数据**：同一花型（RDPJ6/2 双贾卡）在 F=2 与 F=1 两个工程下各导出一份 .szc 做逐字节比对——按 §8.4 已证的 `rowHeight` 规模恒等，乙案成立则两份产物应完全一致，甲案则后针床那半段必然出现差异。F=1 那份要先能导出才拿得到，故顺序是「先修崩溃→再对照」。

**裁决与实施（同日）**：用户选**甲案**（F=1 干脆不触发对调）。改法＝两处 `doubleJacFullLen` 定义（`MakeSGWBinFromimgIndexData` L1165、`MakeBinFromimgIndexData` L1530）由 `mainWin.jacOutRow == 8 ? mainWin.jacSignalRow : 8` 退回**恒 8**，四个调用点一行未动；注释里写明依据（`ReorderString` 只认 8 字符的反射实测）、将来翻回乙案只需改这两行。等价性：F=2 串长恒为 8 ⇒ 判据与改前 `== 8` 逐字等价，F=2 行为逐位不变；F=1 串长 4 ⇒ 判据恒不命中 ⇒ 走 `else offCode = orgCodeConfig.OffCode`，随后 `GetBytesListFromStrOffCode(4 字符串, 形参 4)` 实测正常出 4 字节。**顺带核到一条自洽**：导入侧 `MainWindow` L14465 的对调还原判据本来就是 `offcode.Length == 8`，F=1 同样不触发 ⇒ 甲案下导出/导入两侧口径对称，不会出现"导出没对调、导入却反向对调"的错。
> **本句的机制部分当日被用户质疑后推翻，更正如下**（结论"不会崩"仍成立，理由换了）：L14465 的 `offcode` **不是库里的 `OffCode`**，而是 L14463 `RWFile.GetStrOffCodeFromIntOffsetInBin(secondValue, jacOutRow, jacIndex, jacCount)` 从文件整数偏移现生成的串，第二个实参是**实例字段 `jacOutRow`＝机型基准档位**（2\*4⇒8，乙案下它不随 F 折算），方法体内无同名局部变量。反射实测该函数**返回长度恒等于第二实参**（`jacOutRow=2→2 字符`、`4→4`、`8→8`，样本 `value=17,row=8 → "THTTTHTT"`）⇒ 2\*4 的 F=1 工程导入 .szc 时 `offcode.Length` **仍是 8**，勾了「还原 SZC」（`restoreSzc`，`OpenFile.xaml.cs` L175 写入）就会执行 `ReorderString`。不崩，因为 8 字符正是它唯一接受的长度；但"两侧对称"不成立。
> **由此暴露的 F=1 导入侧口径债（静态可推，未实测）**：L14501 `OffCode = offcodeArray[i]` 把这个 **8 字符**串直接写进 `jacBasicPatternInfo.OrgCode`，与 F=1 定档的 4 字符串长不符；新页 `SignalCount = jacSignalRow = 4` 只读前 4 个字符，导出侧 `GetBytesListFromStrOffCode(8 字符串, 形参 4)` 实测只出前 4 字节 ⇒ 后 4 字符静默丢失。更靠前还有一条待核：导入解字节用的 `GetBINJacData(…, mainWin.jacOutRow=8, …)`（`FileRWProcess` L766）与 F=1 导出写的「每意匠行 4 字节」是否对得上。F=1 打开 `.szc` 这条路整体未接，属 P4-b。
> **2026-11-24 21:25 实测回执：上面这条"债"的定性被推翻，它其实是仓内既有约定**。效应侧 `MainWindow` L10385-10386 早就把这条写成显式规则——`if (designRowCourse == 1 && … && iHT[j].Length > jacSignalRow) iHT[j] = iHT[j].Substring(0, jacSignalRow);`，注释原话「F=1 只吃串的前 `jacSignalRow` 个字符：旧文件/旧工程里那批基准长串（2\*4 为 8）若不截断，效应图就会照旧一格画 2 条线」。导出侧 dll 的静默取前 N 与这条显式截断**同口径**，页面侧 `SignalCount = jacSignalRow` 又是同一口径 ⇒ 页面/效应/导出三处对 8 字符串一致地只认前 4 字符，混长不产生分歧。真正待办的不是"补转换"，而是**F 在会话中途从 1 切回 2 时那 4 个死字符怎么回填**（现有代码无任何迁移逻辑，`designRowCourse` 的赋值点只有新建 L363 与开档 L12476 两处）。

构建：`/t:Rebuild Debug|x64` → EXITCODE=0、`error CS|error MSB\d` 命中 0、`warning CS\d+` 命中 84（基线同数）；`ZKCAD.exe` 4931072 字节 / 09:14:06（ZKCAD 进程已退出，产物正常落进 `bin\x64\Debug\`，上一轮因占用没落盘的「删除行/列后自动取消虚线框」一并进入本次 exe）。**待实测**：该工程重新导出 .szc 是否成功、产物能否上机；以及 F=2/F=1 同花型两份 .szc 的逐字节对照（决定要不要翻回乙案）。

**追问：「打开 .szc 后，花型参数页的意匠横列数为什么是 1」（2026-11-24）**——答案分两层，都有数据。

① **那个 1 不是从 .szc 读出来的，是会话残留**。`.szc` 是平铺二进制，头部只有宽/高两对字节（实测 `28 00 08 00`＝40/8，LE 是唯一能读出合理值的解法：BE 会得 10240/2048），**没有「意匠横列数」这个字段**；而 `designRowCourse` 全仓只有两个赋值点——开 `.zkp`（`MainWindow` L12476）与新建工艺（`NewCreateWindow` L363），`LoadSpecialFileCore` 的 `case ".szc"` 整条路一行都没碰它。参数页那栏只是把会话现值显示出来（L173 `comboDesignRowCourse.SelectedIndex = mainWin.designRowCourse == 1 ? 0 : 1`），且在「花型参数设定」模式下本来就**置灰**（L156）。

② **它不只是显示错，它真的改变了导入结果**，而且截图数值正好反证了时序：`L13348 totalBmpHeight = binFile.rowHeight / jacOutRow` ＝ 8/8 ＝ **1 行**（这一步用基准 `jacOutRow`、不吃 F ⇒ 正是「恒按一格二横列解析」）；紧跟的 `L13349 newPtnHeight = PtnHeightOf(totalBmpHeight)` ＝ 1 × `designRowCourse` ⇒ **残留 F=1 得花高 1，F=2 得花高 2**。用户截图里花高正是 **1**，而 21:24:08 打开的那个 .zkp 的 `PtnHeight=2` ⇒ 这个 1 只可能由 .szc 这条路算出，说明是在开着 F=1 工程的会话里打开的 .szc。

后果：行数按一格二横列解（1 意匠行、OffCode 8 字符），工程却标着 F=1 ⇒ 页面/效应/导出一致地只认前 4 字符 ⇒ **后一半横列的数据在这个工程里看不见也用不上**；同一份 .szc 换个打开顺序，花高还会在 1/2 之间跳。修法待裁决（甲＝进平铺工艺文件就强制复位 F=2，与「恒按一格二横列解析」对齐；乙＝保持现状跟随会话残留）。

**裁决与实施（同日）**：用户选**甲**。`MainWindow.LoadSpecialFileCore` 的 `case ".bin"/".dzc"/".szc"/".sjk"/".sc3"/".pj3"` 分支内、紧贴 `totalBmpHeight = binFile.rowHeight / jacOutRow` 之前加一行 `designRowCourse = 2;`（连同 15 行依据注释）。**位置选择有讲究**：没有放在 try 开头，因为上面 L13290（`machine` 为空）与 L13299（模板为空）两个早退分支会跳过 switch 之后的公共收尾——在那里改 F 会留下「F 已复位、上一个工程的 4 字符串还在」的错位；放在 L13347 既是本分支第一处吃 F 的语句（L13349 `PtnHeightOf`）之前，又在两个早退 return 之后。等价性：F=2 时是恒等赋值 ⇒ F=2 行为逐位不变，只改变「带着 F=1 会话来开平铺工艺文件」这一条路。

顺带核到一条**否掉的假设**：原打算把复位理由写成「必须赶在 `GetDefaultTemplate()` 之前，那里缺省串长按 F 派生」，读过 L12000-12028 才发现它是从库里取 Id 1..4 的模板、根本不碰 `designRowCourse`/`jacSignalRow` ⇒ 该理由不成立，注释里没写。

构建：`/t:Rebuild Debug|x64` → EXITCODE=0、error 命中 0、`warning CS\d+` 命中 **80**（与上一版同数）；`MainWindow.xaml.cs` 的告警全是既有的 CS4014/CS8632/CS0168/CS0649（L98/930/1017/1175/1181/1182/15673/19093/21630），插入点附近零告警。`ZKCAD.exe` 4932608 字节 / 21:48:28——**大小与上一版逐字相同**（只加一行赋值＋注释，PE 按节对齐后大小不变是合理的），证据只有时间戳 + 零错误重编译，未做逐字节对照。**待实测**：开着 F=1 工程再打开 .szc，参数页应显示意匠横列数 2、花高 2。

**甲案落盘后的首次实测（同日 21:25，用户跑）**：同一工程导出 .szc **成功、无 `IndexOutOfRangeException`** ⇒ 甲案修复闭环。产物 `F:\杰嘉资料\CAD-MES资料\ZAYKACAD\261124-一个一横列-RDPJ6-2.szc` 44 字节，头两字 `28 00`＝40、次两字 `08 00`＝8，余 40 字节＝8 行 × 5 字节（40 针/8＝5），**正好用尽** ⇒ 实测 `rowWidth=40`（花宽 20 × 双贾卡 2）、`rowHeight=8`＝`totalBmpHeight(2) × jacExportRow(4)`，与 L318-319 的规模恒等式吻合。这条同时**排除**了「导出也统一补成 8 字符」那条路：那样 `rowHeight` 会变 16、文件规模翻倍，与 F=2 产物不再等价。

### 9.3 埋点保留（→ 2026-11-25 23:52 四处全部清除，见本节末）

**2026-11-24 新增一组临时埋点 `[orgcode-probe]`（判完即删，两处）**：为回答用户「导出 .szc 能不能把页面更新的 OffCode 写出去」而打，因为仓内定位 `OrgCode` 记录的检索键有**三套不同源**——写侧四键 `OrgColor+ColorIndex+JacIndex+OddNeedle`（`GetOrgCodeFromColor` L12107-12111，2026-05-29 基线 `^8da4e05`）、导出侧三键 `ColorIndex+JacIndex+OddNeedle`（`FileRWProcess` L1627 附近，2026-08-28 `64447ff9`）、效应侧三键 `OrgColor+JacIndex+OddNeedle`（`MainWindow` L11012，2026-06-10 `15ce0677`）；旧页 `Update_HT` 的写回三键是 2026-10-16 `7bb6a247` 另起的。

- `BasicPatternSignalWin.CycleSignalCell`：`int total = SignalCount;` 之后一整块 `#region [orgcode-probe]`，一次点击一条，记 `fourKey / expThreeKey / effectThreeKey / dupCount / tableCount / colorText / cfgOrgColor / offCodeBefore / F / sigRow`；配套把 `GetOddNeedleFromColumn(columnIndex)` 提为局部 `oddNeedle`（写回与埋点共用同一判据），并给该文件补 `using Serilog;`。
- `FileRWProcess.MakeBinFromimgIndexData`：`doubleJacFullLen` 声明后加 `HashSet<string> orgProbeSeen`，在 else 分支取到 `orgCodeConfig` 之后按「每个 (色号,梳,针别) 只记一次」输出 `selIndex / tableCount / offCode / len / exportRow / F`。

判读表：`fourKey == expThreeKey == effectThreeKey` 且 `dupCount==1` ⇒ 读写同源，页面改的串必然被导出带走；`fourKey==-1` 而 `expThreeKey>=0` ⇒ `OrgColor` 写法失配，新页 Add 出重复记录，导出按三键取第一条＝改前的旧值 ⇒ 写不出去；`dupCount>1` ⇒ 表里本来就有重复记录，分歧早已发生。

**首轮跑批回执（21:24 开档 / 21:25 导出，日志 `MyAppLog-4399220261124.txt`）**：`export read` 命中 5 条、`write` 命中 **0 条** ⇒ 这一遍用户只开档＋导出、**没在信号页点格子**，所以「页面改的那条 vs 导出取的那条」这个原始问题**仍未拿到数据**，埋点继续留着。已拿到的：

```
export read color=4  jac=0 odd=2 selIndex=1  tableCount=25 offCode=[HHHHHHHH] len=8 exportRow=4 F=1
export read color=12 jac=0 odd=2 selIndex=3  tableCount=25 offCode=[TTHHHHHH] len=8 exportRow=4 F=1
export read color=1  jac=0 odd=2 selIndex=0  tableCount=25 offCode=[HHHHTTHH] len=8 exportRow=4 F=1
export read color=2  jac=1 odd=2 selIndex=23 tableCount=25 offCode=[THHH]     len=4 exportRow=4 F=1
export read color=1  jac=1 odd=2 selIndex=20 tableCount=25 offCode=[HTHH]     len=4 exportRow=4 F=1
```

- ①导出确实读活表（`selIndex` 0/1/3/20/23 全在 25 条表内，串长如实反映库里形态）——「导出能不能带走更新数据」的**读表**这一半已实证。
- ②**表内串长混装**：经纱（jac=0）8 字符、纬纱（jac=1）4 字符。追查来源：新页 `EnsureOffCodeLength` 明确**不截断**（L566「长出来的尾部原样保留」），所以 4 字符不是点出来的；是 `GetDefaultOffCodeAndLayout` L12169 的 F=1 缺省串按 `new string('H', jacSignalRow)`＝4 生成 ⇒ **新建条目 4、文件存量条目 8**，与 `selIndex` 靠尾（20/23）为纬纱新建相互印证。
- ③甲案生效：本次导出零异常。

配套的两条反射实测（`ExtraFunc.dll` v2.1.0.1，`WarpKnittingCAD.RWFile`，脚本用完已删）：

- `GetBytesListFromStrOffCode(string, int)` 在**串长 > 实参**时**既不抛也不返回 null，而是静默取前 N 个字符**：`(「TTHHHHHH」,4) → [00 00 01 01]`、`(「HHHHHHHH」,4) → [01 01 01 01]`；`(「TTHHHHHH」,8) → 8 字节`。此前只测过"短则 null"，长的一侧没测，本轮补上——它正是效应侧「F=1 只吃前 `jacSignalRow` 字符」那条显式截断在导出侧的隐式等价物。
- `ExtendOffcode` **只有 1 个参数**（此前记成三参是错的），语义＝**每字符重复一次**：`HT→HHTT`、`TH→TTHH`、`THHH→TTHHHHHH`、`THTT→TTHHTTTT`、`HHHH→HHHHHHHH`；**1 字符与 8 字符一律抛**。旧页 `BasicPatternWinNew.DowithCombString` L1941-1956 手写的翻倍循环与之逐字同义（那两行注释里就是被注释掉的 `RWFile.ExtendOffcode`，2\*2→2\*4、1\*2→1\*4），效应侧 L11017 也在用。⇒ 库里已有「一格一横列 → 一格二横列」的现成原语，若将来要做 F 切换的串长迁移，不必手写。

**第二轮跑批回执（22:34 / 22:42，日志 `MyAppLog-4164020261124.txt`）——原始问题结案**：这一遍用户在信号页把同一个格子点了两下，`write` 命中 2 条：

```
22:34:29 write color=1 jac=1 col=0 odd=2 sig=1 fourKey=20 expThreeKey=20 effectThreeKey=20 dupCount=1 tableCount=25 colorText=[#FFBE0000] cfgOrgColor=[#FFBE0000] offCodeBefore=[HTHH] F=1 sigRow=4
22:42:29 write color=1 jac=1 col=0 odd=2 sig=1 fourKey=20 expThreeKey=20 effectThreeKey=20 dupCount=1 tableCount=25 colorText=[#FFBE0000] cfgOrgColor=[#FFBE0000] offCodeBefore=[HHHH] F=1 sigRow=4
```

三把键全等（20/20/20）、`dupCount=1`、`tableCount` 前后都是 25 ⇒ 命中判读表第一档：**页面改的那条就是导出取的那条，写侧闭环**。`colorText` 与 `cfgOrgColor` 逐字相同（`#FFBE0000`），先前担心的「`OrgColor` 写法失配导致 Add 出重复记录」实测不存在。

**同一份数据的三方交叉核对**（用户导的 `261124-1.csv` 25 条 + 贾卡1/贾卡2 位图截图 + 信号页截图）：

- CSV 25 条 = **16 条模板**（Id 21-36、`JacBasicPatternId=4`、CreateTime 2025-11-19 15:16:55、全 `jac=0`、全 8 字符）+ **9 条运行时新建**（Id=0、`JacBasicPatternId=0`、无 CreateTime、全 4 字符）⇒ 上一轮从 `selIndex` 尾号推的「存量 8 / 新建 4」在表级别坐实。
- 信号页 5 个框的字母按「最底一行 = char[0]」自下往上读，与库里串的前 4 字符**逐格对上**：色4 JB3 `HHHH`←`HHHHHHHH`、色12 JB3 `TTHH`←`TTHHHHHH`、色1 JB3 `HHHH`←`HHHHTTHH`、色1 JB4 `HTHH`←21:25 导出实测、色2 JB4 `THHH`←`THHH`。色12 与色2 的 T 都落在串的**低位**、在页面上出现在**靠下的行**，再叠上两次点击的 `sig=1` 正对应色1 JB4 从下数第二格 ⇒ 「行序自下往上」被点击坐标与字符下标**双向钉死**。
- CSV 里 `(1,jac=1)=HHHH` 与页面/日志的 `HTHH` **不矛盾，是中间态**：唯一能同时成立的时间线是 21:25 导出读到 HTHH → 22:34 点成 HHHH（CSV 必落在此窗口）→ 22:42 点回 HTHH（截图为此态）。只有当该 CSV 其实导出于 22:42 之后，才构成写丢失证据。
- 位图与页面显隐一致：贾卡1 位图用 绿(4)/白(12)/红(1) ⇒ 只有这三色有 JB3 框；贾卡2 用 黄(2)/红(1) ⇒ 只有这两色有 JB4 框；黄无 JB3 框、绿白无 JB4 框，与位图归属互不越界。

**本轮查出的新缺陷（用户裁决甲案，已修）：Hidden 空框也往 `OrgCode` 表里补记录**。那 9 条新建的构成有问题——4 条 `jac=2` 落在本机根本没有的第三把贾卡上（RDPJ6/2 双贾卡、`jacBarNum=2`），3 条（色 4/12 的 `jac=1`、色 2 的 `jac=0`）落在「该色不在这把梳的位图里」的位子上，页面上那些位子本来就是空的。算式精确吻合：**4 色 × 3 把梳槽 = 12 个键，减去模板已有的 3 条（4/12/1 的 `jac=0`）= 9 条新建**，与 CSV 里 Id=0 的 9 行一一对上（`GetOddNeedleFromColumn` 在未勾「纵列独立设置」时恒返回 2，所以三个纵列共用同一个键，不会额外增殖）。

根因链：XAML 每色卡片固定铺 9 个框（`Tag="0|0"…"2|2"`，`BasicPatternSignalWin.xaml` L243-255），`InitItems` 对不该出现的梳槽给的是 **Hidden 而非 Collapsed**（为了让「一行 = 一把贾卡」上下对齐，L165-174），而 Hidden 照样触发 `Loaded` ⇒ `SignalBox_Loaded` 末尾无条件走 `ReadOffCode → ResolveOrgCode → GetOrgCodeFromColor`，查不到就 new 一条并 `Add`。与旧页对照：旧页按 `GetJacIndexArrayByColor(color)` 只遍历该色**真正所属**的梳（`BasicPatternWinNew` L759），RT 侧两处循环上界是 `mainWin.jacBarNum` 且 `orgCodeIndex==-1` 时 `continue` 不 Add（L4197/L4237）⇒ **多建记录是新页引入的差异，不是继承**。`ReadOffCode` 原注释「只读，不改数据」是错的，已改为如实说明它会 Add。

修法（只在新页一处）：新增 `IsBoxRealized(colorIndex, jacIndex)`，判据**逐字复用** `InitItems` 点亮 `Jk1/Jk2/Jk3` 那三条（`jacIndex < jacBarNum` 且 `GetJacIndexSetByColor(color).Contains(jacIndex)`，`Jk*2/Jk*3` 本就跟着同值，故不必再按纵列号分叉），`SignalBox_Loaded` 在生成完行之后、取数之前判一次，不合格直接 return。行的生成动作刻意保留——`UpdateJacNameHeader` 要靠这些框量梳名行的纵向位置。`ReadOffCode` 的另一个调用点在点击路径（L825），Hidden 子树不参与 WPF 命中测试、点不到，故不重复设判。已存进旧工程的垃圾条目不清理，只停止增殖；导出按 `jacBarNum` 只取 `jac=0/1`，这些记录本来就不参与出片。

本轮构建：0 错误；`warning CS\d+` 命中 **80**（与上一版同数）；`BasicPatternSignalWin` 零告警；`ZKCAD.exe` **4933120 字节 / 22:57:57**（较上一版 4932608 增加 512 字节，本次产物大小确有变化）。F=2 走旧页（`MainWindow` L15318 与 L18403 按 `designRowCourse` 分流），本文件不参与 ⇒ F=2 行为逐位不变。

**待实测**：开着 F=1 工程重复「打开基本组织页 → 导出组织数据」，新建条目应从 9 条降到 2 条（只剩色 1/色 2 的 `jac=1` 两条真数据）；同时验上一轮的 .szc 复位（参数页意匠横列数与花高都应显示 2）。

**2026-11-24 23:11~23:13 实测回执（日志 `MyAppLog-3073620261124.txt`，pid 30736）——上面那条「9 条降到 2 条」的判据写错了适用条件，据实更正**：

- **.szc 复位已实测通过**：用户回执「显示为 2」⇒ 上一轮 `designRowCourse = 2` 那条改动生效，本条待实测结案。
- **跑的是含修复的二进制**：`ZKCAD.exe` 时间戳 **23:10:58**（用户在 VS 里自行重新生成过一次）、大小 4933120 与 22:57 那次构建一致，会话 23:11:03 启动、版本戳 `2.0.9824.41727`（22:34 那遍是 `40613`、21:23 那遍是 `38510`，版本按构建时间递增）⇒ 修复确实在运行的 exe 里。
- 但这一遍 `tableCount` 仍是 **25**、9 条 4 字符串仍在 ⇒ **这不是修复失效**。决定性一条是 23:12:35 那次点击的 `offCodeBefore=[HTHH]`：本会话总共只有 2 次点击（23:12:35 与 23:13:20，同一格 `sig=1`，HTHH→HHHH→HTHH），若那 9 条是本次进页面才新建的，缺省串必为全 `H`（`GetDefaultOffCodeAndLayout` 用 `new string('H', jacSignalRow)`），首次点击前就该读到 `HHHH`；它已经是 `HTHH` ⇒ **这条记录是 23:11:08 开档时从 .zkp 读进来的，9 条垃圾早已持久化在文件里**。
- 由此推出本条的适用边界：**垃圾一旦落进 .zkp，四键就已存在，`GetOrgCodeFromColor` 直接命中、无论有没有 `IsBoxRealized` 都不会再 Add，计数恒为 25 ⇒ 该工程无法观测本修复的效果**（判据只在"键不存在"时才有作用面）。我上一轮把「9→2」写成通用判据是错的。
- 正确的验法：**新建**一个 2*4 双贾卡 F=1 工程（表里没有历史垃圾）→ 记下进基本组织页之前的条数 N → 进页面 → 看条数：`N+2` 为生效，`N+9` 为未生效。〔⚠ 本节里「9 条垃圾早已持久化在 .zkp 里」与其推出的「该工程无法观测本修复」两条，已被下面 23:24 那遍否证，保留原文只为留痕。〕

**2026-11-24 23:24~23:29 实测回执（pid 28922，`MyAppLog-289220261124.txt`）：判据实测生效，同时否证了上一节的解释**：

- 用户没有新建工程，**还是打开同一个 `261124-一个一横列-RDPJ6-2.zkp`**（23:24:39）。三次点击 + 一次导出，`tableCount` **恒为 18**，新建两条落在 `fourKey=16`（color=1 jac=1）与 `fourKey=17`（color=2 jac=1），且首次点击前读到的是缺省串 `HHHH` ⇒ **表在开档后是 16 条，页面只补了 2 条**。
- 上一节「垃圾已存进 .zkp」被这条数据否证：`Get-ChildItem` 显示该 .zkp 的 `LastWriteTime = 2026-11-24 8:47:14`，**全天四遍测试（21:23 / 22:34 / 23:11 / 23:24）一次都没写过它**（唯一的新产物是 23:27:36 另存的 `...-RDPJ6-2-2.zkp`）。同一个从未变动的文件，23:11 那遍得到 25、23:24 这遍得到 16 ⇒ 开档后的条数不是由这个文件决定的，上一节的因果不成立。
- **未解（诚实登记）**：23:11 那遍（pid 30736，exe 版本戳 `41727`＝23:10:54 构建，与 23:24 这遍是同一个二进制）为什么 `tableCount=25`、且首次点击前就是 `HTHH`。修复版 exe 在本花型上最多只能新建 2 条，9 条超出上限 ⇒ 只可能是「开档时表里就有 25」，而那 25 的来源既不是 .zkp（mtime 否证），手上也没有其它持久化介质（本机 SQLite / 自动存档）的取数。要定它，得在进页面处补一条「进页面前 Count / 进页面后 Count」的埋点，直接量本次新建了几条，不再靠 `offCodeBefore` 反推。
  〔**23:38 更正本条的否证依据**：用 .zkp 的 mtime 去否证「载入说」本身也不牢——`MainWindow` L11854-11876 有一条**独立于 .zkp 的 OrgCode 落库路径**（`_db.Updateable(jacBasicPatternInfo)` + 按 `JacBasicPatternId` 查回 `_db.Queryable<OrgCodeConfigData>()` 逐条 `Insertable/Updateable`，且 L11901 有 `if (config.ColorIndex == 0) continue;` 的特判），配置项 `BaseDb` 藏在 `config.data` 里而该文件是 SLM AES 密文（`ConfigHelper` L42-45、L140），静态读不出连接串，仓里另挂了 MySql.Data —— 所以「.zkp 没被写过」推不出「表内容没变」。**25 的来源两种假设（本次新建 / 库中载入）目前都还活着**，只能靠埋点判。〕
- **23:38 已加埋点（两处，都在新页文件内，F=2 走旧页不受影响）**：
  1. 构造函数内、三个复选框回填之后且 `InitItems()` 之前一条 `page enter`：`tableCount`（建前）/ `jacBarNum` / `stdColors` / `dicCount` / `F` / `sigRow` / `oddIndep` / `threeWs` / `gates`。`gates` 把 `IsBoxRealized` 的两道闸逐色摊开成 `c{色号}{ARGB raw=原始集合 set=归一后 real=过闸剩下}`，`real` 里出现几个元素就该建几条（减去已存在的）。位置刻意卡在 `InitItems` 前——再晚就量不到建前条数，再早 `_oddEvenIndependent` 还没回填会读成假的 false。
  2. 既有的 `Window_ContentRendered`（XAML L9 已挂）末尾一条 `page rendered`：`tableCount` / `created`（＝建后−建前，纯实测无推断）/ `id0`（`Id==0` 即从未提交入库的条数）/ `rows` 逐条摊开 `#索引 c色号 j梳 o针别 L串长 [串]`。
  配套新增一个私有字段 `_probeCountBefore`（初值 -2，用来区分"埋点没跑到"与"跑到但表是空的"）。
- **判读表**（下一遍跑批照此读）：
  - `page enter tableCount=16` + `created=2` ⇒ 修复正常，23:11 的 25 属载入，问题转为「库里为何存着垃圾」。
  - `page enter tableCount=25` 且 `created=0` ⇒ **25 是载入的**，与埋点无关；再看 `rows` 里 `j2` 那几条的 `L` 与 `id0`：若 `id0 < 9` 说明部分垃圾已提交进 `BaseDb`，需要另开一条清理路径（用户此前裁决是「不清理历史」，届时再问是否改口）。
  - `created=9` ⇒ 判据真失效，`gates` 段直接指出是哪道闸没拦：`real` 含 `2` ⇒ `jacBarNum` 不是 2（机型把数取数有问题）；四色的 `real` 都含 `1` ⇒ `DicColors` 认为绿/白也在贾卡2 上，即色-梳归属口径与位图截图不符。
  - `page enter tableCount=-1` ⇒ `jacBasicPatternInfo` 为 null，页面是在没有工程的状态下被打开的。
  - `page rendered` 出现第二条且 `created=0` ⇒ 只是 `ContentRendered` 被多次触发（主窗口那边遇到过嵌套消息循环提前泵出），认第一条。
- 本轮构建（埋点版）：**0 错误**；`warning CS\d+` 命中 **80**（与上一版同数，本轮埋点自身零告警）；`ZKCAD.exe` **4935168 字节 / 23:38:19**（较上版 4933120 增 2048，改动确实进产物）。两条埋点同前缀 `[orgcode-probe]`，与已有的 `write` / `export read` 两处一起，判完四处置零、重新构建、复核源码零残留。
- **恰好 2 条的机制**（代码 + 日志双向对上）：页面每色卡片固定铺 9 个框（3 梳槽 × 3 纵列），4 色共 12 个「色 × 梳槽」候选键，`IsBoxRealized` 两道闸逐个筛：
  1. `jacIndex < mainWin.jacBarNum`（L460-461）：本机只有 2 把贾卡 ⇒ 全部 4 个 `jac=2`（Jk3）键一刀切掉，剩 8；
  2. `GetJacIndexSetByColor(color).Contains(jacIndex)`（L464，取 `DicColors[color]`，逐字照搬旧页 L680-691）：该色必须真的出现在这把梳的位图里。贾卡1 位图含 色1/色4/色12（**不含黄色 2**），贾卡2 位图含 色1/色2 ⇒ 合格键只有 `(1,0)(4,0)(12,0)(1,1)(2,1)` 共 5 个；
  3. 5 个合格键里 `(1,0)(4,0)(12,0)` 三条已是模板记录（16 条模板全为 `jac=0`，含色 1/4/12 的 Jk1，**不含色 2**），`GetOrgCodeFromColor` 命中不再 Add ⇒ 真正需要新建的只剩 `(1,1)`、`(2,1)` = **2 条**，与 `fourKey=16/17`、总数 18 完全吻合。
- 对照组：同花型在**无判据**的 exe 上跑（21:25 导出、22:34 那遍，版本戳 `38510`/`40613` 都早于 22:57 的修复构建）建的是 9 条 = 12 候选键 − 3 条已存在的模板，包含 4 条 `jac=2` —— 正是上面第 1 道闸该拦住的那批。
- 顺带一条环境取证教训：本轮先用 `Select-String` 扫 `IsBoxRealized` 得到**零命中**，几乎误判成"改动被回滚了"；改用 IDE 侧搜索即命中（L457/L739）。原因是本机 DRM 透明加密让外部进程把近期落盘的 .cs 读成密文——**在这个仓库里，"外部工具 grep 零命中"不能当作"代码不存在"的证据**。
- 曾试过直接从文件取证，此路不通：`.zkp` 是 ZIP（头 `50 4B 03 04`，含 `process.bin` 17776 字节 + `config.bin` 48 字节），但条目通用标志位 `09 08` 的 bit0=1（**加密**）、压缩方法 `63 00`=99（**Deflate64**），`.NET` 的 `ZipFile` 直接抛「存档条目是使用不受支持的压缩方法压缩的」，`process.bin` 读不出来 ⇒ 上述结论完全建立在日志的 `offCodeBefore` 上，不依赖文件解析。
- 已存进 .zkp 的那 4 条 `jac=2` 垃圾按上一轮裁决**不清理**（只停止增殖）；它们不参与导出，但会随文件一直带着。

**埋点清除记录（2026-11-25 23:52，用户裁决「清掉」）**：四处 `[orgcode-probe]`（`write` / `export read` / `page enter` / `page rendered`）连同配套物一并删除——`BasicPatternSignalWin` 的 `_probeCountBefore` 字段、构造函数内 `InitItems` 之前的整块 region、`Window_ContentRendered` 末尾的整块 region、`CycleSignalCell` 内 `int total` 之后的整块 region（局部 `oddNeedle` 保留，写回路径在用，只把注释里的"取证埋点"字样改掉），以及该文件专为埋点补的 `using Serilog;`；`FileRWProcess.MakeBinFromimgIndexData` 的 `orgProbeSeen` 声明与 `export read` 输出（`selOrgCodeIndex` 保留，`OrgCode[selOrgCodeIndex]` 在用）。复核用 IDE 侧搜索 `orgcode-probe|orgProbeSeen|_probeCountBefore` 限定 `*.cs/*.xaml` → **0 命中**（本机 DRM 让外部 `Select-String` 不可信，见上面那条环境取证教训）。构建 `/t:Rebuild Debug|x64`：**0 错误 / 80 告警**（与基线同数；两个被改文件里只剩既有 `FileRWProcess.cs(2727) CS0219 jac_wid` × 两趟，`BasicPatternSignalWin` 零告警）；`ZKCAD.exe` **4931072 字节 / 23:52:14**，较埋点版 4935168 **减 4096**（删码确实进产物的方向性证据）；临时日志 `build_r23.log` 已删并复核 0 残留。**遗留**：23:11 那遍 `tableCount=25` 因此未判定，已登记 §10 第 8 条。

上一轮（`[orgcode-probe]` 埋点版，21:17）构建：0 错误；`warning CS\d+` 命中 **80**（＝40 条唯一 × 两趟：`WarpKnittingCAD.csproj` 与 `WarpKnittingCAD_*_wpftmp.csproj`），比前几轮的 84 **少 2 条/趟**，差值来源未查明——已核的是本轮埋点自身零警告、两个被改文件里只剩一条既有 `CS0219`（`FileRWProcess` L2728 `jac_wid`），方向是"变少"而非新增回归。`ZKCAD.exe` 4932608 字节 / 21:17:48。

取证埋点（`UpdatebasicHeights()` 下方那条 `Log.Information("[designRowCourse] open .zkp: …curF={5}…")`）**继续留着**，但注释已更正——原先写的「本轮 F 不持久化、也无法从文件反推」在落盘之后就是错的。现在它的作用是核对 `curF` 与 `derivedBmpRows` 是否自洽（F=2 行数 = 花高/2，F=1 行数 = 花高），一旦意匠图再不显示，可直接判断是不是 F 与文件对不上。

第九～十一轮为「效应不实时更新 / 仿真数据不对」加的 `[refresh-probe]` 系列埋点（`effect-rebuild enter`、`effect-rebuild gate`、`effect-rebuild done`、`partialUpdate 早退`、`partialUpdate 增量`（含 `dbgProbe`/`dbgFound` 局部）、`GetOffset 串长不足`（含 `dbgRawLen`/`dbgNeed`）、`DrawColumnConect 偏移表不足`、`sim2d col0`、`mouseup-draw`、`mouseup-tail gate`、`paint-commit`）**已于第十二轮整段删除**，复核 `grep refresh-probe` 在源码里零命中（`取证埋点` 四字只剩上面那条常驻日志自己的注释）；删除时逐处保留了业务判据（`effDrawingTool` 兜底、`st.ScaleX < 3` 闸门、`partialUpdate` 早退分支均原样在位），构建 0 错误 / 84 警告行、产物 4930560 字节 / 23:28:42。

## 10. 范围边界与已知不闭环

| 本轮做 | 本轮不做 |
|---|---|
| `designRowCourse` 字段 + §4 的 18 处替换 + 注释同步 | 导入/导出任何代码（`.sjk` / `.szc` / `.mc` / `.zk` / KMO / EL 的读写、`rowHeight`、位宽） |
| 新建页 ComboBox + 奇偶校验放开 + 资源键 | 机型表 / 机型参数页 / 机型或模板级持久化 |
| `scaleRatio` 用 F；标尺零改动 | ~~F 的重开反推（只留埋点）~~ → **F 已随 `.zkp` 落盘并在开档复位（§9）** |
| `BasicPatternSignalWin` 新页 + 两处入口分派 | ~~单横列 OffCode 的下游解析与导出~~ → **串长定档为 `jacOutRow`（与 F=2 同长），下游一行不用改（§8.4）** |

已知不闭环（属 D7 范围内的必然结果，非遗漏）：

1. ~~F=1 存出的**单字符** `OffCode` 会被现有按 pair 步进 2 的 `DowithCombString` 误读~~ —— 2026-11-23 口径定档后此条撤销：F=1 与 F=2 的 `OffCode` 同长同语义，区别只在信号页怎么分组显示与成组改，`DowithCombString` 与 `GetBytesListFromStrOffCode` 原样可用。**2026-11-24 实测更正**：「同长」不成立——当日崩溃样本的日志与代码共同证明 F=1 库里 `OffCode` 串长＝`jacSignalRow`（2\*4 为 4 字符，非 8），故凡按固定长度处理 `OffCode` 的下游（`ReorderString` 只认 8）都要单独核，不能假定与 F=2 同长；「`GetBytesListFromStrOffCode` 原样可用」这半条经反射实测成立（只要横列数实参一并折算为 `jacSignalRow`）。
2. F=1 工程能否导出、能否进 2D/3D 仿真，**尚无一例真机样本验证**（静态口径已对齐，但按铁律不作断言）；**2026-11-24 更新**：2D 平面仿真已有实测回执可用；导出侧拿到第一例样本——2\*4 双贾卡 F=1 工程导 .szc **必崩**（`ReorderString` 只认 8 字符，见 §9.2.5），1\*2 / 1\*4 / 2\*2 与 KMO 路径仍无一例样本；
3. 垫纱数码表行数在 F=1 下会变（§4 第 13 处），其与 `lappingTargetUnits`（针床语义）的组合表现需实测确认。
4. `.zk`（`WriteZKToJson`）未写 `DesignRowCourse` 键：`.zk` 是对外工艺文件，动它与「导出产物不变」冲突，需单独定档。
5. **`.zk` / `.kmo` 两条导出链的横列数实参未随 F 折算（2026-11-24 静态查得，用户裁决暂不改）**：由「表里还有 8 字符的串，是不是该限制一下」这条追问查出。`GetBytesListFromStrOffCode` 有**两个同名实现**——仓内 `FileRWProcess` L1885（`for (i < jacOutRow) offCode[i]`，短串**当场抛**）与 dll `RWFile` 版（短串**返回 null 不抛**、长串**静默取前 N**）。已折算的只有 `.szc`：L1116 `jacExportRow = mainWin.jacSignalRow` → L1130/L1136 → L1641。未折算的两处都把**基准** `jacOutRow` 传给同一个 `GetJac16radix`：`.zk` 在 L478-479（`mainWin.totalBmpHeight * mainWin.jacOutRow` + 实参），`.kmo` 在 L2413 `snapJacOutRow = mainWin.jacOutRow` → L2490/L2498。`GetJac16radix` 内部 L2746/L2791 按 8 取数 ⇒ F=1 下库里 8 字符**存量串整串被吃**（后 4 位死数据进产物）、4 字符**新建串返回 null**（`bytesOffset_list.Add(null)`）；且两处 `rowHeight = totalBmpHeight × 基准`，而 F=1 的 `totalBmpHeight` 就是花高本身 ⇒ 产物行数比 F=2 **翻倍**，破掉「导出规模恒等」。
   **证据等级**：全部为静态取证（行号可查），**我方导出的 .zk/.kmo 运行时零样本**。按铁律「无数据不下对策」，用户 2026-11-24 裁决：**等真导一次 `.zk` 或 `.kmo` 拿到产物再定**。同时明确否决「把库里 8 字符截成 4」这种限制法：既丢信息（后 4 位在 F 切回 2 时会复活，而仓内无 F 切换的串长迁移逻辑，`ExtendOffcode` 只是现成原语未接），又把「用死数据」变成「没数据」，反而让未折算入口更难暴露。
   **取数指引**：F=1 工程分别导 `.zk` 与 `.kmo`，比对文件行数与 F=2 同花型产物（应恒等，若翻倍即坐实本条）。
   **2026-11-25 第一例 .kmo 样本解析（`越南BH\99RM0789-0 C_3.kmo`，74414 字节，MD5 `5500C697BD1502FE75DF09F762322EE7`）——但它不是我们的产物，不能顶替上面那条**：ZIP 明文（头 `50 4B 03 04`、method 8），含 `keys.xml`(151) / `msr_el.xml`(439，密文) / `msr_jac.xml`(4416678)。根节点写明 `ProviderSoftware="EAT DesignScope Raschel 2024.24.64.91"`、`Provider=" / EAT-CM3-7803461"`、`Provided_on="12.11.2026"`、`musterName="99RM0789-0 FFC"`、`maschinenName="RDPJ_6/2"`、`feinheit="24"`、`mc_breite_zoll="276"`、`formatVersion="1.3"` ⇒ **第三方（EAT）出片，导入侧样本**。实测数值：`breite=6624`（＝276 英寸 × E24 整机针数，非花宽）、`laenge=4000`、`zeilenlaenge=828`（＝ceil(6624/8) 精确）、base64 **4,416,000 字符 → 解码 3,312,000 字节 ＝ 4000 × 828，diff=0 无冗余无缺失**。结构上最值得记的一条：**4000 行里每相邻两行完全相同（(2k,2k+1) 全等 2000/2000，逐行 setbits 6624,6624,4770,4770,4918,4918…），有效横列只有 2000 行，且 4000 行仅 626 种不同行、1..16 内无纵向周期** ⇒ 这份"一格一横列"的外部文件在数据侧是**每横列占 2 行**的行距，与 §10 第 5 条担心的"我们导出时翻倍"是两回事（它是入片口径，不是出片缺陷）。`keys.xml` 带 `MSR_EL MD5` + `STEMPEL` + `CRYPT="ALGO_1"`，`msr_el.xml` 为密文，故 EL（链块）侧无法静态解析。
   **2026-11-26 追加：EAT 打开该文件后给出的两张位图（`99RM0789-0 C_3\*.bmp`，各 9,936,054 字节）实测——判不了高度语义，只否证了一条倾向**。两张均为 **3312 × 1000 / 24bpp / BI_RGB**（`54 + 9936×1000` 逐字节吻合，行无填充），内容不同（MD5 `1A7AA80FA02C9461C68D7DC9486D4BAF` 与 `7ADA6DC2830C916E3DFC74EAC200FA56`），主色一张 `#24B265` 绿、一张 `#D64848` 红，另有 `#FFFF65` 黄与白 / `#EAA130` 橙。**显示侧没有"每行写两遍"**（distinct rows 360 / 636，`(2k,2k+1)` 全等仅 50/500 与 48/500，band 长度几乎全为 1），顶部数行纯背景。**但它们不是 `msr_jac` 位矩阵的逐像素渲染**：把解码出的 4000×828 位矩阵按候选映射 `y→r = y / 2y / 2y+1 / 4y+0..3` × 平面 `[0..3311]` 与 `[3312..6623]` 全试，**exact 命中全为 0、mad≈2900**（矩阵每行置位 ~72%，位图每行非背景像素 avg 仅 200/3312 ≈ 6%）。⇒ 宽度 3312 恰等于「每把贾卡的花宽 6624/2」只是数值巧合级吻合，**不能据此判定 `laenge=4000` 该除 `needleBedNum`（EL 段）还是除 `jacOutRow`（Jac 段）**；本轮曾据这两张图偏向某一段的说法无数据支撑，撤回。要定它仍需 EAT 的**意匠图视图**（1 像素 = 1 针那种）或我方导出件被 EAT 回读的对照。
   **2026-11-26 用户给出地面真值：EAT 是按「2\*2 的信号」解析这份 kmo 的**（即每意匠行 4 矩阵行，而非本机机型档位 2\*4 的 8 行）⇒ 三条算术一次闭合：**4000 ÷ 2（实测每横列占 2 行，`(2k,2k+1)` 全等 2000/2000）＝ 横列 2000 ＝ 花高**；**2000 ÷ 2（F=2，每意匠行 2 横列）＝ 意匠行 1000 ＝ 位图行数**；EAT 位图实测高度正是 **1000** ✓（其中"每横列 2 行"最可能是双针床前/后床各占一行，未证）。据此**判给 EL 段**：`GetKMOELFile` 的 `elRowHeight / needleBedNum = 4000/2 = 2000`（花高）+ `BmpRowsOf → 1000`（位图）与 EAT 逐位吻合；而 `GetKMOJacFile` 的 `rowHeight / jacOutRow = 4000/8 = 500`、花高 1000，**把这份文件腰斩一半**，且 `MainWindow` L13087「Jac 静默覆盖 EL」把对的 EL 结果盖掉 ⇒ 打开这类 EAT 入片后，我方拿到的行数只有实际的一半。**只登记，不下对策**：Jac 段的除数来自机型表档位（RDPJ_6/2 被定成 2\*4 / `jacOutRow=8`），文件的真实行距却由**出片方**决定，两者不必然相等；直接把除数改成 4 会连带改坏"按我方 2\*4 口径出的片"那条路，要动必须先拿到一枚**我方导出 `.kmo` 被 EAT 回读**的对照（即本条一直缺的那枚样本）。另注：本条与 §10 第 7 条的档位修复是两件独立的事，那次改动只影响取哪个模板（链块串），不碰这里的除数。
   **2026-11-26 追问「读 kmo 时怎么判断该按 2\*4 还是 2\*2」——实测答案：文件里没有任何档位声明。** 把 `msr_jac.xml` 全部节点摊开（`data` 除外）只有这些：`PROCADJACQUARDMUSTER(formatVersion=1.3, musterName="99RM0789-0 FFC", maschinenName="RDPJ_6/2", musterDatum=22.03.2026, feinheit=24, Provider=" / EAT-CM3-7803461", Provided_on=12.11.2026, ProviderSoftware="EAT DesignScope Raschel 2024.24.64.91", mc_breite_zoll=276)` / `BREITENAUFBAU(AnzahlTeilRapporte=1, Formel="a")` + `TEILRAPPORT(breite=6624)` / `LAENGENAUFBAU(AnzahlTeilRapporte=1, Formel="a")` + `TEILRAPPORT(laenge=4000)` / `JACQUARDMATRIZEN(anzahlMatrizen=1)` / `JACQUARDMASCHINENMATRIX(breite=6624, laenge=4000, zeilenlaenge=828, anzahlBarren=1, RT=0, anzahlGrundnadeln=1, encoding=BASE64, data=…)`。关键：**`anzahlBarren` 与 `anzahlGrundnadeln` 都是 1，与我方写侧 `FileRWProcess` L2508/L2510（及 L2522/L2524）硬编码的常量逐字相同，而那两行的注释就是「Barren数量 未知 / Grundnadeln数量 未知」** ⇒ 这两个字段在两个方向的实现里都不承载档位信息，**判据不存在**。`msr_el.xml` 侧本可反推（梳栉数 + 每梳 KG 条目数＝横列数，见第 6 点），但该文件 `barrenzahl=0`、`combType.Count=0`，这条路对这份片子也是断的。⇒ 现行代码唯一的档位来源就是**机型表**：`GetMachine("RDPJ_6/2")` → `NeedleBedNum=2 / JacBarNum=2` → `SetJacOutRow` 的 DNB+jacBar 1/2/3 分支 → `jacOutRow=8`（2\*4），文件本身完全不参与。**换算闭合（本轮新证）**：若 `jacOutRow` 取 4（2\*2），现有 Jac 段式子 `4000/4 = 1000` 位图行、`×F(2) = 2000` 花高，**与 EAT 实测的 3312×1000 位图逐位吻合**；取 8 就正好给一半 ⇒ 错配点不在除法式子，在「双针床 + 有贾卡梳 ⇒ jacOutRow=8」这条机型档位推断（`JacBarNum=2` 把梳数当档位数用）。**待用户确认**：RDPJ_6/2 这台机器在 EAT 侧是否本就配成 2\*2；若是，该动的是机型表记录，而不是 `GetKMOJacFile` 的除数。
6. **`OrgCode` 的库侧只有「默认模板」一个入口，但那条入口是可被写脏的（2026-11-24 查得，回答用户「OrgCode 在数据库中读到的是不是都是模板数据」）**：
   - **读侧**：所有开档路径（`.zkp` L12529、`.szc` L13298、`.zk` L13623、`FileRWProcess` L1958/L2288）一律 `jacBasicPatternInfo = GetDefaultTemplate()`，其查询是 `Queryable<JacBasicPatternData>().Includes(a => a.OrgCode).Where(a => a.Id >= 1 && a.Id <= 4)`（网布/提点走 Id 5-8），L12013 注释明确「1\*2、1\*4、2\*2、2\*4 为默认模板，**不可删除或改变 Id**」⇒ **开档读到的 `OrgCode` 全是模板子表行**（CSV 那 16 条 `JacBasicPatternId=4`、Id 21-36、CreateTime 2025-11-19 即此路径；2\*4 → `selectedLayoutType=3` → `ElementAtOrDefault(3)` → 模板 Id 4 对得上）。按机型查库的 `InitBasicPatternInfo`（L11930-11933，条件 `MachineName + PatternModel + SelectedLayoutType`，**不限 Id 1-4**）**只有一个调用点：`NewCreateWindow` L409 新建工程**；开档处那行 `//jacBasicPatternInfo = InitBasicPatternInfo(machine);`（L12867）已注释。**推论**：上一轮我说「新建工程表里没有历史垃圾、是干净对照」并不牢——新建走的是另一条查询，若库里存在该机型自有的行，它带的 `OrgCode` 就不是模板数据。
   - **写侧唯一能把非模板数据塞进模板的入口**：`SaveBasicPatternToTemplate()`（L11850-11877，只有旧页 L4443 调）。它的匹配条件是 `existingConfigs.FirstOrDefault(a => a.Id == config.Id)`，而运行时新建的记录 `Id==0`、库里既有行 Id 是 21-36 ⇒ **必然落到 else**：`InitEntityWithId()` 赋新 Id、`JacBasicPatternId = jacBasicPatternInfo.Id`（＝模板 Id）后 `Insertable` ⇒ 点一次「保存模板」，Hidden 框建的垃圾就**永久进模板子表**，此后**所有工程**开档都会带出来（`if (config.ColorIndex == 0) continue;` 只挡得住色号 0 那一条，本例垃圾色号 1/2/4/12 一条都挡不住）。`SaveAsBasicPatternToTemplate`（L11891）同理，只是 `InitEntityWithId()` 先给了模板实体一个新 Id，落成新模板。
   - **连带关系**：`GetDefaultTemplate()` 返回的实体就是全局 `mainWin.jacBasicPatternInfo` 本身，新页 `ResolveOrgCode` Add 进去的行直接挂在模板实体上。F=1 的新页自身没有保存模板入口（`btnApply` 是空实现），但**把 F 切回 2 打开旧页再点一次「保存模板」，就会把 F=1 期间建的垃圾写进模板** —— 这是跨 F、跨工程的扩散路径，比单工程内的脏数据严重。
   - **但它解释不了 23:11 的 25**：模板是全局共享的，若已被写脏，23:24 那遍也应读到 25 而非 16。⇒ 只登记机制，不作为 25 的结论；实测靠 `page rendered` 的 `i{Id}` 段（本轮已给 `rows` 补上每条记录的 Id：库行 `Id>0`、当场建的行 `Id==0`，配合 `id0=` 计数一刀切开）。
   - **证据等级**：读侧与写侧全部为静态取证（行号可查、查询条件原文摘录），**库内实际内容零样本**——`BaseDb` 连接串在 SLM AES 密文的 `config.data` 里（`ConfigHelper` L42-45、L140），静态读不出，无法直连核对模板 4 的子表到底有几行。要定它只有两条路：等埋点日志的 `i{Id}`，或在「模板」下拉/旧页保存流程上再设埋点。
7. **2026-11-25 实测：直接打开上面那份 EAT `.kmo` 后开基本组织页 = 空白，旧页构造中途抛异常（与 F=1 改动无关，属 `.kmo` 导入既有缺口）**。日志 `MyAppLog-4308820261125.txt`（pid 43088，exe 4935168 / 20:29:16，版本戳 36877＝当日秒/2＝20:29:14 构建）：
   - 20:30:36 `KMO EL 无横移数据 … combType.Count=0 nd_Data.Count=0 numOfComb(BARREN/@barrenzahl)=0 machine=RDPJ_6/2 elRowHeight=4000`，随后 5 行 `KMO EL/Jac 不一致`（totalBmpHeight EL=1000 Jac=500、newPtnHeight EL=2000 Jac=1000、basicWidths EL=6624 Jac=3312、basicHeights EL=1000 Jac=500、expressList）。上游成因即第 5 条末段：`msr_el.xml` 是 EAT 密文（`keys.xml` 带 `CRYPT="ALGO_1"`），链块/梳栉侧解不出东西。
   - 20:32:37 / 20:33:34 / 20:34:24 三连 `基本组织页初始化失败 … KeyNotFoundException: 给定关键字不在字典中`，栈：`BasicPatternWinNew.DowithCombString` L1961 ← `InitGuiTwo` ← `InitGui` L833 ← `..ctor` L265，被 L269-276 的 catch 记日志并弹 `ErrImport` 框 ⇒ **InitGui 夭折，页面呈现为无数据**（这就是用户「看不到数据」的直接原因）。
   - **抛的算术**：`partDictionary` 由 `combString`（= `JB11/JB12/JB21/JB22.Text`，其值在 `GetJB_ELText` L346-400 由 `mainWin.combPaths` 驱动、取 `mainWin.jacBasicPatternInfo.JB11` 等模板字段；XAML 缺省 `Text=""`，见 `BasicPatternWinNew.xaml` L339/L363）按 `/` 切段生成；循环 `for (i=0;i<offCodeResult.Length;i+=2)` 要 `offCodeResult.Length/2` 个键。本例 Jac 侧 `4000/8=500` ⇒ `jacOutRow=8` ⇒ L1938（`jacOutRow==2`）与 L1948（`jacOutRow==4`）两个扩展分支都不进 ⇒ offCode 保持模板 8 字符＝**需要 4 段链块串**，段数不足即抛（空串只给 1 个键，`i/2=1` 就炸）。
   - **为什么开的是旧页**：`.kmo` 导入路径全程不碰 `designRowCourse`（全仓仅 .zkp L12476 `ReadDesignRowCourse`、.szc L13361 复位为 2 两处赋值），新进程缺省 2 ⇒ MainWindow L15318 路由走 `else new BasicPatternWinNew`。**即这份"一格一横列"的文件并不是按 F=1 打开的**，与第 4/5 条「对外工艺文件不带 F」同源。
   - **仍缺的数据**：抛那一刻的 `mainWin.combPaths.Count` 与 `jacBasicPatternInfo.JB11` 原文（二者之一段数不足即为抛的直接触发点），日志未打。取数方式：在旧页调用 `DowithCombString` 之前加只读埋点打这两个串。
   - **2026-11-25 追加实证，机制闭合（用户解密 `msr_el.xml` 截图 + 现场查看链块）**：EL 侧**不是解不开**，文件自己声明 `<BARREN barrenzahl="0"/>`（`musterLaenge="4000"` 与我们读到的 `elRowHeight=4000` 对上，说明 `RWFile.ReadKMOELFile` 解析成功），且 `GetKMOELFile` 返回非 null（否则走不到 L12920 那条日志）。真正的成因是 **`.kmo` 导入链的先后顺序倒置**：`FileRWProcess.GetKMOELFile` **L2288 先 `jacBasicPatternInfo = GetDefaultTemplate()`**，而 `GetDefaultTemplate()` 的选取条件实证为**纯按 `selectedLayoutType`**（MainWindow L12020-12027 `0=>ElementAtOrDefault(0) … 3=>…(3)`）；**L2297 才 `SetJacOutRow(needleBedNum, jacBarNum)`** 把档位定成 2\*4（L2377-2379），其 L2384-2385 只把 `SelectedLayoutType` 字段回写实体、**不重取模板**。新进程 `selectedLayoutType` 缺省 0 ⇒ 取到 **1\*2 模板**，其 JB 链块串**用户实测为空**；空串经 `"".TrimEnd('/').Split('/')` 只产 1 个键，而 offCode 按 `jacOutRow=8` 是 4 pair ⇒ `partDictionary[1]` KeyNotFound。
   - **为什么这坑一直没被发现**：1\*2 工程 offCode 2 字符＝1 pair，空链块串恰好给 1 个键 ⇒ 不抛；正常 2\*4 工程取 Id 4 模板（4 段）⇒ 不抛。只有 `.kmo` 的倒序会「拿 1\*2 的空链块串去过 2\*4 的 4 pair」。其余三条开档路径都是**先按文件定档位、再取模板**（.zkp L12479-12501→L12529、.zk L13533-13551→L13623、.szc L13298 前已设），故不受影响。
   - **修法（2026-11-25 23:33 已实施，用户裁决「改」）**：`FileRWProcess.GetKMOELFile` 内把 `SetJacOutRow(needleBedNum, jacBarNum)` 提到 `GetDefaultTemplate()` **之前**（连带把 `needleBedNum/jacBarNum` 两行赋值一起上移，`horDensity/verDensity/halfType` 一并），并在取到模板后补一行 `jacBasicPatternInfo.SelectedLayoutType = (int)selectedLayoutType` —— 原顺序里该字段是由 `SetJacOutRow` L2384-2385 在模板取好之后回写的，对调后模板行自带值未必等于本次档位，显式补齐以保持末态逐位不变。旧页 `BasicPatternWinNew` 一行未动。构建：MSBuild Rebuild / Debug|x64，**0 错误 / 80 告警**（与基线同），`ZKCAD.exe` 4935168 字节 / 23:33:17（大小未变、mtime 已新，Rebuild 全量重编）。
   - **实测口径**：正向——新进程**直接**打开这份 `99RM0789-0 C_3.kmo` 进基本组织页，应不再弹「文件导入失败」、链块框有 4 段值；反向——同进程再开一个正常 2\*4 的 `.zkp`，页面与导出应与改动前一致。注意页面上出现的链块是**机型档位模板（Id 4）的默认值**，不是文件给的（该文件 `barrenzahl="0"` 本就没有横移与链块数据）。
   - **2026-11-25 23:40 正向实测通过（pid 53016，`MyAppLog-5301620261125.txt`，exe 版本戳 `42454`＝23:35:08 构建、含本次改动）**：同一份 `.kmo`、同样 `combType.Count=0 / barrenzahl=0 / elRowHeight=4000`、同样 5 行 `KMO EL/Jac 不一致`，但全日志 **零 `基本组织页初始化失败`、零 ERR**，用户回执「打开基本组织 成功获取贾卡信号」⇒ 顺序对调命中，旧页不再中途抛。同一份日志里 **`[orgcode-probe]` 零行**（当时埋点还在）⇒ 这次进的是**旧页**，即 `.kmo` 仍不带 F、`designRowCourse` 用进程现值（缺省 2），与第 4/5 条同源，本轮未动。反向（同进程再开正常 2\*4 `.zkp`）**未跑**，暂无回归证据。
8. **2026-11-25 23:52 四处 `[orgcode-probe]` 埋点全部清除（用户裁决「清掉」）**，随之 §9.3 的 `page enter` / `page rendered` 判读表作废：**23:11 那遍 `tableCount=25` 至今未判定**——本来能用 `created`（建后−建前，纯实测）与 `id0`（`Id==0` 即本次新建）一刀切开「本次建的」与「库里载入的」，没取到数就撤了。此项按「已知不闭环」登记，不影响任何已定结论（`IsBoxRealized` 判据生效另有 23:24 那遍 `fourKey=16/17`、总数 18 的实证）。日后重查按同一四处位置重加埋点即可（构造函数 `InitItems` 前 / `Window_ContentRendered` 末尾 / `CycleSignalCell` 的 `int total` 后 / `MakeBinFromimgIndexData` 取到 `orgCodeConfig` 后）。

9. **2026-11-26 OpenFile 页新增「意匠横列数」下拉（用户指令：「先在 openfile 页面 新增『意匠横列数』下拉（1 / 2），与新建工艺页的 comboDesignRowCourse 同款」）**：
   - **UI**：`OpenFile.xaml` 内那张两列栅格加第三行（新增一条 `RowDefinition Height="Auto"`），左列 `designRowCoursePanel`（`Label` 用资源键 `DesignRowCourse` + `ComboBox x:Name="comboDesignRowCourse"`，两项 `1`/`2`、`SelectedIndex="1"`），右列 `lblRowCourseHint` 只读提示 —— 与 `NewCreateWindow.xaml` L109-116 逐项同款；资源键 `DesignRowCourse` / `RowCourseHintOne` / `RowCourseHintTwo` 双语早已存在（`Language\Chinese.xaml` L181-183、`English.xaml` L181-183），本轮**未新增任何文案键**。仍是独立下拉，不并入「意匠信息」，理由同 `NewCreateWindow.xaml` L107 注释（`jacFabricInfo` 全仓被 switch/Contains 解析）。
   - **只在 `.kmo` 生效（本轮的收口边界）**：构造函数里非 `.kmo` 把下拉与提示一起 `Collapsed`，`btnOK_Click` 里也只有 `mainWin.extension == ".kmo"` 才写 `mainWin.designRowCourse`。这是刻意划界，不是遗漏——`.zkp` 的 F 由文件读（`MainWindow` L12476）、平铺工艺文件恒复位 2（L13361，§10 第 6 点的甲案裁决），让这一行对它们开放会与那两处权威赋值互相覆盖、变成"选了不生效"。
   - **时机自洽（静态可判）**：`.kmo` 的两段高度换算（`FileRWProcess` L2210-2211 `PtnHeightOf`、L2306-2307 `BmpRowsOf`）都在 `GetMachine` 返回之后发生，而本框正是从 `GetMachine` 的「未找到机型」分支（`MainWindow` L11578）弹出的 ⇒ 在 `btnOK_Click` 里落 F 一定赶得上第一处吃 F 的语句。
   - **本轮未做（用户用「先」字明确留后）**：①「只要是 `.kmo` 就弹本框」——现在仍然只在库里查不到文件机名时才弹，查得到就静默用机型表档位，所以这台 RDPJ_6/2 打开时**根本见不到新下拉**；②弹框时允许改「意匠信息」档位（上一轮已证腰斩来自 `jacOutRow=8` 而非 F）；③`.kmo` 加载会调 `GetMachine` 两次（`FileRWProcess` L2276 与 L2193），若要"必弹"必须先加同一次加载只弹一次的闸，否则连弹两框。
   - 构建：`/t:Rebuild Debug|x64` → EXITCODE=0、`error CS|error MSB\d` 命中 0、`warning CS\d+` 命中 80（基线同数）；`ZKCAD.exe` 4932096 字节 / 12:04:22（上一版 4931072 / 23:52:14，+1024）。**待实测**：库中查无此机的一枚 `.kmo` 弹出本框时下拉是否显示、选 1 后花高/行数是否按 F=1 折算。

10. **2026-11-26 定档「F 只在打开/新建时定，工程存活期内不改」，并把 OpenFile 框改成工艺文件打开通用入口**（用户：「看上去 F=1/2 之间切换，需要重新执行的函数比较多，还是在打开工艺文件的时候，选择好 F，比较好？」→「不只 .kmo 需要每次弹 openfile，其它工艺文件也需要（除了 .zkp）。另外，已经在数据库里找到机型名，openfile 新建机型的按钮就可以置灰」）：
   - **为什么不在中途切 F**（本轮探讨的结论，逐条有码可锚）：不变式 `newPtnHeight == totalBmpHeight × F` 决定切换必守恒一边，守恒横列数就要**逐行重排四件套位图**（`basicImages` / `basicPreviewImages` / `basicColorHiddenImages` / `colorDatas`），而现成两个原语都不能用——`ImageProcessing.ResizeImage`（L981-990）只是"填灰 + 把原图拷到左上角"，翻倍出来的一半是纯灰；`RescaleBitmap`（L991-1004）走 `ScaleTransform` 线性插值会**造出色号表里没有的中间色**。此外还要垫纱效应整块作废重建（L5081 既有做法）、标尺与 `SetScaleRatio` 重算、基本组织页按 F **换窗口**重建（L15318 / L18403）、撤销快照两侧同步，且 F=1 的奇数花高切回 F=2 会被 `BmpRowsOf` 向上取整凭空多一横列。仓内早已用同一判断处理过参数页：`NewCreateWindow` L154-156 把 `comboDesignRowCourse` 置灰，注释原话「改意匠横列数会重定义已有位图行数，而本阶段换算点位尚未接入」。
   - **主窗改动**：新字段 `_openFilePromptArmed`（紧邻 `IsOpenFile`），在 `LoadSpecialFileCore` 每次打开时置位 `_openFilePromptArmed = extension != ".zkp" && extension != ".bmp"`；`GetMachine` 里把原来内联的弹框抽成 `ShowMachinePickDialog(bool machineFoundInDb)`，并新增 `OpenFileIfNeededForProcessFile(true)` 挂在「恰好一台」与「多台按 config 取一台」两个分支尾部。**只弹一次**靠标志消费即回落（`.kmo` 一次加载会调 `GetMachine` 两次：`FileRWProcess` L2276 与 L2193）。「查无此机」那一路也改成 `.sc3/.sjk` 自动定档后照样弹框（构造按扩展名收窄档位并默认选到 2\*4、贾卡默认三贾卡，与自动分支逐位同值）。`.bmp` 排除的理由：它不选机型而是弹花型参数设定页（`case ".bmp"` 里的 `new NewCreateWindow`），那页自己有 F 下拉，且其内部多处 `GetMachine`（L84/L115/L378/L489）会被标志误触发。`.zkp` 排除的理由：它的 F 由文件自带（L12476），且读文件在弹框之前。
   - **OpenFile 页改动**：构造函数加 `bool machineFoundInDb = false`（缺省值兼容旧调用点）。为 true 时①「按文件新建机型」勾选框置灰（用户明确要求）；②「贾卡选择」**不置灰**（用户 2026-11-26 追加裁决：「不要置灰」），仍按 `machine.JacBarNum` 回填把数并记下面板初值 `_initialJacSelectIndex`；③`btnOK_Click` 的提前收尾条件为 `_machineFoundInDb && comboJacSelect.SelectedIndex == _initialJacSelectIndex`——用户没动就把机名三段赋值、`_T` 后缀、按名重查整段跳过（顺带保住 `GetMachine` 已判好的 `isTripleStation`，否则会被下面那句 `#else` 无条件写回 false），只保留「还原SZC」与档位/F 落值；**真改了把数就不再跳过**，走与"查无此机"完全同一条流程，选择即生效（代价：可能被同名模板机顶掉，但那是用户的显式动作）。面板初值只写 `machineNametb` 显示文本、不碰 `mainWin.machineName`（`ShowMachineName` L160-166 已证），所以回填把数这一步不会提前污染机名。
   - **OpenFile 版式对齐**（用户看图指出：机型名输入框要与上方对齐）：「按此文件新建机型」原是外层独立 `Grid`、右列 `Width="*"` + `HorizontalAlignment="Right"`，输入框悬在右侧与上方下拉不对齐。**第一版改法（把整行并入两列栅格作第 4 行、复选框放左列）已被用户实测否证**：复选框文字比下拉宽，Auto 左列被它撑开 → 上面两行的下拉（`HorizontalAlignment` 缺省 Stretch）跟着拉长、右列整列被顶出窗外。终态改法：该行仍作两列栅格第 4 行，但①左列 `Width` 由 `Auto` 改**固定 120**（= ComboBox 样式 MinWidth，本列最宽者本就是那两个下拉；中英两语左列文案都短于 120）——左列起点/宽度不再受任何子元素影响，右列起点恒为 120；②复选框 `Grid.ColumnSpan="2"` + `HorizontalAlignment="Left"`，文字再长也只向右溢出、撑不动固定列；③机型名框落右列 `Margin="50 16 0 0"`，左边缘 = 120+50 = 170，与「意匠信息」下拉严格对齐。外层栅格随之减一行（4→3）。因该行不再有一个容器元素，`declareMachineRow` 名字取消，收起改置 `chkCreateMachine` + 新增名字的 `declareMachineNameBox`（StackPanel）两个元素。
   - **取消必须真取消**（用户实测指出「点取消也能打开文件」）：`OpenFileIfNeededForProcessFile` 在弹框之后补 `if (!IsOpenFile) machine = null;`。依据是仓内既有的取消口径——「查无此机」那一路不选机型时 `machine` 保持空，调用方一律按 `mainWin.machine.IsNullOrEmpty()` 早退（`FileRWProcess` L1947 / L2196 / L2277，`MainWindow` L13334 的注释还专门说明这条早退要就地补做公共收尾复位）。「已找到机型」这一路 `machine` 在弹框之前就已赋值，不置空则取消形同无效。置空后 `GetMachine` 尾部 `if (machine != null)` 那段（`gndBarNum`/`jacBarNum`/三维仿真入口重判）自然跳过。
   - **意匠信息下拉的候选与默认值改由"识别出的机型针床数"决定**（用户 2026-11-26 裁决：「机型识别为双针床后，意匠信息应该默认到 2\*4，且只能选择 2\*2 和 2\*4；单针床则默认 1\*4、只能选 1\*2 和 1\*4」）：`OpenFile` 构造里那段 `toRemove` 的判据由 `mainWin.extension switch` 改为 `mainWin.machine?.NeedleBedNum switch { BTYPE_DNB => {1,0}, BTYPE_SNB => {3,2}, _ => 按扩展名的旧判据 }`，收尾仍走 `SelectedIndex = Items.Count - 1`，因此默认自动落到 1\*4 / 2\*4。旧判据保留为"机型未知"（库里查无此机 → `machine` 为空；或库里那台 `NeedleBedNum` 为 0）时的回落。**为什么必须换判据**：本框弹在 `GetMachine` 内部、`.kmo` 的 `needleBedNum` 要到 `FileRWProcess` L2282 才从 machine 回填，而旧判据按扩展名分组时 `.kmo/.mc` 不在名单里 → 四项全留、默认落第 0 档 1\*2，实测截图里双针床机型 RDPJ_6/2 打开就显示 1\*2。此时 `machine` 已赋值（找到分支在调用弹框之前就 `machine = targetMachine.First()`），所以直接读 `machine.NeedleBedNum` 是唯一在弹框时刻可用的真值来源。
   - **F 下拉的显示与写入判据**统一为 `extension != ".zkp"`（`.zkp` 的 F 由文件自带 L12476，且读文件在弹框之前）。**曾一度把平铺那族（`.bin/.dzc/.szc/.sjk/.sc3/.pj3`）也收起**，理由是它们一进 case 就恒复位 2、改了不生效；该判据与 `IsFlatProcessFile` helper 已在下一条「平铺族 F 改为可选且生效」撤销。
   - **平铺族 F 改为可选且生效**（用户 2026-11-26：「打开 szc 等文件时，还没有看到 意匠横列数 选项」→ 在给出的三个做法里选定**「可选且生效」**）：这推翻了 11-24 甲案里「读 `.szc` 一律按一格二横列解析」那半条，保留的半条是「文件里没有 F 字段」。四处改动——①`OpenFile` 构造的 `showRowCourse` 与 `btnOK` 的落值判据都退成 `extension != ".zkp"`，`IsFlatProcessFile` helper 删除；②`LoadSpecialFileCore` 平铺 case 删掉 `designRowCourse = 2;` 恒复位（现在 F 必由弹框落值，且两个早退分支 L13340/L13349 都在其之前，打开失败根本改不到 F）；③同处 `totalBmpHeight = binFile.rowHeight / jacOutRow` → `/ jacSignalRow`；④解字节与解 OffCode 的两个 DLL 实参同步换成 `jacSignalRow`：`FileRWProcess.ReadBINFile` L766 的 `GetBINJacData(…, jacOutRow, …)`、`GetJacBasicPatternInfo_Optimized` L14526 的 `GetStrOffCodeFromIntOffsetInBin(…, jacOutRow, …)`。
     **依据（不是猜）**：写侧 `FileRWProcess` L1116-1135 传给 `MakeBinFromimgIndexData` 的「横列数」实参本来就是 `jacExportRow = jacSignalRow`，且注释与实测已证 `rowHeight = totalBmpHeight × jacSignalRow` 在 F=1/F=2 下**恒等**（F=1「花高 × 基准/2」＝F=2「(花高/2) × 基准」）⇒ 同一份 `.szc` 的总横列规模不变、只是每意匠行的横列数减半、行数翻倍；读侧要把它解回来，除数与 DLL 实参必须与写侧同一个量。第④处的长度语义另有反射实测背书（返回长度恒等于第二实参：`2→2`、`4→4`、`8→8`）。串长变 4 后，L14528 那条 `offcode.Length == 8 && restoreSzc` 的 `ReorderString` 判据自然不命中，与 11-24 已定的甲案「F=1 不做后针床对调」自洽。
     **F=2 等价性**：`jacSignalRow` 在 F=2 时逐字等于基准 `jacOutRow` ⇒ 四处改动对既有全机型默认路径恒等。**这条等价性就是本轮最需要实测的反证靶**：F=1 打开 `.szc` 的行数/画面/导出仍缺同花型 F=2 与 F=1 两份文件的逐字节对照（原 P4-b 债），实测要点见下一条。
   - **本轮新证的一条惰性**：`FileRWProcess.SetJacOutRow`（L2345-2385）按 `needleBedNum` / `jacBarNum` / 机名 `Contains("RJPC")` **无条件覆写** `jacOutRow` + `jacFabricInfo` + `selectedLayoutType`，而 `.kmo`（L2282-2290，`needleBedNum`/`jacBarNum` 先取自 machine）与 `.mc`（L1958）都是在 `GetMachine` 返回之后才调它 ⇒ **OpenFile 页的「意匠信息」下拉对 `.kmo`/`.mc` 完全惰性**，档位只能由机型表决定。这正好补全第 5 条：那次 2\*4/2\*2 腰斩在当前结构下**无法在弹框里回避**，本轮"每次弹框"对 `.kmo` 只解决了 F、没解决档位。不过把上面那条判据换成机型针床数之后，**框里显示的默认值与 `SetJacOutRow` 实际算出的档位同源**（两者都取 machine），显示与生效值不再矛盾；用户在框里改档位对 `.kmo/.mc` 仍会被覆写。
   - 构建：`/t:Rebuild Debug|x64` → 0 错误 / 80 告警（基线同数），`ZKCAD.exe` 4933120 / 15:55:06；补 `.bmp` 排除后 `/t:Build` 增量重编 → 同 0 / 80，4933120 / 15:56:12。构建日志已删并复核 `logs left: 0`。**待实测四类**：①库里有该机型的一枚 `.kmo`（应弹框、新建机型框灰、贾卡选择可选但不动则机名与机型不变、只有 F 与档位可改；故意改一下贾卡把数则应换机）；②库里没有的（照旧四样都能选）；③`.szc`/`.zk`/`.mc`（各弹一次、F 下拉按判据显示或收起）；④`.zkp` 打开与新建流程（应一次都不多弹，行为逐位不变）。另需确认同一次 `.kmo` 加载只弹一个框，以及新版式下机型名输入框与「意匠信息」下拉左边缘对齐。
   - **构建状态**：平铺族 F 可选且生效这一轮 `/t:Build Debug|x64` → exit 0、0 错误 / 80 告警（基线同数），`ZKCAD.exe` 4933120 / **17:14:14** 已落地（同一次产物里还包含前一轮的版式对齐、取消修复与档位按针床收窄），日志已删并复核 `logs left: 0`。此前 15:55 / 16:10 / 16:50 三次 `error CS` 均为 0 但 `bin` 拷贝被拒（MSB3027/MSB3021，ZKCAD 正在运行且 VS 持有句柄），产物停在旧版——**实测前务必核对 exe 时间戳**，关掉运行中的程序再重新生成即可。**新增待实测（平铺族）**：①同一花型 F=2 打开 `.szc` 与改前逐位一致（行数、画面、导出字节都不得变）；②F=1 打开同一份 `.szc`：位图行数应翻倍、花高不变、基本组织页链块与信号页只认前 `jacSignalRow` 个字符、再导出 `.szc` 的 `rowHeight` 应与原文件相同（写侧恒等式反证）；③F=1 打开 `.szc` 后勾「还原 SZC」不应触发 `ReorderString`（串长 4 不命中 `== 8`）。

## 11. 实施阶段

| 阶段 | 内容 | 完成判据 |
|---|---|---|
| P0 | 基线取证：3 个现网工程（单贾卡 / 双贾卡 / 三工位）的 `.zkp` MD5、状态栏花高、纵向标尺截图、F1 最适尺寸后的 `st.ScaleX/ScaleY` | 基线数据留档 |
| P1 | §3 字段与 helper + §4 的换算点位（含 §4.1 补 4 处）+ 注释同步 + §9 埋点 | **已落地**（两配置 0 错误 / 42 警告，与基线同数）。F=1 主链路**已实测通过**：新建花高 20 → 位图 20 行、状态栏花高 20、格子由扁变方，不变式 20 == 20 × 1 成立。F=2 下 P0 各项**逐位一致**仍待实测锁定 |
| P2 | §6 新建页 ComboBox + 校验 + 资源键 | F=2 默认值下新建流程与从前一致；F=1 可选奇数花高且位图行数 = 花高 |
| P3 | §7 显示口径（仅 `scaleRatio` 一处） | F=2 缩放/标尺截图逐像素一致；F=1 行数翻倍、格高减半 |
| P4-a | §8 新页**仅 UI** + 两处入口分派 | **已落地**（x64 全量编译 0 错误 / 42 警告，与基线同数）：左栏整块删除、普通机型每色 1 列 1 框（纵列单独设置 2 列、三工位 3 列）、`Height` 560、框内 H/T 是占位文字。用户裁决本轮只管 UI，会改数据的处理器一律空实现 |
| P4-b | §8.4 数据链路与写回 + §8.5 交互（点框切 H/T、JB 文本框批量设定） | **口径已于 2026-11-23 由用户定档**（格数恒 2、每格 `jacOutRow/2` 字母、串长 = `jacOutRow`、导出产物不变）⇒ 导出分流与 `DowithCombString` 新分支**都不再需要**。已落地：本页 OffCode 读/整组翻转写回、F=1 默认模板串、JB 文本框「确定」写回、对拉链块号联动、梳名独立表头、F 落盘与开档复位。仍待接：RT 写回链 `SaveJacRtToMachine`、模板应用、`btnApply`、提点工艺下后床两段的记录归属、`_T` 三工位的 F=1 串形态、`.zk` 是否要 F 字段。旧页仍零改动 |
| P4-c | 用户实测回归（新增，2026-11-23） | ①新建 F=1 工程 → 保存 → 关闭 → 打开已有 F=2 工程，意匠图正常显示、日志 `curF=2`；②F=1 工程重开后仍按 F=1 解释（`curF=1`、行数 = 花高）；③F=1 信号页上下两格与串的前半/后半对得上；④F=2 黄金工程 `.zkp` MD5 不变、旧页逐位不变 |
| P5 | 回归 | §12 清单全过 |

## 12. 回归清单

F=2（零回归硬条件）：新建工程、打开 `.zkp`/`.zk`/`.mc`/`.kmo`/`.el`/`.bin`、状态栏花高、F1 最适尺寸缩放、纵向/横向标尺、插入/删除行列、尺寸变更页、包边自动排版（VampAutoArrayWin）、撤销/重做、中转站转入、垫纱数码表行数、基本组织旧页全部功能。

F=1（新功能）：新建选 1 → 花高填奇数（如 1143）→ 位图行数必须 = 1143 → 缩放后同一物理高度容纳两倍格数 → 标尺仍显示数字 → 打开基本组织为**新页** → 点框切 H/T、批量设定覆盖 → 保存重开按 F=2 解释（§9 已知后果）。

## 13. 已实证 / 仍是推论

**已实证（均已在源码逐处读到，附位置）**：

- F 写死为 2 的换算点共 18 处（§4 逐条行号）；
- `jacSize` 存花高、`basicHeights` 存位图行的双口径（`UpdateJacSize` L29154 / `UpdatebasicHeights` L29173）；
- 显示比例 `scaleRatio = 纵密/(横密*2)`（L11287）与画布按行赋值（L6836、L6901、L19745）；
- 标尺按格数绘制、不含 ×2（L21733-21797）；
- 新建页偶数花高强制校验（NewCreateWindow.xaml.cs L330-339）与绝对定位几何；
- 旧基本组织页每色 18 张 120×120 图、左栏 230 面板内容清单、`ParseOffStrings` 前/后床拆串、`DowithCombString` 按 pair 步进 2；
- `_T` 机型 OffCode 已是纯信号 `"00"`/`"0000"`（L12085-12120）且旧页禁 H/T 与 RT（L224-238）；
- `ZK_JacInfo`/`ZKPFile`/`OrgCodeConfigData` 在受保护 `ExtraFunc.dll`，源码侧不可加字段；
- 文件三个高度字段存的都是花高，无位图行数字段（FileRWProcess.cs L191/L194/L433）。

**仍是推论（缺数据，本轮不下对策）**：

- `ColorDatas.Count / PtnWidth == totalBmpHeight` 是否恒成立 —— 缺现网工程验证数据，故 §9 只埋点；
- F=1 时 `lappingDistance` 翻倍后的垫纱表实际表现 —— 需 P5 实测；
- F=1 时格高减半后标尺数字是否仍全部显示（刻度档位跳变）—— 需截图实测；
- 单横列 OffCode 在导出链路的位宽对应 —— 属下一阶段，本轮不触碰。

## 14. 回滚

改动按 §4 逐点独立、无数据结构变更、无文件格式变更，回滚即把 helper 调用还原为字面 `2`。新页为独立文件对 + 两处入口分派，删分派即回到旧页全量路径。任一阶段 F=2 出现回归，先整体退回该阶段起点复现，再谈修法。
