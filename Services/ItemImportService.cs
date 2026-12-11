using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 69)]
public class ItemImportService(
    ItemImportRunner runner,
    DataLoader dataLoader,
    ApbsLogger apbsLogger,
    ConfigBaselineService configBaselineService,
    TemplateTable templateTable,
    ItemImportHelper itemImportHelper
) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        apbsLogger.Debug("ItemImportService.OnLoad()");
        configBaselineService.CaptureImportBaseline(templateTable.Items.Values.Where(item => itemImportHelper.IsPackNStrapBelt(item.Id)));
        var context = new ImportRunContext(ModConfig.Config, ModConfig.Blacklist, dataLoader.AllTierDataClean, dataLoader.AllTierDataDirty);
        return runner.RunAsync(context, cancellationToken);
    }
}
