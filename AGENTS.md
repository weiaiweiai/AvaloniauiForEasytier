# 项目协作记忆

## 项目定位

- `AvaloniauiForEasytier` 是 EasyTier 的跨平台桌面控制台，使用 Avalonia UI 和 SukiUI 构建。
- 程序必须同时适配 Linux 和 Windows；新增功能需要考虑两个平台的启动、路径、进程、权限、网络和窗口行为差异。
- 默认使用 .NET/Avalonia 的跨平台 API，避免直接依赖 Windows 专属 API、注册表、PowerShell、盘符路径或仅 Linux 可用的 Shell 命令；确需平台差异时必须隔离到平台适配层。
- 文件路径使用 `Path.Combine` 等跨平台 API，进程启动、系统托盘、开机启动和应用退出行为不得假设单一操作系统。
- 发布必须支持 Windows x64 与 Linux x64，并同时提供“单文件自包含”和“Native AOT 自包含”两种模式。Avalonia/Skia 的 AOT 输出可能包含本机图形旁置库；两个平台分别在对应操作系统上执行 AOT 发布，不假设可以跨操作系统编译。
- 这是桌面端软件，不按网页后台、营销站点或响应式 Web 页面设计。
- 桌面界面使用顶部导航、可调整大小的工作区、表格、属性面板、输出窗口和状态栏。
- 所有窗口继承 `SukiWindow` 但去掉系统装饰（`WindowDecorations="None"`、`IsTitleBarVisible="False"`），拖动与窗口按钮由自绘 `Controls/CaptionBar` 承担；构造函数调 `BorderlessWindow.Attach(this)`，Windows 下补边缘缩放手柄并限制最大化到工作区，Linux 由 SukiUI 自带手柄。新窗口照此接法。
- 避免网页式大标题、大面积留白、营销文案、巨大指标卡片和装饰性卡片堆叠。
- 界面模式 `UiMode`：简单模式为紧凑悬浮窗 `FloatingWindow`（只能通过房间对接码创建或加入网络，工具页以 `ToolWindow` 独立打开），复杂模式为完整控制台 `MainWindow`（首页、网络、服务器列表、系统日志、设置、关于）；页面只放真实数据与真实导航，不恢复静态演示行。

## Avalonia 与 SukiUI

- 项目当前使用 Avalonia `12.0.4`。
- 项目使用 SukiUI `7.0.1`，不要降回 SukiUI `6.x`；SukiUI `6.x` 依赖 Avalonia 11，会导致 `Avalonia.Controls.Chrome.TitleBar` 类型加载异常。
- `MainWindow` 继承 `SukiUI.Controls.SukiWindow`，应用主题使用 `SukiUI.SukiTheme`。
- 当前项目对 XAML 字符串事件绑定存在运行时兼容问题。不要在窗口 XAML 中使用 `Click="方法名"`；给控件设置 `x:Name`，在代码后置构造函数中使用强类型事件订阅（例如 `Button.Click += Handler`）。
- 修改 Avalonia XAML 后必须进行编译检查，并尽量做一次实际启动检查。

## 编码风格（硬规则，违者返工）

- **三元只允许单行，且严禁嵌套、分支禁内嵌计算**：三元套三元一律禁止，改 if/else 或提前算好再取值；分支里禁塞 LINQ 链/多步算式等需要动脑拆解的运算——先在外部算好存局部变量，三元分支只放现成变量或简单取值；`??` 折行不受限。
- **朴素写法优先，禁复杂语法与冷门特性**：switch 表达式、`is A or B` 模式匹配、`[^n]`/`[..n]` 范围索引、Span/ref struct、原始字符串 `"""`、`??=`、`await foreach`、带默认参数的 lambda、字段型元组当数据结构等一律改传统写法；确有更优写法时只写注释“此处可用 *** 写法”。
- **一文件一类型**，文件名=类型名，严禁合并多类/多枚举。
- **方法体标准展开**（大括号 + return），不用表达式体 `=>` 折叠；**禁脚本批量改文件**，逐个编辑工具修改。
- **XML 注释中文且三行展开**（禁单行 `<summary>x</summary>`）：每个方法含私有/内部都要 summary/param/returns（param 含“含义、数据类型、取值范围、是否必填”）；业务 `if/else` 判断前加 `//` 中文注释说明判断内容；方法内 bool 声明加注释；实体赋值行尾 `// 字段含义`。
- **善用枚举，不要用字符串做业务判断**；持久化为字符串的字段只在存取处映射，判断一律走枚举。
- **Nullable enable 全库 0 警告**：新代码必须过可空检查。
