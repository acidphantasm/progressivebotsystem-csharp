using ProgressiveBotSystem.Models;

namespace ProgressiveBotSystem.Helpers;

internal sealed class BotGenerationLogScope : IDisposable
{
    private static readonly AsyncLocal<BotGenerationLog?> _current = new();
    private readonly BotGenerationLog? _previous = _current.Value;

    internal BotGenerationLogScope(string? preset, QuestData? quest)
    {
        Log = new BotGenerationLog { Preset = preset, Quest = quest?.QuestName };
        if (quest is not null)
        {
            Log.Requirements.Add("Eligible levels", [$"{quest.MinLevel}–{quest.MaxLevel}"]);
            Log.Requirements.Add("Eligible maps", quest.RequiredMap.Count == 0 ? ["Any map"] : [.. quest.RequiredMap]);
            Add("Equipment slots", quest.RequiredEquipmentSlots);
            Add("Weapon mod slots", quest.RequiredWeaponModSlots);
            Add("Weapon mod classes", quest.RequiredWeaponModBaseClasses);
            Add("Weapon mods", quest.RequiredWeaponMods);
            Add(quest.QuestName == "Fishing Gear" ? "Secondary weapon" : "Primary weapon", quest.PrimaryWeapon);
            Add("Holster", quest.Holster);
            Add("Scabbard", quest.Scabbard);
            Add("Headwear", quest.Headwear);
            Add("Earpiece", quest.Earpiece);
            Add("Face cover", quest.FaceCover);
            Add("Armor vest", quest.ArmorVest);
            Add("Eyewear", quest.Eyewear);
            Add("Tactical vest", quest.TacticalVest);
            Add("Backpack", quest.Backpack);
        }
        _current.Value = Log;
    }

    internal static BotGenerationLog? Current
    {
        get { return _current.Value; }
    }
    internal BotGenerationLog Log { get; }

    public void Dispose()
    {
        _current.Value = _previous;
    }

    private void Add(string label, List<string> options)
    {
        if (options.Count > 0)
        {
            Log.Requirements.Add(label, [.. options]);
        }
    }
}
