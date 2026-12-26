using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Utils;
using SPTarkov.Common.Extensions;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Generators.Loot;
using SPTarkov.Server.Core.Helpers;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Helpers.InRaid;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Services.Bot;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Services.Profile;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Generators;

[Injectable(TypePriority = OnLoadOrder.PostLoad)]
public class CustomBotInventoryGenerator
{
    private readonly ApbsLogger _apbsLogger;
    private readonly BotConfig _botConfig;
    private readonly BotEquipmentFilterService _botEquipmentFilterService;

    private readonly BotEquipmentHelper _botEquipmentHelper;
    private readonly BotEquipmentModPoolService _botEquipmentModPoolService;
    private readonly BotGeneratorHelper _botGeneratorHelper;
    private readonly BotHelper _botHelper;
    private readonly BotInventoryContainerService _botInventoryContainerService;
    private readonly BotInventoryGenerator _botInventoryGenerator;
    private readonly BotLootGenerator _botLootGenerator;
    private readonly CustomBotEquipmentModGenerator _customBotEquipmentModGenerator;
    private readonly CustomBotWeaponGenerator _customBotWeaponGenerator;

    private readonly HashSet<ApbsEquipmentSlots> _equipmentSlotsWithInventory =
    [
        ApbsEquipmentSlots.Pockets,
        ApbsEquipmentSlots.TacticalVest,
        ApbsEquipmentSlots.Backpack,
        ApbsEquipmentSlots.SecuredContainer,
        ApbsEquipmentSlots.ArmouredRig,
    ];

    private readonly HashSet<ApbsEquipmentSlots> _excludedEquipmentSlots =
    [
        ApbsEquipmentSlots.Pockets,
        ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange,
        ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange,
        ApbsEquipmentSlots.SecondPrimaryWeapon_LongRange,
        ApbsEquipmentSlots.SecondPrimaryWeapon_ShortRange,
        ApbsEquipmentSlots.Holster,
        ApbsEquipmentSlots.ArmorVest,
        ApbsEquipmentSlots.TacticalVest,
        ApbsEquipmentSlots.FaceCover,
        ApbsEquipmentSlots.Headwear,
        ApbsEquipmentSlots.Earpiece,
        ApbsEquipmentSlots.ArmouredRig,
    ];
    private readonly DateHelper _dateHelper;
    private readonly ItemHelper _itemHelper;

    private readonly ISptLogger<CustomBotInventoryGenerator> _logger;
    private readonly PmcConfig _pmcConfig;
    private readonly ProfileActivityService _profileActivityService;
    private readonly ProfileHelper _profileHelper;
    private readonly RandomUtil _randomUtil;
    private readonly ServerLocalisationService _serverLocalisationService;

    private readonly HashSet<string> _slotsToCheck = [nameof(EquipmentSlots.Pockets), nameof(EquipmentSlots.SecuredContainer)];
    private readonly WeatherHelper _weatherHelper;
    private readonly WeightedRandomHelper _weightedRandomHelper;

    public CustomBotInventoryGenerator(
        ISptLogger<CustomBotInventoryGenerator> logger,
        ApbsLogger apbsLogger,
        RandomUtil randomUtil,
        ProfileActivityService profileActivityService,
        BotLootGenerator botLootGenerator,
        BotGeneratorHelper botGeneratorHelper,
        ProfileHelper profileHelper,
        BotHelper botHelper,
        WeightedRandomHelper weightedRandomHelper,
        ItemHelper itemHelper,
        WeatherHelper weatherHelper,
        DateHelper dateHelper,
        ServerLocalisationService serverLocalisationService,
        BotEquipmentFilterService botEquipmentFilterService,
        BotEquipmentModPoolService botEquipmentModPoolService,
        BotInventoryContainerService botInventoryContainerService,
        PmcConfig pmcConfig,
        BotConfig botConfig,
        BotInventoryGenerator botInventoryGenerator,
        BotEquipmentHelper botEquipmentHelper,
        CustomBotWeaponGenerator customBotWeaponGenerator,
        CustomBotEquipmentModGenerator customBotEquipmentModGenerator
    )
    {
        _logger = logger;
        _apbsLogger = apbsLogger;
        _randomUtil = randomUtil;
        _profileActivityService = profileActivityService;
        _botLootGenerator = botLootGenerator;
        _botGeneratorHelper = botGeneratorHelper;
        _profileHelper = profileHelper;
        _botHelper = botHelper;
        _weightedRandomHelper = weightedRandomHelper;
        _itemHelper = itemHelper;
        _weatherHelper = weatherHelper;
        _dateHelper = dateHelper;
        _serverLocalisationService = serverLocalisationService;
        _botEquipmentFilterService = botEquipmentFilterService;
        _botEquipmentModPoolService = botEquipmentModPoolService;
        _botInventoryContainerService = botInventoryContainerService;
        _botInventoryGenerator = botInventoryGenerator;
        _botEquipmentHelper = botEquipmentHelper;
        _customBotWeaponGenerator = customBotWeaponGenerator;
        _customBotEquipmentModGenerator = customBotEquipmentModGenerator;

        _botConfig = botConfig;
        _pmcConfig = pmcConfig;
    }

    public void GenerateAndAddEquipmentToBot(
        MongoId botId,
        MongoId sessionId,
        BotTypeInventory templateInventory,
        ApbsChances wornItemChances,
        BotBaseInventory botInventory,
        BotGenerationDetails botGenerationDetails,
        int tierNumber,
        QuestData? questData
    )
    {
        if (
            !_botConfig.Equipment.TryGetValue(
                _botGeneratorHelper.GetBotEquipmentRole(botGenerationDetails.RoleLowercase),
                out var botEquipConfig
            )
        )
        {
            _logger.Error($"Bot Equipment generation failed, unable to find equipment filters for: {botGenerationDetails.RoleLowercase}");

            return;
        }
        var randomisationDetails = _botHelper.GetBotRandomizationDetails(botGenerationDetails.BotLevel, botEquipConfig);

        // Get profile of player generating bots, we use their level later on
        var botEquipmentRole = _botGeneratorHelper.GetBotEquipmentRole(botGenerationDetails.RoleLowercase);

        var equipmentPool = _botEquipmentHelper.GetEquipmentByBotRole(botGenerationDetails.RoleLowercase, tierNumber);
        var modPool = _botEquipmentHelper.GetModsByBotRole(botGenerationDetails.RoleLowercase, tierNumber);

        // Iterate over all equipment slots of bot, do it in specific order to reduce conflicts
        // e.g. ArmorVest should be generated after TacticalVest
        // or FACE_COVER before HEADWEAR

        var botData = new ApbsBotData
        {
            Role = botGenerationDetails.RoleLowercase,
            Level = botGenerationDetails.BotLevel,
            EquipmentRole = botEquipmentRole,
            Tier = tierNumber,
        };

        foreach (var (equipmentSlot, itemsWithWeightPool) in equipmentPool)
        {
            // Skip some slots as they need to be done in a specific order + with specific parameter values
            // e.g. Weapons
            if (_excludedEquipmentSlots.Contains(equipmentSlot))
            {
                continue;
            }

            GenerateEquipment(
                new ApbsGenerateEquipmentProperties
                {
                    BotId = botId,
                    RootEquipmentSlot = equipmentSlot,
                    RootEquipmentPool =
                        equipmentSlot == ApbsEquipmentSlots.ArmBand && botGenerationDetails.IsPmc
                            ? GetPmcArmbandPool(itemsWithWeightPool, botGenerationDetails)
                            : itemsWithWeightPool,
                    ModPool = modPool,
                    SpawnChances = wornItemChances,
                    BotData = botData,
                    Inventory = botInventory,
                    BotEquipmentConfig = botEquipConfig,
                    RandomisationDetails = randomisationDetails,
                    GeneratingPlayerLevel = RaidInformation.CurrentRaidLevel,
                },
                questData,
                equipmentSlot == ApbsEquipmentSlots.ArmBand && botGenerationDetails.IsPmc && _pmcConfig.ForceArmband.Enabled ? true : null
            );
        }

        // Generate below in specific order
        GenerateEquipment(
            new ApbsGenerateEquipmentProperties
            {
                BotId = botId,
                RootEquipmentSlot = ApbsEquipmentSlots.Pockets,
                // Unheard profiles have unique sized pockets
                RootEquipmentPool = GetPocketPoolByGameEdition(
                    botGenerationDetails.GameVersion,
                    equipmentPool[ApbsEquipmentSlots.Pockets],
                    botGenerationDetails.IsPmc
                ),
                ModPool = modPool,
                SpawnChances = wornItemChances,
                BotData = botData,
                Inventory = botInventory,
                BotEquipmentConfig = botEquipConfig,
                RandomisationDetails = randomisationDetails,
                GenerateModsBlacklist = [ItemTpl.POCKETS_1X4_TUE, ItemTpl.POCKETS_LARGE],
                GeneratingPlayerLevel = RaidInformation.CurrentRaidLevel,
            },
            questData
        );

        var faceCover = new ApbsGenerateEquipmentProperties
        {
            BotId = botId,
            RootEquipmentSlot = ApbsEquipmentSlots.FaceCover,
            RootEquipmentPool = equipmentPool[ApbsEquipmentSlots.FaceCover],
            ModPool = modPool,
            SpawnChances = wornItemChances,
            BotData = botData,
            Inventory = botInventory,
            BotEquipmentConfig = botEquipConfig,
            RandomisationDetails = randomisationDetails,
            GeneratingPlayerLevel = RaidInformation.CurrentRaidLevel,
        };
        var headwear = faceCover with
        {
            RootEquipmentSlot = ApbsEquipmentSlots.Headwear,
            RootEquipmentPool = equipmentPool[ApbsEquipmentSlots.Headwear],
        };
        var earpiece = faceCover with
        {
            RootEquipmentSlot = ApbsEquipmentSlots.Earpiece,
            RootEquipmentPool = equipmentPool[ApbsEquipmentSlots.Earpiece],
        };

        var questRequiresHeadgear =
            botGenerationDetails.IsPmc
            && questData is not null
            && questData.RequiredEquipmentSlots.Any(slot => slot is "FaceCover" or "Headwear" or "Earpiece");

        if ((botGenerationDetails.IsPmc || botData.Role is "assault" or "cursedassault" or "marksman" or "crazyassaultevent" or "assaultgroup" or "crazyassault") && !questRequiresHeadgear)
        {
            GenerateHeadwearAndEarpiece(headwear, earpiece);
            GenerateEquipment(faceCover with { CheckHeadgearModCompatibility = true }, questData);
        }
        else
        {
            GenerateEquipment(faceCover, questData);
            GenerateEquipment(headwear, questData);
            GenerateEquipment(earpiece, questData);
        }

        // Keep the Christmas armour and rig together when a PMC rolls a quest loadout.
        var chestQuestData =
            _dateHelper.IsChristmasEnabled()
            && equipmentPool[ApbsEquipmentSlots.ArmorVest].Count == 1
            && equipmentPool[ApbsEquipmentSlots.TacticalVest].Count == 1
            && equipmentPool[ApbsEquipmentSlots.ArmorVest].ContainsKey(ItemTpl.ARMOR_6B13_M_ASSAULT_ARMOR_CHRISTMAS_EDITION)
            && equipmentPool[ApbsEquipmentSlots.TacticalVest].ContainsKey(ItemTpl.CHESTRIG_BLACKROCK_CHEST_RIG_GRAY)
                ? null
                : questData;

        if (chestQuestData is not null)
        {
            if (chestQuestData.RequiredEquipmentSlots.Contains("TacticalVest") || chestQuestData.RequiredEquipmentSlots.Contains("ArmorVest"))
            {
                wornItemChances.EquipmentChances["ArmorVest"] = 100;
            }
        }

        var hasArmorVest = GenerateEquipment(
            new ApbsGenerateEquipmentProperties
            {
                BotId = botId,
                RootEquipmentSlot = ApbsEquipmentSlots.ArmorVest,
                RootEquipmentPool = equipmentPool[ApbsEquipmentSlots.ArmorVest],
                ModPool = modPool,
                SpawnChances = wornItemChances,
                BotData = botData,
                Inventory = botInventory,
                BotEquipmentConfig = botEquipConfig,
                RandomisationDetails = randomisationDetails,
                GeneratingPlayerLevel = RaidInformation.CurrentRaidLevel,
            },
            chestQuestData
        );

        // Bot is flagged as always needing a vest
        if (!hasArmorVest)
        {
            wornItemChances.EquipmentChances["TacticalVest"] = 100;
        }

        GenerateEquipment(
            new ApbsGenerateEquipmentProperties
            {
                BotId = botId,
                RootEquipmentSlot = ApbsEquipmentSlots.TacticalVest,
                RootEquipmentPool = equipmentPool[ApbsEquipmentSlots.TacticalVest],
                ModPool = modPool,
                SpawnChances = wornItemChances,
                BotData = botData,
                Inventory = botInventory,
                BotEquipmentConfig = botEquipConfig,
                RandomisationDetails = randomisationDetails,
                GeneratingPlayerLevel = RaidInformation.CurrentRaidLevel,
            },
            chestQuestData
        );
    }

    public void GenerateAndAddWeaponsToBot(
        MongoId botId,
        BotTypeInventory templateInventory,
        ApbsChances equipmentChances,
        MongoId sessionId,
        BotBaseInventory botInventory,
        BotGenerationDetails botGenerationDetails,
        ApbsGeneration itemGenerationLimitsMinMax,
        int tierNumber,
        QuestData? questData
    )
    {
        var weaponSlotsToFill = GetDesiredWeaponsForBot(equipmentChances, botGenerationDetails.RoleLowercase, tierNumber, questData);

        var weaponSlotsToFillAsList = weaponSlotsToFill.ToList();
        var hasPrimary = weaponSlotsToFillAsList.Any(x => x is { ShouldSpawn: true, Slot: EquipmentSlots.FirstPrimaryWeapon });
        var hasSecondary = weaponSlotsToFillAsList.Any(x => x is { ShouldSpawn: true, Slot: EquipmentSlots.SecondPrimaryWeapon });
        var hasBothPrimary = hasPrimary && hasSecondary;

        foreach (var desiredWeapons in weaponSlotsToFillAsList)
        // Add weapon to bot if true and bot json has something to put into the slot
        {
            if (desiredWeapons.ShouldSpawn)
            {
                AddWeaponAndMagazinesToInventory(
                    botId,
                    sessionId,
                    desiredWeapons,
                    templateInventory,
                    botInventory,
                    equipmentChances,
                    botGenerationDetails,
                    itemGenerationLimitsMinMax,
                    tierNumber,
                    questData,
                    botGenerationDetails.BotLevel,
                    hasBothPrimary
                );
            }
        }
    }

    private Dictionary<MongoId, double>? GetPocketPoolByGameEdition(
        string chosenGameVersion,
        Dictionary<MongoId, double> equipmentPool,
        bool isPmc
    )
    {
        return chosenGameVersion == GameEditions.UNHEARD && isPmc
            ? new Dictionary<MongoId, double> { [ItemTpl.POCKETS_1X4_TUE] = 1 }
            : equipmentPool;
    }

    private void GenerateHeadwearAndEarpiece(ApbsGenerateEquipmentProperties headwear, ApbsGenerateEquipmentProperties earpiece)
    {
        var rollHeadwear = _randomUtil.GetChance100(headwear.SpawnChances.EquipmentChances.GetValueOrDefault("Headwear"));
        var rollEarpiece = _randomUtil.GetChance100(earpiece.SpawnChances.EquipmentChances.GetValueOrDefault("Earpiece"));
        var headwearWithoutHeadset = headwear with { CheckHeadgearModCompatibility = true };

        var standalonePool = earpiece.RootEquipmentPool.Where(pair => pair.Value > 0 && !IsMountedHeadset(pair.Key)).ToDictionary();

        if (rollHeadwear && rollEarpiece)
        {
            if (TryGenerateHeadsetPair(headwearWithoutHeadset, earpiece, standalonePool))
            {
                return;
            }

            var botData = headwear.BotData;
            _apbsLogger.Debug(
                $"[EQUIPMENT] Could not equip a compatible headwear and earpiece pair for {botData.Role}, level {botData.Level}, tier {botData.Tier}."
            );
        }

        if (rollHeadwear)
        {
            GenerateEquipment(headwearWithoutHeadset, null, true);
        }

        if (rollEarpiece)
        {
            GenerateEquipment(earpiece with { RootEquipmentPool = standalonePool }, null, true);
        }
    }

    private bool TryGenerateHeadsetPair(
        ApbsGenerateEquipmentProperties headwear,
        ApbsGenerateEquipmentProperties earpiece,
        Dictionary<MongoId, double> standalonePool
    )
    {
        var inventory = headwear.Inventory.Items;
        var initialCount = inventory.Count;
        var remainingHelmets = headwear.RootEquipmentPool.Where(pair => pair.Value > 0).ToDictionary();
        while (remainingHelmets.Count > 0)
        {
            var helmet = _weightedRandomHelper.GetWeightedValue(remainingHelmets);
            remainingHelmets.Remove(helmet, out var weight);
            var candidate = headwear with { RootEquipmentPool = new Dictionary<MongoId, double> { [helmet] = weight } };

            if (GenerateEquipment(candidate with { AllowMountedHeadset = true }, null, true))
            {
                if (
                    inventory.Skip(initialCount).Any(item => IsMountedHeadset(item.Template))
                    || GenerateEquipment(earpiece with { RootEquipmentPool = new Dictionary<MongoId, double>(standalonePool) }, null, true)
                )
                {
                    return true;
                }

                inventory.RemoveRange(initialCount, inventory.Count - initialCount);
            }

            var compatibleHeadsets = standalonePool
                .Where(pair => _botGeneratorHelper.IsItemIncompatibleWithCurrentItems(inventory, pair.Key, "Earpiece").Incompatible != true)
                .ToDictionary();
            while (compatibleHeadsets.Count > 0)
            {
                var headset = _weightedRandomHelper.GetWeightedValue(compatibleHeadsets);
                compatibleHeadsets.Remove(headset, out var headsetWeight);
                var headsetCandidate = earpiece with { RootEquipmentPool = new Dictionary<MongoId, double> { [headset] = headsetWeight } };
                var helmetCandidate = candidate with { RootEquipmentPool = new Dictionary<MongoId, double> { [helmet] = weight } };
                if (GenerateEquipment(headsetCandidate, null, true) && GenerateEquipment(helmetCandidate, null, true))
                {
                    return true;
                }

                inventory.RemoveRange(initialCount, inventory.Count - initialCount);
            }

            var mountedHeadsetCandidate = candidate with
            {
                RootEquipmentPool = new Dictionary<MongoId, double> { [helmet] = weight },
                AllowMountedHeadset = true,
                ForceMountedHeadset = true,
            };

            if (GenerateEquipment(mountedHeadsetCandidate, null, true))
            {
                if (inventory.Skip(initialCount).Any(item => IsMountedHeadset(item.Template)))
                {
                    return true;
                }

                inventory.RemoveRange(initialCount, inventory.Count - initialCount);
            }
        }

        return false;
    }

    private bool IsMountedHeadset(MongoId template)
    {
        return _itemHelper.IsOfBaseclass(template, BaseClasses.HEADPHONES)
            && (_itemHelper.GetItem(template).Value?.Properties?.BlocksEarpiece ?? false);
    }

    private Dictionary<MongoId, double> GetPmcArmbandPool(
        Dictionary<MongoId, double> armbandPool,
        BotGenerationDetails botGenerationDetails
    )
    {
        if (
            !ModConfig.Config.PmcBots.AdditionalOptions.EnablePrestiging
            || !botGenerationDetails.TryGetExtensionData(out var extensionData)
            || !extensionData.TryGetValue("PrestigeLevelData", out var prestigeLevelData)
        )
        {
            return armbandPool;
        }

        var prestigeLevel = Convert.ToInt32(prestigeLevelData);
        var armband = prestigeLevel switch
        {
            1 => new MongoId("67614b542eb91250020f2b86"),
            2 => new MongoId("67614b6b47c71ea3d40256d7"),
            3 => new MongoId("6841b2506c1fcc41ed0db319"),
            4 => new MongoId("6841b3463fcc417de40a6768"),
            5 => new MongoId("6841b3ab322db20d190b4b9b"),
            6 when ModConfig.WttBackport => new MongoId("68d65766916a108d7a023c98"),
            _ => MongoId.Empty(),
        };

        if (
            armband.IsEmpty
            || !_itemHelper.GetItem(armband).Key
            || !_randomUtil.GetChance100(ModConfig.Config.PmcBots.AdditionalOptions.PrestigeArmbandChance)
        )
        {
            return armbandPool;
        }

        return new Dictionary<MongoId, double> { [armband] = 1 };
    }

    private bool GenerateEquipment(ApbsGenerateEquipmentProperties settings, QuestData? questData, bool? spawnOverride = null)
    {
        double? spawnChance = _slotsToCheck.Contains(settings.RootEquipmentSlot.ToString())
            ? 100
            : settings.SpawnChances.EquipmentChances.GetValueOrDefault(settings.RootEquipmentSlot.ToString());

        if (questData is not null)
        {
            var rootEquipmentSlot = settings.RootEquipmentSlot.ToString();
            if (questData.RequiredEquipmentSlots.Contains(rootEquipmentSlot))
            {
                var newEquipmentPool = new Dictionary<MongoId, double>();
                foreach (var itemTpl in (List<string>)questData[rootEquipmentSlot])
                {
                    newEquipmentPool.TryAdd(itemTpl, 1);
                }

                if (newEquipmentPool.Count > 0)
                {
                    settings.RootEquipmentPool = newEquipmentPool;
                    spawnChance = 100;
                }
            }
        }

        if (!spawnChance.HasValue)
        {
            _logger.Warning(
                _serverLocalisationService.GetText("bot-no_spawn_chance_defined_for_equipment_slot", settings.RootEquipmentSlot)
            );

            return false;
        }

        // Use an armoured rig without an armour vest, subject to the Scav-specific chance.
        if (
            settings.RootEquipmentSlot == ApbsEquipmentSlots.TacticalVest
            && settings.BotData.Role != "assaulttutorial"
            && !(questData?.RequiredEquipmentSlots.Contains("TacticalVest") ?? false)
            && settings.Inventory.Items.FindIndex(item => item.SlotId == "ArmorVest") == -1
            && (
                !ScavBots.Roles.Contains(settings.BotData.Role)
                || _randomUtil.GetChance100(ModConfig.Config.ScavBots.AdditionalOptions.ArmouredRigChance)
            )
        )
        {
            var armouredRigPool = _botEquipmentHelper.GetEquipmentByBotRoleAndSlot(
                settings.BotData.Role,
                settings.BotData.Tier,
                ApbsEquipmentSlots.ArmouredRig
            );
            if (armouredRigPool?.Count > 0)
            {
                settings.RootEquipmentPool = armouredRigPool;
            }
        }

        // Roll dice on equipment item
        var shouldSpawn = spawnOverride ?? _randomUtil.GetChance100(spawnChance.Value);
        if (shouldSpawn && settings.RootEquipmentPool?.Count != 0)
        {
            TemplateItem? pickedItemDb = null;
            var found = false;

            // Limit attempts to find a compatible item as it's expensive to check them all
            var maxAttempts = settings.RootEquipmentPool.Count;
            var attempts = 0;
            while (!found)
            {
                if (settings.RootEquipmentPool.Count == 0)
                {
                    return false;
                }

                var chosenItemTpl = _weightedRandomHelper.GetWeightedValue(settings.RootEquipmentPool);
                var dbResult = _itemHelper.GetItem(chosenItemTpl);

                if (!dbResult.Key)
                {
                    _logger.Error(_serverLocalisationService.GetText("bot-missing_item_template", chosenItemTpl));
                    if (_logger.IsLogEnabled(LogLevel.Debug))
                    {
                        _logger.Debug($"EquipmentSlot-> {settings.RootEquipmentSlot}");
                    }

                    // Remove picked item
                    settings.RootEquipmentPool.Remove(chosenItemTpl);

                    attempts++;
                    continue;
                }

                // Is the chosen item compatible with other items equipped
                var compatibilityResult = _botGeneratorHelper.IsItemIncompatibleWithCurrentItems(
                    settings.Inventory.Items,
                    chosenItemTpl,
                    settings.RootEquipmentSlot.ToString()
                );
                if (compatibilityResult.Incompatible ?? false)
                {
                    // Tried x different items that failed, stop
                    if (attempts > maxAttempts)
                    {
                        return false;
                    }

                    // Remove picked item from pool
                    settings.RootEquipmentPool.Remove(chosenItemTpl);

                    // Increment times tried
                    attempts++;
                }
                else
                {
                    // Success
                    found = true;
                    pickedItemDb = dbResult.Value;
                }
            }

            // Create root item
            var id = new MongoId();
            Item item = new()
            {
                Id = id,
                Template = pickedItemDb.Id,
                ParentId = settings.Inventory.Equipment,
                SlotId = settings.RootEquipmentSlot.ToString(),
                Upd = _botGeneratorHelper.GenerateExtraPropertiesForItem(pickedItemDb, settings.BotData.Role, true),
            };

            var botEquipBlacklist = _botEquipmentFilterService.GetBotEquipmentBlacklist(
                settings.BotData.EquipmentRole,
                settings.GeneratingPlayerLevel.GetValueOrDefault(1)
            );

            // Edge case: Filter the armor items mod pool if bot exists in config dict + config has armor slot
            if (
                _botConfig.Equipment.ContainsKey(settings.BotData.EquipmentRole)
                && settings.RandomisationDetails?.RandomisedArmorSlots != null
                && settings.RandomisationDetails.RandomisedArmorSlots.Contains(settings.RootEquipmentSlot.ToString())
            )
            // Filter out mods from relevant blacklist
            {
                settings.ModPool[pickedItemDb.Id] = _botInventoryGenerator.GetFilteredDynamicModsForItem(
                    pickedItemDb.Id,
                    botEquipBlacklist.Equipment
                );
            }

            var itemIsOnGenerateModBlacklist =
                settings.GenerateModsBlacklist != null && settings.GenerateModsBlacklist.Contains(pickedItemDb.Id);
            // Does item have slots for sub-mods to be inserted into
            if (pickedItemDb.Properties?.Slots is not null && pickedItemDb.Properties.Slots.Any() && !itemIsOnGenerateModBlacklist)
            {
                var childItemsToAdd = _customBotEquipmentModGenerator.GenerateModsForEquipment(
                    [item],
                    id,
                    pickedItemDb,
                    settings,
                    botEquipBlacklist
                );
                settings.Inventory.Items.AddRange(childItemsToAdd);
            }
            else
            {
                // No slots, add root item only
                settings.Inventory.Items.Add(item);
            }

            // Cache container ready for items to be added in (or pack n strap belt)
            if (
                _equipmentSlotsWithInventory.Contains(settings.RootEquipmentSlot)
                || settings.RootEquipmentSlot == ApbsEquipmentSlots.ArmBand && CheckIfPackNStrap(item.Template)
            )
            {
                if (settings.RootEquipmentSlot == ApbsEquipmentSlots.ArmouredRig)
                {
                    settings.RootEquipmentSlot = ApbsEquipmentSlots.TacticalVest;
                }

                var newRootEquipmentSlot = Enum.Parse<EquipmentSlots>(settings.RootEquipmentSlot.ToString());
                _botInventoryContainerService.AddEmptyContainerToBot(settings.BotId, newRootEquipmentSlot, item);
            }

            return true;
        }

        return false;
    }

    private bool CheckIfPackNStrap(MongoId itemId)
    {
        var itemDetails = _itemHelper.GetItem(itemId).Value;
        if (itemDetails is null)
        {
            return false;
        }

        return itemDetails.Parent == "6815465859b8c6ff13f94026";
    }

    private IEnumerable<DesiredWeapons> GetDesiredWeaponsForBot(
        ApbsChances equipmentChances,
        string botRole,
        int tierNumber,
        QuestData? questData
    )
    {
        var equipment = _botEquipmentHelper.GetEquipmentByBotRole(botRole, tierNumber);
        var hasHolster =
            equipment.GetValueOrDefault(ApbsEquipmentSlots.Holster)?.Values.Any(weight => double.IsFinite(weight) && weight > 0) ?? false;
        var hasSecondary = equipment.Any(slot =>
            slot.Key is ApbsEquipmentSlots.SecondPrimaryWeapon_LongRange or ApbsEquipmentSlots.SecondPrimaryWeapon_ShortRange
            && slot.Value.Values.Any(weight => double.IsFinite(weight) && weight > 0)
        );

        var blickyMode =
            ModConfig.Config.GeneralConfig.BlickyMode
            && !ModConfig.Config.GeneralConfig.OnlyChads
            && !ModConfig.Config.GeneralConfig.TarkovAndChill;
        var shouldSpawnPrimary = !blickyMode;
        return
        [
            new DesiredWeapons { Slot = EquipmentSlots.FirstPrimaryWeapon, ShouldSpawn = shouldSpawnPrimary },
            new DesiredWeapons
            {
                Slot = EquipmentSlots.SecondPrimaryWeapon,
                ShouldSpawn =
                    shouldSpawnPrimary
                    && (hasSecondary || questData?.QuestName == "Fishing Gear")
                    && _randomUtil.GetChance100(equipmentChances.EquipmentChances["SecondPrimaryWeapon"]),
            },
            new DesiredWeapons
            {
                Slot = EquipmentSlots.Holster,
                ShouldSpawn = blickyMode || hasHolster && _randomUtil.GetChance100(equipmentChances.EquipmentChances["Holster"]),
            },
        ];
    }

    private void AddWeaponAndMagazinesToInventory(
        MongoId botId,
        MongoId sessionId,
        DesiredWeapons weaponSlot,
        BotTypeInventory templateInventory,
        BotBaseInventory botInventory,
        ApbsChances equipmentChances,
        BotGenerationDetails botGenerationDetails,
        ApbsGeneration itemGenerationWeights,
        int tierNumber,
        QuestData? questData,
        int botLevel,
        bool hasBothPrimary
    )
    {
        var generatedWeapon = _customBotWeaponGenerator.GenerateRandomWeapon(
            sessionId,
            weaponSlot.Slot.ToString(),
            templateInventory,
            botGenerationDetails,
            botInventory.Equipment.Value,
            equipmentChances,
            tierNumber,
            botLevel,
            hasBothPrimary,
            questData
        );

        if (generatedWeapon is null)
        {
            if (
                weaponSlot.Slot == EquipmentSlots.FirstPrimaryWeapon
                || weaponSlot.Slot == EquipmentSlots.Holster
                    && ModConfig.Config.GeneralConfig.BlickyMode
                    && !ModConfig.Config.GeneralConfig.OnlyChads
                    && !ModConfig.Config.GeneralConfig.TarkovAndChill
            )
            {
                throw new InvalidOperationException(
                    $"Unable to generate a required {weaponSlot.Slot} for {botGenerationDetails.RoleLowercase}, tier {tierNumber}."
                );
            }
            return;
        }

        botInventory.Items.AddRange(generatedWeapon.Weapon);

        if (questData is not null)
        {
            if (questData.QuestName == "Fishing Gear" && weaponSlot.Slot == EquipmentSlots.SecondPrimaryWeapon)
            {
                return;
            }
        }

        _customBotWeaponGenerator.AddExtraMagazinesToInventory(
            botId,
            generatedWeapon,
            itemGenerationWeights.Items.Magazines,
            botInventory,
            botGenerationDetails.RoleLowercase,
            botLevel,
            tierNumber
        );
    }
}
