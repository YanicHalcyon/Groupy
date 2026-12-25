namespace Groupy.Interop;

/// <summary>
/// 基于 SetWinEventHook（进程外）的前台窗口、标题变化、窗口销毁监听，不需要向目标进程注入代码。
/// 回调在安装钩子的 UI 线程上触发。
/// </summary>
public sealed class WindowEventWatcher : IDisposable
{
    private readonly NativeMethods.WinEventDelegate _callback;
    private readonly List<IntPtr> _hooks = new();
    private bool _disposed;

    public event Action<IntPtr>? ForegroundChanged;

    public event Action<IntPtr>? MoveSizeStarted;

    public event Action<IntPtr>? MoveSizeEnded;

    public event Action<IntPtr, string>? TitleChanged;

    public event Action<IntPtr>? WindowDestroyed;

    public WindowEventWatcher()
    {
        _callback = OnWinEvent;
        Hook(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND);
        Hook(NativeMethods.EVENT_SYSTEM_MOVESIZESTART, NativeMethods.EVENT_SYSTEM_MOVESIZEEND);
        Hook(NativeMethods.EVENT_OBJECT_NAMECHANGE, NativeMethods.EVENT_OBJECT_NAMECHANGE);
        Hook(NativeMethods.EVENT_OBJECT_DESTROY, NativeMethods.EVENT_OBJECT_DESTROY);
    }

    private void Hook(uint eventMin, uint eventMax)
    {
        IntPtr hook = NativeMethods.SetWinEventHook(
            eventMin,
            eventMax,
            IntPtr.Zero,
            _callback,
            0,
            0,
            NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);
        if (hook != IntPtr.Zero)
        {
            _hooks.Add(hook);
        }
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (_disposed || hwnd == IntPtr.Zero)
        {
            return;
        }

        if (eventType == NativeMethods.EVENT_SYSTEM_FOREGROUND)
        {
            ForegroundChanged?.Invoke(hwnd);
            return;
        }

        if (eventType == NativeMethods.EVENT_SYSTEM_MOVESIZESTART)
        {
            MoveSizeStarted?.Invoke(hwnd);
            return;
        }

        if (eventType == NativeMethods.EVENT_SYSTEM_MOVESIZEEND)
        {
            MoveSizeEnded?.Invoke(hwnd);
            return;
        }

        if (idObject != NativeMethods.OBJID_WINDOW || idChild != 0)
        {
            return;
        }

        if (eventType == NativeMethods.EVENT_OBJECT_NAMECHANGE)
        {
            TitleChanged?.Invoke(hwnd, WindowEnumerator.GetTitle(hwnd));
        }
        else if (eventType == NativeMethods.EVENT_OBJECT_DESTROY)
        {
            WindowDestroyed?.Invoke(hwnd);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (IntPtr hook in _hooks)
        {
            NativeMethods.UnhookWinEvent(hook);
        }

        _hooks.Clear();
    }
}
