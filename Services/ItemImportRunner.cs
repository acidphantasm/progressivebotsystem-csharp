using System.Diagnostics;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton)]
public class ItemImportRunner(
    ApbsLogger apbsLogger,
    ItemImportHelper itemImportHelper,
    ItemImportTierHelper itemImportTierHelper,
    TemplateTable templateTable,
    ItemHelper itemHelper,
    ModItemOwnershipService modItemOwnershipService,
    LocaleService localeService
)
{
    /// <summary>Run item importing.</summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="cancellationToken">Cancellation token for the import run.</param>
    public async Task RunAsync(ImportRunContext run, CancellationToken cancellationToken)
    {
        using var loggingScope = run.IsPreview ? apbsLogger.SuppressLogging() : null;
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var phaseStopwatch = Stopwatch.StartNew();
            if (!run.IsPreview)
            {
                modItemOwnershipService.BuildDependencies();
            }
            apbsLogger.Debug($"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Dependency information finished.");
            if (itemImportHelper.ShouldSkipImport(run))
            {
                apbsLogger.Debug($"[IMPORT] [{stopwatch.ElapsedMilliseconds}ms] Skipped: all applicable import categories are disabled.");
                return;
            }

            phaseStopwatch.Restart();
            run._localeDb = localeService.GetLocaleDb();
            apbsLogger.Debug($"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Locale dictionary loaded.");

            phaseStopwatch.Restart();
            itemImportHelper.ValidateConfig(run);
            await itemImportHelper.BuildVanillaDictionaries(run);
            if (!run.IsPreview)
            {
                modItemOwnershipService.SetVanillaItems(run._vanillaEquipmentLookup.Concat(run._vanillaAttachmentLookup));
            }
            apbsLogger.Debug($"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Settings and vanilla mappings loaded.");

            phaseStopwatch.Restart();
            itemImportHelper.BuildVanillaAttachmentTierLookup(run);
            apbsLogger.Debug($"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Per-tier vanilla attachment availability finished.");

            ImportEquipmentBySlot(run);

            stopwatch.Stop();
            if (!run.IsPreview)
            {
                LogImportSummary(run, stopwatch.ElapsedMilliseconds);
            }
        }
        finally
        {
            run._localeDb = null;
        }
    }

    /// <summary>
    ///     Log a summary of all imported content, including counts for weapons,
    ///     equipment, calibers, clothing and attachment combinations.
    /// </summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="elapsedMs">Total import duration in milliseconds.</param>
    private void LogImportSummary(ImportRunContext run, long elapsedMs)
    {
        var rows = new List<(string Name, int Count)>
        {
            ("Calibers", run._caliberCounter),
            ("Ammo Templates", run._uniqueAmmo.Count),
            ("Ammo Pool Entries", run._ammoPoolEntries),
            ("Weapons", run._weaponCounter),
            ("Weapon Attachments", run._weaponAttachmentCounter),
            ("Vanilla Attachments", run._vanillaWeaponModAttachmentCounter),
            ("Equipment", run._equipmentCounter),
            ("Equipment Attachments", run._equipmentAttachmentCounter),
            ("Bear Clothing", run._bearClothingCounter),
            ("USEC Clothing", run._usecClothingCounter),
        }
            .Where(x => x.Count > 0)
            .ToList();

        apbsLogger.Success($"[IMPORT] [{elapsedMs}ms] Completed");

        if (rows.Count > 0)
        {
            apbsLogger.Success("[IMPORT] --------------------------------");

            foreach (var row in rows)
            {
                apbsLogger.Success($"[IMPORT] {row.Name, -22} {row.Count, 8:N0}");
            }

            apbsLogger.Success("[IMPORT] --------------------------------");
        }

        if (run._processedModCombos.Count > 0)
        {
            apbsLogger.Success($"[IMPORT] {"Attachment Combos", -22} {run._processedModCombos.Count, 8:N0}");

            var tierSummary = string.Join(
                " | ",
                run._processedModCombos.Keys.GroupBy(x => x.Tier).OrderBy(x => x.Key).Select(g => $"T{g.Key}:{g.Count():N0}")
            );

            apbsLogger.Success($"[IMPORT] {tierSummary}");
        }
    }

    /// <summary>
    ///     Discover all importable equipment and customization items, build
    ///     baseline weighting data when enabled, and begin the import process.
    /// </summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    private void ImportEquipmentBySlot(ImportRunContext run)
    {
        var phaseStopwatch = Stopwatch.StartNew();
        var allItems = templateTable.Items;
        var itemsToImport = allItems.Values.Where(item => itemImportHelper.EquipmentNeedsImporting(run, item.Id)).ToList();
        apbsLogger.Debug(
            $"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Found {itemsToImport.Count:N0} eligible weapon/equipment candidates from {allItems.Count:N0} item templates."
        );

        phaseStopwatch.Restart();
        itemImportHelper.BuildEquipmentVariantCounts(run, itemsToImport);
        apbsLogger.Debug($"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Equipment variant grouping finished.");
        phaseStopwatch.Restart();

        foreach (var item in itemsToImport)
        {
            if (itemImportHelper.WeaponOrEquipmentIsVanilla(run, item.Id))
            {
                continue;
            }

            var weaponSlots = itemImportHelper.GetWeaponSlots(item.Id);
            if (weaponSlots.Count > 0)
            {
                foreach (var weaponSlot in weaponSlots)
                {
                    run._slotImportCounts.AddOrUpdate(weaponSlot, 1, (_, count) => count + 1);
                }
                continue;
            }

            var slot = itemImportHelper.ClassifyEquipmentSlot(item, run._mountedHeadphones);
            if (slot is null)
            {
                continue;
            }

            run._slotImportCounts.AddOrUpdate(slot.Value, 1, (_, count) => count + 1);
        }

        apbsLogger.Debug($"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Import slot counts finished.");
        if (run.Config.CompatibilityConfig.UseDynamicWeaponWeights || run.Config.CompatibilityConfig.UseDynamicEquipmentWeights)
        {
            phaseStopwatch.Restart();
            BuildBaselineWeights(run);
            apbsLogger.Debug($"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Baseline equipment weights finished.");
        }

        phaseStopwatch.Restart();
        Parallel.ForEach(
            itemsToImport,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) },
            item => SortAndStartEquipmentImport(run, item)
        );

        apbsLogger.Debug(
            $"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Weapons, equipment, ammunition and attachment trees finished."
        );
        phaseStopwatch.Restart();
        PreferMagnifiedOptics(run);
        apbsLogger.Debug($"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Primary optic filtering finished.");

        itemImportHelper.LogEquipmentVariantSummary(run);

        phaseStopwatch.Restart();
        var customizationItems = templateTable.Customization;
        var customizationToImport = customizationItems
            .Values.Where(item => itemImportHelper.CustomizationNeedsImporting(run, item))
            .ToList();

        apbsLogger.Debug(
            $"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Found {customizationToImport.Count:N0} eligible clothing templates."
        );
        phaseStopwatch.Restart();
        foreach (var item in customizationToImport)
        {
            SortAndStartCustomizationImport(run, item);
        }

        apbsLogger.Debug($"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Clothing processing finished.");
        phaseStopwatch.Restart();
        LogPoolComposition(run);
        apbsLogger.Debug($"[IMPORT] [{phaseStopwatch.ElapsedMilliseconds}ms] Pool summaries finished.");
    }

    /// <summary>
    ///     Prefer primary optic options with a magnified path on long range weapons
    /// </summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    private void PreferMagnifiedOptics(ImportRunContext run)
    {
        var weapons = run
            ._uniqueWeapons.Keys.Concat(run._vanillaEquipmentLookup)
            .Where(id => OpticHelper.IsLongRangeWeapon(itemHelper, id))
            .Distinct()
            .ToList();
        for (var tier = 1; tier <= 7; tier++)
        {
            var mods = run.Data.Tiers[tier].ModsData;
            foreach (var weapon in weapons)
            {
                if (!mods.TryGetValue(weapon, out var slots))
                {
                    continue;
                }

                var template = itemHelper.GetItem(weapon).Value;
                if (template is null)
                {
                    continue;
                }

                foreach (var slot in slots.Keys.Where(slot => OpticHelper.IsPrimaryOpticSlot(slot, template)).ToList())
                {
                    var preferred = slots[slot]
                        .Where(id =>
                            OpticHelper.HasMagnifiedOpticPath(
                                itemHelper,
                                id,
                                mods,
                                candidate =>
                                    !itemImportHelper.IsBlacklistedViaModConfig(run, candidate, tier)
                                    && !itemImportHelper.IsBannedAttachment(candidate)
                            )
                        )
                        .ToHashSet();

                    if (preferred.Count == 0)
                    {
                        continue;
                    }

                    var original = run.CleanData.Tiers[tier].ModsData.GetValueOrDefault(weapon)?.GetValueOrDefault(slot) ?? [];
                    slots[slot] = slots[slot].Where(id => original.Contains(id) || preferred.Contains(id)).ToHashSet();
                }
            }
        }
    }

    /// <summary>
    ///     Log a dynamic weighting summary showing the expected vanilla versus
    ///     modded item distribution for each slot.
    /// </summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    private void LogPoolComposition(ImportRunContext run)
    {
        if (!run.Config.Debug.ModImportTuning.EnableModImportTuningSuccessLogs)
        {
            return;
        }

        if (run.Config.CompatibilityConfig.EnableModdedAmmoForExistingCalibers || run._ammoPoolEntries > 0)
        {
            LogAmmoPoolComposition(run);
        }

        var dynamicWeapons = run.Config.CompatibilityConfig.UseDynamicWeaponWeights;
        var dynamicEquipment = run.Config.CompatibilityConfig.UseDynamicEquipmentWeights;

        if (!dynamicWeapons && !dynamicEquipment)
        {
            return;
        }

        var weaponMultiplier = run.Config.Debug.ModImportTuning.BotTypeToCheck switch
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

            _ => run.Config.CompatibilityConfig.DynamicWeaponWeightMultipliers.Pmc,
        };

        var botToCheck = run.Config.Debug.ModImportTuning.BotTypeToCheck;
        var tierToCheck = run.Config.Debug.ModImportTuning.TierToCheck;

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

        foreach (var slot in run._slotImportCounts.Keys.OrderBy(s => s.ToString(), StringComparer.Ordinal))
        {
            var moddedCount = run._slotImportCounts[slot];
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

            var (vanillaWeightSum, vanillaCount) = run._baselineSlotData.GetValueOrDefault((slot, tierToCheck, botToCheck));
            if (vanillaCount == 0)
            {
                continue;
            }

            var multiplier = isWeaponSlot ? weaponMultiplier : itemImportHelper.GetEquipmentSlotMultiplierPublic(run, slot);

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

    /// <summary>Log ammunition pool weighting.</summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    private void LogAmmoPoolComposition(ImportRunContext run)
    {
        var tuning = run.Config.Debug.ModImportTuning;
        var tier = Math.Clamp(tuning.TierToCheck, 1, 7);
        var botType = tuning.BotTypeToCheck.Trim().ToLowerInvariant() switch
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

        var baseline = SelectPool(itemImportTierHelper.GetAmmoTierData(tier, true, run));
        var current = SelectPool(itemImportTierHelper.GetAmmoTierData(tier, run: run));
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
                if (!double.IsFinite(weight) || weight <= 0 || itemImportHelper.IsBlacklistedViaModConfig(run, id, tier))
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
                $"[IMPORT][AMMO] {caliber} | Base: {baseCount} rounds, weight {baseWeight:0.##} | Imported: {importedCount} rounds, weight {importedWeight:0.##} | Imported share: {importedShare:P1}"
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
    /// <param name="run">Settings, target pools and state for this import run.</param>
    private void BuildBaselineWeights(ImportRunContext run)
    {
        var baseline = new Dictionary<(ApbsEquipmentSlots, int, string), (double, int)>();

        foreach (var slot in Enum.GetValues<ApbsEquipmentSlots>())
        {
            for (var tier = 1; tier <= 7; tier++)
            {
                var equipmentData = itemImportTierHelper.GetEquipmentTierData(tier, run);
                baseline[(slot, tier, "pmc")] = GetSlotData(equipmentData.PmcUsec.Equipment, slot);
                baseline[(slot, tier, "scav")] = GetSlotData(equipmentData.Scav.Equipment, slot);
                baseline[(slot, tier, "default")] = GetSlotData(equipmentData.Default.Equipment, slot);
            }
        }

        lock (run._equipmentLock)
        {
            run._baselineSlotData = baseline;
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
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="templateItem">Item being evaluated for import.</param>
    private void SortAndStartEquipmentImport(ImportRunContext run, TemplateItem templateItem)
    {
        var itemId = templateItem.Id;
        var weaponSlots = itemImportHelper.GetWeaponSlots(itemId);
        if (weaponSlots.Count > 0)
        {
            foreach (var slot in weaponSlots)
            {
                AddWeaponToBotData(run, slot, templateItem);
            }
            return;
        }

        if (itemImportHelper.IsScabbard(itemId))
        {
            AddWeaponToBotData(run, ApbsEquipmentSlots.Scabbard, templateItem);
            return;
        }

        if (itemHelper.IsOfBaseclass(itemId, BaseClasses.WEAPON))
        {
            return;
        }

        if (itemImportHelper.IsHeadwear(itemId))
        {
            AddEquipmentToBotData(run, ApbsEquipmentSlots.Headwear, templateItem);
            return;
        }

        if (itemImportHelper.IsRigSlot(itemId))
        {
            if (itemImportHelper.IsArmouredRig(templateItem))
            {
                AddEquipmentToBotData(run, ApbsEquipmentSlots.ArmouredRig, templateItem);
                return;
            }

            AddEquipmentToBotData(run, ApbsEquipmentSlots.TacticalVest, templateItem);
            return;
        }

        if (itemImportHelper.IsArmourVest(itemId))
        {
            AddEquipmentToBotData(run, ApbsEquipmentSlots.ArmorVest, templateItem);
            return;
        }

        if (itemImportHelper.IsBackpack(itemId))
        {
            AddEquipmentToBotData(run, ApbsEquipmentSlots.Backpack, templateItem);
            return;
        }

        if (itemImportHelper.IsFacecover(itemId))
        {
            AddEquipmentToBotData(run, ApbsEquipmentSlots.FaceCover, templateItem);
            return;
        }

        if (itemImportHelper.IsPackNStrapBelt(itemId))
        {
            if (!run.IsPreview && run.Config.CompatibilityConfig.PackNStrapUnlootablePmcArmbandBelts)
            {
                itemImportHelper.MarkPackNStrapUnlootable(templateItem);
            }
            AddEquipmentToBotData(run, ApbsEquipmentSlots.ArmBand, templateItem);
            return;
        }

        if (itemImportHelper.IsArmband(itemId))
        {
            AddEquipmentToBotData(run, ApbsEquipmentSlots.ArmBand, templateItem);
            return;
        }

        if (itemImportHelper.IsHeadphones(itemId))
        {
            if (run._mountedHeadphones.ContainsKey(itemId))
            {
                return;
            }
            if (itemImportHelper.AreHeadphonesMountable(templateItem))
            {
                return;
            }

            AddEquipmentToBotData(run, ApbsEquipmentSlots.Earpiece, templateItem);
            return;
        }

        if (itemImportHelper.IsEyeglasses(itemId))
        {
            AddEquipmentToBotData(run, ApbsEquipmentSlots.Eyewear, templateItem);
            return;
        }

        // Log if something managed to make it this far and not get sorted for import.
        apbsLogger.Error(
            $"[IMPORT][EQUIP][FAIL] No Classification Handling. Report This. ItemId: {itemId} | Name: {itemImportHelper.GetItemName(run, itemId)}"
        );
    }

    /// <summary>
    ///     Import a clothing customization item into all eligible appearance tiers
    ///     for pmc bots.
    /// </summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="templateItem">Customization item to import.</param>
    private void SortAndStartCustomizationImport(ImportRunContext run, CustomizationItem templateItem)
    {
        if (templateItem.Properties.Side.Contains("Bear"))
        {
            run._bearClothingCounter++;
        }
        if (templateItem.Properties.Side.Contains("Usec"))
        {
            run._usecClothingCounter++;
        }

        var startTier = Math.Clamp(run.Config.CompatibilityConfig.InitalTierAppearance, 1, 7);
        for (var tier = startTier; tier <= 7; tier++)
        {
            var clothingData = itemImportTierHelper.GetAppearanceTierData(tier, run);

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
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="slot">Equipment slot the weapon belongs to.</param>
    /// <param name="templateItem">Weapon being imported.</param>
    private void AddWeaponToBotData(ImportRunContext run, ApbsEquipmentSlots slot, TemplateItem templateItem)
    {
        var startTier = Math.Clamp(run.Config.CompatibilityConfig.InitalTierAppearance, 1, 7);
        var weaponSlotsLength = templateItem.Properties?.Slots?.Count() ?? 0;
        var ammoCaliber = itemImportHelper.GetAmmoCaliber(templateItem);
        var compatibilityConfig = run.Config.CompatibilityConfig;
        var hasCaliber = !string.IsNullOrEmpty(ammoCaliber);
        var isNewCaliber = hasCaliber && itemImportHelper.AmmoCaliberNeedsAdded(run, ammoCaliber);
        var importExistingCaliberAmmo = hasCaliber && !isNewCaliber && compatibilityConfig.EnableModdedAmmoForExistingCalibers;
        var moddedAmmoWeight = Math.Clamp(compatibilityConfig.ModdedAmmoWeight, 1, 10000);
        var useDynamicAmmoWeights = importExistingCaliberAmmo && compatibilityConfig.UseDynamicAmmoWeights;
        var weaponIsVanilla = itemImportHelper.WeaponOrEquipmentIsVanilla(run, templateItem.Id);

        for (var tier = startTier; tier <= 7; tier++)
        {
            if (itemImportHelper.IsBlacklistedViaModConfig(run, templateItem.Id, tier))
            {
                continue;
            }

            if (weaponIsVanilla)
            {
                if (compatibilityConfig.EnableModdedAttachments)
                {
                    var context = new ImportContext { RootItemId = templateItem.Id };
                    StartVanillaWeaponModAttachmentImport(run, templateItem, tier, context);
                }
                if (importExistingCaliberAmmo)
                {
                    ProcessAmmoForWeapon(run, templateItem, ammoCaliber, tier, moddedAmmoWeight, useDynamicAmmoWeights);
                }
                continue;
            }

            var magazineSlot = templateItem.Properties?.Slots?.FirstOrDefault(weaponSlot =>
                weaponSlot.Name?.StartsWith("mod_magazine", StringComparison.OrdinalIgnoreCase) == true
            );
            if (
                magazineSlot?.Name is { } magazineSlotName
                && itemImportHelper.GetMagazinePoolForTier(run, templateItem, magazineSlotName, tier).Count == 0
            )
            {
                apbsLogger.Warning(
                    $"[IMPORT] Skipped weapon {templateItem.Id} in Tier {tier}: no usable magazine remains after import restrictions."
                );
                continue;
            }

            var equipmentData = itemImportTierHelper.GetEquipmentTierData(tier, run);
            lock (run._equipmentLock)
            {
                if (itemImportHelper.IsWttBossWeapon(run, templateItem.Id))
                {
                    AssignBossWeapon(run, slot, templateItem.Id, equipmentData, tier);
                }
                else
                {
                    AssignDefaultWeapon(run, slot, templateItem.Id, equipmentData, tier);
                }
            }

            if (run._uniqueWeapons.TryAdd(templateItem.Id, 0))
            {
                Interlocked.Increment(ref run._weaponCounter);
            }

            if (isNewCaliber || importExistingCaliberAmmo)
            {
                ProcessAmmoForWeapon(run, templateItem, ammoCaliber, tier, isNewCaliber ? 1 : moddedAmmoWeight, useDynamicAmmoWeights);
            }
        }

        if (!weaponIsVanilla && weaponSlotsLength > 0)
        {
            var context = new ImportContext { RootItemId = templateItem.Id };
            context.Ancestors.Add(context.RootItemId);
            for (var tier = 1; tier <= 7; tier++)
            {
                StartEquipmentFilterItemImport(run, templateItem, context, true, tier);
            }
        }
    }

    /// <summary>
    ///     Assign a WTT boss weapon to the equipment pools of all configured boss
    ///     types and optionally add it to standard equipment pools.
    /// </summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="slot">Equipment slot the weapon belongs to.</param>
    /// <param name="itemId">Weapon template id.</param>
    /// <param name="equipmentData">Tier data receiving the weapon.</param>
    /// <param name="tier">Tier currently being processed.</param>
    private void AssignBossWeapon(ImportRunContext run, ApbsEquipmentSlots slot, MongoId itemId, EquipmentTierData equipmentData, int tier)
    {
        if (run.Config.CompatibilityConfig.WttArmouryAddBossVariantsToBosses)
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
        }

        if (run.Config.CompatibilityConfig.WttArmouryAddBossVariantsToOthers)
        {
            AssignDefaultWeapon(run, slot, itemId, equipmentData, tier);
        }
    }

    /// <summary>
    ///     Assign a weapon to the default PMC, Scav and default equipment pools
    ///     using slot weights.
    /// </summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="slot">Equipment slot the weapon belongs to.</param>
    /// <param name="itemId">Weapon template id.</param>
    /// <param name="equipmentData">Tier data receiving the weapon.</param>
    /// <param name="tier">Tier currently being processed.</param>
    private void AssignDefaultWeapon(
        ImportRunContext run,
        ApbsEquipmentSlots slot,
        MongoId itemId,
        EquipmentTierData equipmentData,
        int tier
    )
    {
        var testId = "67f425638b8cbfdc0cd1b5f2";
        var isTestItem = run._testMode && itemId == testId;

        if (isTestItem)
        {
            equipmentData.PmcUsec.Equipment[slot][itemId] = 50000;
            equipmentData.PmcBear.Equipment[slot][itemId] = 50000;
            equipmentData.Scav.Equipment[slot][itemId] = 50000;
            equipmentData.Default.Equipment[slot][itemId] = 50000;
            return;
        }

        var (pmcWeightSum, pmcCount) = run._baselineSlotData.GetValueOrDefault((slot, tier, "pmc"));
        var (scavWeightSum, scavCount) = run._baselineSlotData.GetValueOrDefault((slot, tier, "scav"));
        var (defaultWeightSum, defaultCount) = run._baselineSlotData.GetValueOrDefault((slot, tier, "default"));

        equipmentData.PmcUsec.Equipment[slot][itemId] = itemImportHelper.GetWeaponSlotWeight(run, slot, "pmc", pmcWeightSum, pmcCount);
        equipmentData.PmcBear.Equipment[slot][itemId] = itemImportHelper.GetWeaponSlotWeight(run, slot, "pmc", pmcWeightSum, pmcCount);
        equipmentData.Scav.Equipment[slot][itemId] = itemImportHelper.GetWeaponSlotWeight(run, slot, "scav", scavWeightSum, scavCount);
        equipmentData.Default.Equipment[slot][itemId] = itemImportHelper.GetWeaponSlotWeight(
            run,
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
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="templateItem">Weapon being evaluated.</param>
    /// <param name="ammoCaliber">Caliber used by the weapon.</param>
    /// <param name="tier">Tier currently being processed.</param>
    /// <param name="weight">Selection weight for newly imported rounds.</param>
    /// <param name="useDynamicWeights">Whether to calculate weights from the baseline caliber pools.</param>
    private void ProcessAmmoForWeapon(
        ImportRunContext run,
        TemplateItem templateItem,
        string ammoCaliber,
        int tier,
        int weight,
        bool useDynamicWeights
    )
    {
        var chambers = templateItem.Properties?.Chambers ?? [];
        var filter = chambers.SelectMany(c => c.Properties?.Filters ?? []).Select(f => f.Filter).FirstOrDefault(f => f is { Count: > 0 });

        var ammoIds = filter ?? itemImportHelper.GetCompatibleCartridgesFromMagazineTemplate(templateItem);

        foreach (var ammoId in ammoIds)
        {
            if (
                !templateTable.Items.TryGetValue(ammoId, out var ammoTemplate)
                || itemImportHelper.GetAmmoCaliber(ammoTemplate) != ammoCaliber
            )
            {
                continue;
            }

            if (
                !itemImportHelper.AmmoNeedsImporting(run, ammoId, ammoCaliber)
                || itemImportHelper.IsBlacklistedViaModConfig(run, ammoId, tier)
            )
            {
                continue;
            }

            var addedEntries = AddAmmoToBotData(run, ammoId, ammoCaliber, tier, weight, useDynamicWeights);
            if (addedEntries == 0)
            {
                continue;
            }

            run._uniqueAmmo.TryAdd(ammoId, 0);
            Interlocked.Add(ref run._ammoPoolEntries, addedEntries);
            if (run._uniqueCalibers.TryAdd(ammoCaliber, 0))
            {
                Interlocked.Increment(ref run._caliberCounter);
            }
        }
    }

    /// <summary>
    ///     Recursively import modded attachments that can be mounted to a vanilla
    ///     weapon while preventing duplicate processing and recursive loops.
    /// </summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="parentItem">Current parent item being evaluated.</param>
    /// <param name="tier">Tier currently being processed.</param>
    /// <param name="context">Recursive import state and ancestry tracking.</param>
    private void StartVanillaWeaponModAttachmentImport(ImportRunContext run, TemplateItem parentItem, int tier, ImportContext context)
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

                if (workingFilters.Contains(ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP) && run.Config.CompatibilityConfig.EnableMprSafeGuard)
                {
                    workingFilters.RemoveWhere(id => id != ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP);
                }

                foreach (var childItemId in workingFilters)
                {
                    if (!context.Ancestors.Add(childItemId))
                    {
                        if (run._loggedRecursiveItems.TryAdd(childItemId, 0))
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

                        if (itemImportHelper.IsVanillaAttachment(run, childItem.Id))
                        {
                            continue;
                        }

                        var comboKey = (ParentId: parentItem.Id, Slot: slotName, ChildId: childItem.Id, Tier: tier);
                        if (!run._processedVanillaWeaponModCombos.TryAdd(comboKey, 0))
                        {
                            continue;
                        }

                        if (
                            AddModsToBotData(
                                run,
                                parentItem,
                                childItem,
                                slotName,
                                true,
                                tier,
                                true,
                                itemHelper.GetItem(context.RootItemId).Value
                            )
                        )
                        {
                            if (run._uniqueVanillaWeaponModAttachment.TryAdd(childItem.Id, 0))
                            {
                                Interlocked.Increment(ref run._vanillaWeaponModAttachmentCounter);
                            }

                            if (!run.Config.CompatibilityConfig.EnableModdedWeapons)
                            {
                                StartVanillaWeaponModAttachmentImport(run, childItem, tier, context);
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
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="itemId">Ammunition template id.</param>
    /// <param name="caliber">Caliber the ammunition belongs to.</param>
    /// <param name="tier">Tier currently being processed.</param>
    /// <param name="weight">Selection weight for newly imported rounds.</param>
    /// <param name="useDynamicWeights">Whether to calculate weights from the baseline caliber pools.</param>
    private int AddAmmoToBotData(ImportRunContext run, MongoId itemId, string caliber, int tier, int weight, bool useDynamicWeights)
    {
        var ammoData = itemImportTierHelper.GetAmmoTierData(tier, run: run);
        var baseline = useDynamicWeights ? itemImportTierHelper.GetAmmoTierData(tier, true, run) : null;
        var configuredMultiplier = run.Config.CompatibilityConfig.DynamicAmmoWeightMultiplier;
        var multiplier = double.IsFinite(configuredMultiplier) ? Math.Clamp(configuredMultiplier, 0.1, 3.0) : 1.0;

        double GetWeight(Dictionary<string, Dictionary<MongoId, double>>? baselinePool)
        {
            if (baselinePool is null || !baselinePool.TryGetValue(caliber, out var rounds))
            {
                return weight;
            }

            var average = rounds
                .Where(round =>
                    double.IsFinite(round.Value) && round.Value > 0 && !itemImportHelper.IsBlacklistedViaModConfig(run, round.Key, tier)
                )
                .Select(round => round.Value)
                .DefaultIfEmpty(0)
                .Average();

            return average > 0 ? average * multiplier : weight;
        }

        lock (run._ammoLock)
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
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="slot">Equipment slot the item belongs to.</param>
    /// <param name="templateItem">Equipment item being imported.</param>
    private void AddEquipmentToBotData(ImportRunContext run, ApbsEquipmentSlots slot, TemplateItem templateItem)
    {
        var startTier = Math.Clamp(run.Config.CompatibilityConfig.InitalTierAppearance, 1, 7);
        var equipmentSlotsLength = templateItem.Properties?.Slots?.Count() ?? 0;

        for (var tier = startTier; tier <= 7; tier++)
        {
            if (itemImportHelper.IsBlacklistedViaModConfig(run, templateItem.Id, tier))
            {
                continue;
            }
            if (itemImportHelper.IfArmouredHelmetAndShouldSkip(templateItem, tier))
            {
                continue;
            }

            var equipmentData = itemImportTierHelper.GetEquipmentTierData(tier, run);
            var baseline = run.CleanData.Tiers[tier].EquipmentData;
            lock (run._equipmentLock)
            {
                var testId = "694706dd0144198d74a266ff";
                var isTestItem = run._testMode && templateItem.Id == testId;

                if (isTestItem)
                {
                    equipmentData.PmcUsec.Equipment[slot][templateItem.Id] = 50000;
                    equipmentData.PmcBear.Equipment[slot][templateItem.Id] = 50000;
                    equipmentData.Scav.Equipment[slot][templateItem.Id] = 50000;
                    equipmentData.Default.Equipment[slot][templateItem.Id] = 50000;
                }
                else
                {
                    var (pmcWeightSum, pmcCount) = run._baselineSlotData.GetValueOrDefault((slot, tier, "pmc"));
                    var (scavWeightSum, scavCount) = run._baselineSlotData.GetValueOrDefault((slot, tier, "scav"));
                    var (defaultWeightSum, defaultCount) = run._baselineSlotData.GetValueOrDefault((slot, tier, "default"));

                    equipmentData.PmcUsec.Equipment[slot][templateItem.Id] = itemImportHelper.GetGearSlotWeight(
                        run,
                        slot,
                        templateItem,
                        false,
                        pmcWeightSum,
                        pmcCount,
                        tier,
                        baseline.PmcUsec.Equipment.GetValueOrDefault(slot)
                    );
                    equipmentData.PmcBear.Equipment[slot][templateItem.Id] = itemImportHelper.GetGearSlotWeight(
                        run,
                        slot,
                        templateItem,
                        false,
                        pmcWeightSum,
                        pmcCount,
                        tier,
                        baseline.PmcBear.Equipment.GetValueOrDefault(slot)
                    );
                    equipmentData.Scav.Equipment[slot][templateItem.Id] = itemImportHelper.GetGearSlotWeight(
                        run,
                        slot,
                        templateItem,
                        true,
                        scavWeightSum,
                        scavCount,
                        tier,
                        baseline.Scav.Equipment.GetValueOrDefault(slot)
                    );
                    equipmentData.Default.Equipment[slot][templateItem.Id] = itemImportHelper.GetGearSlotWeight(
                        run,
                        slot,
                        templateItem,
                        false,
                        defaultWeightSum,
                        defaultCount,
                        tier,
                        baseline.Default.Equipment.GetValueOrDefault(slot)
                    );
                }
            }

            if (run._uniqueEquipment.TryAdd(templateItem.Id, 0))
            {
                Interlocked.Increment(ref run._equipmentCounter);
            }
        }

        if (equipmentSlotsLength > 0)
        {
            var context = new ImportContext { RootItemId = templateItem.Id };
            context.Ancestors.Add(context.RootItemId);
            for (var tier = 1; tier <= 7; tier++)
            {
                StartEquipmentFilterItemImport(run, templateItem, context, false, tier);
            }
        }
    }

    /// <summary>
    ///     Recursively process slot filters for an item and import all compatible
    ///     child attachments into APBS mod pools while preventing recursive loops.
    /// </summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="parentItem">Current parent item being processed.</param>
    /// <param name="context">Recursive import state and ancestry tracking.</param>
    /// <param name="weaponImport">True when processing weapon attachments; otherwise equipment attachments.</param>
    /// <param name="tier">Tier currently being processed.</param>
    private void StartEquipmentFilterItemImport(
        ImportRunContext run,
        TemplateItem parentItem,
        ImportContext context,
        bool weaponImport,
        int tier
    )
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
                if (workingFilters.Contains(ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP) && run.Config.CompatibilityConfig.EnableMprSafeGuard)
                {
                    workingFilters.RemoveWhere(id => id != ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP);
                }

                foreach (var childItemId in workingFilters)
                {
                    if (!context.Ancestors.Add(childItemId))
                    {
                        if (run._loggedRecursiveItems.TryAdd(childItemId, 0))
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

                        if (
                            AddModsToBotData(
                                run,
                                parentItem,
                                childItem,
                                slotName,
                                weaponImport,
                                tier,
                                weaponTemplate: itemHelper.GetItem(context.RootItemId).Value
                            )
                        )
                        {
                            StartEquipmentFilterItemImport(run, childItem, context, weaponImport, tier);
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
    ///     Add a compatible attachment to the APBS mod pool for a parent item and
    ///     slot after validating import rules and tier restrictions.
    /// </summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="parentItem">Item attachment slots into.</param>
    /// <param name="itemToAdd">Attachment being imported.</param>
    /// <param name="slot">Parent slot the attachment belongs to.</param>
    /// <param name="weaponImport">True when importing weapon attachments; otherwise equipment attachments.</param>
    /// <param name="tier">Tier currently being processed.</param>
    /// <param name="isFromVanilla">True when the attachment originates from a vanilla weapon import path.</param>
    /// <param name="weaponTemplate">Root weapon used to validate magazine ammunition.</param>
    /// <returns>
    ///     True if the attachment was successfully added and may be processed
    ///     recursively; otherwise false.
    /// </returns>
    private bool AddModsToBotData(
        ImportRunContext run,
        TemplateItem parentItem,
        TemplateItem itemToAdd,
        string slot,
        bool weaponImport,
        int tier,
        bool isFromVanilla = false,
        TemplateItem? weaponTemplate = null
    )
    {
        if (itemImportHelper.IsBlacklistedViaModConfig(run, itemToAdd.Id, tier))
        {
            return false;
        }

        if (!itemImportHelper.AttachmentNeedsImporting(run, parentItem, itemToAdd, slot))
        {
            return false;
        }

        var comboKey = (ParentId: parentItem.Id, Slot: slot, ChildId: itemToAdd.Id, Tier: tier);
        if (!run._processedModCombos.TryAdd(comboKey, 0))
        {
            return false;
        }

        switch (weaponImport)
        {
            case false when itemHelper.IsOfBaseclass(itemToAdd.Id, BaseClasses.HEADPHONES):
            {
                if (itemImportHelper.AreHeadphonesMountable(itemToAdd))
                {
                    run._mountedHeadphones.TryAdd(itemToAdd.Id, 0);
                }
                else
                {
                    return false;
                }
                break;
            }
            case true when !itemImportHelper.AttachmentShouldBeInTier(run, parentItem, itemToAdd, slot, tier, weaponTemplate):
                return false;
        }

        var modsData = itemImportTierHelper.GetModsTierData(tier, run: run);
        lock (run._modsLock)
        {
            if (!modsData.TryGetValue(parentItem.Id, out var knownItemData))
            {
                modsData[parentItem.Id] = knownItemData = new Dictionary<string, HashSet<MongoId>>();
            }

            if (!knownItemData.TryGetValue(slot, out var knownAttachmentIds))
            {
                knownItemData[slot] = knownAttachmentIds = new HashSet<MongoId>();
            }

            knownAttachmentIds.Add(itemToAdd.Id);
        }

        if (isFromVanilla)
        {
            return true;
        }

        switch (weaponImport)
        {
            case false when run._uniqueEquipmentAttachments.TryAdd(itemToAdd.Id, 0):
                Interlocked.Increment(ref run._equipmentAttachmentCounter);
                break;
            case true when run._uniqueWeaponAttachments.TryAdd(itemToAdd.Id, 0):
                Interlocked.Increment(ref run._weaponAttachmentCounter);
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
