using ProgressiveBotSystem.Models.Enums;

namespace ProgressiveBotSystem.Models;

public class BotLogData
{
    public DateTime Timestamp { get; set; }

    public string? RaidId { get; set; }
    public string? Map { get; set; }
    public int? ReferenceLevel { get; set; }

    public BotLogType BotType { get; set; }

    public bool IsApbsBot { get; set; }

    public int Tier { get; set; } = 0;
    public bool PovertyBot { get; set; }

    public string Role { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Level { get; set; }
    public string Difficulty { get; set; } = string.Empty;
    public string? GameVersion { get; set; }
    public int PrestigeLevel { get; set; }
    public string? DogTagId { get; set; }
    public BotGenerationLog? Generation { get; set; }

    public List<BotPreviewPart>? Appearance { get; set; }

    public int GrenadeCount { get; set; }

    public BotWeaponLog? Primary { get; set; }
    public BotWeaponLog? Secondary { get; set; }
    public BotWeaponLog? Holster { get; set; }
    public BotWeaponLog? Melee { get; set; }

    public BotEquipmentLog? Helmet { get; set; }
    public BotEquipmentLog? NightVision { get; set; }
    public BotEquipmentLog? EarPiece { get; set; }

    public BotArmorLog? Armor { get; set; }

    public string GetFirearmSlotLabel(string slot)
    {
        var label = slot switch
        {
            "FirstPrimaryWeapon" => "Primary",
            "SecondPrimaryWeapon" => "Secondary",
            _ => "Holster",
        };
        return Generation?.WeaponRanges.TryGetValue(slot, out var range) == true ? $"{label} - {range}" : label;
    }
}

public record BotPreviewPart(int Parent, string Slot, string Template);

public class BotWeaponLog
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    public string? CaliberId { get; set; }
    public string? Caliber { get; set; }
    public List<BotWeaponAttachmentLog>? Attachments { get; set; }
}

public class BotWeaponAttachmentLog
{
    public string Name { get; set; } = string.Empty;
    public string? Slot { get; set; }
    public int Depth { get; set; }
}

public class BotEquipmentLog
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class BotArmorLog
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    public int? FrontPlateClass { get; set; }
    public int? BackPlateClass { get; set; }
    public int? LeftPlateClass { get; set; }
    public int? RightPlateClass { get; set; }
}
