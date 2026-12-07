using System.Collections.Concurrent;

namespace ProgressiveBotSystem.Models;

public class RaidInformation
{
    private static readonly ConcurrentDictionary<string, int> _raidLevels = new();
    private static readonly ConcurrentDictionary<string, int> _raidPrestigeLevels = new();
    private static readonly AsyncLocal<BotGenerationTestContext?> _testContext = new();
    private static bool _freshProfile;
    private static string? _currentSessionId;
    private static string? _raidLocation;
    private static bool _nightTime;

    public static bool FreshProfile
    {
        get { return _testContext.Value is null && _freshProfile; }
        set { _freshProfile = value; }
    }

    public static string? CurrentSessionId
    {
        get { return _testContext.Value?.SessionId ?? _currentSessionId; }
        set { _currentSessionId = value; }
    }

    public static string? RaidLocation
    {
        get { return _testContext.Value?.Location ?? _raidLocation; }
        set { _raidLocation = value; }
    }
    public static bool NightTime
    {
        get { return _testContext.Value?.NightTime ?? _nightTime; }
        set { _nightTime = value; }
    }

    public static int PlayerCount
    {
        get { return _testContext.Value is null ? _raidLevels.Count : 1; }
    }

    public static int CurrentRaidLevel
    {
        get { return _testContext.Value?.Level ?? (_raidLevels.IsEmpty ? 1 : (int)Math.Round(_raidLevels.Values.Average())); }
    }

    public static int HighestPrestigeLevel
    {
        get { return _testContext.Value is not null || _raidPrestigeLevels.IsEmpty ? 0 : _raidPrestigeLevels.Values.Max(); }
    }

    internal static T RunBotGenerationTest<T>(int level, string sessionId, string location, bool nightTime, Func<T> generate)
    {
        var previous = _testContext.Value;
        _testContext.Value = new BotGenerationTestContext(level, sessionId, location, nightTime);
        try
        {
            return generate();
        }
        finally
        {
            _testContext.Value = previous;
        }
    }

    public static void AddOrUpdatePlayerLevel(string sessionId, int level)
    {
        _raidLevels[sessionId] = level;
    }

    public static void AddOrUpdatePlayerPrestige(string sessionId, int prestigeLevel)
    {
        _raidPrestigeLevels[sessionId] = prestigeLevel;
    }

    public static void ClearRaidLevels()
    {
        _raidLevels.Clear();
        _raidPrestigeLevels.Clear();
    }

    private record BotGenerationTestContext(int Level, string SessionId, string Location, bool NightTime);
}
