using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Utils;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 69)]
public class ItemImportService(ItemImportRunner runner, DataLoader dataLoader, ApbsLogger apbsLogger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        apbsLogger.Debug("ItemImportService.OnLoad()");
        var context = new ImportRunContext(ModConfig.Config, ModConfig.Blacklist, dataLoader.AllTierDataClean, dataLoader.AllTierDataDirty);
        return runner.RunAsync(context, cancellationToken);
    }
}
