using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NLog;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 快速开始房间的独立生命周期管理：创建、加入、退出唯一保留的房间，并持有自己的 EasyTier FFI 运行时。
/// 房间不写入网络配置表，与网络页的多网络管理互不相干。
/// </summary>
public sealed class RoomService : IAsyncDisposable
{
    private static readonly Logger Logger = ApplicationLogging.GetLogger(nameof(RoomService));
    private readonly QuickRoomRepository _roomRepository;
    private readonly ServerEndpointRepository _serverRepository;
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly object _syncRoot = new();
    private EasyTierFfiRuntime? _runtime; // 房间实例的 FFI 运行时；未创建或已释放时为空。
    private bool _isDisposed; // 标记服务是否已经释放。

    /// <summary>当前保留的房间；没有房间时为 null。</summary>
    public QuickRoom? CurrentRoom { get; private set; }

    /// <summary>房间实例状态发生变化时触发；参数为实例名称和状态变化参数。</summary>
    public event Action<string, CoreStatusChangedEventArgs>? StatusChanged;

    /// <summary>房间实例产生运行输出时触发；参数为实例名称和输出参数。</summary>
    public event Action<string, CoreOutputEventArgs>? OutputReceived;

    /// <summary>
    /// 初始化房间服务并读取已保留的房间。
    /// </summary>
    /// <param name="roomRepository">房间仓储，类型为 QuickRoomRepository，不可为空，必填。</param>
    /// <param name="serverRepository">服务器地址仓储，类型为 ServerEndpointRepository，不可为空，必填。</param>
    public RoomService(QuickRoomRepository roomRepository, ServerEndpointRepository serverRepository)
    {
        _roomRepository = roomRepository ?? throw new ArgumentNullException(nameof(roomRepository));
        _serverRepository = serverRepository ?? throw new ArgumentNullException(nameof(serverRepository));
        CurrentRoom = _roomRepository.Get();
    }

    /// <summary>获取房间实例是否正在运行；没有房间时为 false。</summary>
    public bool IsRunning
    {
        get
        {
            lock (_syncRoot)
            {
                return CurrentRoom is not null && _runtime is not null && _runtime.IsRunning;
            }
        }
    }

    /// <summary>获取房间实例当前状态；没有房间或尚未启动时返回 Stopped。</summary>
    public CoreProcessStatus Status
    {
        get
        {
            lock (_syncRoot)
            {
                return CurrentRoom is null || _runtime is null ? CoreProcessStatus.Stopped : _runtime.Status;
            }
        }
    }

    /// <summary>获取房间实例最近一次状态说明；没有运行时为空。</summary>
    public string? LastMessage
    {
        get
        {
            lock (_syncRoot)
            {
                return _runtime?.LastMessage;
            }
        }
    }

    /// <summary>
    /// 创建一个新房间并启动：网络名和密码均随机生成；已有房间时拒绝。
    /// </summary>
    /// <param name="cancellationToken">取消启动等待的令牌，类型为 CancellationToken，取值为可取消或不可取消令牌，非必填。</param>
    /// <returns>启动结果，类型为 Task&lt;bool&gt;；实例启动成功返回 true。</returns>
    /// <exception cref="InvalidOperationException">已有房间或服务器列表没有有效入口节点时抛出，消息可直接显示。</exception>
    public async Task<bool> CreateAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        // 只允许保留一个房间：已有房间时必须先退出。
        if (CurrentRoom is not null)
        {
            throw new InvalidOperationException($"已有房间 {CurrentRoom.DisplayText}，请先退出当前房间");
        }

        var room = new QuickRoom
        {
            NetworkName = JoinCode.GenerateSegment(), // 随机生成的虚拟网络名称。
            Password = JoinCode.GenerateSegment(), // 随机生成的认证密钥。
            IsOwner = true, // 本机创建的房间。
            JoinedAt = DateTime.Now // 创建时间。
        };
        return await StartRoomAsync(room, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 按对接码加入房间并启动；已有不同房间时拒绝，同一房间视为重新进入。
    /// </summary>
    /// <param name="code">对接码，类型为字符串，取值为 AVAET-网络名-密码-校验码 格式的文本，不可为空，必填。</param>
    /// <param name="cancellationToken">取消启动等待的令牌，类型为 CancellationToken，取值为可取消或不可取消令牌，非必填。</param>
    /// <returns>启动结果，类型为 Task&lt;bool&gt;；实例启动成功返回 true。</returns>
    /// <exception cref="InvalidOperationException">对接码无效、已有不同房间或服务器列表没有有效入口节点时抛出，消息可直接显示。</exception>
    public async Task<bool> JoinAsync(string code, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        var result = JoinCode.Parse(code);
        if (!result.IsSucceeded)
        {
            throw new InvalidOperationException(result.ErrorMessage ?? "对接码无效");
        }

        // 只允许保留一个房间：网络名或密码任一不同即视为第二个房间。
        if (CurrentRoom is not null && (CurrentRoom.NetworkName != result.NetworkName || CurrentRoom.Password != result.Password))
        {
            throw new InvalidOperationException($"已有房间 {CurrentRoom.DisplayText}，请先退出当前房间");
        }

        // 同一房间重新进入时复用记录，否则新建加入记录。
        var room = CurrentRoom ?? new QuickRoom
        {
            NetworkName = result.NetworkName!, // 对接码中的虚拟网络名称。
            Password = result.Password!, // 对接码中的认证密钥。
            IsOwner = false, // 加入他人创建的房间。
            JoinedAt = DateTime.Now // 加入时间。
        };
        return await StartRoomAsync(room, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 退出当前房间：停止并释放房间实例，删除房间记录。
    /// </summary>
    /// <param name="cancellationToken">取消停止等待的令牌，类型为 CancellationToken，取值为可取消或不可取消令牌，非必填。</param>
    /// <returns>异步退出任务，类型为 Task。</returns>
    public async Task LeaveAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopRuntimeAsync().ConfigureAwait(false);
            _roomRepository.Clear();
            CurrentRoom = null;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>
    /// 采集房间实例的节点快照；调用方应在后台线程执行以避免阻塞界面。
    /// </summary>
    /// <returns>网络运行快照，类型为 EasyTierNetworkSnapshot 可空值；没有房间、未运行或采集失败时返回 null。</returns>
    public EasyTierNetworkSnapshot? GetSnapshot()
    {
        EasyTierFfiRuntime? runtime;
        lock (_syncRoot)
        {
            if (CurrentRoom is null)
            {
                return null;
            }

            runtime = _runtime;
        }

        return runtime?.CollectNetworkSnapshot();
    }

    /// <summary>
    /// 保存房间并以当前服务器列表为入口节点启动实例。
    /// </summary>
    /// <param name="room">待启动的房间，类型为 QuickRoom，不可为空，必填。</param>
    /// <param name="cancellationToken">取消启动等待的令牌，类型为 CancellationToken，非必填。</param>
    /// <returns>启动结果，类型为 Task&lt;bool&gt;；实例启动成功返回 true。</returns>
    private async Task<bool> StartRoomAsync(QuickRoom room, CancellationToken cancellationToken)
    {
        // 先校验入口节点，避免持有操作门时才发现无法启动。
        var peerUris = CollectPeerUris();
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // 旧运行时无论状态都不复用，先停止并释放，确保使用最新配置重新创建。
            await StopRuntimeAsync().ConfigureAwait(false);

            _roomRepository.Save(room);
            CurrentRoom = room;

            var instanceName = room.InstanceName;
            var configuration = room.BuildTomlConfiguration(Environment.MachineName, peerUris);
            var runtime = new EasyTierFfiRuntime(() => configuration, () => instanceName);
            runtime.StatusChanged += (_, eventArgs) => StatusChanged?.Invoke(instanceName, eventArgs);
            runtime.OutputReceived += (_, eventArgs) => OutputReceived?.Invoke(instanceName, eventArgs);
            lock (_syncRoot)
            {
                _runtime = runtime;
            }

            return await runtime.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>
    /// 停止并释放当前房间运行时；运行时若仍持有活动实例，释放时会先删除该实例。
    /// </summary>
    /// <returns>异步停止任务，类型为 Task。</returns>
    private async Task StopRuntimeAsync()
    {
        EasyTierFfiRuntime? runtime;
        lock (_syncRoot)
        {
            runtime = _runtime;
            _runtime = null;
        }

        // 没有运行时时无需处理。
        if (runtime is null)
        {
            return;
        }

        // 运行中或状态切换中的实例先按名称停止，再释放运行时。
        if (runtime.Status is CoreProcessStatus.Running or CoreProcessStatus.Starting or CoreProcessStatus.Stopping)
        {
            await runtime.StopAsync().ConfigureAwait(false);
        }

        await runtime.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 从服务器列表收集格式有效的入口节点地址。
    /// </summary>
    /// <returns>去重后的节点地址列表，类型为 List&lt;string&gt;。</returns>
    /// <exception cref="InvalidOperationException">服务器列表为空或没有有效地址时抛出，消息可直接显示。</exception>
    private List<string> CollectPeerUris()
    {
        var peerUris = _serverRepository.GetAll()
            .Select(server => server.Address.Trim())
            .Where(address => PeerAddressValidator.Validate(address) is null)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // 没有任何有效入口节点时无法碰面，拒绝启动。
        if (peerUris.Count == 0)
        {
            throw new InvalidOperationException("服务器列表为空或地址无效，请先添加入口节点");
        }

        return peerUris;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        bool shouldDispose; // 标记本次调用是否需要执行释放流程。
        lock (_syncRoot)
        {
            shouldDispose = !_isDisposed;
            _isDisposed = true;
        }

        // 已经释放时直接返回，避免重复释放信号量。
        if (!shouldDispose)
        {
            return;
        }

        await _operationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopRuntimeAsync().ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
            _operationGate.Dispose();
        }
    }

    /// <summary>
    /// 检查房间服务是否已经释放。
    /// </summary>
    private void ThrowIfDisposed()
    {
        lock (_syncRoot)
        {
            // 释放后禁止再次操作房间，避免与退出流程交错。
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(RoomService));
            }
        }
    }
}
