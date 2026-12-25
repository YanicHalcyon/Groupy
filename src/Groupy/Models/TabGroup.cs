using System.Text.Json.Serialization;

namespace Groupy.Models;

/// <summary>
/// 一个标签组。初版只使用一个活动组，模型保留 Id / Name 以便后续扩展多组。
/// </summary>
public sealed class TabGroup
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("name")]
    public string Name { get; set; } = "默认组";

    [JsonPropertyName("windows")]
    public List<WindowEntry> Windows { get; set; } = new();

    public TabGroup Snapshot() => new()
    {
        Id = Id,
        Name = Name,
        Windows = Windows.Select(w => w.CloneForStorage()).ToList(),
    };
}
