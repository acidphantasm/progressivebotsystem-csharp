using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Services;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Helpers;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace ProgressiveBotSystem.Generators;

[Injectable(TypePriority = OnLoadOrder.PostLoad)]
public class CustomBotLootGenerator(
    ISptLogger<CustomBotLootGenerator> logger,
    RandomUtil randomUtil,
    ItemHelper itemHelper,
    InventoryHelper inventoryHelper,
    HandbookHelper handbookHelper,
    BotGeneratorHelper botGeneratorHelper,
    BotWeaponGenerator botWeaponGenerator,
    WeightedRandomHelper weightedRandomHelper,
    BotHelper botHelper,
    CustomBotLootCacheService customBotLootCacheService,
    ServerLocalisationService serverLocalisationService,
    BotConfig botConfig,
    PmcConfig pmcConfig,
    ICloner cloner,
    BotEquipmentHelper botEquipmentHelper
)
{
    private ItemSpawnLimitSettings GetItemSpawnLimitsForBot(string botRole)
    {
        // Clone limits and set all values to 0 to use as a running total
        var globalLimits = GetItemSpawnLimitsForBotType(botRole);
        var currentLimits = globalLimits.ToDictionary(kvp => kvp.Key, _ => 0.0);

        return new ItemSpawnLimitSettings { CurrentLimits = currentLimits, GlobalLimits = globalLimits };
    }

    /// <summary>
    ///     Add loot to bots containers
    /// </summary>
    /// <param name="botId">Bots unique identifier</param>
    /// <param name="sessionId">Session id</param>
    /// <param name="botJsonTemplate">Clone of Base JSON db file for the bot having its loot generated</param>
    /// <param name="botGenerationDetails">Details relating to generating a bot</param>
    /// <param name="botInventory">Inventory to add loot to</param>
    public void GenerateLoot(
        MongoId botId,
        MongoId sessionId,
        BotType botJsonTemplate,
        BotGenerationDetails botGenerationDetails,
        BotBaseInventory botInventory,
        int botLevel,
        int tier
    )
    {
        var chances = botEquipmentHelper.GetChancesByBotRole(botGenerationDetails.RoleLowercase, tier);
        // Limits on item types to be added as loot
        var itemCounts = chances.Generation.Items;

        if (
            itemCounts?.BackpackLoot.Weights is null
            || itemCounts.PocketLoot.Weights is null
            || itemCounts.VestLoot.Weights is null
            || itemCounts.SpecialItems.Weights is null
            || itemCounts.Healing.Weights is null
            || itemCounts.Drugs.Weights is null
            || itemCounts.Food.Weights is null
            || itemCounts.Drink.Weights is null
            || itemCounts.Currency.Weights is null
            || itemCounts.Stims.Weights is null
            || itemCounts.Grenades.Weights is null
        )
        {
            logger.Warning(serverLocalisationService.GetText("bot-unable_to_generate_bot_loot", botGenerationDetails.RoleLowercase));
            return;
        }

        var backpackLootCount = weightedRandomHelper.GetWeightedValue(itemCounts.BackpackLoot.Weights);
        var pocketLootCount = weightedRandomHelper.GetWeightedValue(itemCounts.PocketLoot.Weights);
        var vestLootCount = weightedRandomHelper.GetWeightedValue(itemCounts.VestLoot.Weights);
        var specialLootItemCount = weightedRandomHelper.GetWeightedValue(itemCounts.SpecialItems.Weights);
        var healingItemCount = weightedRandomHelper.GetWeightedValue(itemCounts.Healing.Weights);
        var drugItemCount = weightedRandomHelper.GetWeightedValue(itemCounts.Drugs.Weights);
        var foodItemCount = weightedRandomHelper.GetWeightedValue(itemCounts.Food.Weights);
        var drinkItemCount = weightedRandomHelper.GetWeightedValue(itemCounts.Drink.Weights);
        var currencyItemCount = weightedRandomHelper.GetWeightedValue(itemCounts.Currency.Weights);
        var stimItemCount = weightedRandomHelper.GetWeightedValue(itemCounts.Stims.Weights);
        var grenadeCount = weightedRandomHelper.GetWeightedValue(itemCounts.Grenades.Weights);

        // If bot has been flagged as not having loot, set below counts to 0
        if (botConfig.DisableLootOnBotTypes.Contains(botGenerationDetails.RoleLowercase))
        {
            backpackLootCount = 0;
            pocketLootCount = 0;
            vestLootCount = 0;
            currencyItemCount = 0;
        }

        // Forced pmc healing loot into secure container
        if (botGenerationDetails.IsPmc && pmcConfig.ForceHealingItemsIntoSecure)
        {
            AddForcedMedicalItemsToPmcSecure(botInventory, botGenerationDetails.RoleLowercase, botId);
        }

        var botItemLimits = GetItemSpawnLimitsForBot(botGenerationDetails.RoleLowercase);

        var containersBotHasAvailable = GetAvailableContainersBotCanStoreItemsIn(botInventory);

        var guaranteedLoot = botConfig.GuaranteedLoot.GetValueOrDefault(botGenerationDetails.LootCacheKey);
        HashSet<MongoId> guaranteedHandled = [];
        var guaranteedMedKitAdded = false;

        int TakeGuaranteedLoot(Dictionary<MongoId, double> pool, HashSet<EquipmentSlots> slots)
        {
            return AddGuaranteedLoot(
                botId,
                pool,
                slots,
                botInventory,
                botGenerationDetails,
                guaranteedLoot,
                guaranteedHandled,
                ref guaranteedMedKitAdded
            );
        }

        // Special items
        var specialPool = customBotLootCacheService.GetLootFromCache(
            botGenerationDetails.RoleLowercase,
            botGenerationDetails.IsPmc,
            LootCacheType.Special,
            botJsonTemplate,
            botLevel,
            tier
        );
        specialLootItemCount -= TakeGuaranteedLoot(specialPool, containersBotHasAvailable);
        AddLootFromPool(
            botId,
            specialPool,
            containersBotHasAvailable,
            specialLootItemCount,
            botInventory,
            botGenerationDetails.RoleLowercase,
            botItemLimits
        );

        // Healing items / Meds
        var healingPool = customBotLootCacheService.GetLootFromCache(
            botGenerationDetails.RoleLowercase,
            botGenerationDetails.IsPmc,
            LootCacheType.HealingItems,
            botJsonTemplate,
            botLevel,
            tier
        );

        healingItemCount -= TakeGuaranteedLoot(healingPool, containersBotHasAvailable);
        if (botGenerationDetails.IsPmc && healingItemCount > 0)
        {
            var medKitPool = healingPool
                .Where(kvp => itemHelper.IsOfBaseclass(kvp.Key, BaseClasses.MED_KIT))
                .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);

            if (medKitPool.Count > 0)
            {
                // Guarantee one MedKit goes in first
                if (!guaranteedMedKitAdded)
                {
                    AddLootFromPool(
                        botId,
                        medKitPool,
                        containersBotHasAvailable,
                        1,
                        botInventory,
                        botGenerationDetails.RoleLowercase,
                        null,
                        0,
                        botGenerationDetails.IsPmc
                    );
                    healingItemCount -= 1;
                }

                // Strip remaining MedKit entries so the pool below can't add a 2nd
                foreach (var tpl in medKitPool.Keys)
                {
                    healingPool.Remove(tpl);
                }
            }
        }

        // Add remaining healing items if necessary
        AddLootFromPool(
            botId,
            healingPool,
            containersBotHasAvailable,
            healingItemCount,
            botInventory,
            botGenerationDetails.RoleLowercase,
            null,
            0,
            botGenerationDetails.IsPmc
        );

        // Drugs
        var drugItemsPool = customBotLootCacheService.GetLootFromCache(
            botGenerationDetails.RoleLowercase,
            botGenerationDetails.IsPmc,
            LootCacheType.DrugItems,
            botJsonTemplate,
            botLevel,
            tier
        );
        drugItemCount -= TakeGuaranteedLoot(drugItemsPool, containersBotHasAvailable);
        AddLootFromPool(
            botId,
            drugItemsPool,
            containersBotHasAvailable,
            drugItemCount,
            botInventory,
            botGenerationDetails.RoleLowercase,
            null,
            0,
            botGenerationDetails.IsPmc
        );

        // Food
        var foodItemsPool = customBotLootCacheService.GetLootFromCache(
            botGenerationDetails.RoleLowercase,
            botGenerationDetails.IsPmc,
            LootCacheType.FoodItems,
            botJsonTemplate,
            botLevel,
            tier
        );
        foodItemCount -= TakeGuaranteedLoot(foodItemsPool, containersBotHasAvailable);
        AddLootFromPool(
            botId,
            foodItemsPool,
            containersBotHasAvailable,
            foodItemCount,
            botInventory,
            botGenerationDetails.RoleLowercase,
            null,
            0,
            botGenerationDetails.IsPmc
        );

        // Drink
        var drinkItemsPool = customBotLootCacheService.GetLootFromCache(
            botGenerationDetails.RoleLowercase,
            botGenerationDetails.IsPmc,
            LootCacheType.DrinkItems,
            botJsonTemplate,
            botLevel,
            tier
        );
        drinkItemCount -= TakeGuaranteedLoot(drinkItemsPool, containersBotHasAvailable);
        AddLootFromPool(
            botId,
            drinkItemsPool,
            containersBotHasAvailable,
            drinkItemCount,
            botInventory,
            botGenerationDetails.RoleLowercase,
            null,
            0,
            botGenerationDetails.IsPmc
        );

        // Currency
        var currencyItemsPool = customBotLootCacheService.GetLootFromCache(
            botGenerationDetails.RoleLowercase,
            botGenerationDetails.IsPmc,
            LootCacheType.CurrencyItems,
            botJsonTemplate,
            botLevel,
            tier
        );
        currencyItemCount -= TakeGuaranteedLoot(currencyItemsPool, containersBotHasAvailable);
        AddLootFromPool(
            botId,
            currencyItemsPool,
            containersBotHasAvailable,
            currencyItemCount,
            botInventory,
            botGenerationDetails.RoleLowercase,
            null,
            0,
            botGenerationDetails.IsPmc
        );

        // Stims
        var stimItemsPool = customBotLootCacheService.GetLootFromCache(
            botGenerationDetails.RoleLowercase,
            botGenerationDetails.IsPmc,
            LootCacheType.StimItems,
            botJsonTemplate,
            botLevel,
            tier
        );
        stimItemCount -= TakeGuaranteedLoot(stimItemsPool, containersBotHasAvailable);
        AddLootFromPool(
            botId,
            stimItemsPool,
            containersBotHasAvailable,
            stimItemCount,
            botInventory,
            botGenerationDetails.RoleLowercase,
            botItemLimits,
            0,
            botGenerationDetails.IsPmc
        );

        // Grenades
        HashSet<EquipmentSlots> grenadeSlots = [EquipmentSlots.Pockets, EquipmentSlots.TacticalVest]; // Can't use containersBotHasEquipped as we don't want grenades added to backpack
        var grenadeItemsPool = customBotLootCacheService.GetLootFromCache(
            botGenerationDetails.RoleLowercase,
            botGenerationDetails.IsPmc,
            LootCacheType.GrenadeItems,
            botJsonTemplate,
            botLevel,
            tier
        );
        grenadeCount -= TakeGuaranteedLoot(grenadeItemsPool, grenadeSlots);
        AddLootFromPool(
            botId,
            grenadeItemsPool,
            grenadeSlots,
            grenadeCount,
            botInventory,
            botGenerationDetails.RoleLowercase,
            null,
            0,
            botGenerationDetails.IsPmc
        );

        var itemPriceLimits = GetSingleItemLootPriceLimits(botGenerationDetails.BotLevel, botGenerationDetails.IsPmc);

        // Backpack - generate loot if they have one
        if (containersBotHasAvailable.Contains(EquipmentSlots.Backpack) && (backpackLootCount > 0 || guaranteedLoot?.Count > 0))
        {
            // Add randomly generated weapon to PMC backpacks
            if (
                backpackLootCount > 0
                && botGenerationDetails.IsPmc
                && randomUtil.GetChance100(pmcConfig.LooseWeaponInBackpackChancePercent)
            )
            {
                AddLooseWeaponsToInventorySlot(
                    botId,
                    sessionId,
                    botInventory,
                    EquipmentSlots.Backpack,
                    botGenerationDetails,
                    botJsonTemplate.BotInventory,
                    botJsonTemplate.BotChances?.WeaponModsChances
                );
            }

            var backpackLootRoubleTotal = botGenerationDetails.IsPmc
                ? pmcConfig.LootSettings.Backpack.GetRoubleValue(botGenerationDetails.BotLevel, botGenerationDetails.Location)
                : 0;

            HashSet<EquipmentSlots> backpackSlots = [EquipmentSlots.Backpack];
            var backpackPool = customBotLootCacheService.GetLootFromCache(
                botGenerationDetails.RoleLowercase,
                botGenerationDetails.IsPmc,
                LootCacheType.Backpack,
                botJsonTemplate,
                botLevel,
                tier,
                itemPriceLimits?.Backpack
            );
            backpackLootCount -= TakeGuaranteedLoot(backpackPool, backpackSlots);
            AddLootFromPool(
                botId,
                backpackPool,
                backpackSlots,
                backpackLootCount,
                botInventory,
                botGenerationDetails.RoleLowercase,
                botItemLimits,
                backpackLootRoubleTotal,
                botGenerationDetails.IsPmc
            );
        }

        var vestLootRoubleTotal = botGenerationDetails.IsPmc
            ? pmcConfig.LootSettings.Vest.GetRoubleValue(botGenerationDetails.BotLevel, botGenerationDetails.Location)
            : 0;

        // TacticalVest - generate loot if they have one
        if (containersBotHasAvailable.Contains(EquipmentSlots.TacticalVest))
        // Vest
        {
            HashSet<EquipmentSlots> vestSlots = [EquipmentSlots.TacticalVest];
            var vestPool = customBotLootCacheService.GetLootFromCache(
                botGenerationDetails.RoleLowercase,
                botGenerationDetails.IsPmc,
                LootCacheType.Vest,
                botJsonTemplate,
                botLevel,
                tier,
                itemPriceLimits?.Vest
            );
            vestLootCount -= TakeGuaranteedLoot(vestPool, vestSlots);
            AddLootFromPool(
                botId,
                vestPool,
                vestSlots,
                vestLootCount,
                botInventory,
                botGenerationDetails.RoleLowercase,
                botItemLimits,
                vestLootRoubleTotal,
                botGenerationDetails.IsPmc
            );
        }

        var pocketLootRoubleTotal = botGenerationDetails.IsPmc
            ? pmcConfig.LootSettings.Pocket.GetRoubleValue(botGenerationDetails.BotLevel, botGenerationDetails.Location)
            : 0;

        // Pockets
        HashSet<EquipmentSlots> pocketSlots = [EquipmentSlots.Pockets];
        var pocketPool = customBotLootCacheService.GetLootFromCache(
            botGenerationDetails.RoleLowercase,
            botGenerationDetails.IsPmc,
            LootCacheType.Pocket,
            botJsonTemplate,
            botLevel,
            tier,
            itemPriceLimits?.Pocket
        );
        pocketLootCount -= TakeGuaranteedLoot(pocketPool, pocketSlots);
        AddLootFromPool(
            botId,
            pocketPool,
            pocketSlots,
            pocketLootCount,
            botInventory,
            botGenerationDetails.RoleLowercase,
            botItemLimits,
            pocketLootRoubleTotal,
            botGenerationDetails.IsPmc
        );

        // Secure

        // only add if not a pmc or is pmc and flag is true
        if (!botGenerationDetails.IsPmc || botGenerationDetails.IsPmc && pmcConfig.AddSecureContainerLootFromBotConfig)
        {
            AddLootFromPool(
                botId,
                customBotLootCacheService.GetLootFromCache(
                    botGenerationDetails.RoleLowercase,
                    botGenerationDetails.IsPmc,
                    LootCacheType.Secure,
                    botJsonTemplate,
                    botLevel,
                    tier
                ),
                [EquipmentSlots.SecuredContainer],
                50,
                botInventory,
                botGenerationDetails.RoleLowercase,
                null,
                -1,
                botGenerationDetails.IsPmc
            );
        }
    }

    private int AddGuaranteedLoot(
        MongoId botId,
        Dictionary<MongoId, double> pool,
        HashSet<EquipmentSlots> slots,
        BotBaseInventory botInventory,
        BotGenerationDetails botGenerationDetails,
        Dictionary<MongoId, double>? guaranteedLoot,
        HashSet<MongoId> guaranteedHandled,
        ref bool guaranteedMedKitAdded
    )
    {
        var count = 0;
        if (guaranteedLoot is null)
        {
            return count;
        }

        foreach (var (tpl, chancePercent) in guaranteedLoot)
        {
            if (!pool.Remove(tpl) || !guaranteedHandled.Add(tpl) || !randomUtil.GetChance100(chancePercent))
            {
                continue;
            }

            var inventoryCount = botInventory.Items.Count;
            AddLootFromPool(
                botId,
                new Dictionary<MongoId, double> { { tpl, 1 } },
                slots,
                1,
                botInventory,
                botGenerationDetails.RoleLowercase,
                null,
                0,
                botGenerationDetails.IsPmc
            );
            if (
                botGenerationDetails.IsPmc
                && botInventory.Items.Count > inventoryCount
                && itemHelper.IsOfBaseclass(tpl, BaseClasses.MED_KIT)
            )
            {
                guaranteedMedKitAdded = true;
            }

            count++;
        }

        return count;
    }

    private MinMaxLootItemValue? GetSingleItemLootPriceLimits(int botLevel, bool isPmc)
    {
        // TODO - extend to other bot types
        if (!isPmc)
        {
            return null;
        }

        var matchingValue = pmcConfig.LootItemLimitsRub.FirstOrDefault(minMaxValue =>
            botLevel >= minMaxValue.Min && botLevel <= minMaxValue.Max
        );

        return matchingValue;
    }

    /// <summary>
    ///     Get an array of the containers a bot has on them (pockets/backpack/vest)
    /// </summary>
    /// <param name="botInventory">Bot to check</param>
    /// <returns>Array of available slots</returns>
    private HashSet<EquipmentSlots> GetAvailableContainersBotCanStoreItemsIn(BotBaseInventory botInventory)
    {
        HashSet<EquipmentSlots> result = [EquipmentSlots.Pockets];

        if ((botInventory.Items ?? []).Any(item => item.SlotId == nameof(EquipmentSlots.TacticalVest)))
        {
            result.Add(EquipmentSlots.TacticalVest);
        }

        if ((botInventory.Items ?? []).Any(item => item.SlotId == nameof(EquipmentSlots.Backpack)))
        {
            result.Add(EquipmentSlots.Backpack);
        }

        return result;
    }

    /// <summary>
    ///     Force healing items onto bot to ensure they can heal in-raid
    /// </summary>
    /// <param name="botInventory">Inventory to add items to</param>
    /// <param name="botRole">Role of bot (pmcBEAR/pmcUSEC)</param>
    /// <param name="botId">Bots unique identifier</param>
    private void AddForcedMedicalItemsToPmcSecure(BotBaseInventory botInventory, string botRole, MongoId botId)
    {
        // surv12
        AddLootFromPool(
            botId,
            new Dictionary<MongoId, double> { { ItemTpl.MEDICAL_SURV12_FIELD_SURGICAL_KIT, 1 } },
            [EquipmentSlots.SecuredContainer],
            1,
            botInventory,
            botRole,
            null,
            0,
            true
        );

        // AFAK
        var afaks = new Dictionary<MongoId, double> { { ItemTpl.MEDKIT_AFAK_TACTICAL_INDIVIDUAL_FIRST_AID_KIT, 1 } };
        AddLootFromPool(botId, afaks, [EquipmentSlots.SecuredContainer], 10, botInventory, botRole, null, 0, true);
    }

    /// <summary>
    ///     Take random items from a pool and add to an inventory until totalItemCount or totalValueLimit or space limit is
    ///     reached
    /// </summary>
    /// <param name="botId">Bots unique identifier</param>
    /// <param name="pool">Pool of items to pick from with weight</param>
    /// <param name="equipmentSlots">What equipment slot will the loot items be added to</param>
    /// <param name="totalItemCount">Max count of items to add</param>
    /// <param name="inventoryToAddItemsTo">Bot inventory loot will be added to</param>
    /// <param name="botRole">Role of the bot loot is being generated for (assault/pmcbot)</param>
    /// <param name="itemSpawnLimits">Item spawn limits the bot must adhere to</param>
    /// <param name="totalValueLimitRub">Total value of loot allowed in roubles</param>
    /// <param name="isPmc">Is bot being generated for a pmc</param>
    private void AddLootFromPool(
        MongoId botId,
        Dictionary<MongoId, double> pool,
        HashSet<EquipmentSlots> equipmentSlots,
        double totalItemCount,
        BotBaseInventory inventoryToAddItemsTo,
        string botRole,
        ItemSpawnLimitSettings? itemSpawnLimits,
        double totalValueLimitRub = 0,
        bool isPmc = false
    )
    {
        // Loot pool has items
        if (pool.Count <= 0)
        {
            return;
        }

        double currentTotalRub = 0;

        var fitItemIntoContainerAttempts = 0;
        for (var i = 0; i < totalItemCount; i++)
        {
            // Pool can become empty if item spawn limits keep removing items
            if (pool.Count == 0)
            {
                return;
            }

            var weightedItemTpl = weightedRandomHelper.GetWeightedValue(pool);
            var (key, itemToAddTemplate) = itemHelper.GetItem(weightedItemTpl);

            if (!key)
            {
                logger.Warning($"Unable to process item tpl: {weightedItemTpl} for slots: {equipmentSlots} on bot: {botRole}");
                pool.Remove(weightedItemTpl);
                i--;
                continue;
            }

            MongoId? matchedLimitId = null;

            if (itemSpawnLimits is not null && ItemHasReachedSpawnLimit(itemToAddTemplate, botRole, itemSpawnLimits, out matchedLimitId))
            {
                // Remove item from pool to prevent it being picked again
                pool.Remove(weightedItemTpl);
                i--;
                continue;
            }

            var newRootItemId = new MongoId();
            List<Item> itemWithChildrenToAdd =
            [
                new()
                {
                    Id = newRootItemId,
                    Template = itemToAddTemplate?.Id ?? MongoId.Empty(),
                    Upd = botGeneratorHelper.GenerateExtraPropertiesForItem(itemToAddTemplate, botRole, true),
                },
            ];

            // Is Simple-Wallet / WZ wallet
            if (botConfig.WalletLoot.WalletTplPool.Contains(weightedItemTpl))
            {
                var addCurrencyToWallet = randomUtil.GetChance100(botConfig.WalletLoot.ChancePercent);
                if (addCurrencyToWallet)
                {
                    // Create the currency items we want to add to wallet
                    var itemsToAdd = CreateWalletLoot(newRootItemId);

                    // Get the container grid for the wallet
                    var containerGrid = inventoryHelper.GetContainerSlotMap(weightedItemTpl);

                    // Check if all the chosen currency items fit into wallet
                    var canAddToContainer = inventoryHelper.CanPlaceItemsInContainer(
                        cloner.Clone(containerGrid), // MUST clone grid before passing in as function modifies grid
                        itemsToAdd
                    );
                    if (canAddToContainer)
                    {
                        // Add each currency to wallet
                        foreach (var itemToAdd in itemsToAdd)
                        {
                            inventoryHelper.PlaceItemInContainer(containerGrid, itemToAdd, itemWithChildrenToAdd[0].Id, "main");
                        }

                        itemWithChildrenToAdd.AddRange(itemsToAdd.SelectMany(x => x));
                    }
                }
            }

            // Some items (ammoBox/ammo) need extra changes
            AddRequiredChildItemsToParent(itemToAddTemplate, itemWithChildrenToAdd, isPmc, botRole);

            // Attempt to add item to container(s)
            var itemAddedResult = botGeneratorHelper.AddItemWithChildrenToEquipmentSlot(
                botId,
                equipmentSlots,
                newRootItemId,
                itemToAddTemplate.Id,
                itemWithChildrenToAdd,
                inventoryToAddItemsTo
            );

            // Handle when fitting item fails
            if (itemAddedResult != ItemAddedResult.SUCCESS)
            {
                if (itemAddedResult == ItemAddedResult.NO_CONTAINERS)
                {
                    // Bot has no container to put item in, exit
                    if (logger.IsLogEnabled(LogLevel.Debug))
                    {
                        logger.Debug($"Unable to add: {totalItemCount} items to bot as it lacks a container to include them");
                    }

                    break;
                }

                fitItemIntoContainerAttempts++;
                if (fitItemIntoContainerAttempts >= 4)
                {
                    if (logger.IsLogEnabled(LogLevel.Debug))
                    {
                        logger.Debug(
                            $"Failed placing item: {itemToAddTemplate.Id} - {itemToAddTemplate.Name}: {i} of: {totalItemCount} items into: {botRole} "
                                + $"containers: {string.Join(",", equipmentSlots)}. Tried: {fitItemIntoContainerAttempts} "
                                + $"times, reason: {itemAddedResult}, skipping"
                        );
                    }

                    break;
                }

                // Try again, failed but still under attempt limit
                continue;
            }

            // Item added okay, reset counter for next item
            fitItemIntoContainerAttempts = 0;

            if (itemSpawnLimits is not null)
            {
                CommitSpawnLimitUsage(matchedLimitId, itemSpawnLimits);
            }

            // Stop adding items to bots pool if rolling total is over total limit
            if (totalValueLimitRub > 0)
            {
                currentTotalRub += handbookHelper.GetTemplatePrice(itemToAddTemplate.Id);
                if (currentTotalRub > totalValueLimitRub)
                {
                    break;
                }
            }
        }
    }

    /// <summary>
    ///     Adds loot to the specified Wallet
    /// </summary>
    /// <param name="walletId"> Wallet to add loot to</param>
    /// <returns>Generated list of currency stacks with the wallet as their parent</returns>
    private List<List<Item>> CreateWalletLoot(MongoId walletId)
    {
        List<List<Item>> result = [];

        // Choose how many stacks of currency will be added to wallet
        var itemCount = randomUtil.GetInt(botConfig.WalletLoot.ItemCount.Min, botConfig.WalletLoot.ItemCount.Max);
        for (var index = 0; index < itemCount; index++)
        {
            // Choose the size of the currency stack - default is 5k, 10k, 15k, 20k, 25k
            var chosenStackCount = weightedRandomHelper.GetWeightedValue(botConfig.WalletLoot.StackSizeWeight);
            List<Item> items =
            [
                new()
                {
                    Id = new MongoId(),
                    Template = weightedRandomHelper.GetWeightedValue(botConfig.WalletLoot.CurrencyWeight),
                    ParentId = walletId,
                    Upd = new Upd { StackObjectsCount = int.Parse(chosenStackCount) },
                },
            ];
            result.Add(items);
        }

        return result;
    }

    /// <summary>
    ///     Some items need child items to function, add them to the itemToAddChildrenTo array
    /// </summary>
    /// <param name="itemToAddTemplate">Db template of item to check</param>
    /// <param name="itemToAddChildrenTo">Item to add children to</param>
    /// <param name="isPmc">Is the item being generated for a pmc (affects money/ammo stack sizes)</param>
    /// <param name="botRole">role bot has that owns item</param>
    private void AddRequiredChildItemsToParent(TemplateItem? itemToAddTemplate, List<Item> itemToAddChildrenTo, bool isPmc, string botRole)
    {
        // Fill ammo box
        if (itemHelper.IsOfBaseclass(itemToAddTemplate.Id, BaseClasses.AMMO_BOX))
        {
            itemHelper.AddCartridgesToAmmoBox(itemToAddChildrenTo, itemToAddTemplate);
        }
        // Make money a stack
        else if (itemHelper.IsOfBaseclass(itemToAddTemplate.Id, BaseClasses.MONEY))
        {
            RandomiseMoneyStackSize(botRole, itemToAddTemplate, itemToAddChildrenTo[0]);
        }
        // Make ammo a stack
        else if (itemHelper.IsOfBaseclass(itemToAddTemplate.Id, BaseClasses.AMMO))
        {
            RandomiseAmmoStackSize(isPmc, itemToAddTemplate, itemToAddChildrenTo[0]);
        }
        // Must add soft inserts/plates
        else if (itemHelper.ItemRequiresSoftInserts(itemToAddTemplate.Id))
        {
            itemHelper.AddChildSlotItems(itemToAddChildrenTo, itemToAddTemplate);
        }
    }

    /// <summary>
    ///     Add generated weapons to inventory as loot
    /// </summary>
    /// <param name="botId">Bots unique identifier</param>
    /// <param name="sessionId">Session/Player id</param>
    /// <param name="botInventory">Inventory to add preset to</param>
    /// <param name="equipmentSlot">Slot to place the preset in (backpack)</param>
    /// <param name="botGenerationDetails"></param>
    /// <param name="templateInventory">Bots template, assault.json</param>
    /// <param name="modChances">Chances for mods to spawn on weapon</param>
    private void AddLooseWeaponsToInventorySlot(
        MongoId botId,
        MongoId sessionId,
        BotBaseInventory botInventory,
        EquipmentSlots equipmentSlot,
        BotGenerationDetails botGenerationDetails,
        BotTypeInventory? templateInventory,
        Dictionary<string, double> modChances
    )
    {
        var chosenWeaponType = randomUtil.GetArrayValue<string>([
            nameof(EquipmentSlots.FirstPrimaryWeapon),
            nameof(EquipmentSlots.FirstPrimaryWeapon),
            nameof(EquipmentSlots.FirstPrimaryWeapon),
            nameof(EquipmentSlots.Holster),
        ]);
        var randomisedWeaponCount = randomUtil.GetInt(
            pmcConfig.LooseWeaponInBackpackLootMinMax.Min,
            pmcConfig.LooseWeaponInBackpackLootMinMax.Max
        );

        if (randomisedWeaponCount <= 0)
        {
            return;
        }

        for (var i = 0; i < randomisedWeaponCount; i++)
        {
            var generatedWeapon = botWeaponGenerator.GenerateRandomWeapon(
                sessionId,
                chosenWeaponType,
                templateInventory,
                botGenerationDetails,
                botInventory.Equipment.Value,
                modChances
            );

            var weaponRootItem = generatedWeapon.Weapon?.FirstOrDefault();
            if (weaponRootItem is null)
            {
                logger.Error(
                    $"Generated null loose weapon: {chosenWeaponType} for: {botGenerationDetails.RoleLowercase} level: {botGenerationDetails.BotLevel}, skipping"
                );

                continue;
            }
            var result = botGeneratorHelper.AddItemWithChildrenToEquipmentSlot(
                botId,
                [equipmentSlot],
                weaponRootItem.Id,
                weaponRootItem.Template,
                generatedWeapon.Weapon,
                botInventory
            );

            if (result != ItemAddedResult.SUCCESS)
            {
                if (logger.IsLogEnabled(LogLevel.Debug))
                {
                    logger.Debug($"Failed to add additional weapon: {weaponRootItem.Id} to bot backpack, reason: {result.ToString()}");
                }
            }
        }
    }

    /// <summary>
    ///     Check if an item has reached its bot-specific spawn limit
    /// </summary>
    /// <param name="itemTemplate">Item we check to see if its reached spawn limit</param>
    /// <param name="botRole">Bot type</param>
    /// <param name="itemSpawnLimits"></param>
    /// <returns>true if item has reached spawn limit</returns>
    private bool ItemHasReachedSpawnLimit(
        TemplateItem? itemTemplate,
        string botRole,
        ItemSpawnLimitSettings? itemSpawnLimits,
        out MongoId? matchedLimitId
    )
    {
        matchedLimitId = null;

        // No spawn limits, skipping
        if (itemSpawnLimits is null)
        {
            return false;
        }

        // No items found in spawn limit, drop out
        // (fixed: was `GlobalLimits?.Count == 0`, which silently fell through to a
        // NullReferenceException risk below if GlobalLimits was ever actually null)
        if (itemSpawnLimits.GlobalLimits is null || itemSpawnLimits.GlobalLimits.Count == 0)
        {
            return false;
        }

        var idToCheckFor = GetMatchingIdFromSpawnLimits(itemTemplate, itemSpawnLimits.GlobalLimits);
        if (idToCheckFor is null)
        // ParentId or tplid not found in spawnLimits, not a spawn limited item, skip
        {
            return false;
        }

        matchedLimitId = idToCheckFor;

        itemSpawnLimits.CurrentLimits.TryGetValue(idToCheckFor.Value, out var currentLimitCount);
        var globalLimits = itemSpawnLimits.GlobalLimits[idToCheckFor.Value];

        if (currentLimitCount >= globalLimits)
        {
            // Defensive guard retained from the original implementation. With counts now only
            // incrementing on confirmed placement, this should be unreachable in normal operation,
            // since the pool removal above stops this id being retried within a call. Kept in case
            // CurrentLimits is ever shared/reused across calls in a way that bypasses that removal.
            if (currentLimitCount > globalLimits * 10)
            {
                if (logger.IsLogEnabled(LogLevel.Debug))
                {
                    logger.Debug(
                        serverLocalisationService.GetText(
                            "bot-item_spawn_limit_reached_skipping_item",
                            new
                            {
                                botRole,
                                itemName = itemTemplate.Name,
                                attempts = currentLimitCount,
                            }
                        )
                    );
                }

                return false;
            }

            return true;
        }

        return false;
    }

    private static void CommitSpawnLimitUsage(MongoId? matchedLimitId, ItemSpawnLimitSettings? itemSpawnLimits)
    {
        if (itemSpawnLimits is null || matchedLimitId is null)
        {
            return;
        }

        if (!itemSpawnLimits.CurrentLimits.TryAdd(matchedLimitId.Value, 1))
        {
            itemSpawnLimits.CurrentLimits[matchedLimitId.Value]++;
        }
    }

    /// <summary>
    ///     Randomise the stack size of a money object, uses different values for pmc or scavs
    /// </summary>
    /// <param name="botRole">Role bot has that has money stack</param>
    /// <param name="itemTemplate">item details from db</param>
    /// <param name="moneyItem">Money item to randomise</param>
    public void RandomiseMoneyStackSize(string botRole, TemplateItem itemTemplate, Item moneyItem)
    {
        if (
            !botConfig.CurrencyStackSize.TryGetValue(botRole, out var currencyWeights)
            || !currencyWeights.TryGetValue(moneyItem.Template, out var currencyWeight)
            || currencyWeight is not { Count: > 0 }
        )
        {
            currencyWeight = botConfig.CurrencyStackSize.GetValueOrDefault("default")?.GetValueOrDefault(moneyItem.Template);
        }

        moneyItem.AddUpd();

        moneyItem.Upd.StackObjectsCount =
            currencyWeight is { Count: > 0 } ? int.Parse(weightedRandomHelper.GetWeightedValue(currencyWeight)) : 1;
    }

    /// <summary>
    ///     Randomise the size of an ammo stack
    /// </summary>
    /// <param name="isPmc">Is ammo on a PMC bot</param>
    /// <param name="itemTemplate">item details from db</param>
    /// <param name="ammoItem">Ammo item to randomise</param>
    public void RandomiseAmmoStackSize(bool isPmc, TemplateItem itemTemplate, Item ammoItem)
    {
        var randomSize = itemHelper.GetRandomisedAmmoStackSize(itemTemplate);
        ammoItem.AddUpd();

        ammoItem.Upd.StackObjectsCount = randomSize;
    }

    /// <summary>
    ///     Get spawn limits for a specific bot type from bot.json config
    ///     If no limit found for a non pmc bot, fall back to defaults
    /// </summary>
    /// <param name="botRole">what role does the bot have</param>
    /// <returns>Dictionary of tplIds and limit</returns>
    public Dictionary<MongoId, double> GetItemSpawnLimitsForBotType(string botRole)
    {
        if (botHelper.IsBotPmc(botRole))
        {
            return botConfig.ItemSpawnLimits["pmc"];
        }

        if (botConfig.ItemSpawnLimits.ContainsKey(botRole.ToLowerInvariant()))
        {
            return botConfig.ItemSpawnLimits[botRole.ToLowerInvariant()];
        }

        logger.Warning(serverLocalisationService.GetText("bot-unable_to_find_spawn_limits_fallback_to_defaults", botRole));

        return [];
    }

    /// <summary>
    ///     Get the parentId or tplId of item inside spawnLimits object if it exists
    /// </summary>
    /// <param name="itemTemplate">item we want to look for in spawn limits</param>
    /// <param name="spawnLimits">Limits to check for item</param>
    /// <returns>id as string, otherwise undefined</returns>
    public MongoId? GetMatchingIdFromSpawnLimits(TemplateItem itemTemplate, Dictionary<MongoId, double> spawnLimits)
    {
        if (spawnLimits.ContainsKey(itemTemplate.Id))
        {
            return itemTemplate.Id;
        }

        // tplId not found in spawnLimits, check if parentId is
        if (spawnLimits.ContainsKey(itemTemplate.Parent))
        {
            return itemTemplate.Parent;
        }

        // parentId and tplId not found
        return null;
    }
}
