using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Services;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Eft.Bot;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Game;
using SPTarkov.Server.Core.Models.Eft.HttpResponse;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Services.Profile;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Routers;

[Injectable(TypePriority = OnLoadOrder.Routers + 1)]
public class StaticRouterHooks : StaticRouter
{
    private static ApbsLogger _apbsLogger = null!;
    private static JsonUtil _jsonUtil = null!;
    private static BotLogService _botLogService = null!;
    private static ProfileHelper _profileHelper = null!;
    private static ProfileActivityService _profileActivityService = null!;
    private static CustomBotLootCacheService _customBotLootCacheService = null!;
    private static RaidStateService _raidStateService = null!;

    public StaticRouterHooks(
        JsonUtil jsonUtil,
        HttpResponseUtil httpResponseUtil,
        ApbsLogger apbsLogger,
        BotLogService botLogService,
        ProfileHelper profileHelper,
        ProfileActivityService profileActivityService,
        CustomBotLootCacheService customBotLootCacheService,
        RaidStateService raidStateService
    )
        : base(jsonUtil, GetCustomRoutes())
    {
        _jsonUtil = jsonUtil;
        _apbsLogger = apbsLogger;
        _botLogService = botLogService;
        _profileHelper = profileHelper;
        _profileActivityService = profileActivityService;
        _customBotLootCacheService = customBotLootCacheService;
        _raidStateService = raidStateService;
    }

    private static void LogRaidEvent(RaidLifecycleEvent change)
    {
        _apbsLogger.Debug(RaidStateService.GetLogMessage(change));
    }

    private static List<RouteAction> GetCustomRoutes()
    {
        return
        [
            new RouteAction<GenerateBotsRequestData>(
                "/client/game/bot/generate",
                async (url, info, sessionId, output, token) =>
                {
                    if (!ModConfig.Config.Debug.EnableBotEquipmentLog)
                    {
                        return output!;
                    }
                    try
                    {
                        var outputData = _jsonUtil.Deserialize<GetBodyResponseData<IEnumerable<BotBase?>>>(output);

                        if (outputData?.Data != null)
                        {
                            // Fire and forget
                            _ = Task.Run(() => _botLogService.StartBotLogging(outputData.Data), token);
                        }
                    }
                    catch (Exception ex)
                    {
                        _apbsLogger.Error($"Failed to deserialize bots: {ex}");
                    }
                    return output!;
                }
            ),
            new RouteAction<StartLocalRaidRequestData>(
                "/client/match/local/start",
                async (url, info, sessionId, output, token) =>
                {
                    try
                    {
                        var startResponse = _jsonUtil.Deserialize<GetBodyResponseData<StartLocalRaidResponseData>>(output);
                        if (string.IsNullOrEmpty(startResponse?.Data?.ServerId))
                        {
                            return output!;
                        }

                        var profileActivityRaidData = _profileActivityService.GetProfileActivityRaidData(sessionId);

                        _raidStateService.UpdateProfile(sessionId);
                        _raidStateService.StartLocalRaid(
                            sessionId,
                            startResponse.Data.ServerId,
                            info.Location,
                            profileActivityRaidData.RaidConfiguration?.IsNightRaid ?? false,
                            startResponse.Data.Transition is { TransitionCount: > 0 } transition ? transition.TransitionRaidId : null,
                            LogRaidEvent
                        );
                    }
                    catch (Exception ex)
                    {
                        _apbsLogger.Error("Match Start Router hook failed.");
                    }
                    return output!;
                }
            ),
            new RouteAction<EndLocalRaidRequestData>(
                "/client/match/local/end",
                async (url, info, sessionId, output, token) =>
                {
                    _raidStateService.EndLocalRaid(
                        sessionId,
                        info.ServerId,
                        info.Results?.IsMapToMapTransfer() == true ? info.LocationTransit?.TransitionRaidId : null,
                        _customBotLootCacheService.ClearApbsCache,
                        LogRaidEvent
                    );

                    return output!;
                }
            ),
            new RouteAction<EmptyRequestData>(
                "/client/game/start",
                async (url, info, sessionId, output, token) =>
                {
                    try
                    {
                        var fullProfile = _profileHelper.GetFullProfile(sessionId);
                        var startResponse = _jsonUtil.Deserialize<GetBodyResponseData<GameStartResponse>>(output);
                        if (startResponse?.Data is { UtcTime: > 0 })
                        {
                            _raidStateService.ResetRaidSession(sessionId, _customBotLootCacheService.ClearApbsCache, LogRaidEvent);
                        }

                        _raidStateService.UpdateProfile(sessionId);
                        _apbsLogger.Debug($"Fresh Profile: {fullProfile.ProfileInfo.IsWiped.Value}");
                    }
                    catch (Exception ex)
                    {
                        _apbsLogger.Error("Game Start Router hook failed.");
                    }
                    return output!;
                }
            ),
            new RouteAction<EmptyRequestData>(
                "/client/profile/status",
                async (url, info, sessionId, output, token) =>
                {
                    try
                    {
                        var fullProfile = _profileHelper.GetFullProfile(sessionId);
                        _raidStateService.UpdateProfile(sessionId);
                        _apbsLogger.Debug($"Fresh Profile: {fullProfile.ProfileInfo.IsWiped.Value}");
                    }
                    catch (Exception ex)
                    {
                        _apbsLogger.Error("Profile Status hook failed.");
                    }
                    return output!;
                }
            ),
        ];
    }
}
