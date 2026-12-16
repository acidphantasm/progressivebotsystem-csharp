using System.Reflection;
using HarmonyLib;
using ProgressiveBotSystem.Helpers;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Models.Spt.Bots;

namespace ProgressiveBotSystem.Patches;

[Injectable]
public class ApplyDifficultyVariantPatch : AbstractPatch
{
    private static BotActivityHelper _botActivityHelper = null!;

    public ApplyDifficultyVariantPatch(BotActivityHelper botActivityHelper)
    {
        _botActivityHelper = botActivityHelper;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotGenerator), "ApplyDifficultyVariant");
    }

    [PatchPrefix]
    public static bool Prefix(BotGenerationDetails botGenerationDetails)
    {
        if (_botActivityHelper.GetGenerationBotGroup(botGenerationDetails.Role) is null)
        {
            return true;
        }

        botGenerationDetails.TemplateVariant = null;
        return false;
    }
}
