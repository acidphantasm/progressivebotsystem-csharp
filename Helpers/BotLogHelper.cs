using System.Text.Json;
using System.Text.RegularExpressions;
using ProgressiveBotSystem.Models;
using SPTarkov.Common.Extensions;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;

namespace ProgressiveBotSystem.Helpers;

[Injectable(InjectionType.Singleton)]
public partial class BotLogHelper(ItemHelper itemHelper, TierHelper tierHelper, ItemImportHelper itemImportHelper)
{
    private static readonly Regex _htmlTagRegex = MyRegex();
    private readonly List<MongoId> _grenadeList =
    [
        "5448be9a4bdc2dfd2f8b456a",
        "5710c24ad2720bc3458b45a3",
        "58d3db5386f77426186285a0",
        "5e32f56fcb6d5863cc5e5ee4",
        "5e340dcdcb6d5863cc5e5efb",
        "617fd91e5539a84ec44ce155",
        "618a431df1eb8e24b8741deb",
        "66dae7cbeb28f0f96809f325",
    ];

    public BotLogData GetBotDetails(BotBase? botBase, bool isApbsBot)
    {
        if (botBase?.Info is null || botBase.Inventory?.Items is null)
        {
            return new BotLogData();
        }

        var botInfo = botBase.Info;
        var botInventory = botBase.Inventory.Items;

        var botLogData = new BotLogData
        {
            Appearance = GetAppearance(botBase),
            Timestamp = DateTime.Now,
            Role = botInfo.Settings?.Role ?? "Unknown",
            Name = botInfo.Nickname ?? "Unknown",
            Level = botInfo.Level ?? 0,
            Difficulty = botInfo.Settings?.BotDifficulty ?? "Unknown",
            GameVersion = string.IsNullOrWhiteSpace(botInfo.GameVersion) ? null : botInfo.GameVersion,
            PrestigeLevel = botInfo.PrestigeLevel ?? 0,
            DogTagId = GetId(GetSlot(botInventory, "Dogtag")),
            GrenadeCount = GetGrenadeCount(botInventory),
        };

        SetRaidInformation(botLogData, botInfo);
        if (botInfo.TryGetExtensionData(out var extra) && extra?.TryGetValue(BotGenerationLog.ExtensionKey, out var generation) == true)
        {
            botLogData.Generation = generation switch
            {
                BotGenerationLog captured => captured,
                JsonElement { ValueKind: JsonValueKind.Object } json => json.Deserialize<BotGenerationLog>(JsonSerializerOptions.Web),
                _ => null,
            };
        }
        SetTierInformation(botLogData, botInfo, isApbsBot);
        SetWeapons(botLogData, botInventory);
        SetEquipment(botLogData, botInventory);
        SetArmor(botLogData, botInventory);

        return botLogData;
    }

    public string GetQuestRequirementName(string value)
    {
        if (!MongoId.IsValidMongoId(value))
        {
            return value;
        }
        return CleanName(itemHelper.GetItemName(value)) ?? value;
    }

    public (string Name, bool? ArmouredRig, string? Template) GetLoggedEquipment(BotLogData bot, string slot)
    {
        if (bot.Appearance is null)
        {
            return ("Not recorded", false, null);
        }

        var part = bot.Appearance.FirstOrDefault(part => part.Parent == -1 && part.Slot == slot);
        if (part is null)
        {
            return ("—", false, null);
        }
        if (!MongoId.IsValidMongoId(part.Template))
        {
            return (part.Template, null, part.Template);
        }

        var item = itemHelper.GetItem(part.Template).Value;
        var name = item is null ? part.Template : CleanName(itemHelper.GetItemName(part.Template)) ?? part.Template;
        return (name, item is null ? null : slot == "TacticalVest" && itemImportHelper.IsArmouredRig(item), part.Template);
    }

    private static List<BotPreviewPart> GetAppearance(BotBase bot)
    {
        var parts = new List<BotPreviewPart>();
        var appearance = bot.Customization;
        void AddClothing(string slot, MongoId? template)
        {
            if (template.HasValue)
            {
                parts.Add(new BotPreviewPart(-1, slot, template.Value.ToString()));
            }
        }
        AddClothing("Body", appearance?.Body);
        AddClothing("Feet", appearance?.Feet);
        AddClothing("Hands", appearance?.Hands);
        AddClothing("Head", appearance?.Head);

        var children = bot.Inventory!.Items!.ToLookup(item => item.ParentId);
        var visited = new HashSet<string>();
        void AddItem(Item item, int parent)
        {
            if (!visited.Add(item.Id.ToString()))
            {
                return;
            }
            var index = parts.Count;
            parts.Add(new BotPreviewPart(parent, item.SlotId!, item.Template.ToString()));
            foreach (var child in children[item.Id])
            {
                if (child.SlotId?.StartsWith("mod_", StringComparison.OrdinalIgnoreCase) == true)
                {
                    AddItem(child, index);
                }
            }
        }
        foreach (var item in children[bot.Inventory.Equipment.ToString()])
        {
            if (
                item.SlotId
                is "Headwear"
                    or "Earpiece"
                    or "FaceCover"
                    or "Eyewear"
                    or "ArmorVest"
                    or "TacticalVest"
                    or "Backpack"
                    or "Armband"
                    or "FirstPrimaryWeapon"
                    or "SecondPrimaryWeapon"
                    or "Holster"
                    or "Scabbard"
            )
            {
                AddItem(item, -1);
            }
        }
        return parts;
    }

    private static void SetRaidInformation(BotLogData botLogData, Info botInfo)
    {
        if (
            !botInfo.TryGetExtensionData(out var extensionData)
            || extensionData?.TryGetValue(BotRaidLogContext.ExtensionKey, out var value) != true
        )
        {
            return;
        }

        try
        {
            var context = value switch
            {
                BotRaidLogContext captured => captured,
                JsonElement { ValueKind: JsonValueKind.Object } json => json.Deserialize<BotRaidLogContext>(),
                _ => null,
            };

            if (context is not null)
            {
                botLogData.RaidId = context.RaidId;
                botLogData.Map = context.Map;
                botLogData.ReferenceLevel = context.ReferenceLevel;
            }
        }
        catch (JsonException)
        {
            // ignored
        }
    }

    private void SetTierInformation(BotLogData botLogData, Info? botInfo, bool isApbsBot)
    {
        if (!isApbsBot || botInfo is null)
        {
            return;
        }

        if (!botInfo.TryGetExtensionData(out var extensionData))
        {
            return;
        }

        if (extensionData == null || !extensionData.TryGetValue("Tier", out var tierValue))
        {
            return;
        }

        switch (tierValue)
        {
            case int tier:
                botLogData.Tier = tier;
                break;
            case JsonElement { ValueKind: JsonValueKind.Number } element when element.TryGetInt32(out var jsonTier):
                botLogData.Tier = jsonTier;
                break;
            default:
                return;
        }
        botLogData.PovertyBot = tierHelper.GetTierByLevel(botLogData.Level) != botLogData.Tier;
    }

    private void SetWeapons(BotLogData botLogData, IEnumerable<Item> botInventory)
    {
        var attachments = botInventory.ToLookup(item => item.ParentId);

        botLogData.Primary = GetWeapon(GetSlot(botInventory, "FirstPrimaryWeapon"), attachments);
        botLogData.Secondary = GetWeapon(GetSlot(botInventory, "SecondPrimaryWeapon"), attachments);
        botLogData.Holster = GetWeapon(GetSlot(botInventory, "Holster"), attachments);
        botLogData.Melee = GetWeapon(GetSlot(botInventory, "Scabbard"), attachments);
    }

    private void SetEquipment(BotLogData botLogData, IEnumerable<Item> botInventory)
    {
        var helmet = GetSlot(botInventory, "Headwear");
        botLogData.Helmet = GetEquipment(helmet);

        botLogData.NightVision = helmet is null ? null : GetEquipment(GetHelmetNightVision(botInventory, helmet));

        var earpiece = GetSlot(botInventory, "Earpiece");
        if (earpiece is null && helmet is not null)
        {
            earpiece = botInventory.FirstOrDefault(item =>
                item.ParentId == helmet.Id && itemHelper.IsOfBaseclass(item.Template, BaseClasses.HEADPHONES)
            );
        }

        botLogData.EarPiece = GetEquipment(earpiece);
    }

    private Item? GetHelmetNightVision(IEnumerable<Item> botInventory, Item helmet)
    {
        var attachments = botInventory.ToLookup(item => item.ParentId);
        var pending = new Queue<Item>(attachments[helmet.Id]);
        while (pending.TryDequeue(out var attachment))
        {
            if (
                itemHelper.IsOfBaseclass(attachment.Template, BaseClasses.NIGHT_VISION)
                || itemHelper.IsOfBaseclass(attachment.Template, BaseClasses.THERMAL_VISION)
            )
            {
                return attachment;
            }

            foreach (var child in attachments[attachment.Id])
            {
                pending.Enqueue(child);
            }
        }

        return null;
    }

    private void SetArmor(BotLogData botLogData, IEnumerable<Item> botInventory)
    {
        var vestItem = GetSlot(botInventory, "ArmorVest") ?? GetSlot(botInventory, "TacticalVest");

        if (vestItem == null)
        {
            return;
        }

        var vestInformation = itemHelper.GetItem(vestItem.Template).Value;

        var armor = new BotArmorLog { Id = GetId(vestItem) ?? string.Empty, Name = GetName(vestItem) ?? "Unknown" };

        if (vestInformation?.Properties.Slots?.Any() == true)
        {
            armor.FrontPlateClass = GetPlateClass(GetPlate(botInventory, "Front_plate", vestItem.Id));
            armor.BackPlateClass = GetPlateClass(GetPlate(botInventory, "Back_plate", vestItem.Id));
            armor.LeftPlateClass = GetPlateClass(GetPlate(botInventory, "Left_side_plate", vestItem.Id));
            armor.RightPlateClass = GetPlateClass(GetPlate(botInventory, "Right_side_plate", vestItem.Id));
        }

        botLogData.Armor = armor;
    }

    private BotWeaponLog? GetWeapon(Item? weapon, ILookup<string?, Item> attachments)
    {
        if (weapon is null)
        {
            return null;
        }

        var caliber = attachments[weapon.Id].FirstOrDefault(item => item.SlotId == "patron_in_weapon");

        return new BotWeaponLog
        {
            Id = GetId(weapon) ?? string.Empty,
            Name = GetName(weapon) ?? "Unknown",
            CaliberId = GetId(caliber),
            Caliber = GetName(caliber),
            Attachments = GetWeaponAttachments(weapon, attachments, 0).ToList(),
        };
    }

    private IEnumerable<BotWeaponAttachmentLog> GetWeaponAttachments(Item parent, ILookup<string?, Item> attachments, int depth)
    {
        foreach (var item in attachments[parent.Id])
        {
            if (itemHelper.IsOfBaseclass(item.Template, BaseClasses.AMMO))
            {
                continue;
            }

            yield return new BotWeaponAttachmentLog
            {
                Name = GetName(item) ?? "Unknown",
                Slot = item.SlotId,
                Depth = depth,
            };

            foreach (var child in GetWeaponAttachments(item, attachments, depth + 1))
            {
                yield return child;
            }
        }
    }

    private BotEquipmentLog? GetEquipment(Item? item)
    {
        return item == null ? null : new BotEquipmentLog { Id = GetId(item) ?? string.Empty, Name = GetName(item) ?? "Unknown" };
    }

    private Item? GetSlot(IEnumerable<Item> botInventory, string slotId)
    {
        return botInventory.FirstOrDefault(i => i.SlotId == slotId);
    }

    private Item? GetPlate(IEnumerable<Item> botInventory, string slotId, string parentId)
    {
        return botInventory.FirstOrDefault(i => i.SlotId == slotId && i.ParentId == parentId);
    }

    private string? GetId(Item? item)
    {
        return item?.Template.ToString();
    }

    private string? GetName(Item? item)
    {
        return item == null ? null : CleanName(itemHelper.GetItemName(item.Template));
    }

    private static string? CleanName(string? name)
    {
        // Mainly because some mods, including my own add color tags to items
        return string.IsNullOrWhiteSpace(name) ? name : _htmlTagRegex.Replace(name, string.Empty);
    }

    private int? GetPlateClass(Item? plate)
    {
        if (plate == null)
        {
            return null;
        }

        var item = itemHelper.GetItem(plate.Template).Value;
        return item?.Properties.ArmorClass;
    }

    private int GetGrenadeCount(IEnumerable<Item> botInventory)
    {
        return botInventory.Count(i => _grenadeList.Contains(i.Template));
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex MyRegex();
}
