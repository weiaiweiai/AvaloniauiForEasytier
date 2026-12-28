using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Threading;
using AvaloniauiForEasytier.Platform;
using AvaloniauiForEasytier.Services;
using AvaloniauiForEasytier.Styles;
using AvaloniauiForEasytier.Views;
using SukiUI.Controls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AvaloniauiForEasytier;

/// <summary>
/// 简单模式的主窗口：窄而高的悬浮面板，只提供房间连接；服务器列表、系统日志、设置和关于以独立工具窗口打开，
/// 不启动任何网络配置。
/// </summary>
public partial class FloatingWindow : SukiWindow
{
    private readonly NetworkRuntimeManager _runtimeManager;
    private readonly ServerEndpointRepository _serverRepository;
    private readonly ApplicationSettingsRepository _settingsRepository;
    private readonly RoomService _roomService;
    private readonly CompactRoomPanel _roomPanel;
    private readonly ServersView _serversView;
    private readonly LogsView _logsView;
    private readonly SettingsView _settingsView;
    private readonly AboutView _aboutView;
    private readonly Dictionary<string, ToolWindow> _toolWindows = new(StringComparer.Ordinal); // 已打开的工具窗口，按页面标识索引。

    /// <summary>
    /// 初始化悬浮窗：创建房间服务、页面实例与工具栏，并挂载紧凑房间面板。
    /// </summary>
    public FloatingWindow()
    {
        _serverRepository = new ServerEndpointRepository(ApplicationLogging.GetRequiredDatabase());
        _settingsRepository = new ApplicationSettingsRepository(ApplicationLogging.GetRequiredDatabase());
        _roomService = new RoomService(new QuickRoomRepository(ApplicationLogging.GetRequiredDatabase()), _serverRepository);
        // 简单模式只通过房间连接：网络运行时只用于日志页和原生库状态，不启动任何网络配置。
        _runtimeManager = new NetworkRuntimeManager();
        _roomPanel = new CompactRoomPanel(_roomService, _serverRepository, () => ShowToolWindow("servers"));
        _serversView = new ServersView(_serverRepository);
        _logsView = new LogsView(_runtimeManager, _roomService);
        _settingsView = new SettingsView(_settingsRepository);
        _aboutView = new AboutView(_runtimeManager);
        InitializeComponent();
        // 窗口图标与主窗口一致，使用深色底版本。
        using var iconStream = AssetLoader.Open(new Uri("avares://AvaloniauiForEasytier/Assets/logo-tile.png"));
        Icon = new WindowIcon(iconStream);
        RoomPanelHost.Content = _roomPanel;
        // 无边框窗口：去掉系统装饰后由自绘标题栏拖动，缩放手柄与最大化区域由 BorderlessWindow 补齐。
        BorderlessWindow.Attach(this);
        PinToggle.IsCheckedChanged += PinToggle_IsCheckedChanged;
        ServersToolButton.Click += (_, _) => ShowToolWindow("servers");
        LogsToolButton.Click += (_, _) => ShowToolWindow("logs");
        SettingsToolButton.Click += (_, _) => ShowToolWindow("settings");
        AboutToolButton.Click += (_, _) => ShowToolWindow("about");
        _roomService.StatusChanged += RoomService_StatusChanged;
        // 房间实例的输出进入最近活动，这是简单模式下唯一的运行输出来源。
        _roomService.OutputReceived += RoomService_OutputReceived;
        Closed += FloatingWindow_Closed;
        UpdateStatusBar();
    }

    /// <summary>
    /// 打开或激活指定页面的工具窗口；同一页面只保留一个窗口。
    /// </summary>
    /// <param name="pageKey">页面标识，类型为字符串，取值为 servers、logs、settings 或 about，必填。</param>
    private void ShowToolWindow(string pageKey)
    {
        // 已打开的工具窗口直接激活，避免同一页面出现多个窗口。
        if (_toolWindows.TryGetValue(pageKey, out var existing))
        {
            existing.Activate();
            return;
        }

        var (title, content, width, height) = pageKey switch
        {
            "servers" => ("服务器列表", (Control)_serversView, 960d, 620d),
            "logs" => ("系统日志", _logsView, 1000d, 640d),
            "settings" => ("设置", _settingsView, 960d, 660d),
            _ => ("关于", _aboutView, 760d, 560d)
        };
        var window = new ToolWindow($"{title} · EasyTier", content, width, height);
        window.Closed += (_, _) =>
        {
            // 先把页面从已关闭的窗口摘下，下次打开才能重新挂到新窗口。
            window.DetachPage();
            _toolWindows.Remove(pageKey);

            // 服务器列表可能已被修改，关闭后刷新房间面板的入口节点摘要。
            if (pageKey == "servers")
            {
                _roomPanel.RefreshServers();
            }
        };
        _toolWindows[pageKey] = window;
        window.Show(this);
    }

    /// <summary>
    /// 响应置顶开关，让悬浮窗保持在其他窗口之上或恢复普通层级。
    /// </summary>
    /// <param name="sender">触发事件的开关，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void PinToggle_IsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        Topmost = PinToggle.IsChecked == true;
    }

    /// <summary>
    /// 响应房间实例状态变化并刷新底栏状态。
    /// </summary>
    /// <param name="instanceName">房间实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">状态变化参数，类型为 CoreStatusChangedEventArgs，不可为空，必填。</param>
    private void RoomService_StatusChanged(string instanceName, CoreStatusChangedEventArgs eventArgs)
    {
        Dispatcher.UIThread.Post(UpdateStatusBar);
    }

    /// <summary>
    /// 响应房间实例输出并追加到最近活动区域。
    /// </summary>
    /// <param name="instanceName">产生输出的房间实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">输出参数，类型为 CoreOutputEventArgs，不可为空，必填。</param>
    private void RoomService_OutputReceived(string instanceName, CoreOutputEventArgs eventArgs)
    {
        Dispatcher.UIThread.Post(() => RecentActivityList.Append(RecentActivityPanel, RecentActivityEmptyText, instanceName, eventArgs));
    }

    /// <summary>按房间运行状态和原生库状态更新底栏。</summary>
    private void UpdateStatusBar()
    {
        var roomRunning = _roomService.IsRunning; // 标记房间实例是否运行中。
        FooterStatusText.Text = roomRunning ? $"房间 {_roomService.CurrentRoom?.DisplayText} 运行中" : "房间未运行";
        FooterStatusIndicator.Fill = roomRunning ? DesktopPalette.Success : DesktopPalette.Neutral;

        // 原生库缺失时无法启动房间，底栏圆点变红并在悬停时给出完整路径。
        var nativeLibraryPath = _runtimeManager.NativeLibraryPath;
        var nativeLibraryExists = File.Exists(nativeLibraryPath); // 标记原生库文件是否存在。
        FooterRuntimeIndicator.Fill = nativeLibraryExists ? DesktopPalette.Success : DesktopPalette.Danger;
        ToolTip.SetTip(FooterRuntimeIndicator, nativeLibraryExists ? $"原生库就绪：{nativeLibraryPath}" : $"原生库缺失：{nativeLibraryPath}");
    }

    /// <summary>
    /// 窗口关闭后关闭全部工具窗口，并停止释放房间运行时与网络运行时。
    /// </summary>
    /// <param name="sender">触发关闭事件的窗口，类型为对象，可为空，非必填。</param>
    /// <param name="e">关闭事件参数，类型为 EventArgs，不可为空，必填。</param>
    private async void FloatingWindow_Closed(object? sender, EventArgs e)
    {
        // 工具窗口归属本窗口；关闭会在事件里修改字典，因此先复制一份再遍历。
        foreach (var window in _toolWindows.Values.ToList())
        {
            window.Close();
        }

        try
        {
            await _runtimeManager.DisposeAsync();
        }
        finally
        {
            await _roomService.DisposeAsync();
        }
    }
}
