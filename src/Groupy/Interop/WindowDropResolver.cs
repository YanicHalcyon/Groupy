using System.Runtime.InteropServices;

namespace Groupy.Interop;

/// <summary>屏幕像素坐标下的窗口外框矩形。</summary>
public readonly record struct WindowBounds(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;

    public int Height => Bottom - Top;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;

    public bool SameSize(WindowBounds other, int tolerance = 2)
        => Math.Abs(Width - other.Width) <= tolerance && Math.Abs(Height - other.Height) <= tolerance;

    public bool ApproximatelyEquals(WindowBounds other, int tolerance = 2)
        => Math.Abs(Left - other.Left) <= tolerance
            && Math.Abs(Top - other.Top) <= tolerance
            && Math.Abs(Right - other.Right) <= tolerance
            && Math.Abs(Bottom - other.Bottom) <= tolerance;
}

/// <summary>
/// 解析标题栏拖动结束时的放置窗口。被拖窗口会跟随光标，因此按 Z 序查找光标下除被拖窗口外的第一条可见顶层窗口；
/// 若该窗口不满足分组条件（无标题、工具窗口、管理员权限窗口等），直接视为不可放置，不再穿透到更下层窗口。
/// </summary>
public static class WindowDropResolver
{
    private static readonly HashSet<string> BlockingShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "ForegroundStaging",
        "MultitaskingViewFrame",
    };

    public static WindowBounds? TryGetBounds(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
        {
            return null;
        }

        int hr = NativeMethods.DwmGetWindowAttribute(
            hwnd,
            NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS,
            out NativeMethods.RECT rect,
            Marshal.SizeOf<NativeMethods.RECT>());
        if (hr != 0 || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
        {
            if (!NativeMethods.GetWindowRect(hwnd, out rect))
            {
                return null;
            }
        }

        var bounds = new WindowBounds(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return bounds.Width > 0 && bounds.Height > 0 ? bounds : null;
    }

    public static bool TryGetCursorPosition(out int x, out int y)
    {
        if (NativeMethods.GetCursorPos(out NativeMethods.POINT point))
        {
            x = point.X;
            y = point.Y;
            return true;
        }

        x = 0;
        y = 0;
        return false;
    }

    public static WindowInfo? FindDropTarget(IntPtr sourceHandle, int screenX, int screenY)
    {
        if (sourceHandle == IntPtr.Zero)
        {
            return null;
        }

        uint ownPid = (uint)Environment.ProcessId;
        WindowInfo? target = null;
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (hwnd == sourceHandle || !NativeMethods.IsWindowVisible(hwnd))
            {
                return true;
            }

            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == ownPid)
            {
                return true;
            }

            WindowBounds? bounds = TryGetBounds(hwnd);
            if (bounds is null || !bounds.Value.Contains(screenX, screenY))
            {
                return true;
            }

            string className = WindowEnumerator.GetClassName(hwnd);
            if (BlockingShellClasses.Contains(className))
            {
                return false;
            }

            // 光标下第一层可见窗口决定是否可放置；不满足条件时不继续穿透到更下层窗口。
            target = WindowEnumerator.Describe(hwnd, ownPid, excludeOwnProcess: true);
            return false;
        }, IntPtr.Zero);
        return target;
    }
}
