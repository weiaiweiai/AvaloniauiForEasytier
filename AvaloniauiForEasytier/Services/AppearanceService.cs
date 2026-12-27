using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using AvaloniauiForEasytier.Styles;
using System;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 把应用设置中的主题模式与界面密度应用到当前进程：主题映射为 Avalonia 主题变体，
/// 密度通过合入或移出紧凑资源字典实现，两者均立即生效并影响全部窗口。
/// </summary>
public static class AppearanceService
{
    /// <summary>紧凑密度资源字典的地址，文件只包含对 DesktopTheme.axaml 中密度令牌的紧凑覆盖值。</summary>
    private static readonly Uri CompactDensitySource = new("avares://AvaloniauiForEasytier/Styles/Density.Compact.axaml");

    /// <summary>当前已合入应用资源的紧凑密度字典；为空表示当前为舒适密度。</summary>
    private static IResourceProvider? _compactDensity;

    /// <summary>
    /// 应用设置中的主题模式与界面密度。
    /// </summary>
    /// <param name="settings">应用设置，类型为 ApplicationSettings，不可为空，必填。</param>
    public static void Apply(ApplicationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ApplyTheme(settings.ThemeMode);
        ApplyDensity(settings.UiDensity);
    }

    /// <summary>
    /// 把主题存储值映射为 Avalonia 主题变体并应用到当前应用，同时刷新代码后置使用的调色板。
    /// </summary>
    /// <param name="themeMode">主题存储值，类型为字符串，取值为 FollowSystem、Light 或 Dark，必填。</param>
    public static void ApplyTheme(string themeMode)
    {
        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        // 跟随系统对应 Default 变体，由 Avalonia 按平台设置选择深浅色并随系统切换。
        application.RequestedThemeVariant = themeMode switch
        {
            ApplicationSettings.ThemeLight => ThemeVariant.Light,
            ApplicationSettings.ThemeDark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
        DesktopPalette.ApplyVariant(application.ActualThemeVariant == ThemeVariant.Dark);
    }

    /// <summary>
    /// 按密度存储值合入或移出紧凑资源字典。
    /// </summary>
    /// <param name="density">密度存储值，类型为字符串，取值为 Comfortable 或 Compact，必填。</param>
    public static void ApplyDensity(string density)
    {
        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        // 当前状态与目标一致时不动资源字典，避免无谓的资源变更通知。
        var wantCompact = density == ApplicationSettings.DensityCompact;
        if (wantCompact == (_compactDensity is not null))
        {
            return;
        }

        if (wantCompact)
        {
            // 应用资源中后合入的字典优先级高于样式里的同名资源，从而用紧凑值覆盖舒适值。
            _compactDensity = new ResourceInclude(new Uri("avares://AvaloniauiForEasytier/")) { Source = CompactDensitySource };
            application.Resources.MergedDictionaries.Add(_compactDensity);
            return;
        }

        // 切回舒适时移出紧凑字典，密度令牌回落到样式中的默认值。
        application.Resources.MergedDictionaries.Remove(_compactDensity!);
        _compactDensity = null;
    }
}
