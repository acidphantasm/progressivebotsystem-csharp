using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton)]
public class BotLogService(ApbsLogger apbsLogger, BotLogHelper botLogHelper, BotActivityHelper botActivityHelper)
{
    public void StartBotLogging(IEnumerable<BotBase?> botData)
    {
        try
        {
            foreach (var bot in botData)
            {
                if (CreateBotLogData(bot) is { } botLogData)
                {
                    WriteBotLog(botLogData);
                }
            }
        }
        catch (Exception ex)
        {
            apbsLogger.Warning($"[BotLogService] Failed logging due to an exception. This is non-critical. {ex.Message}");
        }
    }

    internal BotLogData? CreateBotLogData(BotBase? bot)
    {
        if (bot?.Info?.Settings?.Role is not { } role || role == "Unknown")
        {
            return null;
        }

        var isApbsBot = botActivityHelper.IsBotEnabled(role);
        var botLogData = botLogHelper.GetBotDetails(bot, isApbsBot);
        botLogData.BotType = GetBotType(botLogData.Role);
        botLogData.IsApbsBot = isApbsBot;
        return botLogData;
    }

    private BotLogType GetBotType(string role)
    {
        role = role.ToLowerInvariant();

        if (ScavBots.Roles.Contains(role))
        {
            return BotLogType.Scav;
        }

        if (BossBots.Roles.Contains(role) || FollowerBots.Roles.Contains(role))
        {
            return BotLogType.Boss;
        }

        if (SpecialBots.Roles.Contains(role))
        {
            return BotLogType.Special;
        }

        if (PmcBots.Roles.Contains(role))
        {
            return BotLogType.Pmc;
        }

        if (EventBots.Roles.Contains(role))
        {
            return BotLogType.Event;
        }

        return BotLogType.Unhandled;
    }

    private void WriteBotLog(BotLogData botLogData)
    {
        var logFolder = botLogData.BotType switch
        {
            BotLogType.Scav => LoggingFolders.Scav,
            BotLogType.Boss => LoggingFolders.Boss,
            BotLogType.Special => LoggingFolders.Special,
            BotLogType.Pmc => LoggingFolders.Pmc,
            BotLogType.Event => LoggingFolders.Event,
            _ => LoggingFolders.UnhandledBots,
        };

        apbsLogger.Bot(logFolder, botLogData);
    }
}
