# 中转站（素材暂存）功能设计规格

> 状态：设计已定稿（含作用域），无待定项，待实现。另：§11 记录“独立位图编辑器（路B）”备选架构（评估中，若采纳将取代路A′ 的沙盒承载）；§11.7 定路A′/路B 双活期的维护地基（`IStationEditor` 单接缝 + factory 单切换点 + 限时收敛），为路B 开工前置。
> 范围：主窗口新增"中转站"槽位区，保存设计好的图档，独立于贾卡数据与项目文件；支持拖拽入站、模态沙盒编辑（含撤销/重做）、出站复制到剪贴板、以及编辑结束后转入 A~F 贾卡分块。

## 1. 需求与定位

- 参照竞对软件顶部一排"图档暂存槽"：把设计好的花型（整幅或局部）存入槽位，**不随 `.zkp` 工程走**，可在任意项目里取出使用。
- 中转站条目**静止态是被动的旁路存储**（货架），不占用贾卡 `seleJacIndex` 轴、不进入 `.zkp` 保存链路、不进入 A~F 的撤销流。
- 仅当"出站编辑"时，条目才**临时具象化**为当前工作区（模态沙盒），复用全套现有编辑工具与撤销/重做。
- 编辑面板与 A~F **不同时显示**，任一时刻工作区里只有一个可编辑真身（要么 A~F、要么沙盒）。**路A′定案**：沙盒不做 A~F 全态挂起/还原，而是把条目图形作为当前贾卡的**第 7 块（index 6，express 字母 "g"）**追加进并行集合，A~F（0~5）一字节不动；主画布临时显示该草稿块，现有绘制/取色/填充/undo 全部照常复用。⚠ 固定第 7 位是当前阶段临时约定，将来多草稿并行须改独立草稿工作区模型，不能再依赖 index 6。

### 已定决策
1. **槽位存储（已定稿）**：只存**图档位图**——`jacByteDatas`（每块 Bgra32 字节）+ `jacSize`（尺寸），**不存 `express`/`combTrack`/`offsets`/`targets`**；另存一张 PNG 缩略图仅用于槽位显示与"复制到剪贴板"。此决定同时消除了 §9 曾列的最大技术风险（跨会话 `UpdateAllFromRecord` 还原梳栉活态依赖）——沙盒只还原图形，不碰 comb/express。代价：沙盒内不承载梳栉驱动的 2D 仿真视图，仅编辑图形/色号，符合"素材编辑"定位。
2. **编辑形态**：模态沙盒（非并排实时面板）。
3. **颜色语义（方案 A）**：出站落到某贾卡位时按该位 `SetNearColor` 就近映射；跨项目色号可能漂移，属固有属性。
4. **转入 A~F 语义（已定稿）**：整块覆盖用户选定的目标分块，非局部合成。

## 2. 复用的既有原语（不新造）

| 用途 | 复用点 | 位置（MainWindow.xaml.cs） |
|---|---|---|
| undo 记录抓取（`DoStep`/写回槽位仍用；**路A′ 沙盒不再用它挂起 A~F**） | `StepData BuildStepData()`（`DoStep` 调用落流，行为不变） | L18181-18232 |
| 抓取图档位图（存槽位） | `BuildGraphicData()` = `StepData` 的 `jacByteDatas`+`jacSize` 子集（与 `DoStep` L18181-18200 同段逻辑，不带 express/comb） | L18181-18200 |
| 草稿块追加/移除（沙盒并行集合扩缩） | 对 `basicImages/basicPreviewImages/basicColorHiddenImages/colorDatas/JacCombCanvasAll[seleJacIndex]` 各 `Add`/`RemoveAt(index6)`；`basicWidths/Heights` 由 `AppendElem` 扩 `int[6]→int[7]` | EnterSandbox/ExitSandbox |
| 解码条目位图 → 草稿块 | `new WriteableBitmap(w,h,…)+ImageProcessing.WriteArrayToBitmap(bmp, item.jacByteDatas[0][0])`，`colorDatas` 用 `RecordColorToArray(bmp, standardColors)`（入站按 `src.PixelHeight` 存单高，直解即真尺寸，**无需 ×2**） | EnterSandbox |
| 会话 undo/redo 流隔离 | `tmpDoStepPath` + `LastStepAdd` + `undoStackLength`/`redoStackLength` + `ClearStep()` | L82 / L18469 |
| 记录读取（无缓存句柄） | `ReadBinarySegment(path, offset, len)` 每次 `using(new FileStream)` 现开现读 | L18557-18597 |
| 作废合成缓存 | `totalViewBitmap = null`（消费点已是无条件 `ComposeLayersToBitmap`） | 提交链路 |

**关键结论**：undo/redo 流按 `tmpDoStepPath` + 字节偏移现开现读、不缓存文件句柄，因此"换 `tmpDoStepPath` 字段 + 归零 `LastStepAdd` + 清两栈"即可干净隔离一段会话的撤销历史——这是沙盒设计的基石，已核实。

## 3. 数据模型与存储层（新增文件）

### 3.1 `Model/Models/TransferStationItem.cs`
- `Id`、`DisplayName`、`Order`、`CreatedAt`、`SourceProjectName`（仅展示，不参与隔离）。
- 内容：`GraphicSnapshot`（压缩后的**图档位图** = `jacByteDatas`+`jacSize`，复用 `CompressJson`）、`ThumbPngPath`。

### 3.2 `Util/TransferStationStore.cs`（仿 `UiPreferenceStore` 写法）
- 目录：`%AppData%\WarpKnittingCAD\TransferStation\`（`Environment.SpecialFolder.ApplicationData`）。
- `index.json` 存条目元数据与顺序；每条一个 `.zks`（压缩图档位图）+ 一张缩略 PNG。
- API：`Load / Save / Add / Update / Remove / Reorder`。
- **写入健壮性**：`index.json` 采用"写临时文件→原子 rename"覆盖，条目 `.zks` 落盘后再更新索引，避免半写损坏。
- **上限（已定稿）**：
  - **不设单条体积上限、不设目录总容量上限**（不做任何基于体积的拒绝）。
  - **槽位数上限 = 24**（对齐竞对观感，固定）。
  - **满槽仍可拖入**：把新位图拖到某个**已占用槽** → 弹确认"是否替换该槽？"（`FindResource` 本地化），确认则用新条目覆盖该槽（旧条目数据删除）；拖到**空槽**则正常新增。**替换永远由用户逐次确认，绝不自动/FIFO 淘汰**。
- 体积优化预留（非阻塞项，暂不做）：v1 直接存 raw `jacByteDatas`（复用 `BasicImageFromByteData` 零改动）；若日后实测体积吃紧，再考虑改存 PNG 编码字节（平涂花型压缩率极高，代价是载入端加一步 PNG→bitmap→`RecordColorToArray`）。
- **不变量**：全程不碰 `colorDatas`/`seleJacIndex`/`.zkp`；读写失败静默降级（不影响运行期）。

### 3.3 `windows/TransferStationPanel.xaml(.cs)`
- `ItemsControl` + `UniformGrid` 槽位；每槽 = 缩略 `Image`（`DecodePixelWidth` 小图，避免启动占内存）+ `ContextMenu`（编辑 / 复制到剪贴板 / 重命名 / 删除 / 清空）。
- 作为拖拽**源**：自定义串格式 `ZKStation:new`（或 `ZKStation:{id}` 用于调序）。
- 作为拖拽**目标**：入站落点、槽位间调序。
- XAML 与 code-behind 同目录同名成对（遵循仓库命名规范）。

## 4. 主窗口挂接与交互链路

### 4.1 挂载
- 顶部工具栏区 `TopToolbarGrid`（MainWindow.xaml ~L419）加入 `TransferStationPanel`；`DataContext` 绑 `ObservableCollection<TransferStationItem>`。

### 4.2 入站（拖拽）
- 发起点：从选区/浮动内容**边框或缩放手柄**按下并移出画布才调 `DoDragDrop`；**不在画布任意 MouseMove 上挂拖拽**（画布左键入口全工程唯一，承载框选/移动/取点/组织覆盖等多工具分派，插入 OLE 拖拽模态循环会与 `FinishPaste_Click` 的"点击框外提交"互相打断）。
- 拖拽源内容（与 Ctrl+C 取源同构）：有未提交浮动内容（`DraggableImage.Source != null` 为权威判据）→ 用该位图；否则用选区从**现算**的 `ComposeLayersToBitmap(jacVarCanvas)`（不走 `??=`）裁剪。
- 槽位 `Drop` 按拖拽格式分派（区分"新内容"与"已有槽位"）：
  - 新内容（自定义格式 `ZKStation:new`）→ 落空槽：`Add(new Item(BuildGraphicData()))` + 生成缩略图；落已占用槽：弹确认"是否替换该槽"，确认则用新条目覆盖该槽。
  - 已有槽位（`ZKStation:{id}`）→ 调序（`Reorder`），不触发替换确认。
- **入站全程不写系统剪贴板、不改 `_irregularPastePoints` 模板**（同源不变量延伸，见 §6.1）。
- 附带能力：`DataObject` 同时挂 `DataFormats.Bitmap`，支持从资源管理器拖 PNG 入站（走位图→图档位图 `jacByteDatas`+`jacSize` 近似构造）。

### 4.3 出站 · 编辑（模态沙盒）`EnterSandbox(itemId)`（路A′，已实现）
1. **解码校验**：`GetBlob(itemId)`→`Deserialize<StepData>(DecompressJson)`→取 `jacByteDatas[0][0]` + `jacSize[0]`（w×h=位图显示真尺寸）。
1.5. **切换编辑目标（修复“沙盒内点另一条目无法切换”）**：旧实现 `_suspended!=null→return` 会吞掉第二次进入。现改为：校验（只读、不动 live 态）通过后才处理切换——若 `itemId==_suspended.SourceItemId`（点同一张）忽略；否则 `ExitSandbox(false)` 带脏闸门退出旧沙盒，退出后 `_suspended` 仍非 null（用户在未保存弹框选“否”）则放弃切换。预检前置确保新条目无效时不会误退旧编辑。干净沙盒切换不弹框。要保留当前改动需先走菜单“保存到原槽/另存”再切（当前 MVP 切换仅“放弃并切换”，不做“保存并切换”三态）。
2. **轻量挂起**（A~F 图形不动，只存让位态）：`_suspended = { seleJacIndex, currentJacStyleIndex, recordJacStyleIndex, basicWidths/Heights 原 int[6] 快照, tmpDoStepPath, LastStepAdd, 两栈长度, DraftBlockIndex=当前块数 }`。
3. **切流**：`tmpDoStepPath = 新临时文件`；`LastStepAdd = 0`；两栈 `Clear()`；`ClearStep()`。
4. **追加草稿块**：`basicWidths/Heights` `AppendElem` 扩到 7；把解码位图 + 预览/隐藏空图 + `RecordColorToArray` 的 `colorDatas` + `JacCombCanvasAll` 占位各 `Add` 到当前贾卡集合末尾（index 6）。
5. **显示草稿**：`currentJacStyleIndex = recordJacStyleIndex = DraftBlockIndex`；`SelectOneBasicImage(DraftBlockIndex)` 走 express("g")→imageIndex=6；绘制目标=画布 `Image.Source`、`colorDatas` 身份守卫（`==basicImages[sele][currentJacStyleIndex]`）天然对齐。
6. **补基线快照（必须）**：显示草稿后紧接一次 `DoStep()`，把“刚载入的草稿”存为沙盒 undo 流第 1 格。因 `ClearStep()` 只清栈不落基线、`SelectOneBasicImage→CreateJacFromData(setStep:false)` 也不记步；若不补，第一次编辑会被存成栈第 1 格，`UnDoStep` 守卫 `Count<=1` 就退不到载入原图。DoStep 走 undo 口径存 `PtnHeightOf(basicHeights)`、`UpdateAllFromRecord` 按 `BmpRowsOf(...)` 读回（2026-11-23 前此处写作“存 ×2 / 读 ÷2”，快照侧当时还是裸乘二、与 F 无关，F=1 会往返不自洽，见 DesignRowCourse-Design.md §9.2.4；现两侧同走 designRowCourse，F=2 逐位不变）。`BuildStepData` 按 `basicImages[i].Count` 动态拓块→含草稿；`UpdateAllFromRecord` 按 `jacSize.Count` 回写→沙盒期数组已长度 7，往返无损。
6. **模态约束**：关垫纱 `JacYarnLayingEffect` + 禁 2D 仿真；第 7 瓦片经 `ViewManager` 的 `AlternationIndex==6→Collapsed` 触发器隐藏（正常 6 块时永不触发）。3D/文件树/改尺寸/贾卡切换禁用、沙盒内点 A~F 缩略图的切块闸门属后续切片。
7. 全套现有编辑工具 + 撤销/重做直接可用（草稿即当前工作区一等公民块）。

### 4.4 出口 `ExitSandbox(applyChanges)`（路A′，取消/放弃已实现）
- **取消/放弃（`applyChanges=false`）**：删沙盒临时流 → 从并行集合 `RemoveAt(DraftBlockIndex)`（basicImages/Preview/ColorHidden/Comb + `colorDatas`）→ 还原选择态/`basicWidths/Heights` 原 int[6]/undo 流句柄（两栈逆序压回）→ `SelectOneBasicImage(原块)`（或 `ShowAllBasicImage()`）。**无需** `BuildStepData`/`UpdateAllFromRecord` 全量往返（A~F 从未被改）。
- **写回槽位（S4，已实现）**：横条右键菜单新增两出口（均“保存后退出”）。“保存到原槽位”→`SaveSandboxToStation(writeBack:true)`：取草稿块 `basicImages[sele][DraftBlockIndex]` 镜像入站编码（`SaveToArray`+`StepData{jacByteDatas[[bytes]],jacSize[(w,h)]单高}`+`PngBitmapEncoder`）→`TransferStationStore.UpdateBlob(SourceItemId,...)`（保 Id/Order/名/时间不变）→`Refresh()`→`ExitSandbox(true)`。“另存为新条目”→同编码→`Store.Add(...)`（满槽返回 null → 提示并留在沙盒）。`EnterSandbox` 需在挂起态记住 `SourceItemId`。`ExitSandbox(true)` 走 applyChanges=true 跳过放弃提示。
- **转入 A~F（S3，最新裁决=块迁就图）**：删草稿前先把它整块/按目标块尺寸 `NearestNeighbor` resize 覆到选定分块 + `SetNearColor` 回算 `colorDatas` + 花高偶数/机型校验 + `DoStep` 记一步；随后取消清理移除草稿块。

### 4.5 出站 · 复制到剪贴板（不编辑，直接取用）
- 矩形条目：`Clipboard.SetImage(全尺寸图)` + `_irregularPastePoints = null`。
- 不规则条目：`SetImage` + 模板置为条目自身 `PolygonPoints`。
- 前置守卫：若有未提交浮动内容，先 `FinishPaste_Click` 提交再复制（与进喷墨渐变前同法）。
- 复制后紧接着 Ctrl+V 走**现有** `PasteMenu_Click`，无需新增粘贴侧代码；外部程序后续覆盖剪贴板会被现有同源校验自动退回矩形路径。

## 5. 交互防冲突清单（实现时逐条验证）

| 冲突点 | 现有行为 | 中转站处理 |
|---|---|---|
| 拖出画布瞬间 | 触发框选/浮动内容移动 | 只从专用手柄发起；发起前挂起对应工具态 |
| Drop 到视口 | `MouseDown` 落点逻辑 | 走 `Drop` 事件，不依赖 MouseDown |
| 拖拽中途 Esc/右键 | Esc=取消选择、右键=结束取点 | `QueryContinueDrag` 取消只中止拖拽，不派发选区命令 |
| 槽位间调序 | 无 | 与"槽位→画布"共用 `ZKStation:{id}` 格式，按落点区域分派 |

## 6. 铁律清单（每处在代码注释钉死）

1. **入站/沙盒切换不写剪贴板、不动 `_irregularPastePoints` 模板**；只有"出站复制到剪贴板"这条链路才按同源规则写模板（矩形置 null、不规则置自身 PolygonPoints）。
2. **进出沙盒必须作废 `totalViewBitmap`**，禁 `??=` 惰性兜底（陈旧缓存串图为已固化高频坑）。
3. **挂起 A-F 早于任何重建**（`BasicImageFromSize` 销毁重建前真身）。
4. **转入 A~F 用块内下标**写 `colorDatas`，勿用整幅 `totalBmpWidth` 步长（按块分配，越界/静默踩内存）。
5. **沙盒用独立 `tmpDoStepPath`**，退出即删，绝不与 A-F 流串档。
6. **槽位数据不进 `.zkp`**（不挂 `WriteZKPFile`/读取链路）、不进 A-F 的 undo 流。

## 7. 语言 / 主题 / 构建

- 新增文案键必须 `Language/Chinese.xaml` + `English.xaml` **双字典对齐**（缺项会硬取失败）。
- 槽位边框/背景走主题资源键，不硬编码颜色，保证明暗主题一致。
- 构建用 VS `MSBuild.exe` x64|Debug，**禁用 `dotnet build`**；核对 bin/obj 时间戳一致，避免锁 bin 测到旧 exe。

## 8. 实现顺序与验证（遵循"不猜、要有佐证"）

1. **先做 §3 存储层**（`TransferStationItem` / `TransferStationStore` / `TransferStationPanel` 静态展示）。
2. **再做图档位图往返最小实验**（验证 §9 剩余项）：抓 `jacByteDatas`+`jacSize` → `ClearStep()` → `BasicImageFromByteData(recreate:true)` 回来 → 比对 `basicImages`/`colorDatas` 与抓前逐像素一致。绿了才接沙盒。
3. 接 §4.3/§4.4 沙盒挂起/恢复与拖拽入站。
4. 接 §4.5 复制到剪贴板（改动最小）。
5. 诊断埋点完成后清除临时埋点、重新构建、复核零残留。

## 9. 证据分栏

### 已实证（读了代码）
- StepData 生产（`DoStep` L18181-18232）与还原（`UpdateAllFromRecord` L18599 / `BasicImageFromByteData` L13752）对称存在。
- undo 流按 `tmpDoStepPath` + offset 现开现读、无缓存句柄（`ReadBinarySegment` L18557-18597）→ 换字段即可隔离会话。
- `totalViewBitmap` 消费点已无条件重算。

### 仍是推论（实现前用只读埋点/最小实验验证，暂不动业务）
- ~~跨会话 StepData 还原的梳栉依赖自洽性~~ **已由"槽位只存图档位图、不存 comb/express"的决定消除**（载入改走 `BasicImageFromByteData`，不触碰 `combCanvas`/`basicCombSelects`/`jacBarNum`）。剩余待验证降级为：`BasicImageFromByteData` 对"单块/多块 + recreate"的图形往返是否与抓前逐像素一致（§8.2 实验仍做，但风险等级从"架构级"降为"参数级"）。
- "拖拽入站"与既有画布鼠标处理器的具体抢事件点，需在实现时以现场日志确认发起/取消边界。

## 10. 作用域（已定稿）
- 货架**全局共享一份**：跨项目共享，不随当前打开的工程隔离；所有 `.zkp` 看到同一个中转站。
- **隔离粒度澄清**：存储路径 `%AppData%\WarpKnittingCAD\TransferStation\` 是 **每个 Windows 登录用户一份**（`SpecialFolder.ApplicationData`），即"全局"指同一系统用户下跨项目共享，而非跨不同 Windows 账户。若日后需跨 Windows 账户共享，改挂 `CommonAppData` 即可，属单点改动。
- 条目仅在元数据里记来源工程名做展示，**不参与隔离**。

## 11. 备选架构 · 路B：独立位图编辑器（评估中，未实现）

> **实施排期（用户已裁）**：分两阶段——① **先完成 A 方案（维持路A′）**：无工程态沙盒编辑（绘制/取色/填充/换色/组织覆盖/undo/写回/另存/退出）Rebuild 实测收尾；② **A 结束后，路B 作为第二方案实测**（另建独立位图编辑器并行试验，不直接删路A′）。路B 是否转正为唯一承载，据 A 收尾后的实测痛点数再定。

> 定位：路A′（§1/§4.3 第 7 块，部分已落地）把草稿硬塑进“工程工作区”，靠复用全套工具换来一堆耦合闸门（已修：JacCanvas 可见性、InitValidation machine==null 闸门、colorDatas 与 basicImages 块数脱节致 [6] 越界；仍留：A-F 误编辑安全缺口 / ChangeSaveState 扰动 / phantom-size / 缩放快照）。路B 的假设：**中转站是“存像素不存色号”的旁路图档，编辑根本不需要工艺数据模型，纯像素即可。**

### 11.1 核心发现（已实证，代码佐证）
- `colorDatas` 是**位图的派生索引**，全库以 `ImageProcessing.RecordColorToArray(bmp, standardColors)` 现算现得、本就 disposable：打开外部图 L8995（先 `SetNearColor` 量化再建块）、旋转/翻转整图 L21627（注释 L19295“旋转整图改变了所有 colordatas，可直接根据图片重新获取”）、新建/改尺寸 L13876、字节回算 L13945、浮动粘贴 L3823/L4217。
- 整图换色 `ReplaceOneColor` **按实际像素 ARGB 相等判定替换**（L21385），对 `colorDatas` 只**写不回**（L21404 仅同步簿记）→ 换色逻辑本就活在像素域。
- 取色/色保护所需的“当前像素色号”可由“读像素 → `standardColorDic` 反查 key”得到；`DrawLinePointer` 的 `isLocalSelection` 分支（L19909-19915）已是该反查的现成实现。

### 11.2 结论：colorDatas 等工艺结构可延迟到“转入 A-F”边界再生成
- **编辑期**：沙盒只持一张 `WriteableBitmap`；画笔/直线/矩形/填充/取色/整图换色/选区全部作用在像素上（色号按需反查，不持久化 colorDatas）。
- **写回/另存中转站**：本就存像素不存色号（方案 A）→ 与纯像素编辑器天然对齐，无需 colorDatas。
- **转入 A-F**：把编辑好的像素当作**一次外部图导入目标块**，复用打开图/旋转同源的既有原语：目标块 `NearestNeighbor` resize → `SetNearColor`（像素量化标准色）→ 覆写 `basicImages[sele][target]` → `RecordColorToArray` 重建 `colorDatas[target]` → 重建 Preview/ColorHidden → `JacCombCanvasAll[target]=null` 待按需重建 → `DoStep` 记一步进 A-F 撤销流。**这一天才进入工艺域**，属“离开沙盒”的合理边界动作（也正因这一天才发生“自由像素→标准色索引”的模型转换）。

### 11.3 即便“贴近主画布全功能”也不需要持久 colorDatas

| 功能 | 编辑期是否需持久 colorDatas | 像素域实现 |
|---|---|---|
| 画笔/直线/矩形/填充 | 否 | 直接写像素（现成 unsafe 路径） |
| 取色 | 否 | 读像素 ARGB + 反查 key（样板 L19915） |
| 整图换色 | 否 | 按像素相等替换（已如此，L21385） |
| 色保护/颜色隐藏 | 否 | 逐像素反查 key 后查 palette 级 flag 集 |
| 选区/复制/粘贴/镜像 | 否 | 位图裁剪/合成（ImageProcessing 现成） |
| 组织覆盖（PatternMovePage/PatternWindow） | 否（本质像素域） | 入口即 `GetPixelColor` 取点击色 + `TileImage` 平铺组织模板位图；色匹配按像素 ARGB 相等；`colorDatas` 仅 `FlushPendingCdWrites` 簿记，转入时重算 |
| 垫纱/2D/3D/H-T 导出/穿综栉/express | 是（工艺语义） | **沙盒已明确排除**，非图形编辑 |

> **组织覆盖专项**：核心是“按色匹配→平铺组织模板位图”的像素域操作（与 `ReplaceOneColor` 同族），无 `machine` 引用，模板来自全局 DB（`patternWindow.defaultPatterns`）→ 与“存像素”完全兼容。**路A′**：作为贾卡绘图模式走已放行的 `DrawButton_Click` 分派，目标块经 `LetterToInt(jacVarCanvas[0].Name)-1` 命中草稿（`SelectOneBasicImage(6)` 已置首层 Name="g"），写 `colorDatas[sele][6]` 经本轮根因③补齐后不再越界 → 大概率已随②③修复自动可用（待实测：cover 工具可选态无其它机器闸门 + 冷启动预设已加载）；但它依赖“画布首层 Name”定块，是“A-F 误编辑缺口”的又一处。**路B**：把硬引用 `basicImages[sele][idx]`/`colorDatas[sele][idx]`/`totalBmp*` 改为“对传入位图操作”即可移植，colorDatas 转入时重算，且天然免疫块轴歧义。
>
> **“DB 以色号记录”不冲突**：`PatternInfo` 存的是**模板自身**的色号数组（`string.Join(",", 色号[])`），经 `LoadPatternImage(色号[], standardColors)`→`ColorIntToBitmap` 在建 tile 位图时就按全局 `standardColors[key]` 还原成像素（只依赖全局标准板，无工程态亦可用）；而覆盖对**目标**的匹配按像素 ARGB 相等（`GetPixelColor`+`applyDic:Color→模板`），不读目标色号。现有代码仅两处碰目标 `colorDatas`——写色号(`FlushPendingCdWrites`)编辑期去掉、转入时 `RecordColorToArray` 重算；读色号(`IsProtected`/`CdValue`)改按需 `pixel→standardColorDic.key` 反查。前提：色号↔Color 仅在**全程锚定同一份 `standardColors`** 时一一对应→素材颜色须限/近标准板（即“存像素不存色号、落位 SetNearColor”既有约束）。

### 11.4 与路A′ 的取舍

| 维度 | 路A′（第7块，部分已落地） | 路B（独立位图编辑器） |
|---|---|---|
| 工具重建 | 零（全复用） | 需把“取色/换色/保护的当前色号读取”改像素域（有界，样板已在） |
| 耦合根因①②③ | 逐个打补丁对抗 | 结构性消失（不碰 JacCanvas/machine/colorDatas/basicImages） |
| A-F 误编辑安全缺口 | 存在（草稿与 A-F 同集合同轴） | 不存在（编辑器不持有 basicImages） |
| ChangeSaveState/phantom-size/缩放快照 | 需快照+还原闸门 | 不适用 |
| undo 模型 | 复用 DoStep（全工作区+*2 口径+基线坑） | 单张位图快照栈（更简、自洽） |
| 与“存像素”持久层 | 需 RecordColorToArray 套 colorDatas | 天然一致 |
| 渲染管线 | 复用主画布 | 新增一个精简 Image 视口（Viewbox/ScrollViewer） |

### 11.5 决策修正与失效条件
- 早前“否决方案②（独立位图）”针对的是**在借来的主画布宿主上挂游离位图、却仍维持 colorDatas**——那是“保留耦合假设又破坏身份耦合”的最差折中。
- 路B 与之**本质不同**：编辑期**放弃 colorDatas**、只在转入边界重建，规避了该否决理由。故“改动面远大于扩容”的旧结论在“接受编辑期无持久 colorDatas”这一新前提下不再成立。
- **选择判据**：沙盒只需像素级编辑（现状定位）→ 路B 净更优、更稳；若要求沙盒内即呈现工艺联动 → 才需回到路A′ 的 colorDatas 活模型。

### 11.6 迁移要点（若采纳路B）
1. 新增 `windows/StationBitmapEditorWindow.xaml(.cs)`（或 MainWindow 内独立浮层 UserControl）：`Image`@`ScrollViewer` + `LayoutTransform=ScaleTransform`，进窗即按 §SetScaleRatio 同款公式适窗。
2. 工具集：从 MainWindow 抽出“纯像素”绘制/填充/取色/换色/选区为可对任意 `WriteableBitmap` 操作的方法（去掉 `colorDatas[sele][idx]` 直读，改“读位图像素 + 反查 key”）；**前景色板限用 `standardColors`**（保“编辑所见==转入所得”）。
3. undo：单张位图快照栈（进窗落基线、每编辑步 push；免疫路A′ 基线/phantom/×2 口径坑）。
4. 出口：写回/另存 = 位图→`SaveToArray` 编码（与现 S4 同）；转入 = §11.2 重建链（复用打开图原语）。
5. 可废弃（路B 下均不需要）：`SandboxSuspension` 的 colorDatas 补块/缩回、`JacCanvasVis` 点亮/还原、`InitValidation` 定向放行、缩放快照、第7块/`AlternationIndex` 隐藏、DoStep 沙盒基线。
6. 保留复用：`TransferStationStore`、图档位图编解码（`StepData`/`CompressJson`/`SaveToArray`/`WriteArrayToBitmap`/`RecordColorToArray`/`SetNearColor`）、缩略图 PNG 编码。

### 11.7 双活维护策略（路B 开工地基，用户已认可）

> 目标：路A′（已实测通过、已 git 备份）与路B（spike）短暂并存时，代码库保持"一个共享主干 + 一个可插拔编辑器实现"，而非两套并行 spaghetti。核心手法是**只在一条窄接缝上分叉，其余全程共享**。

#### 11.7.1 前提澄清：互斥面其实很窄（非"很多地方"）
按 §11.6 盘点，两路**真正互斥的只有"草稿住在哪 + 编辑态怎么切/怎么落块"这一薄层**：
- **共享、永不分叉**：`TransferStationStore`、图档位图编解码（`StepData`/`CompressJson`/`SaveToArray`/`WriteArrayToBitmap`/`RecordColorToArray`/`SetNearColor`）、拖拽入站、出站复制剪贴板、缩略图 PNG、转 A-F 的重建原语。
- **路A′ 独有（§11.6.5 六项闸门）**：`SandboxSuspension` 的 colorDatas 补/缩、`JacCanvasVis` 点亮/还原、`InitValidation` 定向放行、缩放快照、第7块/`AlternationIndex` 隐藏、DoStep 沙盒基线。
- **路B 独有**：独立编辑器窗口 `StationBitmapEditorWindow` + 单位图快照 undo 栈 + "读像素反查 key" 改造。

#### 11.7.2 唯一接缝 `IStationEditor`
所有分叉只落在这一个接口上；调用方只认接口、不认实现。
```
interface IStationEditor {
    bool CanEdit { get; }                          // 该态能否进编辑（路A′：可进沙盒；路B：可开窗）
    void Enter(TransferStationItem item);          // 出站编辑：路A′=EnterSandbox，路B=打开编辑器并灌位图
    void SaveToSlot();                             // S4：写回原槽（编码走共享 §11.6.6）
    void SaveAsNew();                              // S4：另存新条目
    void ExportToBlock(int targetBlock);           // S3：转入 A-F（路A′ 有工程态才可用；路B = §11.2 重建链）
    void Discard();                                // 取消/放弃
}
```
- 中转站面板拖拽、右键菜单、`TransferStationBar_ExportToBlock_Click` 等**出站交互一律改为调 `IStationEditor` 对应方法**，其内不得出现"这是路A′ 还是路B"的判断。
- **单一切换点**：`StationEditorFactory.Create()` 读一个配置键（`appSettings` 的 `StationEditorImpl = RoadA | RoadB`，或编译期 `#if`）返回对应 impl。除 factory 外，业务码零分叉。

#### 11.7.3 物理隔离
- 路B 全部新码住 `windows/StationBitmapEditorWindow.xaml(.cs)`（+ 抽出的像素 helper），**不就地改路A′ 的方法体**。
- 路A′ impl = 现有 `SandboxSuspension`/EnterSandbox/ExitSandbox/SaveSandboxToStation/ExportToBlock 包一层 `IStationEditor` 适配器，行为不变。
- 两条 impl 不共享可变状态，只有 `IStationEditor` 契约与 §11.6.6 共享原语。

#### 11.7.4 限时双活 + 明确删除判据（关键，防长期债）
- **双活是临时态不是终态**，给路B spike 设时间盒。
- 转正判据沿用 §11.5：沙盒只需像素级编辑 → 路B 转正；转正动作 = factory 默认指路B → 跑五出口回归 → **删除路A′ impl 及其 §11.6.5 六项闸门**（此清单即删除 checklist）→ 打 git tag 作还原点。
- 若路B 痛点反而更多 → 反向：factory 锁回路A′，删路B spike。二者必须收敛到**只剩一条**，不留长期双活。

#### 11.7.5 接缝两侧同一组契约测试
五出口用例对两 impl 各跑一遍，任一条漂移即红：入站拖拽 → 编辑（画/填/取色/换色）→ {写回原槽 / 另存新条目 / 转入 A-F（仅路B 与"路A′ 有工程态"通过；路A′ 无工程态须提示式禁用）/ 取消}。

#### 11.7.6 可选降耦（锦上添花，非开工前置）
先把纯像素工具（绘制/取色/换色/填充/选区）从 MainWindow 抽成"对任意 `WriteableBitmap` 操作"的静态 helper（ImageProcessing/DrawMethods 风格）；路A′ 内部改调这些 helper（行为不变、小回归），路B 直接复用。做完连"工具实现"都共享，互斥面进一步压到只剩"编辑态 + commit"。

> 状态：本节为**设计地基**，未动任何业务码。路B 正式开工前，`IStationEditor`/factory 的具体落点（哪些现有处理器需改成调接口）应在 Plan 阶段逐点取证后再动。
