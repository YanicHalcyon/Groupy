using Groupy.Interop;
using Groupy.Models;
using Groupy.Services;

int passed = 0;
int failed = 0;

void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

void Run(string name, Action body)
{
    try
    {
        body();
        passed++;
        Console.WriteLine($"PASS  {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"FAIL  {name}: {ex.Message}");
    }
}

const string NotepadPath = @"C:\Windows\System32\notepad.exe";
const string EdgePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";

WindowEntry Entry(
    long handle = 0,
    string proc = "notepad",
    string path = NotepadPath,
    string title = "无标题 - 记事本",
    string cls = "Notepad")
    => new()
    {
        Handle = handle,
        ProcessId = handle == 0 ? 0 : (int)handle + 1000,
        ProcessName = proc,
        ExecutablePath = path,
        Title = title,
        ClassName = cls,
    };

WindowInfo Live(
    long handle,
    string proc = "notepad",
    string path = NotepadPath,
    string title = "无标题 - 记事本",
    string cls = "Notepad")
    => new()
    {
        Handle = new IntPtr(handle),
        ProcessId = (int)handle + 1000,
        ProcessName = proc,
        ExecutablePath = path,
        Title = title,
        ClassName = cls,
    };

string NewTempDir()
{
    string dir = Path.Combine(Path.GetTempPath(), "groupy-tests-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    return dir;
}

void SafeDelete(string dir)
{
    try
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }
    catch (IOException)
    {
        // 测试清理失败不影响结果。
    }
}

Run("ConfigStore: 保存后读取字段一致且不写入运行时 Handle", () =>
{
    string root = NewTempDir();
    try
    {
        string path = Path.Combine(root, "nested", "config.json");
        var store = new ConfigStore(path);
        var config = new AppConfig
        {
            ActiveGroupId = "g1",
            BarLeft = 123.5,
            BarTop = 8,
            Groups =
            {
                new TabGroup
                {
                    Id = "g1",
                    Name = "默认组",
                    Windows = { Entry(4242, title: "文档 - 记事本") },
                },
            },
        };

        store.Save(config);
        string json = File.ReadAllText(path);
        Check(!json.Contains("\"Handle\"", StringComparison.Ordinal), "JSON 不应包含 Handle 字段");
        Check(!json.Contains("\"ProcessId\"", StringComparison.Ordinal), "JSON 不应包含 ProcessId 字段");

        AppConfig loaded = new ConfigStore(path).Load();
        Check(loaded.ActiveGroupId == "g1", "ActiveGroupId 丢失");
        Check(loaded.BarLeft == 123.5 && loaded.BarTop == 8, "标签条位置丢失");
        Check(loaded.Groups.Count == 1 && loaded.Groups[0].Windows.Count == 1, "组或窗口数量不一致");
        WindowEntry loadedEntry = loaded.Groups[0].Windows[0];
        Check(loadedEntry.Handle == 0 && loadedEntry.ProcessId == 0, "运行时字段不应被恢复");
        Check(loadedEntry.Title == "文档 - 记事本", "标题不一致");
        Check(loadedEntry.ExecutablePath == NotepadPath, "可执行路径不一致");
        Check(loadedEntry.ClassName == "Notepad" && loadedEntry.ProcessName == "notepad", "进程/类名不一致");
    }
    finally
    {
        SafeDelete(root);
    }
});

Run("ConfigStore: 缺失、空文件、损坏 JSON、null 集合都能安全回退", () =>
{
    string root = NewTempDir();
    try
    {
        string path = Path.Combine(root, "config.json");
        var store = new ConfigStore(path);

        AppConfig missing = store.Load();
        Check(missing.Groups is not null && missing.Groups.Count == 0, "缺失文件应返回空配置");

        File.WriteAllText(path, string.Empty);
        Check(store.Load().Groups.Count == 0, "空文件应返回空配置");

        File.WriteAllText(path, "{ not valid json !!");
        AppConfig corrupt = store.Load();
        Check(corrupt.Groups is not null && corrupt.Groups.Count == 0, "损坏 JSON 应回退为空配置");

        File.WriteAllText(path, "{\"Groups\":null}");
        Check(store.Load().Groups is not null, "Groups:null 应归一化为空列表");

        File.WriteAllText(path, "{\"ActiveGroupId\":\"g\",\"Groups\":[{\"Id\":\"g\",\"Name\":\"n\",\"Windows\":null}]}");
        AppConfig normalized = store.Load();
        Check(normalized.Groups.Count == 1 && normalized.Groups[0].Windows is not null, "Windows:null 应归一化为空列表");
    }
    finally
    {
        SafeDelete(root);
    }
});

Run("GroupManager: 增删去重、非法输入与上限", () =>
{
    var manager = new GroupManager(new AppConfig());
    int changes = 0;
    manager.Changed += (_, _) => changes++;

    Check(manager.Tabs.Count == 0 && manager.ActiveHandle == 0, "初始应为空");
    Check(manager.AddWindow(null) == AddResult.Invalid, "null 应为 Invalid");
    Check(manager.AddWindow(Entry(handle: 0)) == AddResult.Invalid, "Handle=0 应为 Invalid");

    Check(manager.AddWindow(Entry(handle: 101)) == AddResult.Added, "首次添加应成功");
    Check(changes == 1, "添加应触发一次 Changed");
    Check(manager.AddWindow(Entry(handle: 101, title: "另一个标题")) == AddResult.Duplicate, "同 Handle 应判重");
    Check(changes == 1 && manager.Tabs.Count == 1, "重复添加不应改变状态");

    for (int i = 2; i <= GroupManager.MaxTabs; i++)
    {
        Check(manager.AddWindow(Entry(handle: 100 + i)) == AddResult.Added, $"第 {i} 个标签应添加成功");
    }

    Check(manager.Tabs.Count == GroupManager.MaxTabs, "应达到上限");
    Check(manager.AddWindow(Entry(handle: 9999)) == AddResult.LimitReached, "超限应返回 LimitReached");
    Check(manager.AddWindow(Entry(handle: 101)) == AddResult.Duplicate, "已存在窗口仍应返回 Duplicate");

    Check(manager.RemoveWindow(101), "移除已存在窗口应成功");
    Check(!manager.RemoveWindow(101), "重复移除应返回 false");
    Check(manager.AddWindow(Entry(handle: 9999)) == AddResult.Added, "移除后应可继续添加");
});

Run("GroupManager: 标题同步、活动标签跟随与移除清理", () =>
{
    var manager = new GroupManager(new AppConfig());
    int changes = 0;
    manager.Changed += (_, _) => changes++;

    manager.AddWindow(Entry(handle: 101, title: "旧标题"));
    manager.AddWindow(Entry(handle: 202, title: "文档"));
    Check(manager.ActiveHandle == 0, "添加后不应自动激活");

    Check(manager.SetActiveHandle(202) && manager.ActiveHandle == 202, "组内窗口应可激活");
    int snapshot = changes;
    Check(manager.SetActiveHandle(202) && changes == snapshot, "重复设置同一活动窗口不应触发 Changed");

    Check(!manager.SetActiveHandle(303) && manager.ActiveHandle == 0, "组外窗口应清空活动状态");
    Check(manager.SetActiveHandle(101), "应可重新激活");

    Check(manager.UpdateTitle(101, "新标题"), "标题变化应更新");
    Check(manager.Tabs[0].Title == "新标题", "标题未写入");
    snapshot = changes;
    Check(!manager.UpdateTitle(101, "新标题") && changes == snapshot, "相同标题不应触发 Changed");
    Check(!manager.UpdateTitle(101, "   "), "空白标题应忽略");
    Check(!manager.UpdateTitle(999, "无主窗口"), "组外 Handle 应返回 false");

    Check(manager.Contains(101), "Contains 应命中");
    Check(manager.RemoveWindow(101) && manager.ActiveHandle == 0, "移除活动窗口应清空活动状态");
    Check(!manager.Contains(101), "移除后不应再包含");
});

Run("GroupManager: 恢复、快照与运行时字段隔离", () =>
{
    var manager = new GroupManager(new AppConfig());
    manager.AddWindow(Entry(handle: 101, title: "A"));
    manager.AddWindow(Entry(handle: 202, title: "B"));
    manager.SetActiveHandle(202);

    var restoredEntries = new List<WindowEntry>
    {
        Entry(handle: 505, title: "新 A"),
        Entry(handle: 505, title: "重复句柄"),
        Entry(handle: 606, title: "C"),
    };
    manager.ReplaceActiveGroupWindows(restoredEntries);
    Check(manager.Tabs.Count == 2, "恢复应去重");
    Check(manager.Tabs[0].Handle == 505 && manager.Tabs[1].Handle == 606, "恢复顺序不一致");
    Check(manager.ActiveHandle == 0, "恢复后活动标签应清空");

    manager.UpdateTitle(505, "已更新");
    AppConfig snapshot = manager.ToConfig();
    Check(snapshot.Groups.Count == 1, "初版只输出活动组");
    TabGroup saved = snapshot.Groups[0];
    Check(saved.Id == snapshot.ActiveGroupId, "ActiveGroupId 与快照组不一致");
    Check(saved.Windows.Count == 2, "快照窗口数量不一致");
    Check(saved.Windows[0].Handle == 0 && saved.Windows[0].ProcessId == 0, "快照不应携带运行时字段");
    Check(saved.Windows[0].Title == "已更新", "快照应反映最新标题");

    manager.UpdateTitle(505, "再次更新");
    Check(saved.Windows[0].Title == "已更新", "快照应是独立副本");
});

Run("WindowMatcher: 按保存顺序恢复，标题精确匹配优先，兼容标题变化", () =>
{
    var saved = new List<WindowEntry>
    {
        Entry(proc: "msedge", path: EdgePath, title: "B - Edge", cls: "Chrome_WidgetWin_1"),
        Entry(proc: "msedge", path: EdgePath, title: "A - Edge", cls: "Chrome_WidgetWin_1"),
        Entry(title: "旧标题 - 记事本"),
    };
    var live = new List<WindowInfo>
    {
        Live(303, title: "已修改 - 记事本"),
        Live(202, proc: "msedge", path: EdgePath, title: "A - Edge", cls: "Chrome_WidgetWin_1"),
        Live(101, proc: "msedge", path: EdgePath, title: "B - Edge", cls: "Chrome_WidgetWin_1"),
        Live(404, proc: "calc", path: @"C:\Windows\System32\calc.exe", title: "计算器", cls: "ApplicationFrameWindow"),
    };

    List<WindowEntry> restored = WindowMatcher.Restore(saved, live);
    Check(restored.Count == 3, $"应恢复 3 个，实际 {restored.Count}");
    Check(restored[0].Handle == 101, "第 1 个应按标题落位到 B");
    Check(restored[1].Handle == 202, "第 2 个应按标题落位到 A");
    Check(restored[2].Handle == 303, "第 3 个应按同程序回退匹配");
    Check(restored[2].Title == "已修改 - 记事本", "恢复条目应使用实时标题");
    Check(restored[0].ExecutablePath == EdgePath, "恢复条目应带实时路径");
});

Run("WindowMatcher: 同名多实例按序匹配且不复用同一窗口", () =>
{
    var savedTwo = new List<WindowEntry>
    {
        Entry(title: "相同标题"),
        Entry(title: "相同标题"),
    };
    var liveTwo = new List<WindowInfo>
    {
        Live(12, title: "相同标题"),
        Live(11, title: "相同标题"),
    };
    List<WindowEntry> restored = WindowMatcher.Restore(savedTwo, liveTwo);
    Check(restored.Count == 2 && restored[0].Handle == 12 && restored[1].Handle == 11, "应按实时枚举顺序一一对应");

    var savedOne = new List<WindowEntry> { Entry(title: "相同标题") };
    List<WindowEntry> single = WindowMatcher.Restore(savedOne, liveTwo);
    Check(single.Count == 1, "一个保存记录不应匹配多个实时窗口");

    var savedThree = new List<WindowEntry>
    {
        Entry(title: "相同标题"),
        Entry(title: "相同标题"),
        Entry(title: "相同标题"),
    };
    Check(WindowMatcher.Restore(savedThree, liveTwo).Count == 2, "实时窗口不足时多出的记录应丢弃");
});

Run("WindowMatcher: 进程不存在或完全不匹配时丢弃", () =>
{
    var saved = new List<WindowEntry>
    {
        Entry(proc: "notepad", path: NotepadPath, title: "记事本"),
        Entry(proc: "missingapp", path: @"C:\missing\missingapp.exe", title: "失踪", cls: "Missing"),
    };
    var live = new List<WindowInfo>
    {
        Live(77, proc: "chrome", path: @"C:\Program Files\Google\Chrome\Application\chrome.exe", title: "记事本", cls: "Chrome_WidgetWin_1"),
    };
    Check(WindowMatcher.Restore(saved, live).Count == 0, "不同进程即使标题相同也不应匹配");
    Check(WindowMatcher.Score(saved[0], live[0]) == 0, "不同进程得分应为 0");
});

Run("WindowMatcher: 路径缺失时回退到进程名 + 类名匹配，且路径大小写不敏感", () =>
{
    var saved = Entry(proc: "notepad", path: string.Empty, title: "旧", cls: "Notepad");
    WindowInfo live = Live(88, proc: "notepad", path: @"C:\WINDOWS\system32\NOTEPAD.EXE", title: "新", cls: "Notepad");
    Check(WindowMatcher.Score(saved, live) > 0, "进程名与类名一致应可匹配");
    List<WindowEntry> restored = WindowMatcher.Restore(new List<WindowEntry> { saved }, new List<WindowInfo> { live });
    Check(restored.Count == 1 && restored[0].Handle == 88, "回退匹配应恢复成功");

    var savedUpper = Entry(proc: "notepad", path: NotepadPath.ToUpperInvariant(), title: "x", cls: "Notepad");
    WindowInfo liveLower = Live(89, proc: "notepad", path: NotepadPath.ToLowerInvariant(), title: "y", cls: "Notepad");
    Check(WindowMatcher.Score(savedUpper, liveLower) >= 30, "路径比较应大小写不敏感");
});

Console.WriteLine();
Console.WriteLine($"总计: {passed} 通过, {failed} 失败");
return failed == 0 ? 0 : 1;
