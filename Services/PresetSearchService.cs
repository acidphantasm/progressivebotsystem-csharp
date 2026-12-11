using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.Preload + 10)]
public class PresetSearchService(DataLoader dataLoader, PresetStateService presetState, TemplateTable templateTable, ItemHelper itemHelper)
{
    private readonly ConcurrentDictionary<string, string> _parentNames = new();

    public static (string Group, string Label) DescribeEquipmentCategory(string category)
    {
        return category switch
        {
            nameof(ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange) => ("Weapons", "Primary weapon · Long range"),
            nameof(ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange) => ("Weapons", "Primary weapon · Short range"),
            nameof(ApbsEquipmentSlots.SecondPrimaryWeapon_LongRange) => ("Weapons", "Secondary weapon · Long range"),
            nameof(ApbsEquipmentSlots.SecondPrimaryWeapon_ShortRange) => ("Weapons", "Secondary weapon · Short range"),
            nameof(ApbsEquipmentSlots.Holster) => ("Weapons", "Holster"),
            nameof(ApbsEquipmentSlots.Scabbard) => ("Weapons", "Scabbard"),
            nameof(ApbsEquipmentSlots.Pockets) => ("Storage", "Pockets"),
            nameof(ApbsEquipmentSlots.Backpack) => ("Storage", "Backpack"),
            nameof(ApbsEquipmentSlots.SecuredContainer) => ("Storage", "Secure container"),
            nameof(ApbsEquipmentSlots.TacticalVest) => ("Storage", "Tactical vest"),
            nameof(ApbsEquipmentSlots.ArmorVest) => ("Armour & gear", "Armour vest"),
            nameof(ApbsEquipmentSlots.ArmouredRig) => ("Armour & gear", "Armoured rig"),
            nameof(ApbsEquipmentSlots.FaceCover) => ("Armour & gear", "Face cover"),
            nameof(ApbsEquipmentSlots.ArmBand) => ("Armour & gear", "Armband"),
            _ => ("Armour & gear", category),
        };
    }

    public static string PoolLabel(string section, string category)
    {
        return section == "equipment" ? DescribeEquipmentCategory(category).Label : $"Ammo · {category.Replace("Caliber", string.Empty)}";
    }

    public bool Matches(PresetItemView item, string query)
    {
        if (query.StartsWith("parent:", StringComparison.OrdinalIgnoreCase))
        {
            var parents = query["parent:".Length..].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var parentNames = _parentNames.GetOrAdd(item.Id, ResolveParentNames);
            return parents.Any(parent => parentNames.Contains(parent, StringComparison.OrdinalIgnoreCase));
        }

        return item.Id.Contains(query, StringComparison.OrdinalIgnoreCase)
            || item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || _parentNames.GetOrAdd(item.Id, ResolveParentNames).Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private string ResolveParentNames(string itemId)
    {
        var names = new List<string>();
        var visited = new HashSet<MongoId>();
        if (!templateTable.Items.TryGetValue(itemId, out var item))
        {
            return string.Empty;
        }

        while (visited.Add(item.Parent) && templateTable.Items.TryGetValue(item.Parent, out var parent))
        {
            names.Add(itemHelper.GetItemName(parent.Id));
            names.Add(parent.Name ?? string.Empty);
            names.Add(Regex.Replace(parent.Name ?? string.Empty, "([a-z])([A-Z])", "$1 $2").Replace('_', ' '));
            item = parent;
        }

        return string.Join(" ", names);
    }

    public IReadOnlyList<PresetSearchItem> GetItems()
    {
        var preset = dataLoader.EditorPreset;
        if (preset == null)
        {
            return [];
        }

        var locations = new List<PresetItemLocation>();

        foreach (var (tier, data) in preset.Data.Tiers.Where(tier => tier.Key is >= 1 and <= 7).OrderBy(tier => tier.Key))
        {
            foreach (var (botType, botData) in data.EquipmentData.GetNamedBots())
            {
                var pools = botData
                    .Equipment.Where(pool => pool.Key != ApbsEquipmentSlots.SecuredContainer)
                    .ToDictionary(pool => pool.Key.ToString(), pool => pool.Value.Keys.Select(id => id.ToString()).ToHashSet());

                var changes = presetState.GetPendingItemChanges(
                    tier.ToString(),
                    botType,
                    presetState.EquipmentAddedItems,
                    presetState.EquipmentRemovedItems,
                    presetState.EquipmentWeightChanges,
                    "_weight"
                );

                ApplyChanges(pools, changes);
                AddLocations(locations, pools, "equipment", tier, botType);
            }

            foreach (var (botType, ammoData) in data.AmmoData.GetAmmoGroups())
            {
                var pools = ammoData.ToDictionary(pool => pool.Key, pool => pool.Value.Keys.Select(id => id.ToString()).ToHashSet());

                var changes = presetState.GetPendingItemChanges(
                    tier.ToString(),
                    botType,
                    presetState.AmmoAddedItems,
                    presetState.AmmoRemovedItems,
                    presetState.AmmoWeightChanges,
                    "_weight"
                );

                ApplyChanges(pools, changes);
                AddLocations(locations, pools, "ammo", tier, botType);
            }
        }

        return locations
            .GroupBy(location => location.ItemId)
            .Select(group =>
            {
                var name = itemHelper.GetItemName(group.Key);
                return new PresetSearchItem(group.Key, string.IsNullOrEmpty(name) ? group.Key : name, group.ToArray());
            })
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void ApplyChanges(Dictionary<string, HashSet<string>> pools, IEnumerable<PendingItemChange> changes)
    {
        foreach (var change in changes)
        {
            if (change.Category == nameof(ApbsEquipmentSlots.SecuredContainer))
            {
                continue;
            }

            if (!pools.TryGetValue(change.Category, out var items))
            {
                items = [];
                pools[change.Category] = items;
            }

            if (change.Action == PendingItemAction.Add)
            {
                items.Add(change.Id);
            }
            else if (change.Action == PendingItemAction.Remove)
            {
                items.Remove(change.Id);
            }
        }
    }

    private static void AddLocations(
        List<PresetItemLocation> locations,
        Dictionary<string, HashSet<string>> pools,
        string section,
        int tier,
        string botType
    )
    {
        foreach (var (category, items) in pools)
        {
            locations.AddRange(items.Select(id => new PresetItemLocation(id, section, tier, botType, category)));
        }
    }
}
