using System.Collections.Concurrent;
using System.Reflection;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton)]
public class ModItemOwnershipService(IReadOnlyList<SptMod> installedMods, TemplateTable templateTable, ApbsLogger logger)
{
    private readonly Dictionary<Assembly, string> _assemblyOwners = new();
    private readonly Dictionary<string, string> _modNames = new();
    private readonly ConcurrentDictionary<MongoId, string> _owners = new();
    private readonly TemplateTable _templateTable = templateTable;
    private HashSet<MongoId> _attachmentCandidates = [];
    private ModImportDependencyDetail[] _dependencyDetails = [];
    private int _trackingWarning;
    private HashSet<MongoId> _vanillaItems = [];

    public bool TrackingAvailable { get; private set; }
    public string TrackingStatus { get; private set; } = "WTT CommonLib is not installed. Per-mod exclusions are unavailable.";
    public int TrackedItemCount
    {
        get { return _owners.Count; }
    }

    public void InitializeModOwners()
    {
        foreach (var mod in installedMods)
        {
            _modNames[mod.ModMetadata.ModGuid] = mod.ModMetadata.Name;

            foreach (var assembly in mod.Assemblies)
            {
                _assemblyOwners[assembly] = mod.ModMetadata.ModGuid;
            }
        }
    }

    public void MarkTrackingAvailable()
    {
        TrackingAvailable = true;
        TrackingStatus = "Tracking items registered through WTT CommonLib. Other registration paths and clothing are not covered.";
    }

    public void ReportTrackingUnavailable(Exception ex)
    {
        TrackingAvailable = false;
        TrackingStatus = "This WTT CommonLib version could not be tracked. Per-mod exclusions are unavailable.";
        WarnTrackingFailure(ex, "CommonLib ownership tracking was not installed");
    }

    public bool CanTrackItem(string newItemId)
    {
        try
        {
            return !string.IsNullOrEmpty(newItemId) && !_templateTable.Items.ContainsKey(new MongoId(newItemId));
        }
        catch (Exception ex)
        {
            WarnTrackingFailure(ex);
            return false;
        }
    }

    public void RecordItem(Assembly assembly, string newItemId)
    {
        try
        {
            var itemId = new MongoId(newItemId);

            if (_templateTable.Items.ContainsKey(itemId) && _assemblyOwners.TryGetValue(assembly, out var guid))
            {
                _owners.TryAdd(itemId, guid);
            }
        }
        catch (Exception ex)
        {
            WarnTrackingFailure(ex);
        }
    }

    private void WarnTrackingFailure(Exception ex, string message = "Some CommonLib items could not be attributed")
    {
        if (Interlocked.Exchange(ref _trackingWarning, 1) == 0)
        {
            try
            {
                logger.Warning($"[IMPORT] {message}: {ex.Message}");
            }
            catch
            {
                // ignored
            }
        }
    }

    public void SetVanillaItems(IEnumerable<MongoId> items)
    {
        _vanillaItems = items.ToHashSet();
    }

    public bool IsVanillaItem(MongoId itemId)
    {
        return _vanillaItems.Contains(itemId);
    }

    public static bool IsImportEnabled(ModImportCategory category, ModCompatibilityConfig config)
    {
        return category switch
        {
            ModImportCategory.Weapons => config.EnableModdedWeapons,
            ModImportCategory.Equipment => config.EnableModdedEquipment,
            ModImportCategory.Attachments => config.EnableModdedAttachments,
            ModImportCategory.Ammunition => config.EnableModdedAmmoForExistingCalibers,
            _ => false,
        };
    }

    public bool IsExcluded(MongoId itemId, ModImportCategory category, ModCompatibilityConfig? config = null, string? ammoCaliber = null)
    {
        if (
            category == ModImportCategory.Ammunition
            && (
                !_templateTable.Items.TryGetValue(itemId, out var item)
                || !ItemImportHelper.IsExistingAmmoCaliber(ammoCaliber ?? item.Properties?.Caliber)
            )
        )
        {
            return false;
        }

        return _owners.TryGetValue(itemId, out var guid) && IsModExcluded(guid, category, config);
    }

    private bool IsModExcluded(string guid, ModImportCategory category, ModCompatibilityConfig? config = null)
    {
        var settings = config ?? ModConfig.Config.CompatibilityConfig;
        return IsImportEnabled(category, settings)
            && settings.ExcludedModImports.TryGetValue(guid, out var excluded)
            && excluded.Contains(category);
    }

    public string GetModName(string guid)
    {
        return _modNames.GetValueOrDefault(guid, guid);
    }

    public IEnumerable<(MongoId Id, string ModGuid, int CategoryMask)> GetTrackedItems()
    {
        return _owners
            .Select(item => (Id: item.Key, ModGuid: item.Value, CategoryMask: GetCategoryMask(item.Key)))
            .OrderBy(item => item.Id.ToString(), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public string GetItemName(MongoId itemId)
    {
        return _templateTable.Items.TryGetValue(itemId, out var item) ? item.Name ?? itemId.ToString() : itemId.ToString();
    }

    public IEnumerable<ModImportSummary> GetTrackedMods()
    {
        var importedParts = GetImportedAttachments().Items;
        return _owners
            .GroupBy(item => item.Value)
            .Select(group =>
            {
                var items = group.Select(item => GetExcludableCategoryMask(item.Key, importedParts)).ToList();
                var categories = Enum.GetValues<ModImportCategory>();
                var counts = categories.ToDictionary(
                    category => category,
                    category => items.Count(mask => (mask & 1 << (int)category) != 0)
                );

                var excludedMask = categories
                    .Where(category => IsModExcluded(group.Key, category))
                    .Aggregate(0, (mask, category) => mask | 1 << (int)category);

                return new ModImportSummary(
                    group.Key,
                    GetModName(group.Key),
                    items.Count,
                    items.Count(mask => (mask & excludedMask) != 0),
                    counts
                );
            })
            .OrderBy(mod => mod.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private int GetCategoryMask(MongoId itemId)
    {
        var parents = new HashSet<MongoId>();
        var id = itemId;

        while (parents.Add(id) && _templateTable.Items.TryGetValue(id, out var item))
        {
            id = item.Parent;
        }

        if (parents.Contains(BaseClasses.AMMO))
        {
            return 1 << (int)ModImportCategory.Ammunition;
        }

        var mask = 0;
        if (parents.Contains(BaseClasses.WEAPON) || parents.Contains(BaseClasses.KNIFE))
        {
            mask |= 1 << (int)ModImportCategory.Weapons;
        }
        if (
            parents.Overlaps([
                BaseClasses.ARM_BAND,
                BaseClasses.ARMOR,
                BaseClasses.BACKPACK,
                BaseClasses.HEADPHONES,
                BaseClasses.VISORS,
                BaseClasses.FACE_COVER,
                BaseClasses.HEADWEAR,
                BaseClasses.VEST,
                new MongoId("6815465859b8c6ff13f94026"),
            ])
        )
        {
            mask |= 1 << (int)ModImportCategory.Equipment;
        }
        if (_attachmentCandidates.Contains(itemId) || parents.Contains(BaseClasses.MOD) || parents.Contains(BaseClasses.ARMOR_PLATE))
        {
            mask |= 1 << (int)ModImportCategory.Attachments;
        }
        return mask;
    }

    private int GetExcludableCategoryMask(MongoId itemId, HashSet<MongoId> importedParts)
    {
        var mask = GetCategoryMask(itemId);
        if (
            (mask & 1 << (int)ModImportCategory.Ammunition) != 0
            && (
                !_templateTable.Items.TryGetValue(itemId, out var item) || !ItemImportHelper.IsExistingAmmoCaliber(item.Properties?.Caliber)
            )
        )
        {
            return 0;
        }

        return importedParts.Contains(itemId) ? mask & ~(1 << (int)ModImportCategory.Attachments) : mask;
    }

    private (HashSet<MongoId> Items, HashSet<(MongoId Parent, string Slot, MongoId Child)> Edges) GetImportedAttachments()
    {
        var parts = new HashSet<MongoId>();
        var edges = new HashSet<(MongoId Parent, string Slot, MongoId Child)>();

        var config = ModConfig.Config.CompatibilityConfig;
        if (!config.EnableModdedWeapons && !config.EnableModdedEquipment)
        {
            return (parts, edges);
        }

        var pending = new Queue<MongoId>(
            _owners.Keys.Where(id =>
                config.EnableModdedWeapons && IsBaseClass(id, BaseClasses.WEAPON) && !IsExcluded(id, ModImportCategory.Weapons, config)
                || config.EnableModdedEquipment
                    && (GetCategoryMask(id) & 1 << (int)ModImportCategory.Equipment) != 0
                    && !IsExcluded(id, ModImportCategory.Equipment, config)
            )
        );

        var visited = new HashSet<MongoId>();
        while (pending.TryDequeue(out var parent))
        {
            if (!visited.Add(parent) || _vanillaItems.Contains(parent) || !_templateTable.Items.TryGetValue(parent, out var item))
            {
                continue;
            }

            foreach (var slot in item.Properties?.Slots ?? [])
            {
                var children = slot.Properties?.Filters?.FirstOrDefault(filter => filter.Filter is { Count: > 0 })?.Filter;
                foreach (var child in children ?? [])
                {
                    if (IsBaseClass(child, BaseClasses.AMMO))
                    {
                        continue;
                    }

                    parts.Add(child);
                    edges.Add((parent, slot.Name ?? "Unknown slot", child));
                    pending.Enqueue(child);
                }
            }
        }

        return (parts, edges);
    }

    public void BuildDependencies()
    {
        _attachmentCandidates = _templateTable
            .Items.Values.SelectMany(item => item.Properties?.Slots ?? [])
            .SelectMany(slot => slot.Properties?.Filters ?? [])
            .SelectMany(filter => filter.Filter ?? [])
            .ToHashSet();

        var dependencies = new HashSet<ModImportDependencyDetail>();
        foreach (var group in _owners.GroupBy(item => item.Value))
        {
            var visited = new HashSet<MongoId>();
            var pending = new Queue<MongoId>(
                group
                    .Select(item => item.Key)
                    .Where(id =>
                        IsBaseClass(id, BaseClasses.WEAPON)
                        || IsBaseClass(id, BaseClasses.ARMOR)
                        || IsBaseClass(id, BaseClasses.HEADWEAR)
                        || IsBaseClass(id, BaseClasses.VEST)
                    )
            );

            while (pending.TryDequeue(out var id))
            {
                if (!visited.Add(id) || !_templateTable.Items.TryGetValue(id, out var item))
                {
                    continue;
                }

                var slots = (item.Properties?.Slots ?? [])
                    .Select(slot => (Slot: slot, Required: ItemImportHelper.IsRequiredWeaponSlot(slot)))
                    .Concat((item.Properties?.Chambers ?? []).Select(slot => (Slot: slot, Required: true)));

                foreach (var (slot, required) in slots)
                {
                    foreach (var child in slot.Properties?.Filters?.SelectMany(filter => filter.Filter ?? []) ?? [])
                    {
                        pending.Enqueue(child);
                        if (required && _owners.TryGetValue(child, out var owner) && owner != group.Key)
                        {
                            var category = IsBaseClass(child, BaseClasses.AMMO)
                                ? ModImportCategory.Ammunition
                                : ModImportCategory.Attachments;
                            dependencies.Add(
                                new ModImportDependencyDetail(group.Key, owner, category, id, child, slot.Name ?? "Unknown slot")
                            );
                        }
                    }
                }
            }
        }

        _dependencyDetails = dependencies
            .OrderBy(dependency => dependency.SourceGuid, StringComparer.OrdinalIgnoreCase)
            .ThenBy(dependency => dependency.TargetGuid, StringComparer.OrdinalIgnoreCase)
            .ThenBy(dependency => dependency.ParentId.ToString(), StringComparer.OrdinalIgnoreCase)
            .ThenBy(dependency => dependency.Slot, StringComparer.OrdinalIgnoreCase)
            .ThenBy(dependency => dependency.ItemId.ToString(), StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IEnumerable<ModImportDependency> GetBlockedDependencies(string guid)
    {
        return GetBlockedDependencyDetails()
            .Where(dependency => dependency.SourceGuid == guid)
            .Select(dependency => new ModImportDependency(dependency.SourceGuid, dependency.TargetGuid, dependency.Category))
            .Distinct()
            .ToList();
    }

    private HashSet<(string SourceGuid, MongoId ParentId)> GetActiveImportParents()
    {
        var config = ModConfig.Config.CompatibilityConfig;
        var parents = new HashSet<(string SourceGuid, MongoId ParentId)>();
        var pending = new Queue<(string SourceGuid, MongoId ParentId)>();

        foreach (var (id, guid) in _owners)
        {
            if (
                config.EnableModdedWeapons && IsBaseClass(id, BaseClasses.WEAPON) && !IsExcluded(id, ModImportCategory.Weapons, config)
                || config.EnableModdedEquipment
                    && (GetCategoryMask(id) & 1 << (int)ModImportCategory.Equipment) != 0
                    && !IsExcluded(id, ModImportCategory.Equipment, config)
            )
            {
                pending.Enqueue((guid, id));
            }
        }

        while (pending.TryDequeue(out var entry))
        {
            if (!parents.Add(entry) || !_templateTable.Items.TryGetValue(entry.ParentId, out var item))
            {
                continue;
            }

            foreach (
                var child in (item.Properties?.Slots ?? [])
                    .SelectMany(slot => slot.Properties?.Filters ?? [])
                    .SelectMany(filter => filter.Filter ?? [])
            )
            {
                if (
                    IsBaseClass(child, BaseClasses.AMMO)
                    || _vanillaItems.Contains(entry.ParentId)
                        && (!config.EnableModdedAttachments || IsExcluded(child, ModImportCategory.Attachments, config))
                )
                {
                    continue;
                }
                pending.Enqueue((entry.SourceGuid, child));
            }
        }

        return parents;
    }

    public IEnumerable<ModImportDependencyDetail> GetBlockedDependencyDetails()
    {
        var importedParts = GetImportedAttachments().Edges;
        var activeParents = GetActiveImportParents();

        return _dependencyDetails
            .Where(dependency =>
                activeParents.Contains((dependency.SourceGuid, dependency.ParentId))
                && IsExcluded(dependency.ItemId, dependency.Category)
                && !(
                    dependency.Category == ModImportCategory.Attachments
                    && importedParts.Contains((dependency.ParentId, dependency.Slot, dependency.ItemId))
                )
            )
            .ToList();
    }

    private bool IsBaseClass(MongoId id, MongoId baseClass)
    {
        var visited = new HashSet<MongoId>();
        while (visited.Add(id))
        {
            if (id == baseClass)
            {
                return true;
            }

            if (!_templateTable.Items.TryGetValue(id, out var item))
            {
                return false;
            }

            id = item.Parent;
        }
        return false;
    }
}

public sealed record ModImportDependency(string SourceGuid, string TargetGuid, ModImportCategory Category);

public sealed record ModImportDependencyDetail(
    string SourceGuid,
    string TargetGuid,
    ModImportCategory Category,
    MongoId ParentId,
    MongoId ItemId,
    string Slot
);

public sealed record ModImportSummary(
    string Guid,
    string Name,
    int Count,
    int ExcludedCount,
    IReadOnlyDictionary<ModImportCategory, int> CategoryCounts
);
