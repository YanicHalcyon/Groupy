using Groupy.Models;

namespace Groupy.Services;

public enum AddResult
{
    Added,
    Duplicate,
    LimitReached,
    Invalid,
}

/// <summary>
/// 活动标签组的纯逻辑管理：增删、标题同步、活动标签跟随、生成持久化快照。
/// 不依赖任何 Win32 调用，可在单元测试中直接实例化。
/// </summary>
public sealed class GroupManager
{
    public const int MaxTabs = 32;

    private readonly AppConfig _config;
    private readonly TabGroup _activeGroup;

    public GroupManager(AppConfig config)
    {
        _config = config ?? new AppConfig();
        _config.Groups ??= new List<TabGroup>();
        foreach (TabGroup group in _config.Groups)
        {
            group.Windows ??= new List<WindowEntry>();
        }

        TabGroup? active = _config.Groups.FirstOrDefault(g => g.Id == _config.ActiveGroupId)
            ?? _config.Groups.FirstOrDefault();
        if (active is null)
        {
            active = new TabGroup();
            _config.Groups.Add(active);
        }

        if (string.IsNullOrWhiteSpace(active.Id))
        {
            active.Id = Guid.NewGuid().ToString("N");
        }

        if (string.IsNullOrWhiteSpace(active.Name))
        {
            active.Name = "默认组";
        }

        _activeGroup = active;
        _config.ActiveGroupId = _activeGroup.Id;
    }

    /// <summary>标签增删、标题或活动状态变化时触发；参数为变化类别提示，UI 可忽略。</summary>
    public event EventHandler? Changed;

    public long ActiveHandle { get; private set; }

    public IReadOnlyList<WindowEntry> Tabs => _activeGroup.Windows;

    public AddResult AddWindow(WindowEntry? entry)
    {
        if (entry is null || entry.Handle == 0 || string.IsNullOrWhiteSpace(entry.ProcessName))
        {
            return AddResult.Invalid;
        }

        if (_activeGroup.Windows.Any(w => w.Handle == entry.Handle))
        {
            return AddResult.Duplicate;
        }

        if (_activeGroup.Windows.Count >= MaxTabs)
        {
            return AddResult.LimitReached;
        }

        _activeGroup.Windows.Add(entry);
        OnChanged();
        return AddResult.Added;
    }

    public bool RemoveWindow(long handle)
    {
        int index = _activeGroup.Windows.FindIndex(w => w.Handle == handle);
        if (index < 0)
        {
            return false;
        }

        _activeGroup.Windows.RemoveAt(index);
        if (ActiveHandle == handle)
        {
            ActiveHandle = 0;
        }

        OnChanged();
        return true;
    }

    public bool Contains(long handle) => _activeGroup.Windows.Any(w => w.Handle == handle);

    /// <summary>把标签移动到新的最终索引（0 到 Count-1），越界时夹到有效范围。</summary>
    public bool ReorderWindow(long handle, int newIndex)
    {
        int oldIndex = _activeGroup.Windows.FindIndex(w => w.Handle == handle);
        if (oldIndex < 0)
        {
            return false;
        }

        int targetIndex = Math.Clamp(newIndex, 0, _activeGroup.Windows.Count - 1);
        if (targetIndex == oldIndex)
        {
            return false;
        }

        WindowEntry entry = _activeGroup.Windows[oldIndex];
        _activeGroup.Windows.RemoveAt(oldIndex);
        _activeGroup.Windows.Insert(targetIndex, entry);
        OnChanged();
        return true;
    }

    /// <summary>移除已销毁/已失效的窗口句柄；没有变化时不触发 Changed。</summary>
    public int RemoveMissingWindows(Func<long, bool> isAlive)
    {
        ArgumentNullException.ThrowIfNull(isAlive);
        int removed = 0;
        bool activeRemoved = false;
        for (int i = _activeGroup.Windows.Count - 1; i >= 0; i--)
        {
            long handle = _activeGroup.Windows[i].Handle;
            if (!isAlive(handle))
            {
                _activeGroup.Windows.RemoveAt(i);
                removed++;
                if (ActiveHandle == handle)
                {
                    activeRemoved = true;
                }
            }
        }

        if (activeRemoved)
        {
            ActiveHandle = 0;
        }

        if (removed > 0)
        {
            OnChanged();
        }

        return removed;
    }

    public bool UpdateTitle(long handle, string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return false;
        }

        WindowEntry? entry = _activeGroup.Windows.FirstOrDefault(w => w.Handle == handle);
        if (entry is null || string.Equals(entry.Title, title, StringComparison.Ordinal))
        {
            return false;
        }

        entry.Title = title;
        OnChanged();
        return true;
    }

    /// <summary>
    /// 活动标签跟随前台窗口；当前台窗口不属于本组（或为 0）时清空高亮。
    /// 返回值表示该窗口是否属于本组。
    /// </summary>
    public bool SetActiveHandle(long handle)
    {
        long next = handle != 0 && Contains(handle) ? handle : 0;
        if (ActiveHandle != next)
        {
            ActiveHandle = next;
            OnChanged();
        }

        return next != 0;
    }

    /// <summary>启动恢复时用匹配到的实时窗口替换活动组内容。</summary>
    public void ReplaceActiveGroupWindows(IEnumerable<WindowEntry> entries)
    {
        _activeGroup.Windows.Clear();
        foreach (WindowEntry entry in entries)
        {
            if (_activeGroup.Windows.Count >= MaxTabs)
            {
                break;
            }

            if (entry.Handle != 0 && _activeGroup.Windows.All(w => w.Handle != entry.Handle))
            {
                _activeGroup.Windows.Add(entry);
            }
        }

        ActiveHandle = 0;
        OnChanged();
    }

    /// <summary>生成只含可序列化字段的持久化快照；BarLeft / BarTop 由调用方填入。</summary>
    public AppConfig ToConfig()
    {
        TabGroup snapshot = _activeGroup.Snapshot();
        return new AppConfig
        {
            Version = _config.Version,
            ActiveGroupId = snapshot.Id,
            Groups = new List<TabGroup> { snapshot },
        };
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
