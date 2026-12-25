using System.Text.Json.Serialization;

namespace Groupy.Models;

/// <summary>
/// 持久化配置，写入可执行文件同目录的 config.toml。
/// BarLeft / BarTop 为标签条在虚拟桌面中的 WPF DIP 坐标。
/// </summary>
public sealed class AppConfig
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("active_group_id")]
    public string? ActiveGroupId { get; set; }

    [JsonPropertyName("groups")]
    public List<TabGroup> Groups { get; set; } = new();

    [JsonPropertyName("bar_left")]
    public double? BarLeft { get; set; }

    [JsonPropertyName("bar_top")]
    public double? BarTop { get; set; }

    [JsonPropertyName("bar_width")]
    public double BarWidth { get; set; } = AppSettings.DefaultBarWidth;

    [JsonPropertyName("topmost")]
    public bool Topmost { get; set; } = true;

    [JsonPropertyName("opacity")]
    public double Opacity { get; set; } = AppSettings.DefaultOpacity;

    [JsonPropertyName("tab_max_width")]
    public double TabMaxWidth { get; set; } = AppSettings.DefaultTabMaxWidth;

    [JsonPropertyName("show_bar_on_startup")]
    public bool ShowBarOnStartup { get; set; } = true;

    [JsonPropertyName("group_modifier")]
    public string GroupModifier { get; set; } = AppSettings.DefaultGroupModifier;

    public AppSettings GetSettings() => AppSettings.Normalized(new AppSettings
    {
        BarWidth = BarWidth,
        Topmost = Topmost,
        Opacity = Opacity,
        TabMaxWidth = TabMaxWidth,
        ShowBarOnStartup = ShowBarOnStartup,
        GroupModifier = GroupModifier,
    });

    public void ApplySettings(AppSettings settings)
    {
        AppSettings normalized = AppSettings.Normalized(settings);
        BarWidth = normalized.BarWidth;
        Topmost = normalized.Topmost;
        Opacity = normalized.Opacity;
        TabMaxWidth = normalized.TabMaxWidth;
        ShowBarOnStartup = normalized.ShowBarOnStartup;
        GroupModifier = normalized.GroupModifier;
    }
}
