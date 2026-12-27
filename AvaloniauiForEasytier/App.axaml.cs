using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using AvaloniauiForEasytier.Services;
using AvaloniauiForEasytier.Styles;
using AvaloniauiForEasytier.Views;
using System;

namespace AvaloniauiForEasytier;

/// <summary>
/// 应用入口：加载样式、在创建窗口前应用已保存的外观设置，按已记住的界面模式创建对应主窗口（尚未选择时先让用户选择），并让调色板跟随主题变化。
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// 加载应用 XAML 并订阅主题变体变化。
    /// </summary>
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // 跟随系统时系统深浅色变化会触发此事件，需要同步刷新代码后置使用的调色板。
        ActualThemeVariantChanged += App_ActualThemeVariantChanged;
    }

    /// <summary>
    /// 框架初始化完成后应用已保存的外观设置，并按已记住的界面模式创建对应主窗口；尚未选择时先显示模式选择窗口，选定后记住并创建主窗口。
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // 先应用外观再创建窗口，避免首帧先以浅色显示再切换造成闪烁。
            ApplyStartupAppearance();
            // 已记住界面模式时直接按该模式打开主窗口，不再询问。
            var savedMode = LoadSavedUiMode();
            if (savedMode is { } mode)
            {
                desktop.MainWindow = CreateMainWindow(mode);
            }
            else
            {
                // 选择窗口先作为主窗口交给生命周期显示；用户关闭它即退出程序且不保存选择，选定后再换成真正的主窗口。
                var modeWindow = new ModeSelectionWindow();
                desktop.MainWindow = modeWindow;
                modeWindow.ModeSelected += selected =>
                {
                    // 记住本次选择，下次启动直接进入；保存失败只记录日志，不影响本次使用。
                    SaveUiMode(selected);
                    var mainWindow = CreateMainWindow(selected);
                    desktop.MainWindow = mainWindow;
                    // 必须先显示主窗口再关闭选择窗口：全部窗口关闭时应用会直接退出。
                    mainWindow.Show();
                    modeWindow.Close();
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// 按界面模式创建主窗口：简单模式为紧凑悬浮窗，复杂模式为完整控制台。
    /// </summary>
    /// <param name="mode">界面模式，类型为 UiMode，取值为 Simple 或 Complex，必填。</param>
    /// <returns>主窗口，类型为 Window。</returns>
    private static Window CreateMainWindow(UiMode mode)
    {
        return mode == UiMode.Simple ? new FloatingWindow() : new MainWindow();
    }

    /// <summary>
    /// 读取已保存的界面模式；尚未选择、取值未知或读取失败时返回空，由启动流程显示模式选择窗口。
    /// </summary>
    /// <returns>已保存的界面模式，类型为 UiMode 可空值。</returns>
    private static UiMode? LoadSavedUiMode()
    {
        try
        {
            var settings = new ApplicationSettingsRepository(ApplicationLogging.GetRequiredDatabase()).GetOrCreate();
            return ApplicationSettingsRepository.ParseUiMode(settings.UiMode);
        }
        catch (Exception exception)
        {
            // 读取失败不影响启动，退回到让用户选择。
            ApplicationLogging.GetLogger(nameof(App)).Error(exception, "读取已保存的界面模式失败");
            return null;
        }
    }

    /// <summary>
    /// 保存用户选定的界面模式。
    /// </summary>
    /// <param name="mode">界面模式，类型为 UiMode，取值为 Simple 或 Complex，必填。</param>
    private static void SaveUiMode(UiMode mode)
    {
        try
        {
            new ApplicationSettingsRepository(ApplicationLogging.GetRequiredDatabase()).SaveUiMode(mode);
        }
        catch (Exception exception)
        {
            // 保存失败只记录日志，本次仍按用户选定的模式进入。
            ApplicationLogging.GetLogger(nameof(App)).Error(exception, "保存界面模式失败");
        }
    }

    /// <summary>
    /// 响应实际主题变体变化，刷新代码后置使用的调色板。
    /// </summary>
    /// <param name="sender">事件来源，类型为对象，可为空，非必填。</param>
    /// <param name="e">事件参数，类型为 EventArgs，不可为空，必填。</param>
    private void App_ActualThemeVariantChanged(object? sender, EventArgs e)
    {
        // 事件不带参数，变化后的主题直接从应用属性读取。
        DesktopPalette.ApplyVariant(ActualThemeVariant == ThemeVariant.Dark);
    }

    /// <summary>
    /// 读取数据库中已保存的外观设置并应用；失败时记录日志并保持默认浅色与舒适密度。
    /// </summary>
    private static void ApplyStartupAppearance()
    {
        try
        {
            var settings = new ApplicationSettingsRepository(ApplicationLogging.GetRequiredDatabase()).GetOrCreate();
            AppearanceService.Apply(settings);
        }
        catch (Exception exception)
        {
            // 外观读取或应用失败不影响启动。
            ApplicationLogging.GetLogger(nameof(App)).Error(exception, "启动时应用外观设置失败");
        }
    }
}
