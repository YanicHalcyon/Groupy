using System.IO;
using System.Text;
using System.Text.Json;
using Groupy.Models;
using Tomlyn;

namespace Groupy.Services;

/// <summary>
/// 配置读写：全部持久化数据保存到可执行文件同目录的 config.toml。
/// 保存采用“写临时文件后原子替换”，避免异常退出留下半截文件。
/// 首次启动且 config.toml 不存在时，只读导入旧的 %APPDATA%\Groupy\config.json，不再写入用户目录。
/// </summary>
public sealed class ConfigStore
{
    private static readonly TomlSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = TomlIgnoreCondition.WhenWritingNull,
        TableArrayStyle = TomlTableArrayStyle.Headers,
    };

    private static readonly JsonSerializerOptions LegacyJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public ConfigStore(string? filePath = null, string? legacyJsonPath = null)
    {
        FilePath = string.IsNullOrWhiteSpace(filePath) ? DefaultPath() : filePath;
        LegacyJsonPath = legacyJsonPath ?? DefaultLegacyJsonPath();
    }

    public string FilePath { get; }

    public string LegacyJsonPath { get; }

    public static string DefaultPath() => Path.Combine(AppContext.BaseDirectory, "config.toml");

    public static string DefaultLegacyJsonPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Groupy",
        "config.json");

    /// <summary>
    /// 读取 config.toml；文件不存在时尝试一次性导入旧 JSON 并写入 config.toml。
    /// 文件为空、损坏或字段非法时回退默认值，不抛异常。
    /// </summary>
    public AppConfig Load()
    {
        if (File.Exists(FilePath))
        {
            return LoadToml();
        }

        if (!string.IsNullOrWhiteSpace(LegacyJsonPath) && File.Exists(LegacyJsonPath))
        {
            AppConfig? legacy = TryLoadLegacyJson(LegacyJsonPath);
            if (legacy is not null)
            {
                Normalize(legacy);
                try
                {
                    Save(legacy);
                }
                catch (Exception ex) when (IsIoFailure(ex))
                {
                    System.Diagnostics.Debug.WriteLine($"迁移旧配置到 TOML 失败: {ex}");
                }

                return legacy;
            }
        }

        return new AppConfig();
    }

    public void Save(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        Normalize(config);
        string? directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string toml = TomlSerializer.Serialize(config, SerializerOptions);
        string tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, toml, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempPath, FilePath, overwrite: true);
    }

    private AppConfig LoadToml()
    {
        try
        {
            string toml = File.ReadAllText(FilePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(toml))
            {
                return new AppConfig();
            }

            AppConfig config = TomlSerializer.Deserialize<AppConfig>(toml, SerializerOptions) ?? new AppConfig();
            Normalize(config);
            return config;
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or TomlException
            or NotSupportedException
            or ArgumentException
            or InvalidOperationException)
        {
            return new AppConfig();
        }
    }

    private static AppConfig? TryLoadLegacyJson(string path)
    {
        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            LegacyAppConfig? legacy = JsonSerializer.Deserialize<LegacyAppConfig>(json, LegacyJsonOptions);
            if (legacy is null)
            {
                return null;
            }

            var config = new AppConfig
            {
                Version = legacy.Version,
                ActiveGroupId = legacy.ActiveGroupId,
                BarLeft = legacy.BarLeft,
                BarTop = legacy.BarTop,
                Groups = new List<TabGroup>(),
            };

            if (legacy.Groups is not null)
            {
                foreach (LegacyTabGroup group in legacy.Groups)
                {
                    if (group is null)
                    {
                        continue;
                    }

                    var tabGroup = new TabGroup
                    {
                        Id = group.Id ?? string.Empty,
                        Name = group.Name ?? "默认组",
                        Windows = new List<WindowEntry>(),
                    };
                    if (group.Windows is not null)
                    {
                        foreach (LegacyWindowEntry window in group.Windows)
                        {
                            if (window is null)
                            {
                                continue;
                            }

                            tabGroup.Windows.Add(new WindowEntry
                            {
                                ProcessName = window.ProcessName ?? string.Empty,
                                ExecutablePath = window.ExecutablePath ?? string.Empty,
                                Title = window.Title ?? string.Empty,
                                ClassName = window.ClassName ?? string.Empty,
                            });
                        }
                    }

                    config.Groups.Add(tabGroup);
                }
            }

            return config;
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or JsonException
            or NotSupportedException
            or ArgumentException)
        {
            return null;
        }
    }

    private static void Normalize(AppConfig config)
    {
        config.Groups ??= new List<TabGroup>();
        config.Groups.RemoveAll(g => g is null);
        foreach (TabGroup group in config.Groups)
        {
            group.Windows ??= new List<WindowEntry>();
            group.Windows.RemoveAll(w => w is null);
        }

        config.ApplySettings(config.GetSettings());
        if (config.BarLeft is double left && !double.IsFinite(left))
        {
            config.BarLeft = null;
        }

        if (config.BarTop is double top && !double.IsFinite(top))
        {
            config.BarTop = null;
        }
    }

    private static bool IsIoFailure(Exception ex) => ex is IOException or UnauthorizedAccessException or NotSupportedException;

    // 旧版 config.json 使用 CLR 属性名（PascalCase），与 config.toml 的 snake_case 键不同，单独映射。
    private sealed class LegacyAppConfig
    {
        public int Version { get; set; } = 1;

        public string? ActiveGroupId { get; set; }

        public List<LegacyTabGroup>? Groups { get; set; }

        public double? BarLeft { get; set; }

        public double? BarTop { get; set; }
    }

    private sealed class LegacyTabGroup
    {
        public string? Id { get; set; }

        public string? Name { get; set; }

        public List<LegacyWindowEntry>? Windows { get; set; }
    }

    private sealed class LegacyWindowEntry
    {
        public string? ProcessName { get; set; }

        public string? ExecutablePath { get; set; }

        public string? Title { get; set; }

        public string? ClassName { get; set; }
    }
}
