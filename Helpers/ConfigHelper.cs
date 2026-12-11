using System.Text.Json;
using ProgressiveBotSystem.Models;

namespace ProgressiveBotSystem.Helpers;

public static class ConfigHelper
{
    private static readonly Dictionary<string, int> _requiredArrayLengths = new()
    {
        ["generalConfig.muzzleChance"] = 7,
        ["pmcBots.plateChances.mainPlateChance"] = 7,
        ["pmcBots.plateChances.sidePlateChance"] = 7,
        ["scavBots.plateChances.mainPlateChance"] = 7,
        ["scavBots.plateChances.sidePlateChance"] = 7,
        ["bossBots.plateChances.mainPlateChance"] = 7,
        ["bossBots.plateChances.sidePlateChance"] = 7,
        ["followerBots.plateChances.mainPlateChance"] = 7,
        ["followerBots.plateChances.sidePlateChance"] = 7,
        ["specialBots.plateChances.mainPlateChance"] = 7,
        ["specialBots.plateChances.sidePlateChance"] = 7,
    };

    private static void RepairArrays(ApbsServerConfig config, Dictionary<string, int> diskArrayLengths)
    {
        var defaults = new ApbsServerConfig();
        var repairActions = new Dictionary<string, Action>
        {
            ["generalConfig.muzzleChance"] = () => config.GeneralConfig.MuzzleChance = defaults.GeneralConfig.MuzzleChance,
            ["pmcBots.plateChances.mainPlateChance"] = () =>
                config.PmcBots.PlateChances.MainPlateChance = defaults.PmcBots.PlateChances.MainPlateChance,
            ["pmcBots.plateChances.sidePlateChance"] = () =>
                config.PmcBots.PlateChances.SidePlateChance = defaults.PmcBots.PlateChances.SidePlateChance,
            ["scavBots.plateChances.mainPlateChance"] = () =>
                config.ScavBots.PlateChances.MainPlateChance = defaults.ScavBots.PlateChances.MainPlateChance,
            ["scavBots.plateChances.sidePlateChance"] = () =>
                config.ScavBots.PlateChances.SidePlateChance = defaults.ScavBots.PlateChances.SidePlateChance,
            ["bossBots.plateChances.mainPlateChance"] = () =>
                config.BossBots.PlateChances.MainPlateChance = defaults.BossBots.PlateChances.MainPlateChance,
            ["bossBots.plateChances.sidePlateChance"] = () =>
                config.BossBots.PlateChances.SidePlateChance = defaults.BossBots.PlateChances.SidePlateChance,
            ["followerBots.plateChances.mainPlateChance"] = () =>
                config.FollowerBots.PlateChances.MainPlateChance = defaults.FollowerBots.PlateChances.MainPlateChance,
            ["followerBots.plateChances.sidePlateChance"] = () =>
                config.FollowerBots.PlateChances.SidePlateChance = defaults.FollowerBots.PlateChances.SidePlateChance,
            ["specialBots.plateChances.mainPlateChance"] = () =>
                config.SpecialBots.PlateChances.MainPlateChance = defaults.SpecialBots.PlateChances.MainPlateChance,
            ["specialBots.plateChances.sidePlateChance"] = () =>
                config.SpecialBots.PlateChances.SidePlateChance = defaults.SpecialBots.PlateChances.SidePlateChance,
        };

        foreach (var kvp in _requiredArrayLengths)
        {
            if (diskArrayLengths.TryGetValue(kvp.Key, out var diskLength) && diskLength != kvp.Value)
            {
                repairActions[kvp.Key]();
            }
        }
    }

    public static bool IsJsonOutdated(string rawJson, string rawDefaultJson, ApbsServerConfig? config = null)
    {
        var (diskKeys, diskArrayLengths) = ParseDiskJson(rawJson);
        var defaultKeys = ParseDefaultJson(rawDefaultJson);

        var hasMissingKeys = defaultKeys.Any(k => !diskKeys.Contains(k));
        var hasExtraKeys = diskKeys.Any(k => !defaultKeys.Contains(k));
        var hasInvalidArrays = _requiredArrayLengths.Any(kvp =>
            diskArrayLengths.TryGetValue(kvp.Key, out var diskLength) && diskLength != kvp.Value
        );

        if (config != null && hasInvalidArrays)
        {
            RepairArrays(config, diskArrayLengths);
        }

        return hasMissingKeys || hasInvalidArrays || hasExtraKeys;
    }

    /// <summary>
    ///     Bruh this is confusing as shit and I re-read this doc like 6 times, but it finally works
    ///     https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/use-utf8jsonreader
    /// </summary>
    /// <param name="json"></param>
    private static (HashSet<string> keyPaths, Dictionary<string, int> arrayLengths) ParseDiskJson(string json)
    {
        var keyPaths = new HashSet<string>();
        var arrayLengths = new Dictionary<string, int>();
        using var document = JsonDocument.Parse(json);

        ParseJsonElement(document.RootElement, string.Empty, keyPaths, arrayLengths);

        return (keyPaths, arrayLengths);
    }

    private static HashSet<string> ParseDefaultJson(string json)
    {
        var keyPaths = new HashSet<string>();
        using var document = JsonDocument.Parse(json);

        ParseJsonElement(document.RootElement, string.Empty, keyPaths, null);

        return keyPaths;
    }

    private static void ParseJsonElement(JsonElement element, string path, HashSet<string> keyPaths, Dictionary<string, int>? arrayLengths)
    {
        foreach (var property in element.EnumerateObject())
        {
            var propertyPath = string.IsNullOrEmpty(path) ? property.Name : $"{path}.{property.Name}";

            switch (property.Value.ValueKind)
            {
                case JsonValueKind.Object when propertyPath == "compatibilityConfig.excludedModImports":
                    keyPaths.Add(propertyPath);
                    break;

                case JsonValueKind.Object:
                    ParseJsonElement(property.Value, propertyPath, keyPaths, arrayLengths);
                    break;

                case JsonValueKind.Array:
                    keyPaths.Add(propertyPath);
                    if (arrayLengths != null && _requiredArrayLengths.ContainsKey(propertyPath))
                    {
                        arrayLengths[propertyPath] = property.Value.GetArrayLength();
                    }
                    foreach (var item in property.Value.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.Object)
                        {
                            ParseJsonElement(item, propertyPath, keyPaths, arrayLengths);
                        }
                    }
                    break;

                default:
                    keyPaths.Add(propertyPath);
                    break;
            }
        }
    }
}
