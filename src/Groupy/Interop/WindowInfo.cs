using Groupy.Models;

namespace Groupy.Interop;

/// <summary>
/// 一个可见顶层窗口在某一时刻的快照。
/// </summary>
public sealed class WindowInfo
{
    public IntPtr Handle { get; init; }

    public int ProcessId { get; init; }

    public string ProcessName { get; init; } = string.Empty;

    public string ExecutablePath { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string ClassName { get; init; } = string.Empty;

    public string DisplayText => $"{Title}  —  {ProcessName}";

    public WindowEntry ToEntry() => new()
    {
        Handle = Handle.ToInt64(),
        ProcessId = ProcessId,
        ProcessName = ProcessName,
        ExecutablePath = ExecutablePath,
        Title = Title,
        ClassName = ClassName,
    };

    public override string ToString() => DisplayText;
}
