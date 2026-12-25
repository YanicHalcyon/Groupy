using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Groupy.Interop;
using Groupy.Models;
using Groupy.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Cursors = System.Windows.Input.Cursors;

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
    private TabItemViewModel? _pressedTab;
    private FrameworkElement? _pressedElement;
    private Point _pressPoint;
    private bool _isDraggingTab;
    private TabItemViewModel? _dragTab;
    private int _dragInsertSlot = -1;
    private bool _dropOutside;
    private bool _refreshPending;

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
            Dispatcher.BeginInvoke(new Action(() => Manager_Changed(sender, e)));
            return;
        }

        if (_pressedTab is not null)
        {
            _refreshPending = true;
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
        ResetDragState();
        _pressedTab = tab;
        _pressedElement = element;
        _pressPoint = e.GetPosition(this);
        _isDraggingTab = false;
        _dragTab = null;
        _dragInsertSlot = -1;
        _dropOutside = false;
        element.CaptureMouse();
    }

    private void ActivateTab(TabItemViewModel tab)
    {
        IntPtr hwnd = new(tab.Handle);
        if (WindowActivator.Activate(hwnd))
        {
            _manager.SetActiveHandle(tab.Handle);
        }
    }

    private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedTab is null || _pressedElement is null)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            CancelTabDrag();
            return;
        }

        Point position = e.GetPosition(this);
        if (!_isDraggingTab)
        {
            double dx = Math.Abs(position.X - _pressPoint.X);
            double dy = Math.Abs(position.Y - _pressPoint.Y);
            if (dx < SystemParameters.MinimumHorizontalDragDistance
                && dy < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            _isDraggingTab = true;
            _dragTab = _pressedTab;
            _pressedElement.Opacity = 0.55;
            Mouse.OverrideCursor = Cursors.SizeWE;
        }

        UpdateDragFeedback(position);
        e.Handled = true;
    }

    private void UpdateDragFeedback(Point windowPoint)
    {
        Rect allowedInside = new(-6, -6, ActualWidth + 12, ActualHeight + 12);
        if (!allowedInside.Contains(windowPoint))
        {
            _dropOutside = true;
            _dragInsertSlot = -1;
            DropIndicator.Visibility = Visibility.Collapsed;
            DetachHint.Visibility = Visibility.Visible;
            return;
        }

        _dropOutside = false;
        DetachHint.Visibility = Visibility.Collapsed;

        int slot = ComputeInsertionSlot(windowPoint, out double markerX);
        _dragInsertSlot = slot;
        if (slot < 0)
        {
            DropIndicator.Visibility = Visibility.Collapsed;
            return;
        }

        Point overlayOrigin = DropOverlay.TranslatePoint(new Point(0, 0), this);
        Canvas.SetLeft(DropIndicator, markerX - overlayOrigin.X);
        DropIndicator.Visibility = Visibility.Visible;
    }

    private int ComputeInsertionSlot(Point windowPoint, out double markerX)
    {
        markerX = 0;
        int count = Tabs.Count;
        if (count == 0)
        {
            return -1;
        }

        var bounds = new Rect[count];
        bool any = false;
        for (int i = 0; i < count; i++)
        {
            if (TabsControl.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement container
                && container.ActualWidth > 0)
            {
                try
                {
                    GeneralTransform transform = container.TransformToAncestor(this);
                    bounds[i] = transform.TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
                    any = true;
                }
                catch (InvalidOperationException)
                {
                    bounds[i] = Rect.Empty;
                }
            }
            else
            {
                bounds[i] = Rect.Empty;
            }
        }

        if (!any)
        {
            return -1;
        }

        int slot = count;
        for (int i = 0; i < count; i++)
        {
            if (bounds[i].IsEmpty)
            {
                continue;
            }

            double mid = bounds[i].Left + bounds[i].Width / 2.0;
            if (windowPoint.X < mid)
            {
                slot = i;
                break;
            }
        }

        if (slot <= 0)
        {
            int first = Array.FindIndex(bounds, b => !b.IsEmpty);
            markerX = bounds[first].Left - 1;
        }
        else if (slot >= count)
        {
            int last = Array.FindLastIndex(bounds, b => !b.IsEmpty);
            markerX = bounds[last].Right - 5;
        }
        else
        {
            int left = slot - 1;
            while (left >= 0 && bounds[left].IsEmpty)
            {
                left--;
            }

            int right = slot;
            while (right < count && bounds[right].IsEmpty)
            {
                right++;
            }

            markerX = left >= 0 && right < count
                ? (bounds[left].Right + bounds[right].Left) / 2.0 - 1
                : bounds[Math.Clamp(slot, 0, count - 1)].Left - 1;
        }

        return slot;
    }

    private void Window_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_pressedTab is null)
        {
            return;
        }

        TabItemViewModel pressedTab = _pressedTab;
        bool wasDragging = _isDraggingTab;
        TabItemViewModel? dragTab = _dragTab;
        int insertSlot = _dragInsertSlot;
        bool dropOutside = _dropOutside;
        bool hadPendingRefresh = _refreshPending;
        _refreshPending = false;

        ResetDragState();
        e.Handled = true;

        if (!wasDragging)
        {
            if (hadPendingRefresh)
            {
                Refresh();
            }

            ActivateTab(pressedTab);
            return;
        }

        if (dragTab is null)
        {
            if (hadPendingRefresh)
            {
                Refresh();
            }

            return;
        }

        bool changed = false;
        if (dropOutside)
        {
            changed = _manager.RemoveWindow(dragTab.Handle);
        }
        else if (insertSlot >= 0)
        {
            int oldIndex = Tabs.IndexOf(dragTab);
            if (oldIndex >= 0)
            {
                int targetIndex = insertSlot > oldIndex ? insertSlot - 1 : insertSlot;
                targetIndex = Math.Clamp(targetIndex, 0, Math.Max(0, Tabs.Count - 1));
                changed = _manager.ReorderWindow(dragTab.Handle, targetIndex);
            }
        }

        if (hadPendingRefresh && !changed)
        {
            Refresh();
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _pressedTab is not null)
        {
            CancelTabDrag();
            e.Handled = true;
        }
    }

    private void Window_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_pressedTab is not null)
        {
            CancelTabDrag();
        }
    }

    private void CancelTabDrag()
    {
        if (_pressedTab is null)
        {
            return;
        }

        bool hadPendingRefresh = _refreshPending;
        _refreshPending = false;
        ResetDragState();
        if (hadPendingRefresh)
        {
            Refresh();
        }
    }

    private void ResetDragState()
    {
        FrameworkElement? pressedElement = _pressedElement;
        _pressedTab = null;
        _pressedElement = null;
        _dragTab = null;
        _isDraggingTab = false;
        _dragInsertSlot = -1;
        _dropOutside = false;

        if (pressedElement is not null)
        {
            pressedElement.Opacity = 1.0;
            if (pressedElement.IsMouseCaptured)
            {
                pressedElement.ReleaseMouseCapture();
            }
        }

        if (DropIndicator is not null)
        {
            DropIndicator.Visibility = Visibility.Collapsed;
        }

        if (DetachHint is not null)
        {
            DetachHint.Visibility = Visibility.Collapsed;
        }

        Mouse.OverrideCursor = null;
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
