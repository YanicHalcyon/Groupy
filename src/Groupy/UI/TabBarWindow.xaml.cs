using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Groupy.Interop;
using Groupy.Models;
using Groupy.Services;

namespace Groupy.UI;

public partial class TabBarWindow : Window
{
    public static readonly DependencyProperty TabMaxWidthProperty = DependencyProperty.Register(
        nameof(TabMaxWidth),
        typeof(double),
        typeof(TabBarWindow),
        new PropertyMetadata(AppSettings.DefaultTabMaxWidth));

    private readonly GroupManager _manager;
    private bool _allowClose;

    public TabBarWindow(GroupManager manager)
    {
        _manager = manager;
        InitializeComponent();
        DataContext = this;
        _manager.Changed += Manager_Changed;
        Tabs.CollectionChanged += (_, _) => UpdateEmptyHint();
        Loaded += (_, _) => Refresh();
    }

    public ObservableCollection<TabItemViewModel> Tabs { get; } = new();

    public double TabMaxWidth
    {
        get => (double)GetValue(TabMaxWidthProperty);
        set => SetValue(TabMaxWidthProperty, value);
    }

    public event Action? AddRequested;

    public bool AllowClose
    {
        get => _allowClose;
        set => _allowClose = value;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            // 关闭标签条只隐藏到托盘，不关闭组内窗口。
            e.Cancel = true;
            Hide();
            return;
        }

        _manager.Changed -= Manager_Changed;
        base.OnClosing(e);
    }

    private void Manager_Changed(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(Refresh));
            return;
        }

        Refresh();
    }

    private void Refresh()
    {
        long activeHandle = _manager.ActiveHandle;
        Tabs.Clear();
        foreach (WindowEntry entry in _manager.Tabs)
        {
            Tabs.Add(new TabItemViewModel
            {
                Handle = entry.Handle,
                Title = entry.Title,
                ProcessName = entry.ProcessName,
                IsActive = entry.Handle != 0 && entry.Handle == activeHandle,
            });
        }

        TabItemViewModel? active = Tabs.FirstOrDefault(t => t.IsActive);
        Title = active is null ? "Groupy 标签条" : $"{active.Title} - Groupy";
        UpdateEmptyHint();
    }

    private void UpdateEmptyHint()
    {
        if (EmptyHint is not null)
        {
            EmptyHint.Visibility = Tabs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void Bar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed || e.OriginalSource is not DependencyObject)
        {
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // DragMove 在鼠标已释放时会抛异常，忽略即可。
        }
    }

    private void Tabs_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer scroller)
        {
            scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset - (e.Delta / 2.0));
            e.Handled = true;
        }
    }

    private void Tab_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || sender is not FrameworkElement element || element.DataContext is not TabItemViewModel tab)
        {
            return;
        }

        e.Handled = true;
        IntPtr hwnd = new(tab.Handle);
        if (WindowActivator.Activate(hwnd))
        {
            _manager.SetActiveHandle(tab.Handle);
        }
    }

    private void RemoveTabButton_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement element && element.DataContext is TabItemViewModel tab)
        {
            _manager.RemoveWindow(tab.Handle);
        }
    }

    private void RemoveTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.MenuItem menuItem && menuItem.DataContext is TabItemViewModel tab)
        {
            _manager.RemoveWindow(tab.Handle);
        }
    }

    private void AddButton_Click(object sender, RoutedEventArgs e) => AddRequested?.Invoke();
}
