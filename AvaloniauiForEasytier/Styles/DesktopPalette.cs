using Avalonia.Media;
using System.Collections.Generic;

namespace AvaloniauiForEasytier.Styles;

/// <summary>
/// 提供代码后置构造控件时使用的统一画刷；每个语义色持有浅色与深色两套色值，
/// 与 DesktopTheme.axaml 中的设计令牌保持一致。画刷实例固定不变，主题切换时只改颜色，
/// 已经引用这些画刷的控件会随之重绘。
/// </summary>
public static class DesktopPalette
{
    /// <summary>全部语义色的画刷登记表，供主题切换时批量改色；必须先于各画刷字段声明以便初始化时可用。</summary>
    private static readonly List<PaletteEntry> Entries = new();

    /// <summary>正文主色，用于标题和强调文字。</summary>
    public static readonly IBrush Text = Register("#1B1F24", "#E4E8EE");

    /// <summary>弱化正文色，用于说明文字。</summary>
    public static readonly IBrush TextSecondary = Register("#4B5563", "#B3BCC9");

    /// <summary>次要文字色，用于辅助信息和已弱化的单元格。</summary>
    public static readonly IBrush Muted = Register("#7A8491", "#8C96A4");

    /// <summary>占位文字色，用于未填写和未上报的取值。</summary>
    public static readonly IBrush Placeholder = Register("#A6AEB9", "#5C6878");

    /// <summary>强调色，用于运行状态图标和选中指示。</summary>
    public static readonly IBrush Accent = Register("#2F8FE8", "#4AA3F0");

    /// <summary>强调文字色，用于系统类输出文字。</summary>
    public static readonly IBrush AccentText = Register("#1769B8", "#7CC0F7");

    /// <summary>中性柔和底色，用于未运行状态的图标块和空状态图标。</summary>
    public static readonly IBrush NeutralSoft = Register("#F1F3F6", "#2A3039");

    /// <summary>运行中状态色。</summary>
    public static readonly IBrush Success = Register("#22B573", "#3BC98A");

    /// <summary>启动中、停止中等过渡状态色。</summary>
    public static readonly IBrush Warning = Register("#E0A030", "#E8B04A");

    /// <summary>异常状态色和错误输出色。</summary>
    public static readonly IBrush Danger = Register("#E5484D", "#F0616A");

    /// <summary>已停止等中性状态色。</summary>
    public static readonly IBrush Neutral = Register("#A6AEB9", "#5C6878");

    /// <summary>日志控制台的普通输出文字色，两种主题共用。</summary>
    public static readonly IBrush ConsoleText = Register("#C9D1DA", "#C9D1DA");

    /// <summary>日志控制台的系统输出文字色，两种主题共用。</summary>
    public static readonly IBrush ConsoleSystem = Register("#6CB8F6", "#6CB8F6");

    /// <summary>日志控制台的错误输出文字色，两种主题共用。</summary>
    public static readonly IBrush ConsoleError = Register("#F26D6D", "#F26D6D");

    /// <summary>
    /// 按主题变体刷新全部画刷的颜色。
    /// </summary>
    /// <param name="isDark">是否为深色主题，类型为 bool，必填。</param>
    public static void ApplyVariant(bool isDark)
    {
        foreach (var entry in Entries)
        {
            // 只改颜色不改实例，已绑定这些画刷的控件会自动重绘。
            entry.Brush.Color = Color.Parse(isDark ? entry.DarkHex : entry.LightHex);
        }
    }

    /// <summary>
    /// 创建语义色画刷并登记其浅色、深色色值。
    /// </summary>
    /// <param name="lightHex">浅色主题色值，类型为字符串，取值为 #RRGGBB 格式的文本，必填。</param>
    /// <param name="darkHex">深色主题色值，类型为字符串，取值为 #RRGGBB 格式的文本，必填。</param>
    /// <returns>纯色画刷，类型为 SolidColorBrush。</returns>
    private static SolidColorBrush Register(string lightHex, string darkHex)
    {
        var brush = new SolidColorBrush(Color.Parse(lightHex));
        Entries.Add(new PaletteEntry(brush, lightHex, darkHex));
        return brush;
    }

    /// <summary>一条画刷登记：画刷实例及其浅色、深色色值。</summary>
    private sealed class PaletteEntry
    {
        /// <summary>画刷实例，类型为 SolidColorBrush。</summary>
        public SolidColorBrush Brush { get; }

        /// <summary>浅色主题色值，类型为字符串。</summary>
        public string LightHex { get; }

        /// <summary>深色主题色值，类型为字符串。</summary>
        public string DarkHex { get; }

        /// <summary>
        /// 初始化画刷登记。
        /// </summary>
        /// <param name="brush">画刷实例，类型为 SolidColorBrush，不可为空，必填。</param>
        /// <param name="lightHex">浅色主题色值，类型为字符串，取值为 #RRGGBB 格式的文本，必填。</param>
        /// <param name="darkHex">深色主题色值，类型为字符串，取值为 #RRGGBB 格式的文本，必填。</param>
        public PaletteEntry(SolidColorBrush brush, string lightHex, string darkHex)
        {
            Brush = brush;
            LightHex = lightHex;
            DarkHex = darkHex;
        }
    }
}
