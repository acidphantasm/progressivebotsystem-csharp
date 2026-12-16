using System.Reflection;
using HarmonyLib;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using SPTarkov.Common.Extensions;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Bot;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

// ReSharper disable InconsistentNaming

namespace ProgressiveBotSystem.Patches;

[Injectable]
public class GenerateBotLevel : AbstractPatch
{
    private static GlobalTable _globalTable = null!;
    private static RandomUtil _randomUtil = null!;
    private static ProfileHelper _profileHelper = null!;
    private static TierHelper _tierHelper = null!;
    private static BotLevelPopulationHelper _populationHelper = null!;
    private static BotActivityHelper _botActivityHelper = null!;

    public GenerateBotLevel(
        GlobalTable globalTable,
        RandomUtil randomUtil,
        ProfileHelper profileHelper,
        TierHelper tierHelper,
        BotLevelPopulationHelper populationHelper,
        BotActivityHelper botActivityHelper
    )
    {
        _globalTable = globalTable;
        _randomUtil = randomUtil;
        _profileHelper = profileHelper;
        _tierHelper = tierHelper;
        _populationHelper = populationHelper;
        _botActivityHelper = botActivityHelper;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotLevelGenerator), nameof(BotLevelGenerator.GenerateBotLevel));
    }

    [PatchPrefix]
    public static bool Prefix(ref RandomisedBotLevelResult __result, BotGenerationDetails botGenerationDetails, BotBase bot)
    {
        if (_botActivityHelper.GetGenerationBotGroup(botGenerationDetails.Role) is null)
        {
            return true;
        }

        if (botGenerationDetails.IsPlayerScav)
        {
            var scavLevel = RaidInformation.CurrentRaidLevel;
            var scavExp = _profileHelper.GetExperience(scavLevel);
            bot.Info!.AddToExtensionData("Tier", _tierHelper.GetTierByLevel(scavLevel));
            botGenerationDetails.AddToExtensionData("Tier", _tierHelper.GetTierByLevel(scavLevel));
            bot.Info!.PrestigeLevel = 0;
            __result = new RandomisedBotLevelResult { Exp = scavExp, Level = scavLevel };
            return false;
        }

        var expTable = _globalTable.Configuration.Exp.Level.ExperienceTable;
        var levelDetails = new MinMax<int>(1, expTable.Length);
        var selection = _populationHelper.GenerateLevel(botGenerationDetails, levelDetails, expTable.Length);
        var level = selection.Level;
        var rollover =
            ModConfig.Config.PmcBots.AdditionalOptions.EnablePrestiging
            && ModConfig.Config.PmcBots.AdditionalOptions.EnablePrestigeLevelRollover;

        bot.Info!.PrestigeLevel = rollover ? selection.PrestigeLevel : SetBotPrestigeInfo(level, botGenerationDetails);
        bot.Info.AddToExtensionData("Tier", _tierHelper.GetTierByLevel(level));
        bot.Info.AddToExtensionData("PrestigeLevelData", bot.Info.PrestigeLevel);
        botGenerationDetails.AddToExtensionData("Tier", _tierHelper.GetTierByLevel(level));
        botGenerationDetails.AddToExtensionData("PrestigeLevelData", bot.Info.PrestigeLevel);

        var baseExp = expTable.Take(level).Sum(entry => entry.Experience);
        var fractionalExp = level < expTable.Length ? _randomUtil.GetInt(0, expTable[level].Experience - 1) : 0;

        __result = new RandomisedBotLevelResult { Exp = baseExp + fractionalExp, Level = level };
        return false;
    }

    private static int SetBotPrestigeInfo(int level, BotGenerationDetails botGenerationDetails)
    {
        if (!ModConfig.Config.PmcBots.AdditionalOptions.EnablePrestiging)
        {
            return 0;
        }
        if (!botGenerationDetails.IsPmc)
        {
            return 0;
        }

        var playerLevel = botGenerationDetails.PlayerLevel ?? 1;
        var isPlayerPrestiged = RaidInformation.HighestPrestigeLevel != 0;
        var playerPrestigeLevel = RaidInformation.HighestPrestigeLevel;
        var minPlayerLevelForBotsToPrestige = 61;
        var maxPrestige = ModConfig.PrestigeBackport ? 6 : 4;

        var botCanPrestige =
            playerLevel >= minPlayerLevelForBotsToPrestige || playerLevel >= level - 15 && isPlayerPrestiged || isPlayerPrestiged;

        if (botCanPrestige)
        {
            var botPrestigeLevel = 0;
            var hasBotTriedAlready = false;
            if (playerLevel >= level - 15 && isPlayerPrestiged)
            {
                botPrestigeLevel =
                    playerPrestigeLevel >= maxPrestige ? _randomUtil.GetInt(0, maxPrestige) : _randomUtil.GetInt(0, playerPrestigeLevel);
                hasBotTriedAlready = true;
            }

            if (level <= 20 - Math.Abs(playerLevel - 79))
            {
                botPrestigeLevel =
                    playerPrestigeLevel >= maxPrestige
                        ? _randomUtil.GetInt(0, maxPrestige)
                        : _randomUtil.GetInt(botPrestigeLevel, Math.Min(playerPrestigeLevel + 1, 4));
                hasBotTriedAlready = true;
            }

            if (isPlayerPrestiged && !hasBotTriedAlready)
            {
                botPrestigeLevel = _randomUtil.GetInt(0, Math.Max(playerPrestigeLevel - 1, 0));
            }

            return botPrestigeLevel;
        }

        return 0;
    }
}
