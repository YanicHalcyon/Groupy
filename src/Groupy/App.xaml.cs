using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Groupy.Interop;
using Groupy.Models;
using Groupy.Services;
using Groupy.UI;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Groupy;

public partial class App : System.Windows.Application
{
    private const int HotkeyId = 0x4759;

    private readonly ConfigStore _store = new();
    private AppSettings _settings = new();
    private GroupManager _manager = null!;
    private WindowEventWatcher? _watcher;
    private TabBarWindow? _bar;
    private Forms.NotifyIcon? _tray;
    private IntPtr _hotkeyHwnd;
    private bool _hotkeyRegistered;
    private bool _isExiting;
    private IntPtr _moveSourceHwnd;
    private WindowBounds? _moveStartBounds;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppConfig config = _store.Load();
        _settings = config.GetSettings();
        _manager = new GroupManager(config);

        if (_manager.Tabs.Count > 0)
        {
            List<WindowInfo> live = WindowEnumerator.Enumerate();
            List<WindowEntry> restored = WindowMatcher.Restore(_manager.Tabs.ToList(), live);
            _manager.ReplaceActiveGroupWindows(restored);
        }

        _watcher = new WindowEventWatcher();
        _watcher.ForegroundChanged += OnForegroundChanged;
        _watcher.MoveSizeStarted += OnMoveSizeStarted;
        _watcher.MoveSizeEnded += OnMoveSizeEnded;
        _watcher.TitleChanged += OnTitleChanged;
        _watcher.WindowDestroyed += OnWindowDestroyed;
        _manager.Changed += OnManagerChanged;

        _bar = new TabBarWindow(_manager);
        _bar.AddRequested += ShowPicker;
        ApplySettingsToBar(_bar, _settings);
        PositionBar(_bar, config.BarLeft, config.BarTop);
        if (_settings.ShowBarOnStartup)
        {
            _bar.Show();
        }
        else
        {
            // 启动时不显示标签条也先创建 HWND，保证全局热键和托盘菜单仍然可用。
            _ = new WindowInteropHelper(_bar).EnsureHandle();
        }

        SetupTray();
        RegisterHotkey();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _watcher?.Dispose();
        _watcher = null;

        if (_hotkeyRegistered && _hotkeyHwnd != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(_hotkeyHwnd, HotkeyId);
            _hotkeyRegistered = false;
        }

        _tray?.Dispose();
        _tray = null;
        base.OnExit(e);
    }

    private static void PositionBar(TabBarWindow bar, double? savedLeft, double? savedTop)
    {
        double minLeft = SystemParameters.VirtualScreenLeft;
        double minTop = SystemParameters.VirtualScreenTop;
        double maxLeft = minLeft + SystemParameters.VirtualScreenWidth - bar.Width;
        double maxTop = minTop + SystemParameters.VirtualScreenHeight - 80;

        if (savedLeft is double left && savedTop is double top
            && left >= minLeft - 8 && left <= maxLeft + 8
            && top >= minTop - 8 && top <= maxTop)
        {
            bar.Left = Math.Clamp(left, minLeft, Math.Max(minLeft, maxLeft));
            bar.Top = Math.Clamp(top, minTop, Math.Max(minTop, maxTop));
            return;
        }

        Rect workArea = SystemParameters.WorkArea;
        if (workArea.Width < bar.Width + 24)
        {
            bar.Width = Math.Max(360, workArea.Width - 16);
        }

        bar.Left = workArea.Left + Math.Max(0, (workArea.Width - bar.Width) / 2);
        bar.Top = workArea.Top + 8;
    }

    private static void ApplySettingsToBar(TabBarWindow bar, AppSettings settings)
    {
        AppSettings normalized = AppSettings.Normalized(settings);
        double virtualMax = Math.Max(AppSettings.MinBarWidth, SystemParameters.VirtualScreenWidth - 16);
        double effectiveWidth = Math.Min(normalized.BarWidth, Math.Min(AppSettings.MaxBarWidth, virtualMax));
        bar.Width = Math.Max(AppSettings.MinBarWidth, effectiveWidth);
        bar.Topmost = normalized.Topmost;
        bar.Opacity = normalized.Opacity;
        bar.TabMaxWidth = normalized.TabMaxWidth;
    }

    private static void ClampBarToScreen(TabBarWindow bar)
    {
        if (!double.IsFinite(bar.Left) || !double.IsFinite(bar.Top))
        {
            return;
        }

        double minLeft = SystemParameters.VirtualScreenLeft;
        double maxLeft = minLeft + Math.Max(0, SystemParameters.VirtualScreenWidth - bar.Width);
        double minTop = SystemParameters.VirtualScreenTop;
        double maxTop = minTop + Math.Max(0, SystemParameters.VirtualScreenHeight - 80);
        bar.Left = Math.Clamp(bar.Left, minLeft, maxLeft);
        bar.Top = Math.Clamp(bar.Top, minTop, maxTop);
    }

    private void SetupTray()
    {
        _tray = new Forms.NotifyIcon
        {
            Icon = Drawing.SystemIcons.Application,
            Text = "Groupy - 窗口标签分组",
            Visible = true,
        };

        var menu = new Forms.ContextMenuStrip();
        var addForeground = new Forms.ToolStripMenuItem("添加前台窗口到组 (Ctrl+Alt+G)");
        addForeground.Click += (_, _) => Dispatcher.BeginInvoke(new Action(AddForegroundWindow));

        var addFromList = new Forms.ToolStripMenuItem("从列表添加窗口...");
        addFromList.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ShowPicker));

        var toggle = new Forms.ToolStripMenuItem("显示/隐藏标签条");
        toggle.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ToggleBar));

        var settings = new Forms.ToolStripMenuItem("设置...");
        settings.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ShowSettings));

        var exit = new Forms.ToolStripMenuItem("退出 Groupy");
        exit.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ExitApp));

        menu.Items.AddRange(new Forms.ToolStripItem[]
        {
            addForeground,
            addFromList,
            toggle,
            new Forms.ToolStripSeparator(),
            settings,
            new Forms.ToolStripSeparator(),
            exit,
        });

        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => Dispatcher.BeginInvoke(new Action(ToggleBar));
    }

    private void RegisterHotkey()
    {
        if (_bar is null)
        {
            return;
        }

        var helper = new WindowInteropHelper(_bar);
        _hotkeyHwnd = helper.EnsureHandle();
        HwndSource? source = HwndSource.FromHwnd(_hotkeyHwnd);
        source?.AddHook(WndProc);

        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(Key.G);
        _hotkeyRegistered = NativeMethods.RegisterHotKey(
            _hotkeyHwnd,
            HotkeyId,
            NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT,
            virtualKey);
        if (!_hotkeyRegistered)
        {
            Notify("全局热键 Ctrl+Alt+G 注册失败（可能被其他程序占用），可改用托盘菜单或标签条上的 + 添加窗口。");
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            AddForegroundWindow();
        }

        return IntPtr.Zero;
    }

    private void OnForegroundChanged(IntPtr hwnd)
    {
        PruneMissingWindows();
        _manager.SetActiveHandle(hwnd.ToInt64());
    }

    private void OnTitleChanged(IntPtr hwnd, string title) => _manager.UpdateTitle(hwnd.ToInt64(), title);

    private void OnWindowDestroyed(IntPtr hwnd)
    {
        if (_moveSourceHwnd == hwnd)
        {
            _moveSourceHwnd = IntPtr.Zero;
            _moveStartBounds = null;
        }

        _manager.RemoveWindow(hwnd.ToInt64());
    }

    private void OnMoveSizeStarted(IntPtr hwnd)
    {
        _moveSourceHwnd = IntPtr.Zero;
        _moveStartBounds = null;
        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd) || NativeMethods.IsZoomed(hwnd))
        {
            // 最大化窗口的标题栏拖动是还原窗口，不视为成组手势。
            return;
        }

        if (!ModifierKeyState.IsPressed(_settings.GroupModifier))
        {
            // 未按住设置的成组修饰键时不进入成组拖动流程。
            return;
        }

        PruneMissingWindows();
        if (WindowEnumerator.Describe(hwnd) is null)
        {
            return;
        }

        WindowBounds? bounds = WindowDropResolver.TryGetBounds(hwnd);
        if (bounds is null)
        {
            return;
        }

        _moveSourceHwnd = hwnd;
        _moveStartBounds = bounds;
    }

    private void OnMoveSizeEnded(IntPtr hwnd)
    {
        IntPtr source = _moveSourceHwnd;
        WindowBounds? start = _moveStartBounds;
        _moveSourceHwnd = IntPtr.Zero;
        _moveStartBounds = null;
        if (source == IntPtr.Zero || source != hwnd || start is null)
        {
            return;
        }

        WindowBounds? end = WindowDropResolver.TryGetBounds(hwnd);
        if (end is null || !end.Value.SameSize(start.Value))
        {
            // 尺寸改变说明是缩放而非移动。
            return;
        }

        if (start.Value.ApproximatelyEquals(end.Value))
        {
            // 取消拖动或没有实际移动。
            return;
        }

        if (!ModifierKeyState.IsPressed(_settings.GroupModifier))
        {
            // 松手时已松开修饰键，视为普通移动，不成组。
            return;
        }

        if (!WindowDropResolver.TryGetCursorPosition(out int cursorX, out int cursorY))
        {
            return;
        }

        WindowInfo? target = WindowDropResolver.FindDropTarget(hwnd, cursorX, cursorY);
        if (target is null)
        {
            return;
        }

        WindowInfo? sourceInfo = WindowEnumerator.Describe(hwnd);
        if (sourceInfo is null)
        {
            return;
        }

        GroupByTitleDrop(sourceInfo, target);
    }

    private void GroupByTitleDrop(WindowInfo source, WindowInfo target)
    {
        if (source.Handle == target.Handle)
        {
            return;
        }

        long sourceHandle = source.Handle.ToInt64();
        long targetHandle = target.Handle.ToInt64();
        bool sourceInGroup = _manager.Contains(sourceHandle);
        bool targetInGroup = _manager.Contains(targetHandle);
        if (sourceInGroup && targetInGroup)
        {
            ShowBar();
            return;
        }

        int needed = (sourceInGroup ? 0 : 1) + (targetInGroup ? 0 : 1);
        if (_manager.Tabs.Count + needed > GroupManager.MaxTabs)
        {
            Notify($"标签数量已达上限（{GroupManager.MaxTabs} 个），无法成组。");
            return;
        }

        if (!targetInGroup)
        {
            AddResult targetResult = _manager.AddWindow(target.ToEntry());
            if (targetResult != AddResult.Added)
            {
                NotifyDropFailure(targetResult);
                return;
            }
        }

        if (!sourceInGroup)
        {
            AddResult sourceResult = _manager.AddWindow(source.ToEntry());
            if (sourceResult != AddResult.Added)
            {
                if (!targetInGroup)
                {
                    _manager.RemoveWindow(targetHandle);
                }

                NotifyDropFailure(sourceResult);
                return;
            }
        }

        _manager.SetActiveHandle(sourceHandle);
        ShowBar();
    }

    private void NotifyDropFailure(AddResult result)
    {
        if (result == AddResult.LimitReached)
        {
            Notify($"标签数量已达上限（{GroupManager.MaxTabs} 个），无法成组。");
        }
        else if (result == AddResult.Invalid)
        {
            Notify("无法将该窗口加入组。");
        }
    }

    private void PruneMissingWindows()
    {
        _manager.RemoveMissingWindows(handle => handle != 0 && NativeMethods.IsWindow(new IntPtr(handle)));
    }

    private void OnManagerChanged(object? sender, EventArgs e) => SaveConfig();

    private void AddForegroundWindow()
    {
        PruneMissingWindows();
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        WindowInfo? info = WindowEnumerator.Describe(hwnd);
        if (info is null)
        {
            Notify("无法添加当前前台窗口：仅支持普通权限、有标题的可见顶层窗口（不含 Groupy 自身）。");
            return;
        }

        AddInfo(info);
    }

    private void AddInfo(WindowInfo info)
    {
        AddResult result = _manager.AddWindow(info.ToEntry());
        switch (result)
        {
            case AddResult.Added:
                ShowBar();
                if (NativeMethods.GetForegroundWindow() == info.Handle)
                {
                    _manager.SetActiveHandle(info.Handle.ToInt64());
                }

                break;
            case AddResult.Duplicate:
                Notify("该窗口已在当前组中。");
                break;
            case AddResult.LimitReached:
                Notify($"标签数量已达上限（{GroupManager.MaxTabs} 个）。");
                break;
            default:
                Notify("无法添加该窗口。");
                break;
        }
    }

    private void ShowPicker()
    {
        if (_manager is null)
        {
            return;
        }

        PruneMissingWindows();
        var picker = new WindowPickerWindow(_manager.Tabs.Select(t => t.Handle));
        bool? accepted = picker.ShowDialog();
        if (accepted != true || picker.SelectedWindow is null)
        {
            return;
        }

        WindowInfo? fresh = WindowEnumerator.Describe(picker.SelectedWindow.Handle);
        if (fresh is null)
        {
            Notify("所选窗口已不可用（可能已关闭或权限发生变化）。");
            return;
        }

        AddInfo(fresh);
    }

    private void ShowBar()
    {
        if (_bar is null || _bar.IsVisible)
        {
            return;
        }

        bool originalShowActivated = _bar.ShowActivated;
        _bar.ShowActivated = false;
        _bar.Show();
        _bar.ShowActivated = originalShowActivated;
    }

    private void ToggleBar()
    {
        if (_bar is null)
        {
            return;
        }

        if (_bar.IsVisible)
        {
            _bar.Hide();
        }
        else
        {
            ShowBar();
        }
    }

    private void ShowSettings()
    {
        if (_bar is null)
        {
            return;
        }

        var dialog = new SettingsWindow(_settings.Clone(), SaveSettingsFromDialog, ResetBarPosition);
        dialog.ShowDialog();
    }

    private bool SaveSettingsFromDialog(AppSettings candidate)
    {
        AppSettings normalized = AppSettings.Normalized(candidate);
        if (_bar is null)
        {
            return false;
        }

        AppSettings previousSettings = _settings;
        double previousLeft = _bar.Left;
        double previousTop = _bar.Top;

        _settings = normalized;
        ApplySettingsToBar(_bar, _settings);
        ClampBarToScreen(_bar);

        if (!TryWriteConfig(_settings, out string? error))
        {
            _settings = previousSettings;
            ApplySettingsToBar(_bar, _settings);
            _bar.Left = previousLeft;
            _bar.Top = previousTop;
            ShowSaveError(error);
            return false;
        }

        return true;
    }

    private void ResetBarPosition()
    {
        if (_bar is null)
        {
            return;
        }

        PositionBar(_bar, null, null);
        if (!TryWriteConfig(_settings, out string? error))
        {
            ShowSaveError(error);
        }
    }

    private void ExitApp()
    {
        if (_isExiting)
        {
            return;
        }

        SaveConfig();
        _isExiting = true;
        if (_bar is not null)
        {
            _bar.AllowClose = true;
            _bar.Close();
        }

        Shutdown();
    }

    private void SaveConfig()
    {
        if (!TryWriteConfig(_settings, out string? error))
        {
            System.Diagnostics.Debug.WriteLine($"保存配置失败: {error}");
        }
    }

    private bool TryWriteConfig(AppSettings settings, out string? error)
    {
        error = null;
        try
        {
            AppConfig snapshot = _manager.ToConfig();
            snapshot.ApplySettings(settings);
            if (_bar is not null)
            {
                snapshot.BarLeft = _bar.Left;
                snapshot.BarTop = _bar.Top;
            }

            _store.Save(snapshot);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private void ShowSaveError(string? error)
    {
        System.Windows.MessageBox.Show(
            $"无法保存配置文件：\n{_store.FilePath}\n\n{error}",
            "Groupy 设置",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private void Notify(string message)
    {
        try
        {
            _tray?.ShowBalloonTip(3000, "Groupy", message, Forms.ToolTipIcon.Info);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            System.Diagnostics.Debug.WriteLine($"显示通知失败: {ex}");
        }
    }
}
