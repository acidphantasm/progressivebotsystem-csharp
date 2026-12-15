namespace ProgressiveBotSystem.Models;

public sealed record RaidLifecycleEvent(string Action, string PlayerSessionId, RaidSnapshot Raid, int ActivePlayers);
