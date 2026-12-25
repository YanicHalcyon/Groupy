namespace Groupy.Models;

/// <summary>
/// 设置页维护的外观与启动行为配置。所有数值在保存和加载时都会经过范围校验。
/// </summary>
public sealed class AppSettings
{
    public const double MinBarWidth = 360;
    public const double MaxBarWidth = 1920;
    public const double DefaultBarWidth = 720;

    public const double MinOpacity = 0.5;
    public const double MaxOpacity = 1.0;
    public const double DefaultOpacity = 1.0;

    public const double MinTabMaxWidth = 80;
    public const double MaxTabMaxWidth = 320;
    public const double DefaultTabMaxWidth = 180;

    public const string DefaultGroupModifier = "ctrl";

    private static readonly HashSet<string> AllowedGroupModifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "ctrl",
        "alt",
        "shift",
    };

    public double BarWidth { get; set; } = DefaultBarWidth;

    public bool Topmost { get; set; } = true;

    public double Opacity { get; set; } = DefaultOpacity;

    public double TabMaxWidth { get; set; } = DefaultTabMaxWidth;

    public bool ShowBarOnStartup { get; set; } = true;

    /// <summary>拖动标题栏成组时必须按住的修饰键：ctrl / alt / shift。</summary>
    public string GroupModifier { get; set; } = DefaultGroupModifier;

    public AppSettings Clone() => new()
    {
        BarWidth = BarWidth,
        Topmost = Topmost,
        Opacity = Opacity,
        TabMaxWidth = TabMaxWidth,
        ShowBarOnStartup = ShowBarOnStartup,
        GroupModifier = GroupModifier,
    };

    public void Normalize()
    {
        BarWidth = NormalizeRange(BarWidth, MinBarWidth, MaxBarWidth, DefaultBarWidth);
        Opacity = NormalizeRange(Opacity, MinOpacity, MaxOpacity, DefaultOpacity);
        TabMaxWidth = NormalizeRange(TabMaxWidth, MinTabMaxWidth, MaxTabMaxWidth, DefaultTabMaxWidth);
        GroupModifier = NormalizeGroupModifier(GroupModifier);
    }

    public static string NormalizeGroupModifier(string? value)
    {
        string candidate = (value ?? string.Empty).Trim();
        return AllowedGroupModifiers.Contains(candidate) ? candidate.ToLowerInvariant() : DefaultGroupModifier;
    }

    public static AppSettings Normalized(AppSettings? settings)
    {
        AppSettings copy = settings?.Clone() ?? new AppSettings();
        copy.Normalize();
        return copy;
    }

    private static double NormalizeRange(double value, double min, double max, double fallback)
    {
        if (!double.IsFinite(value) || value <= 0)
        {
            return fallback;
        }

        return Math.Clamp(value, min, max);
    }
}
