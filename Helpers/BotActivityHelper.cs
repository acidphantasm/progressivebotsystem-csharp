namespace ProgressiveBotSystem.Helpers;

using Constants;
using Globals;
using Models;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using Utils;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.Preload + 20)]
public class BotActivityHelper(ApbsLogger apbsLogger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        apbsLogger.Debug("BotActivityHelper.OnLoad()");
        return Task.CompletedTask;
    }

    public bool IsBotEnabled(string botType)
    {
        return GetEnabledBotGroup(botType) != null;
    }

    public BotRoleGroup? GetGenerationBotGroup(string botType)
    {
        if (RaidInformation.FreshProfile || RaidInformation.CurrentSessionId is null)
        {
            return null;
        }

        return GetEnabledBotGroup(botType);
    }

    public BotRoleGroup? GetEnabledBotGroup(string botType)
    {
        botType = botType.ToLowerInvariant();

        if (AlwaysDisabledBots.Roles.Contains(botType) || EventBots.Roles.Contains(botType))
        {
            return null;
        }

        return botType switch
        {
            _ when BossBots.Roles.Contains(botType) => ModConfig.Config.BossBots.Enable ? BotRoleGroup.Boss : null,
            _ when FollowerBots.Roles.Contains(botType) => ModConfig.Config.FollowerBots.Enable ? BotRoleGroup.Follower : null,
            _ when PmcBots.Roles.Contains(botType) => ModConfig.Config.PmcBots.Enable ? BotRoleGroup.Pmc : null,
            _ when ScavBots.Roles.Contains(botType) => ModConfig.Config.ScavBots.Enable ? BotRoleGroup.Scav : null,
            _ when SpecialBots.Roles.Contains(botType) => ModConfig.Config.SpecialBots.Enable ? BotRoleGroup.Special : null,
            _ => null,
        };
    }
}
