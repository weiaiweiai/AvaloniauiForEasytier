using System;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 表示一条从历史来源（文本日志文件或关键日志表）读取的日志记录。
/// </summary>
public sealed class LogHistoryEntry
{
    /// <summary>
    /// 初始化历史日志记录。
    /// </summary>
    /// <param name="time">日志发生时间，类型为 DateTimeOffset，取值为本地时间，必填。</param>
    /// <param name="level">日志级别文本，类型为字符串，取值为 INFO、WARN、ERROR 等大写级别名，必填。</param>
    /// <param name="source">日志来源记录器名称，类型为字符串，取值为非空文本，必填。</param>
    /// <param name="message">日志正文，类型为字符串，取值为任意文本，必填。</param>
    /// <param name="kind">用于界面着色和级别筛选的输出类型，类型为 CoreOutputKind，取值为枚举定义的类型，必填。</param>
    public LogHistoryEntry(DateTimeOffset time, string level, string source, string message, CoreOutputKind kind)
    {
        Time = time;
        Level = level;
        Source = source;
        Message = message;
        Kind = kind;
    }

    /// <summary>日志发生时间。</summary>
    public DateTimeOffset Time { get; }

    /// <summary>日志级别文本，例如 INFO、WARN、ERROR。</summary>
    public string Level { get; }

    /// <summary>日志来源记录器名称；关键日志表记录使用 Logger 字段，文本日志使用记录器名。</summary>
    public string Source { get; }

    /// <summary>日志正文；多行异常详情会追加到正文。</summary>
    public string Message { get; internal set; }

    /// <summary>用于界面着色和级别筛选的输出类型。</summary>
    public CoreOutputKind Kind { get; }

    /// <summary>
    /// 追加一行续行文本，例如异常堆栈等多行内容。
    /// </summary>
    /// <param name="line">续行文本，类型为字符串，取值为任意文本，必填。</param>
    internal void AppendContinuation(string line)
    {
        Message += Environment.NewLine + line;
    }
}
