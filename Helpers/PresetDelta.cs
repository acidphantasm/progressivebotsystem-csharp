using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ProgressiveBotSystem.Models;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Helpers;

internal static class PresetDelta
{
    private static readonly JsonSerializerOptions _tierOptions = CreateTierOptions();

    private static JsonSerializerOptions CreateTierOptions()
    {
        var options = new JsonSerializerOptions(JsonUtil.JsonSerializerOptionsNoIndent!);
        options.Converters.Insert(0, new JsonStringEnumConverter());
        return options;
    }

    public static List<PresetChange> Create(AllTierData baseline, AllTierData edited)
    {
        var changes = new List<PresetChange>();

        foreach (var (tier, data) in edited.Tiers.OrderBy(pair => pair.Key))
        {
            if (tier == 0)
            {
                continue;
            }

            CompareObjects(ToObject(baseline.Tiers[tier]), ToObject(data), tier, [], changes);
        }

        return changes;
    }

    public static void Apply(AllTierData data, List<PresetChange> changes, AllTierData? expected = null)
    {
        if (changes.Any(change => false))
        {
            throw new InvalidDataException("A preset change cannot be null.");
        }

        var byTier = changes.ToLookup(change => change.Tier);
        foreach (var tierChanges in byTier)
        {
            if (tierChanges.Key <= 0 || !data.Tiers.TryGetValue(tierChanges.Key, out var tierData))
            {
                throw new InvalidDataException($"Invalid preset tier {tierChanges.Key}.");
            }

            var document = ToObject(tierData);
            foreach (var change in tierChanges)
            {
                ApplyChange(document, change);
            }

            var updated = document.Deserialize<TierInnerData>(_tierOptions);
            if (
                updated
                is not { AmmoData: not null, EquipmentData: not null, AppearanceData: not null, ChancesData: not null, ModsData: not null }
            )
            {
                throw new InvalidDataException($"Preset changes left tier {tierChanges.Key} incomplete.");
            }

            data.Tiers[tierChanges.Key] = updated;
        }

        if (expected != null)
        {
            foreach (var (tier, tierData) in expected.Tiers)
            {
                if (tier != 0 && !JsonNode.DeepEquals(ToObject(data.Tiers[tier]), ToObject(tierData)))
                {
                    throw new InvalidDataException($"Saved preset changes did not reproduce tier {tier}.");
                }
            }
        }
    }

    private static JsonObject ToObject(TierInnerData tier)
    {
        return (JsonObject)JsonSerializer.SerializeToNode(tier, _tierOptions)!;
    }

    private static void CompareObjects(JsonObject baseline, JsonObject edited, int tier, string[] path, List<PresetChange> changes)
    {
        foreach (var (key, _) in baseline)
        {
            if (!edited.ContainsKey(key))
            {
                changes.Add(
                    new PresetChange
                    {
                        Tier = tier,
                        Path = [.. path, key],
                        Operation = PresetChangeOperation.Remove,
                    }
                );
            }
        }

        foreach (var (key, value) in edited)
        {
            string[] propertyPath = [.. path, key];
            var exists = baseline.TryGetPropertyValue(key, out var original);
            if (original is JsonObject originalObject && value is JsonObject editedObject)
            {
                if (
                    propertyPath[0] == nameof(TierInnerData.AppearanceData)
                    && propertyPath.Length is 2 or 3
                    && key is "pmcUSEC" or "pmcBEAR"
                    && !originalObject
                        .Select(pair => pair.Key)
                        .Where(editedObject.ContainsKey)
                        .Concat(editedObject.Select(pair => pair.Key).Where(name => !originalObject.ContainsKey(name)))
                        .SequenceEqual(editedObject.Select(pair => pair.Key))
                )
                {
                    changes.Add(
                        new PresetChange
                        {
                            Tier = tier,
                            Path = propertyPath,
                            Operation = PresetChangeOperation.Set,
                            Value = value.DeepClone(),
                        }
                    );
                }
                else
                {
                    CompareObjects(originalObject, editedObject, tier, propertyPath, changes);
                }

                continue;
            }

            if (exists && JsonNode.DeepEquals(original, value))
            {
                continue;
            }

            if (
                propertyPath[0] == nameof(TierInnerData.ModsData)
                && original is JsonArray originalItems
                && value is JsonArray editedItems
                && TryCompareItems(originalItems, editedItems, tier, propertyPath, changes)
            )
            {
                continue;
            }

            changes.Add(
                new PresetChange
                {
                    Tier = tier,
                    Path = propertyPath,
                    Operation = PresetChangeOperation.Set,
                    Value = value?.DeepClone(),
                }
            );
        }
    }

    private static bool TryCompareItems(JsonArray baseline, JsonArray edited, int tier, string[] path, List<PresetChange> changes)
    {
        var oldItems = baseline.Select(item => item!.GetValue<string>()).ToArray();
        var newItems = edited.Select(item => item!.GetValue<string>()).ToArray();
        var oldSet = oldItems.ToHashSet(StringComparer.Ordinal);
        var newSet = newItems.ToHashSet(StringComparer.Ordinal);
        var added = newItems.Where(item => !oldSet.Contains(item)).ToArray();
        var removed = oldItems.Where(item => !newSet.Contains(item)).ToArray();
        if (!oldItems.Where(newSet.Contains).Concat(added).SequenceEqual(newItems))
        {
            return false;
        }

        if (removed.Length > 0)
        {
            changes.Add(
                new PresetChange
                {
                    Tier = tier,
                    Path = path,
                    Operation = PresetChangeOperation.RemoveItems,
                    Value = new JsonArray(removed.Select(item => (JsonNode?)JsonValue.Create(item)).ToArray()),
                }
            );
        }

        if (added.Length > 0)
        {
            changes.Add(
                new PresetChange
                {
                    Tier = tier,
                    Path = path,
                    Operation = PresetChangeOperation.AddItems,
                    Value = new JsonArray(added.Select(item => (JsonNode?)JsonValue.Create(item)).ToArray()),
                }
            );
        }

        return true;
    }

    private static void ApplyChange(JsonObject document, PresetChange change)
    {
        if (
            change.Path == null
            || change.Path.Length == 0
            || change.Path.Any(string.IsNullOrEmpty)
            || change.Path[0]
                is not (
                    nameof(TierInnerData.AmmoData)
                    or nameof(TierInnerData.EquipmentData)
                    or nameof(TierInnerData.AppearanceData)
                    or nameof(TierInnerData.ChancesData)
                    or nameof(TierInnerData.ModsData)
                )
        )
        {
            throw new InvalidDataException("Invalid preset change path.");
        }

        var parent = document;
        for (var index = 0; index < change.Path.Length - 1; index++)
        {
            var key = change.Path[index];
            if (parent[key] is JsonObject child)
            {
                parent = child;
                continue;
            }

            if (change.Operation is PresetChangeOperation.Remove or PresetChangeOperation.RemoveItems)
            {
                return;
            }

            if (parent[key] != null)
            {
                throw new InvalidDataException($"Preset change path crosses a value at '{key}'.");
            }

            var newChild = new JsonObject();
            parent[key] = newChild;
            parent = newChild;
        }

        var property = change.Path[^1];
        switch (change.Operation)
        {
            case PresetChangeOperation.Set:
                parent[property] = change.Value?.DeepClone();
                break;
            case PresetChangeOperation.Remove:
                parent.Remove(property);
                break;
            case PresetChangeOperation.AddItems:
            case PresetChangeOperation.RemoveItems:
                ApplyItemChanges(parent, property, change);
                break;
            default:
                throw new InvalidDataException($"Unknown preset operation {change.Operation}.");
        }
    }

    private static void ApplyItemChanges(JsonObject parent, string property, PresetChange change)
    {
        if (
            change.Path[0] != nameof(TierInnerData.ModsData)
            || change.Path.Length != 3
            || change.Value is not JsonArray items
            || items.Any(item => item is not JsonValue value || !value.TryGetValue<string>(out _))
        )
        {
            throw new InvalidDataException("Invalid preset attachment change.");
        }

        var adding = change.Operation == PresetChangeOperation.AddItems;
        if (parent[property] == null)
        {
            if (adding)
            {
                parent[property] = items.DeepClone();
            }

            return;
        }

        if (parent[property] is not JsonArray target)
        {
            throw new InvalidDataException($"Expected attachments at '{property}'.");
        }

        var values = items.Select(item => item!.GetValue<string>());
        if (adding)
        {
            var existing = target.Select(item => item!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
            foreach (var item in values)
            {
                if (existing.Add(item))
                {
                    target.Add(JsonValue.Create(item));
                }
            }
        }
        else
        {
            var removed = values.ToHashSet(StringComparer.Ordinal);
            for (var index = target.Count - 1; index >= 0; index--)
            {
                if (removed.Contains(target[index]!.GetValue<string>()))
                {
                    target.RemoveAt(index);
                }
            }
        }
    }
}
