using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 90011)]
public class BotBlacklistService(ApbsLogger apbsLogger, BotBlacklistHelper botBlacklistHelper, ItemImportTierHelper itemImportTierHelper)
    : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        apbsLogger.Debug("BotBlacklistService.OnLoad()");
        RunBlacklisting();
        return Task.CompletedTask;
    }

    public void RunBlacklisting(ImportRunContext? run = null)
    {
        using var loggingScope = run?.IsPreview == true ? apbsLogger.SuppressLogging() : null;
        RunWeaponBlacklist(run);
        RunEquipmentBlacklist(run);
        RunAmmoBlacklist(run);
        RunAttachmentBlacklist(run);
        RunClothingBlacklist(run);
    }

    private void RunWeaponBlacklist(ImportRunContext? run)
    {
        for (var tier = 1; tier <= 7; tier++)
        {
            var currentTierBlacklist = botBlacklistHelper.GetWeaponBlacklistTierData(tier, run?.Blacklist);
            var currentEquipmentTierData = itemImportTierHelper.GetEquipmentTierData(tier, run);

            foreach (var (name, data) in currentEquipmentTierData.GetNamedBots())
            {
                var botType = name.ToLowerInvariant();

                foreach (var item in currentTierBlacklist ?? [])
                {
                    var slotsToRemove = new[]
                    {
                        ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange,
                        ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange,
                        ApbsEquipmentSlots.SecondPrimaryWeapon_LongRange,
                        ApbsEquipmentSlots.SecondPrimaryWeapon_ShortRange,
                        ApbsEquipmentSlots.Holster,
                        ApbsEquipmentSlots.Scabbard,
                    };

                    var removedFrom = new List<string>();
                    var blockedFrom = new List<string>();

                    foreach (var slot in slotsToRemove)
                    {
                        if (!data.Equipment.TryGetValue(slot, out var weaponList) || !weaponList.TryGetValue(item, out var weight))
                        {
                            continue;
                        }

                        var isRequiredPrimary =
                            slot is ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange or ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange;
                        var wouldEmptySlot = isRequiredPrimary
                            ? double.IsFinite(weight)
                                && weight > 0
                                && !weaponList.Any(weapon => weapon.Key != item && double.IsFinite(weapon.Value) && weapon.Value > 0)
                            : weaponList.Count == 1;
                        if (wouldEmptySlot)
                        {
                            blockedFrom.Add(slot.ToString());
                            continue;
                        }

                        if (weaponList.Remove(item))
                        {
                            removedFrom.Add(slot.ToString());
                        }
                    }

                    if (removedFrom.Count > 0)
                    {
                        apbsLogger.Debug(
                            $"[WEAPON BLACKLIST] Removed {item} from Tier {tier} slot(s): {string.Join(", ", removedFrom)} on bot: {botType}"
                        );
                    }

                    if (blockedFrom.Count > 0)
                    {
                        apbsLogger.Warning(
                            $"[WEAPON BLACKLIST] Could NOT remove {item} from Tier {tier} because no usable weapon would remain in slot(s): {string.Join(", ", blockedFrom)} on bot: {botType}"
                        );
                    }
                }
            }
        }
    }

    private void RunEquipmentBlacklist(ImportRunContext? run)
    {
        for (var tier = 1; tier <= 7; tier++)
        {
            var currentTierBlacklist = botBlacklistHelper.GetEquipmentBlacklistTierData(tier, run?.Blacklist);
            var currentEquipmentTierData = itemImportTierHelper.GetEquipmentTierData(tier, run);

            foreach (var (name, data) in currentEquipmentTierData.GetNamedBots())
            {
                var botType = name.ToLowerInvariant();

                foreach (var item in currentTierBlacklist ?? [])
                {
                    var slotsToRemove = new[]
                    {
                        ApbsEquipmentSlots.ArmBand,
                        ApbsEquipmentSlots.ArmorVest,
                        ApbsEquipmentSlots.ArmouredRig,
                        ApbsEquipmentSlots.Backpack,
                        ApbsEquipmentSlots.Earpiece,
                        ApbsEquipmentSlots.Eyewear,
                        ApbsEquipmentSlots.FaceCover,
                        ApbsEquipmentSlots.Headwear,
                        ApbsEquipmentSlots.TacticalVest,
                    };

                    var removedFrom = new List<string>();
                    var blockedFrom = new List<string>();

                    foreach (var slot in slotsToRemove)
                    {
                        if (!data.Equipment.TryGetValue(slot, out var equipmentList) || equipmentList.Count == 0)
                        {
                            continue;
                        }

                        if (equipmentList.ContainsKey(item) && equipmentList.Count == 1)
                        {
                            blockedFrom.Add(slot.ToString());
                            continue;
                        }

                        if (equipmentList.Remove(item))
                        {
                            removedFrom.Add(slot.ToString());
                        }
                    }

                    if (removedFrom.Count > 0)
                    {
                        apbsLogger.Debug(
                            $"[EQUIPMENT BLACKLIST] Removed {item} from Tier {tier} slot(s): {string.Join(", ", removedFrom)} on bot: {botType}"
                        );
                    }

                    if (blockedFrom.Count > 0)
                    {
                        apbsLogger.Warning(
                            $"[EQUIPMENT BLACKLIST] Could NOT remove {item} from Tier {tier} because it was the only item left in slot(s): {string.Join(", ", blockedFrom)} on bot: {botType}"
                        );
                    }
                }
            }
        }
    }

    private void RunAmmoBlacklist(ImportRunContext? run)
    {
        for (var tier = 1; tier <= 7; tier++)
        {
            var currentTierBlacklist = botBlacklistHelper.GetAmmoBlacklistTierData(tier, run?.Blacklist);
            var currentAmmoTierData = itemImportTierHelper.GetAmmoTierData(tier, run: run);

            foreach (var item in currentTierBlacklist)
            {
                RemoveAmmo(currentAmmoTierData.ScavAmmo, "Scav", item, tier);
                RemoveAmmo(currentAmmoTierData.PmcAmmo, "Pmc", item, tier);
                RemoveAmmo(currentAmmoTierData.BossAmmo, "Boss", item, tier);
            }
        }
    }

    private void RemoveAmmo(
        Dictionary<string, Dictionary<MongoId, double>> dictionary,
        string botType,
        MongoId ammoToRemove,
        int tierToRemove
    )
    {
        var itemRemoved = false;

        // This is only a list because maybe someone's preset is stupid and puts an ammo in multiple calibers, which would break anyway but oh well
        var blockedRemovals = new List<string>();

        foreach (var (caliberName, ammoDict) in dictionary)
        {
            if (ammoDict.ContainsKey(ammoToRemove) && ammoDict.Count == 1)
            {
                blockedRemovals.Add(caliberName);
                continue;
            }
            if (ammoDict.Count > 1 && ammoDict.Remove(ammoToRemove))
            {
                itemRemoved = true;
            }
        }

        if (itemRemoved)
        {
            apbsLogger.Debug($"[AMMO BLACKLIST] Removed {ammoToRemove} from Tier: {tierToRemove}");
        }

        if (blockedRemovals.Count > 0)
        {
            apbsLogger.Warning(
                $"[AMMO BLACKLIST] Could NOT remove {ammoToRemove} from Tier: {tierToRemove} because it was the only ammo left in caliber(s): {string.Join(", ", blockedRemovals)} for {botType}"
            );
        }
    }

    private void RunAttachmentBlacklist(ImportRunContext? run)
    {
        for (var tier = 1; tier <= 7; tier++)
        {
            var currentTierBlacklist = botBlacklistHelper.GetAttachmentBlacklistTierData(tier, run?.Blacklist);
            var currentAttachmentData = itemImportTierHelper.GetModsTierData(tier, run: run);

            foreach (var item in currentTierBlacklist)
            {
                RemoveAttachment(currentAttachmentData, item, tier);
            }
        }
    }

    private void RemoveAttachment(Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> dictionary, MongoId itemToRemove, int tier)
    {
        var removedFrom = new List<string>();
        var blockedRemovals = new List<string>();

        foreach (var (primaryItem, innerDictionary) in dictionary)
        {
            if (innerDictionary.Count == 0)
            {
                continue;
            }

            foreach (var (slot, modSet) in innerDictionary)
            {
                if (modSet.Count == 0)
                {
                    continue;
                }
                if (modSet.Count == 1 && modSet.Contains(itemToRemove))
                {
                    blockedRemovals.Add($"{primaryItem}:{slot}");
                    continue;
                }

                if (modSet.Remove(itemToRemove))
                {
                    removedFrom.Add($"{primaryItem}:{slot}");
                }
            }
        }

        if (removedFrom.Count > 0)
        {
            apbsLogger.Debug(
                $"[ATTACHMENT BLACKLIST] Removed {itemToRemove} in tier {tier} from {removedFrom.Count} items: {string.Join(", ", removedFrom)}"
            );
        }

        if (blockedRemovals.Count > 0)
        {
            apbsLogger.Warning(
                $"[ATTACHMENT BLACKLIST] Could NOT remove {itemToRemove} from Tier {tier} because it was the only mod left in slot(s): {string.Join(", ", blockedRemovals)}"
            );
        }
    }

    private void RunClothingBlacklist(ImportRunContext? run)
    {
        for (var tier = 1; tier <= 7; tier++)
        {
            var currentTierBlacklist = botBlacklistHelper.GetClothingBlacklistTierData(tier, run?.Blacklist);
            var currentAppearanceData = itemImportTierHelper.GetAppearanceTierData(tier, run);

            foreach (var item in currentTierBlacklist)
            {
                ProcessAppearanceDict(currentAppearanceData.PmcUsec, item, tier, "USEC");
                ProcessAppearanceDict(currentAppearanceData.PmcBear, item, tier, "BEAR");

                ProcessSeason(currentAppearanceData.SpringEarly, item, tier, "SpringEarly");
                ProcessSeason(currentAppearanceData.Spring, item, tier, "Spring");
                ProcessSeason(currentAppearanceData.Summer, item, tier, "Summer");
                ProcessSeason(currentAppearanceData.Autumn, item, tier, "Autumn");
                ProcessSeason(currentAppearanceData.Winter, item, tier, "Winter");
            }
        }
    }

    private void ProcessAppearanceDict(Dictionary<string, Appearance> dictionary, MongoId item, int tier, string label)
    {
        var removedFrom = new List<string>();
        var blockedRemovals = new List<string>();

        if (dictionary.TryGetValue("appearance", out var appearanceData))
        {
            RemoveFromAppearance(appearanceData, item, $"{label}", removedFrom, blockedRemovals);
        }

        if (removedFrom.Count > 0)
        {
            apbsLogger.Debug($"[CLOTHING BLACKLIST] Removed {item} from Tier {tier}: {string.Join(", ", removedFrom)}");
        }

        if (blockedRemovals.Count > 0)
        {
            apbsLogger.Debug(
                $"[CLOTHING BLACKLIST] Could NOT remove {item} from Tier {tier} because it was the only option in: {string.Join(", ", blockedRemovals)}"
            );
        }
    }

    private void RemoveFromAppearance(
        Appearance appearance,
        MongoId itemToRemove,
        string context,
        List<string> removedFrom,
        List<string> blockedRemovals
    )
    {
        RemoveAppearanceItem(appearance.Body, itemToRemove, $"{context}:Body", removedFrom, blockedRemovals);
        RemoveAppearanceItem(appearance.Feet, itemToRemove, $"{context}:Feet", removedFrom, blockedRemovals);
        RemoveAppearanceItem(appearance.Hands, itemToRemove, $"{context}:Hands", removedFrom, blockedRemovals);
        RemoveAppearanceItem(appearance.Head, itemToRemove, $"{context}:Head", removedFrom, blockedRemovals);
    }

    private void RemoveAppearanceItem(
        Dictionary<MongoId, double> pool,
        MongoId item,
        string label,
        List<string> removedFrom,
        List<string> blockedRemovals
    )
    {
        if (pool.Count == 0)
        {
            return;
        }

        if (pool.ContainsKey(item) && pool.Count == 1)
        {
            blockedRemovals.Add(label);
            return;
        }

        if (pool.Remove(item))
        {
            removedFrom.Add(label);
        }
    }

    private void ProcessSeason(SeasonAppearance season, MongoId item, int tier, string seasonName)
    {
        ProcessAppearanceDict(season.PmcUsec, item, tier, $"{seasonName}:USEC");
        ProcessAppearanceDict(season.PmcBear, item, tier, $"{seasonName}:BEAR");
    }
}
