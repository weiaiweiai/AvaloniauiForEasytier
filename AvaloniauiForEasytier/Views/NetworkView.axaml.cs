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
using System.Threading.Tasks;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 以网络为主体：列表展示网络卡片，详情页集中启停、配置以及节点和路由查看。
/// </summary>
public partial class NetworkView : UserControl
{
    private readonly NetworkProfileRepository? _repository;
    private readonly ServerEndpointRepository? _serverRepository;
    private readonly NetworkRuntimeManager? _runtimeManager;
    private List<NetworkProfile> _profiles = new();
    private NetworkProfile? _selectedProfile;
    private readonly DispatcherTimer? _detailDataTimer;
    private bool _isLoadingDetailData; // 标记节点路由快照是否正在采集，防止并发调用 FFI。

    /// <summary>初始化设计器使用的网络视图。</summary>
    public NetworkView() { InitializeComponent(); }

    /// <summary>
    /// 初始化以网络为主体的网络视图。
    /// </summary>
    /// <param name="repository">网络配置仓储，类型为 NetworkProfileRepository，不可为空，必填。</param>
    /// <param name="serverRepository">服务器地址仓储，类型为 ServerEndpointRepository，不可为空，必填。</param>
    /// <param name="runtimeManager">多实例运行时管理器，类型为 NetworkRuntimeManager，不可为空，必填。</param>
    public NetworkView(NetworkProfileRepository repository, ServerEndpointRepository serverRepository, NetworkRuntimeManager runtimeManager)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _serverRepository = serverRepository ?? throw new ArgumentNullException(nameof(serverRepository));
        _runtimeManager = runtimeManager ?? throw new ArgumentNullException(nameof(runtimeManager));
        InitializeComponent();
        NewNetworkButton.Click += NewNetworkButton_Click;
        EmptyStateNewNetworkButton.Click += NewNetworkButton_Click;
        BackToListButton.Click += BackToListButton_Click;
        StartNetworkButton.Click += StartNetworkButton_Click;
        DeleteNetworkButton.Click += DeleteNetworkButton_Click;
        SaveProfileButton.Click += SaveProfileButton_Click;
        DhcpEnabledToggle.IsCheckedChanged += DhcpEnabledToggle_IsCheckedChanged;
        RefreshPeersButton.Click += RefreshDataButton_Click;
        RefreshRoutesButton.Click += RefreshDataButton_Click;
        DetailTabControl.SelectionChanged += DetailTabControl_SelectionChanged;
        _runtimeManager.StatusChanged += RuntimeManager_StatusChanged;

        // 节点与路由数据按固定周期自动刷新，仅在详情可见且网络运行中时生效。
        _detailDataTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _detailDataTimer.Tick += DetailDataTimer_Tick;
        _detailDataTimer.Start();
        ClearSelection();
    }

    /// <summary>
    /// 选中指定网络并展示详情；配置不存在时清除选择。
    /// </summary>
    /// <param name="profileId">网络主键，类型为 long，取值为大于零的数据库主键，必填。</param>
    /// <param name="tabIndex">详情标签页序号，类型为 int，取值零为配置、一为节点、二为路由；缺省为零，非必填。</param>
    public void OpenNetworkDetail(long profileId, int tabIndex = 0)
    {
        if (_repository is null) return;
        var profile = _repository.GetById(profileId);
        if (profile is null)
        {
            ClearSelection();
            return;
        }

        _selectedProfile = profile;
        FillEditor(profile);
        UpdateDetailHeader();
        ShowDetail(tabIndex);
        RenderNetworkList();
    }

    /// <summary>
    /// 响应任一网络状态变化并刷新侧边栏状态、详情头部和数据标签页。
    /// </summary>
    /// <param name="instanceName">发生变化的实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">状态变化参数，类型为 CoreStatusChangedEventArgs，不可为空，必填。</param>
    private void RuntimeManager_StatusChanged(string instanceName, CoreStatusChangedEventArgs eventArgs)
    {
        Dispatcher.UIThread.Post(() =>
        {
            // 列表状态始终刷新；详情可见时同步详情头部。
            RenderNetworkList();
            if (DetailRoot.IsVisible) UpdateDetailHeader();

            // 状态变化可能意味着实例刚启动或已停止，立即刷新数据标签页内容。
            _ = RefreshDetailDataAsync();
        });
    }

    /// <summary>重建网络卡片列表，并按是否有已保存网络切换空状态。</summary>
    private void RenderNetworkList()
    {
        if (_repository is null || _runtimeManager is null) return;
        _profiles = _repository.GetAll().ToList();

        NetworkListPanel.Children.Clear();
        ListEmptyRoot.IsVisible = _profiles.Count == 0;

        foreach (var profile in _profiles)
        {
            var status = _runtimeManager.GetStatus(profile.InstanceName);
            NetworkListPanel.Children.Add(NetworkCardFactory.CreateCard(profile, status, id => OpenNetworkDetail(id), ToggleNetwork));
        }
    }

    /// <summary>
    /// 启动或停止指定网络；只影响该网络，不改变当前打开的详情。
    /// </summary>
    /// <param name="profileId">网络主键，类型为 long，取值为大于零的数据库主键，必填。</param>
    private async void ToggleNetwork(long profileId)
    {
        if (_runtimeManager is null) return;
        var profile = _profiles.FirstOrDefault(item => item.Id == profileId);
        if (profile is null) return;

        var status = _runtimeManager.GetStatus(profile.InstanceName);

        // 运行中或状态切换中的网络执行停止，其余状态执行启动。
        if (status is CoreProcessStatus.Running or CoreProcessStatus.Starting or CoreProcessStatus.Stopping)
        {
            await _runtimeManager.StopAsync(profile.InstanceName);
        }
        else
        {
            await _runtimeManager.StartAsync(profile);
        }
    }

    /// <summary>
    /// 响应返回按钮，关闭详情并回到网络列表。
    /// </summary>
    /// <param name="sender">触发事件的返回按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void BackToListButton_Click(object? sender, RoutedEventArgs e) => ClearSelection();

    /// <summary>清除选择并回到网络列表。</summary>
    private void ClearSelection()
    {
        _selectedProfile = null;
        DetailRoot.IsVisible = false;
        ListRoot.IsVisible = true;
        RenderNetworkList();
    }

    /// <summary>
    /// 显示选中网络的详情并打开指定标签页。
    /// </summary>
    /// <param name="tabIndex">标签页序号，类型为 int，取值零为配置、一为节点、二为路由；缺省为零，非必填。</param>
    private void ShowDetail(int tabIndex = 0)
    {
        ListRoot.IsVisible = false;
        DetailRoot.IsVisible = true;
        DetailTabControl.SelectedIndex = tabIndex;
    }

    /// <summary>
    /// 新建一个未保存的网络并进入详情编辑。
    /// </summary>
    /// <param name="sender">触发事件的新建按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void NewNetworkButton_Click(object? sender, RoutedEventArgs e)
    {
        _selectedProfile = new NetworkProfile { ProfileName = "新网络", InstanceName = $"easytier-{DateTime.Now:HHmmss}", NetworkName = "easytier" };
        FillEditor(_selectedProfile);
        UpdateDetailHeader();
        ShowDetail();
        RenderNetworkList();
    }

    /// <summary>
    /// 启动或停止详情页当前网络。
    /// </summary>
    /// <param name="sender">触发事件的启停按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private async void StartNetworkButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_selectedProfile is null || _runtimeManager is null) return;
        var status = _runtimeManager.GetStatus(_selectedProfile.InstanceName);

        // 运行中或状态切换中的网络执行停止，其余状态执行启动。
        if (status is CoreProcessStatus.Running or CoreProcessStatus.Starting or CoreProcessStatus.Stopping)
        {
            await _runtimeManager.StopAsync(_selectedProfile.InstanceName);
        }
        else
        {
            await _runtimeManager.StartAsync(_selectedProfile);
        }
    }

    /// <summary>
    /// 删除详情页当前网络；未保存的新网络视为放弃编辑。
    /// </summary>
    /// <param name="sender">触发事件的删除按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void DeleteNetworkButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_repository is null || _selectedProfile is null) return;

        // 未保存的新网络没有数据库记录，直接清除选择。
        if (_selectedProfile.Id == 0)
        {
            ClearSelection();
            return;
        }

        if (_runtimeManager?.GetStatus(_selectedProfile.InstanceName) is CoreProcessStatus.Running or CoreProcessStatus.Starting or CoreProcessStatus.Stopping)
        {
            ProfileStatusText.Text = "请先停止运行中的网络";
            return;
        }

        _repository.Delete(_selectedProfile.Id);
        ClearSelection();
    }

    /// <summary>
    /// 保存详情页编辑器中的网络参数。
    /// </summary>
    /// <param name="sender">触发事件的保存按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void SaveProfileButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_repository is null || _selectedProfile is null) return;
        var profile = _selectedProfile;
        var originalInstanceName = profile.InstanceName;

        // 运行中的实例参数不可直接修改，避免数据库配置与已启动实例脱节。
        if (_runtimeManager?.GetStatus(originalInstanceName) is CoreProcessStatus.Running or CoreProcessStatus.Starting or CoreProcessStatus.Stopping)
        {
            ProfileStatusText.Text = "请先停止网络再保存修改";
            return;
        }

        profile.ProfileName = string.IsNullOrWhiteSpace(ProfileNameTextBox.Text) ? "未命名网络" : ProfileNameTextBox.Text.Trim();
        profile.InstanceName = string.IsNullOrWhiteSpace(InstanceNameTextBox.Text) ? "easytier-desktop" : InstanceNameTextBox.Text.Trim();
        profile.NetworkName = string.IsNullOrWhiteSpace(NetworkNameTextBox.Text) ? "easytier" : NetworkNameTextBox.Text.Trim();
        profile.NetworkSecret = EmptyToNull(NetworkSecretTextBox.Text);
        profile.DhcpEnabled = DhcpEnabledToggle.IsChecked == true;
        profile.Ipv4 = EmptyToNull(Ipv4TextBox.Text);
        // 关闭 DHCP 时必须提供静态地址，否则 EasyTier 无法为当前实例配置虚拟 IPv4。
        if (!profile.DhcpEnabled && string.IsNullOrWhiteSpace(profile.Ipv4))
        {
            ProfileStatusText.Text = "关闭 DHCP 时必须填写虚拟网段，例如 10.126.0.1/24";
            Ipv4TextBox.Focus();
            return;
        }
        profile.Hostname = EmptyToNull(HostnameTextBox.Text);
        profile.PeerUris = CollectSelectedPeerAddresses(); // 按勾选列表收集信令服务器地址。

        // 逐行校验勾选的信令服务器地址，格式错误时提示原因并阻止保存。
        foreach (var peerAddress in ParseStoredPeerLines(profile.PeerUris))
        {
            var addressError = PeerAddressValidator.Validate(peerAddress);
            if (addressError is not null)
            {
                ProfileStatusText.Text = $"信令服务器地址“{peerAddress}”格式不正确：{addressError}";
                return;
            }
        }

        profile.AutoStart = AutoStartToggle.IsChecked == true;
        if (_repository.IsInstanceNameUsed(profile.InstanceName, profile.Id)) { ProfileStatusText.Text = "实例名称已被其他网络使用"; return; }
        _repository.Save(profile);
        _selectedProfile = profile;
        UpdateDetailHeader();
        RenderNetworkList();
        ProfileStatusText.Text = profile.DhcpEnabled && string.IsNullOrWhiteSpace(profile.PeerUris)
            ? "网络已保存；DHCP 需要至少一个可达信令服务器"
            : "网络已保存";
    }

    /// <summary>
    /// 按服务器地址簿和当前配置重建信令服务器地址勾选列表。
    /// </summary>
    /// <param name="profile">网络配置，类型为 NetworkProfile，不可为空，必填。</param>
    private void RenderServerAddressList(NetworkProfile profile)
    {
        if (_serverRepository is null) return;
        ServerListPanel.Children.Clear();
        var selectedLines = ParseStoredPeerLines(profile.PeerUris);
        var servers = _serverRepository.GetAll();

        // 地址簿为空且配置中没有已保存地址时，提示先维护服务器列表。
        if (servers.Count == 0 && selectedLines.Count == 0)
        {
            ServerListPanel.Children.Add(new TextBlock
            {
                Classes = { "hint" },
                Text = "服务器列表为空，请先在“服务器列表”页添加"
            });
            return;
        }

        var usedAddresses = new List<string>(); // 地址簿中已展示的地址，用于识别配置里的自定义地址。
        foreach (var server in servers)
        {
            var address = server.Address.Trim();
            usedAddresses.Add(address);
            ServerListPanel.Children.Add(CreatePeerCheckBox(server.Name, address, selectedLines.Contains(address, StringComparer.Ordinal), false));
        }

        // 配置中已保存但不在地址簿中的地址以自定义条目保留，勾选状态保持原样，避免保存时丢失。
        foreach (var line in selectedLines)
        {
            if (!usedAddresses.Contains(line, StringComparer.Ordinal))
            {
                ServerListPanel.Children.Add(CreatePeerCheckBox("自定义地址", line, true, true));
            }
        }
    }

    /// <summary>
    /// 创建一个信令服务器地址勾选行。
    /// </summary>
    /// <param name="name">条目显示名称，类型为字符串，取值为服务器名称或自定义标注，必填。</param>
    /// <param name="address">该条目对应的地址，类型为字符串，取值去除首尾空白的节点地址，必填。</param>
    /// <param name="isChecked">是否勾选，类型为 bool；地址已在当前配置中时为真。</param>
    /// <param name="isCustom">是否为配置中保留的自定义地址，类型为 bool；为真时名称使用弱化文字色，必填。</param>
    /// <returns>勾选行控件，类型为 CheckBox。</returns>
    private static CheckBox CreatePeerCheckBox(string name, string address, bool isChecked, bool isCustom)
    {
        // 名称在上、地址在下，地址使用等宽字体便于核对协议和端口。
        var content = new StackPanel { Spacing = 2 };
        content.Children.Add(new TextBlock
        {
            Classes = { "table-cell-strong" },
            Text = name,
            Foreground = isCustom ? DesktopPalette.Muted : DesktopPalette.Text
        });
        content.Children.Add(new TextBlock
        {
            Classes = { "table-cell-mono" },
            Text = address
        });

        return new CheckBox
        {
            Content = content,
            Tag = address, // Tag 保存提交时使用的地址文本。
            IsChecked = isChecked
        };
    }

    /// <summary>
    /// 收集勾选中的信令服务器地址并按行合并。
    /// </summary>
    /// <returns>按行合并的地址文本，类型为字符串可空值；没有勾选时返回 null。</returns>
    private string? CollectSelectedPeerAddresses()
    {
        var addresses = ServerListPanel.Children.OfType<CheckBox>()
            .Where(box => box.IsChecked == true && box.Tag is string)
            .Select(box => ((string)box.Tag!).Trim())
            .Where(address => address.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return addresses.Count == 0 ? null : string.Join(Environment.NewLine, addresses);
    }

    /// <summary>
    /// 解析配置中按行保存的信令服务器地址。
    /// </summary>
    /// <param name="peerUris">按行保存的地址文本，类型为字符串，可为空，非必填。</param>
    /// <returns>去重后的地址行列表，类型为 List&lt;string&gt;。</returns>
    private static List<string> ParseStoredPeerLines(string? peerUris)
    {
        return (peerUris ?? string.Empty)
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 用网络参数回填编辑器控件。
    /// </summary>
    /// <param name="profile">网络配置，类型为 NetworkProfile，不可为空，必填。</param>
    private void FillEditor(NetworkProfile profile)
    {
        InstanceNameTextBox.Text = profile.InstanceName;
        ProfileNameTextBox.Text = profile.ProfileName;
        NetworkNameTextBox.Text = profile.NetworkName;
        NetworkSecretTextBox.Text = profile.NetworkSecret;
        Ipv4TextBox.Text = profile.Ipv4;
        DhcpEnabledToggle.IsChecked = profile.DhcpEnabled;
        UpdateDhcpEditorState();
        HostnameTextBox.Text = profile.Hostname;
        RenderServerAddressList(profile); // 按地址簿和已保存地址重建信令服务器勾选列表。
        AutoStartToggle.IsChecked = profile.AutoStart;

        // 提示当前编辑来源：已保存网络已加载数据库参数，新网络尚未保存。
        ProfileStatusText.Text = profile.Id == 0 ? "新网络尚未保存" : "已加载数据库中的网络参数";
    }

    /// <summary>
    /// 响应 DHCP 开关变化并同步静态地址输入框的可编辑状态。
    /// </summary>
    /// <param name="sender">触发变化的 DHCP 开关，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void DhcpEnabledToggle_IsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        UpdateDhcpEditorState();
    }

    /// <summary>
    /// 按 DHCP 开关状态更新静态地址输入框和提示文本。
    /// </summary>
    private void UpdateDhcpEditorState()
    {
        var dhcpEnabled = DhcpEnabledToggle.IsChecked == true; // 标记当前是否由网络自动分配虚拟地址。
        Ipv4TextBox.IsEnabled = !dhcpEnabled;
        Ipv4TextBox.Opacity = dhcpEnabled ? 0.65 : 1.0;
    }

    /// <summary>
    /// 响应刷新按钮，立即采集节点和路由数据。
    /// </summary>
    /// <param name="sender">触发事件的刷新按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void RefreshDataButton_Click(object? sender, RoutedEventArgs e)
    {
        _ = RefreshDetailDataAsync();
    }

    /// <summary>
    /// 响应标签页切换，进入节点或路由页时立即刷新数据。
    /// </summary>
    /// <param name="sender">触发事件的标签控件，类型为对象，可为空，非必填。</param>
    /// <param name="e">选择变化参数，类型为 SelectionChangedEventArgs，不可为空，必填。</param>
    private void DetailTabControl_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // 配置页不消耗采集开销，只有节点和路由页需要立即刷新。
        if (DetailTabControl.SelectedIndex is 1 or 2)
        {
            _ = RefreshDetailDataAsync();
        }
    }

    /// <summary>
    /// 响应定时器心跳，详情可见时自动刷新节点和路由数据。
    /// </summary>
    /// <param name="sender">触发事件的定时器，类型为对象，可为空，非必填。</param>
    /// <param name="e">事件参数，类型为 EventArgs，不可为空，必填。</param>
    private void DetailDataTimer_Tick(object? sender, EventArgs e)
    {
        // 定时刷新只在详情可见且已选中网络时执行，避免后台空转。
        if (DetailRoot.IsVisible && _selectedProfile is not null)
        {
            _ = RefreshDetailDataAsync();
        }
    }

    /// <summary>
    /// 采集并渲染当前网络的节点和路由数据。
    /// </summary>
    /// <returns>异步刷新任务，类型为 Task。</returns>
    private async Task RefreshDetailDataAsync()
    {
        if (_runtimeManager is null)
        {
            return;
        }

        // 未选中网络或网络尚未保存时没有可采集的实例。
        if (_selectedProfile is null || _selectedProfile.Id == 0)
        {
            RenderEmptyDataTabs(_selectedProfile is null ? "未选择网络" : "网络尚未保存，保存并启动后可查看数据");
            return;
        }

        var instanceName = _selectedProfile.InstanceName;

        // 只有运行中的实例才能通过 FFI 采集到节点和路由数据。
        if (_runtimeManager.GetStatus(instanceName) != CoreProcessStatus.Running)
        {
            RenderEmptyDataTabs("网络未运行，启动后可查看节点和路由数据");
            return;
        }

        // 上一次采集尚未完成时跳过本次刷新，避免并发调用 FFI。
        if (_isLoadingDetailData)
        {
            return;
        }

        _isLoadingDetailData = true;
        try
        {
            var snapshot = await Task.Run(() => _runtimeManager.GetNetworkSnapshot(instanceName));

            // 采集期间用户可能切换到其他网络，实例名不匹配时放弃渲染。
            if (_selectedProfile?.InstanceName != instanceName)
            {
                return;
            }

            RenderDetailData(snapshot);
        }
        catch (Exception exception)
        {
            ApplicationLogging.GetLogger(nameof(NetworkView)).Error(exception, "刷新网络详情数据失败");
            RenderEmptyDataTabs("读取节点和路由数据失败，请查看日志");
        }
        finally
        {
            _isLoadingDetailData = false;
        }
    }

    /// <summary>
    /// 渲染一次快照到节点和路由表格。
    /// </summary>
    /// <param name="snapshot">网络运行快照，类型为 EasyTierNetworkSnapshot，可为空，非必填。</param>
    private void RenderDetailData(EasyTierNetworkSnapshot? snapshot)
    {
        // 快照缺失说明 FFI 没有上报该实例数据，通常为实例仍在初始化。
        if (snapshot is null)
        {
            RenderEmptyDataTabs("暂无运行数据，实例可能仍在初始化");
            return;
        }

        // 实例内部失败时优先展示错误说明，例如 Windows 未以管理员运行导致虚拟网卡创建失败。
        if (!string.IsNullOrWhiteSpace(snapshot.ErrorMessage))
        {
            RenderEmptyDataTabs($"实例错误：{snapshot.ErrorMessage}");
            return;
        }

        // FFI 上报实例未运行时提示检查实例状态，避免误以为数据缺失。
        if (!snapshot.IsRunning)
        {
            RenderEmptyDataTabs("实例未在运行，请停止后重新启动网络");
            return;
        }

        RenderPeerRows(snapshot);
        RenderRouteRows(snapshot);
        DetailAddressText.Text = string.IsNullOrWhiteSpace(snapshot.VirtualIpv4)
            ? "等待网络分配"
            : snapshot.VirtualIpv4;
        var updatedText = $"更新于 {DateTime.Now:HH:mm:ss}"; // 数据刷新时间标注。
        PeersUpdatedText.Text = updatedText;
        RoutesUpdatedText.Text = updatedText;
    }

    /// <summary>
    /// 在节点和路由表格中显示占位说明。
    /// </summary>
    /// <param name="reason">占位说明文本，类型为字符串，取值为非空原因描述，必填。</param>
    private void RenderEmptyDataTabs(string reason)
    {
        // 运行中的 DHCP 实例尚未采集到地址时显示等待状态，其余情况恢复地址占位文本。
        var status = _selectedProfile is null || _runtimeManager is null
            ? CoreProcessStatus.Stopped
            : _runtimeManager.GetStatus(_selectedProfile.InstanceName);
        DetailAddressText.Text = status == CoreProcessStatus.Running && _selectedProfile?.DhcpEnabled == true
            ? "等待网络分配"
            : "--";

        // 没有可展示的数据时保留表头，让用户仍能看到表格结构。
        PeersRowsPanel.Children.Clear();
        PeersRowsPanel.Children.Add(BuildPeerHeaderRow());
        PeersRowsPanel.Children.Add(BuildTableHint(reason));
        RoutesRowsPanel.Children.Clear();
        RoutesRowsPanel.Children.Add(BuildRouteHeaderRow());
        RoutesRowsPanel.Children.Add(BuildTableHint(reason));
        PeersUpdatedText.Text = string.Empty;
        RoutesUpdatedText.Text = string.Empty;
    }

    /// <summary>
    /// 构建表格内的居中占位说明。
    /// </summary>
    /// <param name="reason">占位说明文本，类型为字符串，取值为非空原因描述，必填。</param>
    /// <returns>占位说明控件，类型为 TextBlock。</returns>
    private static TextBlock BuildTableHint(string reason)
    {
        return new TextBlock
        {
            Classes = { "empty-caption" },
            Text = reason,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(20, 28),
            TextWrapping = TextWrapping.Wrap
        };
    }

    /// <summary>
    /// 渲染节点表格的表头和数据行。
    /// </summary>
    /// <param name="snapshot">网络运行快照，类型为 EasyTierNetworkSnapshot，不可为空，必填。</param>
    private void RenderPeerRows(EasyTierNetworkSnapshot snapshot)
    {
        PeersRowsPanel.Children.Clear();
        PeersRowsPanel.Children.Add(BuildPeerHeaderRow());

        // 实例已运行但还没有节点上报时在表头下方显示空态提示。
        if (snapshot.Nodes.Count == 0)
        {
            PeersRowsPanel.Children.Add(BuildTableHint("暂无节点数据"));
            return;
        }

        foreach (var node in snapshot.Nodes)
        {
            PeersRowsPanel.Children.Add(BuildPeerRow(node, snapshot.MyPeerId));
        }
    }

    /// <summary>
    /// 渲染路由表格的表头和数据行。
    /// </summary>
    /// <param name="snapshot">网络运行快照，类型为 EasyTierNetworkSnapshot，不可为空，必填。</param>
    private void RenderRouteRows(EasyTierNetworkSnapshot snapshot)
    {
        RoutesRowsPanel.Children.Clear();
        RoutesRowsPanel.Children.Add(BuildRouteHeaderRow());

        // 实例已运行但还没有路由上报时在表头下方显示空态提示。
        if (snapshot.Routes.Count == 0)
        {
            RoutesRowsPanel.Children.Add(BuildTableHint("暂无路由数据"));
            return;
        }

        foreach (var route in snapshot.Routes)
        {
            RoutesRowsPanel.Children.Add(BuildRouteRow(route, snapshot.MyPeerId));
        }
    }

    /// <summary>
    /// 创建节点表格使用的统一列定义。
    /// </summary>
    /// <returns>行网格，类型为 Grid。</returns>
    private static Grid CreatePeerRowGrid()
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(64, GridUnitType.Pixel)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1.4, GridUnitType.Star)) { MinWidth = 150 });
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1.2, GridUnitType.Star)) { MinWidth = 130 });
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(72, GridUnitType.Pixel)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(72, GridUnitType.Pixel)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(72, GridUnitType.Pixel)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(84, GridUnitType.Pixel)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(84, GridUnitType.Pixel)));
        return grid;
    }

    /// <summary>
    /// 创建路由表格使用的统一列定义。
    /// </summary>
    /// <returns>行网格，类型为 Grid。</returns>
    private static Grid CreateRouteRowGrid()
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(64, GridUnitType.Pixel)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1.4, GridUnitType.Star)) { MinWidth = 150 });
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1.2, GridUnitType.Star)) { MinWidth = 130 });
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(96, GridUnitType.Pixel)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(64, GridUnitType.Pixel)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(96, GridUnitType.Pixel)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)) { MinWidth = 100 });
        return grid;
    }

    /// <summary>
    /// 构建节点表格表头行。
    /// </summary>
    /// <returns>表头控件，类型为 Border。</returns>
    private static Border BuildPeerHeaderRow()
    {
        var grid = CreatePeerRowGrid();
        AddCell(grid, 0, "节点ID", "table-header");
        AddCell(grid, 1, "主机名称", "table-header");
        AddCell(grid, 2, "虚拟地址", "table-header");
        AddCell(grid, 3, "延迟", "table-header-num");
        AddCell(grid, 4, "丢包率", "table-header-num");
        AddCell(grid, 5, "隧道", "table-header");
        AddCell(grid, 6, "上行", "table-header-num");
        AddCell(grid, 7, "下行", "table-header-num");
        return BuildHeaderContainer(grid);
    }

    /// <summary>
    /// 构建一个节点的数据行。
    /// </summary>
    /// <param name="node">节点信息，类型为 EasyTierNodeInfo，不可为空，必填。</param>
    /// <param name="myPeerId">本机节点编号，类型为 uint，取值为零或正数，必填。</param>
    /// <returns>数据行控件，类型为 Border。</returns>
    private static Border BuildPeerRow(EasyTierNodeInfo node, uint myPeerId)
    {
        var grid = CreatePeerRowGrid();
        AddCell(grid, 0, node.PeerId.ToString(), "table-cell-mono");
        var hostname = string.IsNullOrWhiteSpace(node.Hostname) ? $"节点 {node.PeerId}" : node.Hostname!.Trim();

        // 本机节点在主机名后附加标注，方便与远端节点区分。
        if (node.PeerId == myPeerId)
        {
            hostname += "（本机）";
        }

        AddCell(grid, 1, hostname, "table-cell-strong");
        AddCell(grid, 2, node.VirtualIpv4 ?? "--", "table-cell-mono");
        AddCell(grid, 3, node.PathLatencyMs > 0 ? $"{node.PathLatencyMs} ms" : "--", "table-cell-num");
        AddCell(grid, 4, FormatLossRate(node.LossRate), "table-cell-num");
        AddCell(grid, 5, string.IsNullOrWhiteSpace(node.TunnelType) ? "--" : node.TunnelType!.ToUpperInvariant(), "table-cell-muted");
        AddCell(grid, 6, node.TxBytes > 0 ? FormatBytes(node.TxBytes) : "--", "table-cell-num");
        AddCell(grid, 7, node.RxBytes > 0 ? FormatBytes(node.RxBytes) : "--", "table-cell-num");
        return BuildDataRowContainer(grid);
    }

    /// <summary>
    /// 构建路由表格表头行。
    /// </summary>
    /// <returns>表头控件，类型为 Border。</returns>
    private static Border BuildRouteHeaderRow()
    {
        var grid = CreateRouteRowGrid();
        AddCell(grid, 0, "节点ID", "table-header");
        AddCell(grid, 1, "主机名称", "table-header");
        AddCell(grid, 2, "虚拟地址", "table-header");
        AddCell(grid, 3, "下一跳", "table-header");
        AddCell(grid, 4, "跳数", "table-header-num");
        AddCell(grid, 5, "路径延迟", "table-header-num");
        AddCell(grid, 6, "版本", "table-header");
        return BuildHeaderContainer(grid);
    }

    /// <summary>
    /// 构建一条路由的数据行。
    /// </summary>
    /// <param name="route">路由信息，类型为 EasyTierRouteInfo，不可为空，必填。</param>
    /// <param name="myPeerId">本机节点编号，类型为 uint，取值为零或正数，必填。</param>
    /// <returns>数据行控件，类型为 Border。</returns>
    private static Border BuildRouteRow(EasyTierRouteInfo route, uint myPeerId)
    {
        var grid = CreateRouteRowGrid();
        AddCell(grid, 0, route.PeerId.ToString(), "table-cell-mono");
        var hostname = string.IsNullOrWhiteSpace(route.Hostname) ? $"节点 {route.PeerId}" : route.Hostname!.Trim();

        // 本机节点在主机名后附加标注，方便与远端节点区分。
        if (route.PeerId == myPeerId)
        {
            hostname += "（本机）";
        }

        AddCell(grid, 1, hostname, "table-cell-strong");
        AddCell(grid, 2, route.VirtualIpv4 ?? "--", "table-cell-mono");

        // 下一跳等于目标节点本身时表示直连，否则显示中转节点编号。
        var nextHopText = route.NextHopPeerId == route.PeerId ? "直连" : $"节点 {route.NextHopPeerId}";
        AddCell(grid, 3, nextHopText, "table-cell-muted");
        AddCell(grid, 4, route.Cost.ToString(), "table-cell-num");
        AddCell(grid, 5, route.PathLatencyMs > 0 ? $"{route.PathLatencyMs} ms" : "--", "table-cell-num");
        AddCell(grid, 6, string.IsNullOrWhiteSpace(route.Version) ? "--" : route.Version!, "table-cell-muted");
        return BuildDataRowContainer(grid);
    }

    /// <summary>
    /// 构建表格表头容器。
    /// </summary>
    /// <param name="grid">表头网格，类型为 Grid，不可为空，必填。</param>
    /// <returns>表头容器，类型为 Border。</returns>
    private static Border BuildHeaderContainer(Grid grid)
    {
        return new Border
        {
            Classes = { "table-header-row" },
            Child = grid
        };
    }

    /// <summary>
    /// 构建表格数据行容器。
    /// </summary>
    /// <param name="grid">数据行网格，类型为 Grid，不可为空，必填。</param>
    /// <returns>数据行容器，类型为 Border。</returns>
    private static Border BuildDataRowContainer(Grid grid)
    {
        return new Border
        {
            Classes = { "table-row" },
            Child = grid
        };
    }

    /// <summary>
    /// 向行网格添加一个单元格文本。
    /// </summary>
    /// <param name="grid">目标行网格，类型为 Grid，不可为空，必填。</param>
    /// <param name="column">单元格列序号，类型为 int，取值为从零开始的列号，必填。</param>
    /// <param name="text">单元格文本，类型为字符串，取值为任意文本，必填。</param>
    /// <param name="styleClass">文本样式类名，类型为字符串，取值为 table-header、table-header-num、table-cell-strong、table-cell-muted、table-cell-mono 或 table-cell-num，必填。</param>
    private static void AddCell(Grid grid, int column, string text, string styleClass)
    {
        var textBlock = new TextBlock { Classes = { styleClass }, Text = text };
        Grid.SetColumn(textBlock, column);
        grid.Children.Add(textBlock);
    }

    /// <summary>
    /// 把丢包率格式化为百分比文本。
    /// </summary>
    /// <param name="lossRate">丢包率，类型为 double 可空值，取值为零到一，可为空。</param>
    /// <returns>丢包率文本，类型为字符串；未上报时返回占位符。</returns>
    private static string FormatLossRate(double? lossRate) => lossRate is null ? "--" : $"{lossRate.Value * 100:0.#}%";

    /// <summary>
    /// 把字节数格式化为可读的流量文本。
    /// </summary>
    /// <param name="bytes">字节数，类型为 ulong，取值为零或正数，必填。</param>
    /// <returns>流量文本，类型为字符串。</returns>
    private static string FormatBytes(ulong bytes) => bytes switch
    {
        >= 1024UL * 1024 * 1024 => $"{bytes / 1024.0 / 1024 / 1024:0.0} GB",
        >= 1024UL * 1024 => $"{bytes / 1024.0 / 1024:0.0} MB",
        >= 1024UL => $"{bytes / 1024.0:0.0} KB",
        _ => $"{bytes} B"
    };

    /// <summary>
    /// 构建详情头部启停按钮的图标加文字内容。
    /// </summary>
    /// <param name="isStopAction">是否为停止操作，类型为 bool；为真时显示停止图标和停止文字，必填。</param>
    /// <returns>按钮内容控件，类型为 StackPanel。</returns>
    private static StackPanel BuildStartButtonContent(bool isStopAction)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.Add(new PathIcon
        {
            Width = 12,
            Height = 12,
            Data = Geometry.Parse(isStopAction ? "M6,6H18V18H6V6Z" : "M8,5V19L19,12L8,5Z")
        });
        content.Children.Add(new TextBlock { Text = isStopAction ? "停止网络" : "启动网络" });
        return content;
    }

    /// <summary>刷新详情页头部的标题、状态徽标和按钮状态。</summary>
    private void UpdateDetailHeader()
    {
        if (_selectedProfile is null)
        {
            DetailTitleText.Text = "未选择网络";
            DetailInstanceText.Text = "--";
            DetailAddressText.Text = "--";
            ApplyStatusBadge(CoreProcessStatus.Stopped);
            return;
        }

        var profile = _selectedProfile;
        DetailTitleText.Text = profile.Id == 0 ? $"{profile.ProfileName}（未保存）" : profile.ProfileName;
        DetailInstanceText.Text = profile.InstanceName;
        var status = _runtimeManager?.GetStatus(profile.InstanceName) ?? CoreProcessStatus.Stopped;
        DetailAddressText.Text = status == CoreProcessStatus.Running && profile.DhcpEnabled
            ? "等待网络分配"
            : status == CoreProcessStatus.Running && !string.IsNullOrWhiteSpace(profile.Ipv4)
                ? profile.Ipv4.Trim()
                : "--";
        ApplyStatusBadge(status);

        // 头部按钮随状态切换：运行或切换中显示停止并禁用删除，其余显示启动。
        var isStopAction = status is CoreProcessStatus.Running or CoreProcessStatus.Starting or CoreProcessStatus.Stopping;
        StartNetworkButton.Content = BuildStartButtonContent(isStopAction);
        DeleteNetworkButton.IsEnabled = !isStopAction;
    }

    /// <summary>
    /// 按运行状态切换详情头部状态徽标的文字和配色。
    /// </summary>
    /// <param name="status">运行状态，类型为 CoreProcessStatus，取值为枚举定义的状态，必填。</param>
    private void ApplyStatusBadge(CoreProcessStatus status)
    {
        DetailStatusText.Text = NetworkCardFactory.GetStatusText(status);

        // 先移除全部状态类，再按当前状态追加，避免多次切换后类名叠加。
        DetailStatusBadge.Classes.Remove("running");
        DetailStatusBadge.Classes.Remove("warning");
        DetailStatusBadge.Classes.Remove("danger");
        var variantClass = status switch
        {
            CoreProcessStatus.Running => "running",
            CoreProcessStatus.Starting or CoreProcessStatus.Stopping => "warning",
            CoreProcessStatus.Failed => "danger",
            _ => null
        };
        if (variantClass is not null)
        {
            DetailStatusBadge.Classes.Add(variantClass);
        }
    }

    /// <summary>
    /// 将空白文本转换为可空字段。
    /// </summary>
    /// <param name="value">待转换文本，类型为字符串，可为空，非必填。</param>
    /// <returns>去除首尾空白后的文本，类型为字符串可空值。</returns>
    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
