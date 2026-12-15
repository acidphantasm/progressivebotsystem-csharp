using System.Text.Json.Serialization;

namespace ProgressiveBotSystem.Models;

internal sealed record FikaRaidJoinResponse
{
    [JsonPropertyName("serverGuid")]
    public Guid ServerGuid { get; set; }

    [JsonPropertyName("data")]
    public FikaRaidJoinResponse? Data { get; set; }
}
