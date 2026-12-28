using Avalonia.Controls;
using AvaloniauiForEasytier.Services;
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AvaloniauiForEasytier.Platform;

/// <summary>
/// Windows 下无边框窗口的专项处理：无边框窗口被系统当作弹出式窗口，最大化时会覆盖任务栏，拖拽缩放也不受最小尺寸约束；
/// 通过 WM_GETMINMAXINFO 把最大化区域限制为显示器工作区，并按窗口最小尺寸限制缩放下限。
/// </summary>
[SupportedOSPlatform("windows")]
internal static class BorderlessWindowWindows
{
    /// <summary>WM_GETMINMAXINFO 消息编号。</summary>
    private const uint WmGetMinMaxInfo = 0x0024;

    /// <summary>MonitorFromWindow 的标志：取离窗口最近的显示器。</summary>
    private const uint MonitorDefaultToNearest = 2;

    /// <summary>已注册的窗口过程钩子，保持委托存活避免被垃圾回收。</summary>
    private static readonly ConditionalWeakTable<TopLevel, Win32Properties.CustomWndProcHookCallback> Hooks = new();

    /// <summary>
    /// 为无边框窗口注册窗口过程钩子，使其最大化时只占显示器工作区，并遵守最小尺寸。
    /// </summary>
    /// <param name="window">目标窗口，类型为 Window，不可为空，必填。</param>
    public static void LimitMaximizeToWorkArea(Window window)
    {
        // 保留系统装饰的窗口由系统处理，无需干预。
        if (window.WindowDecorations != WindowDecorations.None || Hooks.TryGetValue(window, out _))
        {
            return;
        }

        Win32Properties.CustomWndProcHookCallback callback = (hWnd, msg, wParam, lParam, ref handled) =>
        {
            try
            {
                return OnWindowProc(window, hWnd, msg, lParam, ref handled);
            }
            catch (Exception exception)
            {
                // 窗口过程回调里抛出的异常会直接终止进程，这里只记录日志并交回默认处理。
                ApplicationLogging.GetLogger(nameof(BorderlessWindowWindows)).Error(exception, "处理无边框窗口尺寸消息失败");
                return IntPtr.Zero;
            }
        };
        Hooks.Add(window, callback);
        Win32Properties.AddWndProcHookCallback(window, callback);
    }

    /// <summary>
    /// 处理 WM_GETMINMAXINFO：按窗口所在显示器的工作区填写最大化位置与尺寸，并按最小尺寸填写缩放下限。
    /// </summary>
    /// <param name="window">目标窗口，类型为 Window，不可为空，必填。</param>
    /// <param name="hWnd">窗口句柄，类型为 IntPtr，不可为空，必填。</param>
    /// <param name="msg">消息编号，类型为 uint，必填。</param>
    /// <param name="lParam">指向 MINMAXINFO 的指针，类型为 IntPtr，不可为空，必填。</param>
    /// <param name="handled">是否已处理该消息，类型为 bool 的引用，必填。</param>
    /// <returns>消息处理结果，类型为 IntPtr；本消息返回零。</returns>
    private static IntPtr OnWindowProc(Window window, IntPtr hWnd, uint msg, IntPtr lParam, ref bool handled)
    {
        if (msg != WmGetMinMaxInfo)
        {
            return IntPtr.Zero;
        }

        var monitor = MonitorFromWindow(hWnd, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var monitorInfo = new NativeMonitorInfo { Size = (uint)Marshal.SizeOf<NativeMonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo))
        {
            return IntPtr.Zero;
        }

        var info = Marshal.PtrToStructure<NativeMinMaxInfo>(lParam);

        // 最大化位置以显示器左上角为原点，尺寸取工作区，避免盖住任务栏。
        info.MaxPosition.X = monitorInfo.Work.Left - monitorInfo.Monitor.Left;
        info.MaxPosition.Y = monitorInfo.Work.Top - monitorInfo.Monitor.Top;
        info.MaxSize.X = monitorInfo.Work.Right - monitorInfo.Work.Left;
        info.MaxSize.Y = monitorInfo.Work.Bottom - monitorInfo.Work.Top;

        // 拖拽缩放的下限取窗口最小尺寸与系统默认下限中的较大者；最小尺寸以 DIP 给出，按渲染缩放换算为像素。
        var scaling = window.RenderScaling;
        if (window.MinWidth > 0)
        {
            info.MinTrackSize.X = Math.Max(info.MinTrackSize.X, (int)Math.Ceiling(window.MinWidth * scaling));
        }

        if (window.MinHeight > 0)
        {
            info.MinTrackSize.Y = Math.Max(info.MinTrackSize.Y, (int)Math.Ceiling(window.MinHeight * scaling));
        }

        Marshal.StructureToPtr(info, lParam, false);
        handled = true;
        return IntPtr.Zero;
    }

    /// <summary>Win32 POINT：整数坐标。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    /// <summary>Win32 RECT：整数矩形。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>Win32 MINMAXINFO：窗口最大化位置尺寸与拖拽缩放上下限。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    /// <summary>Win32 MONITORINFO：显示器整体区域与工作区。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMonitorInfo
    {
        public uint Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    /// <summary>取离指定窗口最近的显示器句柄。</summary>
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

    /// <summary>读取显示器信息；user32 只导出带字符集后缀的 GetMonitorInfoW。</summary>
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref NativeMonitorInfo monitorInfo);
}
