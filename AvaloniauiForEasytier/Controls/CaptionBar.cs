using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Metadata;
using Avalonia.VisualTree;
using System;

namespace AvaloniauiForEasytier.Controls;

/// <summary>
/// 无标题栏窗口的自绘标题条：左侧承载使用方提供的内容（标识、标题或导航），右侧为最小化、最大化/还原和关闭按钮；
/// 在非按钮区域按住左键可拖动窗口，双击切换最大化。
/// </summary>
public sealed class CaptionBar : Grid
{
    /// <summary>左侧内容属性。</summary>
    public static readonly StyledProperty<object?> ContentProperty = AvaloniaProperty.Register<CaptionBar, object?>(nameof(Content));

    private readonly ContentPresenter _contentPresenter; // 承载左侧内容的呈现器。
    private readonly Button _maximizeButton; // 最大化/还原按钮；窗口不可调整大小时隐藏。
    private Window? _window; // 承载本标题条的窗口；尚未附加到可视树时为空。

    /// <summary>初始化标题条：左侧内容区与右侧三个窗口按钮。</summary>
    public CaptionBar()
    {
        // 无背景的面板不参与命中测试，空白区域的按下会落到父级而不经过本标题条；透明画刷使其可被命中以便拖动与双击。
        Background = Brushes.Transparent;
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        _contentPresenter = new ContentPresenter { VerticalAlignment = VerticalAlignment.Stretch };
        Children.Add(_contentPresenter);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center
        };
        buttons.Children.Add(CreateButton("最小化", "M19,13H5V11H19V13Z", Minimize));
        _maximizeButton = CreateButton("最大化或还原", "M5,5H19V19H5V5ZM7,7V17H17V7H7Z", ToggleMaximize);
        buttons.Children.Add(_maximizeButton);
        var closeButton = CreateButton("关闭", "M19,6.41L17.59,5L12,10.59L6.41,5L5,6.41L10.59,12L5,17.59L6.41,19L12,13.41L17.59,19L19,17.59L13.41,12L19,6.41Z", Close);
        closeButton.Classes.Add("close");
        buttons.Children.Add(closeButton);
        Grid.SetColumn(buttons, 1);
        Children.Add(buttons);

        PointerPressed += CaptionBar_PointerPressed;
        DoubleTapped += CaptionBar_DoubleTapped;
    }

    /// <summary>左侧内容，类型为对象；通常为标识、标题或导航，可为空，非必填；标记为 XAML 内容属性，可直接写在标题条内部。</summary>
    [Content]
    public object? Content
    {
        get => GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    /// <summary>内容变化时同步到左侧呈现器。</summary>
    static CaptionBar()
    {
        ContentProperty.Changed.AddClassHandler<CaptionBar>((bar, args) => bar._contentPresenter.Content = args.NewValue);
    }

    /// <summary>附加到可视树后记录所属窗口，并按窗口是否可调整大小决定最大化按钮的可见性。</summary>
    /// <param name="e">附加到可视树的参数，类型为 VisualTreeAttachmentEventArgs，不可为空，必填。</param>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        _maximizeButton.IsVisible = _window?.CanResize == true;
    }

    /// <summary>
    /// 在非按钮区域按下左键时开始拖动窗口。
    /// </summary>
    /// <param name="sender">事件来源，类型为对象，可为空，非必填。</param>
    /// <param name="e">指针按下参数，类型为 PointerPressedEventArgs，不可为空，必填。</param>
    private void CaptionBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // 按钮自身的点击不能触发拖动，否则会吞掉最小化、最大化与关闭操作。
        var isOnButton = e.Source is Visual source && source.FindAncestorOfType<Button>() is not null; // 标记按下位置是否落在按钮上。
        if (isOnButton || _window is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _window.BeginMoveDrag(e);
    }

    /// <summary>
    /// 在非按钮区域双击时切换最大化与还原。
    /// </summary>
    /// <param name="sender">事件来源，类型为对象，可为空，非必填。</param>
    /// <param name="e">双击参数，类型为 TappedEventArgs，不可为空，必填。</param>
    private void CaptionBar_DoubleTapped(object? sender, TappedEventArgs e)
    {
        var isOnButton = e.Source is Visual source && source.FindAncestorOfType<Button>() is not null; // 标记双击位置是否落在按钮上。
        if (isOnButton || _window is null || !_window.CanResize)
        {
            return;
        }

        ToggleMaximize();
    }

    /// <summary>
    /// 构建一个标题栏窗口按钮。
    /// </summary>
    /// <param name="toolTip">悬停提示文字，类型为字符串，取值为非空文本，不可为空，必填。</param>
    /// <param name="iconData">按钮图形的路径数据，类型为字符串，不可为空，必填。</param>
    /// <param name="onClick">点击回调，类型为 Action，不可为空，必填。</param>
    /// <returns>窗口按钮，类型为 Button。</returns>
    private static Button CreateButton(string toolTip, string iconData, Action onClick)
    {
        var button = new Button
        {
            Classes = { "caption" },
            Content = new PathIcon { Width = 14, Height = 14, Data = Geometry.Parse(iconData) }
        };
        ToolTip.SetTip(button, toolTip);
        // 图形按钮没有文字内容，无障碍名称需显式给出，否则会被读成图标类型名。
        AutomationProperties.SetName(button, toolTip);
        button.Click += (_, _) => onClick();
        return button;
    }

    /// <summary>最小化所属窗口；已最小化时不重复设置。</summary>
    private void Minimize()
    {
        // 正常与最大化状态都允许最小化，已最小化时无需处理。
        if (_window is not null && _window.WindowState != WindowState.Minimized)
        {
            _window.WindowState = WindowState.Minimized;
        }
    }

    /// <summary>切换所属窗口的最大化与还原。</summary>
    private void ToggleMaximize()
    {
        if (_window is null)
        {
            return;
        }

        // 已最大化时还原，否则最大化。
        _window.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    /// <summary>关闭所属窗口。</summary>
    private void Close()
    {
        _window?.Close();
    }
}
