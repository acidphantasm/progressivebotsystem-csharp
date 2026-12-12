using System.Numerics;
using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils.Cloners;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton)]
public class ConfigBaselineService(BotTable botTable, BotConfig botConfig, PmcConfig pmcConfig, ICloner cloner, ApbsLogger apbsLogger)
{
    private readonly List<Action> _configRestores = [];
    private readonly List<Action> _importRestores = [];
    private List<TemplateItem> _belts = [];
    private bool _configCaptured;
    private bool _importCaptured;

    public void CaptureImportBaseline(IEnumerable<TemplateItem> belts)
    {
        if (_importCaptured)
        {
            return;
        }

        _belts = belts.ToList();
        foreach (var belt in _belts)
        {
            if (belt.Properties is not { } properties)
            {
                continue;
            }

            Capture(_importRestores, properties.Unlootable, value => properties.Unlootable = value);
            Capture(_importRestores, properties.UnlootableFromSide, value => properties.UnlootableFromSide = value);
            Capture(_importRestores, properties.UnlootableFromSlot, value => properties.UnlootableFromSlot = value);
        }

        _importCaptured = true;
        apbsLogger.Debug("[BASELINE] Captured import template values.");
    }

    public void CaptureBotBaseline()
    {
        if (_configCaptured)
        {
            return;
        }

        Capture(_configRestores, pmcConfig.ForceArmband.Enabled, value => pmcConfig.ForceArmband.Enabled = value);
        CaptureRange(pmcConfig.LooseWeaponInBackpackLootMinMax);
        CaptureCollection(pmcConfig.BackpackLoot.Blacklist);
        CaptureCollection(pmcConfig.VestLoot.Blacklist);
        CaptureCollection(pmcConfig.PocketLoot.Blacklist);
        foreach (var edition in new[] { "standard", "left_behind", "prepare_for_escape", "edge_of_darkness", "unheard_edition" })
        {
            CaptureEntry(pmcConfig.GameVersionWeight, edition);
        }

        CaptureEntry(botConfig.ItemSpawnLimits, "pmc");
        Capture(_configRestores, botConfig.SecureContainerAmmoStackCount, value => botConfig.SecureContainerAmmoStackCount = value);
        if (botConfig.CurrencyStackSize.TryGetValue("assault", out var currencies))
        {
            CaptureEntry(currencies, ItemTpl.MONEY_ROUBLES.ToString());
        }
        else
        {
            CaptureEntry(botConfig.CurrencyStackSize, "assault");
        }

        foreach (
            var role in PmcBots
                .Roles.Concat(ScavBots.Roles)
                .Concat(BossBots.Roles)
                .Concat(FollowerBots.Roles)
                .Concat(SpecialBots.Roles)
                .Distinct()
        )
        {
            var disabled = botConfig.DisableLootOnBotTypes.Contains(role);
            _configRestores.Add(() =>
            {
                if (disabled)
                {
                    botConfig.DisableLootOnBotTypes.Add(role);
                }
                else
                {
                    botConfig.DisableLootOnBotTypes.Remove(role);
                }
            });
        }

        foreach (var (role, equipment) in botConfig.Equipment)
        {
            if (equipment is null || !IsManagedRole(role))
            {
                continue;
            }

            Capture(_configRestores, equipment.Randomisation, value => equipment.Randomisation = value);
            Capture(_configRestores, equipment.WeightingAdjustmentsByBotLevel, value => equipment.WeightingAdjustmentsByBotLevel = value);
            Capture(_configRestores, equipment.FilterPlatesByLevel, value => equipment.FilterPlatesByLevel = value);
            Capture(_configRestores, equipment.ArmorPlateWeighting, value => equipment.ArmorPlateWeighting = value);
            Capture(_configRestores, equipment.FaceShieldIsActiveChancePercent, value => equipment.FaceShieldIsActiveChancePercent = value);
            Capture(_configRestores, equipment.LightIsActiveDayChancePercent, value => equipment.LightIsActiveDayChancePercent = value);
            Capture(_configRestores, equipment.LightIsActiveNightChancePercent, value => equipment.LightIsActiveNightChancePercent = value);
            Capture(_configRestores, equipment.LaserIsActiveChancePercent, value => equipment.LaserIsActiveChancePercent = value);
            Capture(_configRestores, equipment.NvgIsActiveChanceDayPercent, value => equipment.NvgIsActiveChanceDayPercent = value);
            Capture(_configRestores, equipment.NvgIsActiveChanceNightPercent, value => equipment.NvgIsActiveChanceNightPercent = value);
            if (equipment.WeaponModLimits is { } limits)
            {
                Capture(_configRestores, limits.ScopeLimit, value => limits.ScopeLimit = value);
                Capture(_configRestores, limits.LightLaserLimit, value => limits.LightLaserLimit = value);
            }
            else
            {
                _configRestores.Add(() => equipment.WeaponModLimits = null);
            }

            if (role == "pmc")
            {
                Capture(_configRestores, equipment.WeaponSightWhitelist, value => equipment.WeaponSightWhitelist = value);
                Capture(_configRestores, equipment.WeaponSlotIdsToMakeRequired, value => equipment.WeaponSlotIdsToMakeRequired = value);
            }
        }

        foreach (var (role, durability) in botConfig.Durability.BotDurabilities)
        {
            if (!IsManagedRole(role))
            {
                continue;
            }

            CaptureWeaponDurability(durability.Weapon);
            var armor = durability.Armor;
            Capture(_configRestores, armor.LowestMaxPercent, value => armor.LowestMaxPercent = value);
            Capture(_configRestores, armor.HighestMaxPercent, value => armor.HighestMaxPercent = value);
            Capture(_configRestores, armor.MinDelta, value => armor.MinDelta = value);
            Capture(_configRestores, armor.MaxDelta, value => armor.MaxDelta = value);
            Capture(_configRestores, armor.MinLimitPercent, value => armor.MinLimitPercent = value);
        }

        CaptureWeaponDurability(botConfig.Durability.Pmc.Weapon);
        var pmcArmor = botConfig.Durability.Pmc.Armor;
        Capture(_configRestores, pmcArmor.LowestMaxPercent, value => pmcArmor.LowestMaxPercent = value);
        Capture(_configRestores, pmcArmor.HighestMaxPercent, value => pmcArmor.HighestMaxPercent = value);
        Capture(_configRestores, pmcArmor.MinDelta, value => pmcArmor.MinDelta = value);
        Capture(_configRestores, pmcArmor.MaxDelta, value => pmcArmor.MaxDelta = value);
        Capture(_configRestores, pmcArmor.MinLimitPercent, value => pmcArmor.MinLimitPercent = value);

        foreach (var (role, bot) in botTable.Types)
        {
            if (bot is null)
            {
                continue;
            }

            CaptureRange(bot.BotExperience.Level);
            foreach (var parts in bot.BotHealth.BodyParts)
            {
                CaptureRange(parts.Head);
                CaptureRange(parts.Chest);
                CaptureRange(parts.Stomach);
                CaptureRange(parts.LeftArm);
                CaptureRange(parts.RightArm);
                CaptureRange(parts.LeftLeg);
                CaptureRange(parts.RightLeg);
            }

            if (role is not ("usec" or "bear" or "pmcusec" or "pmcbear"))
            {
                CaptureDictionary(bot.BotSkills.Common);
            }
            if (IsConfiguredRole(role))
            {
                CaptureEntry(botConfig.LootItemResourceRandomization, role);
                CaptureDictionary(bot.BotInventory.Items.Backpack);
                CaptureDictionary(bot.BotInventory.Items.Pockets);
                CaptureDictionary(bot.BotInventory.Items.TacticalVest);
                if (role is "pmcbear" or "pmcusec")
                {
                    CaptureDictionary(bot.BotInventory.Items.SpecialLoot);
                }
            }
        }

        _configCaptured = true;
        apbsLogger.Debug("[BASELINE] Captured bot and server config values.");
    }

    public Action CaptureRollback()
    {
        var snapshot = new ConfigBaselineService(botTable, botConfig, pmcConfig, cloner, apbsLogger);
        snapshot.CaptureImportBaseline(_belts);
        snapshot.CaptureBotBaseline();
        return snapshot.Restore;
    }

    public void Restore()
    {
        foreach (var restore in _importRestores)
        {
            restore();
        }
        foreach (var restore in _configRestores)
        {
            restore();
        }

        if (_importRestores.Count > 0 || _configRestores.Count > 0)
        {
            apbsLogger.Debug("[BASELINE] Restored startup values before config reapply.");
        }
    }

    private static bool IsManagedRole(string role)
    {
        return !AlwaysDisabledBots.Roles.Contains(role) && !EventBots.Roles.Contains(role) && IsConfiguredRole(role);
    }

    private static bool IsConfiguredRole(string role)
    {
        return PmcBots.Roles.Contains(role)
            || ScavBots.Roles.Contains(role)
            || BossBots.Roles.Contains(role)
            || FollowerBots.Roles.Contains(role)
            || SpecialBots.Roles.Contains(role);
    }

    private void CaptureWeaponDurability(WeaponDurability weapon)
    {
        Capture(_configRestores, weapon.LowestMax, value => weapon.LowestMax = value);
        Capture(_configRestores, weapon.HighestMax, value => weapon.HighestMax = value);
        Capture(_configRestores, weapon.MinDelta, value => weapon.MinDelta = value);
        Capture(_configRestores, weapon.MaxDelta, value => weapon.MaxDelta = value);
        Capture(_configRestores, weapon.MinLimitPercent, value => weapon.MinLimitPercent = value);
    }

    private void CaptureRange<T>(MinMax<T> range)
        where T : IMinMaxValue<T>
    {
        Capture(_configRestores, range.Min, value => range.Min = value);
        Capture(_configRestores, range.Max, value => range.Max = value);
    }

    private void Capture<T>(List<Action> restores, T value, Action<T> restore)
    {
        var original = cloner.Clone(value);
        restores.Add(() => restore(cloner.Clone(original)!));
    }

    private void CaptureEntry<TKey, TValue>(IDictionary<TKey, TValue> dictionary, TKey key)
        where TKey : notnull
    {
        var existed = dictionary.TryGetValue(key, out var value);
        var original = cloner.Clone(value);
        _configRestores.Add(() =>
        {
            if (existed)
            {
                dictionary[key] = cloner.Clone(original)!;
            }
            else
            {
                dictionary.Remove(key);
            }
        });
    }

    private void CaptureDictionary<TKey, TValue>(IDictionary<TKey, TValue> dictionary)
        where TKey : notnull
    {
        var original = cloner.Clone(dictionary.ToDictionary())!;
        _configRestores.Add(() =>
        {
            dictionary.Clear();
            foreach (var (key, value) in cloner.Clone(original)!)
            {
                dictionary[key] = value;
            }
        });
    }

    private void CaptureCollection<T>(ICollection<T> collection)
    {
        var original = cloner.Clone(collection.ToList())!;
        _configRestores.Add(() =>
        {
            collection.Clear();
            foreach (var value in cloner.Clone(original)!)
            {
                collection.Add(value);
            }
        });
    }
}
