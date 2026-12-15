using System.Reflection;
using HarmonyLib;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Services;
using SPTarkov.Common.Extensions;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Bots;

namespace ProgressiveBotSystem.Patches;

[Injectable]
public class GenerateBotPatch : AbstractPatch
{
    private static RaidStateService _raidStateService = null!;

    public GenerateBotPatch(RaidStateService raidStateService)
    {
        _raidStateService = raidStateService;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotGenerator), "GenerateBot");
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, BotGenerationDetails botGenerationDetails, out IDisposable __state)
    {
        __state = _raidStateService.BeginGeneration(sessionId, botGenerationDetails.IsPlayerScav);
        if (RaidInformation.CurrentSessionId is not null && !RaidInformation.FreshProfile)
        {
            botGenerationDetails.PlayerLevel = RaidInformation.CurrentRaidLevel;
        }
    }

    [PatchPostfix]
    public static void Postfix(BotBase bot, BotGenerationDetails botGenerationDetails)
    {
        if (ModConfig.Config?.Debug.EnableBotEquipmentLog == true && RaidInformation.CurrentSnapshot is {} raid)
        {
            bot.Info?.AddToExtensionData(BotRaidLogContext.ExtensionKey, new BotRaidLogContext(raid.RaidKey, raid.Location, raid.Level));
        }

        // Fix the BotInfo tier from any poverty changes inside the patched GenerateInventory
        if (botGenerationDetails.ExtensionData != null && botGenerationDetails.ExtensionData.TryGetValue("Tier", out var tierValue))
        {
            bot.Info?.ExtensionData?["Tier"] = tierValue;
        }
    }

    [PatchFinalizer]
    public static void Finalizer(IDisposable? __state)
    {
        __state?.Dispose();
    }
}
