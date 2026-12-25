using System;
using System.IO;
using System.Text;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 管理登录系统后自动启动控制台的开关，平台差异隔离在本类中。
/// Windows 在当前用户的启动文件夹写入指向主程序的 Internet 快捷方式，Linux 在用户 autostart 目录写入 Desktop Entry 文件；
/// 两者都是纯文本文件，不依赖注册表、COM 或 Shell 命令，保持 Native AOT 兼容。
/// </summary>
public static class LaunchAtLoginService
{
    /// <summary>启动项文件名（不含扩展名），固定用于识别本应用创建的启动项。</summary>
    private const string EntryFileName = "EasyTierDesktop";

    /// <summary>获取当前平台是否支持开机启动设置。</summary>
    public static bool IsSupported => OperatingSystem.IsWindows() || OperatingSystem.IsLinux();

    /// <summary>获取启动项文件的完整路径。</summary>
    private static string EntryPath => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), EntryFileName + ".url")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart", EntryFileName + ".desktop");

    /// <summary>
    /// 读取当前是否已启用开机启动；以启动项文件是否存在为准。
    /// </summary>
    /// <returns>是否启用，类型为 bool；平台不支持或路径无法访问时返回 false。</returns>
    public static bool IsEnabled()
    {
        if (!IsSupported)
        {
            return false;
        }

        try
        {
            return File.Exists(EntryPath);
        }
        catch (Exception)
        {
            // 路径解析失败视为未启用，调用方仍然可以尝试写入。
            return false;
        }
    }

    /// <summary>
    /// 设置登录系统后是否自动启动控制台。
    /// </summary>
    /// <param name="enabled">是否启用开机启动，类型为 bool；true 时写入启动项，false 时删除启动项，必填。</param>
    /// <exception cref="NotSupportedException">当前平台不支持开机启动时抛出。</exception>
    /// <exception cref="InvalidOperationException">无法确定主程序路径时抛出。</exception>
    /// <exception cref="IOException">启动项文件写入或删除失败时抛出。</exception>
    /// <exception cref="UnauthorizedAccessException">没有启动目录的写入权限时抛出。</exception>
    public static void SetEnabled(bool enabled)
    {
        if (!IsSupported)
        {
            throw new NotSupportedException("当前系统不支持开机启动设置。");
        }

        var entryPath = EntryPath;

        // 关闭时删除启动项；文件不存在视为已经关闭。
        if (!enabled)
        {
            if (File.Exists(entryPath))
            {
                File.Delete(entryPath);
            }

            return;
        }

        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            throw new InvalidOperationException("无法确定当前主程序路径，不能写入开机启动项。");
        }

        // 启动目录在首次使用前可能不存在，写入前先确保存在。
        Directory.CreateDirectory(Path.GetDirectoryName(entryPath)!);
        var content = OperatingSystem.IsWindows()
            ? BuildWindowsShortcut(executablePath)
            : BuildLinuxDesktopEntry(executablePath);
        File.WriteAllText(entryPath, content, new UTF8Encoding(false));
    }

    /// <summary>
    /// 生成 Windows 启动文件夹使用的 Internet 快捷方式内容。
    /// </summary>
    /// <param name="executablePath">主程序完整路径，类型为字符串，取值为已存在的可执行文件绝对路径，必填。</param>
    /// <returns>快捷方式文件内容，类型为字符串。</returns>
    private static string BuildWindowsShortcut(string executablePath)
    {
        // URL 字段使用 file:/// 形式并由 Uri 负责转义空格等字符；图标字段直接使用本地路径以便在启动文件夹中显示图标。
        var builder = new StringBuilder();
        builder.AppendLine("[InternetShortcut]");
        builder.AppendLine($"URL={new Uri(executablePath).AbsoluteUri}");
        builder.AppendLine($"IconFile={executablePath}");
        builder.AppendLine("IconIndex=0");
        return builder.ToString();
    }

    /// <summary>
    /// 生成 Linux 用户 autostart 目录使用的 Desktop Entry 内容。
    /// </summary>
    /// <param name="executablePath">主程序完整路径，类型为字符串，取值为已存在的可执行文件绝对路径，必填。</param>
    /// <returns>Desktop Entry 文件内容，类型为字符串。</returns>
    private static string BuildLinuxDesktopEntry(string executablePath)
    {
        var builder = new StringBuilder();
        builder.AppendLine("[Desktop Entry]");
        builder.AppendLine("Type=Application");
        builder.AppendLine("Name=EasyTier 桌面控制台");
        builder.AppendLine($"Exec=\"{EscapeDesktopExec(executablePath)}\"");
        builder.AppendLine("Terminal=false");
        builder.AppendLine("X-GNOME-Autostart-enabled=true");
        return builder.ToString();
    }

    /// <summary>
    /// 按 Desktop Entry 规范转义 Exec 字段中双引号内的特殊字符。
    /// </summary>
    /// <param name="value">待转义路径，类型为字符串，取值为任意文本，必填。</param>
    /// <returns>转义后的路径，类型为字符串。</returns>
    private static string EscapeDesktopExec(string value)
    {
        // 双引号内需要转义反斜杠、双引号、反引号和美元符号，百分号按规范写成两个以避免被当作字段代码。
        return value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("`", "\\`", StringComparison.Ordinal)
            .Replace("$", "\\$", StringComparison.Ordinal)
            .Replace("%", "%%", StringComparison.Ordinal);
    }
}
