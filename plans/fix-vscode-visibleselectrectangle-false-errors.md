# 修复计划（定稿 v3）：VS Code 报 CS0103「当前上下文中不存在名称 VisibleSelectRectangle」

> 结论：**代码没错，是 VS Code C# 语言服务器的误报**。
> 已确认路线：**方式一（Visual Studio 里重新生成）+ 我来配 `.vscode/settings.json`**。
> 工作区：`d:\ZKCAD\zkcadmaster_20260720` ｜ 日期：2026-09-22

**当前进度（2026-09-22）**：步骤「VS 里重新生成」**已完成**。已核实
[`obj/x64/Debug/windows/MainWindow.g.cs:1777`](../WarpKnittingCAD/obj/x64/Debug/windows/MainWindow.g.cs)
存在 `internal System.Windows.Shapes.Rectangle VisibleSelectRectangle;`，其上方 `#line 1081 "..\..\..\..\windows\MainWindow.xaml"`
精确指向 [`MainWindow.xaml:1081`](../WarpKnittingCAD/windows/MainWindow.xaml)。
→ 误报判断成立，剩余唯一动作是新建 [`.vscode/settings.json`](../.vscode/settings.json) + Reload Window。

---

## 一、根因（一段话说清）

WPF 的 `x:Name` 字段（`VisibleSelectRectangle` 等）由 **MSBuild 标记编译**在构建时生成到 `WarpKnittingCAD\obj\x64\Debug\windows\MainWindow.g.cs`：

```csharp
internal System.Windows.Shapes.Rectangle VisibleSelectRectangle;
```

[`MainWindow.xaml.cs:69`](../WarpKnittingCAD/windows/MainWindow.xaml.cs) 是同一个 `public partial class MainWindow`，字段天然可用；[`MainWindow.xaml:1081`](../WarpKnittingCAD/windows/MainWindow.xaml) 就是定义处，[`MainWindow.xaml.cs`](../WarpKnittingCAD/windows/MainWindow.xaml.cs) 里 80+ 处引用全部正确。

但本工作区 **`WarpKnittingCAD\obj\` 目前是空的**（被 [`.gitignore:31`](../.gitignore) 忽略，从未在这里构建过）。于是 VS Code 的语言服务器"看不见"这些字段 → 成片 CS0103 红波浪线。VS 能正常运行，因为 VS 自己做完了构建。红波浪线**不影响真实编译**。

项目特征佐证：旧式非 SDK 的 .NET Framework 4.8 WPF 工程（[`csproj:2`](../WarpKnittingCAD/WarpKnittingCAD.csproj) `ToolsVersion="15.0"`、[`csproj:16-18`](../WarpKnittingCAD/WarpKnittingCAD.csproj) `v4.8` + WPF `ProjectTypeGuids`），且工作区无 `.vscode\` 配置。

---

## 二、你来做的部分（约 1 分钟，方式一）

1. Visual Studio 打开 [`WarpKnittingCAD.sln`](../WarpKnittingCAD.sln)。
2. 顶部工具栏两个下拉框确认：**Debug** + **x64**。
   （没有 x64 就：生成 → 配置管理器 → 活动解决方案平台 → 选/新建 x64）
3. 菜单 **生成(B) → 重新生成解决方案**。
4. 等输出窗口出现 `==== 重新生成: 成功: 1 个 ====`。

做完告诉我一声即可，**不需要你敲任何命令**。

<details><summary>备选：命令行方式（仅在 VS 不可用时看）</summary>

开始菜单 → `x64 Native Tools Command Prompt for VS 2022` → 粘贴（右键粘贴）：

```
cd /d d:\ZKCAD\zkcadmaster_20260720
msbuild WarpKnittingCAD.sln /t:Rebuild /p:Configuration=Debug /p:Platform=x64 /v:m
```
</details>

---

## 三、我来做的部分（你 Rebuild 完成后我落地）

### 1) 验证生成物到位
检查 `WarpKnittingCAD\obj\x64\Debug\windows\MainWindow.g.cs` 存在，且含
`internal System.Windows.Shapes.Rectangle VisibleSelectRectangle;`

### 2) 新建 [`.vscode/settings.json`](../.vscode/settings.json)

```json
{
  "dotnet.defaultSolution": "WarpKnittingCAD.sln",
  "dotnet.server.useOmnisharp": true,
  "omnisharp.useModernNet": false,
  "omnisharp.enableMsBuildLoadProjectsOnDemand": false,
  "omnisharp.enableEditorConfigSupport": true,
  "omnisharp.enableRoslynAnalyzers": true
}
```

配置意图：

| 键 | 作用 |
|----|------|
| `dotnet.defaultSolution` | 明确加载 [`WarpKnittingCAD.sln`](../WarpKnittingCAD.sln)，不要退化成"单文件模式" |
| `dotnet.server.useOmnisharp` | 让已装的 "C#" 扩展（`ms-dotnettools.csharp`）改用 OmniSharp——**这是同一扩展内部开关，不用去市场装任何东西** |
| `omnisharp.useModernNet: false` | 用 .NET Framework 版 OmniSharp，走桌面 MSBuild，能完整跑 WPF 标记编译，legacy 工程最稳 |
| 其余三项 | 工程按需全量加载 + EditorConfig/分析器体验 |

### 3) 你要做的收尾（两步）
- `Ctrl+Shift+P` → **Developer: Reload Window**
- 若弹出"需要下载/启用 OmniSharp 服务器"提示 → 点 **Install/Yes**（首次需联网，属扩展内部组件下载）

### 4) 验证
- [`MainWindow.xaml.cs`](../WarpKnittingCAD/windows/MainWindow.xaml.cs) 2336 行附近红波浪线消失，`F12` 能跳到 [`MainWindow.xaml`](../WarpKnittingCAD/windows/MainWindow.xaml) 的 `x:Name="VisibleSelectRectangle"`
- 抽查 [`JacSideTempEdit.xaml.cs`](../WarpKnittingCAD/windows/JacSideTempEdit.xaml.cs)、[`ParameterSettingsWindow.xaml.cs`](../WarpKnittingCAD/windows/ParameterSettingsWindow.xaml.cs) 同类误报一并消失

> 关于 "找不到 `ms-dotnettools.csharp`"：它是扩展**内部 ID**，市场里显示名叫 **"C#"**、发布者 **Microsoft**；而且你的工作区已存在它的日志 `ms-dotnettools.csharp.C#.log`，说明**这个扩展早已装好**，无需再安装。

---

## 四、流程图

```mermaid
flowchart TD
    A[你在 VS 里 Rebuild 成功] --> B[我验证 obj 下 MainWindow.g.cs 已生成]
    B --> C[我创建 .vscode settings.json]
    C --> D[你 Reload Window]
    D --> E{弹窗要 OmniSharp 服务器?}
    E -- 是 --> F[点 Install 首次下载]
    E -- 否 --> G[直接加载]
    F --> H[CS0103 误报消失]
    G --> H
    H --> I{仍残留}
    I -- 是 --> J[查 OmniSharp Log 按第五节排错]
    I -- 否 --> K[完成]
```

---

## 五、排错

| 症状 | 处理 |
|------|------|
| Reload 后还是成片红 | 输出面板切到 **OmniSharp Log**，看是否有 `failed to launch` / `Project load failed` |
| 找不到 `dotnet.server.useOmnisharp` 设置项，或它被忽略 | 说明装了 **C# Dev Kit** 强制用 Roslyn。把 `settings.json` 里 `dotnet.server.useOmnisharp` 删掉，仅保留 `dotnet.defaultSolution` + 已构建的 `.g.cs`，再 `Developer: Reload Window` + `C#: Restart Language Server`；仍不行则卸载 Dev Kit（保留 "C#" 扩展）后回到 OmniSharp 路线 |
| 报缺 `PresentationFramework`/WPF 类型 | VS Installer 修复「.NET 桌面开发」负载 + .NET Framework 4.8 目标包 |
| 构建时报找不到 `packages\...\*.props` | 命令行 `nuget restore WarpKnittingCAD.sln` 后重新生成 |
| 个别文件仍红 | 执行 `OmniSharp: Reload Projects`，或在 VS 再重新生成一次 |
| VS 里 Rebuild 失败（非 CS0103 的真错误） | 把具体错误码/文本发我，单独定位，与本次误报问题分开 |

---

## 六、不改任何 C# 代码

[`MainWindow.xaml.cs`](../WarpKnittingCAD/windows/MainWindow.xaml.cs) 及全部 WPF 后台代码保持原样。改成 `FindName("VisibleSelectRectangle") as Rectangle` 之类只会破坏类型安全、增加空判断，且毫无必要——字段在真实构建产物里确实存在。
