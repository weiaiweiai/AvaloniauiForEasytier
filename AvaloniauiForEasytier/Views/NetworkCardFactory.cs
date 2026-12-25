using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniauiForEasytier.Services;
using AvaloniauiForEasytier.Styles;
using System;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 构建网络卡片及其状态徽标，供主页和网络页复用，保证两处列表的视觉与交互一致。
/// </summary>
internal static class NetworkCardFactory
{
    /// <summary>网络图形路径，卡片图标块和空状态共用。</summary>
    private const string NetworkIconData = "M12,2A5,5 0 0,0 7,7C7,8.64 7.79,10.09 9,11V13H7A5,5 0 0,0 2,18V22H22V18A5,5 0 0,0 17,13H15V11C16.21,10.09 17,8.64 17,7A5,5 0 0,0 12,2Z";

    /// <summary>行尾箭头路径，提示卡片可以进入详情。</summary>
    private const string ChevronIconData = "M8.59,16.58L13.17,12L8.59,7.41L10,6L16,12L10,18L8.59,16.58Z";

    /// <summary>
    /// 创建一张可点击的网络卡片。
    /// </summary>
    /// <param name="profile">网络配置，类型为 NetworkProfile，不可为空，必填。</param>
    /// <param name="status">该网络当前运行状态，类型为 CoreProcessStatus，取值为枚举定义的状态，必填。</param>
    /// <param name="openDetail">打开网络详情的回调，类型为 Action&lt;long&gt;；参数为目标网络主键，必填。</param>
    /// <param name="toggleNetwork">快捷启停的回调，类型为 Action&lt;long&gt;；参数为目标网络主键，可空，为空时不显示快捷按钮，非必填。</param>
    /// <returns>网络卡片控件，类型为 Border。</returns>
    public static Border CreateCard(NetworkProfile profile, CoreProcessStatus status, Action<long> openDetail, Action<long>? toggleNetwork)
    {
        var card = new Border
        {
            Classes = { "network-card" },
            Tag = profile.Id
        };

        // 整卡响应左键点击进入详情；内部快捷按钮由 Button 自行处理按下事件，不会冒泡到这里。
        card.PointerPressed += (sender, e) =>
        {
            if (sender is Border { Tag: long profileId } && e.GetCurrentPoint(null).Properties.IsLeftButtonPressed)
            {
                openDetail(profileId);
            }
        };

        var grid = new Grid { VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        // 图标块在网络运行时切换为强调色，未运行时保持中性色。
        var tile = new Border
        {
            Classes = { "tile" },
            Width = 48,
            Height = 48,
            Child = new PathIcon
            {
                Width = 22,
                Height = 22,
                Data = Geometry.Parse(NetworkIconData)
            }
        };
        if (status == CoreProcessStatus.Running)
        {
            tile.Classes.Add("accent");
        }
        grid.Children.Add(tile);

        // 名称下方并列状态徽标和地址分配方式，未填写静态地址时说明由网络自动分配。
        var textPanel = new StackPanel
        {
            Spacing = 7,
            Margin = new Thickness(16, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        textPanel.Children.Add(new TextBlock { Classes = { "row-title" }, Text = profile.ProfileName });

        var metaPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        metaPanel.Children.Add(BuildStatusBadge(status));
        metaPanel.Children.Add(new TextBlock
        {
            Classes = { "row-meta" },
            Text = GetAddressText(profile),
            VerticalAlignment = VerticalAlignment.Center
        });
        textPanel.Children.Add(metaPanel);
        Grid.SetColumn(textPanel, 1);
        grid.Children.Add(textPanel);

        if (toggleNetwork is not null)
        {
            var toggleButton = BuildToggleButton(profile.Id, status, toggleNetwork);
            Grid.SetColumn(toggleButton, 2);
            grid.Children.Add(toggleButton);
        }

        var chevron = new PathIcon
        {
            Width = 16,
            Height = 16,
            Margin = new Thickness(12, 0, 0, 0),
            Foreground = DesktopPalette.Placeholder,
            VerticalAlignment = VerticalAlignment.Center,
            Data = Geometry.Parse(ChevronIconData)
        };
        Grid.SetColumn(chevron, 3);
        grid.Children.Add(chevron);

        card.Child = grid;
        return card;
    }

    /// <summary>
    /// 构建带状态色的运行状态徽标。
    /// </summary>
    /// <param name="status">运行状态，类型为 CoreProcessStatus，取值为枚举定义的状态，必填。</param>
    /// <returns>状态徽标控件，类型为 Border。</returns>
    public static Border BuildStatusBadge(CoreProcessStatus status)
    {
        var badge = new Border
        {
            Classes = { "badge" },
            HorizontalAlignment = HorizontalAlignment.Left
        };

        // 徽标底色按状态切换：运行为绿色，启停过程为橙色，异常为红色，停止保持中性色。
        var variantClass = status switch
        {
            CoreProcessStatus.Running => "running",
            CoreProcessStatus.Starting or CoreProcessStatus.Stopping => "warning",
            CoreProcessStatus.Failed => "danger",
            _ => null
        };
        if (variantClass is not null)
        {
            badge.Classes.Add(variantClass);
        }

        // 圆点与文字并排，圆点颜色由徽标状态类决定。
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        content.Children.Add(new Ellipse { Classes = { "dot" } });
        content.Children.Add(new TextBlock { Text = GetStatusText(status) });
        badge.Child = content;
        return badge;
    }

    /// <summary>
    /// 获取运行状态的中文文本。
    /// </summary>
    /// <param name="status">运行状态，类型为 CoreProcessStatus，取值为枚举定义的状态，必填。</param>
    /// <returns>状态文本，类型为字符串。</returns>
    public static string GetStatusText(CoreProcessStatus status) => status switch
    {
        CoreProcessStatus.Running => "运行中",
        CoreProcessStatus.Starting => "启动中",
        CoreProcessStatus.Stopping => "停止中",
        CoreProcessStatus.Failed => "异常",
        _ => "已停止"
    };

    /// <summary>
    /// 获取网络地址分配方式的说明文本。
    /// </summary>
    /// <param name="profile">网络配置，类型为 NetworkProfile，不可为空，必填。</param>
    /// <returns>地址说明文本，类型为字符串。</returns>
    public static string GetAddressText(NetworkProfile profile)
    {
        // 未填写静态地址或开启自动分配时由网络分配地址，否则显示静态网段。
        var addressText = profile.DhcpEnabled || string.IsNullOrWhiteSpace(profile.Ipv4)
            ? "自动分配地址"
            : profile.Ipv4!.Trim();
        return profile.AutoStart ? $"{addressText} · 自动启动" : addressText;
    }

    /// <summary>
    /// 创建卡片右侧的快捷启停按钮。
    /// </summary>
    /// <param name="profileId">网络主键，类型为 long，取值为大于零的数据库主键，必填。</param>
    /// <param name="status">该网络当前运行状态，类型为 CoreProcessStatus，取值为枚举定义的状态，必填。</param>
    /// <param name="toggleNetwork">快捷启停的回调，类型为 Action&lt;long&gt;；参数为目标网络主键，必填。</param>
    /// <returns>快捷启停按钮，类型为 Button。</returns>
    private static Button BuildToggleButton(long profileId, CoreProcessStatus status, Action<long> toggleNetwork)
    {
        // 运行或切换中的网络显示停止操作，其余显示启动操作；切换期间禁用。
        var isStopAction = status is CoreProcessStatus.Running or CoreProcessStatus.Stopping;
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        content.Children.Add(new PathIcon
        {
            Width = 11,
            Height = 11,
            Data = Geometry.Parse(isStopAction ? "M6,6H18V18H6V6Z" : "M8,5V19L19,12L8,5Z")
        });
        content.Children.Add(new TextBlock { Text = isStopAction ? "停止" : "启动" });

        var button = new Button
        {
            Classes = { "card-action", isStopAction ? "stop" : "start" },
            Content = content,
            Tag = profileId,
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsEnabled = status is CoreProcessStatus.Running or CoreProcessStatus.Stopped or CoreProcessStatus.Failed
        };
        ToolTip.SetTip(button, isStopAction ? "停止网络" : "启动网络");
        button.Click += (sender, _) =>
        {
            if (sender is Button { Tag: long id })
            {
                toggleNetwork(id);
            }
        };
        return button;
    }
}
