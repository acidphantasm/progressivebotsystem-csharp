using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Helpers;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.Preload + 10)]
public class DataLoader(ModHelper modHelper, TierInformation tierInformation, JsonUtil jsonUtil, ApbsLogger apbsLogger) : IOnLoad
{
    private const string OverridesDirectory = "overrides";
    private const string OverrideBackupDirectory = ".overrides-backup";

    private static readonly Dictionary<string, string> _overrideFiles = new()
    {
        [nameof(TierInnerData.EquipmentData)] = "equipment_overrides.json",
        [nameof(TierInnerData.ChancesData)] = "chances_overrides.json",
        [nameof(TierInnerData.AmmoData)] = "ammo_overrides.json",
        [nameof(TierInnerData.AppearanceData)] = "appearance_overrides.json",
        [nameof(TierInnerData.ModsData)] = "mods_overrides.json",
    };

    private readonly Dictionary<string, string[]> _expectedPresetStructure = new()
    {
        {
            "Ammo",
            [
                "Tier1_ammo.json",
                "Tier2_ammo.json",
                "Tier3_ammo.json",
                "Tier4_ammo.json",
                "Tier5_ammo.json",
                "Tier6_ammo.json",
                "Tier7_ammo.json",
            ]
        },
        {
            "Appearance",
            [
                "Tier1_appearance.json",
                "Tier2_appearance.json",
                "Tier3_appearance.json",
                "Tier4_appearance.json",
                "Tier5_appearance.json",
                "Tier6_appearance.json",
                "Tier7_appearance.json",
            ]
        },
        {
            "Chances",
            [
                "Tier1_chances.json",
                "Tier2_chances.json",
                "Tier3_chances.json",
                "Tier4_chances.json",
                "Tier5_chances.json",
                "Tier6_chances.json",
                "Tier7_chances.json",
            ]
        },
        {
            "Equipment",
            [
                "Tier1_equipment.json",
                "Tier2_equipment.json",
                "Tier3_equipment.json",
                "Tier4_equipment.json",
                "Tier5_equipment.json",
                "Tier6_equipment.json",
                "Tier7_equipment.json",
            ]
        },
        {
            "Mods",
            [
                "Tier1_mods.json",
                "Tier2_mods.json",
                "Tier3_mods.json",
                "Tier4_mods.json",
                "Tier5_mods.json",
                "Tier6_mods.json",
                "Tier7_mods.json",
            ]
        },
    };
    public required AllTierData AllTierDataClean { get; set; }
    public required AllTierData AllTierDataDirty { get; set; }
    public PresetEditorSelection? EditorPreset { get; set; }
    public string? ActivePresetName { get; private set; }

    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        apbsLogger.Debug("DataLoader.OnLoad()");
        var pathToMod = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());

        if (ModConfig.Config.UsePreset)
        {
            await AssignJsonDataFromPreset(pathToMod);
        }
        else
        {
            await AssignJsonData(pathToMod);
        }

        await AssignTierData(pathToMod);

        try
        {
            InternalFileValidation(pathToMod);
            apbsLogger.Debug("Database Loaded and hash-verified");
        }
        catch
        {
            apbsLogger.Error("Data has been tampered with. If you have any issues you did this to yourself. No support.");
        }

        AllTierDataDirty = ModConfig.DeepClone(AllTierDataClean);
    }

    private void InternalFileValidation(string pathToMod)
    {
        var dataDir = Path.Combine(pathToMod, "Data");
        var allValid = true;

        foreach (var kvp in JsonFileHashes.Hashes)
        {
            var relativePath = kvp.Key;
            var expectedHash = kvp.Value;

            var fullPath = Path.Combine(dataDir, relativePath.Replace("/", Path.DirectorySeparatorChar.ToString()));

            if (!File.Exists(fullPath))
            {
                apbsLogger.Error($"Missing file: {relativePath}");
                allValid = false;
                continue;
            }

            using var sha = SHA256.Create();
            var bytes = File.ReadAllBytes(fullPath);
            var fileHash = Convert.ToHexString(sha.ComputeHash(bytes));

            if (!string.Equals(fileHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                apbsLogger.Error($"Hash mismatch: {relativePath}");
                allValid = false;
            }
        }

        if (!allValid)
        {
            throw new InvalidOperationException();
        }
    }

    public async Task AssignJsonData(string pathToMod)
    {
        AllTierDataClean = await LoadTierFiles(Path.Combine(pathToMod, "Data"));
        EditorPreset = null;
        ActivePresetName = null;
        apbsLogger.Success("Database Loaded");
    }

    public Task<AllTierData> LoadDefaultDataForPreview(string pathToMod)
    {
        return LoadTierFiles(Path.Combine(pathToMod, "Data"));
    }

    private async Task<AllTierData> LoadTierFiles(string dataRoot, string? legacyPresetRoot = null)
    {
        var tiers = new Dictionary<int, TierInnerData>();
        var tierNumbers = JsonFileHashes
            .Hashes.Keys.Where(k => k.StartsWith("Ammo/Tier", StringComparison.OrdinalIgnoreCase))
            .Select(ExtractTierFromManifestPath)
            .Distinct()
            .OrderBy(t => t);

        foreach (var tier in tierNumbers)
        {
            var root = tier == 0 ? dataRoot : legacyPresetRoot ?? dataRoot;
            tiers[tier] = new TierInnerData
            {
                AmmoData = await DeserializeRequired<AmmoTierData>(Path.Combine(root, "Ammo", $"Tier{tier}_ammo.json")),
                AppearanceData = await DeserializeRequired<AppearanceTierData>(
                    Path.Combine(root, "Appearance", $"Tier{tier}_appearance.json")
                ),
                ChancesData = await DeserializeRequired<ChancesTierData>(Path.Combine(root, "Chances", $"Tier{tier}_chances.json")),
                EquipmentData = await DeserializeRequired<EquipmentTierData>(Path.Combine(root, "Equipment", $"Tier{tier}_equipment.json")),
                ModsData = await DeserializeRequired<Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>>(
                    Path.Combine(root, "Mods", $"Tier{tier}_mods.json")
                ),
            };
        }

        var data = new AllTierData { Tiers = tiers };
        ValidateEditableTierChances(data);
        return data;
    }

    private static void ValidateEditableTierChances(AllTierData data)
    {
        foreach (var (tier, tierData) in data.Tiers)
        {
            if (tier == 0)
            {
                continue;
            }

            foreach (var (botType, botData) in tierData.ChancesData.GetNamedBots())
            {
                var location = $"Tier {tier}, bot '{botType}'";
                if (botData.Chances is not { } chances)
                {
                    throw new InvalidDataException($"{location} is missing its chance data.");
                }

                foreach (var (category, weights) in chances.GetChanceGroups())
                {
                    if (weights == null)
                    {
                        throw new InvalidDataException($"{location} is missing chance weights for '{category}'.");
                    }
                }

                if (chances.Generation.Items is not { } generationItems)
                {
                    throw new InvalidDataException($"{location} is missing generation items.");
                }

                foreach (var (category, generationData) in generationItems.GetGenerationGroups())
                {
                    if (generationData is not { Weights: not null, Whitelist: not null })
                    {
                        throw new InvalidDataException($"{location}, generation group '{category}' must include weights and a whitelist.");
                    }
                }
            }
        }
    }

    private static int ExtractTierFromManifestPath(string path)
    {
        var file = Path.GetFileNameWithoutExtension(path);
        var tierPart = file.Split('_')[0];
        return int.Parse(tierPart.Replace("Tier", ""));
    }

    private async Task<T> DeserializeRequired<T>(string path)
    {
        return await jsonUtil.DeserializeFromFileAsync<T>(path) ?? throw new InvalidDataException($"Failed to deserialize: {path}");
    }

    public async Task AssignJsonDataFromPreset(string pathToMod)
    {
        var presetName = ModConfig.Config.PresetName;
        try
        {
            ActivatePreset(await LoadPresetForEditing(pathToMod, presetName));
            apbsLogger.Success($"Preset Loaded: {presetName}");
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            apbsLogger.Error($"Loading original APBS database instead. Preset '{presetName}' is invalid: {ex.Message}");
            ModConfig.Config.UsePreset = false;
            ModConfig.Config.PresetName = string.Empty;
            await AssignJsonData(pathToMod);
        }
    }

    public async Task<PresetEditorSelection> LoadPresetForEditing(string pathToMod, string presetName)
    {
        var presetRoot = GetPresetRoot(pathToMod, presetName);
        var manifest = await ReadPresetManifest(presetRoot);
        var dataRoot = Path.Combine(pathToMod, "Data");
        if (manifest.Version == PresetManifest.LegacyVersion)
        {
            return new PresetEditorSelection(presetName, await LoadTierFiles(dataRoot, presetRoot), PresetType.Replacement)
            {
                Baseline = await LoadTierFiles(dataRoot),
            };
        }

        var data = await LoadTierFiles(dataRoot);
        var baseline = ModConfig.DeepClone(data);
        var overrides = await ReadPresetChanges(presetRoot);
        PresetDelta.Apply(data, overrides);
        ValidateEditableTierChances(data);
        return new PresetEditorSelection(presetName, data) { Baseline = baseline };
    }

    public Action CapturePresetRollback(string pathToMod, string presetName)
    {
        var root = GetPresetRoot(pathToMod, presetName);
        var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        return () =>
        {
            foreach (var path in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                if (!files.ContainsKey(path))
                {
                    File.Delete(path);
                }
            }
            foreach (var (path, contents) in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, contents);
            }
        };
    }

    public Action CaptureRollback()
    {
        var clean = AllTierDataClean;
        var dirty = AllTierDataDirty;
        var editor = EditorPreset;
        var active = ActivePresetName;
        var tiers = tierInformation.Tiers;
        return () =>
        {
            AllTierDataClean = clean;
            AllTierDataDirty = dirty;
            EditorPreset = editor;
            ActivePresetName = active;
            tierInformation.Tiers = tiers;
        };
    }

    public void ActivatePreset(PresetEditorSelection preset)
    {
        AllTierDataClean = preset.Data;
        EditorPreset = preset;
        ActivePresetName = preset.Name;
    }

    public async Task AssignTierData(string pathToMod)
    {
        tierInformation.Tiers =
            await jsonUtil.DeserializeFromFileAsync<List<TierData>>(pathToMod + "/Data/Tiers/TierData.json")
            ?? throw new ArgumentNullException();
    }

    private bool ValidateLegacyPresetFolder(string fullPathToPresetRoot, out string errorMessage)
    {
        errorMessage = string.Empty;
        var subFolders = Directory
            .GetDirectories(fullPathToPresetRoot)
            .Select(Path.GetFileName)
            .Where(name =>
                name is not OverridesDirectory and not OverrideBackupDirectory
                && !(name!.StartsWith(".overrides-", StringComparison.Ordinal) && name.EndsWith(".tmp", StringComparison.Ordinal))
            )
            .ToArray();

        if (!subFolders.OrderBy(f => f).SequenceEqual(_expectedPresetStructure.Keys.OrderBy(f => f)))
        {
            errorMessage =
                $"Expected folders: [{string.Join(", ", _expectedPresetStructure.Keys)}], but found: [{string.Join(", ", subFolders)}]";
            return false;
        }

        foreach (var kvp in _expectedPresetStructure)
        {
            var folderName = kvp.Key;
            var requiredFiles = kvp.Value;

            var folderPath = Path.Combine(fullPathToPresetRoot, folderName);

            var filesInFolder = Directory.GetFiles(folderPath).Select(Path.GetFileName).ToArray();

            foreach (var requiredFile in requiredFiles)
            {
                if (!filesInFolder.Contains(requiredFile))
                {
                    errorMessage = $"Missing file in '{folderName}': {requiredFile}";
                    return false;
                }
            }

            if (filesInFolder.Length != requiredFiles.Length)
            {
                var extra = filesInFolder.Except(requiredFiles).ToArray();
                errorMessage =
                    extra.Length > 0
                        ? $"Folder '{folderName}' contains extra files: {string.Join(", ", extra)}"
                        : $"Folder '{folderName}' contains fewer files than expected.";
                return false;
            }
        }

        return true;
    }

    public async Task<PresetEditorSelection?> CreatePreset(string pathToMod, string presetName, PresetType presetType = PresetType.Override)
    {
        if (!Enum.IsDefined(presetType))
        {
            throw new InvalidDataException("Unknown preset type.");
        }

        var presetRoot = GetPresetRoot(pathToMod, presetName);
        if (Directory.Exists(presetRoot))
        {
            return null;
        }

        var data = await LoadTierFiles(Path.Combine(pathToMod, "Data"));
        var stagingRoot = Path.Combine(Path.GetDirectoryName(presetRoot)!, $".preset-{Guid.NewGuid():N}.tmp");
        Directory.CreateDirectory(stagingRoot);
        try
        {
            var manifest = new PresetManifest
            {
                PresetName = presetName,
                Version = presetType == PresetType.Replacement ? PresetManifest.LegacyVersion : PresetManifest.DeltaVersion,
                PresetType = presetType,
            };
            if (presetType == PresetType.Replacement)
            {
                await WriteReplacementPresetFiles(stagingRoot, manifest, data, CancellationToken.None);
            }
            else
            {
                await WritePresetFiles(stagingRoot, manifest, [], CancellationToken.None);
            }
            Directory.Move(stagingRoot, presetRoot);
            return new PresetEditorSelection(presetName, data, presetType) { Baseline = ModConfig.DeepClone(data) };
        }
        catch (IOException) when (Directory.Exists(presetRoot))
        {
            return null;
        }
        finally
        {
            if (Directory.Exists(stagingRoot))
            {
                try
                {
                    if (presetType == PresetType.Replacement)
                    {
                        CleanTemporaryReplacement(stagingRoot);
                    }
                    else
                    {
                        File.Delete(Path.Combine(stagingRoot, "manifest.json"));
                        RemoveOverrideDirectory(Path.Combine(stagingRoot, OverridesDirectory));
                        Directory.Delete(stagingRoot);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    apbsLogger.Warning($"Could not remove temporary preset folder '{stagingRoot}': {ex.Message}");
                }
            }
        }
    }

    public async Task<AllTierData> SavePresetChangesToDisk(
        string pathToMod,
        string presetName,
        AllTierData edited,
        CancellationToken cancellationToken,
        PresetType presetType
    )
    {
        var presetRoot = GetPresetRoot(pathToMod, presetName);
        if (!Enum.IsDefined(presetType))
        {
            throw new InvalidDataException("Unknown preset type.");
        }
        var currentManifest = await ReadPresetManifest(presetRoot);
        var isLegacy = currentManifest.PresetType == PresetType.Replacement;
        if (!isLegacy && presetType != PresetType.Override)
        {
            throw new InvalidOperationException("A saved override preset cannot be converted to a replacement.");
        }

        var manifest = new PresetManifest
        {
            PresetName = presetName,
            Version = presetType == PresetType.Replacement ? PresetManifest.LegacyVersion : PresetManifest.DeltaVersion,
            PresetType = presetType,
        };
        if (presetType == PresetType.Replacement)
        {
            await WriteReplacementPresetFiles(presetRoot, manifest, edited, cancellationToken);
            return edited;
        }

        if (!isLegacy)
        {
            await ReadPresetChanges(presetRoot);
        }

        var baseline = await LoadTierFiles(Path.Combine(pathToMod, "Data"));
        var changes = PresetDelta.Create(baseline, edited);
        await WritePresetFiles(presetRoot, manifest, changes, cancellationToken, baseline, edited);

        if (isLegacy)
        {
            RemoveLegacyTierFiles(presetRoot);
        }

        return baseline;
    }

    private static string GetPresetRoot(string pathToMod, string presetName)
    {
        if (
            string.IsNullOrWhiteSpace(presetName)
            || presetName.EndsWith('.')
            || presetName.EndsWith(' ')
            || presetName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || !string.Equals(presetName, Path.GetFileName(presetName), StringComparison.Ordinal)
        )
        {
            throw new InvalidDataException("A preset name must be a single valid folder name.");
        }

        var presetsRoot = Path.GetFullPath(Path.Combine(pathToMod, "Presets"));
        var presetRoot = Path.GetFullPath(Path.Combine(presetsRoot, presetName));
        if (!string.Equals(Path.GetDirectoryName(presetRoot), presetsRoot, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Preset folder must be directly under Presets.");
        }

        return presetRoot;
    }

    private async Task<PresetManifest> ReadPresetManifest(string presetRoot)
    {
        var manifest = await DeserializeRequired<PresetManifest>(Path.Combine(presetRoot, "manifest.json"));
        var expectedType = manifest.Version == PresetManifest.LegacyVersion ? PresetType.Replacement : PresetType.Override;
        if (manifest.PresetType.HasValue && manifest.PresetType != expectedType)
        {
            throw new InvalidDataException("Preset type does not match its storage version.");
        }
        manifest.PresetType = expectedType;

        switch (manifest.Version)
        {
            case PresetManifest.LegacyVersion:
                if (!ValidateLegacyPresetFolder(presetRoot, out var errorMessage))
                {
                    throw new InvalidDataException(errorMessage);
                }
                break;
            case PresetManifest.DeltaVersion:
                break;
            default:
                throw new InvalidDataException($"Unsupported or incomplete preset manifest version {manifest.Version}.");
        }

        return manifest;
    }

    private Task<List<PresetChange>> ReadPresetChanges(string presetRoot)
    {
        var overridesRoot = Path.Combine(presetRoot, OverridesDirectory);
        var backupRoot = Path.Combine(presetRoot, OverrideBackupDirectory);

        return ReadOverrideFiles(Directory.Exists(overridesRoot) ? overridesRoot : backupRoot);
    }

    private async Task<List<PresetChange>> ReadOverrideFiles(string overridesRoot)
    {
        var changes = new List<PresetChange>();
        foreach (var (section, fileName) in _overrideFiles)
        {
            var path = Path.Combine(overridesRoot, fileName);
            var sectionChanges = await DeserializeRequired<List<PresetChange>>(path);
            if (sectionChanges.Any(change => change.Path is not { Length: > 0 } || change.Path[0] != section))
            {
                throw new InvalidDataException($"Preset override file '{path}' contains changes for another section or an invalid path.");
            }

            changes.AddRange(sectionChanges);
        }

        return changes;
    }

    private async Task WriteReplacementPresetFiles(
        string presetRoot,
        PresetManifest manifest,
        AllTierData edited,
        CancellationToken cancellationToken
    )
    {
        if ((File.GetAttributes(presetRoot) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException($"Preset folder '{presetRoot}' is a directory link.");
        }

        var stagingRoot = Path.Combine(presetRoot, $".replacement-{Guid.NewGuid():N}.tmp");
        var backupRoot = Path.Combine(presetRoot, $".replacement-{Guid.NewGuid():N}.backup");
        var manifestPath = Path.Combine(presetRoot, "manifest.json");
        var movedFolders = new List<string>();
        var installedFolders = new List<string>();
        var committed = false;
        Directory.CreateDirectory(stagingRoot);
        Directory.CreateDirectory(backupRoot);
        try
        {
            foreach (var (folder, _) in _expectedPresetStructure)
            {
                Directory.CreateDirectory(Path.Combine(stagingRoot, folder));
            }

            foreach (var (tier, data) in edited.Tiers.Where(pair => pair.Key != 0))
            {
                await WriteSection("Ammo", data.AmmoData);
                await WriteSection("Appearance", data.AppearanceData);
                await WriteSection("Chances", data.ChancesData);
                await WriteSection("Equipment", data.EquipmentData);
                await WriteSection("Mods", data.ModsData);

                async Task WriteSection<T>(string section, T value)
                {
                    var file = Path.Combine(stagingRoot, section, $"Tier{tier}_{section.ToLowerInvariant()}.json");
                    await File.WriteAllTextAsync(file, jsonUtil.Serialize(value, true)!, cancellationToken);
                }
            }

            var verified = await LoadTierFiles(Path.Combine(ModConfig.ModPath, "Data"), stagingRoot);
            if (PresetDelta.Create(edited, verified).Count != 0)
            {
                throw new InvalidDataException("Saved replacement data did not reproduce the edited preset.");
            }

            await File.WriteAllTextAsync(
                Path.Combine(stagingRoot, "manifest.json"),
                jsonUtil.Serialize(manifest, true)!,
                cancellationToken
            );
            var verifiedManifest = await DeserializeRequired<PresetManifest>(Path.Combine(stagingRoot, "manifest.json"));
            if (
                verifiedManifest.PresetType != manifest.PresetType
                || verifiedManifest.PresetName != manifest.PresetName
                || verifiedManifest.Version != manifest.Version
            )
            {
                throw new InvalidDataException("Could not verify the replacement preset manifest.");
            }

            if (File.Exists(manifestPath))
            {
                File.Copy(manifestPath, Path.Combine(backupRoot, "manifest.json"));
            }

            cancellationToken.ThrowIfCancellationRequested();
            foreach (var (folder, _) in _expectedPresetStructure)
            {
                var destination = Path.Combine(presetRoot, folder);
                if (Directory.Exists(destination))
                {
                    if ((File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0)
                    {
                        throw new InvalidDataException($"Preset folder '{destination}' is a directory link.");
                    }
                    Directory.Move(destination, Path.Combine(backupRoot, folder));
                    movedFolders.Add(folder);
                }
                Directory.Move(Path.Combine(stagingRoot, folder), destination);
                installedFolders.Add(folder);
            }

            File.Move(Path.Combine(stagingRoot, "manifest.json"), manifestPath, true);
            committed = true;
        }
        catch
        {
            foreach (var folder in installedFolders.AsEnumerable().Reverse())
            {
                Directory.Move(Path.Combine(presetRoot, folder), Path.Combine(stagingRoot, folder));
            }
            foreach (var folder in movedFolders.AsEnumerable().Reverse())
            {
                Directory.Move(Path.Combine(backupRoot, folder), Path.Combine(presetRoot, folder));
            }
            throw;
        }
        finally
        {
            CleanTemporaryReplacement(stagingRoot);
            if (committed || !movedFolders.Any(folder => Directory.Exists(Path.Combine(backupRoot, folder))))
            {
                CleanTemporaryReplacement(backupRoot);
            }
        }
    }

    private void CleanTemporaryReplacement(string root)
    {
        try
        {
            foreach (var (folder, files) in _expectedPresetStructure)
            {
                var path = Path.Combine(root, folder);
                if (!Directory.Exists(path))
                {
                    continue;
                }
                foreach (var file in files)
                {
                    File.Delete(Path.Combine(path, file));
                }
                Directory.Delete(path);
            }
            File.Delete(Path.Combine(root, "manifest.json"));
            Directory.Delete(root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            apbsLogger.Warning($"Could not remove temporary replacement directory '{root}': {ex.Message}");
        }
    }

    private async Task WritePresetFiles(
        string presetRoot,
        PresetManifest? manifest,
        List<PresetChange> changes,
        CancellationToken cancellationToken,
        AllTierData? baseline = null,
        AllTierData? edited = null
    )
    {
        var overridesRoot = Path.Combine(presetRoot, OverridesDirectory);
        var backupRoot = Path.Combine(presetRoot, OverrideBackupDirectory);
        var stagingRoot = Path.Combine(presetRoot, $".overrides-{Guid.NewGuid():N}.tmp");
        var manifestPath = Path.Combine(presetRoot, "manifest.json");
        var temporaryManifestPath = Path.Combine(presetRoot, $".manifest-{Guid.NewGuid():N}.tmp");

        if ((File.GetAttributes(presetRoot) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException($"Preset folder '{presetRoot}' is a directory link.");
        }

        Directory.CreateDirectory(stagingRoot);
        try
        {
            var changesBySection = changes.ToLookup(change => change.Path[0]);
            foreach (var (section, fileName) in _overrideFiles)
            {
                var path = Path.Combine(stagingRoot, fileName);
                await File.WriteAllTextAsync(path, jsonUtil.Serialize(changesBySection[section].ToArray(), true)!, cancellationToken);
            }

            if (manifest != null)
            {
                await File.WriteAllTextAsync(temporaryManifestPath, jsonUtil.Serialize(manifest, true)!, cancellationToken);
                var writtenManifest = await DeserializeRequired<PresetManifest>(temporaryManifestPath);
                if (
                    writtenManifest.Version != manifest.Version
                    || writtenManifest.PresetName != manifest.PresetName
                    || writtenManifest.PresetType != manifest.PresetType
                )
                {
                    throw new InvalidDataException("Could not verify the preset manifest.");
                }
            }

            var writtenChanges = await ReadOverrideFiles(stagingRoot);
            if (writtenChanges.Count != changes.Count)
            {
                throw new InvalidDataException("Could not verify the preset overrides.");
            }

            if (baseline != null)
            {
                PresetDelta.Apply(baseline, writtenChanges, edited);
                ValidateEditableTierChances(baseline);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(overridesRoot))
            {
                if ((File.GetAttributes(overridesRoot) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidDataException($"Preset override folder '{overridesRoot}' is a directory link.");
                }

                RemoveOverrideDirectory(backupRoot);
                Directory.Move(overridesRoot, backupRoot);
            }

            Directory.Move(stagingRoot, overridesRoot);
            if (manifest != null)
            {
                File.Move(temporaryManifestPath, manifestPath, true);
            }

            TryRemoveOverrideDirectory(backupRoot);
        }
        finally
        {
            RemoveTemporaryPresetFile(temporaryManifestPath);
            TryRemoveOverrideDirectory(stagingRoot);
        }
    }

    private static void RemoveOverrideDirectory(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException($"Preset override folder '{path}' is a directory link.");
        }

        foreach (var fileName in _overrideFiles.Values)
        {
            File.Delete(Path.Combine(path, fileName));
        }

        Directory.Delete(path);
    }

    private void TryRemoveOverrideDirectory(string path)
    {
        try
        {
            RemoveOverrideDirectory(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            apbsLogger.Warning($"Could not remove temporary override directory '{path}': {ex.Message}");
        }
    }

    private void RemoveTemporaryPresetFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            apbsLogger.Warning($"Could not remove temporary preset file '{path}': {ex.Message}");
        }
    }

    private void RemoveLegacyTierFiles(string presetRoot)
    {
        try
        {
            if (
                (File.GetAttributes(presetRoot) & FileAttributes.ReparsePoint) != 0
                || (File.GetAttributes(Path.GetDirectoryName(presetRoot)!) & FileAttributes.ReparsePoint) != 0
            )
            {
                apbsLogger.Warning($"Legacy preset files were kept because '{presetRoot}' uses a directory link.");
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            apbsLogger.Warning($"Could not verify the legacy preset path '{presetRoot}': {ex.Message}");
            return;
        }

        foreach (var (folderName, files) in _expectedPresetStructure)
        {
            var folderPath = Path.Combine(presetRoot, folderName);
            try
            {
                if ((File.GetAttributes(folderPath) & FileAttributes.ReparsePoint) != 0)
                {
                    apbsLogger.Warning($"Legacy preset files were kept because '{folderPath}' is a directory link.");
                    continue;
                }

                foreach (var file in files)
                {
                    File.Delete(Path.Combine(folderPath, file));
                }

                if (!Directory.EnumerateFileSystemEntries(folderPath).Any())
                {
                    Directory.Delete(folderPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                apbsLogger.Warning($"Could not remove legacy preset files from '{folderPath}': {ex.Message}");
            }
        }
    }
}
