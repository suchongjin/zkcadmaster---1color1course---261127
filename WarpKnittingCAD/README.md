# WarpKnittingCAD 开发文档

## 1. 项目概述

**WarpKnittingCAD** (织造CAD系统) 是一款用于经编织机花型设计的计算机辅助设计软件。该软件提供花型图案设计、贾卡控制、2D/3D仿真、颜色管理等功能，服务于纺织行业中的经编织造工艺设计。

| 属性 | 值 |
|------|-----|
| 项目名称 | WarpKnittingCAD |
| 程序集名称 | ZKCAD |
| 开发语言 | C# |
| 框架 | .NET Framework 4.8 / WPF |
| UI框架 | Fluent.Ribbon, Xceed WPF Toolkit |
| 目标平台 | Windows x64 |
| 当前版本 | 1.2.4 |

## 2. 技术栈

### 2.1 核心框架
| 技术 | 版本 | 用途 |
|------|------|------|
| .NET Framework | 4.8 | 运行时环境 |
| WPF | - | UI框架 |
| C# | 9.0 | 语言版本 |

### 2.2 UI框架与组件
| 库 | 版本 | 用途 |
|----|------|------|
| Fluent.Ribbon | 8.0.3 | Ribbon UI 框架 |
| ControlzEx | 4.4.0 | WPF 控件扩展/主题 |
| Xceed.Wpf.Toolkit | 4.0.2 | 扩展控件 (DockingManager等) |
| HelixToolkit.Wpf | 2.25.0 | 3D 可视化 |
| CefSharp.Wpf | 147.0.100 | 内嵌Chromium浏览器 (HTML仿真) |

### 2.3 数据访问与存储
| 库 | 版本 | 用途 |
|----|------|------|
| SqlSugar | 5.1.4.205 | ORM 框架 (主) |
| EntityFramework | 6.5.1 | Entity Framework |
| System.Data.SQLite | 2.0.2 | SQLite 数据库 |
| MySql.Data | 9.5.0 | MySQL 数据库支持 |

### 2.4 其他依赖库
| 库 | 版本 | 用途 |
|----|------|------|
| Newtonsoft.Json | 13.0.1 | JSON 序列化/反序列化 |
| Serilog | 4.3.1 | 日志记录 |
| Accord | 3.8.0 | 数学计算/机器学习 |
| Mapster | 7.3.0 | 对象映射 |
| DotNetZip | 1.12.0 | 压缩文件处理 |
| SharpZipLib | 1.4.2 | ZIP 压缩 |
| iText | 9.6.0 | PDF 生成 |
| QRCoder | 1.8.0 | 二维码生成 |
| WindowsAPICodePack | 8.0.12 | Windows API 扩展 |
| WriteableBitmapEx.Wpf | 1.6.8 | 位图处理 |
| BouncyCastle | 2.6.2 | 加密/解密 |

## 3. 项目结构

```
WarpKnittingCAD/
│
├── App.xaml / App.xaml.cs          # 应用程序入口与全局配置
├── MainWindow.xaml / MainWindow.xaml.cs  # 主窗口
├── ConfigData.settings             # 应用配置定义
├── ProgramInitHelper.cs            # 程序初始化逻辑
├── TotalSettings.cs                # 全局设置管理
├── CustomConverter.cs              # 数据转换器
├── FileRWProcess.cs                # 文件读写处理
├── ImageProcessing.cs              # 图像处理
├── ProcessData.cs                  # 数据处理
│
├── BasicPatternData/               # 基础组织数据
│   └── BorderItem.cs
│
├── CombSClass/                     # 梳栉相关类
│   ├── ColorProtectionInformation.cs  # 颜色保护信息
│   ├── CombLayerItem.cs              # 梳栉层数据
│   ├── CombPathItem.cs               # 梳栉路径
│   └── JacParameterModel.cs          # 贾卡参数模型
│
├── Components/                     # 自定义用户组件
│   └── PasswordBoxWithEye.xaml
│
├── Model/                          # 数据模型
│   ├── Commons/                    # 通用模型
│   │   ├── Pagination.cs           # 分页
│   │   ├── ReturnData.cs           # 返回数据
│   │   └── SendData.cs             # 发送数据
│   ├── Gradient/                   # 渐变相关
│   │   ├── GradientOptions.cs
│   │   └── Gradient.cs
│   └── Models/                     # 主要数据模型
│       ├── BaseModel/
│       │   └── DbBase.cs           # 数据库基类
│       ├── MachineData.cs          # 机器参数
│       ├── PatternDataInfo.cs      # 花型数据
│       ├── JacBasicPatternData.cs  # 贾卡基础组织数据
│       ├── JacBindingTemplate.cs   # 贾卡绑定模板
│       ├── JacSideTemplate.cs      # 贾卡侧模板
│       ├── User.cs                 # 用户模型
│       ├── UserLoginLog.cs         # 用户登录日志
│       ├── MaterialCharacteristics.cs  # 材料特性
│       ├── GuideBarsInfo.cs        # 导纱梳栉信息
│       ├── Warping.cs              # 整经数据
│       └── MainCoverButton.cs      # 主覆盖按钮
│
├── pages/                          # 功能页面 (XAML)
│   ├── DrawingInPage.xaml          # 绘制页面
│   ├── MaterialPage.xaml           # 材料页面
│   ├── PatternCoverPage.xaml       # 组织覆盖页面
│   ├── BindingCombPage.xaml        # 绑定梳栉页面
│   ├── SelectCombPage.xaml         # 选择梳栉页面
│   ├── CombAddSubWHPage.xaml       # 梳栉增减行列
│   ├── AddOrSubWHPage.xaml         # 增减行列页面
│   ├── SizeChangePage.xaml         # 尺寸修改页面
│   ├── SwapTheJacPage.xaml         # 交换贾卡页面
│   ├── WarpRunIn.xaml              # 送经页面
│   ├── VisualSetting.xaml          # 视觉设置
│   ├── VersionInfoWindow.xaml      # 版本信息
│   └── ...
│
├── windows/                        # 窗口 (XAML)
│   ├── MainWindow.xaml             # 主窗口
│   ├── SignInWindow.xaml           # 登录窗口
│   ├── PatternWindow.xaml          # 花型窗口
│   ├── BasicPatternWinNew.xaml     # 基本组织窗口
│   ├── ColorProtectionWindow.xaml  # 颜色保护窗口
│   ├── ColorHiddenWindow.xaml      # 颜色隐藏窗口
│   ├── ColoMarkingWindows.xaml     # 颜色标记窗口
│   ├── CombParameter.xaml          # 梳栉参数窗口
│   ├── MachineParameterWindow.xaml # 机器参数窗口
│   ├── Simulation_2DWindow.xaml    # 2D仿真窗口
│   ├── 3DEffectWindow.xaml         # 3D效果窗口
│   ├── PreviewWindow.xaml          # 预览窗口
│   ├── NewCreateWindow.xaml        # 新建窗口
│   ├── OpenFile.xaml               # 打开文件窗口
│   ├── UserManagementWindow.xaml   # 用户管理窗口
│   ├── UserCenterWindow.xaml       # 用户中心
│   ├── ConfigDataBaseWindow.xaml   # 配置数据库窗口
│   ├── LappingDataWindow.xaml      # 垫纱数据窗口
│   ├── WarpingWindow.xaml          # 整经窗口
│   ├── WidthExtensionWindow.xaml   # 宽度扩展窗口
│   ├── VampAutoArrayWin.xaml       # 鞋面自动排列
│   ├── ProcessDataWindow.xaml      # 数据处理窗口
│   ├── JacSide.xaml / JacSideTempEdit.xaml  # 贾卡侧编辑
│   ├── JacSimulationParameterSetting.xaml  # 仿真参数设置
│   ├── SmallSettingWindow.xaml     # 小设置窗口
│   ├── InputMessage.xaml           # 输入消息窗口
│   ├── ProgressBarWin.xaml         # 进度条窗口
│   └── ...
│
├── Service/                        # 服务层
│   └── UserService.cs              # 用户服务
│
├── Util/                           # 工具类
│   ├── GlobalData.cs               # 全局数据
│   ├── ColorToBrushConverter.cs    # 颜色转换器
│   ├── Extention/                  # 扩展方法
│   │   ├── Extention.bool.cs
│   │   ├── Extention.Object.cs
│   │   └── Extention.String.cs
│   └── Helper/                     # 帮助类
│       ├── ConfigHelper.cs         # 配置帮助
│       └── DbHelper.cs             # 数据库帮助
│
├── Simulation2D/                   # 2D仿真
│   └── ClsSimulation2D.cs
│
├── Simulation3D/                   # 3D仿真
│   └── Simulate3D.cs
│
├── Slm/                            # 授权/licensing模块
│   ├── SlmProcess.cs
│   ├── SlmRuntime.cs
│   ├── SSDefine.cs
│   └── SSErrCode.cs
│
├── Status/                         # 状态管理
│   └── JacSelectStatus.cs
│
├── JacTools/                       # 贾卡工具
│   ├── JacTool.cs
│   └── VampAreaSelect.cs
│
├── Language/                       # 多语言资源
│   ├── Chinese.xaml                # 中文
│   └── English.xaml                # 英文
│
├── Themes/                         # 主题
│   ├── LightTheme.xaml             # 亮色主题
│   ├── DarkTheme.xaml              # 暗色主题
│   ├── AvalonDockDarkTheme.xaml    # Dock暗色主题
│   ├── AvalonDockLightTheme.xaml   # Dock亮色主题
│   └── generic.xaml
│
├── Resources/                      # 资源文件
│   ├── UserManual.html             # 用户手册
│   ├── 用户手册.html
│   ├── Icon/                       # 图标
│   ├── JacToolBar/                 # 贾卡工具栏图标
│   ├── topToolBar/                 # 顶部工具栏图标
│   ├── CombToolBar/                # 梳栉工具栏图标
│   ├── UserManualIllustrations/    # 用户手册插图
│   └── *.cur                       # 自定义光标文件
│
└── Properties/                     # 项目属性
    ├── AssemblyInfo.cs
    ├── Resources.resx
    └── Settings.settings
```

## 4. 核心模块说明

### 4.1 应用程序入口 (App.xaml.cs)
- 应用程序启动入口
- 主题管理 (ThemeManager)
- DPI感知设置 (Per-Monitor V2)
- 全局异常处理 (UnhandledException, DispatcherUnhandledException)
- 初始化程序配置

### 4.2 程序初始化 (ProgramInitHelper.cs)
- `Init()`: 主初始化方法
- `InitGlobal()`: 初始化全局系统参数
- `InitDb()`: 初始化数据库连接
- 数据库AOP配置
- 授权模块初始化 (SlmProcess)

### 4.3 主窗口 (MainWindow.xaml.cs)
主窗口是整个应用的核心，包含以下功能：
- **文件管理**: 项目文件夹浏览、文件树形结构、文件监视
- **花型设计**: 绘制、颜色选择、组织覆盖、尺寸调整
- **贾卡控制**: 贾卡参数设置、仿真显示
- **梳栉管理**: 垫纱数据、梳栉路径
- **颜色管理**: 颜色保护、颜色隐藏、颜色标记
- **仿真**: 2D/3D仿真显示
- **用户管理**: 登录、用户中心

### 4.4 数据模型 (Model/Models/)
- **DbBase**: 所有数据表的基类，包含Id(雪花ID)、CreateTime、CreatorRealName等通用字段
- **MachineData**: 机器参数配置
- **PatternDataInfo**: 花型数据信息
- **JacBasicPatternData**: 贾卡基础组织数据
- **User**: 用户信息

### 4.5 工具类 (Util/)
- **GlobalData**: 全局数据常量与配置
- **ConfigHelper**: 配置文件读取 (加密的config.data)
- **DbHelper**: 数据库操作封装 (单例模式)
- **扩展方法**: bool、Object、String的扩展方法

### 4.6 仿真模块
- **Simulation2D**: 2D仿真 (ClsSimulation2D.cs)
- **Simulation3D**: 3D仿真 (Simulate3D.cs)
- 基于CefSharp的HTML仿真 (embedded/combsimulation.html)

### 4.7 授权模块 (Slm/)
- SlmProcess: 授权处理
- SlmRuntime: 授权运行时
- 配置文件加密/解密 (AES)

## 5. 数据库设计

### 5.1 数据库类型
- 支持 SQLite 和 MySQL
- 通过配置文件指定数据库类型

### 5.2 ORM框架
- SqlSugar 5.1.4.205
- 支持代码优先 (CodeFirst)
- 雪花算法生成主键ID

### 5.3 数据表基类
所有数据表继承 `DbBase`，包含以下字段：
| 字段 | 类型 | 说明 |
|------|------|------|
| Id | long | 主键 (雪花ID) |
| CreateTime | DateTime | 创建时间 |
| CreatorRealName | string | 创建人姓名 |
| ModifyRealName | string | 修改人姓名 |
| ModifyTime | DateTime | 修改时间 |
| PIndex | int | 排序 |
| Ver | long | 版本号 |
| Enable | bool | 是否可用 |
| Remark | string | 备注 |

## 6. 配置文件

### 6.1 config.data
- 加密的JSON配置文件
- 使用AES算法解密
- 包含数据库连接字符串、系统参数等

### 6.2 ConfigData.settings
- WPF应用设置文件
- 生成 ConfigData.Designer.cs

### 6.3 主要配置项
| 配置项 | 说明 |
|--------|------|
| DbType | 数据库类型 |
| BaseDb | 数据库连接字符串 |
| WorkerId | 雪花算法工作ID |
| OpDbModify | 是否允许修改数据库表结构 |
| Exfname | 授权函数名 |
| DecryptPassWord | 解密密码 |
| ZkpZipPassword/Config/Process | 零配相关ZIP密码配置 |
| KmoJacFileName/KmoElFileName | KMO文件名称 |

## 7. 编译与运行

### 7.1 环境要求
- Windows 10/11
- Visual Studio 2019+
- .NET Framework 4.8 SDK
- x64 构建平台

### 7.2 编译步骤
1. 打开 `WarpKnittingCAD.sln`
2. 选择 `x64 | Release` 配置
3. 还原 NuGet 包
4. 编译项目

### 7.3 构建配置
| 配置 | 说明 |
|------|------|
| Debug/AnyCPU | 调试模式 |
| Release/AnyCPU | 发布模式 |
| Debug/x64 | 64位调试 (启用ENABLE_PATTERN, ENABLE_TRPPLE_JAC, ENABLE_DSSJ) |
| Release/x64 | 64位发布 |

### 7.4 预编译符号
- `ENABLE_PATTERN`: 启用花型功能
- `ENABLE_TRPPLE_JAC`: 启用三贾卡
- `ENABLE_DSSJ`: 启用双梳经纱
- `ENABLE_DOUBLE_JAC`: 双贾卡模式 (4张图)
- `ENABLE_TRPPLE_JAC`: 三贾卡模式 (6张图)

## 8. 功能模块

### 8.1 花型设计
- 基本组织设计
- 组织覆盖设置
- 尺寸修改
- 增减行列
- 鞋面区域选择
- 颜色标记与保护

### 8.2 贾卡控制
- 贾卡参数设置
- 贾卡侧编辑
- 贾卡仿真
- 基础链块编辑

### 8.3 梳栉管理
- 垫纱数据输入
- 梳栉路径设置
- 导纱梳栉配置
- 整经数据

### 8.4 仿真
- 2D仿真 (HelixToolkit)
- 3D仿真
- HTML嵌入式仿真 (CefSharp)

### 8.5 用户管理
- 用户登录
- 用户中心
- 用户管理
- 登录日志

### 8.6 多语言支持
- 中文
- 英文

### 8.7 主题支持
- 亮色主题 (Light Theme)
- 暗色主题 (Dark Theme)

## 9. 开发规范

### 9.1 命名规范
- 类名: PascalCase
- 方法名: PascalCase
- 私有字段: camelCase
- 公共属性: PascalCase
- 常量: PascalCase

### 9.2 文件命名
- XAML文件: PascalCase
- 代码文件: PascalCase
- 资源文件: PascalCase

### 9.3 日志规范
使用Serilog记录日志：
```csharp
Log.Information("消息");
Log.Error(ex, "错误消息");
Log.Warning("警告消息");
Log.Debug("调试消息");
```
日志输出到程序目录下的 `Logging/` 文件夹，按天分割。

## 10. 发布与部署

### 10.1 发布路径
网络路径: `\\zkcadmaster\WarpKnittingCAD\bin\x64\Release\app.publish\`

### 10.2 版本格式
`1.2.4.x` (x为自动递增)

### 10.3 部署方式
- ClickOnce 发布
- 手动复制发布文件

## 11. 常见问题

### 11.1 数据库连接失败
检查 `config.data` 配置文件是否正确解密

### 11.2 授权失败
检查授权模块初始化是否正常，查看日志文件

### 11.3 界面显示异常
检查DPI设置，尝试切换主题

## 12. 联系方式

- 仓库: [zkcad_master](https://github.com/Alancxb/zkcad_master.git)
- 分支: main/master