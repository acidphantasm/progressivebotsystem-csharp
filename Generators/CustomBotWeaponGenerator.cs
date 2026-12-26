using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Generators.WeaponGen;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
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
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace ProgressiveBotSystem.Generators;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad)]
public class CustomBotWeaponGenerator(
    ISptLogger<CustomBotWeaponGenerator> logger,
    GlobalTable globalTable,
    ItemHelper itemHelper,
    WeightedRandomHelper weightedRandomHelper,
    BotGeneratorHelper botGeneratorHelper,
    RandomUtil randomUtil,
    BotWeaponGeneratorHelper botWeaponGeneratorHelper,
    BotWeaponModLimitService botWeaponModLimitService,
    ServerLocalisationService serverLocalisationService,
    RepairService repairService,
    ICloner cloner,
    BotConfig botConfig,
    RepairConfig repairConfig,
    IEnumerable<IApbsInventoryMagGen> inventoryMagGenComponents,
    BotEquipmentHelper botEquipmentHelper,
    CustomBotEquipmentModGenerator customBotEquipmentModGenerator,
    InventoryMagGenHelper inventoryMagGenHelper
)
{
    private const string modMagazineSlotId = "mod_magazine";
    private const int MaxWeaponGenerationAttempts = 5;

    private readonly IEnumerable<IApbsInventoryMagGen> _inventoryMagGenComponents = MagGenSetUp(inventoryMagGenComponents);

    private static List<IApbsInventoryMagGen> MagGenSetUp(IEnumerable<IApbsInventoryMagGen> components)
    {
        var inventoryMagGens = components.ToList();
        inventoryMagGens.Sort((a, b) => a.GetPriority() - b.GetPriority());
        return inventoryMagGens;
    }

    /// <summary>
    ///     Pick a random weapon based on weightings and generate a functional weapon
    /// </summary>
    /// <param name="sessionId">Session identifier</param>
    /// <param name="equipmentSlot">Primary/secondary/holster</param>
    /// <param name="botTemplateInventory">e.g. assault.json</param>
    /// <param name="botGenerationDetails">Details related to generating a bot</param>
    /// <param name="weaponParentId">Details related to generating a bot</param>
    /// <param name="modChances"></param>
    /// <returns>GenerateWeaponResult object</returns>
    public GenerateWeaponResult? GenerateRandomWeapon(
        MongoId sessionId,
        string equipmentSlot,
        BotTypeInventory botTemplateInventory,
        BotGenerationDetails botGenerationDetails,
        MongoId weaponParentId,
        ApbsChances modChances,
        int tierNumber,
        int botLevel,
        bool hasBothPrimary,
        QuestData? questData
    )
    {
        for (var attempt = 0; attempt < MaxWeaponGenerationAttempts; attempt++)
        {
            MongoId? weaponTpl;
            string? range = null;
            var usesQuestWeaponPool = false;
            if (questData is null || equipmentSlot == ApbsEquipmentSlots.Holster.ToString() || questData.PrimaryWeapon.Count == 0)
            {
                weaponTpl =
                    hasBothPrimary && botGenerationDetails.IsPmc
                        ? PickWeightedWeaponTemplateFromPoolWithBothPrimary(
                            equipmentSlot,
                            botTemplateInventory,
                            botGenerationDetails.Role,
                            tierNumber,
                            out range
                        )
                        : PickWeightedWeaponTemplateFromPool(
                            equipmentSlot,
                            botTemplateInventory,
                            botGenerationDetails.Role,
                            tierNumber,
                            out range
                        );
            }
            else
            {
                usesQuestWeaponPool = true;
                weaponTpl =
                    hasBothPrimary && botGenerationDetails.IsPmc
                        ? PickQuestWeightedWeaponTemplateFromPoolWithBothPrimary(
                            equipmentSlot,
                            botTemplateInventory,
                            botGenerationDetails.Role,
                            tierNumber,
                            questData,
                            out range,
                            out usesQuestWeaponPool
                        )
                        : PickQuestWeightedWeaponTemplateFromPool(
                            equipmentSlot,
                            botTemplateInventory,
                            botGenerationDetails.Role,
                            tierNumber,
                            questData
                        );
            }

            if (weaponTpl is null)
            {
                return null;
            }

            var result = TryGenerateWeaponByTpl(
                sessionId,
                weaponTpl.Value,
                equipmentSlot,
                botTemplateInventory,
                weaponParentId,
                modChances,
                botGenerationDetails,
                tierNumber,
                botLevel,
                hasBothPrimary,
                questData
            );
            if (result is not null)
            {
                if (range is not null && BotGenerationLogScope.Current is { } generation)
                {
                    generation.WeaponRanges[equipmentSlot] = range;
                }
                if (usesQuestWeaponPool && BotGenerationLogScope.Current is { } log)
                {
                    log.QuestWeapons[equipmentSlot] = weaponTpl.Value.ToString();
                }
                return result;
            }

            if (attempt == 0)
            {
                logger.Warning(
                    $"Retrying weapon generation for {botGenerationDetails.RoleLowercase}, slot {equipmentSlot}, weapon {weaponTpl} after an unsuccessful build."
                );
            }
        }

        logger.Error(
            $"Unable to generate a valid {equipmentSlot} for {botGenerationDetails.RoleLowercase} after {MaxWeaponGenerationAttempts} attempts."
        );
        return null;
    }

    /// <summary>
    ///     Gets a random weighted weapon from a bot's pool of weapons.
    /// </summary>
    /// <param name="equipmentSlot">Primary/secondary/holster</param>
    /// <param name="botTemplateInventory">e.g. assault.json</param>
    /// <returns>Weapon template</returns>
    private MongoId? PickWeightedWeaponTemplateFromPool(
        string equipmentSlot,
        BotTypeInventory botTemplateInventory,
        string botRole,
        int tierNumber,
        out string? range
    )
    {
        range = null;
        if (equipmentSlot is "SecondPrimaryWeapon" or "FirstPrimaryWeapon")
        {
            var mapWeightings = ModConfig.Config.GeneralConfig.MapRangeWeighting[RaidInformation.RaidLocation].ToDictionary();
            var rangeType = weightedRandomHelper.GetWeightedValue(mapWeightings);

            switch (botRole)
            {
                case "marksman":
                    equipmentSlot += "_LongRange";
                    break;
                case "assault":
                case "crazyassaultevent":
                case "assaultgroup":
                case "crazyassault":
                    equipmentSlot += "_ShortRange";
                    break;
                default:
                    equipmentSlot += "_" + rangeType;
                    break;
            }
        }
        if (!Enum.TryParse(equipmentSlot, out ApbsEquipmentSlots key))
        {
            logger.Error($"Unable to parse equipment slot: {equipmentSlot}");
            return null;
        }

        return PickWeaponTemplateFromEquipmentPool(botRole, tierNumber, key, out range);
    }

    private MongoId? PickWeightedWeaponTemplateFromPoolWithBothPrimary(
        string equipmentSlot,
        BotTypeInventory botTemplateInventory,
        string botRole,
        int tierNumber,
        out string? range
    )
    {
        range = null;
        var rangeType = "ShortRange";
        if (equipmentSlot is "FirstPrimaryWeapon")
        {
            if (RaidInformation.RaidLocation == "Woods")
            {
                rangeType = "LongRange";
            }
            equipmentSlot += "_" + rangeType;
        }
        if (equipmentSlot is "SecondPrimaryWeapon")
        {
            if (RaidInformation.RaidLocation != "Woods")
            {
                rangeType = "LongRange";
            }
            equipmentSlot += "_" + rangeType;
        }
        if (!Enum.TryParse(equipmentSlot, out ApbsEquipmentSlots key))
        {
            logger.Error($"Unable to parse equipment slot: {equipmentSlot}");
            return null;
        }
        return PickWeaponTemplateFromEquipmentPool(botRole, tierNumber, key, out range);
    }

    private MongoId? PickWeaponTemplateFromEquipmentPool(string botRole, int tierNumber, ApbsEquipmentSlots slot, out string? range)
    {
        range = slot switch
        {
            ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange or ApbsEquipmentSlots.SecondPrimaryWeapon_LongRange => "Long Range",
            ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange or ApbsEquipmentSlots.SecondPrimaryWeapon_ShortRange => "Short Range",
            _ => null,
        };
        var equipment = botEquipmentHelper.GetEquipmentByBotRole(botRole.ToLowerInvariant(), tierNumber);
        var weaponPool =
            equipment.GetValueOrDefault(slot)?.Where(item => double.IsFinite(item.Value) && item.Value > 0).ToDictionary()
            ?? new Dictionary<MongoId, double>();

        if (weaponPool.Count == 0)
        {
            if (slot is ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange or ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange)
            {
                logger.Error($"No usable FirstPrimaryWeapon pool for {botRole}, tier {tierNumber}.");
            }
            return null;
        }

        return weightedRandomHelper.GetWeightedValue(weaponPool);
    }

    private MongoId? PickQuestWeightedWeaponTemplateFromPool(
        string equipmentSlot,
        BotTypeInventory botTemplateInventory,
        string botRole,
        int tierNumber,
        QuestData questData
    )
    {
        var newEquipmentPool = new Dictionary<MongoId, double>();
        foreach (var itemTpl in (List<string>)questData["PrimaryWeapon"])
        {
            newEquipmentPool.TryAdd(itemTpl, 1);
        }
        return weightedRandomHelper.GetWeightedValue(newEquipmentPool);
    }

    private MongoId? PickQuestWeightedWeaponTemplateFromPoolWithBothPrimary(
        string equipmentSlot,
        BotTypeInventory botTemplateInventory,
        string botRole,
        int tierNumber,
        QuestData questData,
        out string? range,
        out bool usesQuestWeaponPool
    )
    {
        range = null;
        usesQuestWeaponPool = false;
        var newEquipmentPool = new Dictionary<MongoId, double>();
        if (questData.QuestName == "Fishing Gear")
        {
            if (equipmentSlot is "SecondPrimaryWeapon")
            {
                usesQuestWeaponPool = true;
                foreach (var itemTpl in (List<string>)questData["PrimaryWeapon"])
                {
                    newEquipmentPool.TryAdd(itemTpl, 1);
                }
                return weightedRandomHelper.GetWeightedValue(newEquipmentPool);
            }
            var likelyShoreline = ModConfig.Config.GeneralConfig.MapRangeWeighting[RaidInformation.RaidLocation].ToDictionary();
            var questRange = weightedRandomHelper.GetWeightedValue(likelyShoreline);
            equipmentSlot += "_" + questRange;
            if (!Enum.TryParse(equipmentSlot, out ApbsEquipmentSlots questKey))
            {
                logger.Error($"Unable to parse equipment slot: {equipmentSlot}");
                return null;
            }
            return PickWeaponTemplateFromEquipmentPool(botRole, tierNumber, questKey, out range);
        }

        var rangeType = "LongRange";
        if (questData.RequiredEquipmentSlots.Contains("ShortRange"))
        {
            rangeType = "ShortRange";
        }
        if (equipmentSlot is "FirstPrimaryWeapon")
        {
            usesQuestWeaponPool = true;
            foreach (var itemTpl in (List<string>)questData["PrimaryWeapon"])
            {
                newEquipmentPool.TryAdd(itemTpl, 1);
            }
            return weightedRandomHelper.GetWeightedValue(newEquipmentPool);
        }
        if (equipmentSlot is "SecondPrimaryWeapon")
        {
            equipmentSlot += "_" + rangeType;
        }
        if (!Enum.TryParse(equipmentSlot, out ApbsEquipmentSlots key))
        {
            logger.Error($"Unable to parse equipment slot: {equipmentSlot}");
            return null;
        }
        return PickWeaponTemplateFromEquipmentPool(botRole, tierNumber, key, out range);
    }

    /// <summary>
    ///     Generates a weapon based on the supplied weapon template.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="weaponTpl">Weapon template to generate (use pickWeightedWeaponTplFromPool()).</param>
    /// <param name="slotName">Slot to fit into, primary/secondary/holster.</param>
    /// <param name="botTemplateInventory">e.g. assault.json.</param>
    /// <param name="weaponParentId">Parent ID of the weapon being generated.</param>
    /// <param name="modChances">Dictionary of item types and % chance weapon will have that mod.</param>
    /// <param name="botGenerationDetails"></param>
    /// <returns>GenerateWeaponResult object.</returns>
    public GenerateWeaponResult? GenerateWeaponByTpl(
        MongoId sessionId,
        MongoId weaponTpl,
        string slotName,
        BotTypeInventory botTemplateInventory,
        MongoId weaponParentId,
        ApbsChances modChances,
        BotGenerationDetails botGenerationDetails,
        int tierNumber,
        int botLevel,
        bool hasBothPrimary,
        QuestData? questData
    )
    {
        for (var attempt = 0; attempt < MaxWeaponGenerationAttempts; attempt++)
        {
            var result = TryGenerateWeaponByTpl(
                sessionId,
                weaponTpl,
                slotName,
                botTemplateInventory,
                weaponParentId,
                modChances,
                botGenerationDetails,
                tierNumber,
                botLevel,
                hasBothPrimary,
                questData
            );
            if (result is not null)
            {
                return result;
            }

            if (attempt == 0)
            {
                logger.Warning(
                    $"Retrying weapon generation for {botGenerationDetails.RoleLowercase}, slot {slotName}, weapon {weaponTpl} after an unsuccessful build."
                );
            }
        }

        logger.Error(
            $"Unable to generate a valid weapon {weaponTpl} for {botGenerationDetails.RoleLowercase} after {MaxWeaponGenerationAttempts} attempts."
        );
        return null;
    }

    private Dictionary<string, double> GetWeaponModChances(ApbsChances modChances, TemplateItem weaponItemTemplate)
    {
        var weaponChances = modChances.WeaponModsChances;

        if (ModConfig.Config.GeneralConfig.EnablePerWeaponTypeAttachmentChances)
        {
            switch (weaponItemTemplate.Parent)
            {
                case "5447b5fc4bdc2d87278b4567":
                    weaponChances = modChances.AssaultCarbineChances;
                    break;
                case "5447b6254bdc2dc3278b4568":
                    weaponChances = modChances.SniperRifleChances;
                    break;
                case "5447b6194bdc2d67278b4567":
                    weaponChances = modChances.MarksmanRifleChances;
                    break;
                case "5447b5f14bdc2d61278b4567":
                    weaponChances = modChances.AssaultRifleChances;
                    break;
                case "5447bed64bdc2d97278b4568":
                    weaponChances = modChances.MachineGunChances;
                    break;
                case "5447b5e04bdc2d62278b4567":
                    weaponChances = modChances.SubmachineGunChances;
                    break;
                case "5447b5cf4bdc2d65278b4567":
                    weaponChances = modChances.HandgunChances;
                    break;
                case "617f1ef5e8b54b0998387733":
                    weaponChances = modChances.RevolverChances;
                    break;
                case "5447b6094bdc2dc3278b4567":
                    weaponChances = modChances.ShotgunChances;
                    break;
                default:
                    weaponChances = modChances.WeaponModsChances;
                    break;
            }
        }

        return new Dictionary<string, double>(weaponChances ?? modChances.WeaponModsChances);
    }

    private GenerateWeaponResult? TryGenerateWeaponByTpl(
        MongoId sessionId,
        MongoId weaponTpl,
        string slotName,
        BotTypeInventory botTemplateInventory,
        MongoId weaponParentId,
        ApbsChances modChances,
        BotGenerationDetails botGenerationDetails,
        int tierNumber,
        int botLevel,
        bool hasBothPrimary,
        QuestData? questData
    )
    {
        var modPool = botEquipmentHelper.GetModsByBotRole(botGenerationDetails.RoleLowercase, tierNumber);
        var weaponItemTemplate = itemHelper.GetItem(weaponTpl).Value;
        if (weaponItemTemplate is null)
        {
            logger.Error(serverLocalisationService.GetText("bot-missing_item_template", weaponTpl));
            logger.Error($"WeaponSlot -> {slotName}");

            return null;
        }

        var weaponChances = GetWeaponModChances(modChances, weaponItemTemplate);

        // Find ammo to use when filling magazines/chamber
        if (botTemplateInventory.Ammo is null)
        {
            logger.Error(serverLocalisationService.GetText("bot-no_ammo_found_in_bot_json", botGenerationDetails.RoleLowercase));
            logger.Error(serverLocalisationService.GetText("bot-generation_failed"));
        }

        var ammoTable = botEquipmentHelper.GetAmmoByBotRole(botGenerationDetails.RoleLowercase, tierNumber);
        var ammoTpl = GetWeightedCompatibleAmmo(ammoTable, weaponItemTemplate);
        if (ammoTpl.IsEmpty)
        {
            return null;
        }

        // Create with just base weapon item
        var weaponWithModsArray = ConstructWeaponBaseList(
                weaponTpl,
                weaponParentId,
                slotName,
                weaponItemTemplate,
                botGenerationDetails.RoleLowercase
            )
            .ToList();

        var weaponEnhancementChance = 0;
        if (PmcBots.Roles.Contains(botGenerationDetails.RoleLowercase) && ModConfig.Config.PmcBots.WeaponDurability.Enable)
        {
            weaponEnhancementChance = ModConfig.Config.PmcBots.WeaponDurability.EnhancementChance;
        }
        if (ScavBots.Roles.Contains(botGenerationDetails.RoleLowercase) && ModConfig.Config.ScavBots.WeaponDurability.Enable)
        {
            weaponEnhancementChance = ModConfig.Config.ScavBots.WeaponDurability.EnhancementChance;
        }
        if (BossBots.Roles.Contains(botGenerationDetails.RoleLowercase) && ModConfig.Config.BossBots.WeaponDurability.Enable)
        {
            weaponEnhancementChance = ModConfig.Config.BossBots.WeaponDurability.EnhancementChance;
        }
        if (FollowerBots.Roles.Contains(botGenerationDetails.RoleLowercase) && ModConfig.Config.FollowerBots.WeaponDurability.Enable)
        {
            weaponEnhancementChance = ModConfig.Config.FollowerBots.WeaponDurability.EnhancementChance;
        }
        if (SpecialBots.Roles.Contains(botGenerationDetails.RoleLowercase) && ModConfig.Config.SpecialBots.WeaponDurability.Enable)
        {
            weaponEnhancementChance = ModConfig.Config.SpecialBots.WeaponDurability.EnhancementChance;
        }

        if (weaponEnhancementChance > 0 && randomUtil.GetChance100(weaponEnhancementChance))
        {
            repairService.AddBuff(repairConfig.RepairKit.Weapon, weaponWithModsArray[0]);
        }

        // Add mods to weapon base
        if (modPool.ContainsKey(weaponTpl))
        {
            // Role to treat bot as e.g. pmc/scav/boss
            var botEquipmentRole = botGeneratorHelper.GetBotEquipmentRole(botGenerationDetails.RoleLowercase);

            // Different limits if bot is boss vs scav
            var modLimits = botWeaponModLimitService.GetWeaponModLimits(botEquipmentRole);

            GenerateWeaponRequest generateWeaponModsRequest = new()
            {
                Weapon = weaponWithModsArray, // Will become hydrated array of weapon + mods
                ModPool = modPool,
                WeaponId = weaponWithModsArray[0].Id, // Weapon root id
                ParentTemplate = weaponItemTemplate,
                ModSpawnChances = weaponChances,
                AmmoTpl = ammoTpl,
                BotData = new BotData
                {
                    Role = botGenerationDetails.RoleLowercase,
                    Level = botGenerationDetails.BotLevel,
                    EquipmentRole = botEquipmentRole,
                },
                ModLimits = modLimits,
                WeaponStats = new WeaponStats(),
                ConflictingItemTpls = [],
            };
            var questWeaponSlot = questData?.QuestName == "Fishing Gear" ? "SecondPrimaryWeapon" : "FirstPrimaryWeapon";
            var weaponQuestData = slotName == questWeaponSlot ? questData : null;
            weaponWithModsArray = customBotEquipmentModGenerator.GenerateModsForWeapon(
                sessionId,
                generateWeaponModsRequest,
                weaponQuestData,
                weaponTpl,
                validateBuild: build => IsWeaponValid(build, botGenerationDetails.RoleLowercase)
            );
        }

        // Discard incomplete builds so the caller can generate a fresh weapon.
        if (!IsWeaponValid(weaponWithModsArray, botGenerationDetails.RoleLowercase))
        {
            return null;
        }

        var magazineItem = weaponWithModsArray.FirstOrDefault(item => item.SlotId == modMagazineSlotId);
        if (magazineItem is not null)
        {
            var magazineTemplate = itemHelper.GetItem(magazineItem.Template).Value;
            if (magazineTemplate is null)
            {
                return null;
            }

            if (!inventoryMagGenHelper.GetCompatibleAmmo(weaponItemTemplate, magazineTemplate).Contains(ammoTpl))
            {
                ammoTpl = inventoryMagGenHelper.GetWeightedCompatibleAmmo(ammoTable, weaponItemTemplate, magazineTemplate, ammoTpl);
                if (ammoTpl.IsEmpty)
                {
                    return null;
                }
            }
        }

        var tempList = cloner.Clone(weaponWithModsArray.Where(item => item.SlotId == modMagazineSlotId));
        // Fill existing magazines to full and sync ammo type
        foreach (var magazine in tempList)
        {
            FillExistingMagazines(weaponWithModsArray, magazine, ammoTpl);
        }

        // Add cartridge(s) to gun chamber(s)
        if (
            (weaponItemTemplate.Properties?.Chambers).Any()
            && weaponItemTemplate.Properties.Chambers.FirstOrDefault().Properties.Filters.FirstOrDefault().Filter.Contains(ammoTpl)
        )
        {
            // Guns have variety of possible Chamber ids, patron_in_weapon/patron_in_weapon_000/patron_in_weapon_001
            var chamberSlotNames = weaponItemTemplate.Properties.Chambers.Select(chamberSlot => chamberSlot.Name);
            AddCartridgeToChamber(weaponWithModsArray, ammoTpl, chamberSlotNames.ToList());
        }

        // Fill UBGL if found
        var ubglMod = weaponWithModsArray.FirstOrDefault(x => x.SlotId == "mod_launcher");
        MongoId? ubglAmmoTpl = null;
        if (ubglMod is not null)
        {
            var ubglTemplate = itemHelper.GetItem(ubglMod.Template).Value;
            ubglAmmoTpl = GetWeightedCompatibleAmmo(botTemplateInventory.Ammo, ubglTemplate);
            // Only fill the launcher when a compatible round was found.
            if (ubglAmmoTpl is not null && !ubglAmmoTpl.Value.IsEmpty)
            {
                FillUbgl(weaponWithModsArray, ubglMod, ubglAmmoTpl.Value);
            }
        }

        return new GenerateWeaponResult
        {
            Weapon = weaponWithModsArray,
            ChosenAmmoTemplate = ammoTpl,
            ChosenUbglAmmoTemplate = ubglAmmoTpl,
            WeaponMods = modPool,
            WeaponTemplate = weaponItemTemplate,
        };
    }

    /// <summary>
    ///     Insert cartridge(s) into a weapon
    ///     Handles all chambers - patron_in_weapon, patron_in_weapon_000 etc
    /// </summary>
    /// <param name="weaponWithModsList">Weapon and mods</param>
    /// <param name="ammoTemplate">Cartridge to add to weapon</param>
    /// <param name="chamberSlotIds">Name of slots to create or add ammo to</param>
    protected void AddCartridgeToChamber(List<Item> weaponWithModsList, MongoId ammoTemplate, IEnumerable<string> chamberSlotIds)
    {
        foreach (var slotId in chamberSlotIds)
        {
            var existingItemWithSlot = weaponWithModsList.FirstOrDefault(x => x.SlotId == slotId);
            if (existingItemWithSlot is null)
            {
                // Not found, add new slot to weapon
                weaponWithModsList.Add(
                    new Item
                    {
                        Id = new MongoId(),
                        Template = ammoTemplate,
                        ParentId = weaponWithModsList[0].Id,
                        SlotId = slotId,
                        Upd = new Upd { StackObjectsCount = 1 },
                    }
                );
            }
            else
            {
                // Already exists, update values
                existingItemWithSlot.Template = ammoTemplate;
                existingItemWithSlot.Upd = new Upd { StackObjectsCount = 1 };
            }
        }
    }

    /// <summary>
    ///     Create a list with weapon base as the only element and
    ///     add additional properties based on weapon type
    /// </summary>
    /// <param name="weaponTemplate">Weapon template to create item with</param>
    /// <param name="weaponParentId">Weapons parent id</param>
    /// <param name="equipmentSlot">e.g. primary/secondary/holster</param>
    /// <param name="weaponItemTemplate">Database template for weapon</param>
    /// <param name="botRole">For durability values</param>
    /// <returns>Base weapon item in a list</returns>
    protected IEnumerable<Item> ConstructWeaponBaseList(
        MongoId weaponTemplate,
        string weaponParentId,
        string equipmentSlot,
        TemplateItem weaponItemTemplate,
        string botRole
    )
    {
        return
        [
            new Item
            {
                Id = new MongoId(),
                Template = weaponTemplate,
                ParentId = weaponParentId,
                SlotId = equipmentSlot,
                Upd = botGeneratorHelper.GenerateExtraPropertiesForItem(weaponItemTemplate, botRole),
            },
        ];
    }

    /// <summary>
    ///     Get the mods necessary to kit out a weapon to its preset level
    /// </summary>
    /// <param name="weaponTemplate">Weapon to find preset for</param>
    /// <param name="equipmentSlot">The slot the weapon will be placed in</param>
    /// <param name="weaponParentId">Value used for the parent id</param>
    /// <param name="itemTemplate">Item template</param>
    /// <param name="botRole">Bot role</param>
    /// <returns>List of weapon mods</returns>
    protected List<Item> GetPresetWeaponMods(
        MongoId weaponTemplate,
        string equipmentSlot,
        string weaponParentId,
        TemplateItem itemTemplate,
        string botRole
    )
    {
        // Invalid weapon generated, fallback to preset
        logger.Warning(
            serverLocalisationService.GetText("bot-weapon_generated_incorrect_using_default", $"{weaponTemplate} - {itemTemplate.Name}")
        );
        List<Item> weaponMods = [];

        // TODO: Preset weapons trigger a lot of warnings regarding missing ammo in magazines & such
        Preset? preset = null;
        foreach (var (_, itemPreset) in globalTable.ItemPresets)
        {
            if (itemPreset.Items[0].Template == weaponTemplate)
            {
                preset = cloner.Clone(itemPreset);

                break;
            }
        }

        if (preset is not null)
        {
            var parentItem = preset.Items[0];
            parentItem.ParentId = weaponParentId;
            parentItem.SlotId = equipmentSlot;
            parentItem.Upd = botGeneratorHelper.GenerateExtraPropertiesForItem(itemTemplate, botRole);
            preset.Items[0] = parentItem;
            weaponMods.AddRange(preset.Items);
        }
        else
        {
            logger.Error(serverLocalisationService.GetText("bot-missing_weapon_preset", weaponTemplate));
        }

        return weaponMods;
    }

    /// <summary>
    ///     Checks if all required slots are occupied on a weapon and all its mods.
    /// </summary>
    /// <param name="weaponAndChildren">Weapon + mods</param>
    /// <param name="botRole">Role of bot weapon is for</param>
    /// <returns>True if valid</returns>
    protected bool IsWeaponValid(List<Item> weaponAndChildren, string botRole)
    {
        if (weaponAndChildren.Count == 0)
        {
            return false;
        }

        // Key weapon + children by parentId + slot name, ignore items without parentId or slotId
        var slotItemLookup = weaponAndChildren.ToLookup(item => (item.ParentId, item.SlotId));

        foreach (var item in weaponAndChildren)
        {
            var modTemplate = itemHelper.GetItem(item.Template).Value;
            if (modTemplate?.Properties is null)
            {
                logger.Warning($"Unable to validate weapon item: {item.Template} for {botRole}.");
                return false;
            }

            if (!modTemplate.Properties.Slots?.Any() ?? true)
            {
                continue;
            }

            var requiredSlots = modTemplate?.Properties?.Slots?.Where(slot => slot.Required) ?? [];
            if (!requiredSlots.Any())
            {
                // No required slots, skip to next item in weapon
                continue;
            }

            foreach (var requiredSlot in requiredSlots.ToList())
            {
                // Check if slot exists in cache
                if (!slotItemLookup[(item.Id, requiredSlot.Name)].Any())
                {
                    logger.Warning(
                        serverLocalisationService.GetText(
                            "bot-weapons_required_slot_missing_item",
                            new
                            {
                                modSlot = requiredSlot.Name,
                                modName = modTemplate.Name,
                                slotId = item.SlotId,
                                botRole,
                            }
                        )
                    );

                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    ///     Generates extra magazines or bullets (if magazine is internal) and adds them to TacticalVest and Pockets.
    ///     Additionally, adds extra bullets to SecuredContainer
    /// </summary>
    /// <param name="botId">Bots unique identifier</param>
    /// <param name="generatedWeaponResult">
    ///     Object with properties for generated weapon (weapon mods pool / weapon template /
    ///     ammo tpl)
    /// </param>
    /// <param name="magWeights">Magazine weights for count to add to inventory</param>
    /// <param name="inventory">Inventory to add magazines to</param>
    /// <param name="botRole">The bot type we're generating extra mags for</param>
    public void AddExtraMagazinesToInventory(
        MongoId botId,
        GenerateWeaponResult generatedWeaponResult,
        ApbsGenerationData magWeights,
        BotBaseInventory inventory,
        string botRole,
        int botLevel,
        int tier
    )
    {
        var weaponAndMods = generatedWeaponResult.Weapon;
        var weaponTemplate = generatedWeaponResult.WeaponTemplate;
        var magazineTpl = GetMagazineTemplateFromWeaponTemplate(weaponAndMods, weaponTemplate, botRole);

        var magTemplate = itemHelper.GetItem(magazineTpl.Value).Value;
        if (magTemplate is null)
        {
            logger.Error(serverLocalisationService.GetText("bot-unable_to_find_magazine_item", magazineTpl));

            return;
        }

        var ammoTemplate = itemHelper.GetItem(generatedWeaponResult.ChosenAmmoTemplate);
        if (!ammoTemplate.Key)
        {
            logger.Error(serverLocalisationService.GetText("bot-unable_to_find_ammo_item", generatedWeaponResult.ChosenAmmoTemplate));

            return;
        }
        var weaponSlot = weaponAndMods.FirstOrDefault()?.SlotId;
        var isPrimaryWeapon = weaponSlot is nameof(EquipmentSlots.FirstPrimaryWeapon) or nameof(EquipmentSlots.SecondPrimaryWeapon);
        if (
            isPrimaryWeapon
            && magTemplate.Properties.ReloadMagType == ReloadMode.ExternalMagazine
            && weaponTemplate.Properties.ReloadMode != ReloadMode.OnlyBarrel
            && ModConfig.Config.GeneralConfig.EnableLooseAmmoOnBots
            && randomUtil.GetChance100(ModConfig.Config.GeneralConfig.LooseAmmoChance)
        )
        {
            AddAmmoStackToInventory(botId, generatedWeaponResult.ChosenAmmoTemplate, ammoTemplate.Value.Properties.StackMaxSize, inventory);
        }

        // Has an UBGL
        if (generatedWeaponResult.ChosenUbglAmmoTemplate is not null && !generatedWeaponResult.ChosenUbglAmmoTemplate.Value.IsEmpty)
        {
            AddUbglGrenadesToBotInventory(botId, weaponAndMods, generatedWeaponResult, inventory, botRole, botLevel, tier);
        }

        var inventoryMagGenModel = new ApbsInventoryMagGen(
            magWeights,
            magTemplate,
            weaponTemplate,
            ammoTemplate.Value,
            inventory,
            botId,
            botRole,
            botLevel,
            tier,
            GetToploadConfig(botRole),
            GetRerollConfig(botRole)
        );

        _inventoryMagGenComponents.FirstOrDefault(v => v.CanHandleInventoryMagGen(inventoryMagGenModel)).Process(inventoryMagGenModel);

        // Add x stacks of bullets to SecuredContainer (bots use a magic mag packing skill to reload instantly)
        AddAmmoToSecureContainer(
            botId,
            botConfig.SecureContainerAmmoStackCount,
            generatedWeaponResult.ChosenAmmoTemplate,
            ammoTemplate.Value.Properties.StackMaxSize,
            inventory
        );
    }

    private void AddAmmoStackToInventory(MongoId botId, MongoId chosenAmmoTemplate, int propertiesStackMaxSize, BotBaseInventory inventory)
    {
        var container = new HashSet<EquipmentSlots> { EquipmentSlots.TacticalVest, EquipmentSlots.Pockets };
        var min = propertiesStackMaxSize / 2;
        var stackSize = randomUtil.GetBiasedRandomNumber(min, propertiesStackMaxSize, 0, 2);
        if (stackSize > ModConfig.Config.GeneralConfig.LooseAmmoLimit)
        {
            stackSize = ModConfig.Config.GeneralConfig.LooseAmmoLimit;
        }
        var id = new MongoId();
        botGeneratorHelper.AddItemWithChildrenToEquipmentSlot(
            botId,
            container,
            id,
            chosenAmmoTemplate,
            [
                new Item
                {
                    Id = id,
                    Template = chosenAmmoTemplate,
                    Upd = new Upd { StackObjectsCount = stackSize },
                },
            ],
            inventory
        );
    }

    /// <summary>
    ///     Add Grenades for UBGL to bot's vest and secure container
    /// </summary>
    /// <param name="botId">Bots unique identifier</param>
    /// <param name="weaponMods">Weapon list with mods</param>
    /// <param name="generatedWeaponResult">Result of weapon generation</param>
    /// <param name="inventory">Bot inventory to add grenades to</param>
    protected void AddUbglGrenadesToBotInventory(
        MongoId botId,
        List<Item> weaponMods,
        GenerateWeaponResult generatedWeaponResult,
        BotBaseInventory inventory,
        string botRole,
        int botLevel,
        int tier
    )
    {
        // Find ubgl mod item + get details of it from db
        var ubglMod = weaponMods.FirstOrDefault(x => x.SlotId == "mod_launcher");
        var ubglDbTemplate = itemHelper.GetItem(ubglMod.Template).Value;

        // Define min/max of how many grenades bot will have
        ApbsGenerationData ubglMinMax = new()
        {
            Weights = new Dictionary<double, double> { { 1, 1 }, { 2, 1 } },
            Whitelist = new Dictionary<MongoId, double>(),
        };

        // get ammo template from db
        var ubglAmmoDbTemplate = itemHelper.GetItem(generatedWeaponResult.ChosenUbglAmmoTemplate.Value).Value;

        // Add grenades to bot inventory
        var ubglAmmoGenModel = new ApbsInventoryMagGen(
            ubglMinMax,
            ubglDbTemplate,
            ubglDbTemplate,
            ubglAmmoDbTemplate,
            inventory,
            botId,
            botRole,
            botLevel,
            tier,
            GetToploadConfig(botRole),
            GetRerollConfig(botRole)
        );
        _inventoryMagGenComponents.FirstOrDefault(v => v.CanHandleInventoryMagGen(ubglAmmoGenModel)).Process(ubglAmmoGenModel);

        // Store extra grenades in secure container
        AddAmmoToSecureContainer(botId, 6, generatedWeaponResult.ChosenUbglAmmoTemplate.Value, 1, inventory);
    }

    /// <summary>
    ///     Add ammo to the secure container.
    /// </summary>
    /// <param name="botId">Id of bot we're adding ammo to</param>
    /// <param name="stackCount">How many stacks of ammo to add.</param>
    /// <param name="ammoTpl">Ammo type to add.</param>
    /// <param name="stackSize">Size of the ammo stack to add.</param>
    /// <param name="inventory">Player inventory.</param>
    protected void AddAmmoToSecureContainer(MongoId botId, int stackCount, MongoId ammoTpl, int stackSize, BotBaseInventory inventory)
    {
        var container = new HashSet<EquipmentSlots> { EquipmentSlots.SecuredContainer };
        for (var i = 0; i < stackCount; i++)
        {
            var id = new MongoId();
            botGeneratorHelper.AddItemWithChildrenToEquipmentSlot(
                botId,
                container,
                id,
                ammoTpl,
                [
                    new Item
                    {
                        Id = id,
                        Template = ammoTpl,
                        Upd = new Upd { StackObjectsCount = stackSize },
                    },
                ],
                inventory
            );
        }
    }

    /// <summary>
    ///     Get a weapons magazine template from a weapon template.
    /// </summary>
    /// <param name="weaponMods">Mods from a weapon template.</param>
    /// <param name="weaponTemplate">Weapon to get magazine template for.</param>
    /// <param name="botRole">The bot type we are getting the magazine for.</param>
    /// <returns>Magazine template string.</returns>
    protected MongoId? GetMagazineTemplateFromWeaponTemplate(IEnumerable<Item> weaponMods, TemplateItem weaponTemplate, string botRole)
    {
        var magazine = weaponMods.FirstOrDefault(m => m.SlotId == modMagazineSlotId);
        if (magazine is null)
        {
            // Edge case - magazineless chamber loaded weapons don't have magazines, e.g. mp18
            // return default mag tpl
            if (weaponTemplate.Properties.ReloadMode == ReloadMode.OnlyBarrel)
            {
                return weaponTemplate.GetWeaponsDefaultMagazineTpl();
            }

            // log error if no magazine AND not a chamber loaded weapon (e.g. shotgun revolver)
            if (!weaponTemplate.Properties.IsChamberLoad ?? false)
            // Shouldn't happen
            {
                logger.Warning(
                    serverLocalisationService.GetText(
                        "bot-weapon_missing_magazine_or_chamber",
                        new { weaponId = weaponTemplate.Id, botRole }
                    )
                );
            }

            var defaultMagTplId = weaponTemplate.GetWeaponsDefaultMagazineTpl();

            if (logger.IsLogEnabled(LogLevel.Debug))
            {
                logger.Debug(
                    $"[{botRole}] Unable to find magazine for weapon: {weaponTemplate.Id} {weaponTemplate.Name}, using mag template default: {defaultMagTplId}."
                );
            }

            return defaultMagTplId;
        }

        return magazine.Template;
    }

    /// <summary>
    ///     Finds and returns a compatible ammo template based on the bots ammo weightings (x.json/inventory/equipment/ammo)
    /// </summary>
    /// <param name="cartridgePool">Dictionary of all cartridges keyed by type e.g. Caliber556x45NATO</param>
    /// <param name="weaponTemplate">Weapon details from database we want to pick ammo for</param>
    /// <returns>Ammo template that works with the desired gun</returns>
    private MongoId GetWeightedCompatibleAmmo(Dictionary<string, Dictionary<MongoId, double>> cartridgePool, TemplateItem weaponTemplate)
    {
        return inventoryMagGenHelper.GetWeightedCompatibleAmmo(cartridgePool, weaponTemplate);
    }

    /// <summary>
    ///     Fill existing magazines to full, while replacing their contents with specified ammo
    /// </summary>
    /// <param name="weaponMods">Weapon with children</param>
    /// <param name="magazine">Magazine item</param>
    /// <param name="cartridgeTemplate">Cartridge to insert into magazine</param>
    protected void FillExistingMagazines(List<Item> weaponMods, Item magazine, MongoId cartridgeTemplate)
    {
        var magazineTemplate = itemHelper.GetItem(magazine.Template).Value;
        if (magazineTemplate is null)
        {
            logger.Error(serverLocalisationService.GetText("bot-unable_to_find_magazine_item", magazine.Template));

            return;
        }

        // Magazine, usually
        var parentDbItem = itemHelper.GetItem(magazineTemplate.Parent).Value;

        // Revolver shotgun (MTs-255-12) uses a magazine with chambers, not cartridges ("camora_xxx")
        // Exchange of the camora ammo is not necessary we could also just check for stackSize > 0 here
        // and remove the else
        if (botWeaponGeneratorHelper.MagazineIsCylinderRelated(parentDbItem.Name))
        {
            FillCamorasWithAmmo(weaponMods, magazine.Id, cartridgeTemplate);
        }
        else
        {
            AddOrUpdateMagazinesChildWithAmmo(weaponMods, magazine, cartridgeTemplate, magazineTemplate);
        }
    }

    /// <summary>
    ///     Add desired ammo template as item to weapon modifications list, placed as child to UBGL.
    /// </summary>
    /// <param name="weaponMods">Weapon with children.</param>
    /// <param name="ubglMod">Underbarrrel grenade launcher item.</param>
    /// <param name="ubglAmmoTpl">Grenade ammo template.</param>
    protected void FillUbgl(List<Item> weaponMods, Item ubglMod, MongoId ubglAmmoTpl)
    {
        weaponMods.Add(
            new Item
            {
                Id = new MongoId(),
                Template = ubglAmmoTpl,
                ParentId = ubglMod.Id,
                SlotId = "patron_in_weapon",
                Upd = new Upd { StackObjectsCount = 1 },
            }
        );
    }

    /// <summary>
    ///     Add cartridges to a weapons magazine
    /// </summary>
    /// <param name="weaponWithMods">Weapon with magazine to amend</param>
    /// <param name="magazine">Magazine item details we're adding cartridges to</param>
    /// <param name="chosenAmmoTpl">Cartridge to put into the magazine</param>
    /// <param name="magazineTemplate">Magazines db template</param>
    protected void AddOrUpdateMagazinesChildWithAmmo(
        List<Item> weaponWithMods,
        Item magazine,
        MongoId chosenAmmoTpl,
        TemplateItem magazineTemplate
    )
    {
        var magazineCartridgeChildItem = weaponWithMods.FirstOrDefault(m => m.ParentId == magazine.Id && m.SlotId == "cartridges");
        if (magazineCartridgeChildItem is not null)
        {
            // Delete the existing cartridge object and create fresh below
            weaponWithMods.Remove(magazineCartridgeChildItem);
        }

        // Create array with just magazine
        List<Item> magazineWithCartridges = [magazine];

        // Add cartridges as children to above mag array
        itemHelper.FillMagazineWithCartridge(magazineWithCartridges, magazineTemplate, chosenAmmoTpl, 1);

        // Replace existing magazine with above array of mag + cartridge stacks
        var magazineIndex = weaponWithMods.FindIndex(i => i.Id == magazine.Id); // magazineWithCartridges
        if (magazineIndex == -1)
        {
            logger.Error($"Unable to add cartridges: {chosenAmmoTpl} to magazine: {magazine.Id} as none found");

            return;
        }

        weaponWithMods.RemoveAt(magazineIndex);

        // Insert new mag at same index position original was
        weaponWithMods.InsertRange(magazineIndex, magazineWithCartridges);
    }

    /// <summary>
    ///     Fill each Camora with a bullet
    /// </summary>
    /// <param name="weaponMods">Weapon mods to find and update camora mod(s) from</param>
    /// <param name="magazineId">Magazine id to find and add to</param>
    /// <param name="ammoTpl">Ammo template id to hydrate with</param>
    protected void FillCamorasWithAmmo(IEnumerable<Item> weaponMods, MongoId magazineId, MongoId ammoTpl)
    {
        // for CylinderMagazine we exchange the ammo in the "camoras".
        // This might not be necessary since we already filled the camoras with a random whitelisted and compatible ammo type,
        // but I'm not sure whether this is also used elsewhere
        var camoras = weaponMods.Where(x => x.ParentId == magazineId && x.SlotId.StartsWith("camora", StringComparison.Ordinal)).ToList();

        if (camoras.Count == 0)
        {
            return;
        }

        foreach (var camora in camoras)
        {
            camora.Template = ammoTpl;
            if (camora.Upd is not null)
            {
                camora.Upd.StackObjectsCount = 1;
            }
            else
            {
                camora.Upd = new Upd { StackObjectsCount = 1 };
            }
        }
    }

    private EnableChance GetRerollConfig(string botRole)
    {
        if (BossBots.Roles.Contains(botRole))
        {
            return ModConfig.Config.BossBots.RerollConfig;
        }
        if (FollowerBots.Roles.Contains(botRole))
        {
            return ModConfig.Config.FollowerBots.RerollConfig;
        }
        if (PmcBots.Roles.Contains(botRole))
        {
            return ModConfig.Config.PmcBots.RerollConfig;
        }
        if (ScavBots.Roles.Contains(botRole))
        {
            return ModConfig.Config.ScavBots.RerollConfig;
        }
        if (SpecialBots.Roles.Contains(botRole))
        {
            return ModConfig.Config.SpecialBots.RerollConfig;
        }
        return new EnableChance { Enable = false, Chance = 0 };
    }

    private ToploadConfig GetToploadConfig(string botRole)
    {
        if (BossBots.Roles.Contains(botRole))
        {
            return ModConfig.Config.BossBots.ToploadConfig;
        }
        if (FollowerBots.Roles.Contains(botRole))
        {
            return ModConfig.Config.FollowerBots.ToploadConfig;
        }
        if (PmcBots.Roles.Contains(botRole))
        {
            return ModConfig.Config.PmcBots.ToploadConfig;
        }
        if (ScavBots.Roles.Contains(botRole))
        {
            return ModConfig.Config.ScavBots.ToploadConfig;
        }
        if (SpecialBots.Roles.Contains(botRole))
        {
            return ModConfig.Config.SpecialBots.ToploadConfig;
        }

        return new ToploadConfig
        {
            Enable = false,
            Chance = 0,
            Percent = 0,
        };
    }
}
