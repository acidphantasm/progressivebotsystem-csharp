using System.Reflection;
using HarmonyLib;
using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Exceptions.Helpers;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Patches;

[Injectable]
public class GetRandomizedMaxArmorDurabilityPatch : AbstractPatch
{
    private static BotActivityHelper _botActivityHelper = null!;
    private static RandomUtil _randomUtil = null!;
    private static BotConfig _botConfig = null!;
    private static ISptLogger<DurabilityLimitsHelper> _logger = null!;

    public GetRandomizedMaxArmorDurabilityPatch(
        BotActivityHelper botActivityHelper,
        RandomUtil randomUtil,
        BotConfig botConfig,
        ISptLogger<DurabilityLimitsHelper> logger
    )
    {
        _botActivityHelper = botActivityHelper;
        _randomUtil = randomUtil;
        _botConfig = botConfig;
        _logger = logger;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(DurabilityLimitsHelper), nameof(DurabilityLimitsHelper.GetRandomizedMaxArmorDurability));
    }

    [PatchPrefix]
    public static bool Prefix(ref double __result, TemplateItem? itemTemplate, string? botRole = null)
    {
        if (
            RaidInformation.FreshProfile
            || RaidInformation.CurrentSessionId is null
            || botRole is null
            || !_botActivityHelper.IsBotEnabled(botRole)
        )
        {
            return true;
        }
        if (ScavBots.Roles.Contains(botRole) && !ModConfig.Config.ScavBots.ArmourDurability.Enable)
        {
            return true;
        }
        if (BossBots.Roles.Contains(botRole) && !ModConfig.Config.BossBots.ArmourDurability.Enable)
        {
            return true;
        }
        if (FollowerBots.Roles.Contains(botRole) && !ModConfig.Config.FollowerBots.ArmourDurability.Enable)
        {
            return true;
        }
        if (SpecialBots.Roles.Contains(botRole) && !ModConfig.Config.SpecialBots.ArmourDurability.Enable)
        {
            return true;
        }
        if (PmcBots.Roles.Contains(botRole) && !ModConfig.Config.PmcBots.ArmourDurability.Enable)
        {
            return true;
        }

        var itemMaxDurability = itemTemplate?.Properties?.MaxDurability;
        if (!itemMaxDurability.HasValue)
        {
            const string message = "Item max durability amount is null when trying to get max armor durability";
            _logger.Error(message);
            throw new DurabilityHelperException(message);
        }

        __result = GenerateMaxArmorDurability(botRole, itemMaxDurability.Value);
        return false;
    }

    private static double GenerateMaxArmorDurability(string botRole, double itemMaxDurability)
    {
        (int? min, int? max)? range = null;

        if (_botConfig.Durability.BotDurabilities.TryGetValue(botRole, out var durability))
        {
            range = (durability.Armor.LowestMaxPercent, durability.Armor.HighestMaxPercent);
        }
        else if (FollowerBots.Roles.Contains(botRole))
        {
            var armor = _botConfig.Durability.BotDurabilities["follower"].Armor;
            range = (armor.LowestMaxPercent, armor.HighestMaxPercent);
        }
        else if (BossBots.Roles.Contains(botRole))
        {
            var armor = _botConfig.Durability.BotDurabilities["boss"].Armor;
            range = (armor.LowestMaxPercent, armor.HighestMaxPercent);
        }
        else if (PmcBots.Roles.Contains(botRole))
        {
            var armor = _botConfig.Durability.Pmc.Armor;
            range = (armor.LowestMaxPercent, armor.HighestMaxPercent);
        }

        if (range is null)
        {
            _logger.Error($"[ARMOUR DURABILITY] {botRole} <- REPORT THIS PLEASE | Defaulting to 90 - 100 Durability");
            range = (90, 100);
        }

        var (min, max) = range.Value;
        var multiplier = _randomUtil.GetDouble(min ?? 90, max ?? 100);
        return itemMaxDurability * (multiplier / 100.0);
    }
}
