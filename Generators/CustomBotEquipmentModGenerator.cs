using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Globalization;
using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Bot;
using SPTarkov.Server.Core.Services.Items;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;
using SPTarkov.Server.Core.Utils.Collections;

namespace ProgressiveBotSystem.Generators;

[Injectable(TypePriority = OnLoadOrder.PostLoad)]
public class CustomBotEquipmentModGenerator(
    ISptLogger<CustomBotEquipmentModGenerator> logger,
    RandomUtil randomUtil,
    ItemHelper itemHelper,
    BotEquipmentFilterService botEquipmentFilterService,
    ItemFilterService itemFilterService,
    BotWeaponModLimitService botWeaponModLimitService,
    BotHelper botHelper,
    BotGeneratorHelper botGeneratorHelper,
    BotWeaponGeneratorHelper botWeaponGeneratorHelper,
    WeightedRandomHelper weightedRandomHelper,
    PresetHelper presetHelper,
    ServerLocalisationService serverLocalisationService,
    BotEquipmentModPoolService botEquipmentModPoolService,
    BotConfig botConfig,
    ICloner cloner
)
{
    private const string ModRecieverKey = "mod_reciever";
    private const string ModMount001Key = "mod_mount_001";
    private const string ModGasBlockKey = "mod_gas_block";
    private const string ModPistolGrip = "mod_pistol_grip";
    private const string ModStockKey = "mod_stock";
    private const string ModBarrelKey = "mod_barrel";
    private const string ModHandguardKey = "mod_handguard";
    private const string ModMountKey = "mod_mount";
    private const string ModScopeKey = "mod_scope";
    private const string ModScope000Key = "mod_scope_000";

    // FrontSight/Rear Sight
    private static readonly HashSet<string> _modSightIds = ["mod_sight_front", "mod_sight_rear"];

    // Slots that hold muzzles
    private static readonly HashSet<string> _modMuzzleSlots = ["mod_muzzle", "mod_muzzle_000", "mod_muzzle_001"];

    // Slots a weapon can store its stock in
    private static readonly HashSet<string> _stockSlots = ["mod_stock", "mod_stock_000", "mod_stock_001", "mod_stock_akms"];

    // Slots that hold cartridges
    private static readonly HashSet<string> _cartridgeHolderSlots =
    [
        "mod_magazine",
        "patron_in_weapon",
        "patron_in_weapon_000",
        "patron_in_weapon_001",
        "cartridges",
    ];

    private static readonly FrozenSet<MongoId> _questRestrictedOptics =
    [
        "5a1eaa87fcdbcb001865f75e", // REAP-IR
        "5a1ead28fcdbcb001912fa9f", // DLOC-IRD
        "5a7c74b3e899ef0014332c29", // NSPU-M
        "5b3b6dc75acfc47a8773fb1e", // Vulcan base
        "5d1b5e94d7ad1a2b865a96b0", // FLIR
        "609bab8b455afd752b2e6138", // T12W
        "63fc449f5bd61c6cf3784a88", // Zeus base
        "63fc44e2429a8a166c7f61e6", // Zeus-Pro
    ];

    private static readonly FrozenSet<MongoId> _thermalQuestOptics =
    [
        "5a1eaa87fcdbcb001865f75e", // REAP-IR
        "5d1b5e94d7ad1a2b865a96b0", // FLIR
        "609bab8b455afd752b2e6138", // T12W
        "63fc44e2429a8a166c7f61e6", // Zeus-Pro
    ];
    private readonly ConcurrentDictionary<MongoId, HashSet<MongoId>> _barrelModsCache = new();

    private readonly ConcurrentDictionary<MongoId, bool> _canHoldSilencerCache = new();

    private readonly FrozenSet<MongoId> _globallyBlacklistedMods =
    [
        .. _questRestrictedOptics,
        "686a5a6247c881f613196f91", // canted aiming attachment from echos of tarkov
        "b098f4d751ddc6246acdf160", // B-22 Attachment from EpicRangeTime-Weapons
        "b2d57758abe9bb9345c58e4a", // 34mm gieselle mount from EpicRangeTime-Weapons
        "67ea8b32e0d7701fc6bfc5bf", // 34mm gieselle mount from EpicRangeTime-Weapons
        "6cec33dd595d9c2d4e531eb7", // Weird split handguard from EpicRangeTime-Weapons
        "7422ca92107da0fc0e26f7d9", // Weird split handguard from EpicRangeTime-Weapons
        "cbba369e0fbb09a1eda36c83", // Weird split handguard from EpicRangeTime-Weapons
        "672e2e75c7c7c5232e513062", // Transparent dust cover from MoxoPixel-TGC
        "672e37d178e24689d6ff50ce", // Range finder from Black-Core
        "5c110624d174af029e69734c", // NVG/Thermals
        "6478641c19d732620e045e17", // ECHO1
        "5ae30e795acfc408fb139a0b", // M4A1 Dumb Gasblock
        "5c11046cd174af02a012e42b", // PVS-7
        "544a3f024bdc2d1d388b4568", // Bugged optics
        "544a3d0a4bdc2d1b388b4567", // NXS Scope
        "5cf638cbd7f00c06595bc936",
        "576fd4ec2459777f0b518431",
        "5c82343a2e221644f31c0611",
        "5d0a29ead7ad1a0026013f27",
        "5dfe6104585a0c3e995c7b82",
        "618b9643526131765025ab35",
        "618bab21526131765025ab3f",
        "6171407e50224f204c1da3c5",
        "5aa66a9be5b5b0214e506e89", // 34mm optic mounts
        "5aa66be6e5b5b0214e506e97",
        "5aa66c72e5b5b00016327c93",
        "5c86592b2e2216000e69e77c",
        "61713cc4d8e3106d9806c109",
        "62811f461d5df4475f46a332",
        "6761759e7ee06333f108bf86",
        "676175789dcee773150c6925",
        "5648b62b4bdc2d9d488b4585", // General Attachments
        "5c0e2ff6d174af02a1659d4a",
        "5c0e2f5cd174af02a012cfc9",
        "5c6592372e221600133e47d7",
        "544a378f4bdc2d30388b4567",
        "5d1340bdd7ad1a0e8d245aab",
        "6764139c44b3c96e7b0e2f7b",
        "67641a851b2899700609901a",
        "67641b461c2eb66ade05dba6",
        "676176a162e0497044079f46",
        "67641bec4ad898aa100c1079",
        "628120f210e26c1f344e6558", // AXMC .308 conversion part
        "62811d61578c54356d6d67ea", // AXMC .308 conversion part
        "628120415631d45211793c99", // AXMC .308 conversion part
        "6281214c1d5df4475f46a33a", // AXMC .308 conversion part
        "6281215b4fa03b6b6c35dc6c", // AXMC .308 conversion part
        "628121651d5df4475f46a33c", // AXMC .308 conversion part
        "6761765f1f08ed5e8800b7a6",
        "671d85439ae8365d69117ba6",
        "6241c2c2117ad530666a5108", // airsoft mag
        "670e8eab8c1bb0e5a7075acf",
        "671d8617a3e45c1f5908278c",
        "671d8ac8a3e45c1f59082799",
        "671d8b38b769f0d88c0950f8",
        "671d8b8c0959c721a50ca838",
        "55d5f46a4bdc2d1b198b4567",
        "57ffb0062459777a045af529",
        "5a37cb10c4a282329a73b4e7",
        "5d0a29fed7ad1a002769ad08",
        "57dc334d245977597164366f",
        "618a75c9a3884f56c957ca1b",
        "59e5f5a486f7746c530b3ce2",
        "55d481904bdc2d8c2f8b456a",
        "5b1fb3e15acfc4001637f068",
        "564ca9df4bdc2d35148b4569",
        "61a4cda622af7f4f6a3ce617", // Rhino speedloader
    ];
    private readonly ConcurrentDictionary<MongoId, HashSet<MongoId>> _muzzleModsCache = new();

    /// <summary>
    ///     Check mods are compatible and add to array
    /// </summary>
    /// <param name="equipment">Equipment item to add mods to</param>
    /// <param name="parentId">Mod list to choose from</param>
    /// <param name="parentTemplate">parentId of item to add mod to</param>
    /// <param name="settings">Template object of item to add mods to</param>
    /// <param name="specificBlacklist">The relevant blacklist from bot.json equipment dictionary</param>
    /// <param name="forceNightVision">Whether the parent NVG slot already passed its spawn roll</param>
    /// <returns>Item + compatible mods as an array</returns>
    public List<Item> GenerateModsForEquipment(
        List<Item> equipment,
        string parentId,
        TemplateItem parentTemplate,
        ApbsGenerateEquipmentProperties settings,
        EquipmentFilterDetails specificBlacklist,
        bool forceNightVision = false
    )
    {
        // Get mod pool for the desired item
        if (!settings.ModPool.TryGetValue(parentTemplate.Id, out var compatibleModsPool))
        {
            logger.Warning($"bot: {settings.BotData.Role} lacks a mod slot pool for item: {parentTemplate.Id} {parentTemplate.Name}");
        }

        // Ensure the front_plate is before the back_plate
        var orderedCompatibleModsPool = (compatibleModsPool ?? [])
            .OrderBy(pair =>
            {
                if (pair.Key.Equals("front_plate", StringComparison.OrdinalIgnoreCase))
                {
                    return 0;
                }

                if (pair.Key.Equals("back_plate", StringComparison.OrdinalIgnoreCase))
                {
                    return 1;
                }

                return 2;
            })
            .ToList();

        var frontPlateSpawned = false;

        // Iterate over mod pool and choose mods to add to item
        foreach (var (modSlotName, modPool) in orderedCompatibleModsPool)
        {
            if (
                modSlotName.Equals("back_plate", StringComparison.OrdinalIgnoreCase)
                && !frontPlateSpawned
                && ShouldSkipBackPlate(settings.BotData.Role)
            )
            {
                continue;
            }

            // Get the templates slot object from db
            var itemSlotTemplate = GetModItemSlotFromDbTemplate(modSlotName, parentTemplate);
            if (itemSlotTemplate is null)
            {
                logger.Error(
                    serverLocalisationService.GetText(
                        "bot-mod_slot_missing_from_item",
                        new
                        {
                            modSlot = modSlotName,
                            parentId = parentTemplate.Id,
                            parentName = parentTemplate.Name,
                            botRole = settings.BotData.Role,
                        }
                    )
                );

                continue;
            }

            var equippedItems = settings.CheckHeadgearModCompatibility ? equipment.Concat(settings.Inventory.Items) : equipment;
            var canMountHeadset = settings.AllowMountedHeadset && !equippedItems.Any(item => IsMountedHeadset(item.Template));
            var forceMountedHeadset = canMountHeadset && settings.ForceMountedHeadset && modPool.Any(IsMountedHeadset);

            // Some helmets mount goggles directly in an equipment slot.
            var isNightVisionSlot =
                modSlotName.Equals("mod_nvg", StringComparison.OrdinalIgnoreCase) || modPool.Count > 0 && modPool.All(IsNightVisionDevice);
            if (isNightVisionSlot)
            {
                if (
                    !RaidInformation.NightTime
                    || !forceNightVision && !randomUtil.RollChance(settings.SpawnChances.EquipmentModsChances.GetValueOrDefault("mod_nvg"))
                )
                {
                    continue;
                }
            }
            else if (
                !forceMountedHeadset
                && ShouldModBeSpawned(
                    itemSlotTemplate,
                    modSlotName,
                    settings.SpawnChances.EquipmentModsChances,
                    settings.BotEquipmentConfig
                ) == ModSpawn.SKIP
            )
            {
                continue;
            }

            // Get pool of items we can add for this slot
            var modPoolToChooseFrom = modPool;

            // Filter the pool of items in blacklist
            var filteredModPool = FilterModsByBlacklist(modPoolToChooseFrom, specificBlacklist, modSlotName);
            if (filteredModPool.Count > 0)
            // use filtered pool as it has items in it
            {
                modPoolToChooseFrom = filteredModPool;
            }

            // Slot can hold armor plates + we are filtering possible items by bot level, handle
            if (
                settings.BotEquipmentConfig.FilterPlatesByLevel.GetValueOrDefault(false)
                && itemHelper.IsRemovablePlateSlot(modSlotName.ToLowerInvariant())
            )
            {
                int? frontPlateArmorClass = null;
                if (modSlotName.Equals("back_plate", StringComparison.OrdinalIgnoreCase) && ShouldCapPlateClass(settings.BotData.Role))
                {
                    var frontPlate = equipment.FirstOrDefault(item =>
                        item.SlotId.Equals("front_plate", StringComparison.OrdinalIgnoreCase)
                    );

                    if (frontPlate != null)
                    {
                        frontPlateArmorClass = itemHelper.GetItem(frontPlate.Template).Value?.Properties?.ArmorClass;
                    }
                }

                // Pass cap into plate filtering
                var plateSlotFilteringOutcome = FilterPlateModsForSlotByLevel(
                    settings,
                    modSlotName.ToLowerInvariant(),
                    compatibleModsPool.GetValueOrDefault(modSlotName),
                    parentTemplate,
                    frontPlateArmorClass
                );
                switch (plateSlotFilteringOutcome.Result)
                {
                    case Result.UNKNOWN_FAILURE:
                    case Result.NO_DEFAULT_FILTER:
                        if (logger.IsLogEnabled(LogLevel.Debug))
                        {
                            logger.Debug(
                                $"Plate slot: {modSlotName} selection for armor: {parentTemplate.Id} failed: {plateSlotFilteringOutcome.Result}, skipping"
                            );
                        }

                        continue;
                    case Result.LACKS_PLATE_WEIGHTS:
                        logger.Warning(
                            $"Plate slot: {modSlotName} lacks weights for armor: {parentTemplate.Id}, unable to adjust plate choice, using existing data"
                        );
                        break;
                }

                // Replace mod pool with pool of chosen plate items
                modPoolToChooseFrom = plateSlotFilteringOutcome.PlateModTemplates;
            }

            if (forceMountedHeadset)
            {
                modPoolToChooseFrom = modPoolToChooseFrom.Where(IsMountedHeadset).ToHashSet();
            }
            else if (settings.CheckHeadgearModCompatibility && !canMountHeadset)
            {
                modPoolToChooseFrom = modPoolToChooseFrom.Where(id => !IsMountedHeadset(id)).ToHashSet();
            }

            if (settings.CheckHeadgearModCompatibility)
            {
                if (modPoolToChooseFrom.Count == 0 && !itemSlotTemplate.Required)
                {
                    continue;
                }
            }

            if (!RaidInformation.NightTime && modPoolToChooseFrom.Any(IsNightVisionDevice))
            {
                modPoolToChooseFrom = modPoolToChooseFrom.Where(id => !IsNightVisionDevice(id)).ToHashSet();
            }

            // Choose random mod from pool and check its compatibility
            MongoId? modTpl = null;
            var found = false;
            modPoolToChooseFrom = ApplyGlobalModBlacklist(modPoolToChooseFrom);
            var exhaustableModPool = CreateExhaustableArray(modPoolToChooseFrom);
            while (exhaustableModPool.HasValues())
            {
                modTpl = exhaustableModPool.GetRandomValue();
                if (
                    !modTpl.Value.IsEmpty
                    && !botGeneratorHelper
                        .IsItemIncompatibleWithCurrentItems(equippedItems, modTpl.Value, modSlotName)
                        .Incompatible.GetValueOrDefault(false)
                )
                {
                    found = true;
                    break;
                }
            }

            // Compatible item not found but slot REQUIRES item, get random item from db
            if (!found && itemSlotTemplate.Required)
            {
                modTpl = GetRandomModTplFromItemDb(modTpl ?? MongoId.Empty(), itemSlotTemplate, modSlotName, equippedItems);
                found = modTpl is not null;
            }

            // Compatible item not found + not required - skip
            if (!(found || itemSlotTemplate.Required))
            {
                continue;
            }

            if (modTpl is null || modTpl.Value.IsEmpty)
            {
                continue;
            }

            // Get chosen mods db template and check it fits into slot
            if (
                settings.CheckHeadgearModCompatibility
                && (
                    !modTpl.HasValue
                    || !canMountHeadset && IsMountedHeadset(modTpl.Value)
                    || botGeneratorHelper.IsItemIncompatibleWithCurrentItems(equippedItems, modTpl.Value, modSlotName).Incompatible == true
                )
            )
            {
                continue;
            }

            if (!RaidInformation.NightTime && modTpl is { } selectedTemplate && IsNightVisionDevice(selectedTemplate))
            {
                continue;
            }

            var modTemplate = itemHelper.GetItem(modTpl.Value);
            if (!IsModValidForSlot(modTemplate, itemSlotTemplate, modSlotName, parentTemplate, settings.BotData.Role))
            {
                continue;
            }

            // Generate new id to ensure all items are unique on bot
            var modId = new MongoId();
            equipment.Add(CreateModItem(modId, modTpl.Value, parentId, modSlotName, modTemplate.Value, settings.BotData.Role));

            if (modSlotName.Equals("front_plate", StringComparison.OrdinalIgnoreCase))
            {
                frontPlateSpawned = true;
            }

            // Does item being added exist in mod pool - has its own mod pool
            if (settings.ModPool.ContainsKey(modTpl.Value))
            // Call self again with mod being added as item to add child mods to
            {
                GenerateModsForEquipment(equipment, modId, modTemplate.Value, settings, specificBlacklist, isNightVisionSlot);
            }
        }

        return equipment;
    }

    private bool IsNightVisionDevice(MongoId template)
    {
        return itemHelper.IsOfBaseclass(template, BaseClasses.NIGHT_VISION)
            || itemHelper.IsOfBaseclass(template, BaseClasses.THERMAL_VISION);
    }

    private bool IsMountedHeadset(MongoId template)
    {
        return itemHelper.IsOfBaseclass(template, BaseClasses.HEADPHONES)
            && (itemHelper.GetItem(template).Value?.Properties?.BlocksEarpiece ?? false);
    }

    private bool ShouldSkipBackPlate(string? role)
    {
        if (string.IsNullOrWhiteSpace(role))
        {
            return false;
        }

        var botRole = role.ToLowerInvariant();

        return PmcBots.Roles.Contains(botRole) && ModConfig.Config.PmcBots.SkipBackPlateIfMissingFrontPlate
            || ScavBots.Roles.Contains(botRole) && ModConfig.Config.ScavBots.SkipBackPlateIfMissingFrontPlate
            || BossBots.Roles.Contains(botRole) && ModConfig.Config.BossBots.SkipBackPlateIfMissingFrontPlate
            || FollowerBots.Roles.Contains(botRole) && ModConfig.Config.FollowerBots.SkipBackPlateIfMissingFrontPlate
            || SpecialBots.Roles.Contains(botRole) && ModConfig.Config.SpecialBots.SkipBackPlateIfMissingFrontPlate;
    }

    private bool ShouldCapPlateClass(string? role)
    {
        if (string.IsNullOrWhiteSpace(role))
        {
            return false;
        }

        var botRole = role.ToLowerInvariant();

        return PmcBots.Roles.Contains(botRole) && ModConfig.Config.PmcBots.LimitPlateClassToFrontPlateClass
            || ScavBots.Roles.Contains(botRole) && ModConfig.Config.ScavBots.LimitPlateClassToFrontPlateClass
            || BossBots.Roles.Contains(botRole) && ModConfig.Config.BossBots.LimitPlateClassToFrontPlateClass
            || FollowerBots.Roles.Contains(botRole) && ModConfig.Config.FollowerBots.LimitPlateClassToFrontPlateClass
            || SpecialBots.Roles.Contains(botRole) && ModConfig.Config.SpecialBots.LimitPlateClassToFrontPlateClass;
    }

    /// <summary>
    ///     Filter a bots plate pool based on its current level
    /// </summary>
    /// <param name="settings">Bot equipment generation settings</param>
    /// <param name="modSlot">Armor slot being filtered</param>
    /// <param name="existingPlateTplPool">Plates tpls to choose from</param>
    /// <param name="armorItem">The armor items db template</param>
    /// <param name="maxArmorLevel">The armor's front place level</param>
    /// <returns>Array of plate tpls to choose from</returns>
    public FilterPlateModsForSlotByLevelResult FilterPlateModsForSlotByLevel(
        ApbsGenerateEquipmentProperties settings,
        string modSlot,
        HashSet<MongoId> existingPlateTplPool,
        TemplateItem armorItem,
        int? maxArmorLevel = null
    )
    {
        var result = new FilterPlateModsForSlotByLevelResult { Result = Result.UNKNOWN_FAILURE, PlateModTemplates = null };

        // Not pmc or not a plate slot, return original mod pool array
        if (!itemHelper.IsRemovablePlateSlot(modSlot))
        {
            result.Result = Result.NOT_PLATE_HOLDING_SLOT;
            result.PlateModTemplates = existingPlateTplPool;

            return result;
        }

        // Get the front/back/side weights based on bots level
        var plateSlotWeights = settings.BotEquipmentConfig?.ArmorPlateWeighting.FirstOrDefault(armorWeight =>
            settings.BotData.Level >= armorWeight.LevelRange.Min && settings.BotData.Level <= armorWeight.LevelRange.Max
        );

        // Get the specific plate slot weights (front/back/side)
        if (plateSlotWeights is null || !plateSlotWeights.Values.TryGetValue(modSlot, out var plateWeights))
        {
            // No weights, return original array of plate tpls
            result.Result = Result.LACKS_PLATE_WEIGHTS;
            result.PlateModTemplates = existingPlateTplPool;

            return result;
        }

        // Choose a plate level based on weighting
        var chosenArmorPlateLevel = int.Parse(weightedRandomHelper.GetWeightedValue(plateWeights), CultureInfo.InvariantCulture);
        if (maxArmorLevel.HasValue)
        {
            chosenArmorPlateLevel = Math.Min(chosenArmorPlateLevel, maxArmorLevel.Value);
        }

        var plateSlot = GetModItemSlotFromDbTemplate(modSlot, armorItem);

        var compatiblePlateTpls = (plateSlot?.Properties?.Filters ?? [])
            .SelectMany(filter => filter.Filter ?? [])
            .Where(tpl => !tpl.IsEmpty)
            .ToHashSet();

        var platesFromDb = existingPlateTplPool
            .Where(compatiblePlateTpls.Contains)
            .Select(plateTpl => itemHelper.GetItem(plateTpl).Value)
            .Where(plate => plate?.Properties?.ArmorClass is > 0)
            .ToList();

        // Only expand beyond the tier pool when it has no usable plates for this slot.
        if (platesFromDb.Count == 0)
        {
            platesFromDb = compatiblePlateTpls
                .Select(plateTpl => itemHelper.GetItem(plateTpl).Value)
                .Where(plate => plate?.Properties?.ArmorClass is > 0)
                .ToList();
        }

        if (platesFromDb.Count == 0)
        {
            result.Result = Result.NO_DEFAULT_FILTER;

            return result;
        }

        // Prefer the target or the highest class below it; upgrade only when neither fits.
        var selectedArmorPlateLevel = platesFromDb
            .Where(plate => plate.Properties.ArmorClass <= chosenArmorPlateLevel)
            .Select(plate => plate.Properties.ArmorClass.Value)
            .DefaultIfEmpty(platesFromDb.Min(plate => plate.Properties.ArmorClass.Value))
            .Max();

        result.Result = Result.SUCCESS;
        result.PlateModTemplates = platesFromDb
            .Where(plate => plate.Properties.ArmorClass == selectedArmorPlateLevel)
            .Select(plate => plate.Id)
            .ToHashSet();

        return result;
    }

    /// <summary>
    ///     Gets the minimum and maximum plate class levels from an array of plates
    /// </summary>
    /// <param name="platePool">Pool of plates to sort by armorClass to get min and max</param>
    /// <returns>MinMax of armorClass from plate pool</returns>
    protected static MinMax<int> GetMinMaxArmorPlateClass(List<TemplateItem> platePool)
    {
        platePool.Sort(
            (x, y) =>
            {
                if (x.Properties.ArmorClass < y.Properties.ArmorClass)
                {
                    return -1;
                }

                if (x.Properties.ArmorClass > y.Properties.ArmorClass)
                {
                    return 1;
                }

                return 0;
            }
        );

        return new MinMax<int>
        {
            Min = platePool[0].Properties.ArmorClass.Value,
            Max = platePool[platePool.Count - 1].Properties.ArmorClass.Value,
        };
    }

    /// <summary>
    ///     Get the matching armor slot from the default preset matching passed in armor tpl
    /// </summary>
    /// <param name="armorItemTpl"></param>
    /// <param name="modSlot"></param>
    /// <returns>Armor IItem</returns>
    protected Item? GetDefaultPresetArmorSlot(MongoId armorItemTpl, string modSlot)
    {
        var defaultPreset = presetHelper.GetDefaultPreset(armorItemTpl);

        return defaultPreset?.Items?.FirstOrDefault(item => string.Equals(item.SlotId, modSlot, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Add mods to a weapon using the provided mod pool
    /// </summary>
    /// <param name="sessionId">Session id</param>
    /// <param name="request">Data used to generate the weapon</param>
    /// <returns>Weapon + mods array</returns>
    public List<Item> GenerateModsForWeapon(
        MongoId sessionId,
        GenerateWeaponRequest request,
        QuestData? questData,
        string weaponTpl,
        bool forceMountedOptic = false,
        Func<List<Item>, bool>? validateBuild = null
    )
    {
        var placement = questData is null ? new OpticPlacement() : null;
        GenerateWeaponMods(sessionId, request, questData, weaponTpl, forceMountedOptic, placement);
        RemoveEmptyOpticMounts(request.Weapon);
        if (placement is not null && placement.Slots.Count > 0)
        {
            return TryPlaceRolledOptic(sessionId, request, weaponTpl, placement, validateBuild) ?? request.Weapon;
        }
        return request.Weapon;
    }

    private void GenerateWeaponMods(
        MongoId sessionId,
        GenerateWeaponRequest request,
        QuestData? questData,
        string weaponTpl,
        bool forceMountedOptic,
        OpticPlacement? placement,
        string? rolledSlot = null,
        MongoId? candidate = null
    )
    {
        if (request.ParentTemplate.HasNoSlotsCartridgesOrChambers())
        {
            logger.Error(
                serverLocalisationService.GetText(
                    "bot-unable_to_add_mods_to_weapon_missing_ammo_slot",
                    new
                    {
                        weaponName = request.ParentTemplate.Name,
                        weaponId = request.ParentTemplate.Id,
                        botRole = request.BotData.Role,
                    }
                )
            );

            return;
        }

        // Get pool of mods that fit weapon
        request.ModPool.TryGetValue(request.ParentTemplate.Id, out var compatibleModsPool);

        botConfig.Equipment.TryGetValue(request.BotData.EquipmentRole, out var botEquipConfig);
        var botEquipBlacklist = botEquipmentFilterService.GetBotEquipmentBlacklist(
            request.BotData.EquipmentRole,
            RaidInformation.CurrentRaidLevel
        );
        var botWeaponSightWhitelist = botEquipmentFilterService.GetBotWeaponSightWhitelist(request.BotData.EquipmentRole);
        var randomisationSettings = botHelper.GetBotRandomizationDetails(request.BotData.Level ?? 0, botEquipConfig);

        // Iterate over mod pool and choose mods to attach
        var sortedModKeys = SortModKeys(compatibleModsPool.Keys.ToHashSet(), request.ParentTemplate.Id);
        foreach (var modSlot in sortedModKeys)
        {
            if (rolledSlot is not null && rolledSlot != modSlot)
            {
                continue;
            }

            // Check weapon has slot for mod to fit in
            var modsParentSlot = GetModItemSlotFromDbTemplate(modSlot, request.ParentTemplate);
            if (modsParentSlot is null)
            {
                logger.Error(
                    serverLocalisationService.GetText(
                        "bot-weapon_missing_mod_slot",
                        new
                        {
                            modSlot,
                            weaponId = request.ParentTemplate.Id,
                            weaponName = request.ParentTemplate.Name,
                            botRole = request.BotData.Role,
                        }
                    )
                );

                continue;
            }

            // If the parent is a UBGL, the patron_in_weapon will be generated later - so skip it for now
            if (modSlot == "patron_in_weapon" && itemHelper.IsOfBaseclass(request.ParentTemplate.Id, BaseClasses.LAUNCHER))
            {
                continue;
            }

            // The A-545 uses mod_scope_000 for its primary optic rail.
            var chanceSlot = modSlot == ModScope000Key && request.ParentTemplate.Id == "69555be939fb0a1a6f0ad12e" ? ModScopeKey : modSlot;

            // Check spawn chance of mod
            var ancestors = GetWeaponAttachmentAncestors(request.Weapon, request.WeaponId);
            var primaryScope =
                placement is not null
                && modSlot.StartsWith(ModScopeKey, StringComparison.OrdinalIgnoreCase)
                && OpticHelper.IsPrimaryOpticSlot(modSlot, request.ParentTemplate)
                && ancestors.All(parent => parent.Template != ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP && !IsWeaponOptic(parent.Template));
            ModSpawn modSpawnResult;
            if (primaryScope && !modsParentSlot.Required)
            {
                placement!.ScopeRoll ??= randomUtil.RollChance(request.ModSpawnChances.GetValueOrDefault(ModScopeKey));
                modSpawnResult = placement.ScopeRoll.Value ? ModSpawn.SPAWN : ModSpawn.SKIP;
            }
            else
            {
                modSpawnResult =
                    rolledSlot == modSlot
                    || request.ParentTemplate.Id == ItemTpl.ASSAULTRIFLE_HK_G36_556X45_ASSAULT_RIFLE && modSlot == ModMountKey
                    || forceMountedOptic && modSlot.StartsWith(ModScopeKey, StringComparison.OrdinalIgnoreCase)
                        ? ModSpawn.SPAWN
                        : ShouldModBeSpawned(modsParentSlot, chanceSlot, request.ModSpawnChances, botEquipConfig);
            }

            if (questData is not null && !itemHelper.IsOfBaseclasses(weaponTpl, [BaseClasses.PISTOL, BaseClasses.REVOLVER]))
            {
                if (questData.RequiredWeaponModSlots.Contains(modSlot))
                {
                    if (questData.PrimaryWeapon.Count == 0 || questData.PrimaryWeapon.Contains(weaponTpl))
                    {
                        modSpawnResult = ModSpawn.SPAWN;
                    }
                }

                if (
                    !questData.RequiredWeaponModSlots.Contains(modSlot)
                    && questData.QuestName == "Fishing Gear"
                    && questData.PrimaryWeapon.Contains(weaponTpl)
                )
                {
                    modSpawnResult = ModSpawn.SKIP;
                }
            }
            if (modSpawnResult == ModSpawn.SKIP)
            {
                continue;
            }

            var isRandomisableSlot = randomisationSettings?.RandomisedWeaponModSlots?.Contains(modSlot) ?? false;
            ModToSpawnRequest modToSpawnRequest = new()
            {
                ModSlot = modSlot,
                IsRandomisableSlot = !candidate.HasValue && isRandomisableSlot,
                RandomisationSettings = randomisationSettings,
                BotWeaponSightWhitelist = botWeaponSightWhitelist,
                BotEquipBlacklist = botEquipBlacklist,
                ItemModPool = candidate.HasValue
                    ? new Dictionary<string, HashSet<MongoId>> { [modSlot] = [candidate.Value] }
                    : compatibleModsPool,
                Weapon = request.Weapon,
                AmmoTpl = request.AmmoTpl,
                ParentTemplate = request.ParentTemplate,
                ModSpawnResult = modSpawnResult,
                WeaponStats = request.WeaponStats,
                ConflictingItemTpls = request.ConflictingItemTpls,
                BotData = request.BotData,
            };
            var modToAdd = ChooseModToPutIntoSlot(modToSpawnRequest, questData, weaponTpl, request.ModPool, request.WeaponId);

            if (placement is not null && !modsParentSlot.Required && IsPrimaryOpticPath(modToSpawnRequest, request.WeaponId))
            {
                var selected = modToAdd?.Value;
                if (selected is not null ? IsOpticOrScopeMount(selected.Id) : compatibleModsPool[modSlot].Any(IsOpticOrScopeMount))
                {
                    if (!primaryScope)
                    {
                        placement.ScopeRoll ??= randomUtil.RollChance(request.ModSpawnChances.GetValueOrDefault(ModScopeKey));
                        if (!placement.ScopeRoll.Value)
                        {
                            continue;
                        }
                    }
                    var onHandguard = ancestors.Any(parent => itemHelper.IsOfBaseclass(parent.Template, BaseClasses.HANDGUARD));
                    placement.Slots.Add(new RolledOpticSlot(request, modSlot, onHandguard, selected?.Id));
                    if (onHandguard)
                    {
                        continue;
                    }
                }
            }

            // Compatible mod not found
            if (modToAdd is null)
            {
                continue;
            }

            if (!IsModValidForSlot(modToAdd, modsParentSlot, modSlot, request.ParentTemplate, request.BotData.Role))
            {
                continue;
            }

            var modToAddTemplate = modToAdd.Value.Value;
            if (IsWeaponOptic(modToAddTemplate.Id))
            {
                var parents = GetWeaponAttachmentAncestors(request.Weapon, request.WeaponId).ToList();
                var isInLine = parents.All(parent =>
                    parent.Template != ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP && !IsWeaponOptic(parent.Template)
                );
                if (isInLine && request.Weapon.Any(item => IsInLineOptic(request.Weapon, item)))
                {
                    continue;
                }
            }

            // Skip adding mod to weapon if type limit reached
            if (
                botWeaponModLimitService.WeaponModHasReachedLimit(
                    request.BotData.EquipmentRole,
                    modToAddTemplate,
                    request.ModLimits,
                    request.ParentTemplate,
                    request.Weapon
                )
            )
            {
                continue;
            }

            if (VanillaItemConstants.VanillaButtPads.Contains(modToAddTemplate.Id))
            {
                if (!randomUtil.GetChance100(ModConfig.Config.GeneralConfig.StockButtpadChance))
                {
                    continue;
                }
            }

            var scopeMount =
                itemHelper.IsOfBaseclass(modToAddTemplate.Id, BaseClasses.MOUNT)
                && (
                    modToAddTemplate.Properties?.Slots?.Any(slot => slot.Name.StartsWith(ModScopeKey, StringComparison.OrdinalIgnoreCase))
                    ?? false
                );

            if (scopeMount && isRandomisableSlot && !request.ModPool.ContainsKey(modToAddTemplate.Id))
            {
                foreach (
                    var sightSlot in modToAddTemplate.Properties.Slots.Where(slot =>
                        slot.Name.StartsWith(ModScopeKey, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    AddCompatibleModsForProvidedMod(sightSlot.Name, modToAddTemplate, request.ModPool, botEquipBlacklist);
                }
            }

            // If picked item is muzzle adapter that can hold a child, adjust spawn chance
            if (ModConfig.Config.GeneralConfig.ForceChildrenMuzzle)
            {
                if (ModSlotCanHoldMuzzleDevices(modSlot, modToAddTemplate.Parent))
                {
                    // Make chance of muzzle devices 95%, nearly certain but not guaranteed
                    AdjustSlotSpawnChances(request.ModSpawnChances, _modMuzzleSlots, 100);
                }
            }

            // If front/rear sight are to be added, set opposite to 100% chance
            if (ModIsFrontOrRearSight(modSlot, modToAddTemplate.Id))
            {
                request.ModSpawnChances["mod_sight_front"] = 100;
                request.ModSpawnChances["mod_sight_rear"] = 100;
            }

            // Handguard mod can take a sub handguard mod + weapon has no UBGL (takes same slot)
            // Force spawn chance to be 100% to ensure it gets added
            if (
                modSlot == ModHandguardKey
                && modToAddTemplate.Properties?.Slots is not null
                && modToAddTemplate.Properties.Slots.Any(slot => slot.Name == ModHandguardKey)
                && !request.Weapon.Any(item => item.SlotId == "mod_launcher")
            )
            // Needed for handguards with lower
            {
                request.ModSpawnChances[ModHandguardKey] = 100;
            }

            // If stock mod can take a sub stock mod, force spawn chance to be 100% to ensure sub-stock gets added
            // Or if bot has stock force enabled
            if (ShouldForceSubStockSlots(modSlot, botEquipConfig, modToAddTemplate))
            {
                // Stock mod can take additional stocks, could be a locking device, force 100% chance
                AdjustSlotSpawnChances(request.ModSpawnChances, _stockSlots, 100);
            }

            // Gather stats on mods being added to weapon
            if (itemHelper.IsOfBaseclass(modToAddTemplate.Id, BaseClasses.IRON_SIGHT))
            {
                if (modSlot == "mod_sight_front")
                {
                    request.WeaponStats.HasFrontIronSight = true;
                }
                else if (modSlot == "mod_sight_rear")
                {
                    request.WeaponStats.HasRearIronSight = true;
                }
            }
            else if (!(request.WeaponStats.HasOptic ?? false) && itemHelper.IsOfBaseclass(modToAddTemplate.Id, BaseClasses.SIGHTS))
            {
                request.WeaponStats.HasOptic = true;
            }

            var modId = new MongoId();
            request.Weapon.Add(
                CreateModItem(modId, modToAddTemplate.Id, request.WeaponId, modSlot, modToAddTemplate, request.BotData.Role)
            );

            // Update conflicting item list now item has been chosen
            foreach (var conflictingItem in modToAddTemplate.Properties.ConflictingItems)
            {
                request.ConflictingItemTpls.Add(conflictingItem);
            }

            // I first thought we could use the recursive generateModsForItems as previously for cylinder magazines.
            // However, the recursion doesn't go over the slots of the parent mod but over the modPool which is given by the bot config
            // where we decided to keep cartridges instead of camoras. And since a CylinderMagazine only has one cartridge entry and
            // this entry is not to be filled, we need a special handling for the CylinderMagazine
            var modParentItem = itemHelper.GetItem(modToAddTemplate.Parent).Value;
            if (botWeaponGeneratorHelper.MagazineIsCylinderRelated(modParentItem.Name))
            {
                // We don't have child mods, we need to create the camoras for the magazines instead
                FillCamora(request.Weapon, request.ModPool, modId, modToAddTemplate);
            }
            else
            {
                var containsModInPool = request.ModPool.ContainsKey(modToAddTemplate.Id);

                // Sometimes randomised slots are missing sub-mods, if so, get values from mod pool service
                // Check for a randomisable slot + without data in modPool + item being added as additional slots
                if (
                    isRandomisableSlot
                    && !containsModInPool
                    && modToAddTemplate.Properties?.Slots is not null
                    && modToAddTemplate.Properties.Slots.Any()
                )
                {
                    var modFromService = botEquipmentModPoolService.GetModsForWeaponSlot(modToAddTemplate.Id);
                    if (modFromService?.Count > 0)
                    {
                        request.ModPool[modToAddTemplate.Id] = modFromService.ToDictionary();
                        containsModInPool = true;
                    }
                }

                // Fallback when mods with REQUIRED children are not in the pool, add them and process
                if (!containsModInPool && !isRandomisableSlot)
                {
                    // Check for required mods the item we've added needs to be classified as 'valid'
                    var modFromService = botEquipmentModPoolService.GetRequiredModsForWeaponSlot(modToAddTemplate.Id);
                    if (modFromService?.Count > 0)
                    {
                        request.ModPool[modToAddTemplate.Id] = modFromService;
                        containsModInPool = true;
                    }
                }

                if (containsModInPool)
                {
                    GenerateWeaponRequest recursiveRequestData = new()
                    {
                        Weapon = request.Weapon,
                        ModPool = request.ModPool,
                        WeaponId = modId,
                        ParentTemplate = modToAddTemplate,
                        ModSpawnChances = request.ModSpawnChances,
                        AmmoTpl = request.AmmoTpl,
                        BotData = new BotData
                        {
                            Role = request.BotData.Role,
                            Level = request.BotData.Level,
                            EquipmentRole = request.BotData.EquipmentRole,
                        },
                        ModLimits = request.ModLimits,
                        WeaponStats = request.WeaponStats,
                        ConflictingItemTpls = request.ConflictingItemTpls,
                    };
                    // Call self recursively to add mods to this mod
                    GenerateWeaponMods(sessionId, recursiveRequestData, questData, weaponTpl, scopeMount, placement);
                }
            }
        }
    }

    private bool IsOpticOrScopeMount(MongoId id)
    {
        if (IsWeaponOptic(id))
        {
            return true;
        }
        if (id == ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP || !itemHelper.IsOfBaseclass(id, BaseClasses.MOUNT))
        {
            return false;
        }
        var slots = itemHelper.GetItem(id).Value?.Properties?.Slots;
        return slots?.Any() == true && slots.All(slot => slot.Name.StartsWith(ModScopeKey, StringComparison.OrdinalIgnoreCase));
    }

    private List<Item>? TryPlaceRolledOptic(
        MongoId sessionId,
        GenerateWeaponRequest request,
        string weaponTpl,
        OpticPlacement placement,
        Func<List<Item>, bool>? validateBuild
    )
    {
        var weapon = request.Weapon;
        var primary = weapon.FirstOrDefault(item => IsInLineOptic(weapon, item));
        var preferForward =
            placement.Slots.Any(slot => slot.OnHandguard)
            && randomUtil.GetChance100(Math.Clamp(ModConfig.Config.GeneralConfig.HandguardOpticChance, 0, 100));
        var removed = new HashSet<MongoId>();
        if (primary is not null)
        {
            if (!preferForward || !CanRemoveWeaponAttachment(weapon, primary))
            {
                return null;
            }
            foreach (var item in GetWeaponBranch(primary, weapon.ToLookup(item => item.ParentId)))
            {
                removed.Add(item.Id);
            }
        }

        var baseWeapon = weapon.Where(item => !removed.Contains(item.Id)).ToList();
        RemoveEmptyOpticMounts(baseWeapon);
        foreach (var site in placement.Slots.OrderByDescending(slot => slot.OnHandguard == preferForward))
        {
            if (
                primary is not null && !site.OnHandguard
                || !baseWeapon.Any(item => item.Id == site.Parent.WeaponId)
                || baseWeapon.Any(item => item.ParentId == site.Parent.WeaponId && item.SlotId == site.Slot)
            )
            {
                continue;
            }
            var candidates = request.ModPool[site.Parent.ParentTemplate.Id][site.Slot].Where(IsOpticOrScopeMount);
            foreach (var id in candidates.OrderByDescending(id => id == site.FirstChoice))
            {
                var attempt = site.Parent with
                {
                    Weapon = [.. baseWeapon],
                    WeaponStats = request.WeaponStats with { HasOptic = false },
                    ModLimits = cloner.Clone(request.ModLimits),
                    ModSpawnChances = new Dictionary<string, double>(request.ModSpawnChances),
                    ConflictingItemTpls = baseWeapon
                        .SelectMany(item => itemHelper.GetItem(item.Template).Value?.Properties?.ConflictingItems ?? [])
                        .ToHashSet(),
                };
                if (primary is not null && attempt.ModLimits.Scope?.Count > 0)
                {
                    attempt.ModLimits.Scope.Count--;
                }
                GenerateWeaponMods(sessionId, attempt, null, weaponTpl, false, null, site.Slot, id);
                RemoveEmptyOpticMounts(attempt.Weapon);
                if (attempt.Weapon.Any(item => IsInLineOptic(attempt.Weapon, item)) && (validateBuild?.Invoke(attempt.Weapon) ?? true))
                {
                    return attempt.Weapon;
                }
            }
        }
        return null;
    }

    internal void RemoveEmptyOpticMounts(List<Item> weapon)
    {
        var attachments = weapon.ToLookup(item => item.ParentId);
        var toRemove = new HashSet<MongoId>();
        foreach (var mount in weapon)
        {
            if (toRemove.Contains(mount.Id) || !itemHelper.IsOfBaseclass(mount.Template, BaseClasses.MOUNT))
            {
                continue;
            }

            var slots = itemHelper.GetItem(mount.Template).Value?.Properties?.Slots;
            if (
                slots is null
                || !slots.Any()
                || slots.Any(slot => !slot.Name.StartsWith(ModScopeKey, StringComparison.OrdinalIgnoreCase))
                || !CanRemoveWeaponAttachment(weapon, mount)
            )
            {
                continue;
            }

            var branch = GetWeaponBranch(mount, attachments).ToList();
            // Mixed-use rails can hold tactical devices in slots named mod_scope.
            if (
                !branch.Any(item =>
                    IsWeaponOptic(item.Template)
                    || itemHelper.IsOfBaseclasses(item.Template, [BaseClasses.TACTICAL_COMBO, BaseClasses.FLASHLIGHT])
                )
            )
            {
                toRemove.UnionWith(branch.Select(item => item.Id));
            }
        }

        weapon.RemoveAll(item => toRemove.Contains(item.Id));
    }

    private static IEnumerable<Item> GetWeaponBranch(Item root, ILookup<string?, Item> attachments)
    {
        var pending = new Queue<Item>();
        pending.Enqueue(root);
        while (pending.TryDequeue(out var item))
        {
            yield return item;
            foreach (var child in attachments[item.Id])
            {
                pending.Enqueue(child);
            }
        }
    }

    private bool CanRemoveWeaponAttachment(List<Item> weapon, Item attachment)
    {
        var parent = weapon.FirstOrDefault(item => item.Id == attachment.ParentId);
        var parentTemplate = parent is null ? null : itemHelper.GetItem(parent.Template).Value;
        return parentTemplate is not null
            && attachment.SlotId is not null
            && GetModItemSlotFromDbTemplate(attachment.SlotId, parentTemplate) is { Required: not true };
    }

    private bool IsWeaponOptic(MongoId template)
    {
        return itemHelper.IsOfBaseclasses(
            template,
            [
                BaseClasses.OPTIC_SCOPE,
                BaseClasses.ASSAULT_SCOPE,
                BaseClasses.COLLIMATOR,
                BaseClasses.COMPACT_COLLIMATOR,
                BaseClasses.SPECIAL_SCOPE,
            ]
        );
    }

    private bool IsInLineOptic(List<Item> weapon, Item item)
    {
        return IsWeaponOptic(item.Template)
            && GetWeaponAttachmentAncestors(weapon, item.ParentId)
                .All(parent => parent.Template != ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP && !IsWeaponOptic(parent.Template));
    }

    private static IEnumerable<Item> GetWeaponAttachmentAncestors(IEnumerable<Item> weapon, string? parentId)
    {
        while (parentId is not null && weapon.FirstOrDefault(item => item.Id == parentId) is { } parent)
        {
            yield return parent;
            parentId = parent.ParentId;
        }
    }

    /// <summary>
    ///     Should the provided bot have its stock chance values altered to 100%
    /// </summary>
    /// <param name="modSlot">Slot to check</param>
    /// <param name="botEquipConfig">Bots equipment config/chance values</param>
    /// <param name="modToAddTemplate">Mod being added to bots weapon</param>
    /// <returns>True if it should</returns>
    public bool ShouldForceSubStockSlots(string modSlot, EquipmentFilters botEquipConfig, TemplateItem modToAddTemplate)
    {
        // Can the stock hold child items
        var hasSubSlots = modToAddTemplate.Properties?.Slots is not null && modToAddTemplate.Properties.Slots.Any();

        return _stockSlots.Contains(modSlot) && hasSubSlots || botEquipConfig.ForceStock.GetValueOrDefault(false);
    }

    /// <summary>
    ///     Is passed in modslot a front or rear sight
    /// </summary>
    /// <param name="modSlot">Slot to check</param>
    /// <param name="tpl"></param>
    /// <returns>true if it's a front/rear sight</returns>
    public bool ModIsFrontOrRearSight(string modSlot, MongoId tpl)
    {
        // Gas block /w front sight is special case, deem it a 'front sight' too
        if (modSlot == "mod_gas_block" && tpl == "5ae30e795acfc408fb139a0b")
        // M4A1 front sight with gas block
        {
            return true;
        }

        return _modSightIds.Contains(modSlot);
    }

    /// <summary>
    ///     Set mod spawn chances to defined amount
    /// </summary>
    /// <param name="modSpawnChances">Chance dictionary to update</param>
    /// <param name="modSlotsToAdjust"></param>
    /// <param name="newChancePercent"></param>
    public void AdjustSlotSpawnChances(
        Dictionary<string, double>? modSpawnChances,
        HashSet<string>? modSlotsToAdjust,
        double newChancePercent
    )
    {
        if (modSpawnChances is null)
        {
            logger.Warning("AdjustSlotSpawnChances() modSpawnChances missing");

            return;
        }

        if (modSlotsToAdjust is null)
        {
            logger.Warning("AdjustSlotSpawnChances() modSlotsToAdjust missing");

            return;
        }

        foreach (var modName in modSlotsToAdjust)
        {
            modSpawnChances[modName] = newChancePercent;
        }
    }

    /// <summary>
    ///     Does the provided modSlot allow muzzle-related items
    /// </summary>
    /// <param name="modSlot">Slot id to check</param>
    /// <param name="modsParentId">OPTIONAL: parent id of modslot being checked</param>
    /// <returns>True if modSlot can have muzzle-related items</returns>
    public bool ModSlotCanHoldMuzzleDevices(string modSlot, string? modsParentId)
    {
        return _modMuzzleSlots.Contains(modSlot.ToLowerInvariant());
    }

    /// <summary>
    ///     Sort mod slots into an ordering that maximises chance of a successful weapon generation
    /// </summary>
    /// <param name="unsortedSlotKeys">Array of mod slot strings to sort</param>
    /// <param name="itemTplWithKeysToSort">The Tpl of the item with mod keys being sorted</param>
    /// <returns>Sorted array</returns>
    public HashSet<string> SortModKeys(HashSet<string> unsortedSlotKeys, MongoId itemTplWithKeysToSort)
    {
        // No need to sort with only 1 item in array
        if (unsortedSlotKeys.Count <= 1)
        {
            return unsortedSlotKeys;
        }

        var isMount = itemHelper.IsOfBaseclass(itemTplWithKeysToSort, BaseClasses.MOUNT);

        HashSet<string> sortedKeys = [];

        // Mounts are a special case, they need scopes first before more mounts
        if (isMount)
        {
            if (unsortedSlotKeys.Contains(ModScope000Key))
            {
                sortedKeys.Add(ModScope000Key);
                unsortedSlotKeys.Remove(ModScope000Key);
            }

            if (unsortedSlotKeys.Contains(ModScopeKey))
            {
                sortedKeys.Add(ModScopeKey);
                unsortedSlotKeys.Remove(ModScopeKey);
            }

            if (unsortedSlotKeys.Contains(ModMountKey))
            {
                sortedKeys.Add(ModMountKey);
                unsortedSlotKeys.Remove(ModMountKey);
            }
        }
        else
        {
            if (unsortedSlotKeys.Contains(ModHandguardKey))
            {
                sortedKeys.Add(ModHandguardKey);
                unsortedSlotKeys.Remove(ModHandguardKey);
            }

            if (unsortedSlotKeys.Contains(ModBarrelKey))
            {
                sortedKeys.Add(ModBarrelKey);
                unsortedSlotKeys.Remove(ModBarrelKey);
            }

            if (unsortedSlotKeys.Contains(ModMount001Key))
            {
                sortedKeys.Add(ModMount001Key);
                unsortedSlotKeys.Remove(ModMount001Key);
            }

            if (unsortedSlotKeys.Contains(ModRecieverKey))
            {
                sortedKeys.Add(ModRecieverKey);
                unsortedSlotKeys.Remove(ModRecieverKey);
            }

            if (unsortedSlotKeys.Contains(ModPistolGrip))
            {
                sortedKeys.Add(ModPistolGrip);
                unsortedSlotKeys.Remove(ModPistolGrip);
            }

            if (unsortedSlotKeys.Contains(ModGasBlockKey))
            {
                sortedKeys.Add(ModGasBlockKey);
                unsortedSlotKeys.Remove(ModGasBlockKey);
            }

            if (unsortedSlotKeys.Contains(ModStockKey))
            {
                sortedKeys.Add(ModStockKey);
                unsortedSlotKeys.Remove(ModStockKey);
            }

            if (unsortedSlotKeys.Contains(ModMountKey))
            {
                sortedKeys.Add(ModMountKey);
                unsortedSlotKeys.Remove(ModMountKey);
            }

            if (unsortedSlotKeys.Contains(ModScopeKey))
            {
                sortedKeys.Add(ModScopeKey);
                unsortedSlotKeys.Remove(ModScopeKey);
            }
        }

        sortedKeys.UnionWith(unsortedSlotKeys);

        return sortedKeys;
    }

    /// <summary>
    ///     Get a Slot property for an item (chamber/cartridge/slot)
    /// </summary>
    /// <param name="modSlot">e.g patron_in_weapon</param>
    /// <param name="parentTemplate">item template</param>
    /// <returns>Slot item</returns>
    public Slot? GetModItemSlotFromDbTemplate(string modSlot, TemplateItem parentTemplate)
    {
        var modSlotLower = modSlot.ToLowerInvariant();
        switch (modSlotLower)
        {
            case "patron_in_weapon":
            case "patron_in_weapon_000":
            case "patron_in_weapon_001":
                return parentTemplate?.Properties?.Chambers?.FirstOrDefault(chamber =>
                    chamber.Name.Contains(modSlotLower, StringComparison.OrdinalIgnoreCase)
                );
            case "cartridges":
                return parentTemplate?.Properties?.Cartridges?.FirstOrDefault(c =>
                    string.Equals(c.Name, modSlotLower, StringComparison.OrdinalIgnoreCase)
                );
            default:
                return parentTemplate?.Properties?.Slots?.FirstOrDefault(s =>
                    string.Equals(s.Name, modSlotLower, StringComparison.OrdinalIgnoreCase)
                );
        }
    }

    /// <summary>
    ///     Randomly choose if a mod should be spawned, 100% for required mods OR mod is ammo slot
    /// </summary>
    /// <param name="itemSlot">slot the item sits in from db</param>
    /// <param name="modSlotName">Name of slot the mod sits in</param>
    /// <param name="modSpawnChances">Chances for various mod spawns</param>
    /// <param name="botEquipConfig">Various config settings for generating this type of bot</param>
    /// <returns>
    ///     ModSpawn.SPAWN when mod should be spawned, ModSpawn.DEFAULT_MOD when default mod should spawn, ModSpawn.SKIP
    ///     when mod is skipped
    /// </returns>
    public ModSpawn ShouldModBeSpawned(
        Slot itemSlot,
        string modSlotName,
        Dictionary<string, double> modSpawnChances,
        EquipmentFilters botEquipConfig
    )
    {
        var slotRequired = itemSlot.Required;
        if (GetAmmoContainers().Contains(modSlotName))
        // Always force mags/cartridges in weapon to spawn
        {
            return ModSpawn.SPAWN;
        }

        var spawnMod = randomUtil.RollChance(modSpawnChances.GetValueOrDefault(modSlotName.ToLowerInvariant()));
        if (!spawnMod && (slotRequired || (botEquipConfig.WeaponSlotIdsToMakeRequired?.Contains(modSlotName) ?? false)))
        // Edge case: Mod is required but spawn chance roll failed, choose default mod spawn for slot
        {
            return ModSpawn.DEFAULT_MOD;
        }

        return spawnMod ? ModSpawn.SPAWN : ModSpawn.SKIP;
    }

    private bool IsModBanned(MongoId itemId, string? botRole = null, QuestData? questData = null)
    {
        if (!_globallyBlacklistedMods.Contains(itemId))
        {
            return false;
        }

        if (
            !_questRestrictedOptics.Contains(itemId)
            || botRole is null
            || !PmcBots.Roles.Contains(botRole)
            || questData is null
            || !questData.RequiredWeaponMods.Any(id => _thermalQuestOptics.Contains(id))
        )
        {
            return true;
        }

        var template = itemHelper.GetItem(itemId).Value;
        return template is null || !ContainsRequiredMod(template, questData);
    }

    private HashSet<MongoId> ApplyGlobalModBlacklist(HashSet<MongoId> pool, string? botRole = null, QuestData? questData = null)
    {
        return pool.Where(id => !IsModBanned(id, botRole, questData)).ToHashSet();
    }

    /// <summary>
    ///     Choose a mod to fit into the desired slot
    /// </summary>
    /// <param name="request">Data used to choose an appropriate mod with</param>
    /// <returns>itemHelper.getItem() result</returns>
    private bool IsPrimaryOpticPath(ModToSpawnRequest request, string? attachmentParentId)
    {
        var supportsPrimaryOptic =
            OpticHelper.IsPrimaryOpticSlot(request.ModSlot, request.ParentTemplate)
            || request.ModSlot.StartsWith("mod_tactical", StringComparison.OrdinalIgnoreCase)
                && request.ItemModPool.TryGetValue(request.ModSlot, out var options)
                && options.Any(IsOpticOrScopeMount);
        return supportsPrimaryOptic
            && request.ParentTemplate.Id != ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP
            && !IsWeaponOptic(request.ParentTemplate.Id)
            && GetWeaponAttachmentAncestors(request.Weapon, attachmentParentId)
                .All(parent => parent.Template != ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP && !IsWeaponOptic(parent.Template));
    }

    private KeyValuePair<bool, TemplateItem>? ChooseModToPutIntoSlot(
        ModToSpawnRequest request,
        QuestData? questData,
        string weaponTpl,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>? weaponMods = null,
        string? attachmentParentId = null
    )
    {
        // Slot mod will fill
        var parentSlot = request.ParentTemplate.Properties.Slots?.FirstOrDefault(i => i.Name == request.ModSlot);
        var weaponTemplate = itemHelper.GetItem(request.Weapon.First().Template).Value;

        // It's ammo, use predefined ammo parameter
        if (GetAmmoContainers().Contains(request.ModSlot) && request.ModSlot != "mod_magazine")
        {
            return itemHelper.GetItem(request.AmmoTpl.Value);
        }

        // Ensure there's a pool of mods to pick from
        var modPool = GetModPoolForSlot(request, weaponTemplate);
        if ((modPool is null || !modPool.Any()) && !(parentSlot?.Required ?? false))
        {
            // Nothing in mod pool + item not required
            if (logger.IsLogEnabled(LogLevel.Debug))
            {
                logger.Debug(
                    $"Mod pool for optional slot: {request.ModSlot} on item: {request.ParentTemplate.Name} was empty, skipping mod"
                );
            }

            return null;
        }

        var primaryOpticPath = IsPrimaryOpticPath(request, attachmentParentId);
        var preferMagnified =
            weaponMods is not null
            && OpticHelper.IsLongRangeWeapon(itemHelper, weaponTemplate.Id)
            && primaryOpticPath
            && !(questData?.RequiredWeaponMods.Count > 0);
        HashSet<MongoId> PreferMagnified(HashSet<MongoId> pool)
        {
            if (!preferMagnified)
            {
                return pool;
            }

            var preferred = pool.Where(id =>
                    OpticHelper.HasMagnifiedOpticPath(
                        itemHelper,
                        id,
                        weaponMods!,
                        candidate => !IsModBanned(candidate, request.BotData.Role, questData)
                    )
                )
                .ToHashSet();
            return preferred.Count > 0 ? preferred : pool;
        }

        if (primaryOpticPath && request.BotWeaponSightWhitelist is not null && weaponMods is not null && modPool is { Count: > 0 })
        {
            modPool = FilterSightsByWeaponType(
                request.Weapon.First(),
                modPool,
                request.BotWeaponSightWhitelist,
                weaponMods,
                candidate => !IsModBanned(candidate, request.BotData.Role, questData),
                !request.ModSlot.StartsWith(ModScopeKey, StringComparison.OrdinalIgnoreCase)
            );

            if (modPool.Count == 0 && parentSlot?.Required != true)
            {
                return null;
            }
        }

        modPool = PreferMagnified(modPool ?? []);

        if (request.ModSlot == ModGasBlockKey)
        {
            if ((request.WeaponStats?.HasOptic ?? false) && modPool.Count > 1)
            {
                // Attempt to limit modpool to low profile gas blocks when weapon has an optic
                var onlyLowProfileGasBlocks = modPool.Where(tpl => botConfig.LowProfileGasBlockTpls.Contains(tpl));
                if (onlyLowProfileGasBlocks.Any())
                {
                    modPool = onlyLowProfileGasBlocks.ToHashSet();
                }
            }
            else if ((request.WeaponStats?.HasRearIronSight ?? false) && modPool.Count > 1)
            {
                // Attempt to limit modpool to high profile gas blocks when weapon has rear iron sight + no front iron sight
                var onlyHighProfileGasBlocks = modPool.Where(tpl => !botConfig.LowProfileGasBlockTpls.Contains(tpl));
                if (onlyHighProfileGasBlocks.Any())
                {
                    modPool = onlyHighProfileGasBlocks.ToHashSet();
                }
            }
        }

        // Check if weapon has min magazine size limit
        if (
            request?.ModSlot == "mod_magazine"
            && (request?.IsRandomisableSlot ?? false)
            && request.RandomisationSettings.MinimumMagazineSize is not null
        )
        {
            modPool = GetFilteredMagazinePoolByCapacity(request, modPool).ToHashSet();
        }

        if (questData is not null)
        {
            if (questData.QuestName != "Fishing Gear")
            {
                if (
                    questData.PrimaryWeapon.Contains(weaponTpl)
                    && questData.RequiredWeaponMods.Count != 0
                    && (questData.RequiredWeaponModSlots.Contains(request.ModSlot) || request.ModSlot.Contains("mod_scope_"))
                )
                {
                    var newModPool = GetModPoolForSpecificSlots(request.ParentTemplate, questData, request.ModSlot, request.BotData.Role);
                    if (newModPool.Count != 0)
                    {
                        modPool = newModPool;
                    }
                }

                if (
                    !itemHelper.IsOfBaseclasses(weaponTpl, [BaseClasses.PISTOL, BaseClasses.REVOLVER])
                    && questData.RequiredWeaponModBaseClasses.Contains(BaseClasses.SILENCER)
                )
                {
                    if (request.ModSlot == ModBarrelKey && questData.RequiredWeaponModSlots.Contains("mod_muzzle"))
                    {
                        var barrelModPool = GetBarrelModsForSilencer(request.ParentTemplate);
                        if (barrelModPool.Count != 0)
                        {
                            modPool = barrelModPool;
                        }
                    }

                    if (request.ModSlot == "mod_muzzle" && questData.RequiredWeaponModSlots.Contains("mod_muzzle"))
                    {
                        var muzzleModPool = GetMuzzleModsForSilencer(request.ParentTemplate);
                        if (muzzleModPool.Count != 0)
                        {
                            modPool = muzzleModPool;
                        }
                    }
                }
            }
            else if (questData.QuestName == "Fishing Gear" && questData.PrimaryWeapon.Contains(weaponTpl))
            {
                modPool = request.ModSlot switch
                {
                    "mod_stock" => [ItemTpl.STOCK_SV98_WOODEN],
                    "mod_bipod" => [ItemTpl.BIPOD_SV98],
                    "mod_muzzle" => [ItemTpl.FLASHHIDER_SV98_762X54R_MUZZLE_DEVICE],
                    "mod_tactical" => [ItemTpl.AUXILIARYMOD_SV98_ANTIHEAT_RIBBON],
                    "mod_sight_rear" => [ItemTpl.IRONSIGHT_SV98_REAR_SIGHT],
                    "mod_magazine" => [ItemTpl.MAGAZINE_762X54R_SV98_10RND],
                    _ => modPool,
                };
            }
        }

        modPool = ApplyGlobalModBlacklist(modPool ?? [], request.BotData.Role, questData);
        if (!OpticHelper.IsLongRangeWeapon(itemHelper, weaponTemplate.Id))
        {
            modPool.Remove(ItemTpl.TACTICALCOMBO_WILCOX_RAPTAR_ES_TACTICAL_RANGEFINDER);
        }

        modPool = PreferMagnified(modPool);
        var magnifiedOnly =
            preferMagnified
            && modPool.Any(id =>
                OpticHelper.HasMagnifiedOpticPath(
                    itemHelper,
                    id,
                    weaponMods!,
                    candidate => !IsModBanned(candidate, request.BotData.Role, questData)
                )
            );

        // Pick random mod that's compatible
        var chosenModResult = GetCompatibleWeaponModTplForSlotFromPool(
            request,
            modPool,
            parentSlot,
            request.ModSpawnResult,
            request.Weapon,
            request.ModSlot
        );
        if (chosenModResult.SlotBlocked.GetValueOrDefault(false) && !parentSlot.Required)
        // Don't bother trying to fit mod, slot is completely blocked
        {
            return null;
        }

        // Log if mod chosen was incompatible
        if (chosenModResult.Incompatible.GetValueOrDefault(false) && !parentSlot.Required)
        {
            if (logger.IsLogEnabled(LogLevel.Debug))
            {
                logger.Debug(
                    $"[APBS] Unable to find compatible mod of type: {parentSlot.Name}, in slot: {request.ModSlot} reason: {chosenModResult.Reason}"
                );
            }
        }

        // Get random mod to attach from items db for required slots if none found above
        if (!(chosenModResult.Found ?? false) && parentSlot != null && parentSlot.Required)
        {
            chosenModResult.ChosenTemplate = GetRandomModTplFromItemDb(
                MongoId.Empty(),
                parentSlot,
                request.ModSlot,
                request.Weapon,
                request.BotData.Role,
                questData
            );
            chosenModResult.Found = chosenModResult.ChosenTemplate.HasValue && !chosenModResult.ChosenTemplate.Value.IsEmpty;
        }

        // Compatible item not found + not required
        if (!chosenModResult.Found.GetValueOrDefault(false) && parentSlot is not null && !parentSlot.Required)
        {
            return null;
        }

        if (!(chosenModResult.Found ?? false) && parentSlot is not null)
        {
            if (parentSlot.Required)
            {
                logger.Warning(
                    $"[APBS] Required slot unable to be filled, {request.ModSlot} on {request.ParentTemplate.Name} {request.ParentTemplate.Id} for weapon: {request.Weapon.First().Template}"
                );
            }

            return null;
        }

        return itemHelper.GetItem(chosenModResult.ChosenTemplate.Value);
    }

    private HashSet<MongoId> GetBarrelModsForSilencer(TemplateItem requestParentTemplate)
    {
        return _barrelModsCache.GetOrAdd(
            requestParentTemplate.Id,
            _ =>
            {
                var modSlot = (requestParentTemplate.Properties?.Slots ?? []).FirstOrDefault(slot => slot.Name == ModBarrelKey);

                var result = new HashSet<MongoId>();

                if (modSlot == null)
                {
                    return result;
                }

                foreach (var slotFilter in modSlot.Properties?.Filters ?? [])
                {
                    var filter = slotFilter.Filter;
                    if (filter == null)
                    {
                        continue;
                    }

                    foreach (var templateId in filter)
                    {
                        var itemResult = itemHelper.GetItem(templateId);
                        if (!itemResult.Key || itemResult.Value == null)
                        {
                            continue;
                        }

                        var item = itemResult.Value;

                        var slots = item.Properties?.Slots;
                        if (slots == null)
                        {
                            continue;
                        }

                        foreach (var slot in slots)
                        {
                            if (slot.Name == "mod_muzzle")
                            {
                                result.Add(templateId);
                                break;
                            }
                        }
                    }
                }

                return ApplyGlobalModBlacklist(result);
            }
        );
    }

    private HashSet<MongoId> GetMuzzleModsForSilencer(TemplateItem parentTemplate)
    {
        return _muzzleModsCache.GetOrAdd(
            parentTemplate.Id,
            _ =>
            {
                var result = new HashSet<MongoId>();

                var modSlot = (parentTemplate.Properties?.Slots ?? []).FirstOrDefault(slot => slot.Name == "mod_muzzle");

                if (modSlot == null)
                {
                    return ApplyGlobalModBlacklist(result);
                }

                foreach (var slotFilter in modSlot.Properties?.Filters ?? [])
                {
                    var filter = slotFilter.Filter;
                    if (filter == null)
                    {
                        continue;
                    }

                    foreach (var tpl in filter)
                    {
                        var itemResult = itemHelper.GetItem(tpl);
                        if (!itemResult.Key || itemResult.Value == null)
                        {
                            continue;
                        }

                        var itemData = itemResult.Value;

                        if (!itemHelper.IsOfBaseclass(tpl, BaseClasses.MUZZLE))
                        {
                            continue;
                        }

                        var id = itemData.Id;

                        if (itemHelper.IsOfBaseclass(id, BaseClasses.SILENCER))
                        {
                            result.Add(id);
                            continue;
                        }

                        if (CanHoldSilencer(itemData))
                        {
                            result.Add(id);
                        }
                    }
                }

                return ApplyGlobalModBlacklist(result);
            }
        );
    }

    private bool CanHoldSilencer(TemplateItem parentTemplate)
    {
        return _canHoldSilencerCache.GetOrAdd(
            parentTemplate.Id,
            _ =>
            {
                var muzzleSlot = parentTemplate.Properties?.Slots?.FirstOrDefault(slot => slot?.Name == "mod_muzzle");

                if (muzzleSlot == null)
                {
                    return false;
                }

                foreach (var slotFilter in muzzleSlot.Properties?.Filters ?? [])
                {
                    var filter = slotFilter.Filter;
                    if (filter == null)
                    {
                        continue;
                    }

                    foreach (var tpl in filter)
                    {
                        if (itemHelper.IsOfBaseclasses(tpl, [BaseClasses.SILENCER, BaseClasses.MUZZLE_COMBO]))
                        {
                            return true;
                        }

                        var itemResult = itemHelper.GetItem(tpl);
                        if (!itemResult.Key || itemResult.Value == null)
                        {
                            continue;
                        }

                        var childItem = itemResult.Value;
                        if (CanHoldSilencer(childItem))
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
        );
    }

    private HashSet<MongoId> GetModPoolForSpecificSlots(
        TemplateItem requestParentTemplate,
        QuestData questData,
        string requestModSlot,
        string? botRole = null
    )
    {
        // Determine banned slots
        var bannedSlots = new List<string>();
        if (requestModSlot.Contains("mod_scope"))
        {
            bannedSlots.Add("mod_mount");
            bannedSlots.Add("mod_scope_001");
        }

        var modPoolToReturn = new List<MongoId>();

        Slot? targetSlot = null;
        var slots = requestParentTemplate.Properties?.Slots;
        if (slots != null)
        {
            foreach (var slot in slots)
            {
                if (slot.Name == requestModSlot)
                {
                    targetSlot = slot;
                    break;
                }
            }
        }

        if (targetSlot == null)
        {
            return modPoolToReturn.ToHashSet();
        }

        var parentModPool = new List<MongoId>();

        var filters = targetSlot.Properties?.Filters;
        if (filters != null)
        {
            foreach (var slotFilter in filters)
            {
                if (slotFilter.Filter == null)
                {
                    continue;
                }

                foreach (var tpl in slotFilter.Filter)
                {
                    var itemResult = itemHelper.GetItem(tpl);
                    if (!itemResult.Key || itemResult.Value == null)
                    {
                        continue;
                    }

                    parentModPool.Add(tpl);
                }
            }
        }

        foreach (var tpl in parentModPool)
        {
            var itemResult = itemHelper.GetItem(tpl);
            var item = itemResult.Value;
            if (item == null)
            {
                continue;
            }

            var hasBannedSlot = false;
            var itemSlots = item.Properties?.Slots;
            if (itemSlots != null)
            {
                foreach (var slot in itemSlots)
                {
                    if (slot.Name != null && bannedSlots.Contains(slot.Name))
                    {
                        hasBannedSlot = true;
                        break;
                    }
                }
            }
            if (hasBannedSlot)
            {
                continue;
            }

            // Check if this item or its children contain a required mod
            if (!ContainsRequiredMod(item, questData))
            {
                continue;
            }

            if (!modPoolToReturn.Contains(item.Id))
            {
                modPoolToReturn.Add(item.Id);
            }
        }

        return ApplyGlobalModBlacklist(modPoolToReturn.ToHashSet(), botRole, questData);
    }

    private bool ContainsRequiredMod(TemplateItem item, QuestData questData, int callCount = 0)
    {
        var maxCallCount = 3;

        if (callCount >= maxCallCount)
        {
            return false;
        }

        if (questData.RequiredWeaponMods.Contains(item.Id))
        {
            return true;
        }

        var slots = item.Properties?.Slots ?? new List<Slot>();
        foreach (var slot in slots)
        {
            var filters = slot.Properties?.Filters?.FirstOrDefault()?.Filter;
            if (filters is null)
            {
                continue;
            }

            foreach (var tpl in filters)
            {
                var child = itemHelper.GetItem(tpl).Value;
                if (child == null)
                {
                    continue;
                }

                // If a required mod is found directly or within its children
                if (questData.RequiredWeaponMods.Contains(tpl) || ContainsRequiredMod(child, questData, callCount + 1))
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    ///     Given the passed in array of magazine tpls, look up the min size set in config and return only those that have that
    ///     size or larger
    /// </summary>
    /// <param name="modSpawnRequest">Request data</param>
    /// <param name="modPool">Pool of magazine tpls to filter</param>
    /// <returns>Filtered pool of magazine tpls</returns>
    public IEnumerable<MongoId> GetFilteredMagazinePoolByCapacity(ModToSpawnRequest modSpawnRequest, HashSet<MongoId> modPool)
    {
        var weaponTpl = modSpawnRequest.Weapon.FirstOrDefault().Template;
        modSpawnRequest.RandomisationSettings.MinimumMagazineSize.TryGetValue(weaponTpl, out var minMagSizeFromSettings);
        var desiredMagazineTpls = modPool.Where(magTpl =>
        {
            var magazineDb = itemHelper.GetItem(magTpl).Value;
            return magazineDb.Properties?.Cartridges is not null
                && magazineDb.Properties.Cartridges.FirstOrDefault()?.MaxCount >= minMagSizeFromSettings;
        });

        if (!desiredMagazineTpls.Any())
        {
            logger.Warning($"Magazine size filter for: {weaponTpl} was too strict, ignoring filter");

            return modPool;
        }

        return desiredMagazineTpls;
    }

    /// <summary>
    ///     Choose a weapon mod tpl for a given slot from a pool of choices
    ///     Checks chosen tpl is compatible with all existing weapon items
    /// </summary>
    /// <param name="request"></param>
    /// <param name="modPool">Pool of mods that can be picked from</param>
    /// <param name="parentSlot">Slot the picked mod will have as a parent</param>
    /// <param name="choiceTypeEnum">How should the chosen tpl be handled: DEFAULT_MOD/SPAWN/SKIP</param>
    /// <param name="weapon">Array of weapon items chosen item will be added to</param>
    /// <param name="modSlotName">Name of slot picked mod will be placed into</param>
    /// <returns>Chosen weapon details</returns>
    public ChooseRandomCompatibleModResult GetCompatibleWeaponModTplForSlotFromPool(
        ModToSpawnRequest request,
        HashSet<MongoId> modPool,
        Slot parentSlot,
        ModSpawn? choiceTypeEnum,
        IEnumerable<Item> weapon,
        string modSlotName
    )
    {
        // Filter out incompatible mods from pool
        var preFilteredModPool = GetFilteredModPool(modPool, request.ConflictingItemTpls);
        if (preFilteredModPool.Count == 0)
        {
            return new ChooseRandomCompatibleModResult
            {
                Incompatible = true,
                Found = false,
                Reason = $"Unable to add mod to {choiceTypeEnum.ToString()} slot: {modSlotName}. All: {modPool.Count} had conflicts",
            };
        }

        // Filter modpool to only items that appear in parents allowed list
        preFilteredModPool = preFilteredModPool.Where(tpl => parentSlot.Properties.Filters.First().Filter.Contains(tpl)).ToHashSet();
        if (preFilteredModPool.Count == 0)
        {
            return new ChooseRandomCompatibleModResult
            {
                Incompatible = true,
                Found = false,
                Reason = "No mods found in parents allowed list",
            };
        }

        return GetCompatibleModFromPool(preFilteredModPool, choiceTypeEnum, weapon);
    }

    /// <summary>
    /// </summary>
    /// <param name="modPool">Pool of item Tpls to choose from</param>
    /// <param name="modSpawnType">How should the slot choice be handled - forced/normal etc</param>
    /// <param name="weapon">Weapon mods at current time</param>
    /// <returns>IChooseRandomCompatibleModResult</returns>
    public ChooseRandomCompatibleModResult GetCompatibleModFromPool(
        HashSet<MongoId> modPool,
        ModSpawn? modSpawnType,
        IEnumerable<Item> weapon
    )
    {
        // Create exhaustable pool to pick mod item from
        var exhaustableModPool = CreateExhaustableArray(modPool);

        // Create default response if no compatible item is found below
        ChooseRandomCompatibleModResult chosenModResult = new()
        {
            Incompatible = true,
            Found = false,
            Reason = "unknown",
        };

        // Limit how many attempts to find a compatible mod can occur before giving up
        var maxBlockedAttempts = modPool.Count; // 75% of pool size
        var blockedAttemptCount = 0;
        while (exhaustableModPool.HasValues())
        {
            var chosenTpl = exhaustableModPool.GetRandomValue();
            var pickedItemDetails = itemHelper.GetItem(chosenTpl);
            if (!pickedItemDetails.Key)
            // Not valid item, try again
            {
                continue;
            }

            if (pickedItemDetails.Value.Properties is null)
            // no props data, try again
            {
                continue;
            }

            // Check if existing weapon mods are incompatible with chosen item
            var existingItemBlockingChoice = weapon.FirstOrDefault(item =>
                (pickedItemDetails.Value.Properties.ConflictingItems?.Contains(item.Template) ?? false)
                || (itemHelper.GetItem(item.Template).Value?.Properties?.ConflictingItems?.Contains(chosenTpl) ?? false)
            );
            if (existingItemBlockingChoice is not null)
            {
                // Give max of x attempts of picking a mod if blocked by another
                // OR Blocked and mod pool only had 1 item
                if (blockedAttemptCount > maxBlockedAttempts || modPool.Count == 1)
                {
                    blockedAttemptCount = 0; // reset
                    //chosenModResult.SlotBlocked = true; // Later in code we try to find replacement, but only when "slotBlocked" is not true
                    chosenModResult.Reason = "Blocked";

                    break;
                }

                blockedAttemptCount++;
                // Not compatible - Try again
                continue;
            }

            // Edge case - Some mod combos will never work, make sure this isn't the case
            if (WeaponModComboIsIncompatible(weapon, chosenTpl))
            {
                chosenModResult.Reason = $"Chosen weapon mod: {chosenTpl} can never be compatible with existing weapon mods";
                break;
            }

            // Success
            chosenModResult.Found = true;
            chosenModResult.Incompatible = false;
            chosenModResult.ChosenTemplate = chosenTpl;

            break;
        }

        return chosenModResult;
    }

    public ExhaustableArray<T> CreateExhaustableArray<T>(ICollection<T> itemsToAddToArray)
    {
        return new ExhaustableArray<T>(itemsToAddToArray, randomUtil, cloner);
    }

    /// <summary>
    ///     Get a list of mod tpls that are compatible with the current weapon
    /// </summary>
    /// <param name="modPool"></param>
    /// <param name="tplBlacklist">Tpls that are incompatible and should not be used</param>
    /// <returns>string array of compatible mod tpls with weapon</returns>
    public HashSet<MongoId> GetFilteredModPool(HashSet<MongoId> modPool, HashSet<MongoId> tplBlacklist)
    {
        return modPool.Where(tpl => !tplBlacklist.Contains(tpl)).ToHashSet();
    }

    /// <summary>
    ///     Filter mod pool down based on various criteria:
    ///     Is slot flagged as randomisable
    ///     Is slot required
    ///     Is slot flagged as default mod only
    /// </summary>
    /// <param name="request"></param>
    /// <param name="weaponTemplate">Mods root parent (weapon/equipment)</param>
    /// <returns>Array of mod tpls</returns>
    public HashSet<MongoId>? GetModPoolForSlot(ModToSpawnRequest request, TemplateItem weaponTemplate)
    {
        // Mod is flagged as being default only, try and find it in globals
        if (request.ModSpawnResult == ModSpawn.DEFAULT_MOD)
        {
            return GetModPoolForDefaultSlot(request, weaponTemplate);
        }

        if (request.IsRandomisableSlot.GetValueOrDefault(false))
        {
            return GetDynamicModPool(request.ParentTemplate.Id, request.ModSlot, request.BotEquipBlacklist);
        }

        // Required mod is not default or randomisable, use existing pool
        return request.ItemModPool.GetValueOrDefault(request.ModSlot);
    }

    /// <summary>
    ///     Get a pool of mods from the default weapon preset for passed in weapon
    /// </summary>
    /// <param name="request"></param>
    /// <param name="weaponTemplate"></param>
    /// <returns>Hashset of mods keyed by slot</returns>
    public HashSet<MongoId> GetModPoolForDefaultSlot(ModToSpawnRequest request, TemplateItem weaponTemplate)
    {
        var matchingModFromPreset = GetMatchingModFromPreset(request, weaponTemplate);
        if (matchingModFromPreset is null)
        {
            if (request.ItemModPool[request.ModSlot]?.Count > 1)
            {
                if (logger.IsLogEnabled(LogLevel.Debug))
                {
                    logger.Debug(
                        $"{request.BotData.Role} No default: {request.ModSlot} mod found for: {weaponTemplate.Name}, using existing pool"
                    );
                }
            }

            // Couldn't find default in globals, use existing mod pool data
            return request.ItemModPool[request.ModSlot];
        }

        // Only filter mods down to single default item if it already exists in existing itemModPool, OR the default item has no children
        // Filtering mod pool to item that wasn't already there can have problems;
        // You'd have a mod being picked without any sub-mods in its chain, possibly resulting in missing required mods not being added
        // Mod is in existing mod pool
        if (request.ItemModPool.TryGetValue(request.ModSlot, out var ids) && ids.Contains(matchingModFromPreset.Template))
        // Found mod on preset + it already exists in mod pool
        {
            return [matchingModFromPreset.Template];
        }

        // Get an array of items that are allowed in slot from parent item
        // Check the filter of the slot to ensure a chosen mod fits
        var parentSlotCompatibleItems = request
            .ParentTemplate.Properties.Slots?.FirstOrDefault(slot =>
                string.Equals(slot.Name.ToLowerInvariant(), request.ModSlot.ToLowerInvariant(), StringComparison.Ordinal)
            )
            ?.Properties.Filters?.First()
            .Filter;

        // Mod isn't in existing pool, only add if it has no children and exists inside parent filter
        if (
            (parentSlotCompatibleItems?.Contains(matchingModFromPreset.Template) ?? false)
            && !itemHelper.GetItem(matchingModFromPreset.Template).Value.Properties.Slots.Any()
        )
        {
            // Chosen mod has no conflicts + no children + is in parent compat list
            if (!request.ConflictingItemTpls.Contains(matchingModFromPreset.Template))
            {
                return [matchingModFromPreset.Template];
            }

            // Above chosen mod had conflicts with existing weapon mods
            if (logger.IsLogEnabled(LogLevel.Debug))
            {
                logger.Debug(
                    $"{request.BotData.Role} Chosen default: {request.ModSlot} mod found for: {weaponTemplate.Name} weapon conflicts with item on weapon, cannot use default"
                );
            }

            var existingModPool = request.ItemModPool[request.ModSlot];
            if (existingModPool.Count == 1)
            {
                // The only item in pool isn't compatible
                if (logger.IsLogEnabled(LogLevel.Debug))
                {
                    logger.Debug(
                        $"{request.BotData.Role} {request.ModSlot} Mod pool for: {weaponTemplate.Name} weapon has only incompatible items, using parent list instead"
                    );
                }

                // Last ditch, use full pool of items minus conflicts
                var newListOfModsForSlot = parentSlotCompatibleItems.Where(tpl => !request.ConflictingItemTpls.Contains(tpl));
                if (newListOfModsForSlot.Any())
                {
                    return newListOfModsForSlot.ToHashSet();
                }
            }

            // Return full mod pool
            return request.ItemModPool[request.ModSlot];
        }

        // Tried everything, return mod pool
        return request.ItemModPool[request.ModSlot];
    }

    /// <summary>
    ///     Get Desired item from preset
    /// </summary>
    /// <param name="request"></param>
    /// <param name="weaponTemplate"></param>
    /// <returns></returns>
    protected Item? GetMatchingModFromPreset(ModToSpawnRequest request, TemplateItem weaponTemplate)
    {
        var matchingPreset = GetMatchingPreset(weaponTemplate, request.ParentTemplate.Id);
        return matchingPreset?.Items?.FirstOrDefault(item =>
            string.Equals(item?.SlotId, request.ModSlot, StringComparison.OrdinalIgnoreCase)
        );
    }

    /// <summary>
    ///     Get default preset for weapon OR get specific weapon presets for edge cases (mp5/silenced dvl)
    /// </summary>
    /// <param name="weaponTemplate">Weapons db template</param>
    /// <param name="parentItemTpl">Tpl of the parent item</param>
    /// <returns>Default preset found</returns>
    protected Preset? GetMatchingPreset(TemplateItem weaponTemplate, MongoId parentItemTpl)
    {
        // Edge case - using MP5SD receiver means default mp5 handguard doesn't fit
        var isMp5Sd = parentItemTpl == ItemTpl.RECEIVER_HK_MP5SD_9X19_UPPER;
        if (isMp5Sd)
        {
            return presetHelper.GetPreset(new MongoId("59411abb86f77478f702b5d2"));
        }

        // Edge case - dvl 500mm is the silenced barrel and has specific muzzle mods
        var isDvl500MmSilencedBarrel = parentItemTpl == ItemTpl.BARREL_DVL10_762X51_500MM_SUPPRESSED;

        if (isDvl500MmSilencedBarrel)
        {
            return presetHelper.GetPreset(new MongoId("59e8d2b386f77445830dd299"));
        }

        return presetHelper.GetDefaultPreset(weaponTemplate.Id);
    }

    /// <summary>
    ///     Temp fix to prevent certain combinations of weapons with mods that are known to be incompatible
    /// </summary>
    /// <param name="weapon">Array of items that make up a weapon</param>
    /// <param name="modTpl">Mod to check compatibility with weapon</param>
    /// <returns>True if incompatible</returns>
    public bool WeaponModComboIsIncompatible(IEnumerable<Item> weapon, MongoId modTpl)
    {
        // STM-9 + AR-15 Lone Star Ion Lite handguard
        if (
            weapon.First().Template == ItemTpl.ASSAULTCARBINE_SOYUZTM_STM9_GEN2_9X19_CARBINE
            && modTpl == ItemTpl.HANDGUARD_AR15_LONE_STAR_ION_LITE
        )
        {
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Create a mod item with provided parameters as properties + add upd property
    /// </summary>
    /// <param name="modId">_id</param>
    /// <param name="modTpl">_tpl</param>
    /// <param name="parentId">parentId</param>
    /// <param name="modSlot">slotId</param>
    /// <param name="modTemplate">Used to add additional properties in the upd object</param>
    /// <param name="botRole">The bots role mod is being created for</param>
    /// <returns>Item object</returns>
    public Item CreateModItem(MongoId modId, MongoId modTpl, string parentId, string modSlot, TemplateItem modTemplate, string botRole)
    {
        return new Item
        {
            Id = modId,
            Template = modTpl,
            ParentId = parentId,
            SlotId = modSlot,
            Upd = botGeneratorHelper.GenerateExtraPropertiesForItem(modTemplate, botRole),
        };
    }

    /// <summary>
    ///     Get a list of containers that hold ammo
    ///     e.g. mod_magazine / patron_in_weapon_000
    /// </summary>
    /// <returns>string array</returns>
    public static HashSet<string> GetAmmoContainers()
    {
        return _cartridgeHolderSlots;
    }

    /// <summary>
    ///     Get a random mod from an items compatible mods Filter array
    /// </summary>
    /// <param name="fallbackModTpl">Default value to return if parentSlot Filter is empty</param>
    /// <param name="parentSlot">Item mod will go into, used to get compatible items</param>
    /// <param name="modSlot">Slot to get mod to fill</param>
    /// <param name="items">Items to ensure picked mod is compatible with</param>
    /// <returns>Item tpl</returns>
    public MongoId? GetRandomModTplFromItemDb(
        MongoId fallbackModTpl,
        Slot parentSlot,
        string modSlot,
        IEnumerable<Item> items,
        string? botRole = null,
        QuestData? questData = null,
        HashSet<MongoId>? allowedPool = null
    )
    {
        // Find compatible mods and make an array of them
        var allowedItems = ApplyGlobalModBlacklist(
            allowedPool ?? parentSlot.Properties.Filters.First().Filter.ToHashSet(),
            botRole,
            questData
        );

        // Find mod item that fits slot from sorted mod array
        var exhaustableModPool = CreateExhaustableArray(allowedItems);
        var tmpModTpl = fallbackModTpl;
        while (exhaustableModPool.HasValues())
        {
            tmpModTpl = exhaustableModPool.GetRandomValue();
            if (!botGeneratorHelper.IsItemIncompatibleWithCurrentItems(items, tmpModTpl, modSlot).Incompatible.GetValueOrDefault(false))
            {
                return tmpModTpl;
            }
        }

        // No mod found, return fallback
        if (tmpModTpl.IsEmpty || IsModBanned(tmpModTpl, botRole, questData))
        {
            return null;
        }

        return tmpModTpl;
    }

    /// <summary>
    ///     Check if mod exists in db + is for a required slot
    /// </summary>
    /// <param name="modToAdd">Db template of mod to check</param>
    /// <param name="slotAddedToTemplate">Slot object the item will be placed as child into</param>
    /// <param name="modSlot">Slot the mod will fill</param>
    /// <param name="parentTemplate">Db template of the mods being added</param>
    /// <param name="botRole">Bots wildspawntype (assault/pmcBot/exUsec etc)</param>
    /// <returns>True if valid for slot</returns>
    public bool IsModValidForSlot(
        KeyValuePair<bool, TemplateItem>? modToAdd,
        Slot slotAddedToTemplate,
        string modSlot,
        TemplateItem parentTemplate,
        string botRole
    )
    {
        var modBeingAddedDbTemplate = modToAdd.Value;

        // Mod lacks db template object
        if (modBeingAddedDbTemplate.Value is null)
        {
            logger.Error(
                serverLocalisationService.GetText(
                    "bot-no_item_template_found_when_adding_mod",
                    new { modId = modBeingAddedDbTemplate.Value?.Id ?? "UNKNOWN", modSlot }
                )
            );
            if (logger.IsLogEnabled(LogLevel.Debug))
            {
                logger.Debug($"Item -> {parentTemplate?.Id}; Slot -> {modSlot}");
            }

            return false;
        }

        // Mod has invalid db item
        if (!modToAdd.Value.Key)
        {
            // Parent slot must be filled but db object is invalid, show warning and return false
            if (slotAddedToTemplate.Required)
            {
                logger.Warning(
                    serverLocalisationService.GetText(
                        "bot-unable_to_add_mod_item_invalid",
                        new
                        {
                            itemName = modBeingAddedDbTemplate.Value?.Name ?? "UNKNOWN",
                            iodSlot = modSlot,
                            parentItemName = parentTemplate.Name,
                            botRole,
                        }
                    )
                );
            }

            return false;
        }

        // Mod was found in db
        return true;
    }

    /// <summary>
    ///     Find mod tpls of a provided type and add to its modPool
    /// </summary>
    /// <param name="desiredSlotName">Slot to look up and add we are adding tpls for (e.g. mod_scope)</param>
    /// <param name="modTemplate">db object for modItem we get compatible mods from</param>
    /// <param name="modPool">Pool of mods we are adding to</param>
    /// <param name="botEquipBlacklist">A blacklist of items that cannot be picked</param>
    public void AddCompatibleModsForProvidedMod(
        string desiredSlotName,
        TemplateItem modTemplate,
        IDictionary<MongoId, Dictionary<string, HashSet<MongoId>>> modPool,
        EquipmentFilterDetails botEquipBlacklist
    )
    {
        var desiredSlotObject = modTemplate.Properties?.Slots?.FirstOrDefault(slot => slot.Name.Contains(desiredSlotName));

        var supportedSubMods = desiredSlotObject?.Properties?.Filters?.FirstOrDefault()?.Filter;
        if (supportedSubMods is null)
        {
            return;
        }

        var supportedSubModsSet = supportedSubMods.ToHashSet();

        // Filter mods
        var filteredMods = FilterModsByBlacklist(supportedSubModsSet, botEquipBlacklist, desiredSlotName);
        if (!filteredMods.Any())
        {
            logger.Warning(
                serverLocalisationService.GetText(
                    "bot-unable_to_filter_mods_all_blacklisted",
                    new { slotName = desiredSlotObject.Name, itemName = modTemplate.Name }
                )
            );
        }

        modPool.TryAdd(modTemplate.Id, new Dictionary<string, HashSet<MongoId>>());

        modPool[modTemplate.Id][desiredSlotObject.Name] = filteredMods;
    }

    /// <summary>
    ///     Get the possible items that fit a slot
    /// </summary>
    /// <param name="parentItemId">item tpl to get compatible items for</param>
    /// <param name="modSlot">Slot item should fit in</param>
    /// <param name="botEquipBlacklist">Equipment that should not be picked</param>
    /// <returns>Array of compatible items for that slot</returns>
    public HashSet<MongoId> GetDynamicModPool(string parentItemId, string modSlot, EquipmentFilterDetails botEquipBlacklist)
    {
        var modsFromDynamicPool = cloner.Clone(botEquipmentModPoolService.GetCompatibleModsForWeaponSlot(parentItemId, modSlot));

        if (modsFromDynamicPool.Count == 0)
        {
            // Mod pool has no items, don't bother doing any filtering below
            return modsFromDynamicPool;
        }

        var filteredMods = FilterModsByBlacklist(modsFromDynamicPool, botEquipBlacklist, modSlot);
        if (filteredMods.Any())
        {
            // Filtering left at least 1 item, return it
            return filteredMods;
        }

        logger.Warning(serverLocalisationService.GetText("bot-unable_to_filter_mod_slot_all_blacklisted", modSlot));

        return modsFromDynamicPool;
    }

    /// <summary>
    ///     Take a list of tpls and filter out blacklisted values using itemFilterService + botEquipmentBlacklist
    /// </summary>
    /// <param name="modTplPool">Base mod tpls to filter</param>
    /// <param name="botEquipBlacklist">Equipment blacklist details for bot level range</param>
    /// <param name="modSlot">Mod slot mods belong to</param>
    /// <returns>New set of tpls not in blacklist(s)</returns>
    public HashSet<MongoId> FilterModsByBlacklist(HashSet<MongoId> modTplPool, EquipmentFilterDetails? botEquipBlacklist, string modSlot)
    {
        if (!modTplPool.Any())
        {
            // Mod pool has no items, don't bother doing any filtering below
            return modTplPool;
        }

        // Get item blacklist and mod equipment blacklist as one Set
        var blacklist = new HashSet<MongoId>();
        blacklist.UnionWith(itemFilterService.GetBlacklistedItems());
        if (botEquipBlacklist?.Equipment is not null && botEquipBlacklist.Equipment.TryGetValue(modSlot, out var equipmentBlacklistValues))
        {
            blacklist.UnionWith(equipmentBlacklistValues);
        }

        return modTplPool.Where(tpl => !blacklist.Contains(tpl)).ToHashSet();
    }

    /// <summary>
    ///     With the shotgun revolver (60db29ce99594040e04c4a27) 12.12 introduced CylinderMagazines.
    ///     Those magazines (e.g. 60dc519adf4c47305f6d410d) have a "Cartridges" entry with a _max_count=0.
    ///     Ammo is not put into the magazine directly but assigned to the magazine's slots: The "camora_xxx" slots.
    ///     This function is a helper called by generateModsForItem for mods with parent type "CylinderMagazine"
    /// </summary>
    /// <param name="items">The items where the CylinderMagazine's camora are appended to</param>
    /// <param name="modPool">ModPool which should include available cartridges</param>
    /// <param name="cylinderMagParentId">The CylinderMagazine's UID</param>
    /// <param name="cylinderMagTemplate">The CylinderMagazine's template</param>
    public void FillCamora(
        List<Item> items,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> modPool,
        string cylinderMagParentId,
        TemplateItem cylinderMagTemplate
    )
    {
        if (!modPool.TryGetValue(cylinderMagTemplate.Id, out var itemModPool))
        {
            logger.Warning(
                serverLocalisationService.GetText(
                    "bot-unable_to_fill_camora_slot_mod_pool_empty",
                    new { weaponId = cylinderMagTemplate.Id, weaponName = cylinderMagTemplate.Name }
                )
            );
            var camoraSlots = cylinderMagTemplate.Properties.Slots.Where(slot => slot.Name.StartsWith("camora"));

            // Attempt to generate camora slots for item
            modPool[cylinderMagTemplate.Id] = new Dictionary<string, HashSet<MongoId>>();
            foreach (var camora in camoraSlots)
            {
                modPool[cylinderMagTemplate.Id][camora.Name] = camora.Properties.Filters.First().Filter.ToHashSet();
            }

            itemModPool = modPool[cylinderMagTemplate.Id];
        }

        ExhaustableArray<MongoId>? exhaustibleModPool;
        var modSlot = "cartridges";
        const string camoraFirstSlot = "camora_000";
        if (itemModPool.TryGetValue(modSlot, out var value))
        {
            exhaustibleModPool = CreateExhaustableArray(value.ToList());
        }
        else if (itemModPool.ContainsKey(camoraFirstSlot))
        {
            modSlot = camoraFirstSlot;
            exhaustibleModPool = CreateExhaustableArray(MergeCamoraPools(itemModPool).ToList());
        }
        else
        {
            logger.Error(serverLocalisationService.GetText("bot-missing_cartridge_slot", cylinderMagTemplate.Id));

            return;
        }

        var modTpl = MongoId.Empty();
        var found = false;
        while (exhaustibleModPool.HasValues())
        {
            modTpl = exhaustibleModPool.GetRandomValue();
            if (!botGeneratorHelper.IsItemIncompatibleWithCurrentItems(items, modTpl, modSlot).Incompatible.GetValueOrDefault(false))
            {
                found = true;
                break;
            }
        }

        if (!found)
        {
            logger.Error(serverLocalisationService.GetText("bot-no_compatible_camora_ammo_found", modSlot));

            return;
        }

        foreach (var slot in cylinderMagTemplate.Properties.Slots)
        {
            var modSlotId = slot.Name;
            var modId = new MongoId();
            items.Add(
                new Item
                {
                    Id = modId,
                    Template = modTpl,
                    ParentId = cylinderMagParentId,
                    SlotId = modSlotId,
                }
            );
        }
    }

    /// <summary>
    ///     Take a record of camoras and merge the compatible shells into one array
    /// </summary>
    /// <param name="camorasWithShells">Dictionary of camoras we want to merge into one array</param>
    /// <returns>String array of shells for multiple camora sources</returns>
    public HashSet<MongoId> MergeCamoraPools(Dictionary<string, HashSet<MongoId>> camorasWithShells)
    {
        return camorasWithShells.SelectMany(shellKvP => shellKvP.Value).Distinct().ToHashSet();
    }

    /// <summary>
    ///     Filter out non-whitelisted weapon scopes
    ///     Controlled by bot.json weaponSightWhitelist
    ///     e.g. filter out rifle scopes from SMGs
    /// </summary>
    /// <param name="weapon">Weapon scopes will be added to</param>
    /// <param name="scopes">Full scope pool</param>
    /// <param name="botWeaponSightWhitelist">Whitelist of scope types by weapon base type</param>
    /// <param name="weaponMods">Available attachments for this tier</param>
    /// <param name="isAllowed">Whether the bot can use the attachment</param>
    /// <param name="mountSlot">Whether the slot can also take non-optic mounts</param>
    /// <returns>Array of scope tpls that have been filtered to just ones allowed for that weapon type</returns>
    public HashSet<MongoId> FilterSightsByWeaponType(
        Item weapon,
        HashSet<MongoId> scopes,
        Dictionary<MongoId, HashSet<MongoId>> botWeaponSightWhitelist,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> weaponMods,
        Func<MongoId, bool> isAllowed,
        bool mountSlot
    )
    {
        var weaponDetails = itemHelper.GetItem(weapon.Template);

        // Return original scopes array if whitelist not found
        if (!botWeaponSightWhitelist.TryGetValue(weaponDetails.Value.Parent, out var whitelistedSightTypes))
        {
            if (logger.IsLogEnabled(LogLevel.Debug))
            {
                logger.Debug(
                    $"Unable to find whitelist for weapon type: {weaponDetails.Value.Parent} {weaponDetails.Value.Name}, skipping sight filtering"
                );
            }

            return scopes;
        }

        if (weapon.Template == ItemTpl.MARKSMANRIFLE_KBP_VSK94_9X39_RIFLE)
        {
            whitelistedSightTypes = new HashSet<MongoId>(whitelistedSightTypes) { BaseClasses.COMPACT_COLLIMATOR };
        }

        HashSet<MongoId> filteredScopesAndMods = [];
        foreach (var scopeTpl in scopes)
        {
            if (
                itemHelper.IsOfBaseclasses(scopeTpl, whitelistedSightTypes)
                || itemHelper.IsOfBaseclasses(scopeTpl, [BaseClasses.TACTICAL_COMBO, BaseClasses.FLASHLIGHT])
                || scopeTpl == ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP
            )
            {
                filteredScopesAndMods.Add(scopeTpl);
                continue;
            }

            if (!itemHelper.IsOfBaseclass(scopeTpl, BaseClasses.MOUNT))
            {
                if (mountSlot && !IsWeaponOptic(scopeTpl))
                {
                    filteredScopesAndMods.Add(scopeTpl);
                }
                continue;
            }

            // Keep utility mounts, but require an allowed sight path for optic mounts.
            if (
                OpticHelper.HasOpticPath(
                    itemHelper,
                    scopeTpl,
                    weaponMods,
                    isAllowed,
                    template => itemHelper.IsOfBaseclasses(template.Id, whitelistedSightTypes)
                )
                || mountSlot
                    && !OpticHelper.HasOpticPath(
                        itemHelper,
                        scopeTpl,
                        weaponMods,
                        _ => true,
                        template => IsWeaponOptic(template.Id) || OpticHelper.HasSightSocket(itemHelper, template)
                    )
            )
            {
                filteredScopesAndMods.Add(scopeTpl);
            }
        }

        return filteredScopesAndMods;
    }

    private sealed record RolledOpticSlot(GenerateWeaponRequest Parent, string Slot, bool OnHandguard, MongoId? FirstChoice);

    private sealed class OpticPlacement
    {
        public bool? ScopeRoll { get; set; }
        public List<RolledOpticSlot> Slots { get; } = [];
    }
}
