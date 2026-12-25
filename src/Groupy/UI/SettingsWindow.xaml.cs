using System.Windows;
using Groupy.Models;

namespace Groupy.UI;

public partial class SettingsWindow : Window
{
    private readonly Func<AppSettings, bool> _save;
    private readonly Action _resetBarPosition;
    private bool _initializing = true;

    public SettingsWindow(AppSettings current, Func<AppSettings, bool> save, Action resetBarPosition)
    {
        _save = save;
        _resetBarPosition = resetBarPosition;
        InitializeComponent();
        ApplyToControls(AppSettings.Normalized(current));
        _initializing = false;
    }

    private void ApplyToControls(AppSettings settings)
    {
        BarWidthSlider.Value = settings.BarWidth;
        OpacitySlider.Value = settings.Opacity * 100.0;
        TabMaxWidthSlider.Value = settings.TabMaxWidth;
        TopmostCheck.IsChecked = settings.Topmost;
        ShowOnStartupCheck.IsChecked = settings.ShowBarOnStartup;
        string modifier = AppSettings.NormalizeGroupModifier(settings.GroupModifier);
        ModifierCtrlRadio.IsChecked = modifier == "ctrl";
        ModifierAltRadio.IsChecked = modifier == "alt";
        ModifierShiftRadio.IsChecked = modifier == "shift";
        UpdateValueLabels();
    }

    private void UpdateValueLabels()
    {
        if (BarWidthValue is null || OpacityValue is null || TabMaxWidthValue is null)
        {
            return;
        }

        BarWidthValue.Text = $"{Math.Round(BarWidthSlider.Value):0} DIP";
        OpacityValue.Text = $"{Math.Round(OpacitySlider.Value):0}%";
        TabMaxWidthValue.Text = $"{Math.Round(TabMaxWidthSlider.Value):0} DIP";
    }

    private AppSettings CaptureSettings()
    {
        var settings = new AppSettings
        {
            BarWidth = Math.Round(BarWidthSlider.Value),
            Topmost = TopmostCheck.IsChecked == true,
            Opacity = Math.Round(OpacitySlider.Value) / 100.0,
            TabMaxWidth = Math.Round(TabMaxWidthSlider.Value),
            ShowBarOnStartup = ShowOnStartupCheck.IsChecked == true,
            GroupModifier = ModifierAltRadio.IsChecked == true
                ? "alt"
                : ModifierShiftRadio.IsChecked == true ? "shift" : "ctrl",
        };
        settings.Normalize();
        return settings;
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing)
        {
            return;
        }

        UpdateValueLabels();
        if (StatusText is not null)
        {
            StatusText.Text = string.Empty;
        }
    }

    private void Option_Click(object sender, RoutedEventArgs e)
    {
        if (StatusText is not null)
        {
            StatusText.Text = string.Empty;
        }
    }

    private void Defaults_Click(object sender, RoutedEventArgs e)
    {
        ApplyToControls(new AppSettings());
        StatusText.Text = "已恢复默认值，点击“保存”后生效。";
    }

    private void ResetPosition_Click(object sender, RoutedEventArgs e)
    {
        _resetBarPosition();
        StatusText.Text = "标签条位置已重置到主屏幕顶部居中。";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_save(CaptureSettings()))
        {
            DialogResult = true;
        }
    }
}
