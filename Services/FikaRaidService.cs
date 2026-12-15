using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 90013)]
public class FikaRaidService(
    RaidStateService raidStateService,
    CustomBotLootCacheService lootCacheService,
    ApbsLogger apbsLogger,
    JsonUtil jsonUtil
) : IOnLoad, IOnUpdate
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        apbsLogger.Debug("FikaRaidService.OnLoad()");
        return Task.CompletedTask;
    }

    public Task<bool> OnUpdateAsync(long secondsSinceLastRun, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (secondsSinceLastRun < 60)
        {
            return Task.FromResult(false);
        }

        raidStateService.RemoveInactiveRaids(DateTime.UtcNow.AddHours(-2), lootCacheService.ClearApbsCache, LogRaidEvent);
        return Task.FromResult(true);
    }

    public void HandleRoute(string url, FikaRaidRequestData request, MongoId sessionId, string? output)
    {
        if (string.IsNullOrEmpty(request.ServerId))
        {
            return;
        }

        try
        {
            switch (url)
            {
                case "/fika/raid/create":
                {
                    if (string.IsNullOrWhiteSpace(output))
                    {
                        return;
                    }

                    var response = jsonUtil.Deserialize<FikaRaidCreateResponse>(output);
                    var result = response?.Data ?? response;
                    if (result?.Success != true || request.ServerGuid == Guid.Empty)
                    {
                        return;
                    }

                    raidStateService.UpdateProfile(sessionId);
                    raidStateService.CreateFikaRaid(request.ServerId, request.ServerGuid, sessionId, request.IsSpectator, LogRaidEvent);
                    break;
                }

                case "/fika/raid/join":
                {
                    var playerSessionId = GetPlayerSessionId(request, sessionId);
                    if (playerSessionId is null)
                    {
                        return;
                    }

                    if (string.IsNullOrWhiteSpace(output))
                    {
                        return;
                    }

                    var response = jsonUtil.Deserialize<FikaRaidJoinResponse>(output);
                    var result = response?.Data ?? response;
                    if (result is null || result.ServerGuid == Guid.Empty)
                    {
                        return;
                    }

                    raidStateService.RememberFikaJoin(request.ServerId, result.ServerGuid, playerSessionId);
                    break;
                }

                case "/fika/update/addplayer":
                {
                    var playerSessionId = GetPlayerSessionId(request, sessionId);
                    if (playerSessionId is null)
                    {
                        return;
                    }

                    raidStateService.JoinFikaRaid(request.ServerId, playerSessionId, request.IsSpectator, LogRaidEvent);
                    break;
                }

                case "/fika/raid/leave":
                {
                    var playerSessionId = GetPlayerSessionId(request, sessionId);
                    if (playerSessionId is null)
                    {
                        return;
                    }

                    raidStateService.LeaveFikaRaid(request.ServerId, playerSessionId, lootCacheService.ClearApbsCache, LogRaidEvent);
                    break;
                }

                case "/fika/update/ping":
                    raidStateService.TouchFikaRaid(request.ServerId);
                    break;
            }
        }
        catch (Exception ex)
        {
            apbsLogger.Error($"Unable to track Fika route {url}: {ex}");
        }
    }

    private string? GetPlayerSessionId(FikaRaidRequestData request, MongoId sessionId)
    {
        return string.IsNullOrEmpty(request.ProfileId) ? null : raidStateService.GetPlayerSessionId(request.ProfileId, sessionId);
    }

    private void LogRaidEvent(RaidLifecycleEvent change)
    {
        apbsLogger.Debug(RaidStateService.GetLogMessage(change));
    }
}
