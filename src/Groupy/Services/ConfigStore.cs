using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Groupy.Models;

namespace Groupy.Services;

/// <summary>
/// JSON 配置读写。保存采用“写临时文件后原子替换”，避免异常退出留下半截文件。
/// </summary>
public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public ConfigStore(string? filePath = null)
    {
        FilePath = string.IsNullOrWhiteSpace(filePath) ? DefaultPath() : filePath;
    }

    public string FilePath { get; }

    public static string DefaultPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Groupy",
        "config.json");

    /// <summary>读取配置；文件不存在、为空或损坏时返回新的空配置，不抛异常。</summary>
    public AppConfig Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppConfig();
            }

            string json = File.ReadAllText(FilePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new AppConfig();
            }

            AppConfig config = JsonSerializer.Deserialize<AppConfig>(json, SerializerOptions) ?? new AppConfig();
            config.Groups ??= new List<TabGroup>();
            config.Groups.RemoveAll(g => g is null);
            foreach (TabGroup group in config.Groups)
            {
                group.Windows ??= new List<WindowEntry>();
                group.Windows.RemoveAll(w => w is null);
            }

            return config;
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or JsonException
            or NotSupportedException
            or ArgumentException)
        {
            return new AppConfig();
        }
    }

    public void Save(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        string? directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(config, SerializerOptions);
        string tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempPath, FilePath, overwrite: true);
    }
}
