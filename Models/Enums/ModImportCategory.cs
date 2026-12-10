using System.Text.Json.Serialization;

namespace ProgressiveBotSystem.Models.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ModImportCategory
{
    Weapons,
    Equipment,
    Attachments,
    Ammunition
}
