using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Groupy.Interop;

/// <summary>
/// 枚举并描述普通权限的可见顶层窗口。初版只管理当前权限级别下可访问的窗口。
/// </summary>
public static class WindowEnumerator
{
    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "ForegroundStaging",
        "MultitaskingViewFrame",
    };

    private static readonly Lazy<bool> CurrentProcessElevated = new(IsCurrentProcessElevatedCore);

    public static List<WindowInfo> Enumerate(bool excludeOwnProcess = true)
    {
        var result = new List<WindowInfo>();
        uint ownPid = (uint)Environment.ProcessId;
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            var info = Describe(hwnd, ownPid, excludeOwnProcess);
            if (info is not null)
            {
                result.Add(info);
            }

            return true;
        }, IntPtr.Zero);
        return result;
    }

    public static WindowInfo? Describe(IntPtr hwnd, uint ownPid = 0, bool excludeOwnProcess = true)
    {
        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd) || !NativeMethods.IsWindowVisible(hwnd))
        {
            return null;
        }

        if (ownPid == 0)
        {
            ownPid = (uint)Environment.ProcessId;
        }

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || (excludeOwnProcess && pid == ownPid))
        {
            return null;
        }

        if (NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER) != IntPtr.Zero)
        {
            return null;
        }

        long exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0)
        {
            return null;
        }

        string className = GetClassName(hwnd);
        if (className.Length == 0 || IgnoredClasses.Contains(className))
        {
            return null;
        }

        if (IsCloaked(hwnd))
        {
            return null;
        }

        string title = GetTitle(hwnd).Trim();
        if (title.Length == 0)
        {
            return null;
        }

        if (!TryGetProcessIdentity(pid, out string processName, out string executablePath, out bool targetElevated))
        {
            return null;
        }

        if (targetElevated && !CurrentProcessElevated.Value)
        {
            // 中完整性级别进程无法可靠地查询/控制提升后的窗口，初版直接排除。
            return null;
        }

        return new WindowInfo
        {
            Handle = hwnd,
            ProcessId = (int)pid,
            ProcessName = processName,
            ExecutablePath = executablePath,
            Title = title,
            ClassName = className,
        };
    }

    public static string GetTitle(IntPtr hwnd)
    {
        int length = NativeMethods.GetWindowTextLength(hwnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(length + 1);
        _ = NativeMethods.GetWindowText(hwnd, builder, builder.Capacity);
        return builder.ToString();
    }

    public static string GetClassName(IntPtr hwnd)
    {
        var builder = new StringBuilder(256);
        int length = NativeMethods.GetClassName(hwnd, builder, builder.Capacity);
        return length > 0 ? builder.ToString(0, length) : string.Empty;
    }

    private static bool IsCloaked(IntPtr hwnd)
    {
        try
        {
            int hr = NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int));
            return hr == 0 && cloaked != 0;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
    }

    private static bool TryGetProcessIdentity(uint pid, out string processName, out string executablePath, out bool elevated)
    {
        processName = string.Empty;
        executablePath = string.Empty;
        elevated = false;

        try
        {
            using var process = Process.GetProcessById((int)pid);
            processName = process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }

        IntPtr handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var builder = new StringBuilder(1024);
            uint size = (uint)builder.Capacity;
            if (!NativeMethods.QueryFullProcessImageName(handle, 0, builder, ref size) || size == 0)
            {
                return false;
            }

            executablePath = builder.ToString(0, (int)size);
            elevated = IsTokenElevated(handle);
            return true;
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    private static bool IsTokenElevated(IntPtr processHandle)
    {
        if (!NativeMethods.OpenProcessToken(processHandle, NativeMethods.TOKEN_QUERY, out IntPtr token))
        {
            return false;
        }

        try
        {
            return NativeMethods.GetTokenInformation(token, NativeMethods.TokenElevation, out int elevated, sizeof(int), out _)
                && elevated != 0;
        }
        finally
        {
            NativeMethods.CloseHandle(token);
        }
    }

    private static bool IsCurrentProcessElevatedCore()
    {
        IntPtr handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)Environment.ProcessId);
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            return IsTokenElevated(handle);
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }
}
