using System.Collections.Concurrent;
using System.Diagnostics;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 69)]
public class ItemImportService(
    ApbsLogger apbsLogger,
    ItemImportHelper itemImportHelper,
    ItemImportTierHelper itemImportTierHelper,
    TemplateTable templateTable,
    ItemHelper itemHelper
) : IOnLoad
{
    private readonly Lock _ammoLock = new();

    private readonly Lock _equipmentLock = new();

    private readonly ConcurrentDictionary<MongoId, byte> _loggedRecursiveItems = new();
    private readonly Lock _modsLock = new();

    private readonly ConcurrentDictionary<MongoId, byte> _mountedHeadphones = new();

    private readonly ConcurrentDictionary<(MongoId ParentId, string Slot, MongoId ChildId, int Tier), byte> _processedModCombos = new();
    private readonly ConcurrentDictionary<
        (MongoId ParentId, string Slot, MongoId ChildId, int Tier),
        byte
    > _processedVanillaWeaponModCombos = new();

    private readonly ConcurrentDictionary<ApbsEquipmentSlots, int> _slotImportCounts = new();
    private readonly bool _testMode = false;
    private readonly ConcurrentDictionary<MongoId, byte> _uniqueAmmo = new();
    private readonly ConcurrentDictionary<string, byte> _uniqueCalibers = new();

    private readonly ConcurrentDictionary<MongoId, byte> _uniqueEquipment = new();
    private readonly ConcurrentDictionary<MongoId, byte> _uniqueEquipmentAttachments = new();

    private readonly ConcurrentDictionary<MongoId, byte> _uniqueVanillaWeaponModAttachment = new();
    private readonly ConcurrentDictionary<MongoId, byte> _uniqueWeaponAttachments = new();

    private readonly ConcurrentDictionary<MongoId, byte> _uniqueWeapons = new();
    private int _ammoPoolEntries;
    private Dictionary<(ApbsEquipmentSlots Slot, int Tier, string BotType), (double WeightSum, int ItemCount)> _baselineSlotData = new();

    private int _bearClothingCounter;
    private int _caliberCounter;
    private int _equipmentAttachmentCounter;
    private int _equipmentCounter;
    private int _usecClothingCounter;
    private int _vanillaWeaponModAttachmentCounter;
    private int _weaponAttachmentCounter;
    private int _weaponCounter;

    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        ClearImportData();
        if (itemImportHelper.ShouldSkipImport())
        {
            return;
        }

        try
        {
            var stopwatch = Stopwatch.StartNew();

            itemImportHelper.ValidateConfig();
            await itemImportHelper.BuildVanillaDictionaries();
            itemImportHelper.BuildVanillaAttachmentTierLookup();

            ImportEquipmentBySlot();

            stopwatch.Stop();
            LogImportSummary(stopwatch.ElapsedMilliseconds);
        }
        finally
        {
            ClearImportData();
        }
    }

    /// <summary>
    ///     Log a summary of all imported content, including counts for weapons,
    ///     equipment, calibers, clothing and attachment combinations.
    /// </summary>
    /// <param name="elapsedMs">Total import duration in milliseconds.</param>
    private void LogImportSummary(long elapsedMs)
    {
        var rows = new List<(string Name, int Count)>
        {
            ("Calibers", _caliberCounter),
            ("Ammo Templates", _uniqueAmmo.Count),
            ("Ammo Pool Entries", _ammoPoolEntries),
            ("Weapons", _weaponCounter),
            ("Weapon Attachments", _weaponAttachmentCounter),
            ("Vanilla Attachments", _vanillaWeaponModAttachmentCounter),
            ("Equipment", _equipmentCounter),
            ("Equipment Attachments", _equipmentAttachmentCounter),
            ("Bear Clothing", _bearClothingCounter),
            ("USEC Clothing", _usecClothingCounter),
        }
            .Where(x =>
                x.Count > 0
                || ModConfig.Config.CompatibilityConfig.EnableModdedAmmoForExistingCalibers
                    && x.Name.StartsWith("Ammo", StringComparison.Ordinal)
            )
            .ToList();

        apbsLogger.Success($"[IMPORT] Completed in {elapsedMs:N0}ms");

        if (rows.Count > 0)
        {
            apbsLogger.Success("[IMPORT] --------------------------------");

            foreach (var row in rows)
            {
                apbsLogger.Success($"[IMPORT] {row.Name, -22} {row.Count, 8:N0}");
            }

            apbsLogger.Success("[IMPORT] --------------------------------");
        }

        if (_processedModCombos.Count > 0)
        {
            apbsLogger.Success($"[IMPORT] {"Attachment Combos", -22} {_processedModCombos.Count, 8:N0}");

            var tierSummary = string.Join(
                " | ",
                _processedModCombos.Keys.GroupBy(x => x.Tier).OrderBy(x => x.Key).Select(g => $"T{g.Key}:{g.Count():N0}")
            );

            apbsLogger.Success($"[IMPORT] {tierSummary}");
        }
    }

    /// <summary>
    ///     Reset all import tracking counters and cached import state after the
    ///     import process has completed.
    /// </summary>
    private void ClearImportData()
    {
        _caliberCounter = 0;
        _ammoPoolEntries = 0;
        _weaponCounter = 0;
        _weaponAttachmentCounter = 0;
        _vanillaWeaponModAttachmentCounter = 0;
        _equipmentCounter = 0;
        _equipmentAttachmentCounter = 0;
        _bearClothingCounter = 0;
        _usecClothingCounter = 0;

        _uniqueCalibers.Clear();
        _uniqueAmmo.Clear();
        _uniqueWeapons.Clear();
        _uniqueWeaponAttachments.Clear();
        _uniqueVanillaWeaponModAttachment.Clear();
        _uniqueEquipment.Clear();
        _uniqueEquipmentAttachments.Clear();

        _processedModCombos.Clear();
        _processedVanillaWeaponModCombos.Clear();

        _loggedRecursiveItems.Clear();
        _mountedHeadphones.Clear();
        _slotImportCounts.Clear();
        _baselineSlotData.Clear();
    }

    /// <summary>
    ///     Discover all importable equipment and customization items, build
    ///     baseline weighting data when enabled, and begin the import process.
    /// </summary>
    private void ImportEquipmentBySlot()
    {
        var allItems = templateTable.Items;
        var itemsToImport = allItems.Values.Where(item => itemImportHelper.EquipmentNeedsImporting(item.Id)).ToList();

        foreach (var item in itemsToImport)
        {
            if (itemImportHelper.WeaponOrEquipmentIsVanilla(item.Id))
            {
                continue;
            }

            var weaponSlots = itemImportHelper.GetWeaponSlots(item.Id);
            if (weaponSlots.Count > 0)
            {
                foreach (var weaponSlot in weaponSlots)
                {
                    _slotImportCounts.AddOrUpdate(weaponSlot, 1, (_, count) => count + 1);
                }
                continue;
            }

            var slot = itemImportHelper.ClassifyEquipmentSlot(item, _mountedHeadphones);
            if (slot is null)
            {
                continue;
            }

            _slotImportCounts.AddOrUpdate(slot.Value, 1, (_, count) => count + 1);
        }

        if (ModConfig.Config.CompatibilityConfig.UseDynamicWeaponWeights || ModConfig.Config.CompatibilityConfig.UseDynamicEquipmentWeights)
        {
            BuildBaselineWeights();
        }

        Parallel.ForEach(
            itemsToImport,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) },
            SortAndStartEquipmentImport
        );

        var customizationItems = templateTable.Customization;
        var customizationToImport = customizationItems.Values.Where(itemImportHelper.CustomizationNeedsImporting).ToList();

        foreach (var item in customizationToImport)
        {
            SortAndStartCustomizationImport(item);
        }

        LogPoolComposition();
    }

    /// <summary>
    ///     Log a dynamic weighting summary showing the expected vanilla versus
    ///     modded item distribution for each slot.
    /// </summary>
    private void LogPoolComposition()
    {
        if (!ModConfig.Config.Debug.ModImportTuning.EnableModImportTuningSuccessLogs)
        {
            return;
        }

        if (ModConfig.Config.CompatibilityConfig.EnableModdedAmmoForExistingCalibers || _ammoPoolEntries > 0)
        {
            LogAmmoPoolComposition();
        }

        var dynamicWeapons = ModConfig.Config.CompatibilityConfig.UseDynamicWeaponWeights;
        var dynamicEquipment = ModConfig.Config.CompatibilityConfig.UseDynamicEquipmentWeights;

        if (!dynamicWeapons && !dynamicEquipment)
        {
            return;
        }

        var weaponMultiplier = ModConfig.Config.Debug.ModImportTuning.BotTypeToCheck switch
        {
            var value when value.Equals("pmc", StringComparison.OrdinalIgnoreCase) => ModConfig
                .Config
                .CompatibilityConfig
                .DynamicWeaponWeightMultipliers
                .Pmc,

            var value when value.Equals("scav", StringComparison.OrdinalIgnoreCase) => ModConfig
                .Config
                .CompatibilityConfig
                .DynamicWeaponWeightMultipliers
                .Scav,

            var value when value.Equals("default", StringComparison.OrdinalIgnoreCase) => ModConfig
                .Config
                .CompatibilityConfig
                .DynamicWeaponWeightMultipliers
                .Follower,

            _ => ModConfig.Config.CompatibilityConfig.DynamicWeaponWeightMultipliers.Pmc,
        };

        var botToCheck = ModConfig.Config.Debug.ModImportTuning.BotTypeToCheck;
        var tierToCheck = ModConfig.Config.Debug.ModImportTuning.TierToCheck;

        apbsLogger.Success($"[IMPORT][POOL] Dynamic weighting summary | Bot: {botToCheck} | Tier: {tierToCheck}");
        apbsLogger.Success("[IMPORT][POOL] At 1.0 each modded item matches the average vanilla item weight for that slot.");

        var weaponSlots = new HashSet<ApbsEquipmentSlots>
        {
            ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange,
            ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange,
            ApbsEquipmentSlots.SecondPrimaryWeapon_ShortRange,
            ApbsEquipmentSlots.SecondPrimaryWeapon_LongRange,
            ApbsEquipmentSlots.Holster,
            ApbsEquipmentSlots.Scabbard,
        };

        foreach (var slot in _slotImportCounts.Keys.OrderBy(s => s.ToString()))
        {
            var moddedCount = _slotImportCounts[slot];
            if (moddedCount == 0)
            {
                continue;
            }

            var isWeaponSlot = weaponSlots.Contains(slot);
            var dynamicEnabled = isWeaponSlot ? dynamicWeapons : dynamicEquipment;
            if (!dynamicEnabled)
            {
                continue;
            }

            var (vanillaWeightSum, vanillaCount) = _baselineSlotData.GetValueOrDefault((slot, tierToCheck, botToCheck));
            if (vanillaCount == 0)
            {
                continue;
            }

            var multiplier = isWeaponSlot ? weaponMultiplier : itemImportHelper.GetEquipmentSlotMultiplierPublic(slot);

            var averageVanillaWeight = Math.Round(vanillaWeightSum / vanillaCount, 2);
            var moddedWeightEach = Math.Round(averageVanillaWeight * multiplier, 2);
            var totalWeight = vanillaWeightSum + moddedCount * moddedWeightEach;
            var vanillaShare = Math.Round(vanillaWeightSum / totalWeight * 100, 1);
            var moddedShare = Math.Round(100 - vanillaShare, 1);

            apbsLogger.Success($"[IMPORT][POOL] {slot} | multiplier: {multiplier}");
            apbsLogger.Success($"[IMPORT][POOL]   Vanilla: {vanillaCount} items | Avg weight: {averageVanillaWeight}");
            apbsLogger.Success($"[IMPORT][POOL]   Modded:  {moddedCount} items | Weight each: {moddedWeightEach}");
            apbsLogger.Success($"[IMPORT][POOL]   Split: {vanillaShare}% vanilla / {moddedShare}% modded");
        }
    }

    private void LogAmmoPoolComposition()
    {
        var tuning = ModConfig.Config.Debug.ModImportTuning;
        var tier = Math.Clamp(tuning.TierToCheck, 1, 7);
        var botType = tuning.BotTypeToCheck?.Trim().ToLowerInvariant() switch
        {
            "scav" => "scav",
            "default" or "boss" => "boss",
            _ => "pmc",
        };

        Dictionary<string, Dictionary<MongoId, double>> SelectPool(AmmoTierData data)
        {
            return botType switch
            {
                "scav" => data.ScavAmmo,
                "boss" => data.BossAmmo,
                _ => data.PmcAmmo,
            };
        }

        var baseline = SelectPool(itemImportTierHelper.GetAmmoTierData(tier, true));
        var current = SelectPool(itemImportTierHelper.GetAmmoTierData(tier));
        var reportedCalibers = 0;
        apbsLogger.Success($"[IMPORT][AMMO] Pool weighting summary | Bot: {botType} | Tier: {tier}");

        foreach (var (caliber, rounds) in current.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            baseline.TryGetValue(caliber, out var originalRounds);
            var baseCount = 0;
            var baseWeight = 0.0;
            var importedCount = 0;
            var importedWeight = 0.0;

            foreach (var (id, weight) in rounds)
            {
                if (!double.IsFinite(weight) || weight <= 0 || itemImportHelper.IsBlacklistedViaModConfig(id, tier))
                {
                    continue;
                }

                if (originalRounds?.ContainsKey(id) == true)
                {
                    baseCount++;
                    baseWeight += weight;
                }
                else
                {
                    importedCount++;
                    importedWeight += weight;
                }
            }

            if (importedCount == 0)
            {
                continue;
            }

            reportedCalibers++;
            var importedShare = importedWeight / (baseWeight + importedWeight);
            apbsLogger.Success(
                $"[IMPORT][AMMO] {caliber} | Base: {baseCount} rounds, weight {baseWeight:0.##} | "
                    + $"Imported: {importedCount} rounds, weight {importedWeight:0.##} | Imported share: {importedShare:P1}"
            );
        }

        if (reportedCalibers == 0)
        {
            apbsLogger.Success("[IMPORT][AMMO] No imported rounds in the selected pool.");
        }
    }

    /// <summary>
    ///     Build baseline slot weight statistics from existing vanilla equipment
    ///     pools for use by dynamic weighting calculations.
    /// </summary>
    private void BuildBaselineWeights()
    {
        var baseline = new Dictionary<(ApbsEquipmentSlots, int, string), (double, int)>();

        foreach (var slot in Enum.GetValues<ApbsEquipmentSlots>())
        {
            for (var tier = 1; tier <= 7; tier++)
            {
                var equipmentData = itemImportTierHelper.GetEquipmentTierData(tier);
                baseline[(slot, tier, "pmc")] = GetSlotData(equipmentData.PmcUsec.Equipment, slot);
                baseline[(slot, tier, "scav")] = GetSlotData(equipmentData.Scav.Equipment, slot);
                baseline[(slot, tier, "default")] = GetSlotData(equipmentData.Default.Equipment, slot);
            }
        }

        lock (_equipmentLock)
        {
            _baselineSlotData = baseline;
        }
    }

    /// <summary>
    ///     Calculate the total weight and item count for a specific equipment slot.
    /// </summary>
    /// <param name="equipment">Equipment pool data to inspect.</param>
    /// <param name="slot">Slot to calculate statistics for.</param>
    /// <returns>
    ///     A tuple containing the total weight sum and item count for the slot.
    /// </returns>
    private static (double WeightSum, int ItemCount) GetSlotData(
        Dictionary<ApbsEquipmentSlots, Dictionary<MongoId, double>> equipment,
        ApbsEquipmentSlots slot
    )
    {
        if (!equipment.TryGetValue(slot, out var slotDict) || slotDict.Count == 0)
        {
            return (0, 0);
        }
        return (slotDict.Values.Sum(), slotDict.Count);
    }

    /// <summary>
    ///     Classify an importable item into its appropriate APBS equipment slot
    ///     and start the corresponding weapon or equipment import process.
    /// </summary>
    /// <param name="templateItem">Item being evaluated for import.</param>
    private void SortAndStartEquipmentImport(TemplateItem templateItem)
    {
        var itemId = templateItem.Id;
        var weaponSlots = itemImportHelper.GetWeaponSlots(itemId);
        if (weaponSlots.Count > 0)
        {
            foreach (var slot in weaponSlots)
            {
                AddWeaponToBotData(slot, templateItem);
            }
            return;
        }

        if (itemImportHelper.IsScabbard(itemId))
        {
            AddWeaponToBotData(ApbsEquipmentSlots.Scabbard, templateItem);
            return;
        }

        if (itemHelper.IsOfBaseclass(itemId, BaseClasses.WEAPON))
        {
            apbsLogger.Debug($"[IMPORT] Skipping weapon {itemId}: not allowed in Holster or either primary inventory slot.");
            return;
        }

        if (itemImportHelper.IsHeadwear(itemId))
        {
            AddEquipmentToBotData(ApbsEquipmentSlots.Headwear, templateItem);
            return;
        }

        if (itemImportHelper.IsRigSlot(itemId))
        {
            if (itemImportHelper.IsArmouredRig(templateItem))
            {
                AddEquipmentToBotData(ApbsEquipmentSlots.ArmouredRig, templateItem);
                return;
            }

            AddEquipmentToBotData(ApbsEquipmentSlots.TacticalVest, templateItem);
            return;
        }

        if (itemImportHelper.IsArmourVest(itemId))
        {
            AddEquipmentToBotData(ApbsEquipmentSlots.ArmorVest, templateItem);
            return;
        }

        if (itemImportHelper.IsBackpack(itemId))
        {
            AddEquipmentToBotData(ApbsEquipmentSlots.Backpack, templateItem);
            return;
        }

        if (itemImportHelper.IsFacecover(itemId))
        {
            AddEquipmentToBotData(ApbsEquipmentSlots.FaceCover, templateItem);
            return;
        }

        if (itemImportHelper.IsPackNStrapBelt(itemId))
        {
            if (ModConfig.Config.CompatibilityConfig.PackNStrapUnlootablePmcArmbandBelts)
            {
                itemImportHelper.MarkPackNStrapUnlootable(templateItem);
            }
            AddEquipmentToBotData(ApbsEquipmentSlots.ArmBand, templateItem);
            return;
        }

        if (itemImportHelper.IsArmband(itemId))
        {
            AddEquipmentToBotData(ApbsEquipmentSlots.ArmBand, templateItem);
            return;
        }

        if (itemImportHelper.IsHeadphones(itemId))
        {
            if (_mountedHeadphones.ContainsKey(itemId))
            {
                return;
            }
            if (itemImportHelper.AreHeadphonesMountable(templateItem))
            {
                return;
            }

            AddEquipmentToBotData(ApbsEquipmentSlots.Earpiece, templateItem);
            return;
        }

        if (itemImportHelper.IsEyeglasses(itemId))
        {
            AddEquipmentToBotData(ApbsEquipmentSlots.Eyewear, templateItem);
            return;
        }

        // Log if something managed to make it this far and not get sorted for import.
        apbsLogger.Error(
            $"[IMPORT][EQUIP][FAIL] No Classification Handling. Report This. ItemId: {itemId} | Name: {itemHelper.GetItemName(itemId)}"
        );
    }

    /// <summary>
    ///     Import a clothing customization item into all eligible appearance tiers
    ///     for pmc bots.
    /// </summary>
    /// <param name="templateItem">Customization item to import.</param>
    private void SortAndStartCustomizationImport(CustomizationItem templateItem)
    {
        if (templateItem.Properties.Side.Contains("Bear"))
        {
            _bearClothingCounter++;
        }
        if (templateItem.Properties.Side.Contains("Usec"))
        {
            _usecClothingCounter++;
        }

        var startTier = Math.Clamp(ModConfig.Config.CompatibilityConfig.InitalTierAppearance, 1, 7);
        for (var tier = startTier; tier <= 7; tier++)
        {
            var clothingData = itemImportTierHelper.GetAppearanceTierData(tier);

            if (templateItem.Properties.Side.Contains("Bear"))
            {
                switch (templateItem.Properties.BodyPart)
                {
                    case "Feet":
                        clothingData.PmcBear["appearance"].Feet[templateItem.Id] = 1;
                        break;
                    case "Body":
                        clothingData.PmcBear["appearance"].Body[templateItem.Id] = 1;
                        break;
                }
            }
            if (templateItem.Properties.Side.Contains("Usec"))
            {
                switch (templateItem.Properties.BodyPart)
                {
                    case "Feet":
                        clothingData.PmcUsec["appearance"].Feet[templateItem.Id] = 1;
                        break;
                    case "Body":
                        clothingData.PmcUsec["appearance"].Body[templateItem.Id] = 1;
                        break;
                }
            }
        }
    }

    /// <summary>
    ///     Add a weapon to the appropriate bot equipment pools across all eligible
    ///     tiers, import compatible ammunition, and recursively process supported
    ///     weapon attachments.
    /// </summary>
    /// <param name="slot">Equipment slot the weapon belongs to.</param>
    /// <param name="templateItem">Weapon being imported.</param>
    private void AddWeaponToBotData(ApbsEquipmentSlots slot, TemplateItem templateItem)
    {
        var startTier = Math.Clamp(ModConfig.Config.CompatibilityConfig.InitalTierAppearance, 1, 7);
        var weaponSlotsLength = templateItem.Properties?.Slots?.Count() ?? 0;
        var ammoCaliber = itemImportHelper.GetAmmoCaliber(templateItem);
        var compatibilityConfig = ModConfig.Config.CompatibilityConfig;
        var hasCaliber = !string.IsNullOrEmpty(ammoCaliber);
        var isNewCaliber = hasCaliber && itemImportHelper.AmmoCaliberNeedsAdded(ammoCaliber);
        var importExistingCaliberAmmo = hasCaliber && !isNewCaliber && compatibilityConfig.EnableModdedAmmoForExistingCalibers;
        var moddedAmmoWeight = Math.Clamp(compatibilityConfig.ModdedAmmoWeight, 1, 25);
        var useDynamicAmmoWeights = importExistingCaliberAmmo && compatibilityConfig.UseDynamicAmmoWeights;
        var weaponIsVanilla = itemImportHelper.WeaponOrEquipmentIsVanilla(templateItem.Id);

        for (var tier = startTier; tier <= 7; tier++)
        {
            if (itemImportHelper.IsBlacklistedViaModConfig(templateItem.Id, tier))
            {
                apbsLogger.Debug($"[IMPORT] {templateItem.Id}: Blacklisted Via Mod Config in Tier{tier}");
                continue;
            }

            if (weaponIsVanilla)
            {
                if (compatibilityConfig.EnableModdedAttachments)
                {
                    var context = new ImportContext { RootItemId = templateItem.Id };
                    StartVanillaWeaponModAttachmentImport(templateItem, tier, context);
                }
                if (importExistingCaliberAmmo)
                {
                    ProcessAmmoForWeapon(templateItem, ammoCaliber, tier, moddedAmmoWeight, useDynamicAmmoWeights);
                }
                continue;
            }

            var equipmentData = itemImportTierHelper.GetEquipmentTierData(tier);
            lock (_equipmentLock)
            {
                if (itemImportHelper.IsWttBossWeapon(templateItem.Id))
                {
                    AssignBossWeapon(slot, templateItem.Id, equipmentData, tier);
                }
                else
                {
                    AssignDefaultWeapon(slot, templateItem.Id, equipmentData, tier);
                }
            }

            if (_uniqueWeapons.TryAdd(templateItem.Id, 0))
            {
                Interlocked.Increment(ref _weaponCounter);
            }

            if (isNewCaliber || importExistingCaliberAmmo)
            {
                ProcessAmmoForWeapon(templateItem, ammoCaliber, tier, isNewCaliber ? 1 : moddedAmmoWeight, useDynamicAmmoWeights);
            }
        }

        if (!weaponIsVanilla && weaponSlotsLength > 0)
        {
            var context = new ImportContext { RootItemId = templateItem.Id };
            context.Ancestors.Add(context.RootItemId);
            for (var tier = 1; tier <= 7; tier++)
            {
                StartEquipmentFilterItemImport(templateItem, context, true, tier);
            }
        }

        if (_uniqueWeapons.ContainsKey(templateItem.Id))
        {
            apbsLogger.Debug($"[IMPORT][{slot}] Completed mod import: {templateItem.Id}");
        }
    }

    /// <summary>
    ///     Assign a WTT boss weapon to the equipment pools of all configured boss
    ///     types and optionally add it to standard equipment pools.
    /// </summary>
    /// <param name="slot">Equipment slot the weapon belongs to.</param>
    /// <param name="itemId">Weapon template id.</param>
    /// <param name="equipmentData">Tier data receiving the weapon.</param>
    /// <param name="tier">Tier currently being processed.</param>
    private void AssignBossWeapon(ApbsEquipmentSlots slot, MongoId itemId, EquipmentTierData equipmentData, int tier)
    {
        var assignedBosses = itemImportHelper.BossAssignmentPerWtt(itemId);
        foreach (var boss in assignedBosses)
        {
            var data = boss switch
            {
                "bossbully" => equipmentData.BossBully,
                "bossgluhar" => equipmentData.BossGluhar,
                "bosskilla" => equipmentData.BossKilla,
                "bossknight" => equipmentData.BossKnight,
                "followerbigpipe" => equipmentData.FollowerBigPipe,
                "followerbirdeye" => equipmentData.FollowerBirdeye,
                "bosskojaniy" => equipmentData.BossKojaniy,
                "bosspartisan" => equipmentData.BossPartisan,
                "bosszryachiy" => equipmentData.BossZryachiy,
                _ => throw new InvalidOperationException($"Unknown boss {boss}"),
            };

            if (!data.Equipment.TryGetValue(slot, out var slotDictionary))
            {
                slotDictionary = new Dictionary<MongoId, double>();
                data.Equipment[slot] = slotDictionary;
            }

            var existingCount = slotDictionary.Count;
            var totalWeight = slotDictionary.Values.Sum();
            var averageWeight = existingCount > 0 ? Math.Round(totalWeight / existingCount) : 1.0;

            slotDictionary[itemId] = averageWeight;
        }

        if (ModConfig.Config.CompatibilityConfig.WttArmouryAddBossVariantsToOthers)
        {
            AssignDefaultWeapon(slot, itemId, equipmentData, tier);
        }
    }

    /// <summary>
    ///     Assign a weapon to the default PMC, Scav and default equipment pools
    ///     using slot weights.
    /// </summary>
    /// <param name="slot">Equipment slot the weapon belongs to.</param>
    /// <param name="itemId">Weapon template id.</param>
    /// <param name="equipmentData">Tier data receiving the weapon.</param>
    /// <param name="tier">Tier currently being processed.</param>
    private void AssignDefaultWeapon(ApbsEquipmentSlots slot, MongoId itemId, EquipmentTierData equipmentData, int tier)
    {
        var testId = "67f425638b8cbfdc0cd1b5f2";
        var isTestItem = _testMode && itemId == testId;

        if (isTestItem)
        {
            equipmentData.PmcUsec.Equipment[slot][itemId] = 50000;
            equipmentData.PmcBear.Equipment[slot][itemId] = 50000;
            equipmentData.Scav.Equipment[slot][itemId] = 50000;
            equipmentData.Default.Equipment[slot][itemId] = 50000;
            return;
        }

        var (pmcWeightSum, pmcCount) = _baselineSlotData.GetValueOrDefault((slot, tier, "pmc"));
        var (scavWeightSum, scavCount) = _baselineSlotData.GetValueOrDefault((slot, tier, "scav"));
        var (defaultWeightSum, defaultCount) = _baselineSlotData.GetValueOrDefault((slot, tier, "default"));

        equipmentData.PmcUsec.Equipment[slot][itemId] = itemImportHelper.GetWeaponSlotWeight(slot, "pmc", pmcWeightSum, pmcCount);
        equipmentData.PmcBear.Equipment[slot][itemId] = itemImportHelper.GetWeaponSlotWeight(slot, "pmc", pmcWeightSum, pmcCount);
        equipmentData.Scav.Equipment[slot][itemId] = itemImportHelper.GetWeaponSlotWeight(slot, "scav", scavWeightSum, scavCount);
        equipmentData.Default.Equipment[slot][itemId] = itemImportHelper.GetWeaponSlotWeight(
            slot,
            "default",
            defaultWeightSum,
            defaultCount
        );
    }

    /// <summary>
    ///     Discover and import compatible ammunition for a weapon into the
    ///     appropriate ammunition pools.
    /// </summary>
    /// <param name="templateItem">Weapon being evaluated.</param>
    /// <param name="ammoCaliber">Caliber used by the weapon.</param>
    /// <param name="tier">Tier currently being processed.</param>
    /// <param name="weight">Selection weight for newly imported rounds.</param>
    /// <param name="useDynamicWeights">Whether to calculate weights from the baseline caliber pools.</param>
    private void ProcessAmmoForWeapon(TemplateItem templateItem, string ammoCaliber, int tier, int weight, bool useDynamicWeights)
    {
        var chambers = templateItem.Properties?.Chambers ?? [];
        var filter = chambers.SelectMany(c => c.Properties?.Filters ?? []).Select(f => f.Filter).FirstOrDefault(f => f is { Count: > 0 });

        var ammoIds = filter ?? itemImportHelper.GetCompatibleCartridgesFromMagazineTemplate(templateItem);

        foreach (var ammoId in ammoIds)
        {
            if (!itemImportHelper.AmmoNeedsImporting(ammoId, ammoCaliber) || itemImportHelper.IsBlacklistedViaModConfig(ammoId, tier))
            {
                continue;
            }

            var addedEntries = AddAmmoToBotData(ammoId, ammoCaliber, tier, weight, useDynamicWeights);
            if (addedEntries == 0)
            {
                continue;
            }

            _uniqueAmmo.TryAdd(ammoId, 0);
            Interlocked.Add(ref _ammoPoolEntries, addedEntries);
            if (_uniqueCalibers.TryAdd(ammoCaliber, 0))
            {
                Interlocked.Increment(ref _caliberCounter);
            }

            apbsLogger.Debug($"[IMPORT][T{tier}] Added ammo {ammoId} ({ammoCaliber}) to {addedEntries} bot ammo pool(s).");
        }
    }

    /// <summary>
    ///     Recursively import modded attachments that can be mounted to a vanilla
    ///     weapon while preventing duplicate processing and recursive loops.
    /// </summary>
    /// <param name="parentItem">Current parent item being evaluated.</param>
    /// <param name="tier">Tier currently being processed.</param>
    /// <param name="context">Recursive import state and ancestry tracking.</param>
    private void StartVanillaWeaponModAttachmentImport(TemplateItem parentItem, int tier, ImportContext context)
    {
        var weaponSlots = parentItem.Properties?.Slots?.ToList();
        if (weaponSlots is null || weaponSlots.Count == 0)
        {
            return;
        }

        context.CurrentDepth++;
        context.MaxDepth = Math.Max(context.MaxDepth, context.CurrentDepth);

        try
        {
            foreach (var slot in weaponSlots)
            {
                var slotName = slot.Name;
                if (slotName is null)
                {
                    continue;
                }

                var originalFilters = slot.Properties?.Filters?.FirstOrDefault(x => x.Filter is { Count: > 0 })?.Filter;
                if (originalFilters is null)
                {
                    continue;
                }

                var workingFilters = new HashSet<MongoId>(originalFilters);

                if (workingFilters.Contains(ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP) && ModConfig.Config.CompatibilityConfig.EnableMprSafeGuard)
                {
                    workingFilters.RemoveWhere(id => id != ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP);
                }

                foreach (var childItemId in workingFilters)
                {
                    if (!context.Ancestors.Add(childItemId))
                    {
                        if (_loggedRecursiveItems.TryAdd(childItemId, 0))
                        {
                            var stackStr = string.Join(" -> ", context.ParentStack.Select(x => $"{x.ItemId}({x.SlotName})"));
                            apbsLogger.Error(
                                $"[IMPORT] Detected recursive loop! Root: {context.RootItemId} | Full path: {stackStr} -> {childItemId} (slot '{slotName}')"
                            );
                        }
                        continue;
                    }

                    context.ParentStack.Push((childItemId, slotName));

                    try
                    {
                        var childItem = itemHelper.GetItem(childItemId).Value;
                        if (childItem is null)
                        {
                            continue;
                        }

                        if (itemImportHelper.IsVanillaAttachment(childItem.Id))
                        {
                            continue;
                        }

                        var comboKey = (ParentId: parentItem.Id, Slot: slotName, ChildId: childItem.Id, Tier: tier);
                        if (!_processedVanillaWeaponModCombos.TryAdd(comboKey, 0))
                        {
                            continue;
                        }

                        if (AddModsToBotData(parentItem, childItem, slotName, true, tier, true))
                        {
                            if (_uniqueVanillaWeaponModAttachment.TryAdd(childItem.Id, 0))
                            {
                                Interlocked.Increment(ref _vanillaWeaponModAttachmentCounter);
                            }

                            if (!ModConfig.Config.CompatibilityConfig.EnableModdedWeapons)
                            {
                                StartVanillaWeaponModAttachmentImport(childItem, tier, context);
                            }
                        }
                    }
                    finally
                    {
                        context.ParentStack.Pop();
                        context.Ancestors.Remove(childItemId);
                    }
                }
            }
        }
        finally
        {
            context.CurrentDepth--;
        }
    }

    /// <summary>
    ///     Add an ammunition item to all supported bot ammunition pools for the
    ///     specified caliber and tier.
    /// </summary>
    /// <param name="itemId">Ammunition template id.</param>
    /// <param name="caliber">Caliber the ammunition belongs to.</param>
    /// <param name="tier">Tier currently being processed.</param>
    /// <param name="weight">Selection weight for newly imported rounds.</param>
    /// <param name="useDynamicWeights">Whether to calculate weights from the baseline caliber pools.</param>
    private int AddAmmoToBotData(MongoId itemId, string caliber, int tier, int weight, bool useDynamicWeights)
    {
        var ammoData = itemImportTierHelper.GetAmmoTierData(tier);
        var baseline = useDynamicWeights ? itemImportTierHelper.GetAmmoTierData(tier, true) : null;
        var configuredMultiplier = ModConfig.Config.CompatibilityConfig.DynamicAmmoWeightMultiplier;
        var multiplier = double.IsFinite(configuredMultiplier) ? Math.Clamp(configuredMultiplier, 0.1, 3.0) : 1.0;

        double GetWeight(Dictionary<string, Dictionary<MongoId, double>>? baselinePool)
        {
            if (baselinePool is null || !baselinePool.TryGetValue(caliber, out var rounds))
            {
                return weight;
            }

            var average = rounds
                .Where(round =>
                    double.IsFinite(round.Value) && round.Value > 0 && !itemImportHelper.IsBlacklistedViaModConfig(round.Key, tier)
                )
                .Select(round => round.Value)
                .DefaultIfEmpty(0)
                .Average();
            return average > 0 ? average * multiplier : weight;
        }

        lock (_ammoLock)
        {
            return AddAmmo(ammoData.ScavAmmo, caliber, itemId, GetWeight(baseline?.ScavAmmo))
                + AddAmmo(ammoData.PmcAmmo, caliber, itemId, GetWeight(baseline?.PmcAmmo))
                + AddAmmo(ammoData.BossAmmo, caliber, itemId, GetWeight(baseline?.BossAmmo));
        }
    }

    /// <summary>
    ///     Add an ammunition item to a caliber-specific pool.
    /// </summary>
    /// <param name="dictionary">Ammunition pool to update.</param>
    /// <param name="caliber">Caliber key to add the item under.</param>
    /// <param name="itemId">Ammunition template id.</param>
    /// <param name="weight">Selection weight for newly imported rounds.</param>
    private static int AddAmmo(Dictionary<string, Dictionary<MongoId, double>> dictionary, string caliber, MongoId itemId, double weight)
    {
        if (!dictionary.TryGetValue(caliber, out var ammoDict))
        {
            ammoDict = new Dictionary<MongoId, double>();
            dictionary[caliber] = ammoDict;
        }

        return ammoDict.TryAdd(itemId, weight) ? 1 : 0;
    }

    /// <summary>
    ///     Add an equipment item to the appropriate bot equipment pools across all
    ///     eligible tiers and recursively process compatible attachments.
    /// </summary>
    /// <param name="slot">Equipment slot the item belongs to.</param>
    /// <param name="templateItem">Equipment item being imported.</param>
    private void AddEquipmentToBotData(ApbsEquipmentSlots slot, TemplateItem templateItem)
    {
        var startTier = Math.Clamp(ModConfig.Config.CompatibilityConfig.InitalTierAppearance, 1, 7);
        var equipmentSlotsLength = templateItem.Properties?.Slots?.Count() ?? 0;

        for (var tier = startTier; tier <= 7; tier++)
        {
            if (itemImportHelper.IsBlacklistedViaModConfig(templateItem.Id, tier))
            {
                apbsLogger.Debug($"[IMPORT] {templateItem.Id}: Blacklisted Via Mod Config in Tier{tier}");
                continue;
            }
            if (itemImportHelper.IfArmouredHelmetAndShouldSkip(templateItem, tier))
            {
                apbsLogger.Debug($"[IMPORT][{slot}][T{tier}] Skipping item in tier: {templateItem.Id} due to armour class 4 or higher");
                continue;
            }

            var equipmentData = itemImportTierHelper.GetEquipmentTierData(tier);
            lock (_equipmentLock)
            {
                var testId = "694706dd0144198d74a266ff";
                var isTestItem = _testMode && templateItem.Id == testId;

                if (isTestItem)
                {
                    equipmentData.PmcUsec.Equipment[slot][templateItem.Id] = 50000;
                    equipmentData.PmcBear.Equipment[slot][templateItem.Id] = 50000;
                    equipmentData.Scav.Equipment[slot][templateItem.Id] = 50000;
                    equipmentData.Default.Equipment[slot][templateItem.Id] = 50000;
                }
                else
                {
                    var (pmcWeightSum, pmcCount) = _baselineSlotData.GetValueOrDefault((slot, tier, "pmc"));
                    var (scavWeightSum, scavCount) = _baselineSlotData.GetValueOrDefault((slot, tier, "scav"));
                    var (defaultWeightSum, defaultCount) = _baselineSlotData.GetValueOrDefault((slot, tier, "default"));

                    equipmentData.PmcUsec.Equipment[slot][templateItem.Id] = itemImportHelper.GetGearSlotWeight(
                        slot,
                        templateItem,
                        false,
                        pmcWeightSum,
                        pmcCount
                    );
                    equipmentData.PmcBear.Equipment[slot][templateItem.Id] = itemImportHelper.GetGearSlotWeight(
                        slot,
                        templateItem,
                        false,
                        pmcWeightSum,
                        pmcCount
                    );
                    equipmentData.Scav.Equipment[slot][templateItem.Id] = itemImportHelper.GetGearSlotWeight(
                        slot,
                        templateItem,
                        true,
                        scavWeightSum,
                        scavCount
                    );
                    equipmentData.Default.Equipment[slot][templateItem.Id] = itemImportHelper.GetGearSlotWeight(
                        slot,
                        templateItem,
                        false,
                        defaultWeightSum,
                        defaultCount
                    );
                }
            }

            if (_uniqueEquipment.TryAdd(templateItem.Id, 0))
            {
                Interlocked.Increment(ref _equipmentCounter);
            }
        }

        if (equipmentSlotsLength > 0)
        {
            var context = new ImportContext { RootItemId = templateItem.Id };
            context.Ancestors.Add(context.RootItemId);
            for (var tier = 1; tier <= 7; tier++)
            {
                StartEquipmentFilterItemImport(templateItem, context, false, tier);
            }
        }

        if (_uniqueEquipment.ContainsKey(templateItem.Id))
        {
            apbsLogger.Debug($"[IMPORT][{slot}] Completed mod import: {templateItem.Id}");
        }
    }

    /// <summary>
    ///     Recursively process slot filters for an item and import all compatible
    ///     child attachments into APBS mod pools while preventing recursive loops.
    /// </summary>
    /// <param name="parentItem">Current parent item being processed.</param>
    /// <param name="context">Recursive import state and ancestry tracking.</param>
    /// <param name="weaponImport">True when processing weapon attachments; otherwise equipment attachments.</param>
    /// <param name="tier">Tier currently being processed.</param>
    private void StartEquipmentFilterItemImport(TemplateItem parentItem, ImportContext context, bool weaponImport, int tier)
    {
        var parentItemSlots = parentItem.Properties?.Slots?.ToList();
        if (parentItemSlots is null || parentItemSlots.Count == 0)
        {
            return;
        }

        context.CurrentDepth++;
        context.MaxDepth = Math.Max(context.MaxDepth, context.CurrentDepth);

        try
        {
            foreach (var slot in parentItemSlots)
            {
                var slotName = slot.Name;
                if (slotName is null)
                {
                    continue;
                }

                var originalFilters = slot.Properties?.Filters?.FirstOrDefault(x => x.Filter is { Count: > 0 })?.Filter;
                if (originalFilters is null)
                {
                    continue;
                }

                var workingFilters = new HashSet<MongoId>(originalFilters);
                if (workingFilters.Contains(ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP) && ModConfig.Config.CompatibilityConfig.EnableMprSafeGuard)
                {
                    workingFilters.RemoveWhere(id => id != ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP);
                }

                foreach (var childItemId in workingFilters)
                {
                    if (!context.Ancestors.Add(childItemId))
                    {
                        if (_loggedRecursiveItems.TryAdd(childItemId, 0))
                        {
                            var stackStr = string.Join(" -> ", context.ParentStack.Select(x => $"{x.ItemId}({x.SlotName})"));
                            apbsLogger.Error(
                                $"[IMPORT] Detected recursive loop! Root: {context.RootItemId} | Full path: {stackStr} -> {childItemId} (slot '{slotName}')"
                            );
                            continue;
                        }
                    }

                    context.ParentStack.Push((childItemId, slotName));

                    try
                    {
                        var childItem = itemHelper.GetItem(childItemId).Value;
                        if (childItem == null)
                        {
                            continue;
                        }

                        if (AddModsToBotData(parentItem, childItem, slotName, weaponImport, tier))
                        {
                            StartEquipmentFilterItemImport(childItem, context, weaponImport, tier);
                        }
                    }
                    finally
                    {
                        context.ParentStack.Pop();
                        context.Ancestors.Remove(childItemId);
                    }
                }

                // This is behind debug log but is logging in warning so I can isolate those logs to the warning logs
                if (ModConfig.Config.Debug.EnableDebugLog)
                {
                    itemImportHelper.LogErgoSlotSummary(parentItem, slotName);
                }
            }
        }
        finally
        {
            context.CurrentDepth--;
        }
    }

    /// <summary>
    ///     Add a compatible attachment to the APBS mod pool for a parent item and
    ///     slot after validating import rules and tier restrictions.
    /// </summary>
    /// <param name="parentItem">Item attachment slots into.</param>
    /// <param name="itemToAdd">Attachment being imported.</param>
    /// <param name="slot">Parent slot the attachment belongs to.</param>
    /// <param name="weaponImport">True when importing weapon attachments; otherwise equipment attachments.</param>
    /// <param name="tier">Tier currently being processed.</param>
    /// <param name="isFromVanilla">True when the attachment originates from a vanilla weapon import path.</param>
    /// <returns>
    ///     True if the attachment was successfully added and may be processed
    ///     recursively; otherwise false.
    /// </returns>
    private bool AddModsToBotData(
        TemplateItem parentItem,
        TemplateItem itemToAdd,
        string slot,
        bool weaponImport,
        int tier,
        bool isFromVanilla = false
    )
    {
        if (!itemImportHelper.AttachmentNeedsImporting(parentItem, itemToAdd, slot))
        {
            return false;
        }

        var comboKey = (ParentId: parentItem.Id, Slot: slot, ChildId: itemToAdd.Id, Tier: tier);
        if (!_processedModCombos.TryAdd(comboKey, 0))
        {
            return false;
        }

        switch (weaponImport)
        {
            case false when itemHelper.IsOfBaseclass(itemToAdd.Id, BaseClasses.HEADPHONES):
            {
                if (itemImportHelper.AreHeadphonesMountable(itemToAdd))
                {
                    _mountedHeadphones.TryAdd(itemToAdd.Id, 0);
                }
                else
                {
                    apbsLogger.Debug($"[IMPORT] Item: {itemToAdd.Id} is not mountable headphones but some mod says it is");
                    return false;
                }
                break;
            }
            case true when !itemImportHelper.AttachmentShouldBeInTier(parentItem, itemToAdd, slot, tier):
                return false;
        }

        var modsData = itemImportTierHelper.GetModsTierData(tier);
        lock (_modsLock)
        {
            if (!modsData.TryGetValue(parentItem.Id, out var knownItemData))
            {
                modsData[parentItem.Id] = knownItemData = new Dictionary<string, HashSet<MongoId>>();
            }

            if (!knownItemData.TryGetValue(slot, out var knownAttachmentIds))
            {
                knownItemData[slot] = knownAttachmentIds = new HashSet<MongoId>();
            }

            if (knownAttachmentIds.Add(itemToAdd.Id))
            {
                apbsLogger.Debug($"[IMPORT][T{tier}] Added mod {itemToAdd.Id} to {parentItem.Id} in {slot}");
            }
        }

        if (isFromVanilla)
        {
            return true;
        }

        switch (weaponImport)
        {
            case false when _uniqueEquipmentAttachments.TryAdd(itemToAdd.Id, 0):
                Interlocked.Increment(ref _equipmentAttachmentCounter);
                break;
            case true when _uniqueWeaponAttachments.TryAdd(itemToAdd.Id, 0):
                Interlocked.Increment(ref _weaponAttachmentCounter);
                break;
        }

        return true;
    }

    /// <summary>
    ///     Holds state information for a recursive attachment import operation,
    ///     including ancestry tracking, parent stack history and recursion depth.
    /// </summary>
    private sealed class ImportContext
    {
        public readonly HashSet<MongoId> Ancestors = new();
        public readonly Stack<(MongoId ItemId, string SlotName)> ParentStack = new();
        public int CurrentDepth;
        public int MaxDepth;
        public MongoId RootItemId { get; init; }
    }
}
