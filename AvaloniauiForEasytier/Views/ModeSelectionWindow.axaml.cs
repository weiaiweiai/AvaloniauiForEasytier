using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform;
using AvaloniauiForEasytier;
using AvaloniauiForEasytier.Platform;
using SukiUI.Controls;
using System;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 启动时的界面模式选择窗口：尚未记住界面模式时在主窗口之前显示，让用户选择简单模式或复杂模式；
/// 用户确认后触发 <see cref="ModeSelected"/>，由订阅方保存选择并在显示主窗口后关闭本窗口；直接关闭窗口即退出程序且不保存选择。
/// </summary>
public partial class ModeSelectionWindow : SukiWindow
{
    /// <summary>用户确认界面模式时触发；参数为选中的界面模式。</summary>
    public event Action<UiMode>? ModeSelected;

    /// <summary>
    /// 初始化模式选择窗口、设置窗口图标并注册选项事件。
    /// </summary>
    public ModeSelectionWindow()
    {
        InitializeComponent();
        // 窗口图标与主窗口一致，使用深色底版本。
        using var iconStream = AssetLoader.Open(new Uri("avares://AvaloniauiForEasytier/Assets/logo-tile.png"));
        Icon = new WindowIcon(iconStream);
        // 无边框窗口：去掉系统装饰后由自绘标题栏拖动，最大化区域由 BorderlessWindow 补齐。
        BorderlessWindow.Attach(this);
        SimpleModeOption.IsCheckedChanged += Option_IsCheckedChanged;
        ComplexModeOption.IsCheckedChanged += Option_IsCheckedChanged;
        ConfirmButton.Click += ConfirmButton_Click;
    }

    /// <summary>
    /// 读取当前选中的界面模式。
    /// </summary>
    /// <returns>选中的界面模式，类型为 UiMode 可空值；尚未选择时为空。</returns>
    private UiMode? GetSelectedMode()
    {
        if (SimpleModeOption.IsChecked == true)
        {
            return UiMode.Simple;
        }

        // 两个选项同组互斥，复杂模式选中即简单模式未选中。
        return ComplexModeOption.IsChecked == true ? UiMode.Complex : null;
    }

    /// <summary>
    /// 任一选项的选中状态变化时刷新进入按钮的文字与可用状态。
    /// </summary>
    /// <param name="sender">状态变化的单选项，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void Option_IsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        var selected = GetSelectedMode(); // 当前选中的模式；未选择时为空。
        ConfirmButton.IsEnabled = selected is not null;
        ConfirmButton.Content = selected switch
        {
            UiMode.Simple => "进入简单模式",
            UiMode.Complex => "进入复杂模式",
            _ => "进入"
        };
    }

    /// <summary>
    /// 响应进入按钮：把选中的模式通知订阅方；窗口由订阅方在显示主窗口后关闭。
    /// </summary>
    /// <param name="sender">触发事件的进入按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void ConfirmButton_Click(object? sender, RoutedEventArgs e)
    {
        var selected = GetSelectedMode(); // 当前选中的模式；未选择时为空。
        if (selected is null)
        {
            return;
        }

        ModeSelected?.Invoke(selected.Value);
    }
}
