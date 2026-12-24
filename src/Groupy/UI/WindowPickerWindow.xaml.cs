using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using Groupy.Interop;

namespace Groupy.UI;

public partial class WindowPickerWindow : Window
{
    private readonly HashSet<long> _existingHandles;
    private readonly ObservableCollection<WindowInfo> _visible = new();
    private List<WindowInfo> _all = new();

    public WindowPickerWindow(IEnumerable<long> existingHandles)
    {
        InitializeComponent();
        _existingHandles = new HashSet<long>(existingHandles);
        WindowList.ItemsSource = _visible;
        Loaded += (_, _) =>
        {
            LoadWindows();
            FilterBox.Focus();
        };
    }

    public WindowInfo? SelectedWindow { get; private set; }

    private void LoadWindows()
    {
        _all = WindowEnumerator.Enumerate()
            .Where(w => !_existingHandles.Contains(w.Handle.ToInt64()))
            .OrderBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        string query = FilterBox.Text.Trim();
        _visible.Clear();
        foreach (WindowInfo info in _all)
        {
            if (query.Length == 0 || info.DisplayText.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                _visible.Add(info);
            }
        }

        StatusText.Text = _visible.Count == 0
            ? "没有可选窗口（可能均已加入、无标题或以管理员权限运行）"
            : $"共 {_visible.Count} 个可选窗口，双击或回车添加";
        if (_visible.Count > 0)
        {
            WindowList.SelectedIndex = 0;
        }
    }

    private void FilterBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ApplyFilter();

    private void Refresh_Click(object sender, RoutedEventArgs e) => LoadWindows();

    private void Add_Click(object sender, RoutedEventArgs e) => ConfirmSelection();

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void WindowList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ConfirmSelection();

    private void WindowList_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ConfirmSelection();
            e.Handled = true;
        }
    }

    private void ConfirmSelection()
    {
        if (WindowList.SelectedItem is WindowInfo info)
        {
            SelectedWindow = info;
            DialogResult = true;
        }
    }
}
