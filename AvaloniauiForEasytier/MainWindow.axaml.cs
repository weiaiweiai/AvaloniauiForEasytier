using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Threading;
using AvaloniauiForEasytier.Services;
using AvaloniauiForEasytier.Styles;
using AvaloniauiForEasytier.Views;
using SukiUI.Controls;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AvaloniauiForEasytier;

public partial class MainWindow : SukiWindow
{
    private readonly NetworkRuntimeManager _runtimeManager;
    private readonly NetworkProfileRepository _profileRepository;
    private readonly ServerEndpointRepository _serverRepository;
    private readonly ApplicationSettingsRepository _settingsRepository;
    private readonly QuickRoomRepository _roomRepository;
    private readonly RoomService _roomService;
    private readonly HomeView _homeView;
    private readonly NetworkView _networkView;
    private readonly ServersView _serversView;
    private readonly LogsView _logsView;
    private readonly SettingsView _settingsView;
    private readonly AboutView _aboutView;
    private readonly UiMode _mode; // 本次运行使用的界面模式，由启动时的模式选择窗口决定。

    /// <summary>
    /// 以复杂模式初始化窗口；供 XAML 预览器和运行时加载器使用，正常启动请走带模式参数的构造函数。
    /// </summary>
    public MainWindow() : this(UiMode.Complex) { }

    /// <summary>
    /// 初始化桌面控制台窗口及默认主页，并按界面模式裁剪导航与首页内容。
    /// </summary>
    /// <param name="mode">界面模式，类型为 UiMode，取值为 Simple 或 Complex，必填。</param>
    public MainWindow(UiMode mode)
    {
        _mode = mode;
        _profileRepository = new NetworkProfileRepository(ApplicationLogging.GetRequiredDatabase());
        _serverRepository = new ServerEndpointRepository(ApplicationLogging.GetRequiredDatabase());
        _settingsRepository = new ApplicationSettingsRepository(ApplicationLogging.GetRequiredDatabase());
        _roomRepository = new QuickRoomRepository(ApplicationLogging.GetRequiredDatabase());
        _roomService = new RoomService(_roomRepository, _serverRepository);
        EnsureDefaultProfile();
        _runtimeManager = new NetworkRuntimeManager();
        _networkView = new NetworkView(_profileRepository, _serverRepository, _runtimeManager);
        _homeView = new HomeView(_profileRepository, _serverRepository, _runtimeManager, _roomService, OpenNetworkFromHome, OpenServersFromHome, mode);
        _serversView = new ServersView(_serverRepository);
        _logsView = new LogsView(_runtimeManager, _roomService);
        _settingsView = new SettingsView(_settingsRepository);
        _aboutView = new AboutView(_runtimeManager);
        InitializeComponent();
        // 窗口图标使用深色底版本：透明底标志放到深色任务栏上会失去深色环，实底图标在明暗任务栏下都清晰；顶栏和关于页使用透明底标志。
        using var iconStream = AssetLoader.Open(new Uri("avares://AvaloniauiForEasytier/Assets/logo-tile.png"));
        Icon = new WindowIcon(iconStream);
        RegisterUiEvents();
        _runtimeManager.StatusChanged += RuntimeManager_StatusChanged;
        _roomService.StatusChanged += RoomService_StatusChanged;
        ApplyMode();
        UpdateStatusBar();
        PageHost.Content = _homeView;
        // 简单模式没有网络配置页和批量启停入口，自动启动的网络会处于无法管理的状态，因此只在复杂模式下启动。
        if (_mode == UiMode.Complex)
        {
            _ = StartAutoStartNetworksAsync();
        }
    }

    /// <summary>
    /// 按界面模式调整窗口外壳：简单模式隐藏网络页入口和网络数量统计，标题栏标明当前模式。
    /// </summary>
    private void ApplyMode()
    {
        var isSimpleMode = _mode == UiMode.Simple; // 标记当前是否为简单模式。
        Title = isSimpleMode ? "EasyTier 桌面控制台 · 简单模式" : "EasyTier 桌面控制台 · 复杂模式";
        NetworkNavigationButton.IsVisible = !isSimpleMode;
        NetworkCountPanel.IsVisible = !isSimpleMode;
    }

    /// <summary>
    /// 注册顶部导航和窗口关闭的强类型事件。
    /// </summary>
    private void RegisterUiEvents()
    {
        HomeNavigationButton.Click += Navigate_Click;
        NetworkNavigationButton.Click += Navigate_Click;
        ServersNavigationButton.Click += Navigate_Click;
        LogsNavigationButton.Click += Navigate_Click;
        SettingsNavigationButton.Click += Navigate_Click;
        AboutNavigationButton.Click += Navigate_Click;
        Closed += MainWindow_Closed;
    }

    /// <summary>
    /// 获取全部顶部导航按钮。
    /// </summary>
    /// <returns>导航按钮数组，类型为 Button 数组。</returns>
    private Button[] GetNavigationButtons()
    {
        return new[]
        {
            HomeNavigationButton,
            NetworkNavigationButton,
            ServersNavigationButton,
            LogsNavigationButton,
            SettingsNavigationButton,
            AboutNavigationButton
        };
    }

    /// <summary>
    /// 从主页网络列表进入对应网络的详情页。
    /// </summary>
    /// <param name="profileId">目标网络主键，类型为 long，取值为大于零的数据库主键，必填。</param>
    private void OpenNetworkFromHome(long profileId)
    {
        // 简单模式不提供网络配置页，忽略来自网络卡片的详情请求。
        if (_mode == UiMode.Simple)
        {
            return;
        }

        PageHost.Content = _networkView;
        SetSelectedNavigation("network");
        _networkView.OpenNetworkDetail(profileId);
    }

    /// <summary>
    /// 响应房间实例状态变化并刷新底部状态栏。
    /// </summary>
    /// <param name="instanceName">房间实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">状态变化参数，类型为 CoreStatusChangedEventArgs，不可为空，必填。</param>
    private void RoomService_StatusChanged(string instanceName, CoreStatusChangedEventArgs eventArgs)
    {
        Dispatcher.UIThread.Post(UpdateStatusBar);
    }

    /// <summary>
    /// 从首页快速开始面板切换到服务器列表页。
    /// </summary>
    private void OpenServersFromHome()
    {
        PageHost.Content = _serversView;
        SetSelectedNavigation("servers");
    }

    /// <summary>
    /// 响应网络状态变化并刷新底部状态栏。
    /// </summary>
    /// <param name="instanceName">发生变化的实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">状态变化参数，类型为 CoreStatusChangedEventArgs，不可为空，必填。</param>
    private void RuntimeManager_StatusChanged(string instanceName, CoreStatusChangedEventArgs eventArgs)
    {
        Dispatcher.UIThread.Post(UpdateStatusBar);
    }

    /// <summary>
    /// 在窗口关闭后停止并释放全部网络运行时和房间运行时。
    /// </summary>
    /// <param name="sender">触发关闭事件的窗口，类型为对象，可为空，非必填。</param>
    /// <param name="e">关闭事件参数，类型为 EventArgs，不可为空，必填。</param>
    private async void MainWindow_Closed(object? sender, EventArgs e)
    {
        // 先释放网络运行时，再释放房间运行时；前者失败也不影响后者。
        try
        {
            await _runtimeManager.DisposeAsync();
        }
        finally
        {
            await _roomService.DisposeAsync();
        }
    }

    /// <summary>按全部网络运行数量和原生库状态更新底部状态栏。</summary>
    private void UpdateStatusBar()
    {
        var runningCount = _runtimeManager.RunningCount;
        var roomRunning = _roomService.IsRunning; // 标记房间实例是否运行中。
        var roomText = roomRunning ? $"房间 {_roomService.CurrentRoom?.DisplayText} 运行中" : string.Empty; // 房间运行状态文字。
        FooterStatusText.Text = (runningCount > 0, roomRunning) switch
        {
            (false, false) => _mode == UiMode.Simple ? "房间未运行" : "网络未运行",
            (true, false) => $"{runningCount} 个网络运行中",
            (false, true) => roomText,
            _ => $"{runningCount} 个网络运行中 · {roomText}"
        };
        FooterStatusIndicator.Fill = runningCount > 0 || roomRunning ? DesktopPalette.Success : DesktopPalette.Neutral;

        // 状态栏同时给出已保存网络总数，避免只显示运行数无法判断整体规模。
        var totalCount = _profileRepository.GetAll().Count;
        RunningNetworkCountText.Text = $"共 {totalCount} 个网络";

        // 原生库缺失时无法启动任何网络，状态栏直接提示，悬停可查看完整路径。
        var nativeLibraryPath = _runtimeManager.NativeLibraryPath;
        var nativeLibraryExists = File.Exists(nativeLibraryPath); // 标记原生库文件是否存在。
        FooterRuntimeText.Text = nativeLibraryExists ? "原生库就绪" : "原生库缺失";
        FooterRuntimeIndicator.Fill = nativeLibraryExists ? DesktopPalette.Success : DesktopPalette.Danger;
        ToolTip.SetTip(FooterRuntimeText, nativeLibraryPath);
    }

    /// <summary>
    /// 首次运行时创建一个可直接编辑的默认配置。
    /// </summary>
    private void EnsureDefaultProfile()
    {
        if (_profileRepository.GetAll().Count > 0)
        {
            return;
        }

        _profileRepository.Save(new NetworkProfile
        {
            ProfileName = "默认网络", // 配置显示名称。
            InstanceName = "easytier-desktop", // EasyTier FFI 实例名称。
            NetworkName = "easytier", // 虚拟网络名称。
            AutoStart = false // 默认不在应用启动时自动连接。
        });
    }

    /// <summary>
    /// 启动数据库中标记为自动启动的全部网络。
    /// </summary>
    /// <returns>异步启动任务，类型为 Task。</returns>
    private async Task StartAutoStartNetworksAsync()
    {
        try
        {
            await _runtimeManager.StartAllAsync(_profileRepository.GetAll().Where(profile => profile.AutoStart));
        }
        catch (Exception exception)
        {
            ApplicationLogging.GetLogger(nameof(MainWindow)).Error(exception, "自动启动网络失败");
        }
    }

    /// <summary>
    /// 根据顶部导航标识切换当前工作区页面。
    /// </summary>
    /// <param name="sender">触发事件的导航按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，表示导航点击事件，不可为空，必填。</param>
    public void Navigate_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string pageKey)
        {
            return;
        }

        // 简单模式只能通过房间连接，网络配置页不可达，直接忽略该导航请求。
        if (pageKey == "network" && _mode == UiMode.Simple)
        {
            return;
        }

        // 根据导航标识选择页面，保持页面实例以保留用户已填写的界面内容。
        PageHost.Content = pageKey switch
        {
            "home" => _homeView,
            "network" => _networkView,
            "servers" => _serversView,
            "logs" => _logsView,
            "settings" => _settingsView,
            "about" => _aboutView,
            _ => _homeView
        };
        SetSelectedNavigation(pageKey);
    }

    /// <summary>
    /// 更新顶部导航按钮的选中视觉状态。
    /// </summary>
    /// <param name="pageKey">页面标识，类型为字符串，取值为 home、network、servers、logs、settings 或 about，必填。</param>
    private void SetSelectedNavigation(string pageKey)
    {
        foreach (var button in GetNavigationButtons())
        {
            button.Classes.Remove("selected");
        }

        // 只有匹配当前页面标识的按钮显示选中状态。
        var selectedButton = pageKey switch
        {
            "home" => HomeNavigationButton,
            "network" => NetworkNavigationButton,
            "servers" => ServersNavigationButton,
            "logs" => LogsNavigationButton,
            "settings" => SettingsNavigationButton,
            "about" => AboutNavigationButton,
            _ => HomeNavigationButton
        };
        selectedButton.Classes.Add("selected");
    }
}
