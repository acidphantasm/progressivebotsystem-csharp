using System.Reflection;
using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Generators;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Utils;
using ProgressiveBotSystem.Patches;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Utils;
using Path = System.IO.Path;

namespace ProgressiveBotSystem.Services;

[Injectable(TypePriority = OnLoadOrder.Preload + 1)]
public class StartUpService(
    IReadOnlyList<SptMod> installedMods,
    ModHelper modHelper,
    JsonUtil jsonUtil,
    IEnumerable<IRuntimePatch> patches,
    ModItemOwnershipService modItemOwnershipService,
    ApbsLogger apbsLogger
) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken token)
    {
        apbsLogger.Debug("StartUpService.OnLoad()");
        DeleteLegacyBotLogs();
        CheckForMods();
        modItemOwnershipService.InitializeModOwners();

        var releaseNoteGenerator = new ReleaseNoteGenerator(
            modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly()),
            new ModMetadata().SptVersion,
            jsonUtil
        );
        _ = releaseNoteGenerator.GenerateIfFirstBuildAsync();

        foreach (var patch in patches)
        {
            if (patch is CommonLibItemRegistrationPatch commonLibPatch)
            {
                commonLibPatch.EnableIfAvailable();
                continue;
            }
            patch.Enable();
        }

        return Task.CompletedTask;
    }

    private void DeleteLegacyBotLogs()
    {
        var logDirectory = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, "logs");

        var botLogTypes = new[]
        {
            LoggingFolders.Boss,
            LoggingFolders.Event,
            LoggingFolders.Pmc,
            LoggingFolders.Scav,
            LoggingFolders.Special,
            LoggingFolders.UnhandledBots,
        };

        foreach (var logType in botLogTypes)
        {
            var filePath = Path.Combine(logDirectory, $"{logType}.txt");

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
    }

    private void CheckForMods()
    {
        ModConfig.WttBackport = installedMods.Any(x => x.ModMetadata.ModGuid == "com.wtt.contentbackport");
        ModConfig.PrestigeBackport = installedMods.Any(x => x.ModMetadata.ModGuid == "wtf.archangel.contentbackportprestiges");
        ModConfig.WttPackNStrap = installedMods.Any(x => x.ModMetadata.ModGuid == "com.wtt.packnstrap");
    }
}
