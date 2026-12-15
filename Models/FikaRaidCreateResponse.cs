using System.Text.Json.Serialization;

namespace ProgressiveBotSystem.Models;

internal sealed record FikaRaidCreateResponse
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("data")]
    public FikaRaidCreateResponse? Data { get; set; }
}
