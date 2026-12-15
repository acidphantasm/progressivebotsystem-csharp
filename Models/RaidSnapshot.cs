namespace ProgressiveBotSystem.Models;

public sealed record RaidSnapshot(
    string? SessionId,
    string? RaidKey,
    int Level,
    int PrestigeLevel,
    int PlayerCount,
    string? Location,
    bool NightTime,
    bool FreshProfile,
    bool IsPlayerScav
);
