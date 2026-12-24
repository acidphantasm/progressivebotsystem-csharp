using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Enums;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 90012)]
public class BotEventService(DataLoader dataLoader, DateHelper dateHelper, ApbsLogger apbsLogger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        apbsLogger.Debug("BotEventService.OnLoad()");
        ApplyEvents();
        return Task.CompletedTask;
    }

    public void ApplyEvents()
    {
        EnableHalloweenEvent();
        EnableChristmasEvent();
    }

    private void EnableHalloweenEvent()
    {
        if (!dateHelper.IsHalloweenEnabled())
        {
            return;
        }
        for (var i = 1; i <= 7; i++)
        {
            var equipmentData = GetTierEquipmentData(i);
            foreach (var bot in equipmentData.GetAllBots())
            {
                bot.Equipment[ApbsEquipmentSlots.Headwear] = new Dictionary<MongoId, double>
                {
                    [ItemTpl.HELMET_JACKOLANTERN_TACTICAL_PUMPKIN] = 1,
                };
            }

            var chanceData = GetTierChancesData(i);
            foreach (var bot in chanceData.GetAllBots())
            {
                bot.Chances.EquipmentChances["Headwear"] = 100;
                bot.Chances.EquipmentChances["Earpiece"] = 0;
                bot.Chances.EquipmentChances["FaceCover"] = 0;
                bot.Chances.EquipmentChances["Eyewear"] = 0;
            }
        }
        apbsLogger.Warning("AI seems to be dressing up for the occasion!");
    }

    private void EnableChristmasEvent()
    {
        if (!dateHelper.IsChristmasEnabled())
        {
            return;
        }
        for (var i = 1; i <= 7; i++)
        {
            var equipmentData = GetTierEquipmentData(i);
            foreach (var bot in equipmentData.GetAllBots())
            {
                bot.Equipment[ApbsEquipmentSlots.Headwear] = new Dictionary<MongoId, double>
                {
                    [ItemTpl.HELMET_MASKA1SCH_BULLETPROOF_HELMET_CHRISTMAS_EDITION] = 1,
                };
                bot.Equipment[ApbsEquipmentSlots.ArmorVest] = new Dictionary<MongoId, double>
                {
                    [ItemTpl.ARMOR_6B13_M_ASSAULT_ARMOR_CHRISTMAS_EDITION] = 1,
                };
                bot.Equipment[ApbsEquipmentSlots.TacticalVest] = new Dictionary<MongoId, double>
                {
                    [ItemTpl.CHESTRIG_BLACKROCK_CHEST_RIG_GRAY] = 1,
                };
                bot.Equipment[ApbsEquipmentSlots.Backpack] = new Dictionary<MongoId, double> { [ItemTpl.BACKPACK_SANTAS_BAG] = 1 };
            }

            var modsData = GetTierModsData(i);
            if (modsData.TryGetValue(ItemTpl.HELMET_MASKA1SCH_BULLETPROOF_HELMET_CHRISTMAS_EDITION, out var killaChristmasHelmet))
            {
                killaChristmasHelmet["mod_equipment"] = [ItemTpl.FACESHIELDS_MASKA1SCH_FACE_SHIELD_KILLA_EDITION];
            }

            var chanceData = GetTierChancesData(i);
            foreach (var bot in chanceData.GetAllBots())
            {
                bot.Chances.EquipmentChances["Headwear"] = 100;
                bot.Chances.EquipmentChances["ArmorVest"] = 100;
                bot.Chances.EquipmentChances["TacticalVest"] = 100;
                bot.Chances.EquipmentChances["Backpack"] = 100;
                bot.Chances.EquipmentChances["FaceCover"] = 0;
                bot.Chances.EquipmentChances["Eyewear"] = 0;
                bot.Chances.EquipmentChances["Earpiece"] = 0;
                bot.Chances.EquipmentModsChances["back_plate"] = 100;
                bot.Chances.EquipmentModsChances["front_plate"] = 100;
                bot.Chances.EquipmentModsChances["left_side_plate"] = 100;
                bot.Chances.EquipmentModsChances["right_side_plate"] = 100;
                bot.Chances.EquipmentModsChances["mod_equipment"] = 100;
            }
        }
        apbsLogger.Warning("IT IS CHRISTMAS TIME? Where's my gift?");
    }

    private EquipmentTierData GetTierEquipmentData(int tier)
    {
        return !dataLoader.AllTierDataDirty.Tiers.TryGetValue(tier, out var tierData)
            ? throw new ArgumentOutOfRangeException(nameof(tier), $"Tier {tier} is invalid.")
            : tierData.EquipmentData;
    }

    private ChancesTierData GetTierChancesData(int tier)
    {
        return !dataLoader.AllTierDataDirty.Tiers.TryGetValue(tier, out var tierData)
            ? throw new ArgumentOutOfRangeException(nameof(tier), $"Tier {tier} is invalid.")
            : tierData.ChancesData;
    }

    private Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> GetTierModsData(int tier)
    {
        return !dataLoader.AllTierDataDirty.Tiers.TryGetValue(tier, out var tierData)
            ? throw new ArgumentOutOfRangeException(nameof(tier), $"Tier {tier} is invalid.")
            : tierData.ModsData;
    }
}
