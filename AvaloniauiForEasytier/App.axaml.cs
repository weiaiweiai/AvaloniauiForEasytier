using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using AvaloniauiForEasytier.Services;
using AvaloniauiForEasytier.Styles;
using AvaloniauiForEasytier.Views;
using System;

namespace AvaloniauiForEasytier;

/// <summary>
/// 应用入口：加载样式、在创建窗口前应用已保存的外观设置，启动时先让用户选择界面模式，并让调色板跟随主题变化。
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
    /// 框架初始化完成后应用已保存的外观设置并显示界面模式选择窗口；用户选定后再创建主窗口。
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // 先应用外观再创建窗口，避免首帧先以浅色显示再切换造成闪烁。
            ApplyStartupAppearance();
            // 选择窗口先作为主窗口交给生命周期显示；用户关闭它即退出程序，选定后再换成真正的主窗口。
            var modeWindow = new ModeSelectionWindow();
            desktop.MainWindow = modeWindow;
            modeWindow.ModeSelected += mode =>
            {
                var mainWindow = new MainWindow(mode);
                desktop.MainWindow = mainWindow;
                // 必须先显示主窗口再关闭选择窗口：全部窗口关闭时应用会直接退出。
                mainWindow.Show();
                modeWindow.Close();
            };
        }

        base.OnFrameworkInitializationCompleted();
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
