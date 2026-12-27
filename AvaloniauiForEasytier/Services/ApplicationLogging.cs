using System;
using System.IO;
using System.Globalization;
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

    /// <summary>文本日志文件和关键日志记录的保留天数；超过该天数的日志在应用启动时清理。</summary>
    private const int LogRetentionDays = 30;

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
    /// 获取应用文本日志目录。
    /// </summary>
    public static string LogDirectory => Path.Combine(GetApplicationDataDirectory(), "logs");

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
            var logDirectory = LogDirectory;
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
                EnsureQuickRoomStructure(_freeSql);
                _freeSql.CodeFirst.SyncStructure<QuickRoom>();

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

            // 日志配置生效后再执行清理，使清理结果和失败原因能进入文本日志。
            CleanupExpiredLogs(logger, logDirectory, _freeSql);
        }
    }

    /// <summary>
    /// 清理超过保留天数的文本日志文件和关键日志记录，避免日志无限增长。
    /// </summary>
    /// <param name="logger">用于记录清理结果的记录器，类型为 Logger，不可为空，必填。</param>
    /// <param name="logDirectory">文本日志目录，类型为字符串，取值为已存在的目录绝对路径，必填。</param>
    /// <param name="database">应用数据库连接，类型为 IFreeSql；数据库不可用时为 null，非必填。</param>
    private static void CleanupExpiredLogs(Logger logger, string logDirectory, IFreeSql? database)
    {
        // 保留界限按本地日期计算，与文本日志文件名和关键日志记录使用的本地时间保持一致。
        var cutoffDate = DateTime.Today.AddDays(-LogRetentionDays);
        var removedFileCount = 0; // 本次删除的过期文本日志文件数。

        // 只处理符合 application-yyyy-MM-dd.log 命名的文件，文件名中的日期早于保留界限时删除。
        foreach (var path in Directory.EnumerateFiles(logDirectory, "application-*.log"))
        {
            var fileName = Path.GetFileNameWithoutExtension(path);
            const string prefix = "application-";
            // 文件名去掉固定前缀后按日期解析；解析失败说明不是本模块生成的文件，保持不动。
            if (fileName.Length <= prefix.Length
                || !DateTime.TryParseExact(fileName.Substring(prefix.Length), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var logDate))
            {
                continue;
            }

            // 日期不早于保留界限的文件仍在保留期内，跳过。
            if (logDate >= cutoffDate)
            {
                continue;
            }

            try
            {
                File.Delete(path);
                removedFileCount++;
            }
            catch (Exception exception)
            {
                // 单个文件删除失败不影响其他文件和关键日志的清理。
                logger.Warn(exception, "删除过期文本日志失败：{0}", path);
            }
        }

        var removedRecordCount = 0; // 本次删除的过期关键日志记录数。
        if (database is not null)
        {
            try
            {
                var cutoffTime = cutoffDate;
                removedRecordCount = database.Delete<CriticalLogRecord>()
                    .Where(record => record.OccurredAt < cutoffTime)
                    .ExecuteAffrows();
            }
            catch (Exception exception)
            {
                // 关键日志清理失败只记录警告，不影响已经初始化的日志和数据库目标。
                logger.Warn(exception, "清理过期关键日志记录失败");
            }
        }

        // 只有实际发生清理时才记录，避免每次启动都产生噪音日志。
        if (removedFileCount > 0 || removedRecordCount > 0)
        {
            logger.Info(
                "已清理 {0} 天前的日志：文本日志文件 {1} 个，关键日志记录 {2} 条",
                LogRetentionDays,
                removedFileCount,
                removedRecordCount);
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
    /// 处理旧版 QuickRoom 表：早期版本以 RoomCode 列保存 8 位房间号，与当前 NetworkName、Password 结构不兼容；
    /// 该表只保存当前房间且当时只有测试数据，直接删除后由 CodeFirst 重建。
    /// </summary>
    /// <param name="database">应用数据库连接，类型为 IFreeSql，不可为空，必填。</param>
    private static void EnsureQuickRoomStructure(IFreeSql database)
    {
        // 表不存在时 pragma_table_info 不返回行，计数为零，交由 CodeFirst 创建完整结构。
        var legacyColumnExists = Convert.ToInt32(database.Ado.ExecuteScalar(
            "SELECT COUNT(*) FROM pragma_table_info('QuickRoom') WHERE name = 'RoomCode'")) > 0;
        if (legacyColumnExists)
        {
            database.Ado.ExecuteNonQuery("DROP TABLE QuickRoom");
        }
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
