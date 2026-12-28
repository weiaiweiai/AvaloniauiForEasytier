using Avalonia.Controls;
using AvaloniauiForEasytier.Platform;
using SukiUI.Controls;
using System;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 悬浮窗打开的独立工具窗口：承载服务器列表、系统日志、设置和关于页面，归属简单模式的悬浮窗。
/// </summary>
public partial class ToolWindow : SukiWindow
{
    /// <summary>初始化设计器使用的工具窗口。</summary>
    public ToolWindow()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 初始化承载指定页面的工具窗口。
    /// </summary>
    /// <param name="title">窗口标题，类型为字符串，取值为非空文本，不可为空，必填。</param>
    /// <param name="content">承载的页面，类型为 Control，不可为空，必填。</param>
    /// <param name="width">窗口初始宽度，类型为 double，取值为正数，必填。</param>
    /// <param name="height">窗口初始高度，类型为 double，取值为正数，必填。</param>
    public ToolWindow(string title, Control content, double width, double height)
    {
        InitializeComponent();
        Title = title;
        Width = width;
        Height = height;
        TitleText.Text = title;
        PageHost.Child = content ?? throw new ArgumentNullException(nameof(content));
        // 无边框窗口：去掉系统装饰后由自绘标题栏拖动，缩放手柄与最大化区域由 BorderlessWindow 补齐。
        BorderlessWindow.Attach(this);
    }

    /// <summary>
    /// 把页面从窗口中摘下，使页面能在本窗口关闭后重新挂到新的工具窗口；由悬浮窗在关闭本窗口时调用。
    /// </summary>
    public void DetachPage()
    {
        PageHost.Child = null;
    }
}
