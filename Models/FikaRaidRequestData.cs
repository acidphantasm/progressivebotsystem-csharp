using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Utils;

namespace ProgressiveBotSystem.Models;

public record FikaRaidRequestData : IRequestData
{
    [JsonPropertyName("serverId")]
    public string? ServerId { get; set; }

    [JsonPropertyName("serverGuid")]
    public Guid ServerGuid { get; set; }

    [JsonPropertyName("profileId")]
    public string? ProfileId { get; set; }

    [JsonPropertyName("isSpectator")]
    public bool IsSpectator { get; set; }
}
