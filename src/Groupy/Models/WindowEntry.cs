using System.Text.Json.Serialization;

namespace Groupy.Models;

/// <summary>
/// 组内的一个窗口。Handle / ProcessId 仅在运行时有效，不写入配置文件。
/// </summary>
public sealed class WindowEntry
{
    [JsonPropertyName("process_name")]
    public string ProcessName { get; set; } = string.Empty;

    [JsonPropertyName("executable_path")]
    public string ExecutablePath { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("class_name")]
    public string ClassName { get; set; } = string.Empty;

    [JsonIgnore]
    public long Handle { get; set; }

    [JsonIgnore]
    public int ProcessId { get; set; }

    public WindowEntry CloneForStorage() => new()
    {
        ProcessName = ProcessName,
        ExecutablePath = ExecutablePath,
        Title = Title,
        ClassName = ClassName,
    };
}
