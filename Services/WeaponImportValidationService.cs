using System.Diagnostics;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton)]
public class WeaponImportValidationService(
    ItemImportRunner runner,
    DataLoader dataLoader,
    BotBlacklistService blacklisting,
    PresetApplicationService presetApplication,
    PresetStateService presetState,
    TemplateTable templateTable,
    ModItemOwnershipService modItemOwnershipService,
    ItemImportHelper itemImportHelper,
    JsonUtil jsonUtil,
    ApbsLogger apbsLogger
)
{
    public async Task<WeaponImportValidationResult> ValidateAsync(CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var phaseStopwatch = Stopwatch.StartNew();
        var fingerprint = GetFingerprint();
        var config = Clone(ModConfig.Config);
        var blacklist = Clone(ModConfig.Blacklist);
        if (
            config.Debug.BypassModImportValidation
            || !config.CompatibilityConfig.ExcludedModImports.Values.Any(excluded =>
                excluded.Any(category => ModItemOwnershipService.IsImportEnabled(category, config.CompatibilityConfig))
            )
        )
        {
            var reason = config.Debug.BypassModImportValidation ? "debug bypass enabled" : "no active import exclusions";
            apbsLogger.Debug($"[IMPORT VALIDATION] [{stopwatch.ElapsedMilliseconds}ms] Skipped: {reason}.");
            return new WeaponImportValidationResult(fingerprint, []);
        }

        AllTierData clean;
        if (config.UsePreset)
        {
            var preset = dataLoader.EditorPreset;
            if (preset is null || preset.Name != config.PresetName)
            {
                throw new InvalidOperationException("Select a preset before validating its import settings.");
            }
            clean = presetApplication.ApplyPresetChanges(preset.Data);
        }
        else
        {
            clean = await dataLoader.LoadDefaultDataForPreview(ModConfig.ModPath);
        }

        apbsLogger.Debug($"[IMPORT VALIDATION] [{phaseStopwatch.ElapsedMilliseconds}ms] Settings and source data prepared.");
        return await Task.Run(
            async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                phaseStopwatch.Restart();
                var candidate = await BuildPreview(clean, config, blacklist, cancellationToken);
                apbsLogger.Debug($"[IMPORT VALIDATION] [{phaseStopwatch.ElapsedMilliseconds}ms] Current exclusions preview finished.");
                phaseStopwatch.Restart();

                var unrestrictedConfig = Clone(config);
                unrestrictedConfig.CompatibilityConfig.ExcludedModImports.Clear();

                var unrestricted = await BuildPreview(clean, unrestrictedConfig, blacklist, cancellationToken);
                apbsLogger.Debug($"[IMPORT VALIDATION] [{phaseStopwatch.ElapsedMilliseconds}ms] Without exclusions preview finished.");
                phaseStopwatch.Restart();
                var owners = modItemOwnershipService.GetTrackedItems().ToDictionary(item => item.Id, item => item.ModGuid);
                var failures = new List<WeaponImportBuildFailure>();

                foreach (var (tier, tierData) in candidate.Tiers.Where(entry => entry.Key is >= 1 and <= 7))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var weapons = tierData
                        .EquipmentData.GetNamedBots()
                        .SelectMany(bot => bot.Data.Equipment)
                        .Where(slot =>
                            slot.Key
                                is ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange
                                    or ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange
                                    or ApbsEquipmentSlots.SecondPrimaryWeapon_LongRange
                                    or ApbsEquipmentSlots.SecondPrimaryWeapon_ShortRange
                                    or ApbsEquipmentSlots.Holster
                        )
                        .SelectMany(slot =>
                            slot.Value.Where(item => double.IsFinite(item.Value) && item.Value > 0).Select(item => item.Key)
                        )
                        .Distinct()
                        .ToList();

                    var candidateFailures = FindRequiredSlotFailures(
                        weapons,
                        tierData.ModsData,
                        out var candidateViable,
                        cancellationToken
                    );

                    var baselineFailures = FindRequiredSlotFailures(
                        candidateFailures.Keys,
                        unrestricted.Tiers[tier].ModsData,
                        out var baselineViable,
                        cancellationToken
                    );

                    foreach (var (weapon, failure) in candidateFailures)
                    {
                        if (baselineFailures.ContainsKey(weapon))
                        {
                            continue;
                        }

                        var excludedMods = FindExcludedMods(
                            weapon,
                            tierData.ModsData,
                            unrestricted.Tiers[tier].ModsData,
                            candidateViable,
                            baselineViable,
                            owners,
                            config.CompatibilityConfig,
                            cancellationToken
                        );

                        failures.Add(
                            new WeaponImportBuildFailure(weapon, tier, failure.ParentId, failure.Slot) { ExcludedModGuids = excludedMods }
                        );
                    }

                    failures.AddRange(
                        FindAmmunitionFailures(
                            tierData,
                            unrestricted.Tiers[tier],
                            tier,
                            owners,
                            config.CompatibilityConfig,
                            cancellationToken
                        )
                    );
                }

                apbsLogger.Debug($"[IMPORT VALIDATION] [{phaseStopwatch.ElapsedMilliseconds}ms] Attachment and ammunition checks finished; {failures.Count:N0} failures.");
                apbsLogger.Debug($"[IMPORT VALIDATION] [{stopwatch.ElapsedMilliseconds}ms] Completed.");
                return new WeaponImportValidationResult(fingerprint, failures);
            },
            cancellationToken
        );
    }

    public bool IsCurrent(WeaponImportValidationResult result)
    {
        return result.Fingerprint == GetFingerprint();
    }

    private string GetFingerprint()
    {
        return jsonUtil.Serialize(
            new
            {
                ModConfig.Config,
                ModConfig.Blacklist,
                PresetName = dataLoader.EditorPreset?.Name,
                PendingPresetChanges = presetState,
            }
        )!;
    }

    private T Clone<T>(T source)
    {
        return jsonUtil.Deserialize<T>(jsonUtil.Serialize(source))!;
    }

    private async Task<AllTierData> BuildPreview(
        AllTierData clean,
        ApbsServerConfig config,
        ApbsBlacklistConfig blacklist,
        CancellationToken cancellationToken
    )
    {
        var dirty = Clone(clean);
        var previewConfig = Clone(config);

        previewConfig.Debug.EnableDebugLog = false;
        previewConfig.Debug.ModImportTuning.EnableModImportTuningSuccessLogs = false;

        var context = new ImportRunContext(previewConfig, blacklist, clean, dirty, true);
        await runner.RunAsync(context, cancellationToken);
        blacklisting.RunBlacklisting(context);

        return dirty;
    }

    public Dictionary<MongoId, RequiredSlotFailure> FindRequiredSlotFailures(
        IEnumerable<MongoId> weapons,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> mods,
        CancellationToken cancellationToken = default
    )
    {
        return FindRequiredSlotFailures(weapons, mods, out _, cancellationToken);
    }

    private Dictionary<MongoId, RequiredSlotFailure> FindRequiredSlotFailures(
        IEnumerable<MongoId> weapons,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> mods,
        out HashSet<MongoId> viableItems,
        CancellationToken cancellationToken
    )
    {
        var roots = weapons.Distinct().ToList();
        var requirements = new Dictionary<MongoId, List<(string Slot, List<MongoId> Candidates)>>();
        var dependents = new Dictionary<MongoId, List<(MongoId Parent, int SlotIndex)>>();
        var pending = new Queue<MongoId>(roots);

        while (pending.TryDequeue(out var id))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (requirements.ContainsKey(id))
            {
                continue;
            }

            var slots = new List<(string Slot, List<MongoId> Candidates)>();
            requirements[id] = slots;

            if (!templateTable.Items.TryGetValue(id, out var item))
            {
                slots.Add(("Missing item template", []));
                continue;
            }

            foreach (var slot in item.Properties?.Slots?.Where(ItemImportHelper.IsRequiredWeaponSlot) ?? [])
            {
                var name = slot.Name ?? "Unknown slot";
                var candidates =
                    mods.TryGetValue(id, out var pools) && pools.TryGetValue(name, out var pool)
                        ? pool.Where(child =>
                                templateTable.Items.ContainsKey(child)
                                && (
                                    slot.Properties?.Filters?.Any(filter =>
                                        filter.Filter?.Any(allowed => IsAllowed(child, allowed)) == true
                                    )
                                    ?? false
                                )
                            )
                            .ToList()
                        : [];

                var slotIndex = slots.Count;
                slots.Add((name, candidates));

                foreach (var child in candidates)
                {
                    if (!dependents.TryGetValue(child, out var parents))
                    {
                        parents = [];
                        dependents[child] = parents;
                    }
                    parents.Add((id, slotIndex));
                    pending.Enqueue(child);
                }
            }
        }

        var remaining = requirements.ToDictionary(entry => entry.Key, entry => entry.Value.Count);
        var viable = remaining.Where(entry => entry.Value == 0).Select(entry => entry.Key).ToHashSet();
        var ready = new Queue<MongoId>(viable);
        var satisfied = new HashSet<(MongoId Parent, int SlotIndex)>();

        while (ready.TryDequeue(out var child))
        {
            cancellationToken.ThrowIfCancellationRequested();

            foreach (var parent in dependents.GetValueOrDefault(child) ?? [])
            {
                if (satisfied.Add(parent) && --remaining[parent.Parent] == 0 && viable.Add(parent.Parent))
                {
                    ready.Enqueue(parent.Parent);
                }
            }
        }

        var failures = new Dictionary<MongoId, RequiredSlotFailure>();
        foreach (var weapon in roots.Where(root => !viable.Contains(root)))
        {
            var parent = weapon;
            var visited = new HashSet<MongoId>();

            while (visited.Add(parent))
            {
                var slot = requirements[parent].First(slot => !slot.Candidates.Any(viable.Contains));
                failures[weapon] = new RequiredSlotFailure(parent, slot.Slot);
                if (slot.Candidates.Count == 0)
                {
                    break;
                }
                parent = slot.Candidates[0];
            }
        }
        viableItems = viable;
        return failures;
    }

    private IReadOnlyList<string> FindExcludedMods(
        MongoId weapon,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> candidate,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> baseline,
        HashSet<MongoId> candidateViable,
        HashSet<MongoId> baselineViable,
        IReadOnlyDictionary<MongoId, string> owners,
        ModCompatibilityConfig config,
        CancellationToken cancellationToken
    )
    {
        var excludedMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<MongoId>();
        var pending = new Queue<MongoId>();
        pending.Enqueue(weapon);

        while (pending.TryDequeue(out var parent))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!visited.Add(parent) || !templateTable.Items.TryGetValue(parent, out var item))
            {
                continue;
            }

            foreach (var slot in item.Properties?.Slots?.Where(ItemImportHelper.IsRequiredWeaponSlot) ?? [])
            {
                var name = slot.Name ?? "Unknown slot";
                var available = candidate.GetValueOrDefault(parent)?.GetValueOrDefault(name) ?? [];
                bool Compatible(MongoId child)
                {
                    return slot.Properties?.Filters?.Any(filter => filter.Filter?.Any(allowed => IsAllowed(child, allowed)) == true)
                        == true;
                }

                if (available.Any(child => candidateViable.Contains(child) && Compatible(child)))
                {
                    continue;
                }

                foreach (var child in baseline.GetValueOrDefault(parent)?.GetValueOrDefault(name) ?? [])
                {
                    if (!baselineViable.Contains(child) || !Compatible(child))
                    {
                        continue;
                    }

                    if (
                        !available.Contains(child)
                        && modItemOwnershipService.IsVanillaItem(parent)
                        && modItemOwnershipService.IsExcluded(child, ModImportCategory.Attachments, config)
                        && owners.TryGetValue(child, out var guid)
                    )
                    {
                        excludedMods.Add(guid);
                    }
                    pending.Enqueue(child);
                }
            }
        }

        return excludedMods.Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private IEnumerable<WeaponImportBuildFailure> FindAmmunitionFailures(
        TierInnerData candidate,
        TierInnerData baseline,
        int tier,
        IReadOnlyDictionary<MongoId, string> owners,
        ModCompatibilityConfig config,
        CancellationToken cancellationToken
    )
    {
        var botGroups = candidate
            .EquipmentData.GetNamedBots()
            .GroupBy(bot =>
                bot.Name switch
                {
                    nameof(EquipmentTierData.PmcUsec) or nameof(EquipmentTierData.PmcBear) => nameof(AmmoTierData.PmcAmmo),
                    nameof(EquipmentTierData.Scav) => nameof(AmmoTierData.ScavAmmo),
                    _ => nameof(AmmoTierData.BossAmmo),
                }
            );

        foreach (var group in botGroups)
        {
            var candidateAmmo = candidate.AmmoData.GetAmmo(group.Key)!;
            var baselineAmmo = baseline.AmmoData.GetAmmo(group.Key)!;
            var weapons = group
                .SelectMany(bot => bot.Data.Equipment)
                .Where(slot =>
                    slot.Key
                        is ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange
                            or ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange
                            or ApbsEquipmentSlots.SecondPrimaryWeapon_LongRange
                            or ApbsEquipmentSlots.SecondPrimaryWeapon_ShortRange
                            or ApbsEquipmentSlots.Holster
                )
                .SelectMany(slot => slot.Value.Where(item => double.IsFinite(item.Value) && item.Value > 0).Select(item => item.Key))
                .Distinct();

            foreach (var weapon in weapons)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!templateTable.Items.TryGetValue(weapon, out var template))
                {
                    continue;
                }

                var caliber = itemImportHelper.GetAmmoCaliber(template);
                if (string.IsNullOrEmpty(caliber) || GetUsableRounds(candidateAmmo, caliber).Any())
                {
                    continue;
                }

                var excludedMods = GetUsableRounds(baselineAmmo, caliber)
                    .Where(round => modItemOwnershipService.IsExcluded(round, ModImportCategory.Ammunition, config, caliber))
                    .Where(owners.ContainsKey)
                    .Select(round => owners[round])
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (excludedMods.Count > 0)
                {
                    yield return new WeaponImportBuildFailure(weapon, tier, weapon, "Ammunition")
                    {
                        Caliber = caliber,
                        ExcludedModGuids = excludedMods,
                    };
                }
            }
        }
    }

    private IEnumerable<MongoId> GetUsableRounds(Dictionary<string, Dictionary<MongoId, double>> ammo, string caliber)
    {
        return ammo.TryGetValue(caliber, out var rounds)
            ? rounds
                .Where(round => double.IsFinite(round.Value) && round.Value > 0 && templateTable.Items.ContainsKey(round.Key))
                .Select(round => round.Key)
            : [];
    }

    private bool IsAllowed(MongoId child, MongoId allowed)
    {
        var visited = new HashSet<MongoId>();

        while (visited.Add(child))
        {
            if (child == allowed)
            {
                return true;
            }
            if (!templateTable.Items.TryGetValue(child, out var item))
            {
                return false;
            }
            child = item.Parent;
        }

        return false;
    }
}

public sealed record RequiredSlotFailure(MongoId ParentId, string Slot);

public sealed record WeaponImportBuildFailure(MongoId WeaponId, int Tier, MongoId ParentId, string Slot)
{
    public string? Caliber { get; init; }
    public IReadOnlyList<string> ExcludedModGuids { get; init; } = [];
}

public sealed record WeaponImportValidationResult(string Fingerprint, IReadOnlyList<WeaponImportBuildFailure> Failures);
