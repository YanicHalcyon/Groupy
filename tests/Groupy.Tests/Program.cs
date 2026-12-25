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

Run("AppSettings: 默认值与范围归一化", () =>
{
    var defaults = new AppSettings();
    Check(defaults.BarWidth == 720, "默认标签条宽度应为 720");
    Check(defaults.Topmost, "默认应置顶");
    Check(defaults.Opacity == 1.0, "默认不透明度应为 1.0");
    Check(defaults.TabMaxWidth == 180, "默认标签最大宽度应为 180");
    Check(defaults.ShowBarOnStartup, "默认启动时应显示标签条");
    Check(defaults.GroupModifier == "ctrl", "默认成组按键应为 ctrl");

    var clamped = new AppSettings { BarWidth = 5000, Opacity = 0.1, TabMaxWidth = 10 };
    clamped.Normalize();
    Check(clamped.BarWidth == 1920, "过大的宽度应限制到 1920");
    Check(clamped.Opacity == 0.5, "过小的不透明度应限制到 0.5");
    Check(clamped.TabMaxWidth == 80, "过小的标签最大宽度应限制到 80");

    var invalid = new AppSettings
    {
        BarWidth = double.NaN,
        Opacity = double.PositiveInfinity,
        TabMaxWidth = 0,
    };
    invalid.Normalize();
    Check(invalid.BarWidth == 720 && invalid.Opacity == 1.0 && invalid.TabMaxWidth == 180, "非法数值应回退默认值");
    Check(invalid.GroupModifier == "ctrl", "默认成组按键应保持 ctrl");

    Check(AppSettings.NormalizeGroupModifier(" ALT ") == "alt", "成组按键应忽略大小写和空白");
    Check(AppSettings.NormalizeGroupModifier("Shift") == "shift", "成组按键应支持 Shift");
    Check(AppSettings.NormalizeGroupModifier("win") == "ctrl", "不支持的成组按键应回退 Ctrl");
    Check(AppSettings.NormalizeGroupModifier(null) == "ctrl", "空成组按键应回退 Ctrl");
});

Run("ConfigStore: 默认路径为 exe 同目录 config.toml，旧路径仅用于迁移", () =>
{
    string expected = Path.Combine(AppContext.BaseDirectory, "config.toml");
    var store = new ConfigStore();
    Check(store.FilePath == expected, $"默认配置路径应为 {expected}，实际 {store.FilePath}");
    string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    Check(!store.FilePath.StartsWith(appData, StringComparison.OrdinalIgnoreCase), "默认配置不应位于用户 AppData 目录");
    Check(
        store.LegacyJsonPath.EndsWith(Path.Combine("Groupy", "config.json"), StringComparison.OrdinalIgnoreCase),
        "旧配置路径应指向 AppData\\Groupy\\config.json");
});

Run("ConfigStore: TOML 保存后读取字段一致且不写入运行时 Handle", () =>
{
    string root = NewTempDir();
    try
    {
        string path = Path.Combine(root, "app", "config.toml");
        string legacyPath = Path.Combine(root, "missing-legacy.json");
        var store = new ConfigStore(path, legacyPath);
        var config = new AppConfig
        {
            ActiveGroupId = "g1",
            BarLeft = 123.5,
            BarTop = 8,
            BarWidth = 960,
            Topmost = false,
            Opacity = 0.8,
            TabMaxWidth = 220,
            ShowBarOnStartup = false,
            GroupModifier = "shift",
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
        string toml = File.ReadAllText(path);
        Check(toml.Contains("[[groups]]", StringComparison.Ordinal), "TOML 应包含 [[groups]] 表数组");
        Check(toml.Contains("[[groups.windows]]", StringComparison.Ordinal), "TOML 应包含 [[groups.windows]] 嵌套表数组");
        Check(!toml.Contains("Handle", StringComparison.Ordinal), "TOML 不应包含 Handle 字段");
        Check(!toml.Contains("ProcessId", StringComparison.Ordinal), "TOML 不应包含 ProcessId 字段");

        AppConfig loaded = new ConfigStore(path, legacyPath).Load();
        Check(loaded.ActiveGroupId == "g1", "ActiveGroupId 丢失");
        Check(loaded.BarLeft == 123.5 && loaded.BarTop == 8, "标签条位置丢失");
        Check(loaded.BarWidth == 960, "标签条宽度丢失");
        Check(!loaded.Topmost, "置顶开关丢失");
        Check(loaded.Opacity == 0.8, "不透明度丢失");
        Check(loaded.TabMaxWidth == 220, "标签最大宽度丢失");
        Check(!loaded.ShowBarOnStartup, "启动时显示标签条开关丢失");
        Check(loaded.GroupModifier == "shift", "成组按键丢失");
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

Run("ConfigStore: 缺失、空文件、损坏 TOML 与非法值安全回退或归一化", () =>
{
    string root = NewTempDir();
    try
    {
        string path = Path.Combine(root, "config.toml");
        string legacyPath = Path.Combine(root, "no-legacy.json");
        var store = new ConfigStore(path, legacyPath);

        void CheckDefaults(AppConfig config, string context)
        {
            Check(config.Groups is not null && config.Groups.Count == 0, $"{context}: Groups 应为空");
            Check(config.BarWidth == 720 && config.Topmost && config.Opacity == 1.0, $"{context}: 外观设置应回退默认值");
            Check(config.TabMaxWidth == 180 && config.ShowBarOnStartup, $"{context}: 其余设置应回退默认值");
            Check(config.GroupModifier == "ctrl", $"{context}: 成组按键应回退 ctrl");
        }

        CheckDefaults(store.Load(), "缺失文件");

        File.WriteAllText(path, string.Empty);
        CheckDefaults(store.Load(), "空文件");

        File.WriteAllText(path, "this is not = [valid toml");
        CheckDefaults(store.Load(), "损坏 TOML");

        File.WriteAllText(path, "bar_width = \"oops\"\nopacity = true\n");
        CheckDefaults(store.Load(), "字段类型非法");

        File.WriteAllText(path, "bar_width = 50\nopacity = 2.0\ntab_max_width = 5\n");
        AppConfig clamped = store.Load();
        Check(clamped.BarWidth == 360, "过小宽度应夹到 360");
        Check(clamped.Opacity == 1.0, "过大不透明度应夹到 1.0");
        Check(clamped.TabMaxWidth == 80, "过小标签最大宽度应夹到 80");

        File.WriteAllText(path, "bar_width = -10\nopacity = 0\ntab_max_width = 9999\n");
        AppConfig normalized = store.Load();
        Check(normalized.BarWidth == 720, "非正宽度应回退默认 720");
        Check(normalized.Opacity == 1.0, "零不透明度应回退默认 1.0");
        Check(normalized.TabMaxWidth == 320, "过大标签最大宽度应夹到 320");

        File.WriteAllText(path, "group_modifier = \"win\"\n");
        Check(store.Load().GroupModifier == "ctrl", "非法成组按键应回退 ctrl");

        File.WriteAllText(path, "group_modifier = \"ALT\"\n");
        Check(store.Load().GroupModifier == "alt", "成组按键应归一化为小写");
    }
    finally
    {
        SafeDelete(root);
    }
});

Run("ConfigStore: 旧 config.json 仅在 config.toml 缺失时一次性导入", () =>
{
    string root = NewTempDir();
    try
    {
        string path = Path.Combine(root, "app", "config.toml");
        string legacyPath = Path.Combine(root, "legacy", "config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
        string legacyJson = """
        {
          "Version": 1,
          "ActiveGroupId": "legacy-group",
          "BarLeft": 111,
          "BarTop": 22,
          "Groups": [
            {
              "Id": "legacy-group",
              "Name": "旧组",
              "Windows": [
                {
                  "ProcessName": "notepad",
                  "ExecutablePath": "C:\\Windows\\System32\\notepad.exe",
                  "Title": "旧标题 - 记事本",
                  "ClassName": "Notepad"
                }
              ]
            }
          ]
        }
        """;
        File.WriteAllText(legacyPath, legacyJson);

        var store = new ConfigStore(path, legacyPath);
        AppConfig migrated = store.Load();
        Check(File.Exists(path), "迁移后应生成 config.toml");
        Check(File.Exists(legacyPath), "旧 config.json 应保留不删");
        Check(migrated.ActiveGroupId == "legacy-group", "迁移后 ActiveGroupId 不一致");
        Check(migrated.BarLeft == 111 && migrated.BarTop == 22, "迁移后标签条位置不一致");
        Check(migrated.BarWidth == 720 && migrated.Topmost && migrated.Opacity == 1.0, "旧配置应补全默认设置");
        Check(migrated.Groups.Count == 1 && migrated.Groups[0].Windows.Count == 1, "迁移后组或窗口丢失");
        Check(migrated.Groups[0].Windows[0].Title == "旧标题 - 记事本", "迁移后窗口标题不一致");
        Check(migrated.Groups[0].Windows[0].Handle == 0, "迁移后不应对应运行时句柄");

        migrated.ApplySettings(new AppSettings { BarWidth = 1000 });
        store.Save(migrated);
        File.WriteAllText(legacyPath, legacyJson.Replace("legacy-group", "changed-legacy").Replace("111", "999"));
        AppConfig second = new ConfigStore(path, legacyPath).Load();
        Check(second.ActiveGroupId == "legacy-group" && second.BarWidth == 1000, "已有 config.toml 时不应再次读取旧 JSON");

        File.Delete(path);
        File.WriteAllText(legacyPath, "{ broken legacy json");
        AppConfig fallback = new ConfigStore(path, legacyPath).Load();
        Check(fallback.Groups.Count == 0 && !File.Exists(path), "损坏的旧 JSON 应回退空配置且不生成 config.toml");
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

Run("GroupManager: 标签重排保持活动标签与持久化顺序", () =>
{
    var manager = new GroupManager(new AppConfig());
    manager.AddWindow(Entry(handle: 101, title: "A"));
    manager.AddWindow(Entry(handle: 202, title: "B"));
    manager.AddWindow(Entry(handle: 303, title: "C"));
    manager.AddWindow(Entry(handle: 404, title: "D"));
    Check(manager.SetActiveHandle(303), "应能激活 C");

    int changes = 0;
    manager.Changed += (_, _) => changes++;

    Check(manager.ReorderWindow(101, 2), "A 后移到索引 2 应成功");
    Check(string.Join(",", manager.Tabs.Select(t => t.Handle)) == "202,303,101,404", "A 后移顺序错误");
    Check(manager.ActiveHandle == 303 && changes == 1, "重排后活动标签应保持且触发一次 Changed");

    Check(!manager.ReorderWindow(101, 2), "移动到当前索引应返回 false 且不触发 Changed");
    Check(changes == 1, "无变化重排不应触发 Changed");

    Check(manager.ReorderWindow(404, 0), "D 前移到索引 0 应成功");
    Check(string.Join(",", manager.Tabs.Select(t => t.Handle)) == "404,202,303,101", "D 前移顺序错误");

    Check(manager.ReorderWindow(404, 999), "越界大索引应夹到末尾");
    Check(string.Join(",", manager.Tabs.Select(t => t.Handle)) == "202,303,101,404", "越界大索引结果错误");
    Check(manager.ReorderWindow(404, -5), "越界负索引应夹到开头");
    Check(string.Join(",", manager.Tabs.Select(t => t.Handle)) == "404,202,303,101", "越界负索引结果错误");
    Check(!manager.ReorderWindow(999, 0), "不存在的句柄应返回 false");
    Check(manager.ActiveHandle == 303, "重排不应改变活动标签");

    AppConfig snapshot = manager.ToConfig();
    Check(
        string.Join(",", snapshot.Groups[0].Windows.Select(w => w.Title)) == "D,B,C,A",
        "快照应按重排后的标签顺序输出");
});

Run("GroupManager: 清理失效窗口句柄并更新活动态", () =>
{
    var manager = new GroupManager(new AppConfig());
    manager.AddWindow(Entry(handle: 101, title: "A"));
    manager.AddWindow(Entry(handle: 202, title: "B"));
    manager.AddWindow(Entry(handle: 303, title: "C"));
    manager.SetActiveHandle(202);

    int changes = 0;
    manager.Changed += (_, _) => changes++;

    int removed = manager.RemoveMissingWindows(h => h == 101 || h == 303);
    Check(removed == 1, "应只移除失效的 B");
    Check(string.Join(",", manager.Tabs.Select(t => t.Handle)) == "101,303", "清理后顺序错误");
    Check(manager.ActiveHandle == 0, "活动标签被清理后应清空");
    Check(changes == 1, "清理应触发一次 Changed");

    Check(manager.RemoveMissingWindows(h => true) == 0 && changes == 1, "全部存活时不应触发 Changed");

    manager.SetActiveHandle(303);
    changes = 0;
    removed = manager.RemoveMissingWindows(h => false);
    Check(removed == 2 && manager.Tabs.Count == 0 && manager.ActiveHandle == 0, "全部失效时应清空组与活动态");
    Check(changes == 1, "第二次清理应触发一次 Changed");
});

Run("WindowBounds: 包含、尺寸相同与位置近似判断", () =>
{
    var bounds = new WindowBounds(10, 20, 110, 80);
    Check(bounds.Width == 100 && bounds.Height == 60, "宽高计算错误");
    Check(bounds.Contains(10, 20) && bounds.Contains(109, 79), "边界内应包含");
    Check(!bounds.Contains(110, 79) && !bounds.Contains(10, 80), "右下边界应为开区间");
    Check(bounds.SameSize(new WindowBounds(200, 300, 301, 359)), "容差内尺寸应视为相同");
    Check(!bounds.SameSize(new WindowBounds(200, 300, 102, 362)), "尺寸差异应能识别");
    Check(bounds.ApproximatelyEquals(new WindowBounds(12, 18, 112, 82)), "容差内位置应视为近似相等");
    Check(!bounds.ApproximatelyEquals(new WindowBounds(20, 20, 120, 80)), "位置变化应能识别");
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
