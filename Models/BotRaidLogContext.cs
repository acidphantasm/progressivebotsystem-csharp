using System.Text.Json.Serialization;

namespace ProgressiveBotSystem.Models;

public sealed record BotRaidLogContext(
    [property: JsonPropertyName("raidId")] string? RaidId,
    [property: JsonPropertyName("map")] string? Map,
    [property: JsonPropertyName("referenceLevel")] int? ReferenceLevel
)
{
    public const string ExtensionKey = "ApbsRaidContext";
}
