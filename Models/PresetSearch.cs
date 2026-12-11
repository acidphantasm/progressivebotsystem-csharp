namespace ProgressiveBotSystem.Models;

public sealed record PresetItemLocation(string ItemId, string Section, int Tier, string BotType, string Category);

public sealed record PresetSearchItem(string Id, string Name, IReadOnlyList<PresetItemLocation> Locations);
