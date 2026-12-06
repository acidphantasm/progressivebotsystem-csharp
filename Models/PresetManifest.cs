using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ProgressiveBotSystem.Models;

public class PresetManifest
{
    public const int LegacyVersion = 1;
    public const int DeltaVersion = 2;

    public string PresetName { get; set; } = string.Empty;
    public int Version { get; set; } = LegacyVersion;
}

public class PresetChange
{
    public required int Tier { get; init; }
    public required string[] Path { get; init; }

    [JsonConverter(typeof(JsonStringEnumConverter<PresetChangeOperation>))]
    public required PresetChangeOperation Operation { get; init; }
    public JsonNode? Value { get; init; }
}

public enum PresetChangeOperation
{
    Set,
    Remove,
    AddItems,
    RemoveItems,
}
