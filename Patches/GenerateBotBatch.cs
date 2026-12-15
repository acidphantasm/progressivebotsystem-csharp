using System.Reflection;
using HarmonyLib;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Services;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Bot;

namespace ProgressiveBotSystem.Patches;

[Injectable]
public class GenerateBotBatchPatch : AbstractPatch
{
    private static RaidStateService _raidStateService = null!;
    private static ApbsLogger _apbsLogger = null!;

    public GenerateBotBatchPatch(RaidStateService raidStateService, ApbsLogger apbsLogger)
    {
        _raidStateService = raidStateService;
        _apbsLogger = apbsLogger;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotController), nameof(BotController.Generate));
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, GenerateBotsRequestData request)
    {
        if (ModConfig.Config?.Debug.EnableDebugLog != true)
        {
            return;
        }

        try
        {
            _raidStateService.UpdateProfile(sessionId);
            var raid = _raidStateService.GetSnapshot(sessionId);
            var nightTime = raid.SessionId is null ? "pending" : raid.NightTime.ToString();
            var requestedCount = request.Conditions?.Sum(condition => (long) condition.Limit) ?? 0;
            _apbsLogger.Debug(
                $"[RAID] Generation batch | Raid: {raid.RaidKey ?? "unassigned"} | Player: {sessionId} | RefLvl: {raid.Level} | Prestige: {raid.PrestigeLevel} | Map: {raid.Location ?? "pending"} | Night: {nightTime} | Requested: {requestedCount}"
            );
        }
        catch (Exception ex)
        {
            _apbsLogger.Error($"Unable to log bot generation batch for {sessionId}: {ex}");
        }
    }
}
