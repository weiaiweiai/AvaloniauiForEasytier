using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace AvaloniauiForEasytier.Platform;

/// <summary>
/// 无边框窗口的公共支撑：窗口去掉系统装饰与标题栏后，拖动和窗口按钮由自绘 CaptionBar 处理；本类在 Windows 上补齐边缘缩放手柄，
/// 并限制最大化区域不遮挡任务栏。Linux 下 SukiUI 会自行添加缩放手柄，这里不再重复。
/// </summary>
public static class BorderlessWindow
{
    /// <summary>边缘缩放手柄的厚度，类型为 double，单位为 DIP。</summary>
    private const double EdgeThickness = 6;

    /// <summary>四角缩放手柄的边长，类型为 double，单位为 DIP。</summary>
    private const double CornerSize = 10;

    /// <summary>已挂接支撑的窗口，避免重复添加手柄与钩子。</summary>
    private static readonly ConditionalWeakTable<Window, object> Attached = new();

    /// <summary>
    /// 为无边框窗口挂接支撑：窗口打开、模板应用后追加缩放手柄（仅可调整大小的窗口），并在 Windows 上限制最大化区域。
    /// </summary>
    /// <param name="window">目标窗口，类型为 Window，不可为空，必填。</param>
    public static void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!Attached.TryAdd(window, new object()))
        {
            return;
        }

        window.Opened += (_, _) => OnWindowOpened(window);
    }

    /// <summary>
    /// 窗口打开、模板已应用后，向 SukiWindow 模板根面板追加缩放手柄，并按平台限制最大化区域。
    /// </summary>
    /// <param name="window">已打开的窗口，类型为 Window，不可为空，必填。</param>
    private static void OnWindowOpened(Window window)
    {
        // 只有去掉系统装饰的窗口才需要补齐；保留系统边框时由系统负责缩放与最大化。
        if (window.WindowDecorations != WindowDecorations.None)
        {
            return;
        }

        // Linux 下 SukiWindow 自己添加缩放手柄，这里只补 Windows；其余平台保留原有行为。
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        if (window.CanResize && FindTemplateRoot(window) is { } root)
        {
            AddResizeGrips(window, root);
        }

        BorderlessWindowWindows.LimitMaximizeToWorkArea(window);
    }

    /// <summary>
    /// 查找 SukiWindow 模板中承载全部内容的根面板（名称为 PART_Root）。
    /// </summary>
    /// <param name="window">目标窗口，类型为 Window，不可为空，必填。</param>
    /// <returns>模板根面板，类型为 Panel 可空值；模板尚未应用或结构不符时为空。</returns>
    private static Panel? FindTemplateRoot(Window window)
    {
        return window.GetVisualDescendants().OfType<Panel>().FirstOrDefault(panel => panel.Name == "PART_Root");
    }

    /// <summary>
    /// 向模板根面板追加四条边与四个角的缩放手柄；手柄透明且置于最上层，只占用窗口边缘的窄条区域。
    /// </summary>
    /// <param name="window">目标窗口，类型为 Window，不可为空，必填。</param>
    /// <param name="root">模板根面板，类型为 Panel，不可为空，必填。</param>
    private static void AddResizeGrips(Window window, Panel root)
    {
        // 先放四条边，再放四角，保证角落的斜向缩放优先生效。
        AddGrip(window, root, WindowEdge.North, StandardCursorType.TopSide, null, EdgeThickness, HorizontalAlignment.Stretch, VerticalAlignment.Top);
        AddGrip(window, root, WindowEdge.South, StandardCursorType.BottomSide, null, EdgeThickness, HorizontalAlignment.Stretch, VerticalAlignment.Bottom);
        AddGrip(window, root, WindowEdge.West, StandardCursorType.LeftSide, EdgeThickness, null, HorizontalAlignment.Left, VerticalAlignment.Stretch);
        AddGrip(window, root, WindowEdge.East, StandardCursorType.RightSide, EdgeThickness, null, HorizontalAlignment.Right, VerticalAlignment.Stretch);
        AddGrip(window, root, WindowEdge.NorthWest, StandardCursorType.TopLeftCorner, CornerSize, CornerSize, HorizontalAlignment.Left, VerticalAlignment.Top);
        AddGrip(window, root, WindowEdge.NorthEast, StandardCursorType.TopRightCorner, CornerSize, CornerSize, HorizontalAlignment.Right, VerticalAlignment.Top);
        AddGrip(window, root, WindowEdge.SouthWest, StandardCursorType.BottomLeftCorner, CornerSize, CornerSize, HorizontalAlignment.Left, VerticalAlignment.Bottom);
        AddGrip(window, root, WindowEdge.SouthEast, StandardCursorType.BottomRightCorner, CornerSize, CornerSize, HorizontalAlignment.Right, VerticalAlignment.Bottom);
    }

    /// <summary>
    /// 创建一个缩放手柄并加入模板根面板。
    /// </summary>
    /// <param name="window">目标窗口，类型为 Window，不可为空，必填。</param>
    /// <param name="root">模板根面板，类型为 Panel，不可为空，必填。</param>
    /// <param name="edge">手柄对应的窗口边缘，类型为 WindowEdge，必填。</param>
    /// <param name="cursor">悬停时的鼠标指针形状，类型为 StandardCursorType，必填。</param>
    /// <param name="width">手柄宽度，类型为 double 可空值；为空时按对齐方式拉伸，非必填。</param>
    /// <param name="height">手柄高度，类型为 double 可空值；为空时按对齐方式拉伸，非必填。</param>
    /// <param name="horizontal">水平对齐方式，类型为 HorizontalAlignment，必填。</param>
    /// <param name="vertical">垂直对齐方式，类型为 VerticalAlignment，必填。</param>
    private static void AddGrip(Window window, Panel root, WindowEdge edge, StandardCursorType cursor, double? width, double? height, HorizontalAlignment horizontal, VerticalAlignment vertical)
    {
        var grip = new Border
        {
            Background = Brushes.Transparent,
            Width = width ?? double.NaN,
            Height = height ?? double.NaN,
            HorizontalAlignment = horizontal,
            VerticalAlignment = vertical,
            Cursor = new Cursor(cursor)
        };
        grip.PointerPressed += (_, e) => OnGripPointerPressed(window, edge, e);
        root.Children.Add(grip);
    }

    /// <summary>
    /// 响应缩放手柄的按下：窗口可调整大小且处于正常状态时，交给系统开始边缘缩放。
    /// </summary>
    /// <param name="window">目标窗口，类型为 Window，不可为空，必填。</param>
    /// <param name="edge">手柄对应的窗口边缘，类型为 WindowEdge，必填。</param>
    /// <param name="e">指针按下参数，类型为 PointerPressedEventArgs，不可为空，必填。</param>
    private static void OnGripPointerPressed(Window window, WindowEdge edge, PointerPressedEventArgs e)
    {
        // 只响应鼠标左键；窗口不可调整大小或处于最大化、最小化时不处理。
        var isLeftButton = e.GetCurrentPoint(window).Properties.IsLeftButtonPressed; // 标记是否按下了鼠标左键。
        if (!isLeftButton || !window.CanResize || window.WindowState != WindowState.Normal)
        {
            return;
        }

        window.BeginResizeDrag(edge, e);
        e.Handled = true;
    }
}
