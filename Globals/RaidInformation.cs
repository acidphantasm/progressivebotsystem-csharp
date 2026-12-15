using ProgressiveBotSystem.Models;

namespace ProgressiveBotSystem.Globals;

public static class RaidInformation
{
    private static readonly AsyncLocal<RaidSnapshot?> _current = new();

    public static RaidSnapshot? CurrentSnapshot
    {
        get { return _current.Value; }
    }

    public static bool FreshProfile
    {
        get { return _current.Value?.FreshProfile ?? true; }
    }
    public static string? CurrentSessionId
    {
        get { return _current.Value?.SessionId; }
    }
    public static string? RaidLocation
    {
        get { return _current.Value?.Location; }
    }
    public static bool NightTime
    {
        get { return _current.Value?.NightTime ?? false; }
    }
    public static int PlayerCount
    {
        get { return _current.Value?.PlayerCount ?? 0; }
    }
    public static int CurrentRaidLevel
    {
        get { return _current.Value?.Level ?? 1; }
    }
    public static int HighestPrestigeLevel
    {
        get { return _current.Value?.PrestigeLevel ?? 0; }
    }

    internal static IDisposable BeginGeneration(RaidSnapshot snapshot)
    {
        var previous = _current.Value;
        _current.Value = snapshot;

        return new GenerationScope(previous);
    }

    private sealed class GenerationScope(RaidSnapshot? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _current.Value = previous;
            _disposed = true;
        }
    }
}
