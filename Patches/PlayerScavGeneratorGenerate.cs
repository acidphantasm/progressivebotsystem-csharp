using System.Reflection;
using HarmonyLib;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Services;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils.Cloners;

// ReSharper disable InconsistentNaming

namespace ProgressiveBotSystem.Patches;

[Injectable]
public class PlayerScavGeneratorGeneratePatch : AbstractPatch
{
    private static ICloner _cloner = null!;
    private static SaveServer _saveServer = null!;
    private static CustomBotLootCacheService _customBotLootCacheService = null!;
    private static RaidStateService _raidStateService = null!;

    public PlayerScavGeneratorGeneratePatch(
        ICloner cloner,
        SaveServer saveServer,
        CustomBotLootCacheService customBotLootCacheService,
        RaidStateService raidStateService
    )
    {
        _cloner = cloner;
        _saveServer = saveServer;
        _customBotLootCacheService = customBotLootCacheService;
        _raidStateService = raidStateService;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(PlayerScavGenerator), "Generate");
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionID, out IDisposable __state)
    {
        __state = _raidStateService.BeginGeneration(sessionID, true);
    }

    [PatchPostfix]
    public static void Postfix(MongoId sessionID, ref PmcData __result)
    {
        _raidStateService.ClearCacheWhenIdle(_customBotLootCacheService.ClearApbsCache);

        if (!ModConfig.Config.PlayerScavConfig.Enable)
        {
            return;
        }

        if (!ModConfig.Config.PlayerScavConfig.UsePmcSkills)
        {
            return;
        }

        var profile = _saveServer.GetProfile(sessionID);
        var profileCharactersClone = _cloner.Clone(profile.CharacterData);

        if (profileCharactersClone is null)
        {
            return;
        }

        var pmcDataClone = _cloner.Clone(profileCharactersClone.PmcData);

        if (pmcDataClone?.Skills is null)
        {
            return;
        }

        if (__result.Skills is null)
        {
            return;
        }

        __result.Skills.Common = pmcDataClone.Skills.Common;
    }

    [PatchFinalizer]
    public static void Finalizer(IDisposable? __state)
    {
        __state?.Dispose();
    }
}
