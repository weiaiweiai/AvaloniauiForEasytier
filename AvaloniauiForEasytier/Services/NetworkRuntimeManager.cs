using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NLog;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 管理同一桌面进程中的多个 EasyTier FFI 网络实例。
/// </summary>
public sealed class NetworkRuntimeManager : IAsyncDisposable
{
    private static readonly Logger Logger = ApplicationLogging.GetLogger(nameof(NetworkRuntimeManager));
    private readonly object _syncRoot = new();
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly Dictionary<string, EasyTierFfiRuntime> _runtimes = new(StringComparer.Ordinal);
    private bool _isDisposed; // 标记多实例管理器是否已经释放。
    private bool _isDisposing; // 标记多实例管理器是否正在执行释放流程。

    /// <summary>
    /// 初始化多实例运行时管理器，并在 Windows 上预加载 EasyTier 创建虚拟网卡依赖的驱动库。
    /// </summary>
    public NetworkRuntimeManager()
    {
        PreloadWindowsTunnelDriverLibrary();
    }

    /// <summary>某个网络实例的运行状态发生变化时触发。</summary>
    public event Action<string, CoreStatusChangedEventArgs>? StatusChanged;

    /// <summary>某个网络实例产生运行输出时触发。</summary>
    public event Action<string, CoreOutputEventArgs>? OutputReceived;

    /// <summary>获取 EasyTier FFI 原生库路径。</summary>
    public string NativeLibraryPath => Path.Combine(
        AppContext.BaseDirectory,
        OperatingSystem.IsWindows() ? "easytier_ffi.dll" : "libeasytier_ffi.so");

    /// <summary>获取当前正在运行的网络数量。</summary>
    public int RunningCount
    {
        get
        {
            lock (_syncRoot)
            {
                return _runtimes.Values.Count(runtime => runtime.IsRunning);
            }
        }
    }

    /// <summary>获取当前是否至少有一个网络正在运行。</summary>
    public bool IsAnyRunning => RunningCount > 0;

    /// <summary>
    /// 启动指定网络配置；其他已运行网络不会受到影响。
    /// </summary>
    /// <param name="profile">需要启动的网络配置，类型为 NetworkProfile，不可为空，必填。</param>
    /// <param name="cancellationToken">取消启动等待的令牌，类型为 CancellationToken，取值为可取消或不可取消令牌，非必填。</param>
    /// <returns>启动结果，类型为 Task&lt;bool&gt;；成功返回 true，失败返回 false。</returns>
    public async Task<bool> StartAsync(NetworkProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ThrowIfDisposed();
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EasyTierFfiRuntime? previousRuntime;
            lock (_syncRoot)
            {
                _runtimes.TryGetValue(profile.InstanceName, out previousRuntime);
            }

            // 已运行的同名实例保持现状，防止重复调用 FFI。
            if (previousRuntime?.IsRunning == true)
            {
                return true;
            }

            // 失败或已停止的旧运行时不再复用，确保重新启动使用最新配置；
            // 旧运行时若仍持有活动实例（例如上次停止失败），释放时会先删除该实例，避免同名实例冲突。
            if (previousRuntime is not null)
            {
                await previousRuntime.DisposeAsync().ConfigureAwait(false);
                lock (_syncRoot)
                {
                    _runtimes.Remove(profile.InstanceName);
                }
            }

            var instanceName = profile.InstanceName;
            var configuration = profile.BuildTomlConfiguration();
            var runtime = new EasyTierFfiRuntime(() => configuration, () => instanceName);
            runtime.StatusChanged += (_, eventArgs) => StatusChanged?.Invoke(instanceName, eventArgs);
            runtime.OutputReceived += (_, eventArgs) => OutputReceived?.Invoke(instanceName, eventArgs);

            lock (_syncRoot)
            {
                _runtimes[instanceName] = runtime;
            }

            return await runtime.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>
    /// 停止指定名称的网络实例；其他网络继续运行。
    /// </summary>
    /// <param name="instanceName">实例名称，类型为字符串，取值为非空已保存名称，必填。</param>
    /// <param name="cancellationToken">取消停止等待的令牌，类型为 CancellationToken，取值为可取消或不可取消令牌，非必填。</param>
    /// <returns>异步停止任务，类型为 Task；实例不存在时正常完成。</returns>
    public async Task StopAsync(string instanceName, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EasyTierFfiRuntime? runtime;
            lock (_syncRoot)
            {
                _runtimes.TryGetValue(instanceName, out runtime);
            }

            // 未由当前应用启动的实例不执行停止，避免误伤其他实例。
            if (runtime is null)
            {
                return;
            }

            await runtime.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>
    /// 依次启动给定的全部网络配置。
    /// </summary>
    /// <param name="profiles">网络配置集合，类型为 IEnumerable&lt;NetworkProfile&gt;，不可为空，必填。</param>
    /// <param name="cancellationToken">取消启动等待的令牌，类型为 CancellationToken，取值为可取消或不可取消令牌，非必填。</param>
    /// <returns>异步启动任务，类型为 Task。</returns>
    public async Task StartAllAsync(IEnumerable<NetworkProfile> profiles, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        foreach (var profile in profiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await StartAsync(profile, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 停止当前应用管理的全部网络实例。
    /// </summary>
    /// <param name="cancellationToken">取消停止等待的令牌，类型为 CancellationToken，取值为可取消或不可取消令牌，非必填。</param>
    /// <returns>异步停止任务，类型为 Task。</returns>
    public async Task StopAllAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopAllCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>
    /// 在已经持有操作门的前提下停止当前应用管理的全部网络实例。
    /// </summary>
    /// <returns>异步停止任务，类型为 Task。</returns>
    private async Task StopAllCoreAsync()
    {
        EasyTierFfiRuntime[] runtimes;
        lock (_syncRoot)
        {
            runtimes = _runtimes.Values.ToArray();
        }

        // 逐个停止，单个实例停止失败不阻断其他实例的停止。
        foreach (var runtime in runtimes)
        {
            await runtime.StopAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 获取指定实例的当前状态。
    /// </summary>
    /// <param name="instanceName">实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <returns>运行状态，类型为 CoreProcessStatus；未创建运行时时返回 Stopped。</returns>
    public CoreProcessStatus GetStatus(string instanceName)
    {
        lock (_syncRoot)
        {
            return _runtimes.TryGetValue(instanceName, out var runtime)
                ? runtime.Status
                : CoreProcessStatus.Stopped;
        }
    }

    /// <summary>
    /// 获取指定实例最近一次状态说明。
    /// </summary>
    /// <param name="instanceName">实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <returns>状态说明，类型为字符串；没有说明时返回 null。</returns>
    public string? GetLastMessage(string instanceName)
    {
        lock (_syncRoot)
        {
            return _runtimes.TryGetValue(instanceName, out var runtime)
                ? runtime.LastMessage
                : null;
        }
    }

    /// <summary>
    /// 采集指定实例的节点和路由运行快照；调用方应在后台线程执行以避免阻塞界面。
    /// </summary>
    /// <param name="instanceName">实例名称，类型为字符串，取值为非空已启动名称，必填。</param>
    /// <returns>网络运行快照，类型为 EasyTierNetworkSnapshot；实例不存在、未运行或采集失败时返回 null。</returns>
    public EasyTierNetworkSnapshot? GetNetworkSnapshot(string instanceName)
    {
        EasyTierFfiRuntime? runtime;
        lock (_syncRoot)
        {
            _runtimes.TryGetValue(instanceName, out runtime);
        }

        return runtime?.CollectNetworkSnapshot();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        bool shouldDispose; // 标记本次调用是否需要执行释放流程。
        lock (_syncRoot)
        {
            // 正在释放或已经释放时直接返回，避免并发释放重复停止实例和重复释放信号量。
            shouldDispose = !_isDisposed && !_isDisposing;
            if (shouldDispose)
            {
                _isDisposing = true;
            }
        }

        if (!shouldDispose)
        {
            return;
        }

        try
        {
            // 持有操作门完成停止和释放，避免与进行中的启停操作交错。
            await _operationGate.WaitAsync().ConfigureAwait(false);
            try
            {
                await StopAllCoreAsync().ConfigureAwait(false);

                EasyTierFfiRuntime[] runtimes;
                lock (_syncRoot)
                {
                    runtimes = _runtimes.Values.ToArray();
                    _runtimes.Clear();
                }

                // 释放每个运行时；运行时若仍持有活动实例会在释放时自行删除该实例。
                foreach (var runtime in runtimes)
                {
                    await runtime.DisposeAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                _operationGate.Release();
            }
        }
        finally
        {
            lock (_syncRoot)
            {
                _isDisposed = true;
                _isDisposing = false;
            }

            _operationGate.Dispose();
        }
    }

    /// <summary>
    /// 在 Windows 上按完整路径预加载程序目录中的 wintun.dll。
    /// EasyTier 核心创建虚拟网卡时按库名查找 wintun.dll，查找范围是进程所在目录、系统目录、工作目录和 PATH；
    /// 由 dotnet 宿主加载 dll 启动（例如 VS Code 调试、dotnet run）时进程目录不是程序目录，按名查找会失败，
    /// 随后校验的是宿主程序自身的签名，导致虚拟网卡无法创建、DHCP 选出的地址无法应用。提前加载一次后，后续按名查找会命中同一模块。
    /// </summary>
    private static void PreloadWindowsTunnelDriverLibrary()
    {
        // 只有 Windows 需要旁置的 wintun 驱动库，其他平台直接跳过。
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var libraryPath = Path.Combine(AppContext.BaseDirectory, "wintun.dll");

        // 驱动库文件缺失时记录错误但不阻断启动，核心创建虚拟网卡时会按原有方式失败。
        if (!File.Exists(libraryPath))
        {
            Logger.Error("程序目录中缺少 wintun.dll，EasyTier 将无法创建虚拟网卡：{0}", libraryPath);
            return;
        }

        try
        {
            // 同名模块只在首次加载时映射，重复加载返回同一句柄，不会产生副作用。
            NativeLibrary.Load(libraryPath);
            Logger.Info("已预加载 wintun 驱动库：{0}", libraryPath);
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "预加载 wintun.dll 失败，EasyTier 可能无法创建虚拟网卡：{0}", libraryPath);
        }
    }

    /// <summary>
    /// 检查多实例管理器是否已经释放。
    /// </summary>
    private void ThrowIfDisposed()
    {
        lock (_syncRoot)
        {
            // 正在释放或已经释放后禁止再次启停网络，避免与停止全部实例的流程交错。
            if (_isDisposed || _isDisposing)
            {
                throw new ObjectDisposedException(nameof(NetworkRuntimeManager));
            }
        }
    }
}
