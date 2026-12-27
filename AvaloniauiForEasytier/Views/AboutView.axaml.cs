using Avalonia.Controls;
using Avalonia.Interactivity;
using AvaloniauiForEasytier.Services;
using NLog;
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 展示产品信息以及从程序集和运行环境读取的版本详情，并提供 GitHub 主页与项目仓库的跳转入口。
/// </summary>
public partial class AboutView : UserControl
{
    /// <summary>关于页面的日志记录器，用于记录打开外部链接失败等情况。</summary>
    private static readonly Logger Logger = ApplicationLogging.GetLogger(nameof(AboutView));

    /// <summary>GitHub 个人主页地址，类型为字符串，固定值。</summary>
    private const string GitHubHomeUrl = "https://github.com/weiaiweiai";

    /// <summary>GitHub 项目仓库地址，类型为字符串，固定值。</summary>
    private const string GitHubRepositoryUrl = "https://github.com/weiaiweiai/AvaloniauiForEasytier";

    private readonly NetworkRuntimeManager? _runtimeManager;

    /// <summary>初始化设计器使用的关于视图。</summary>
    public AboutView()
    {
        InitializeComponent();
        BindExternalLinks();
        RenderEnvironment();
    }

    /// <summary>
    /// 初始化关于视图并接入原生库状态检测。
    /// </summary>
    /// <param name="runtimeManager">多实例运行时管理器，类型为 NetworkRuntimeManager，不可为空，必填。</param>
    public AboutView(NetworkRuntimeManager runtimeManager)
    {
        _runtimeManager = runtimeManager ?? throw new ArgumentNullException(nameof(runtimeManager));
        InitializeComponent();
        BindExternalLinks();
        RenderEnvironment();
    }

    /// <summary>
    /// 订阅 GitHub 链接按钮的点击事件，并把实际地址写入工具提示，便于用户在点击前确认目标。
    /// </summary>
    private void BindExternalLinks()
    {
        GitHubHomeButton.Click += GitHubHomeButton_Click;
        GitHubRepositoryButton.Click += GitHubRepositoryButton_Click;
        ToolTip.SetTip(GitHubHomeButton, GitHubHomeUrl);
        ToolTip.SetTip(GitHubRepositoryButton, GitHubRepositoryUrl);
    }

    /// <summary>
    /// 处理 GitHub 主页按钮点击，在系统默认浏览器中打开个人主页。
    /// </summary>
    /// <param name="sender">事件来源控件，类型为 object，必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，必填。</param>
    private void GitHubHomeButton_Click(object? sender, RoutedEventArgs e)
    {
        // 打开链接是即发即忘的操作，异常已在 OpenExternalLinkAsync 内部处理，这里无需等待。
        _ = OpenExternalLinkAsync(GitHubHomeUrl);
    }

    /// <summary>
    /// 处理项目仓库按钮点击，在系统默认浏览器中打开仓库页面。
    /// </summary>
    /// <param name="sender">事件来源控件，类型为 object，必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，必填。</param>
    private void GitHubRepositoryButton_Click(object? sender, RoutedEventArgs e)
    {
        // 打开链接是即发即忘的操作，异常已在 OpenExternalLinkAsync 内部处理，这里无需等待。
        _ = OpenExternalLinkAsync(GitHubRepositoryUrl);
    }

    /// <summary>
    /// 通过 Avalonia 启动器调用系统默认程序打开外部链接（Windows 走 ShellExecute，Linux 走 xdg-open），
    /// 失败时只记录日志，不影响界面继续使用。
    /// </summary>
    /// <param name="url">目标地址，类型为字符串，须为合法的绝对 URI，必填。</param>
    /// <returns>异步任务，类型为 Task；方法内部已捕获全部异常。</returns>
    private async Task OpenExternalLinkAsync(string url)
    {
        // 控件尚未挂到可视树（如设计器）时拿不到顶层窗口，此时没有可用的启动器。
        var launcher = TopLevel.GetTopLevel(this)?.Launcher;
        if (launcher is null)
        {
            Logger.Warn("未找到顶层窗口，无法打开链接：{0}", url);
            return;
        }

        try
        {
            // 启动器不支持或打开失败时只返回 false 而不抛异常，需要单独记录。
            var launched = await launcher.LaunchUriAsync(new Uri(url));
            if (!launched)
            {
                Logger.Error("系统未能打开链接，可能未配置默认浏览器：{0}", url);
            }
        }
        catch (Exception exception)
        {
            // 系统没有默认浏览器或桌面环境不支持打开链接时会抛出异常，记录后静默处理。
            Logger.Error(exception, "打开外部链接失败：{0}", url);
        }
    }

    /// <summary>从程序集和运行环境读取版本信息并填充界面。</summary>
    private void RenderEnvironment()
    {
        var appVersion = GetAppVersion(typeof(AboutView).Assembly);
        ProductVersionText.Text = $"版本 {appVersion}";
        AppVersionValueText.Text = appVersion;
        FrameworkValueText.Text = RuntimeInformation.FrameworkDescription;
        UiFrameworkValueText.Text = $"Avalonia UI {GetAssemblyVersion(typeof(Avalonia.Application).Assembly)}";
        ThemeValueText.Text = $"SukiUI {GetAssemblyVersion(typeof(SukiUI.SukiTheme).Assembly)}";
        OperatingSystemValueText.Text = RuntimeInformation.OSDescription;
        ArchitectureValueText.Text = RuntimeInformation.ProcessArchitecture.ToString();
        RenderNativeLibraryState();
    }

    /// <summary>检测 EasyTier 原生库是否存在并显示文件名与大小。</summary>
    private void RenderNativeLibraryState()
    {
        // 设计器构造函数没有运行时管理器，此时不展示原生库信息。
        if (_runtimeManager is null)
        {
            NativeLibraryStatusText.Text = "未检测";
            NativeLibraryPathText.IsVisible = false;
            return;
        }

        var path = _runtimeManager.NativeLibraryPath;
        NativeLibraryPathText.Text = Path.GetFileName(path);
        NativeLibraryPathText.IsVisible = true;

        // 原生库缺失时所有网络都无法启动，这里直接给出结论而不是只显示路径。
        if (!File.Exists(path))
        {
            NativeLibraryStatusText.Text = "未找到，网络无法启动";
            return;
        }

        var sizeInMegabytes = new FileInfo(path).Length / 1024d / 1024d;
        NativeLibraryStatusText.Text = $"已就绪（{sizeInMegabytes:0.0} MB）";
    }

    /// <summary>
    /// 读取应用自身的完整版本号：优先取构建时写入的信息版本号（含提交哈希，形如 0.1.0.38+de8779b），
    /// 属性不可用时回退到程序集版本号。
    /// </summary>
    /// <param name="assembly">应用主程序集，类型为 Assembly，不可为空，必填。</param>
    /// <returns>版本号文本，类型为字符串；读取失败时返回占位符。</returns>
    private static string GetAppVersion(Assembly assembly)
    {
        // 信息版本号由构建流程写入，完整保留修订号与提交哈希，直接展示即可。
        var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informationalVersion))
        {
            return informationalVersion;
        }

        // 裁剪发布可能移除程序集特性，此时退回程序集版本号；修订号为 0 时省略，与基础版本的写法保持一致。
        var version = assembly.GetName().Version;
        if (version is null)
        {
            return "--";
        }

        return version.Revision == 0 ? $"{version.Major}.{version.Minor}.{version.Build}" : version.ToString();
    }

    /// <summary>
    /// 读取程序集的版本号。
    /// </summary>
    /// <param name="assembly">目标程序集，类型为 Assembly，不可为空，必填。</param>
    /// <returns>版本号文本，类型为字符串；读取失败时返回占位符。</returns>
    private static string GetAssemblyVersion(Assembly assembly)
    {
        var version = assembly.GetName().Version;
        return version is null ? "--" : $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
