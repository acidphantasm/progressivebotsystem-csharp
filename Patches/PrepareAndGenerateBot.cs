using System.Reflection;
using HarmonyLib;
using ProgressiveBotSystem.Services;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Bots;

namespace ProgressiveBotSystem.Patches;

[Injectable]
public class PrepareAndGenerateBotPatch : AbstractPatch
{
    private static RaidStateService _raidStateService = null!;

    public PrepareAndGenerateBotPatch(RaidStateService raidStateService)
    {
        _raidStateService = raidStateService;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotGenerator), nameof(BotGenerator.PrepareAndGenerateBot));
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, BotGenerationDetails botGenerationDetails, out IDisposable __state)
    {
        // Establish ownership before SPT applies a difficulty-specific stuff
        __state = _raidStateService.BeginGeneration(sessionId, botGenerationDetails.IsPlayerScav);
    }

    [PatchFinalizer]
    public static void Finalizer(IDisposable? __state)
    {
        __state?.Dispose();
    }
}
