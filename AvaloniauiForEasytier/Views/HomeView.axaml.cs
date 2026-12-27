using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniauiForEasytier.Services;
using AvaloniauiForEasytier.Styles;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 显示房间快速开始、网络运行总览、网络卡片和最近活动的主页；简单模式只能通过房间连接，隐藏网络管理区。
/// </summary>
public partial class HomeView : UserControl
{
    /// <summary>最近活动区域最多保留的输出条数。</summary>
    private const int MaxRecentActivityCount = 6;

    private readonly NetworkProfileRepository? _repository;
    private readonly NetworkRuntimeManager? _runtimeManager;
    private readonly Action<long>? _openNetworkDetail;
    private List<NetworkProfile> _profiles = new();
    private bool _isBatchOperating; // 标记批量启停操作是否正在执行，避免期间重复提交。

    /// <summary>初始化设计器使用的主页视图。</summary>
    public HomeView() { InitializeComponent(); }

    /// <summary>
    /// 初始化网络总览主页。
    /// </summary>
    /// <param name="repository">网络配置仓储，类型为 NetworkProfileRepository，不可为空，必填。</param>
    /// <param name="serverRepository">服务器地址仓储，类型为 ServerEndpointRepository，不可为空，必填。</param>
    /// <param name="runtimeManager">多实例运行时管理器，类型为 NetworkRuntimeManager，不可为空，必填。</param>
    /// <param name="roomService">房间服务，类型为 RoomService，不可为空，必填。</param>
    /// <param name="openNetworkDetail">打开网络详情的回调，类型为 Action&lt;long&gt;；参数为目标网络主键，可空，非必填。</param>
    /// <param name="openServers">切换到服务器列表页的回调，类型为 Action，可空，非必填。</param>
    /// <param name="mode">界面模式，类型为 UiMode，取值为 Simple 或 Complex；默认复杂模式，非必填。</param>
    public HomeView(NetworkProfileRepository repository, ServerEndpointRepository serverRepository, NetworkRuntimeManager runtimeManager, RoomService roomService, Action<long>? openNetworkDetail = null, Action? openServers = null, UiMode mode = UiMode.Complex)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _runtimeManager = runtimeManager ?? throw new ArgumentNullException(nameof(runtimeManager));
        _openNetworkDetail = openNetworkDetail;
        InitializeComponent();
        // 快速开始面板挂在首页顶部，房间由独立的房间服务管理，并可把用户引导到服务器列表。
        QuickStartHost.Child = new QuickStartView(
            roomService ?? throw new ArgumentNullException(nameof(roomService)),
            serverRepository ?? throw new ArgumentNullException(nameof(serverRepository)),
            openServers);
        // 简单模式只能通过房间连接：隐藏网络管理区并换用面向房间的说明文字。
        var isSimpleMode = mode == UiMode.Simple; // 标记当前是否为简单模式。
        NetworkSection.IsVisible = !isSimpleMode;
        PageCaptionText.Text = isSimpleMode
            ? "创建房间并把对接码发给好友，或粘贴好友的对接码加入房间"
            : "创建或加入房间，查看网络状态，一键启动或停止";
        StartAllButton.Click += StartAllButton_Click;
        StopAllButton.Click += StopAllButton_Click;
        _runtimeManager.StatusChanged += RuntimeManager_StatusChanged;
        _runtimeManager.OutputReceived += RuntimeManager_OutputReceived;
        // 房间实例的输出同样进入最近活动；简单模式下这是唯一的运行输出来源。
        roomService.OutputReceived += RoomService_OutputReceived;
        RenderOverview();
    }

    /// <summary>
    /// 响应任一网络状态变化并刷新总览。
    /// </summary>
    /// <param name="instanceName">发生变化的实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">状态变化参数，类型为 CoreStatusChangedEventArgs，不可为空，必填。</param>
    private void RuntimeManager_StatusChanged(string instanceName, CoreStatusChangedEventArgs eventArgs)
    {
        Dispatcher.UIThread.Post(RenderOverview);
    }

    /// <summary>
    /// 响应网络运行输出并追加到最近活动区域。
    /// </summary>
    /// <param name="instanceName">产生输出的实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">输出参数，类型为 CoreOutputEventArgs，不可为空，必填。</param>
    private void RuntimeManager_OutputReceived(string instanceName, CoreOutputEventArgs eventArgs)
    {
        Dispatcher.UIThread.Post(() => AppendRecentActivity(instanceName, eventArgs));
    }

    /// <summary>
    /// 响应房间实例输出并追加到最近活动区域。
    /// </summary>
    /// <param name="instanceName">产生输出的房间实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">输出参数，类型为 CoreOutputEventArgs，不可为空，必填。</param>
    private void RoomService_OutputReceived(string instanceName, CoreOutputEventArgs eventArgs)
    {
        Dispatcher.UIThread.Post(() => AppendRecentActivity(instanceName, eventArgs));
    }

    /// <summary>
    /// 批量启动数据库中的全部网络。
    /// </summary>
    /// <param name="sender">触发事件的按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private async void StartAllButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_repository is null || _runtimeManager is null) return;
        _isBatchOperating = true;
        UpdateBatchButtons();
        try
        {
            await _runtimeManager.StartAllAsync(_repository.GetAll());
        }
        catch (Exception exception)
        {
            AppendRecentActivity("系统", new CoreOutputEventArgs(CoreOutputKind.StandardError, $"批量启动失败：{exception.Message}"));
        }
        finally
        {
            _isBatchOperating = false;
            RenderOverview();
        }
    }

    /// <summary>
    /// 批量停止当前应用管理的全部网络。
    /// </summary>
    /// <param name="sender">触发事件的按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private async void StopAllButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_repository is null || _runtimeManager is null) return;
        _isBatchOperating = true;
        UpdateBatchButtons();
        try
        {
            await _runtimeManager.StopAllAsync();
        }
        catch (Exception exception)
        {
            AppendRecentActivity("系统", new CoreOutputEventArgs(CoreOutputKind.StandardError, $"批量停止失败：{exception.Message}"));
        }
        finally
        {
            _isBatchOperating = false;
            RenderOverview();
        }
    }

    /// <summary>刷新运行状态面板、网络卡片和批量按钮。</summary>
    private void RenderOverview()
    {
        if (_repository is null || _runtimeManager is null) return;
        _profiles = _repository.GetAll().ToList();
        var runningCount = _runtimeManager.RunningCount;
        var autoStartCount = _profiles.Count(profile => profile.AutoStart);

        // 运行状态面板显示整体运行情况；没有网络运行时视为未运行，图标和圆点同步切换配色。
        ServiceStatusValueText.Text = runningCount > 0 ? $"{runningCount} 个网络运行中" : "网络未运行";
        ServiceStatusDescriptionText.Text = $"共 {_profiles.Count} 个网络 · {autoStartCount} 个自动启动";
        SummaryStatusIndicator.Fill = runningCount > 0 ? DesktopPalette.Success : DesktopPalette.Neutral;
        SummaryStatusIcon.Foreground = runningCount > 0 ? DesktopPalette.Accent : DesktopPalette.Muted;

        // 有网络运行时图标块切换为强调底色，未运行时恢复中性底色。
        SummaryStatusTile.Classes.Remove("accent");
        if (runningCount > 0)
        {
            SummaryStatusTile.Classes.Add("accent");
        }
        UpdateBatchButtons();

        NetworkSnapshotPanel.Children.Clear();
        if (_profiles.Count == 0)
        {
            NetworkSnapshotPanel.Children.Add(BuildSnapshotEmptyState());
            return;
        }

        foreach (var profile in _profiles)
        {
            var status = _runtimeManager.GetStatus(profile.InstanceName);
            NetworkSnapshotPanel.Children.Add(NetworkCardFactory.CreateCard(profile, status, profileId => _openNetworkDetail?.Invoke(profileId), null));
        }
    }

    /// <summary>
    /// 构建没有已保存网络时的空状态引导区。
    /// </summary>
    /// <returns>空状态控件，类型为 StackPanel。</returns>
    private static StackPanel BuildSnapshotEmptyState()
    {
        var panel = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 36),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        // 空状态用浅色方角图标块承载网络图形，与页面中的其他空状态保持一致。
        var iconRing = new Border
        {
            Width = 56,
            Height = 56,
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 0, 0, 6),
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = DesktopPalette.NeutralSoft,
            Child = new PathIcon
            {
                Width = 24,
                Height = 24,
                Foreground = DesktopPalette.Placeholder,
                Data = Geometry.Parse("M12,2A5,5 0 0,0 7,7C7,8.64 7.79,10.09 9,11V13H7A5,5 0 0,0 2,18V22H22V18A5,5 0 0,0 17,13H15V11C16.21,10.09 17,8.64 17,7A5,5 0 0,0 12,2Z")
            }
        };
        panel.Children.Add(iconRing);
        panel.Children.Add(new TextBlock { Classes = { "empty-title" }, Text = "还没有保存任何网络" });
        panel.Children.Add(new TextBlock { Classes = { "empty-caption" }, Text = "在“网络”页新建网络后可在此查看运行状态" });
        return panel;
    }

    /// <summary>刷新批量启停按钮的可用状态。</summary>
    private void UpdateBatchButtons()
    {
        // 批量操作执行中或没有已保存网络时禁用，防止重复提交。
        var enabled = !_isBatchOperating && _profiles.Count > 0;
        StartAllButton.IsEnabled = enabled;
        StopAllButton.IsEnabled = enabled;
    }

    /// <summary>
    /// 追加一条最近活动输出。
    /// </summary>
    /// <param name="instanceName">产生输出的实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">输出参数，类型为 CoreOutputEventArgs，不可为空，必填。</param>
    private void AppendRecentActivity(string instanceName, CoreOutputEventArgs eventArgs)
    {
        // 多行输出压缩为单行，保持最近活动区域整齐。
        var message = (eventArgs.Message ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        if (message.Length == 0) return;

        // 第一条真实输出到达后移除空提示。
        if (RecentActivityPanel.Children.Contains(RecentActivityEmptyText))
        {
            RecentActivityPanel.Children.Remove(RecentActivityEmptyText);
        }

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(72, GridUnitType.Pixel)));
        row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));

        // 时间列使用等宽字体，使多行输出的时间戳纵向对齐。
        var timeText = new TextBlock
        {
            Classes = { "mono" },
            Text = eventArgs.Timestamp.LocalDateTime.ToString("HH:mm:ss"),
            FontSize = 12,
            Foreground = DesktopPalette.Placeholder,
            VerticalAlignment = VerticalAlignment.Center
        };

        // 错误输出用危险色，系统输出用强调文字色，普通输出使用常规文字色。
        var messageText = new TextBlock
        {
            Text = $"{instanceName}：{message}",
            FontSize = 13,
            Foreground = eventArgs.Kind switch
            {
                CoreOutputKind.StandardError => DesktopPalette.Danger,
                CoreOutputKind.System => DesktopPalette.AccentText,
                _ => DesktopPalette.TextSecondary
            },
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(messageText, 1);
        row.Children.Add(timeText);
        row.Children.Add(messageText);
        RecentActivityPanel.Children.Add(row);

        // 超出保留上限时移除最早一条。
        while (RecentActivityPanel.Children.Count > MaxRecentActivityCount)
        {
            RecentActivityPanel.Children.RemoveAt(0);
        }
    }
}
