using Avalonia.Media;

namespace AvaloniauiForEasytier.Styles;

/// <summary>
/// 提供代码后置构造控件时使用的统一画刷；取值与 DesktopTheme.axaml 中的设计令牌保持一致。
/// </summary>
public static class DesktopPalette
{
    /// <summary>正文主色，用于标题和强调文字。</summary>
    public static readonly IBrush Text = Create("#1B1F24");

    /// <summary>弱化正文色，用于说明文字。</summary>
    public static readonly IBrush TextSecondary = Create("#4B5563");

    /// <summary>次要文字色，用于辅助信息和已弱化的单元格。</summary>
    public static readonly IBrush Muted = Create("#7A8491");

    /// <summary>占位文字色，用于未填写和未上报的取值。</summary>
    public static readonly IBrush Placeholder = Create("#A6AEB9");

    /// <summary>强调色，用于运行状态图标和选中指示。</summary>
    public static readonly IBrush Accent = Create("#2F8FE8");

    /// <summary>强调文字色，用于系统类输出文字。</summary>
    public static readonly IBrush AccentText = Create("#1769B8");

    /// <summary>中性柔和底色，用于未运行状态的图标块和空状态图标。</summary>
    public static readonly IBrush NeutralSoft = Create("#F1F3F6");

    /// <summary>运行中状态色。</summary>
    public static readonly IBrush Success = Create("#22B573");

    /// <summary>启动中、停止中等过渡状态色。</summary>
    public static readonly IBrush Warning = Create("#E0A030");

    /// <summary>异常状态色和错误输出色。</summary>
    public static readonly IBrush Danger = Create("#E5484D");

    /// <summary>已停止等中性状态色。</summary>
    public static readonly IBrush Neutral = Create("#A6AEB9");

    /// <summary>日志控制台的普通输出文字色。</summary>
    public static readonly IBrush ConsoleText = Create("#C9D1DA");

    /// <summary>日志控制台的系统输出文字色。</summary>
    public static readonly IBrush ConsoleSystem = Create("#6CB8F6");

    /// <summary>日志控制台的错误输出文字色。</summary>
    public static readonly IBrush ConsoleError = Create("#F26D6D");

    /// <summary>
    /// 按十六进制颜色值创建纯色画刷。
    /// </summary>
    /// <param name="hex">颜色值，类型为字符串，取值为 #RRGGBB 或 #AARRGGBB 格式的文本，必填。</param>
    /// <returns>纯色画刷，类型为 IBrush。</returns>
    private static IBrush Create(string hex) => new SolidColorBrush(Color.Parse(hex));
}
