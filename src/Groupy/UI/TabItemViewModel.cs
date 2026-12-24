using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Groupy.UI;

public sealed class TabItemViewModel : INotifyPropertyChanged
{
    private string _title = string.Empty;
    private bool _isActive;

    public long Handle { get; init; }

    public string ProcessName { get; init; } = string.Empty;

    public string Title
    {
        get => _title;
        set
        {
            if (string.Equals(_title, value, StringComparison.Ordinal))
            {
                return;
            }

            _title = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ToolTipText));
        }
    }

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value)
            {
                return;
            }

            _isActive = value;
            OnPropertyChanged();
        }
    }

    public string ToolTipText => string.IsNullOrEmpty(ProcessName) ? Title : $"{Title}\n{ProcessName}";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
