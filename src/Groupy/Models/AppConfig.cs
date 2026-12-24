namespace Groupy.Models;

/// <summary>
/// 持久化配置。BarLeft / BarTop 为标签条在虚拟桌面中的 WPF DIP 坐标。
/// </summary>
public sealed class AppConfig
{
    public int Version { get; set; } = 1;

    public string? ActiveGroupId { get; set; }

    public List<TabGroup> Groups { get; set; } = new();

    public double? BarLeft { get; set; }

    public double? BarTop { get; set; }
}
