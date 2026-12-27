using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniauiForEasytier.Services;
using AvaloniauiForEasytier.Styles;
using System;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 最近活动列表的公共绘制：把一条运行输出压缩为单行并追加到面板，超出上限时移除最早一条；
/// 复杂模式首页与简单模式悬浮窗共用。
/// </summary>
public static class RecentActivityList
{
    /// <summary>最近活动区域最多保留的输出条数。</summary>
    public const int MaxCount = 6;

    /// <summary>
    /// 追加一条最近活动输出。
    /// </summary>
    /// <param name="panel">最近活动列表面板，类型为 Panel，不可为空，必填。</param>
    /// <param name="emptyText">没有输出时显示的空提示，类型为 TextBlock，不可为空，必填；第一条输出到达后被移除。</param>
    /// <param name="instanceName">产生输出的实例名称，类型为字符串，取值为非空名称，必填。</param>
    /// <param name="eventArgs">输出参数，类型为 CoreOutputEventArgs，不可为空，必填。</param>
    public static void Append(Panel panel, TextBlock emptyText, string instanceName, CoreOutputEventArgs eventArgs)
    {
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(emptyText);
        ArgumentNullException.ThrowIfNull(eventArgs);

        // 多行输出压缩为单行，保持最近活动区域整齐。
        var message = (eventArgs.Message ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        if (message.Length == 0) return;

        // 第一条真实输出到达后移除空提示。
        if (panel.Children.Contains(emptyText))
        {
            panel.Children.Remove(emptyText);
        }

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(64, GridUnitType.Pixel)));
        row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));

        // 时间列使用等宽字体，使多行输出的时间戳纵向对齐。
        var timeText = new TextBlock
        {
            Classes = { "mono" },
            Text = eventArgs.Timestamp.LocalDateTime.ToString("HH:mm:ss"),
            FontSize = 12,
            Foreground = DesktopPalette.Placeholder,
            VerticalAlignment = VerticalAlignment.Center
        };

        // 错误输出用危险色，系统输出用强调文字色，普通输出使用常规文字色。
        var messageText = new TextBlock
        {
            Text = $"{instanceName}：{message}",
            FontSize = 13,
            Foreground = eventArgs.Kind switch
            {
                CoreOutputKind.StandardError => DesktopPalette.Danger,
                CoreOutputKind.System => DesktopPalette.AccentText,
                _ => DesktopPalette.TextSecondary
            },
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(messageText, 1);
        row.Children.Add(timeText);
        row.Children.Add(messageText);
        panel.Children.Add(row);

        // 超出保留上限时移除最早一条。
        while (panel.Children.Count > MaxCount)
        {
            panel.Children.RemoveAt(0);
        }
    }
}
