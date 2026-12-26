namespace ProgressiveBotSystem.Models;

public class BotGenerationLog
{
    public const string ExtensionKey = "ApbsGenerationLog";
    public string? Preset { get; set; }
    public HashSet<string> EquipmentEntries { get; set; } = [];
    public HashSet<string> ChancesEntries { get; set; } = [];
    public Dictionary<string, string> WeaponRanges { get; set; } = [];
    public Dictionary<string, string> QuestWeapons { get; set; } = [];
    public string? Quest { get; set; }
    public Dictionary<string, List<string>> Requirements { get; set; } = [];
}
