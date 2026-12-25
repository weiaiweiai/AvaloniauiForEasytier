using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 读取应用的历史日志：按日期命名的文本日志文件和 SQLite 中的关键日志表。
/// </summary>
public static partial class LogHistoryService
{
    /// <summary>单个历史来源最多读取的记录条数；超过时只保留最新的记录。</summary>
    public const int MaxEntriesPerSource = 5000;

    /// <summary>
    /// 列出全部文本日志文件，按文件名倒序排列，使最新的日期排在前面。
    /// </summary>
    /// <returns>文本日志文件完整路径列表，类型为 IReadOnlyList&lt;string&gt;；目录不存在时返回空列表。</returns>
    public static IReadOnlyList<string> ListTextLogFiles()
    {
        var logDirectory = ApplicationLogging.LogDirectory;
        if (!Directory.Exists(logDirectory))
        {
            return Array.Empty<string>();
        }

        // 文件名含日期，按文件名倒序即按日期倒序。
        return Directory.EnumerateFiles(logDirectory, "application-*.log")
            .OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 读取一个文本日志文件，最多保留最新的 maxEntries 条记录。
    /// </summary>
    /// <param name="path">文本日志文件完整路径，类型为字符串，取值为已存在的文件路径，必填。</param>
    /// <param name="maxEntries">最多保留的记录条数，类型为 int，取值为正数，必填。</param>
    /// <returns>按时间升序排列的历史记录，类型为 IReadOnlyList&lt;LogHistoryEntry&gt;。</returns>
    /// <exception cref="IOException">文件读取失败时抛出。</exception>
    public static IReadOnlyList<LogHistoryEntry> ReadTextLog(string path, int maxEntries)
    {
        ArgumentNullException.ThrowIfNull(path);
        var queue = new Queue<LogHistoryEntry>();
        LogHistoryEntry? lastEntry = null; // 最近一条解析出的记录，用于归并续行。

        // 逐行流式读取，只保留尾部指定数量的记录，避免大文件占用过多内存。
        foreach (var line in File.ReadLines(path, Encoding.UTF8))
        {
            var match = LinePattern().Match(line);

            // 不符合行首格式的行属于上一条记录的续行，例如异常堆栈。
            if (!match.Success)
            {
                lastEntry?.AppendContinuation(line);
                continue;
            }

            // 行首时间固定为 yyyy-MM-dd HH:mm:ss.ffff 的本地时间。
            if (!DateTimeOffset.TryParseExact(match.Groups["time"].Value, "yyyy-MM-dd HH:mm:ss.ffff",
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var time))
            {
                continue;
            }

            var level = match.Groups["level"].Value;
            lastEntry = new LogHistoryEntry(
                time,
                level,
                match.Groups["source"].Value,
                match.Groups["message"].Value,
                MapKind(level));
            queue.Enqueue(lastEntry);
            if (queue.Count > maxEntries)
            {
                queue.Dequeue();
            }
        }

        return queue.ToList();
    }

    /// <summary>
    /// 读取关键日志表中最近的记录。
    /// </summary>
    /// <param name="maxEntries">最多读取的记录条数，类型为 int，取值为正数，必填。</param>
    /// <returns>按时间升序排列的历史记录，类型为 IReadOnlyList&lt;LogHistoryEntry&gt;。</returns>
    /// <exception cref="InvalidOperationException">应用数据库尚未初始化或不可用时抛出。</exception>
    public static IReadOnlyList<LogHistoryEntry> ReadCriticalLogs(int maxEntries)
    {
        var database = ApplicationLogging.GetRequiredDatabase();

        // 按主键倒序取最近的记录，再反转为时间升序以便从头到尾阅读。
        var records = database.Select<CriticalLogRecord>()
            .OrderByDescending(record => record.Id)
            .Take(maxEntries)
            .ToList();
        records.Reverse();
        return records.Select(record => new LogHistoryEntry(
                ToLocalOffset(record.OccurredAt),
                record.Level,
                record.Logger,
                string.IsNullOrEmpty(record.Exception) ? record.Message : $"{record.Message} {record.Exception}",
                MapKind(record.Level)))
            .ToList();
    }

    /// <summary>
    /// 把日志级别映射为界面使用的输出类型：Error 和 Fatal 为错误，Warn 为系统，其余为信息。
    /// </summary>
    /// <param name="level">日志级别文本，类型为字符串，取值为大写级别名，必填。</param>
    /// <returns>输出类型，类型为 CoreOutputKind。</returns>
    private static CoreOutputKind MapKind(string level)
    {
        // 数据库中的级别为 Error 或 Fatal 时按错误显示，仅检查前缀以兼容带后缀的级别名。
        if (level.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase)
            || level.StartsWith("FATAL", StringComparison.OrdinalIgnoreCase))
        {
            return CoreOutputKind.StandardError;
        }

        // 警告级别使用系统输出的配色，与实时视图中的状态提示一致。
        if (level.StartsWith("WARN", StringComparison.OrdinalIgnoreCase))
        {
            return CoreOutputKind.System;
        }

        return CoreOutputKind.StandardOutput;
    }

    /// <summary>
    /// 把数据库读取的本地时间转换为带本地偏移的时间。
    /// </summary>
    /// <param name="value">数据库时间，类型为 DateTime，Kind 为本地或未指定，必填。</param>
    /// <returns>带本地偏移的时间，类型为 DateTimeOffset。</returns>
    private static DateTimeOffset ToLocalOffset(DateTime value)
    {
        // 数据库写入的是本地时间；若读到 UTC 时间则转换为本地时间。
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : DateTime.SpecifyKind(value, DateTimeKind.Local);
        return new DateTimeOffset(local);
    }

       /// <summary>
    /// 匹配文本日志行首格式：时间|级别|记录器|消息。
    /// </summary>
    /// <returns>行首正则，类型为 Regex。</returns>
    [GeneratedRegex(@"^(?<time>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{4})\|(?<level>[A-Z]+)\|(?<source>[^|]*)\|(?<message>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex LinePattern();
}
