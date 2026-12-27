using Avalonia.Controls;
using Avalonia.Interactivity;
using AvaloniauiForEasytier.Services;
using System;

namespace AvaloniauiForEasytier.Views;

/// <summary>
/// 应用设置视图；读写数据库中的全局唯一设置行，主题与界面密度在保存后立即应用到整个应用，界面模式在保存后下次启动生效。
/// </summary>
public partial class SettingsView : UserControl
{
    private readonly ApplicationSettingsRepository? _repository;
    private ApplicationSettings? _settings; // 当前编辑中的全局设置行；null 表示仓储未注入。

    /// <summary>初始化设计器使用的应用设置视图。</summary>
    public SettingsView() { InitializeComponent(); }

    /// <summary>
    /// 初始化应用设置视图并回填数据库中的设置。
    /// </summary>
    /// <param name="repository">应用设置仓储，类型为 ApplicationSettingsRepository，不可为空，必填。</param>
    public SettingsView(ApplicationSettingsRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        InitializeComponent();
        SaveSettingsButton.Click += SaveSettingsButton_Click;
        GeneralCategoryButton.Click += CategoryButton_Click;
        AppearanceCategoryButton.Click += CategoryButton_Click;
        NotificationCategoryButton.Click += CategoryButton_Click;
        ShowCategory("general");
        LoadSettings();
    }

    /// <summary>
    /// 响应左侧设置类别点击并切换右侧显示的设置分区。
    /// </summary>
    /// <param name="sender">触发事件的类别按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void CategoryButton_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string categoryKey })
        {
            ShowCategory(categoryKey);
        }
    }

    /// <summary>
    /// 按类别标识切换设置分区的可见性、标题和导航选中状态。
    /// </summary>
    /// <param name="categoryKey">类别标识，类型为字符串，取值为 general、appearance 或 notification，必填。</param>
    private void ShowCategory(string categoryKey)
    {
        // 每个类别只显示自己的设置分区，避免用户在长列表中查找。
        GeneralSection.IsVisible = categoryKey == "general";
        AppearanceSection.IsVisible = categoryKey == "appearance";
        NotificationSection.IsVisible = categoryKey == "notification";

        (CategoryTitleText.Text, CategoryCaptionText.Text) = categoryKey switch
        {
            "appearance" => ("外观设置", "调整主题配色与界面密度。"),
            "notification" => ("通知设置", "决定网络状态变化时是否提醒以及提醒范围。"),
            _ => ("常规设置", "控制界面模式、应用启动与后台驻留行为。")
        };

        // 外观设置的主题与密度已即时生效，尚未生效的说明只在仍含未实现能力的常规类别下显示。
        PendingFeatureText.IsVisible = categoryKey == "general";

        foreach (var button in GetCategoryButtons())
        {
            button.Classes.Remove("selected");
        }

        var selectedButton = categoryKey switch
        {
            "appearance" => AppearanceCategoryButton,
            "notification" => NotificationCategoryButton,
            _ => GeneralCategoryButton
        };
        selectedButton.Classes.Add("selected");
    }

    /// <summary>
    /// 获取全部设置类别按钮。
    /// </summary>
    /// <returns>类别按钮数组，类型为 Button 数组。</returns>
    private Button[] GetCategoryButtons()
    {
        return new[] { GeneralCategoryButton, AppearanceCategoryButton, NotificationCategoryButton };
    }

    /// <summary>
    /// 从数据库读取全局设置并回填界面控件。
    /// </summary>
    private void LoadSettings()
    {
        if (_repository is null) return;
        try
        {
            _settings = _repository.GetOrCreate();
        }
        catch (Exception exception)
        {
            // 设置读取失败不阻断界面显示，仅提示用户保存时重试。
            _settings = null;
            SettingsStatusText.Text = "设置读取失败，保存时重试";
            ApplicationLogging.GetLogger(nameof(SettingsView)).Error(exception, "读取应用设置失败");
            return;
        }

        // 开机启动以系统启动项的实际状态为准回填开关，避免数据库值与系统状态不一致；当前平台不支持时禁用开关。
        var launchAtLoginSupported = LaunchAtLoginService.IsSupported;
        LaunchAtLoginToggle.IsEnabled = launchAtLoginSupported;
        LaunchAtLoginHintText.Text = launchAtLoginSupported ? "登录系统后自动启动控制台" : "当前系统不支持开机启动";
        LaunchAtLoginToggle.IsChecked = launchAtLoginSupported ? LaunchAtLoginService.IsEnabled() : _settings.LaunchAtLogin;
        MinimizeToTrayToggle.IsChecked = _settings.MinimizeToTray;
        CheckUpdatesToggle.IsChecked = _settings.CheckForUpdates;
        UiModeComboBox.SelectedIndex = GetUiModeIndex(_settings.UiMode);
        ThemeModeComboBox.SelectedIndex = GetThemeIndex(_settings.ThemeMode);
        UiDensityComboBox.SelectedIndex = GetDensityIndex(_settings.UiDensity);
        StatusNotificationToggle.IsChecked = _settings.StatusNotification;
        NotificationLevelComboBox.SelectedIndex = GetNotifyLevelIndex(_settings.NotificationLevel);
        SettingsStatusText.Text = $"已加载设置，最后修改于 {_settings.UpdatedAt:yyyy-MM-dd HH:mm}";
    }

    /// <summary>
    /// 响应保存按钮，把界面控件值写入数据库。
    /// </summary>
    /// <param name="sender">触发事件的保存按钮，类型为对象，可为空，非必填。</param>
    /// <param name="e">路由事件参数，类型为 RoutedEventArgs，不可为空，必填。</param>
    private void SaveSettingsButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_repository is null) return;

        // 读取失败或首次写入前没有内存副本时，先向仓储索取全局设置行。
        var settings = _settings ?? _repository.GetOrCreate();

        // 开机启动需要写入系统启动项，先应用系统变更再落库；失败时保留系统当前状态并提示，不阻断其他设置保存。
        var launchAtLoginEnabled = LaunchAtLoginToggle.IsChecked == true;
        var launchAtLoginFailure = (string?)null;
        if (LaunchAtLoginService.IsSupported && launchAtLoginEnabled != LaunchAtLoginService.IsEnabled())
        {
            try
            {
                LaunchAtLoginService.SetEnabled(launchAtLoginEnabled);
            }
            catch (Exception exception)
            {
                launchAtLoginFailure = exception.Message;
                ApplicationLogging.GetLogger(nameof(SettingsView)).Error(exception, "设置开机启动失败");
            }
        }

        settings.LaunchAtLogin = launchAtLoginFailure is null ? launchAtLoginEnabled : LaunchAtLoginService.IsEnabled();
        settings.MinimizeToTray = MinimizeToTrayToggle.IsChecked == true;
        settings.CheckForUpdates = CheckUpdatesToggle.IsChecked == true;
        settings.UiMode = GetUiModeValue(UiModeComboBox.SelectedIndex);
        settings.ThemeMode = GetThemeValue(ThemeModeComboBox.SelectedIndex);
        settings.UiDensity = GetDensityValue(UiDensityComboBox.SelectedIndex);
        settings.StatusNotification = StatusNotificationToggle.IsChecked == true;
        settings.NotificationLevel = GetNotifyLevelValue(NotificationLevelComboBox.SelectedIndex);

        try
        {
            _settings = _repository.Save(settings);
            if (launchAtLoginFailure is null)
            {
                SettingsStatusText.Text = $"设置已保存，时间 {DateTime.Now:HH:mm:ss}";
            }
            else
            {
                // 系统启动项写入失败时把开关恢复为系统实际状态，并说明原因。
                LaunchAtLoginToggle.IsChecked = settings.LaunchAtLogin;
                SettingsStatusText.Text = $"设置已保存，但开机启动未能应用：{launchAtLoginFailure}";
            }

            // 外观应用放在状态提示之后，失败时在原提示后追加说明而不覆盖。
            ApplyAppearance(settings);
        }
        catch (Exception exception)
        {
            SettingsStatusText.Text = "设置保存失败，请查看日志";
            ApplicationLogging.GetLogger(nameof(SettingsView)).Error(exception, "保存应用设置失败");
        }
    }

    /// <summary>
    /// 把刚保存的主题与界面密度应用到当前进程；应用失败只提示并记录日志，不影响已保存的设置。
    /// </summary>
    /// <param name="settings">已保存的应用设置，类型为 ApplicationSettings，不可为空，必填。</param>
    private void ApplyAppearance(ApplicationSettings settings)
    {
        try
        {
            AppearanceService.Apply(settings);
        }
        catch (Exception exception)
        {
            SettingsStatusText.Text += "；外观未能立即应用";
            ApplicationLogging.GetLogger(nameof(SettingsView)).Error(exception, "应用外观设置失败");
        }
    }

    /// <summary>
    /// 把主题存储值转换为下拉框序号。
    /// </summary>
    /// <param name="value">主题存储值，类型为字符串，取值为 FollowSystem、Light 或 Dark，必填。</param>
    /// <returns>下拉框序号，类型为 int；未知值回退为零。</returns>
    private static int GetThemeIndex(string? value) => value switch
    {
        ApplicationSettings.ThemeLight => 1,
        ApplicationSettings.ThemeDark => 2,
        _ => 0
    };

    /// <summary>
    /// 把主题下拉框序号转换为存储值。
    /// </summary>
    /// <param name="index">下拉框序号，类型为 int，取值为零到二，必填。</param>
    /// <returns>主题存储值，类型为字符串。</returns>
    private static string GetThemeValue(int index) => index switch
    {
        1 => ApplicationSettings.ThemeLight,
        2 => ApplicationSettings.ThemeDark,
        _ => ApplicationSettings.ThemeFollowSystem
    };

    /// <summary>
    /// 把界面密度存储值转换为下拉框序号。
    /// </summary>
    /// <param name="value">密度存储值，类型为字符串，取值为 Comfortable 或 Compact，必填。</param>
    /// <returns>下拉框序号，类型为 int；未知值回退为零。</returns>
    private static int GetDensityIndex(string? value) => value == ApplicationSettings.DensityCompact ? 1 : 0;

    /// <summary>
    /// 把界面密度下拉框序号转换为存储值。
    /// </summary>
    /// <param name="index">下拉框序号，类型为 int，取值为零或一，必填。</param>
    /// <returns>密度存储值，类型为字符串。</returns>
    private static string GetDensityValue(int index) => index == 1 ? ApplicationSettings.DensityCompact : ApplicationSettings.DensityComfortable;

    /// <summary>
    /// 把界面模式存储值转换为下拉框序号。
    /// </summary>
    /// <param name="value">界面模式存储值，类型为字符串，取值为 Simple、Complex 或空，可为空，非必填。</param>
    /// <returns>下拉框序号，类型为 int；简单模式为零，复杂模式、为空或未知值为一。</returns>
    private static int GetUiModeIndex(string? value) => value == ApplicationSettings.UiModeSimple ? 0 : 1;

    /// <summary>
    /// 把界面模式下拉框序号转换为存储值。
    /// </summary>
    /// <param name="index">下拉框序号，类型为 int，取值为零或一，必填。</param>
    /// <returns>界面模式存储值，类型为字符串。</returns>
    private static string GetUiModeValue(int index) => index == 0 ? ApplicationSettings.UiModeSimple : ApplicationSettings.UiModeComplex;

    /// <summary>
    /// 把通知级别存储值转换为下拉框序号。
    /// </summary>
    /// <param name="value">通知级别存储值，类型为字符串，取值为 ErrorsOnly、WarningsAndErrors 或 All，必填。</param>
    /// <returns>下拉框序号，类型为 int；未知值回退为零。</returns>
    private static int GetNotifyLevelIndex(string? value) => value switch
    {
        ApplicationSettings.NotifyWarningsAndErrors => 1,
        ApplicationSettings.NotifyAll => 2,
        _ => 0
    };

    /// <summary>
    /// 把通知级别下拉框序号转换为存储值。
    /// </summary>
    /// <param name="index">下拉框序号，类型为 int，取值为零到二，必填。</param>
    /// <returns>通知级别存储值，类型为字符串。</returns>
    private static string GetNotifyLevelValue(int index) => index switch
    {
        1 => ApplicationSettings.NotifyWarningsAndErrors,
        2 => ApplicationSettings.NotifyAll,
        _ => ApplicationSettings.NotifyErrorsOnly
    };
}
