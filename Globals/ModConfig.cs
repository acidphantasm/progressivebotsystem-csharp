using System.Reflection;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Services;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Globals;

[Injectable(TypePriority = OnLoadOrder.Preload)]
public class ModConfig : IOnLoad
{
    private static ApbsLogger _apbsLogger = null!;
    private static ModHelper _modHelper = null!;
    private static JsonUtil _jsonUtil = null!;
    private static FileUtil _fileUtil = null!;
    private static BotConfigHelper _botConfigHelper = null!;
    private static BotEventService _botEventService = null!;
    private static DataLoader _dataLoader = null!;
    private static PresetApplicationService _presetApplicationService = null!;
    private static BotBlacklistService _botBlacklistService = null!;
    private static ItemImportService _itemImportService = null!;
    private static DateHelper _dateHelper = null!;
    private static CustomBotLootCacheService _customBotLootCacheService = null!;
    private static ConfigBaselineService _configBaselineService = null!;

    private static int _isActivelyProcessingFlag;
    public static string ModPath = string.Empty;

    public static bool WttBackport;
    public static bool PrestigeBackport;
    public static bool WttPackNStrap;

    public static readonly int CurrentVanillaMappingManifestVersion = 3;

    public ModConfig(
        ModHelper modHelper,
        ApbsLogger apbsLogger,
        JsonUtil jsonUtil,
        FileUtil fileUtil,
        BotConfigHelper botConfigHelper,
        BotEventService botEventService,
        DataLoader dataLoader,
        PresetApplicationService presetApplicationService,
        BotBlacklistService botBlacklistService,
        ItemImportService itemImportService,
        DateHelper dateHelper,
        CustomBotLootCacheService customBotLootCacheService,
        ConfigBaselineService configBaselineService
    )
    {
        _apbsLogger = apbsLogger;
        _modHelper = modHelper;
        _jsonUtil = jsonUtil;
        _fileUtil = fileUtil;
        _botConfigHelper = botConfigHelper;
        _botEventService = botEventService;
        _dataLoader = dataLoader;
        _presetApplicationService = presetApplicationService;
        _botBlacklistService = botBlacklistService;
        _itemImportService = itemImportService;
        _dateHelper = dateHelper;
        _customBotLootCacheService = customBotLootCacheService;
        _configBaselineService = configBaselineService;
        ModPath = _modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
    }

    public static ApbsServerConfig Config { get; private set; } = null!;
    public static ApbsServerConfig OriginalConfig { get; private set; } = null!;
    public static ApbsBlacklistConfig Blacklist { get; private set; } = null!;
    public static ApbsBlacklistConfig OriginalBlacklist { get; private set; } = null!;

    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var configPath = Path.Combine(ModPath, "config.json");
        var blacklistPath = Path.Combine(ModPath, "blacklists.json");
        var defaultConfigPath = Path.Combine(ModPath, "Data", "DefaultConfigs", "config.default.json");
        var defaultBlacklistPath = Path.Combine(ModPath, "Data", "DefaultConfigs", "blacklists.default.json");

        if (!File.Exists(configPath))
        {
            File.Copy(defaultConfigPath, configPath);
        }

        if (!File.Exists(blacklistPath))
        {
            File.Copy(defaultBlacklistPath, blacklistPath);
        }

        var rawConfig = await _fileUtil.ReadFileAsync(configPath, cancellationToken);
        var rawBlacklist = await _fileUtil.ReadFileAsync(blacklistPath, cancellationToken);
        var rawDefaultConfig = await _fileUtil.ReadFileAsync(defaultConfigPath, cancellationToken);
        var rawDefaultBlacklist = await _fileUtil.ReadFileAsync(defaultBlacklistPath, cancellationToken);

        Config = _jsonUtil.Deserialize<ApbsServerConfig>(rawConfig) ?? throw new ArgumentNullException();
        _apbsLogger.FlushStartupDebug();
        _apbsLogger.Debug("ModConfig.OnLoad()");

        if (ConfigHelper.IsJsonOutdated(rawConfig, rawDefaultConfig, Config))
        {
            await _fileUtil.WriteFileAsync(configPath, _jsonUtil.Serialize(Config, true)!, cancellationToken);
            _apbsLogger.Success("Config updated and/or repaired.");
        }

        OriginalConfig = DeepClone(Config);

        Blacklist = _jsonUtil.Deserialize<ApbsBlacklistConfig>(rawBlacklist) ?? throw new ArgumentNullException();

        if (ConfigHelper.IsJsonOutdated(rawBlacklist, rawDefaultBlacklist))
        {
            _apbsLogger.Warning("Blacklist is missing new properties, updating...");
            await _fileUtil.WriteFileAsync(blacklistPath, _jsonUtil.Serialize(Blacklist, true)!, cancellationToken);
            _apbsLogger.Success("Blacklist updated with new default values for missing properties.");
        }

        OriginalBlacklist = DeepClone(Blacklist);
    }

    private static Action CaptureRollback()
    {
        var config = DeepClone(OriginalConfig);
        var blacklist = DeepClone(OriginalBlacklist);
        var restoreBaseline = _configBaselineService.CaptureRollback();
        var restoreData = _dataLoader.CaptureRollback();
        var restoreDate = _dateHelper.CaptureRollback();
        return () =>
        {
            restoreBaseline();
            restoreData();
            restoreDate();
            Config = config;
            OriginalConfig = DeepClone(config);
            Blacklist = blacklist;
            OriginalBlacklist = DeepClone(blacklist);
            _customBotLootCacheService.ClearApbsCache();
        };
    }

    public static async Task<ConfigOperationResult> ReloadConfig(CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
        {
            return ConfigOperationResult.ActiveProcess;
        }

        Action? rollback = null;
        try
        {
            rollback = CaptureRollback();
            var configPath = Path.Combine(ModPath, "config.json");
            var blacklistPath = Path.Combine(ModPath, "blacklists.json");

            var configTask = _jsonUtil.DeserializeFromFileAsync<ApbsServerConfig>(configPath, cancellationToken);
            var blacklistTask = _jsonUtil.DeserializeFromFileAsync<ApbsBlacklistConfig>(blacklistPath, cancellationToken);

            await Task.WhenAll(configTask, blacklistTask);

            Config = configTask.Result ?? throw new ArgumentNullException(nameof(Config));
            OriginalConfig = DeepClone(Config);
            Blacklist = blacklistTask.Result ?? throw new ArgumentNullException(nameof(Blacklist));
            OriginalBlacklist = DeepClone(Blacklist);

            _configBaselineService.Restore();
            await _dataLoader.AssignTierData(ModPath);

            if (Config.UsePreset)
            {
                await _dataLoader.AssignJsonDataFromPreset(ModPath);
            }
            else
            {
                await _dataLoader.AssignJsonData(ModPath);
            }

            // DeepClone the Clean data into the Dirty data for use
            _dataLoader.AllTierDataDirty = DeepClone(_dataLoader.AllTierDataClean);

            await Task.Run(() => _dateHelper.OnLoadAsync(cancellationToken), cancellationToken);
            await _itemImportService.OnLoadAsync(cancellationToken);
            await Task.Run(() => _botConfigHelper.ReapplyConfig(), cancellationToken);
            await Task.Run(() => _botBlacklistService.RunBlacklisting(), cancellationToken);
            await Task.Run(() => _botEventService.ApplyEvents(), cancellationToken);
            _customBotLootCacheService.ClearApbsCache();

            _apbsLogger.Success("ModConfig reloaded successfully.");
            return ConfigOperationResult.Success;
        }
        catch (Exception ex)
        {
            rollback?.Invoke();
            _apbsLogger.Error($"Failed to reload config: {ex.Message}");
            return ConfigOperationResult.Failure;
        }
        finally
        {
            Interlocked.Exchange(ref _isActivelyProcessingFlag, 0);
        }
    }

    public static async Task<bool> StagePresetSelection(
        bool enabled,
        string presetName,
        bool create = false,
        PresetType presetType = PresetType.Override
    )
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
        {
            throw new InvalidOperationException("Another configuration operation is running.");
        }

        try
        {
            if (
                !create
                && enabled == Config.UsePreset
                && presetName == Config.PresetName
                && (presetName.Length == 0 || _dataLoader.EditorPreset?.Name == presetName)
            )
            {
                return true;
            }

            EnsureNoPendingPresetEdits();

            PresetEditorSelection? selection = null;
            if (create || enabled && presetName.Length > 0)
            {
                selection = create
                    ? await _dataLoader.CreatePreset(ModPath, presetName, presetType)
                    : await _dataLoader.LoadPresetForEditing(ModPath, presetName);
                if (selection == null)
                {
                    return false;
                }

                EnsureNoPendingPresetEdits();
            }

            _dataLoader.EditorPreset = selection;
            Config.UsePreset = enabled;
            Config.PresetName = enabled ? presetName : string.Empty;
            return true;
        }
        finally
        {
            Interlocked.Exchange(ref _isActivelyProcessingFlag, 0);
        }
    }

    private static void EnsureNoPendingPresetEdits()
    {
        if (PresetStateService.Instance.HasPendingPresetChanges())
        {
            throw new InvalidOperationException("Save or discard your current preset edits before changing presets.");
        }
    }

    public static async Task<ConfigOperationResult> SaveConfig(bool savePresetToDisk = false, CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
        {
            return ConfigOperationResult.ActiveProcess;
        }

        Action? rollback = null;
        Action? rollbackFiles = null;
        try
        {
            rollback = CaptureRollback();
            var pathToMod = _modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
            var configPath = Path.Combine(pathToMod, "config.json");
            var blacklistPath = Path.Combine(pathToMod, "blacklists.json");

            var presetNameChange =
                Config.UsePreset != OriginalConfig.UsePreset
                || !string.Equals(Config.PresetName, OriginalConfig.PresetName, StringComparison.Ordinal);
            var preset = _dataLoader.EditorPreset;
            savePresetToDisk = savePresetToDisk || PresetStateService.Instance.HasPendingPresetChanges();

            var presetActivationNeeded =
                Config.UsePreset
                && (
                    savePresetToDisk
                    || presetNameChange
                    || !string.Equals(_dataLoader.ActivePresetName, Config.PresetName, StringComparison.Ordinal)
                );

            if (savePresetToDisk || Config.UsePreset)
            {
                if (!Config.UsePreset || preset == null || !string.Equals(preset.Name, Config.PresetName, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Select a preset before saving its settings or changes.");
                }

                if (savePresetToDisk)
                {
                    var edited = _presetApplicationService.ApplyPresetChanges(preset.Data);
                    preset = preset with { Data = edited };
                    _dataLoader.EditorPreset = preset;
                }
            }

            _configBaselineService.Restore();
            await _dataLoader.AssignTierData(ModPath);

            if (!Config.UsePreset)
            {
                await _dataLoader.AssignJsonData(ModPath);
            }
            else if (presetActivationNeeded && preset != null)
            {
                _dataLoader.ActivatePreset(preset);
            }

            // DeepClone the Clean data into the Dirty data for use
            _dataLoader.AllTierDataDirty = DeepClone(_dataLoader.AllTierDataClean);

            await Task.Run(() => _dateHelper.OnLoadAsync(cancellationToken), cancellationToken);
            await _itemImportService.OnLoadAsync(cancellationToken);
            await Task.Run(() => _botConfigHelper.ReapplyConfig(), cancellationToken);
            await Task.Run(() => _botBlacklistService.RunBlacklisting(), cancellationToken);
            await Task.Run(() => _botEventService.ApplyEvents(), cancellationToken);
            _customBotLootCacheService.ClearApbsCache();

            var previousConfig = await File.ReadAllBytesAsync(configPath, cancellationToken);
            var previousBlacklist = await File.ReadAllBytesAsync(blacklistPath, cancellationToken);
            var restorePreset = savePresetToDisk && preset != null ? _dataLoader.CapturePresetRollback(pathToMod, preset.Name) : null;

            rollbackFiles = () =>
            {
                restorePreset?.Invoke();
                File.WriteAllBytes(configPath, previousConfig);
                File.WriteAllBytes(blacklistPath, previousBlacklist);
            };

            if (savePresetToDisk && preset != null)
            {
                await _dataLoader.SavePresetChangesToDisk(pathToMod, preset.Name, preset.Data, cancellationToken, preset.PresetType);
                _dataLoader.EditorPreset = await _dataLoader.LoadPresetForEditing(pathToMod, preset.Name);
            }

            var serializedConfigTask = Task.Run(() => _jsonUtil.Serialize(Config, true), cancellationToken);
            var serializedBlacklistTask = Task.Run(() => _jsonUtil.Serialize(Blacklist, true), cancellationToken);
            await Task.WhenAll(serializedConfigTask, serializedBlacklistTask);

            var writeConfigTask = _fileUtil.WriteFileAsync(configPath, serializedConfigTask.Result!, cancellationToken);
            var writeBlacklistTask = _fileUtil.WriteFileAsync(blacklistPath, serializedBlacklistTask.Result!, cancellationToken);
            await Task.WhenAll(writeConfigTask, writeBlacklistTask);

            // Update 'Original' config stuff since we've saved so the 'Undo' function works
            OriginalConfig = DeepClone(Config);
            OriginalBlacklist = DeepClone(Blacklist);

            if (Config.UsePreset && presetActivationNeeded)
            {
                _apbsLogger.Success(savePresetToDisk ? $"Preset Saved & Loaded: {preset!.Name}" : $"Preset Loaded: {preset!.Name}");
            }

            _apbsLogger.Success("ModConfig saved successfully.");
            return ConfigOperationResult.Success;
        }
        catch (Exception ex)
        {
            rollback?.Invoke();
            try
            {
                rollbackFiles?.Invoke();
            }
            catch (Exception rollbackException)
            {
                _apbsLogger.Error($"Failed to restore saved files: {rollbackException.Message}");
            }
            _apbsLogger.Error($"Failed to save config: {ex.Message}");
            return ConfigOperationResult.Failure;
        }
        finally
        {
            Interlocked.Exchange(ref _isActivelyProcessingFlag, 0);
        }
    }

    public static T DeepClone<T>(T source)
    {
        var json = _jsonUtil.Serialize(source);
        return _jsonUtil.Deserialize<T>(json)!;
    }
}
