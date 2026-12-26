# AvaloniauiForEasytier

EasyTier 虚拟网络的跨平台桌面控制台，面向 Windows x64 与 Linux x64。应用基于 Avalonia UI 与 SukiUI 构建，通过 FFI 直接驱动 EasyTier 核心，以多实例方式管理多个虚拟网络，并提供首页总览、网络配置、服务器地址簿、系统日志、应用设置和关于页。

## 功能概览

| 页面 | 能力 |
| --- | --- |
| 首页 | 汇总卡片、全部网络快照、批量启停、最近活动；快照行可进入网络详情 |
| 网络 | 以网络为主体：二级边栏选择网络，详情页集中启停、配置编辑以及节点、路由标签页，支持手动与定时刷新 |
| 服务器列表 | 服务器地址簿增删改查；地址格式校验（协议、主机名、端口范围），可勾选同步为网络入口节点 |
| 系统日志 | 级别与文本筛选、行详情、暂停滚动、导出文件；历史日志视图读取文本日志与关键日志表 |
| 设置 | 常规、外观、通知三类，设置项持久化到本地数据库；开机启动已实际生效（Windows 与 Linux） |
| 关于 | 从程序集与运行环境动态读取版本、框架、系统信息，并检测原生库状态 |

- 每个网络配置对应一个独立的 EasyTier 实例，支持并行启动、按名称停止；应用启动时自动拉起标记为自动启动的配置。
- 网络配置以 EasyTier TOML 生成，服务器列表与网络配置保存共用同一套地址校验。
- 日志：NLog 输出到控制台和按日期滚动的文本文件；`Error`、`Fatal` 级别通过 FreeSql 异步写入 SQLite；启动时清理 30 天前的文本日志与关键日志记录。

## 技术栈

| 组件 | 版本 | 用途 |
| --- | --- | --- |
| .NET | net10.0 | 运行时与跨平台基础 API |
| Avalonia UI | 12.0.4 | 跨平台桌面 UI 框架 |
| SukiUI | 7.0.1 | 窗口、主题与视觉组件 |
| NLog | 5.4.0 | 日志入口、控制台与文本日志 |
| FreeSql / FreeSql.Provider.Sqlite | 3.5.308 | SQLite 数据访问与表结构同步 |
| EasyTier FFI | v2.7.2（本机旁置库） | 创建、运行和删除 EasyTier 网络实例 |

## 工作原理

```text
Program → App → MainWindow（SukiWindow）
            ├─ HomeView / NetworkView / ServersView / LogsView / SettingsView / AboutView
            └─ NetworkRuntimeManager（多实例管理）
                 └─ EasyTierFfiRuntime ── EasyTierNative ── easytier_ffi 本机库
```

界面通过 `IEasyTierRuntime` 抽象与 EasyTier 交互，当前实际使用 FFI 模式；`CoreProcessManager`（外部进程模式）是备用实现。原生调用使用 `LibraryImport`，以兼容 Native AOT。网络配置、服务器地址、应用设置和关键日志保存在软件根目录的 `application.db`。

## 环境要求

- .NET 10 SDK 或更新版本。
- EasyTier FFI 原生库需自行编译。项目从仓库根目录的 `.easytier-src/`（已被 Git 忽略）读取 EasyTier 源码的构建产物，默认路径如下，可在 csproj 中或用 `-p:` 覆盖：

  | MSBuild 属性 | 默认值（相对项目目录） | 需要的文件 |
  | --- | --- | --- |
  | `EasyTierWindowsFfiRoot` | `../.easytier-src/target/x86_64-pc-windows-msvc/release` | `easytier_ffi.dll` |
  | `EasyTierWindowsNativeRoot` | `../.easytier-src/easytier/third_party/x86_64` | `Packet.dll`、`wintun.dll`、`WinDivert64.sys` |
  | `EasyTierLinuxFfiRoot` | `../.easytier-src/target/x86_64-unknown-linux-gnu/release` | `libeasytier_ffi.so` |

  Windows 下以 `easytier_ffi.dll` 是否存在决定是否复制这一组文件，请确保目录中同时包含其余三个文件；Linux 下只有在指定 `-r linux-x64` 时才会复制 `libeasytier_ffi.so`。运行时若原生库缺失，应用仍可启动，但所有网络都无法运行（关于页会提示“未找到”）。
- Native AOT 发布额外需要对应平台的 C++ 工具链（Windows 为 Visual Studio 生成工具，Linux 为 clang），并且必须在对应操作系统上执行。
- Windows 下编译 `easytier-ffi` 需在 VS 开发者 PowerShell 中执行 `cargo build --release --locked -p easytier-ffi --target x86_64-pc-windows-msvc`（`kcp-sys` 的 bindgen 需要 MSVC 头文件环境变量）；`thunk-rs` 默认用 `curl` 从 GitHub 下载 VC-LTL5 与 YY-Thunks 并调用 `7z` 解包，可设置环境变量 `VC_LTL`、`YY_THUNKS` 指向已解包目录以跳过下载。

## 构建与运行

```powershell
dotnet build .\AvaloniauiForEasytier\AvaloniauiForEasytier.csproj -c Release
dotnet run --project .\AvaloniauiForEasytier\AvaloniauiForEasytier.csproj
```

```bash
dotnet build ./AvaloniauiForEasytier/AvaloniauiForEasytier.csproj -c Release -r linux-x64
./AvaloniauiForEasytier/bin/Release/net10.0/linux-x64/AvaloniauiForEasytier
```

Linux 构建需要带 `-r linux-x64`，项目才会把 `libeasytier_ffi.so` 复制到输出目录。

通过 `dotnet` 宿主启动（如 `dotnet run` 或 VS Code 调试）时，Windows 下会按完整路径预加载软件根目录中的 `wintun.dll`，虚拟网卡可正常创建。

## 发布

| 模式 | Windows x64 | Linux x64 |
| --- | --- | --- |
| 单文件自包含 | `-p:PublishProfile=Windows-x64-SingleFile` | `-p:PublishProfile=Linux-x64-SingleFile` |
| Native AOT 自包含 | `-p:PublishProfile=Windows-x64-AOT` | `-p:PublishProfile=Linux-x64-AOT` |

示例：

```powershell
dotnet publish .\AvaloniauiForEasytier\AvaloniauiForEasytier.csproj -p:PublishProfile=Windows-x64-SingleFile
```

输出位于 `AvaloniauiForEasytier/bin/Release/net10.0/{win,linux}-x64/publish/`。Windows 分发目录必须保留 `easytier_ffi.dll`、`Packet.dll`、`wintun.dll`、`WinDivert64.sys`；Linux 需在 Linux 主机上编译 `libeasytier_ffi.so` 并放入发布目录。详见 [PUBLISHING.md](PUBLISHING.md)。

## 版本号

版本号在构建时自动生成，不手工维护修订号：csproj 中的 `Version`（如 `0.1.0`）是基础版本，`Version.targets` 在构建时追加 Git 提交总数作为修订号，并把提交短哈希写入信息版本号，例如 `0.1.0.39` / `0.1.0.39+8ef638c`。Git 不可用或源码不在仓库中时保持基础版本，构建不会失败；设置 `AutoGenerateVersion=false` 可关闭自动生成。

## 目录结构

```text
AvaloniauiForEasytier/
  AvaloniauiForEasytier.csproj     项目文件，基础版本号在此维护
  Program.cs / App.axaml(.cs)      入口与应用
  MainWindow.axaml(.cs)            主窗口：顶部导航、页面宿主、状态栏
  Views/                           首页、网络、服务器列表、系统日志、设置、关于
  Services/                        运行时与 FFI、配置仓储、日志、开机启动
  Styles/DesktopTheme.axaml        设计令牌与共享控件样式
  Properties/PublishProfiles/      四个发布配置
  Version.targets                  版本号自动生成
```

## 数据与日志

日志根目录由 `AppContext.BaseDirectory` 决定，即软件根目录，因此分发目录需要写权限：

```text
<软件根目录>/
  application.db                   网络配置、服务器地址、应用设置、关键日志
  logs/application-YYYY-MM-DD.log  普通文本日志
```

## 已知限制

- Native AOT 发布配置已提供，但当前产物尚不可用：2026-12-26 在 Windows x64 AOT 产物上验证，应用在启动阶段因 FreeSql 通过反射访问 `NetworkProfile` 构造函数失败而退出（该模式启用完整裁剪）；单文件自包含模式未启用裁剪，已验证可正常启动并显示版本。
- Linux FFI 需在 Linux 主机上编译，Linux 上的完整运行验证尚未完成。
- 尚未闭环的功能：网络配置导入导出、单网络统计（在线节点、虚拟 IP、连接质量）、状态栏实时速率、除开机启动外的设置项生效、EasyTier Core 版本检测。

## 相关文档

- [DESIGN.md](DESIGN.md)：设计、页面功能与真实功能边界
- [PUBLISHING.md](PUBLISHING.md)：发布模式、输出目录、旁置文件、版本号与日志
- [ISSUES.md](ISSUES.md)：问题记录

## 关联项目

- [EasyTier](https://github.com/EasyTier/EasyTier)：开源的去中心化 VPN 组网方案，本项目通过其 FFI 库管理虚拟网络。
