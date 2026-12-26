# AvaloniauiForEasytier 设计与功能说明

## 1. 文档范围

本文档描述 `AvaloniauiForEasytier` 当前代码中的实际设计与功能状态，基准版本为 `0.1.0`，核对日期为 2026-09-24。

文档使用以下状态标识：

| 状态 | 含义 |
| --- | --- |
| 已实现 | 已有真实业务逻辑或真实数据流，可以实际使用 |
| 部分实现 | 核心链路已接通，但部分控件、数据或边界能力尚未实现 |
| 界面预留 | 已完成桌面端布局和视觉设计，但尚未绑定真实数据或操作 |
| 备用实现 | 代码中存在，但当前主窗口没有采用 |

本文档不会把 XAML 中的静态示例数据、未绑定按钮或占位状态描述为已实现功能。

## 2. 产品定位

`AvaloniauiForEasytier` 是用于管理 EasyTier 虚拟网络服务的跨平台桌面控制台，目标平台为 Windows x64 和 Linux x64。

应用采用传统桌面软件结构：

- 使用系统可调整大小的主窗口和 SukiUI 标题栏。
- 使用紧凑侧边导航切换工作页面。
- 使用可拖动的分隔条调整侧边栏与工作区宽度。
- 使用表格、属性区、输出窗口和底部状态栏组织信息。
- 不采用网页后台式的大面积卡片、营销文案或自定义透明拖动区。

## 3. 技术基线

| 组件 | 当前版本或方案 | 用途 |
| --- | --- | --- |
| .NET | .NET 10 | 应用运行时和跨平台基础 API |
| Avalonia UI | 12.0.4 | 跨平台桌面 UI 框架 |
| SukiUI | 7.0.1 | 窗口、主题和视觉组件 |
| NLog | 5.4.0 | 应用日志入口、控制台输出和文本日志 |
| FreeSql | 3.5.308 | SQLite 数据访问和表结构同步 |
| FreeSql.Provider.Sqlite | 3.5.308 | SQLite 数据库提供程序 |
| EasyTier FFI | 本机旁置库 | 创建、运行和删除 EasyTier 网络实例 |

项目启用了可空引用类型、Avalonia 编译绑定和不安全代码，以支持 AOT 兼容的原生函数调用。

## 4. 总体架构

```text
Program
  ├─ 初始化 ApplicationLogging
  └─ 启动 Avalonia 桌面生命周期
       └─ App
           └─ MainWindow（SukiWindow）
               ├─ NetworkView ──网络列表/详情、提供 TOML──┐
               ├─ HomeView ─────总览与批量启停───────────┤
               ├─ ServersView ──服务器地址簿─────────────┤
               ├─ LogsView ─────订阅状态和运行时输出─────┤
               └─ EasyTierFfiRuntime                    │
                    └─ EasyTierNative                   │
                         └─ easytier_ffi 本机库 ◀────────┘

ApplicationLogging
  ├─ Trace 至 Fatal ──> 控制台
  ├─ Trace 至 Fatal ──> logs/application-YYYY-MM-DD.log
  └─ Error 与 Fatal ──> 异步 FreeSql 目标 ──> application.db/CriticalLogs
```

### 4.1 启动与退出顺序

1. `Program.Main` 在创建 Avalonia 应用前初始化日志模块。
2. `App` 加载 SukiUI 绿色浅色主题，并创建 `MainWindow`。
3. `MainWindow` 初始化 `NetworkProfileRepository`、`ServerEndpointRepository`、`ApplicationSettingsRepository` 和 `NetworkRuntimeManager`，从 `application.db` 读取全部网络、服务器地址和应用设置。
4. 首页、网络页、系统日志页和主窗口共享同一个多实例管理器，每个 `InstanceName` 对应一个独立 FFI 运行时。
5. 主窗口关闭时依次停止并释放全部运行时；应用启动时会自动启动标记为 `AutoStart` 的配置。
6. Avalonia 生命周期结束后关闭 NLog，等待异步目标刷新，再释放 FreeSql。

### 4.2 运行时抽象

`IEasyTierRuntime` 是界面与 EasyTier 实现之间的统一边界，提供：

- `StatusChanged`：运行状态变化事件。
- `OutputReceived`：运行时输出事件。
- `Status`：当前状态。
- `IsRunning`：是否正在运行。
- `ExecutablePath`：当前 FFI 库或 Core 可执行文件路径。
- `LastMessage`：最近一次状态说明。
- `StartAsync`：启动运行时。
- `StopAsync`：停止运行时。
- `DisposeAsync`：释放运行时。

运行状态包含 `Stopped`、`Starting`、`Running`、`Stopping` 和 `Failed`。

当前主窗口实际使用 `EasyTierFfiRuntime`。`CoreProcessManager` 是外部进程模式的备用实现，不是主窗口当前的执行路径。

## 5. 主窗口设计

### 5.1 窗口属性

| 项目 | 当前设计 |
| --- | --- |
| 窗口类型 | `SukiWindow` |
| 标题 | EasyTier 桌面控制台 |
| 默认尺寸 | 1280 × 780 |
| 最小尺寸 | 1000 × 650 |
| 调整大小 | 允许 |
| 启动位置 | 屏幕居中 |
| 标题栏 | 使用 SukiUI 标题栏 |
| 主题 | 浅色、绿色主题 |

### 5.2 设计令牌与共享样式

桌面端的配色和控件样式集中在 `Styles/DesktopTheme.axaml`，由 `App.axaml` 在 SukiUI 主题之后引入，因此可以覆盖默认视觉。

该文件提供两类内容：

- 设计令牌：工作区与面板底色、描边、文本层级、侧边导航配色、强调色和状态色，统一以 `App` 前缀命名，供 XAML 通过 `DynamicResource` 引用。
- 共享样式类：页面标题与说明、区块标题、字段标签、弱化说明、等宽文本、面板与面板头、命令按钮（`toolbar`、`accent`、`outline`、`danger`、`icon`、`row-action`）、表格表头与数据行、状态徽标、表单控件、侧边导航按钮、二级列表条目、状态栏文字与分隔符、空状态文字。

页面不再各自重复定义相同样式；只有页面独有的样式（例如网络页的条目容器和日志页的日志行）保留在对应 `UserControl.Styles` 中。

状态徽标通过追加 `running`、`warning`、`danger` 类切换底色与文字色，代码后置按运行状态增删类名，因此运行中的网络不会再显示为橙色警告底色。

可点击的表格行使用 `Border` 而非 `Button` 承载内容并订阅 `PointerPressed`：`Button` 模板会按内容宽度收缩，导致行内容无法与表头列对齐。

### 5.3 侧边导航

侧边栏分为“工作区”和“应用”两组：

- 工作区：首页、网络、服务器列表、系统日志
- 应用：设置、关于

每个页面在主窗口构造时只创建一次。导航时复用页面实例，因此用户在网络页输入但尚未保存的文本，在页面切换后仍会保留到当前窗口关闭。

导航事件全部在代码后置中通过强类型 `Click` 订阅注册，没有使用 XAML 字符串事件绑定。

### 5.4 可调整与可收起侧边栏

侧边栏初始宽度为 184 像素，可拖动范围为 84 至 280 像素，侧边栏与内容区之间放置 4 像素宽的 `GridSplitter`。用户可以按桌面软件习惯横向调整导航区与工作区的占比。

侧边栏标题栏提供收起按钮：收起后宽度固定为 62 像素，logo 和收起按钮纵向居中排列，导航按钮只显示居中的图标（悬停显示页面名称提示），分组标题、底部 Core 卡片和分隔条隐藏，整体呈现标准图标栏样式；展开时恢复原有的水平头部和按钮文字。收起时同步放开列的最小宽度限制，否则固定宽度会被最小宽度顶回展开尺寸。展开和收起两种模式下导航按钮均不绘制描边，选中态使用填充底色标识。收起状态仅保存在当前窗口内存中，重启后恢复展开。

### 5.5 底部状态栏

| 信息 | 当前状态 |
| --- | --- |
| 服务状态与颜色 | 已实现；显示运行中网络数量并跟随多实例状态变化 |
| 网络数量 | 已实现；显示“网络 运行中数 / 已保存总数” |
| Core/FFI 文件名 | 已实现；显示当前原生库文件名，悬停显示完整路径 |
| 原生库状态 | 已实现；按文件是否存在显示“原生库就绪”或“原生库缺失” |

上传和下载速度、工作状态等无真实数据来源的占位信息已从状态栏移除，待接入实时统计后再恢复。

## 6. 页面功能

### 6.1 首页

首页是本机网络总览，提供整体状态汇总、网络快照、批量启停和最近活动。

#### 已实现功能

- 汇总卡片：服务状态（运行中 X / Y 个网络，带状态圆点，运行中时数值使用绿色）、网络总数、自动启动网络数。
- 网络快照：带表头的表格，每行一个已保存网络，按列显示网络名称、虚拟网段（未填写时显示“自动分配”）和状态徽标；点击行切换到“网络”页并打开该网络详情。
- 没有已保存网络时显示居中空状态，引导用户到“网络”页新建。
- “启动全部”按数据库全部网络启动；“停止全部”只停止当前应用管理的网络；批量操作期间禁用两个按钮，避免重复提交。
- 最近活动区域订阅 `NetworkRuntimeManager.OutputReceived`，保留最近 6 条真实输出，格式为 `[HH:mm:ss] 实例名：消息`，时间列使用等宽字体纵向对齐，错误输出以红色显示；批量操作异常也写入该区域。
- 运行时事件可能来自后台线程，页面通过 `Dispatcher.UIThread` 切回 UI 线程更新控件。

#### 界面预留功能

- 在线节点、本机虚拟 IP、连接质量等单网络统计数据没有接入 EasyTier 实时数据，当前页面不展示这些占位内容。

### 6.2 网络

网络页以网络为主体，采用“二级边栏 + 详情工作区”结构；左侧常驻网络列表用于选择网络，右侧详情页集中对该网络的运行控制、参数配置以及节点和路由查看。

#### 二级边栏（网络列表）

- 侧边栏标题栏提供“新建网络”入口。
- 每个条目显示网络名称、状态圆点、状态文字和网段摘要；选中条目高亮。
- 条目右侧提供图标形式的快捷启停按钮：运行中显示停止、其余显示启动，启动中和停止中禁用；点击快捷按钮只启停对应网络，不切换选中网络。
- 正在编辑未保存的新网络时，列表顶部显示“未保存”临时条目。
- 没有已保存网络时显示引导文本。

#### 详情工作区

- 未选择网络时显示居中空状态，包含图标、说明和“新建网络”按钮。
- 头部：网络名称（未保存的新网络标注“未保存”）、实例名称、状态徽标（底色随运行状态变化）、“启动网络/停止网络”和“删除”按钮；删除使用危险样式，运行中的网络禁用删除。
- 二级边栏与详情区之间使用 1 像素分隔线，不再各自包裹独立面板边框，减少嵌套描边。
- 节点和路由表格在没有数据时保留表头，并在表头下方显示居中占位说明。
- “配置”标签页：网络参数编辑器（基础信息、地址分配、连接参数）和“保存网络”按钮；运行中的网络禁止保存修改。DHCP 开启时静态地址输入框只读，关闭 DHCP 且未填写静态地址时禁止保存。
- “节点”和“路由”标签页展示实时数据：节点表格列出节点 ID、主机名称（本机标注）、虚拟地址、路径延迟、丢包率、隧道类型和上/下行流量；路由表格列出节点 ID、主机名称、虚拟地址、下一跳（直连或中转节点）、跳数、路径延迟和版本。详情头部同时显示 FFI 上报的本机虚拟地址，DHCP 等待期间显示“等待网络分配”。
- 数据通过 FFI `collect_network_infos` 采集并解析为网络快照，仅在实例处于运行状态时读取；进入标签页、点击“刷新”或状态变化时立即刷新，详情可见时每 5 秒自动刷新。
- 实例未运行、尚未保存或没有上报数据时，表格显示对应的占位说明；解析或采集失败记录警告日志并显示失败提示。
- 新建网络直接进入详情编辑；切换到其他网络或删除时未保存的编辑内容被放弃。

#### 已接入 FFI 的字段

| 界面字段 | TOML 字段 | 处理规则 |
| --- | --- | --- |
| 实例名称 | `instance_name` | 每个网络必须唯一；缺失时 EasyTier 会回退为 `default`，导致多网络实例冲突 |
| 地址分配开关 | `dhcp` | 由网络配置中的 `DhcpEnabled` 独立控制；开启时写入 `dhcp = true`，关闭时写入 `dhcp = false` |
| 虚拟网络名称 | `network_identity.network_name` | 以内联表写入，空值时使用 `easytier`；界面中与认证密钥同行展示 |
| 认证密钥 | `network_identity.network_secret` | 非空时写入内联表；界面中与虚拟网络名称同行展示 |
| 虚拟网段 | `ipv4` | 仅在关闭 DHCP 且填写静态地址时写入；开启 DHCP 时保留界面中的地址文本但不写入 TOML |
| 信令服务器地址 | `peer[].uri` | 勾选服务器地址簿条目，去重后写入内联表数组 |
| 本机节点名称 | `hostname` | 非空时写入 |

生成配置时始终追加：

```toml
listeners = []
```

该默认值用于避免用户没有配置入口节点时意外监听外部地址。所有字符串在写入 TOML 前会转义反斜杠和双引号。键名与 `easytier-core` 的 TOML `Config` 结构一致：`instance_name`、`network_identity` 内联表和 `peer` 数组；网络标识使用内联表是为了保持全部键在 TOML 根表中，避免表头改变后续键的归属。

配置保存到 `application.db` 的 `NetworkProfiles` 表，运行时启动时从配置对象生成 TOML；同一进程中多个网络由 `NetworkRuntimeManager` 独立管理。

从旧版本升级时，如果 `NetworkProfiles` 尚无 `DhcpEnabled` 列，应用会按原有语义迁移：`Ipv4` 为空的配置开启 DHCP，已有静态 `Ipv4` 的配置关闭 DHCP；迁移只执行一次，不覆盖用户后续选择。

#### 与生成配置的关系

- 界面上的全部配置控件均已落库并参与配置生成或应用逻辑。
- 启动时自动连接只影响应用启动流程，不写入 TOML。
- 连接模式、启用 IPv6、允许局域网转发和自定义启动参数等未实现的占位控件已从界面移除，待功能真正落地时再恢复。

#### 服务器地址簿集成

- 配置标签页的连接参数区以“信令服务器地址”勾选列表直接展示服务器地址簿条目，勾选即纳入网络，取消勾选后保存即移除。
- 配置中已保存但不在地址簿中的地址以“自定义地址”条目保留，避免数据丢失。
- 服务器地址簿在“服务器列表”页维护；打开或切换网络详情时按最新地址簿重建列表。

#### 已实现功能

- 新建网络、二级边栏网络列表读取与选择。
- 保存、删除网络并写入 `application.db`；校验 `InstanceName` 在网络列表中唯一。
- 详情头部的单独启停；运行中的网络禁止保存修改和删除。
- 信令服务器地址以勾选列表方式选择并随保存写入数据库；保存网络时逐行校验地址格式（与服务器列表共用 `PeerAddressValidator`），格式错误时提示并阻止保存。

导入和导出按钮仍是界面预留功能。

### 6.3 服务器列表

服务器列表页维护可复用的入口节点地址簿，供网络配置勾选。

#### 已实现功能

- 表格列：名称、节点地址、添加时间、操作（编辑/删除）。
- “添加服务器”进入新增状态；点击行内“编辑”把条目载入底部编辑区。
- 底部编辑区提供名称、地址输入和“保存”“取消”；名称和地址必填。
- 地址格式由 `PeerAddressValidator` 校验：必须是带协议的绝对地址，协议限 EasyTier 支持的 tcp、udp、ws、wss、wg、quic、faketcp、ring、txt、http、https、srv，必须有主机名，显式端口须在 1 到 65535 之间；格式错误时在编辑区提示原因且不落库。
- 保存写入 `application.db` 的 `ServerEndpoints` 表。
- 删除地址簿条目不会修改已保存网络中的入口节点地址文本；网络保存的是地址快照。

### 6.4 系统日志

系统日志页通过工具条的来源下拉框在两种视图之间切换：“实时输出”展示 `NetworkRuntimeManager.OutputReceived` 事件；“历史日志”读取 NLog 文本日志文件或 SQLite 关键日志表。

#### 已实现功能

- 订阅多实例管理器的输出事件，并在每行显示所属实例名称。
- 订阅共享运行时的状态事件，更新状态指示灯颜色和“已停止、启动中、运行中、停止中、异常”文字提示。
- 将输出格式化为 `[HH:mm:ss.fff] LEVEL [实例名] 消息`，使用等宽字体。
- 标准错误显示为红色，系统消息使用强调色，普通输出使用常规颜色。
- 输出缓冲区最多保留 1000 条记录；超出后丢弃最早一条并同步移除对应日志行。
- “清空”按钮清空缓冲区、日志行和事件详情，不会删除文本日志文件或数据库记录。
- 级别筛选（全部、信息、系统、错误）按 `CoreOutputKind` 过滤；文本筛选按实例名称和消息内容做忽略大小写包含匹配。筛选条件变化时按缓冲区重建日志行。
- 点击日志行在右侧事件详情显示完整内容、级别、精确时间和来源实例；选中行高亮。
- “暂停滚动”切换自动滚动状态，按钮文字与底部状态同步；恢复滚动时立即跳到末尾。
- “导出日志”通过系统保存对话框把当前筛选结果写入 UTF-8 文本文件；没有符合条件的记录时不创建空文件。
- 底部状态条按缓冲区动态统计信息、系统和错误条数，并在启用筛选时显示“筛选后显示 X / Y 行”。
- 跨线程输出通过 Avalonia UI 调度器追加到页面。
- 历史日志视图：来源下拉框首项为“关键日志（数据库）”（`CriticalLogs` 表最近的记录），其余为按日期倒序的 `logs/application-yyyy-MM-dd.log` 文件；默认选中最新的文本日志文件，“刷新列表”重新读取文件列表并重新加载。
- 单个来源最多保留 5000 条最新记录：文本日志由 `LogHistoryService` 逐行流式解析 `时间|级别|记录器|消息` 行首格式，异常堆栈等续行归并到上一条记录；关键日志表按主键倒序读取后反转为时间升序。
- 历史视图复用级别筛选、文本筛选（按来源和正文匹配）、事件详情（级别显示实际级别文本、时间、来源和完整正文）、清空和导出；行内只显示正文第一行。历史视图下实时输出仍进入缓冲区，切回实时视图后恢复显示。

### 6.5 设置

设置页按类别组织常规设置表单，左侧类别导航分为“常规”“外观”和“通知”三类，点击类别切换右侧内容区。

| 类别 | 包含设置 |
| --- | --- |
| 常规 | 开机启动、最小化到托盘、启动后检查更新 |
| 外观 | 主题（跟随系统、浅色、深色）、界面密度（舒适、紧凑） |
| 通知 | 服务状态变化通知、通知级别 |

#### 已实现功能

- 常规设置的全部七项保存到 `application.db` 的 `ApplicationSettings` 表（全局仅一行）。
- 开机启动已实际生效：保存时通过 `LaunchAtLoginService` 写入或删除系统启动项（Windows 为当前用户启动文件夹中的 Internet 快捷方式 `EasyTierDesktop.url`，Linux 为用户 `autostart` 目录中的 `EasyTierDesktop.desktop`）；进入设置页时以启动项是否存在回填开关，当前平台不支持时禁用开关；写入失败时其他设置照常保存，开关恢复为系统实际状态并提示原因。
- 进入设置页时从数据库读取设置并回填控件；首次运行自动写入默认设置行。
- “保存设置”按钮把界面值写入数据库，并在按钮旁显示保存结果和最后修改时间；读取或保存失败时提示并记录错误日志。
- 左侧类别点击切换右侧设置分区、标题和说明，并同步类别按钮选中态。
- 各类别下方标注哪些设置项当前仅保存值、实际行为尚未接入。

#### 界面预留功能

- 托盘、更新、主题、密度和通知设置已持久化，但尚未应用到实际行为（托盘驻留、更新检查、动态主题、界面密度和系统通知未实现）。
- 核心服务、网络行为、日志与诊断等没有对应设置项的空类别已从界面移除，待设置项落地后再恢复。

### 6.6 关于

关于页展示产品信息以及从程序集和运行环境动态读取的版本详情。

| 字段 | 数据来源 |
| --- | --- |
| 应用版本 | 程序集信息版本号，构建时由基础版本、Git 提交总数与提交哈希生成，形如 `0.1.0.38+de8779b`；属性不可用时回退到程序集版本号 |
| 运行框架 | `RuntimeInformation.FrameworkDescription` |
| 界面框架 | Avalonia 程序集版本号 |
| 主题组件 | SukiUI 程序集版本号 |
| 当前系统 | `RuntimeInformation.OSDescription` |
| 处理器架构 | `RuntimeInformation.ProcessArchitecture` |
| EasyTier 原生库 | 按 `NetworkRuntimeManager.NativeLibraryPath` 检测文件是否存在，存在时显示文件大小 |

产品名称、定位和说明文字仍为静态文本。

## 7. EasyTier FFI 设计

### 7.1 原生库定位

运行时从软件根目录加载原生库：

| 平台 | 文件名 |
| --- | --- |
| Windows | `easytier_ffi.dll` |
| Linux | `libeasytier_ffi.so` |

原生调用使用 `LibraryImport` 和 UTF-8 字符串封送，以兼容 Native AOT。

Windows 上创建虚拟网卡还依赖旁置的 `wintun.dll`。EasyTier 核心创建网卡前按库名查找该文件，查找范围是进程所在目录、系统目录、工作目录和 PATH；由 `dotnet` 宿主加载 dll 启动（例如 VS Code 调试、`dotnet run`）时进程目录不是软件根目录，工作目录和 PATH 中通常也没有该文件，按名查找会失败，虚拟网卡无法创建。因此 `NetworkRuntimeManager` 初始化时在 Windows 上按完整路径预加载软件根目录中的 `wintun.dll`，使核心后续按名查找命中该副本；文件缺失或加载失败只记录错误日志，不阻断启动。

### 7.2 已声明的 FFI 函数

| 函数 | 用途 |
| --- | --- |
| `parse_config` | 解析 TOML 配置 |
| `run_network_instance` | 创建并运行网络实例 |
| `delete_network_instance` | 按实例名称删除网络实例 |
| `collect_network_infos` | 采集全部实例的节点和路由运行信息 JSON |
| `get_error_msg` | 读取当前线程的 FFI 错误信息 |
| `free_string` | 释放 FFI 返回的错误字符串 |

### 7.3 启动流程

1. 使用 `SemaphoreSlim` 串行化启动、停止和释放操作。
2. 检查运行时是否已释放；释放后禁止再次调用。
3. 已运行时直接返回成功，避免重复创建实例。
4. 存在上次停止失败遗留的活动实例时，先调用 `delete_network_instance` 删除；删除失败则进入失败状态并保留活动实例名，下次启动继续清理。
5. 从网络页详情读取 TOML 和实例名称。
6. 检查配置和实例名称是否为空。
7. 在线程池线程中依次调用 `parse_config` 和 `run_network_instance`。
8. FFI 失败时在同一工作线程读取错误信息，保证线程本地错误信息有效。
9. 成功后锁存实例名称，并发布 `Running` 状态和系统输出。

### 7.4 停止流程

1. 以启动成功时锁存的实例名称作为停止依据：没有活动实例时直接同步为 `Stopped`。
2. 发布 `Stopping` 状态，将 UTF-8 实例名封送为原生指针数组。
3. 调用 `delete_network_instance` 删除一个实例。
4. 释放所有手工分配的原生内存。
5. 成功后清空活动实例名，并发布 `Stopped` 状态。
6. 删除失败时保留活动实例名并发布 `Failed` 状态；由于判断依据不是运行状态，此时仍可再次停止，不会出现实例仍在运行却被判定为“未运行”的情况。

释放运行时（`DisposeAsync`）会先等待进行中的启动或停止完成，再按活动实例决定是否删除，因此停止失败后退出应用也不会遗留实例。多实例管理器释放时在同一操作门内停止并释放全部运行时，并拦截重复或并发的释放调用。

### 7.5 错误处理

- 配置获取异常、原生库缺失、入口点缺失、架构不匹配和其他未预期异常都会进入失败状态。
- 启停失败会发布运行时错误输出，使首页、状态栏和系统日志页同步更新。
- 关键异常通过 NLog 记录为 `Error`，因此会进入文本日志和 SQLite。
- 启动或停止取消会记录为 `Warn`，不会写入 SQLite，并按活动实例是否存在把状态恢复为 `Running` 或 `Stopped`，不会停留在 `Starting` 或 `Stopping`。

## 8. 外部进程备用运行时

`CoreProcessManager` 提供不经过 FFI、直接运行 `easytier-core` 可执行文件的备用实现，当前主窗口没有使用它。

其能力包括：

- 在显式路径、软件根目录、当前工作目录和系统 `PATH` 中查找 Core。
- Windows 优先查找 `easytier-core.exe`，Linux 优先查找 `easytier-core`。
- 使用 `ProcessStartInfo.ArgumentList` 安全传递参数。
- 禁用 Shell 执行并隐藏控制台窗口。
- 重定向标准输出和标准错误，并逐行发布到 `OutputReceived`。
- 支持启动、停止、重启、自然退出和异常退出状态处理。
- 停止时终止整个进程树，避免派生进程残留。

该类目前主要被首页和系统日志页的无参数设计器构造函数使用，不参与正常主窗口运行。

## 9. 日志系统

### 9.1 初始化位置

日志模块在 Avalonia 初始化之前启动，在应用生命周期结束之后关闭。这样可以覆盖应用创建过程，并在退出时刷新异步数据库目标。

### 9.2 文本日志

所有发送到 NLog 的 `Trace` 至 `Fatal` 日志会同时写入控制台和文本文件。

路径：

```text
<软件根目录>/logs/application-YYYY-MM-DD.log
```

格式：

```text
时间|级别|记录器名称|消息 异常详情
```

按日期生成文件；应用启动时删除超过 30 天（常量 `LogRetentionDays`）的文本日志文件，文件名按 `application-yyyy-MM-dd.log` 解析日期，无法解析的文件保持不动。没有单文件大小上限和自动归档数量。

### 9.3 SQLite 关键日志

只有 `Error` 和 `Fatal` 级别通过 NLog 的异步目标写入 SQLite。普通运行信息不会进入数据库。

`CriticalLogs` 记录在应用启动时与文本日志同步清理，删除 `OccurredAt` 早于 30 天前的记录；清理失败只记录警告，不影响日志目标和数据库可用性。

数据库路径：

```text
<软件根目录>/application.db
```

数据库使用通用文件名，承载关键日志和网络、服务器、应用设置等应用数据；当前创建 `CriticalLogs`、`NetworkProfiles`、`ServerEndpoints` 和 `ApplicationSettings` 四张表。

`CriticalLogs` 表结构：

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `Id` | `long`，自增主键 | 唯一标识日志记录 |
| `OccurredAt` | `DateTime` | 日志发生时间 |
| `Level` | `string`/SQLite `TEXT` | `Error` 或 `Fatal` 等级 |
| `Logger` | `string`/SQLite `TEXT` | 记录器或模块名称 |
| `Message` | `string`/SQLite `TEXT` | 格式化后的日志正文 |
| `Exception` | 可空 `string`/SQLite `TEXT` | 完整异常详情 |

`NetworkProfiles` 表结构：

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `Id` | `long`，自增主键 | 唯一标识网络配置 |
| `ProfileName` | `string`/SQLite `TEXT` | 网络显示名称 |
| `InstanceName` | `string`/SQLite `TEXT` | EasyTier FFI 唯一实例名 |
| `NetworkName` | `string`/SQLite `TEXT` | 虚拟网络名称 |
| `NetworkSecret` | 可空 `string`/SQLite `TEXT` | 认证密钥 |
| `Ipv4` | 可空 `string`/SQLite `TEXT` | 本机虚拟地址和网段；关闭 DHCP 时作为静态地址使用 |
| `DhcpEnabled` | `bool` | 是否由 EasyTier 通过网络自动分配虚拟 IPv4 地址 |
| `Hostname` | 可空 `string`/SQLite `TEXT` | 本机节点名称 |
| `PeerUris` | 可空 `string`/SQLite `TEXT` | 按行保存的信令服务器地址 |
| `AutoStart` | `bool` | 应用启动后自动运行 |
| `CreatedAt` | `DateTime` | 配置创建时间 |
| `UpdatedAt` | `DateTime` | 配置最后修改时间 |

`ServerEndpoints` 表结构：

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `Id` | `long`，自增主键 | 唯一标识服务器地址 |
| `Name` | `string`/SQLite `TEXT` | 服务器显示名称 |
| `Address` | `string`/SQLite `TEXT` | 入口节点地址 |
| `CreatedAt` | `DateTime` | 记录创建时间 |
| `UpdatedAt` | `DateTime` | 记录最后修改时间 |

`ApplicationSettings` 表结构（全局仅一行，主键固定为一，不使用自增）：

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `Id` | `long`，主键固定为一 | 全局唯一设置行标识 |
| `LaunchAtLogin` | `bool` | 登录系统后自动启动控制台 |
| `MinimizeToTray` | `bool` | 关闭窗口时最小化到托盘并后台运行 |
| `CheckForUpdates` | `bool` | 启动后自动检查更新 |
| `ThemeMode` | `string`/SQLite `TEXT` | 主题模式，取值为 `FollowSystem`、`Light` 或 `Dark` |
| `UiDensity` | `string`/SQLite `TEXT` | 界面密度，取值为 `Comfortable` 或 `Compact` |
| `StatusNotification` | `bool` | 网络状态变化时弹出系统通知 |
| `NotificationLevel` | `string`/SQLite `TEXT` | 通知级别，取值为 `ErrorsOnly`、`WarningsAndErrors` 或 `All` |
| `UpdatedAt` | `DateTime` | 设置最后修改时间 |

FreeSql 启动时同步 `CriticalLogRecord`、`NetworkProfile`、`ServerEndpoint` 和 `ApplicationSettings` 对应的表结构。设置行由 `ApplicationSettingsRepository.GetOrCreate` 在首次读取时写入默认值。

### 9.4 降级策略

- SQLite 初始化失败时，应用保留控制台和文本日志目标。
- SQLite 目标写入失败时只输出到 `Trace`，不会再次调用 NLog，避免递归写日志。
- 日志目录创建发生在 SQLite 降级保护之外，因此软件根目录必须可写；如果应用安装在无写权限目录，日志初始化可能阻止应用启动。

## 10. 本地文件布局

正常运行时的软件目录设计如下：

```text
<软件根目录>/
  AvaloniauiForEasytier.exe        # Windows 主程序
  AvaloniauiForEasytier            # Linux 主程序
  application.db                   # 关键日志和未来应用数据
  logs/
    application-YYYY-MM-DD.log     # 普通文本日志
  easytier_ffi.dll                 # Windows EasyTier FFI
  libeasytier_ffi.so               # Linux EasyTier FFI
```

Windows 运行和分发还需要：

```text
Packet.dll
wintun.dll
WinDivert64.sys
```

实际发布目录还可能包含 Avalonia、Skia、SQLite 等本机旁置库。不能只复制主程序文件。

## 11. 跨平台设计

- 文件路径使用 `Path.Combine` 和 `AppContext.BaseDirectory`。
- 平台判断使用 `OperatingSystem.IsWindows()`。
- FFI 库名按 Windows 和非 Windows 分支选择；产品当前正式目标仅为 Windows x64 和 Linux x64。
- 外部进程备用模式使用 `Path.PathSeparator` 解析系统 `PATH`。
- UI 不依赖 Windows 注册表、PowerShell、盘符路径或 Linux Shell。
- 开机启动通过 `LaunchAtLoginService` 隔离平台差异：Windows 写入启动文件夹的 Internet 快捷方式，Linux 写入用户 autostart 目录的 Desktop Entry；两者均为纯文本文件，不使用注册表、COM 或 Shell 命令，保持 Native AOT 兼容。
- 日志和数据库位于软件根目录，因此两个平台的分发目录都需要写权限。

## 12. 发布设计

项目为 Windows x64 和 Linux x64 各提供两种发布模式。

### 12.1 单文件自包含

- 包含 .NET 运行时，目标系统不需要预装 .NET。
- 托管组件和可嵌入的本机组件尽量合并到单文件。
- EasyTier FFI、网络驱动和部分图形或数据库本机库仍需要旁置分发。
- 当前配置不启用裁剪，以降低运行时兼容风险。

### 12.2 Native AOT 自包含

- 将托管代码提前编译为目标平台原生代码。
- 启用完整裁剪。
- Avalonia、NLog、FreeSql 和 SQLite 可能产生裁剪或 AOT 分析警告，需要以实际启动验证为准。
- Windows 和 Linux 必须分别在对应操作系统上执行 AOT 发布，不假设跨系统原生编译。

### 12.3 版本号生成

- `AvaloniauiForEasytier.csproj` 中的 `Version` 只写基础版本（主版本.次版本.内部版本），不手工维护修订号。
- `Version.targets` 在每次构建时读取 Git：修订号取 `git rev-list --count HEAD` 的提交总数，信息版本号追加 `git rev-parse --short=7 HEAD` 的短哈希，得到 `0.1.0.38` 与 `0.1.0.38+de8779b`。
- Git 不可用、源码不在仓库中或设计时构建时保持基础版本不变，构建不会因此失败。
- 设置 `AutoGenerateVersion=false`（csproj 或 `-p:AutoGenerateVersion=false`）可关闭自动生成，直接使用 `Version`。
- 关于页的“应用版本”读取信息版本号，属性不可用时回退到程序集版本号。

## 13. 当前真实功能边界

### 13.1 已形成闭环的功能

- 桌面主窗口、标题栏、侧边导航和页面复用。
- 集中在 `Styles/DesktopTheme.axaml` 的设计令牌与共享控件样式，全部页面统一引用。
- 系统日志页的级别筛选、文本筛选、行选择与事件详情、暂停滚动、导出文件和级别计数。
- 设置页的类别导航切换。
- 关于页从程序集和运行环境动态读取版本与环境信息，并检测原生库状态。
- 从多个网络配置生成独立 EasyTier TOML。
- 首页总览（汇总卡片、网络快照、批量启停、最近活动），快照行可进入网络详情。
- 网络页以网络为主体：二级边栏选择网络，详情页集中启停、配置以及节点和路由标签页。
- 服务器地址簿的增删改查，以及网络配置中勾选服务器地址同步入口节点文本。
- 服务器地址格式校验：协议、主机名和端口范围，服务器列表与网络配置保存共用同一校验。
- 应用设置的数据库持久化：设置页读取回填，“保存设置”写入 `application.db`。
- 应用设置中的开机启动：Windows 与 Linux 平台适配，保存即写入或删除系统启动项。
- 通过 FFI 解析配置、并行启动多个实例和按名称停止实例。
- 网络详情的节点和路由标签页：通过 FFI 采集运行信息并解析为快照，按实例展示节点和路由表格，支持手动与定时刷新。
- 首页、网络页、主窗口状态栏和系统日志页共享多实例运行状态。
- 运行时输出在系统日志页显示。
- NLog 控制台和按日期文本日志。
- 文本日志与关键日志记录的保留清理：启动时删除 30 天前的文本日志文件和 `CriticalLogs` 记录。
- 系统日志页的历史日志视图：读取文本日志文件与 `CriticalLogs` 表，复用筛选、详情和导出。
- `Error`、`Fatal` 关键日志通过 FreeSql 写入 `application.db`。
- `Error`、`Fatal` 关键日志通过 FreeSql 写入 `application.db`。
- Windows x64 和 Linux x64 的单文件、自包含及 Native AOT 发布配置。

### 13.2 尚未形成闭环的功能

- 网络配置的导入和导出。
- 首页在线节点、本机虚拟 IP、连接质量等单网络统计数据。
- 状态栏的实时上传和下载速度统计。
- 应用设置项的实际生效（托盘驻留、更新检查、动态主题、界面密度、系统通知等）；开机启动已生效。
- EasyTier Core 自身的版本号检测（当前只检测原生库文件是否存在及其大小）。
- Linux FFI 实际构建与 Linux 主机上的完整运行验证。

## 14. 后续功能演进原则

1. 继续以 `IEasyTierRuntime` 隔离 UI 与 FFI/进程实现。
2. 将配置、设置等数据分别建表存入同一个 `application.db`；新增字段或数据库映射列前必须确认名称、类型和用途。
3. 节点和路由标签页接入真实数据后按当前网络显示，不再恢复静态演示行。
4. 日志页应区分“实时运行时输出”“文本历史日志”和“SQLite 关键日志”，不把三种数据源混为同一概念。
5. 所有新增平台相关能力应放入独立适配层，并分别验证 Windows 与 Linux 行为。
6. 每次修改 Avalonia XAML 后执行编译检查，并尽量进行实际启动检查。
7. 每次修改项目文件后创建与实际改动一致的 Git 提交。
