using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace CDiezMusic.Wpf.Helpers;

/// <summary>
/// WPF windows with WindowStyle=None maximize to the whole monitor by default, which covers
/// the taskbar. Handle WM_GETMINMAXINFO so a borderless window maximizes to the monitor's
/// work area instead — matching the behaviour of a normal bordered window on every monitor,
/// including multi-monitor setups, DPI changes and auto-hide taskbars.
/// </summary>
internal static class WindowMaximizeFix
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const uint MonitorDefaultToNearest = 0x00000002;

    private static HwndSource? _source;
    private static Window? _window;
    private static HwndSourceHook? _hook;

    public static void Attach(Window window)
    {
        _window = window;
        window.SourceInitialized += OnSourceInitialized;
        window.Closed += OnClosed;
    }

    private static void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (sender is not Window window) return;
        var helper = new WindowInteropHelper(window);
        var handle = helper.Handle;
        if (handle == IntPtr.Zero) return;
        _source = HwndSource.FromHwnd(handle);
        if (_source is null) return;
        _hook = WndProc;
        _source.AddHook(_hook);
    }

    private static void OnClosed(object? sender, EventArgs e)
    {
        if (_source is not null && _hook is not null)
        {
            try { _source.RemoveHook(_hook); } catch { }
        }
        _hook = null;
        _source = null;
        _window = null;
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmGetMinMaxInfo || lParam == IntPtr.Zero) return IntPtr.Zero;

        try
        {
            var mmi = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor != IntPtr.Zero)
            {
                var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfo(monitor, ref info))
                {
                    var work = info.rcWork;
                    var screen = info.rcMonitor;
                    var width = Math.Max(1, work.Right - work.Left);
                    var height = Math.Max(1, work.Bottom - work.Top);

                    // These values are monitor-relative physical pixels, exactly what
                    // DefWindowProc expects for a per-monitor-DPI-aware window.
                    mmi.ptMaxPosition.X = work.Left - screen.Left;
                    mmi.ptMaxPosition.Y = work.Top - screen.Top;
                    mmi.ptMaxSize.X = width;
                    mmi.ptMaxSize.Y = height;
                    mmi.ptMaxTrackSize.X = width;
                    mmi.ptMaxTrackSize.Y = height;
                    Marshal.StructureToPtr(mmi, lParam, fDeleteOld: true);
                    handled = true;
                }
            }
        }
        catch
        {
            // Never let a maximize calculation break the window; fall back to default WPF behaviour.
        }
        return IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public Point ptReserved;
        public Point ptMaxSize;
        public Point ptMaxPosition;
        public Point ptMinTrackSize;
        public Point ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public Rect rcMonitor;
        public Rect rcWork;
        public uint dwFlags;
    }
}
