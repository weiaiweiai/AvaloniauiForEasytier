using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniauiForEasytier.Services;
using AvaloniauiForEasytier.Styles;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 快速开始面板：嵌入首页，一行命令创建、加入或退出唯一保留的房间；房间由 RoomService 独立管理，
/// 入口节点一律取自服务器列表。
/// </summary>
public partial class QuickStartView : UserControl
{
    /// <summary>加入后等待发现其他节点的最大轮询次数。</summary>
    private const int NodeDiscoveryPollCount = 15;

    /// <summary>节点快照的轮询间隔。</summary>
    private static readonly TimeSpan NodeDiscoveryPollInterval = TimeSpan.FromSeconds(1);

    /// <summary>加入流程四个步骤的名称，顺序与界面一致。</summary>
    private static readonly string[] StepNames = { "校验对接码", "保存房间", "启动实例", "发现节点" };

    private readonly RoomService? _roomService;
    private readonly ServerEndpointRepository? _serverRepository;
    private readonly Action? _openServers;
    private readonly List<Ellipse> _stepDots = new();
    private readonly List<TextBlock> _stepTexts = new();
    private QuickRoom? _currentRoom; // 当前保留的房间；没有房间时为空。
    private JoinCodeParseResult? _parsedCode; // 输入框当前解析成功的对接码结果；输入为空、无效或被单房间限制拦截时为空。
    private int _serverCount; // 服务器列表中的入口节点数量。
    private int _joinAttempt; // 加入尝试序号，用于让过期的节点轮询失效。
    private bool _isCreating; // 标记创建房间流程是否正在执行，避免重复提交。
    private bool _isJoining; // 标记加入房间流程是否正在执行，避免重复提交。
    private bool _isLeaving; // 标记退出房间流程是否正在执行，避免重复提交。

    /// <summary>初始化设计器使用的快速开始面板。</summary>
    public QuickStartView()
    {
        InitializeComponent();
        BuildSteps();
    }

    /// <summary>
    /// 初始化快速开始面板。
    /// </summary>
    /// <param name="roomService">房间服务，类型为 RoomService，不可为空，必填。</param>
    /// <param name="serverRepository">服务器地址仓储，类型为 ServerEndpointRepository，不可为空，必填。</param>
    /// <param name="openServers">切换到服务器列表页的回调，类型为 Action，可空，非必填。</param>
    public QuickStartView(RoomService roomService, ServerEndpointRepository serverRepository, Action? openServers = null)
    {
        _roomService = roomService ?? throw new ArgumentNullException(nameof(roomService));
        _serverRepository = serverRepository ?? throw new ArgumentNullException(nameof(serverRepository));
        _openServers = openServers;
        InitializeComponent();
        BuildSteps();
        CreateRoomButton.Click += CreateRoomButton_Click;
        CopyJoinCodeButton.Click += CopyJoinCodeButton_Click;
        FillJoinCodeButton.Click += FillJoinCodeButton_Click;
        LeaveRoomButton.Click += LeaveRoomButton_Click;
        JoinRoomButton.Click += JoinRoomButton_Click;
        OpenServersButton.Click += OpenServersButton_Click;
        JoinCodeTextBox.TextChanged += JoinCodeTextBox_TextChanged;
        _roomService.StatusChanged += RoomService_StatusChanged;
        RenderServerSummary();
    }

    /// <summary>面板每次显示时重新读取服务器列表和当前房间，反映在其他页面的改动。</summary>
    /// <param name="e">附加到可视树的参数，类型为 VisualTreeAttachmentEventArgs，不可为空，必填。</param>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RenderServerSummary();
    }

    /// <summary>
    /// 响应房间实例状态变化并刷新当前房间行与按钮状态。
    /// </summary>
    /// <param name="instanceName">房间实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">状态变化参数，类型为 CoreStatusChangedEventArgs，不可为空，必填。</param>
    private void RoomService_StatusChanged(string instanceName, CoreStatusChangedEventArgs eventArgs)
    {
        Dispatcher.UIThread.Post(() =>
        {
            RefreshCurrentRoom();
            UpdateButtons();
        });
    }

    /// <summary>构建加入流程的四个步骤指示项。</summary>
    private void BuildSteps()
    {
        foreach (var stepName in StepNames)
        {
            var dot = new Ellipse
            {
                Width = 7,
                Height = 7,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Fill = DesktopPalette.Neutral
            };

            var text = new TextBlock
            {
                FontSize = 12,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Foreground = DesktopPalette.Muted,
                Text = stepName
            };

            var item = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
            item.Children.Add(dot);
            item.Children.Add(text);
            JoinStepsPanel.Children.Add(item);
            _stepDots.Add(dot);
            _stepTexts.Add(text);
        }
    }

    /// <summary>
    /// 刷新步骤指示：已完成的步骤显示成功色，正在执行的步骤显示警告色，其余保持中性色。
    /// </summary>
    /// <param name="doneCount">已完成步骤数，类型为 int，取值零到步骤总数，必填。</param>
    /// <param name="runningIndex">正在执行的步骤序号，类型为 int，取值零到步骤总数减一；没有进行中的步骤时为负一，必填。</param>
    private void SetStepStates(int doneCount, int runningIndex)
    {
        for (var index = 0; index < _stepDots.Count; index++)
        {
            var isDone = index < doneCount; // 标记该步骤是否已完成。
            var isRunning = index == runningIndex; // 标记该步骤是否正在执行。
            _stepDots[index].Fill = isDone ? DesktopPalette.Success : isRunning ? DesktopPalette.Warning : DesktopPalette.Neutral;
            _stepTexts[index].Foreground = isDone ? DesktopPalette.Success : isRunning ? DesktopPalette.Warning : DesktopPalette.Muted;
        }
    }

    /// <summary>读取服务器列表并刷新面板头摘要、默认项说明、当前房间和按钮可用状态。</summary>
    private void RenderServerSummary()
    {
        if (_serverRepository is null || _roomService is null)
        {
            return;
        }

        _serverCount = _serverRepository.GetAll().Count;
        var hasServers = _serverCount > 0; // 标记服务器列表是否有可用入口节点。

        // 地址簿为空时无法通过入口节点碰面，创建与加入都禁用并在面板头提示。
        ServerIndicator.Fill = hasServers ? DesktopPalette.Success : DesktopPalette.Warning;
        ServerSummaryText.Text = hasServers
            ? $"服务器列表 {_serverCount} 个，创建与加入都作为入口节点"
            : "服务器列表为空，请先添加入口节点";
        DefaultHintText.Text = $"默认：节点名 {Environment.MachineName} · 自动分配地址 · 网络名与密码随机生成，只保留一个房间；双方“服务器列表”至少要有一个相同的入口节点才能碰面，对接码只走可信渠道分享。";
        RefreshCurrentRoom();
        UpdateButtons();
    }

    /// <summary>读取当前保留的房间：有房间时在结果行显示网络名与状态，并限制创建与加入。</summary>
    private void RefreshCurrentRoom()
    {
        if (_roomService is null)
        {
            return;
        }

        var room = _roomService.CurrentRoom;

        // 没有房间时恢复初始状态：隐藏结果行并恢复创建按钮文字。
        if (room is null)
        {
            _currentRoom = null;
            RoomResultRow.IsVisible = false;
            CreateRoomButtonText.Text = "创建房间并启动";
            return;
        }

        _currentRoom = room;
        RoomResultRow.IsVisible = true;
        RoomNameText.Text = room.DisplayText;
        RoomNameText.Foreground = DesktopPalette.Text;
        CreateRoomButtonText.Text = "已有一个房间";

        // 启动失败时附带运行时给出的原因，便于排查入口节点或原生库问题。
        var statusText = _roomService.Status == CoreProcessStatus.Failed
            ? $"启动失败：{_roomService.LastMessage ?? "未知原因"}"
            : DescribeStatus(_roomService.Status);
        ShowRoomStatus($"当前房间 {room.DisplayText} · {(room.IsOwner ? "我的房间" : "已加入")} · {statusText} · 加入于 {room.JoinedAt:HH:mm} · 对接码 {room.JoinCodeText}", DesktopPalette.TextSecondary);
    }

    /// <summary>
    /// 把运行状态转换为界面文字。
    /// </summary>
    /// <param name="status">运行状态，类型为 CoreProcessStatus，必填。</param>
    /// <returns>状态文字，类型为字符串。</returns>
    private static string DescribeStatus(CoreProcessStatus status)
    {
        return status switch
        {
            CoreProcessStatus.Running => "运行中",
            CoreProcessStatus.Starting => "启动中",
            CoreProcessStatus.Stopping => "停止中",
            CoreProcessStatus.Failed => "启动失败",
            _ => "已停止"
        };
    }

    /// <summary>按当前状态刷新创建、加入、复制和退出按钮的可用状态。</summary>
    private void UpdateButtons()
    {
        var hasServers = _serverCount > 0; // 标记服务器列表是否有可用入口节点。
        var hasRoom = _roomService?.CurrentRoom is not null; // 标记是否已有保留的房间。
        CreateRoomButton.IsEnabled = !_isCreating && hasServers && !hasRoom;
        JoinRoomButton.IsEnabled = !_isJoining && hasServers && _parsedCode is not null;
        CopyJoinCodeButton.IsEnabled = _currentRoom is not null;
        FillJoinCodeButton.IsEnabled = _currentRoom is not null;
        LeaveRoomButton.IsEnabled = !_isLeaving && hasRoom;
    }

    /// <summary>
    /// 更新当前房间行的状态文字。
    /// </summary>
    /// <param name="message">状态文字，类型为字符串，取值为非空文本，不可为空，必填。</param>
    /// <param name="foreground">文字颜色画刷，类型为 IBrush，不可为空，必填。</param>
    private void ShowRoomStatus(string message, IBrush foreground)
    {
        RoomStatusText.Text = message;
        RoomStatusText.Foreground = foreground;
    }

    /// <summary>
    /// 更新对接码输入框右侧的状态文字。
    /// </summary>
    /// <param name="message">状态文字，类型为字符串，取值为非空文本，不可为空，必填。</param>
    /// <param name="foreground">文字颜色画刷，类型为 IBrush；为空时恢复样式默认颜色，可为空，非必填。</param>
    private void ShowJoinStatus(string message, IBrush? foreground)
    {
        JoinStatusText.Text = message;

        // 没有指定颜色时清除本地取值，让样式中的弱化色生效。
        if (foreground is null)
        {
            JoinStatusText.ClearValue(TextBlock.ForegroundProperty);
        }
        else
        {
            JoinStatusText.Foreground = foreground;
        }
    }

    /// <summary>
    /// 输入变化时实时解析对接码并刷新状态提示与加入按钮。
    /// </summary>
    /// <param name="sender">触发事件的输入框，类型为对象，可为空，非必填。</param>
    /// <param name="e">文本变化参数，类型为 TextChangedEventArgs，不可为空，必填。</param>
    private void JoinCodeTextBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        // 空输入恢复初始提示，不算错误。
        if (string.IsNullOrWhiteSpace(JoinCodeTextBox.Text))
        {
            _parsedCode = null;
            ShowJoinStatus("粘贴好友发来的对接码", null);
            UpdateButtons();
            return;
        }

        var result = JoinCode.Parse(JoinCodeTextBox.Text);

        // 解析成功时显示房间名；已有房间时只允许重复进入同一房间，失败时显示原因。
        if (result.IsSucceeded)
        {
            var current = _roomService?.CurrentRoom; // 当前保留的房间。
            if (current is not null && (current.NetworkName != result.NetworkName || current.Password != result.Password))
            {
                _parsedCode = null;
                ShowJoinStatus($"已有房间 {current.DisplayText}，无法加入第二个房间；请先退出当前房间", DesktopPalette.Warning);
            }
            else
            {
                _parsedCode = result;
                ShowJoinStatus($"校验通过 · 房间 {result.NetworkName}", DesktopPalette.Success);
            }
        }
        else
        {
            _parsedCode = null;
            ShowJoinStatus(result.ErrorMessage ?? "对接码无效", DesktopPalette.Danger);
        }

        UpdateButtons();
    }

    /// <summary>
    /// 创建一个新房间并启动，网络名与密码随机生成。
    /// </summary>
    /// <param name="sender">触发事件的按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private async void CreateRoomButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_roomService is null || _isCreating)
        {
            return;
        }

        // 只能保留一个房间：已有房间时拒绝创建。
        if (_roomService.CurrentRoom is not null)
        {
            RoomResultRow.IsVisible = true;
            ShowRoomStatus("只能创建一个房间；如需更换请先退出当前房间", DesktopPalette.Warning);
            return;
        }

        _isCreating = true;
        UpdateButtons();
        RoomResultRow.IsVisible = true;
        ShowRoomStatus("正在创建并启动房间…", DesktopPalette.Muted);
        try
        {
            var started = await _roomService.CreateAsync();
            RefreshCurrentRoom();

            // 启动失败时保留房间记录，并显示运行时给出的原因。
            if (!started)
            {
                ShowRoomStatus($"房间已保存但启动失败：{_roomService.LastMessage ?? "未知原因"} · 可点击“填入加入框”后重新进入", DesktopPalette.Danger);
            }
        }
        catch (InvalidOperationException exception)
        {
            ShowRoomStatus(exception.Message, DesktopPalette.Warning);
        }
        catch (Exception exception)
        {
            ApplicationLogging.GetLogger(nameof(QuickStartView)).Error(exception, "创建房间失败");
            ShowRoomStatus($"创建房间失败：{exception.Message}", DesktopPalette.Danger);
        }
        finally
        {
            _isCreating = false;
            UpdateButtons();
        }
    }

    /// <summary>
    /// 把当前房间的完整对接码复制到系统剪贴板。
    /// </summary>
    /// <param name="sender">触发事件的按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private async void CopyJoinCodeButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_currentRoom is null)
        {
            return;
        }

        var code = _currentRoom.JoinCodeText; // 完整对接码。
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;

        // 剪贴板不可用时提示手动复制，不中断页面。
        if (clipboard is null)
        {
            ShowRoomStatus($"剪贴板不可用，请手动复制：{code}", DesktopPalette.Warning);
            return;
        }

        try
        {
            await clipboard.SetTextAsync(code);
            ShowRoomStatus($"已复制对接码 {code}", DesktopPalette.Success);
        }
        catch (Exception exception)
        {
            ShowRoomStatus($"复制失败，请手动复制：{code}（{exception.Message}）", DesktopPalette.Warning);
        }
    }

    /// <summary>
    /// 把当前房间的完整对接码填入加入输入框，便于停止后重新进入同一房间。
    /// </summary>
    /// <param name="sender">触发事件的按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void FillJoinCodeButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_currentRoom is null)
        {
            return;
        }

        JoinCodeTextBox.Text = _currentRoom.JoinCodeText;
    }

    /// <summary>
    /// 退出当前房间：停止实例并删除房间记录，面板恢复为可创建状态。
    /// </summary>
    /// <param name="sender">触发事件的按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private async void LeaveRoomButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_roomService is null || _isLeaving)
        {
            return;
        }

        _isLeaving = true;
        UpdateButtons();
        ShowRoomStatus("正在退出房间…", DesktopPalette.Muted);
        try
        {
            await _roomService.LeaveAsync();
        }
        catch (Exception exception)
        {
            ApplicationLogging.GetLogger(nameof(QuickStartView)).Error(exception, "退出房间失败");
            ShowRoomStatus($"退出房间失败：{exception.Message}", DesktopPalette.Danger);
            return;
        }
        finally
        {
            _isLeaving = false;
            RefreshCurrentRoom();
            UpdateButtons();
        }

        // 退出后同时收起加入进度行，避免残留上一次的进度。
        JoinProgressRow.IsVisible = false;
        SetStepStates(0, -1);

        // 先清空输入框再写提示，避免文本变化事件用默认提示覆盖“已退出房间”。
        JoinCodeTextBox.Text = string.Empty;
        _parsedCode = null;
        ShowJoinStatus("已退出房间", null);
    }

    /// <summary>
    /// 按输入的对接码加入或重新进入房间，随后轮询节点快照等待发现其他节点。
    /// </summary>
    /// <param name="sender">触发事件的按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private async void JoinRoomButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_roomService is null || _isJoining || _parsedCode is not { IsSucceeded: true } code)
        {
            return;
        }

        var current = _roomService.CurrentRoom; // 当前保留的房间。
        var isReentering = current is not null && current.NetworkName == code.NetworkName && current.Password == code.Password; // 标记是否为重新进入同一房间。

        _isJoining = true;
        var attempt = ++_joinAttempt;
        JoinProgressRow.IsVisible = true;
        JoinProgressText.Foreground = DesktopPalette.Muted;
        UpdateButtons();
        SetStepStates(0, 0);
        JoinProgressText.Text = "正在校验对接码…";
        try
        {
            SetStepStates(1, 1);
            JoinProgressText.Text = isReentering ? "对接码有效，正在重新进入当前房间…" : "对接码有效，正在保存房间…";

            SetStepStates(2, 2);
            JoinProgressText.Text = $"正在通过 FFI 启动实例 {code.InstanceName}…";
            var started = await _roomService.JoinAsync(code.DisplayText!);
            RefreshCurrentRoom();

            // 启动失败时直接显示运行时给出的原因。
            if (!started)
            {
                SetStepStates(2, -1);
                JoinProgressText.Foreground = DesktopPalette.Danger;
                JoinProgressText.Text = $"启动失败：{_roomService.LastMessage ?? "未知原因"}";
                return;
            }

            SetStepStates(3, 3);
            JoinProgressText.Text = "实例已启动，正在发现房间内其他节点…";
            await WaitForOtherNodesAsync(code.NetworkName!, attempt);
        }
        catch (InvalidOperationException exception)
        {
            JoinProgressRow.IsVisible = false;
            ShowJoinStatus(exception.Message, DesktopPalette.Warning);
        }
        catch (Exception exception)
        {
            ApplicationLogging.GetLogger(nameof(QuickStartView)).Error(exception, "加入房间失败");
            JoinProgressText.Foreground = DesktopPalette.Danger;
            JoinProgressText.Text = $"加入房间失败：{exception.Message}";
        }
        finally
        {
            _isJoining = false;
            UpdateButtons();
        }
    }

    /// <summary>
    /// 轮询节点快照，直到发现本机以外的节点或达到最大次数；结果写入进度文本。
    /// </summary>
    /// <param name="networkName">房间网络名，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="attempt">当前加入尝试序号，类型为 int，取值为正数，用于让过期的轮询失效，必填。</param>
    /// <returns>异步等待任务，类型为 Task。</returns>
    private async Task WaitForOtherNodesAsync(string networkName, int attempt)
    {
        for (var poll = 0; poll < NodeDiscoveryPollCount; poll++)
        {
            await Task.Delay(NodeDiscoveryPollInterval);

            // 面板发起了新的加入流程时放弃旧轮询。
            if (attempt != _joinAttempt || _roomService is null)
            {
                return;
            }

            // 快照采集调用 FFI，放到后台线程执行，避免阻塞界面。
            var snapshot = await Task.Run(() => _roomService.GetSnapshot());

            // 快照为空可能是采集瞬时失败；实例仍在运行时继续轮询，否则按停止处理。
            if (snapshot is null)
            {
                if (_roomService.Status is CoreProcessStatus.Running or CoreProcessStatus.Starting)
                {
                    continue;
                }

                SetStepStates(3, -1);
                JoinProgressText.Foreground = DesktopPalette.Danger;
                JoinProgressText.Text = "实例已停止，加入流程中断";
                return;
            }

            // 快照报告实例未运行时结束等待，并显示实例给出的错误原因。
            if (!snapshot.IsRunning)
            {
                SetStepStates(3, -1);
                JoinProgressText.Foreground = DesktopPalette.Danger;
                JoinProgressText.Text = snapshot.ErrorMessage is { Length: > 0 } error ? $"实例异常：{error}" : "实例已停止，加入流程中断";
                return;
            }

            var otherNodeCount = snapshot.Nodes.Count(node => node.PeerId != snapshot.MyPeerId); // 本机以外的节点数量。
            var addressText = snapshot.VirtualIpv4 is null ? string.Empty : $" · 本机虚拟 IP {snapshot.VirtualIpv4}"; // 本机虚拟地址提示。

            // 发现其他节点即视为接通，完成最后一步。
            if (otherNodeCount > 0)
            {
                SetStepStates(4, -1);
                JoinProgressText.Foreground = DesktopPalette.Success;
                JoinProgressText.Text = $"已加入房间 {networkName} · 在线节点 {snapshot.Nodes.Count}（含本机）{addressText}";
                return;
            }
        }

        // 超时仍未发现其他节点：实例已启动但尚未碰面，提示核对而不视为失败。
        SetStepStates(3, -1);
        JoinProgressText.Foreground = DesktopPalette.Warning;
        JoinProgressText.Text = "实例已启动，尚未发现其他节点；请确认对方已加入、对接码一致且入口节点可达";
    }

    /// <summary>
    /// 切换到服务器列表页维护入口节点。
    /// </summary>
    /// <param name="sender">触发事件的按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void OpenServersButton_Click(object? sender, RoutedEventArgs e)
    {
        _openServers?.Invoke();
    }
}
