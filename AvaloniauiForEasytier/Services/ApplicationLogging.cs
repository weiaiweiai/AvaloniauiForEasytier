using System;
using System.IO;
using System.Text;
using FreeSql;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 管理应用级 NLog 和关键日志 SQLite 存储。
/// </summary>
public static class ApplicationLogging
{
    private static readonly object SyncRoot = new();
    private static IFreeSql? _freeSql;
    private static bool _initialized; // 标记日志模块是否已经完成初始化。
    private static bool _criticalDatabaseAvailable; // 标记关键日志数据库当前是否可用。
    private static string? _applicationDatabasePath;

    /// <summary>
    /// 获取关键日志 SQLite 当前是否可用。
    /// </summary>
    public static bool IsCriticalDatabaseAvailable
    {
        get
        {
            lock (SyncRoot)
            {
                return _criticalDatabaseAvailable;
            }
        }
    }

    /// <summary>
    /// 获取应用 SQLite 数据库文件路径。
    /// </summary>
    public static string? ApplicationDatabasePath
    {
        get
        {
            lock (SyncRoot)
            {
                return _applicationDatabasePath;
            }
        }
    }

    /// <summary>
    /// 获取已经初始化的应用通用数据库连接。
    /// </summary>
    /// <returns>FreeSql 数据库连接，类型为 IFreeSql。</returns>
    /// <exception cref="InvalidOperationException">日志和数据库模块尚未初始化或数据库不可用时抛出。</exception>
    public static IFreeSql GetRequiredDatabase()
    {
        lock (SyncRoot)
        {
            return _freeSql ?? throw new InvalidOperationException("应用数据库尚未初始化或当前不可用。");
        }
    }

    /// <summary>
    /// 初始化 NLog 文件、控制台和关键日志数据库目标。
    /// </summary>
    public static void Initialize()
    {
        lock (SyncRoot)
        {
            if (_initialized)
            {
                return;
            }

            var dataDirectory = GetApplicationDataDirectory();
            var logDirectory = Path.Combine(dataDirectory, "logs");
            Directory.CreateDirectory(logDirectory);

            var configuration = new LoggingConfiguration();
            var layout = "${longdate}|${level:uppercase=true}|${logger}|${message} ${exception:format=tostring}";
            var consoleTarget = new ConsoleTarget("console")
            {
                Layout = layout
            };
            var fileTarget = new FileTarget("file")
            {
                FileName = Path.Combine(logDirectory, "application-${shortdate}.log"),
                Layout = layout,
                Encoding = Encoding.UTF8,
                KeepFileOpen = false,
                ConcurrentWrites = true
            };

            configuration.AddTarget(consoleTarget);
            configuration.AddTarget(fileTarget);
            configuration.AddRule(LogLevel.Trace, LogLevel.Fatal, consoleTarget);
            configuration.AddRule(LogLevel.Trace, LogLevel.Fatal, fileTarget);

            Exception? databaseException = null;
            try
            {
                _applicationDatabasePath = Path.Combine(dataDirectory, "application.db");
                _freeSql = new FreeSqlBuilder()
                    .UseConnectionString(DataType.Sqlite, $"Data Source={_applicationDatabasePath}")
                    .UseAutoSyncStructure(false)
                    .Build();
                EnsureNetworkProfileDhcpColumn(_freeSql);
                _freeSql.CodeFirst.SyncStructure<CriticalLogRecord>();
                _freeSql.CodeFirst.SyncStructure<NetworkProfile>();
                _freeSql.CodeFirst.SyncStructure<ServerEndpoint>();
                _freeSql.CodeFirst.SyncStructure<ApplicationSettings>();

                var databaseTarget = new FreeSqlCriticalLogTarget(_freeSql)
                {
                    Name = "criticalDatabase"
                };
                var asyncDatabaseTarget = new AsyncTargetWrapper(databaseTarget)
                {
                    Name = "criticalDatabaseAsync"
                };
                configuration.AddTarget(databaseTarget);
                configuration.AddTarget(asyncDatabaseTarget);
                // 只有 Error 和 Fatal 级别进入 SQLite，普通运行日志只保留在文件和控制台。
                configuration.AddRule(LogLevel.Error, LogLevel.Fatal, asyncDatabaseTarget);
                _criticalDatabaseAvailable = true;
            }
            catch (Exception exception)
            {
                databaseException = exception;
                _criticalDatabaseAvailable = false;
                _freeSql?.Dispose();
                _freeSql = null;
            }

            LogManager.Configuration = configuration;
            _initialized = true;

            var logger = LogManager.GetCurrentClassLogger();
            logger.Info("日志模块已初始化，普通日志写入文件和控制台");
            if (databaseException is null)
            {
                logger.Info("关键日志将写入 SQLite：{0}", _applicationDatabasePath);
            }
            else
            {
                // SQLite 不可用时保留 NLog 文件和控制台能力，避免日志初始化阻断应用启动。
                logger.Warn(databaseException, "关键日志 SQLite 初始化失败，将仅写入文件和控制台");
            }
        }
    }

    /// <summary>
    /// 为已有网络配置数据库补充 DHCP 开关列，并按旧版地址语义迁移默认值。
    /// </summary>
    /// <param name="database">应用数据库连接，类型为 IFreeSql，不可为空，必填。</param>
    private static void EnsureNetworkProfileDhcpColumn(IFreeSql database)
    {
        // 新数据库尚未创建 NetworkProfiles 表时交由 FreeSql CodeFirst 创建完整结构。
        var tableExists = Convert.ToInt32(database.Ado.ExecuteScalar(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'NetworkProfiles'")) > 0;
        if (!tableExists)
        {
            return;
        }

        // 已存在字段时不重复执行迁移，避免覆盖用户后来手动调整的开关状态。
        var columnExists = Convert.ToInt32(database.Ado.ExecuteScalar(
            "SELECT COUNT(*) FROM pragma_table_info('NetworkProfiles') WHERE name = 'DhcpEnabled'")) > 0;
        if (columnExists)
        {
            return;
        }

        // 旧版本用 Ipv4 是否为空隐式表示 DHCP；新增列先默认开启，再把静态地址配置改为关闭。
        database.Ado.ExecuteNonQuery(
            "ALTER TABLE NetworkProfiles ADD COLUMN DhcpEnabled INTEGER NOT NULL DEFAULT 1");
        database.Ado.ExecuteNonQuery(
            "UPDATE NetworkProfiles SET DhcpEnabled = 0 WHERE Ipv4 IS NOT NULL AND trim(Ipv4) <> ''");
    }

    /// <summary>
    /// 获取指定名称的 NLog 记录器。
    /// </summary>
    /// <param name="loggerName">记录器名称，类型为字符串，取值为非空类型或模块名称，必填。</param>
    /// <returns>NLog 记录器，类型为 Logger。</returns>
    public static Logger GetLogger(string loggerName)
    {
        if (string.IsNullOrWhiteSpace(loggerName))
        {
            throw new ArgumentException("记录器名称不能为空。", nameof(loggerName));
        }

        return LogManager.GetLogger(loggerName);
    }

    /// <summary>
    /// 关闭 NLog 目标并释放 FreeSql 连接。
    /// </summary>
    public static void Shutdown()
    {
        IFreeSql? freeSql;
        lock (SyncRoot)
        {
            if (!_initialized)
            {
                return;
            }

            _initialized = false;
            _criticalDatabaseAvailable = false;
            freeSql = _freeSql;
            _freeSql = null;
        }

        // 先等待异步 SQLite 目标刷新，再释放数据库连接。
        LogManager.Shutdown();
        freeSql?.Dispose();
    }

    /// <summary>
    /// 获取软件根目录，用于存放日志文件和关键日志数据库。
    /// </summary>
    /// <returns>软件根目录，类型为字符串，返回可执行文件所在的绝对路径。</returns>
    private static string GetApplicationDataDirectory()
    {
        return AppContext.BaseDirectory;
    }
}
