using System.Collections.Concurrent;

namespace ProgressiveBotSystem.Models;

public class RaidInformation
{
    private static readonly ConcurrentDictionary<string, int> _raidLevels = new();
    private static readonly ConcurrentDictionary<string, int> _raidPrestigeLevels = new();
    private static bool _freshProfile;
    private static string? _currentSessionId;
    private static string? _raidLocation;
    private static bool _nightTime;

    public static bool FreshProfile
    {
        get { return _freshProfile; }
        set { _freshProfile = value; }
    }

    public static string? CurrentSessionId
    {
        get { return _currentSessionId; }
        set { _currentSessionId = value; }
    }

    public static string? RaidLocation
    {
        get { return _raidLocation; }
        set { _raidLocation = value; }
    }
    public static bool NightTime
    {
        get { return _nightTime; }
        set { _nightTime = value; }
    }

    public static int PlayerCount
    {
        get { return _raidLevels.Count; }
    }

    public static int CurrentRaidLevel
    {
        get { return _raidLevels.IsEmpty ? 1 : (int)Math.Round(_raidLevels.Values.Average()); }
    }

    public static int HighestPrestigeLevel
    {
        get { return _raidPrestigeLevels.IsEmpty ? 0 : _raidPrestigeLevels.Values.Max(); }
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
}
