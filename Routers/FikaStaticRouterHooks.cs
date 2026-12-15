using Microsoft.Extensions.DependencyInjection.Extensions;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Services;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Routers;

public class FikaStaticRouterHooks(JsonUtil jsonUtil, FikaRaidService fikaRaidService, IReadOnlyList<SptMod> installedMods)
    : StaticRouter(jsonUtil, GetRoutes(fikaRaidService, installedMods)),
        IOnDIConstruct
{
    public static Task OnDIConstructAsync(IServiceCollection services, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // TODO: Remove this whenever Fika gets ordered routes.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<StaticRouter, FikaStaticRouterHooks>());
        return Task.CompletedTask;
    }

    private static List<RouteAction> GetRoutes(FikaRaidService fikaRaidService, IReadOnlyList<SptMod> installedMods)
    {
        if (installedMods.All(mod => mod.ModMetadata.ModGuid != "Fika"))
        {
            return [];
        }

        string[] routes = ["/fika/raid/create", "/fika/raid/join", "/fika/update/addplayer", "/fika/raid/leave", "/fika/update/ping"];
        return
        [
            .. routes.Select(
                RouteAction (url) =>
                    new RouteAction<FikaRaidRequestData>(
                        url,
                        (route, info, sessionId, output, token) =>
                        {
                            fikaRaidService.HandleRoute(route, info, sessionId, output);
                            return ValueTask.FromResult(output!);
                        }
                    )
            ),
        ];
    }
}
