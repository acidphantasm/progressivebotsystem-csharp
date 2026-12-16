using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Models;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Services.Profile;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton)]
public class RaidStateService(ProfileHelper profileHelper, ProfileActivityService profileActivityService)
{
    private readonly Dictionary<string, string> _fikaServers = new();
    private readonly Dictionary<string, (string? Location, bool NightTime)> _lastLocations = new();
    private readonly Dictionary<string, string> _pendingFikaJoins = new();
    private readonly Dictionary<string, string> _profileSessions = new();
    private readonly Dictionary<string, PlayerState> _profiles = new();
    private readonly Lock _raidLock = new();
    private readonly Dictionary<string, RaidState> _raids = new();
    private readonly Dictionary<string, string> _sessionRaids = new();

    public static string GetLogMessage(RaidLifecycleEvent change)
    {
        var raid = change.Raid;
        var nightTime = raid.SessionId is null ? "pending" : raid.NightTime.ToString();
        return $"[RAID] {change.Action} | Raid: {raid.RaidKey} | Player: {change.PlayerSessionId} | Players: {change.ActivePlayers}/{raid.PlayerCount} | AvgLvl: {raid.Level} | Map: {raid.Location ?? "pending"} | Night: {nightTime}";
    }

    public void UpdateProfile(MongoId sessionId)
    {
        var profile = profileHelper.GetFullProfile(sessionId);
        var info = profile.CharacterData?.PmcData?.Info;
        if (info is null)
        {
            return;
        }

        UpdateProfile(
            sessionId,
            info.Level ?? 1,
            info.GetPrestigeLevel(PrestigeGameModes.Pve),
            profile.ProfileInfo?.IsWiped == true,
            info.MemberCategory == MemberCategory.UnitTest,
            profile.ProfileInfo?.ProfileId.ToString(),
            profile.CharacterData?.PmcData?.Id?.ToString(),
            profile.CharacterData?.ScavData?.Id?.ToString()
        );
    }

    public string? GetPlayerSessionId(string profileId, MongoId sessionId)
    {
        UpdateProfile(sessionId);
        return GetSessionId(profileId);
    }

    public IDisposable BeginGeneration(MongoId sessionId, bool playerScav = false)
    {
        UpdateProfile(sessionId);

        if (playerScav && GetSnapshot(sessionId, true).Location is null)
        {
            var settings = profileActivityService.GetProfileActivityRaidData(sessionId).RaidConfiguration;
            RememberLocation(sessionId, settings?.Location, settings?.IsNightRaid ?? false);
        }

        var current = RaidInformation.CurrentSnapshot;
        var snapshot =
            current is { IsPlayerScav: true } && current.SessionId == sessionId.ToString() ? current : GetSnapshot(sessionId, playerScav);

        return RaidInformation.BeginGeneration(snapshot);
    }

    private void UpdateProfile(string sessionId, int level, int prestigeLevel, bool freshProfile, bool headless, params string?[] aliases)
    {
        lock (_raidLock)
        {
            var player = new PlayerState(Math.Max(1, level), prestigeLevel, freshProfile, headless);
            _profiles[sessionId] = player;
            _profileSessions[sessionId] = sessionId;

            foreach (var alias in aliases)
            {
                if (!string.IsNullOrEmpty(alias))
                {
                    _profileSessions[alias] = sessionId;
                }
            }

            if (
                _sessionRaids.TryGetValue(sessionId, out var key)
                && _raids[key].FikaServerId is null
                && _raids[key].RecordedPlayers.TryGetValue(sessionId, out var member)
            )
            {
                _raids[key].RecordedPlayers[sessionId] = (player, member.Spectator);
            }
        }
    }

    private string? GetSessionId(string profileId)
    {
        lock (_raidLock)
        {
            return _profileSessions.GetValueOrDefault(profileId);
        }
    }

    public void CreateFikaRaid(
        string serverId,
        Guid serverGuid,
        string hostSessionId,
        bool spectator,
        Action<RaidLifecycleEvent>? log = null
    )
    {
        lock (_raidLock)
        {
            var key = $"fika:{serverGuid:N}";
            if (_fikaServers.TryGetValue(serverId, out var previousKey) && previousKey != key)
            {
                var previousRaid = _raids[previousKey];
                LogRaidEvent("Ended (replaced)", previousKey, previousRaid.HostSessionId, previousRaid, log, true);
                RemoveRaid(previousKey);
            }

            var created = _raids.TryAdd(key, new RaidState(hostSessionId, serverId));
            _fikaServers[serverId] = key;
            _pendingFikaJoins.Remove(hostSessionId);

            var wasActive = _sessionRaids.GetValueOrDefault(hostSessionId) == key;
            if (AddPlayer(key, hostSessionId, spectator) && !wasActive)
            {
                _raids[key].PendingLocalStarts.Add(hostSessionId);
            }

            if (created)
            {
                LogRaidEvent("Created", key, hostSessionId, _raids[key], log);
            }
        }
    }

    public void RememberFikaJoin(string serverId, Guid serverGuid, string sessionId)
    {
        lock (_raidLock)
        {
            var key = $"fika:{serverGuid:N}";
            if (_fikaServers.GetValueOrDefault(serverId) == key)
            {
                _pendingFikaJoins[sessionId] = key;
            }
        }
    }

    public void JoinFikaRaid(string serverId, string sessionId, bool spectator, Action<RaidLifecycleEvent>? log = null)
    {
        lock (_raidLock)
        {
            if (!_fikaServers.TryGetValue(serverId, out var key) || _pendingFikaJoins.GetValueOrDefault(sessionId) != key)
            {
                return;
            }

            var raid = _raids[key];
            var wasActive = _sessionRaids.GetValueOrDefault(sessionId) == key;
            var isReturningPlayer = raid.RecordedPlayers.ContainsKey(sessionId);

            if (!AddPlayer(key, sessionId, spectator))
            {
                return;
            }

            _pendingFikaJoins.Remove(sessionId);
            raid.PendingLocalStarts.Add(sessionId);
            if (!wasActive)
            {
                LogRaidEvent(isReturningPlayer ? "Rejoined" : "Joined", key, sessionId, raid, log);
            }
        }
    }

    public void ResetRaidSession(string sessionId, Action clearCache, Action<RaidLifecycleEvent>? log = null)
    {
        lock (_raidLock)
        {
            _pendingFikaJoins.Remove(sessionId);
            if (!_sessionRaids.TryGetValue(sessionId, out var key))
            {
                return;
            }

            var raid = _raids[key];
            if (raid.FikaServerId is null)
            {
                LogRaidEvent("Ended (client restarted)", key, sessionId, raid, log, true);
                RemoveRaid(key);
                ClearCacheWhenIdle(clearCache);
            }
            else
            {
                DetachPlayer(sessionId, raid);
                LogRaidEvent("Client restarted", key, sessionId, raid, log);
            }
        }
    }

    public void StartLocalRaid(
        string sessionId,
        string localRaidId,
        string? location,
        bool nightTime,
        string? transitionRaidId,
        Action<RaidLifecycleEvent>? log = null
    )
    {
        lock (_raidLock)
        {
            if (!_profiles.ContainsKey(sessionId))
            {
                return;
            }

            var key = _sessionRaids.GetValueOrDefault(sessionId);
            var raid = key is null ? null : _raids[key];
            var isDuplicateStart = raid?.LocalRaidIds.GetValueOrDefault(sessionId) == localRaidId;
            var hasPendingFikaStart = raid?.PendingLocalStarts.Remove(sessionId) == true;
            var isTransitContinuation =
                transitionRaidId is not null && raid?.PendingTransits.GetValueOrDefault(sessionId) == transitionRaidId;
            var shouldCreateLocalRaid = !isDuplicateStart && !isTransitContinuation && !hasPendingFikaStart;

            if (key is null || raid is null || shouldCreateLocalRaid)
            {
                if (key is not null && raid is { FikaServerId: null })
                {
                    LogRaidEvent("Ended (replaced)", key, sessionId, raid, log, true);
                    RemoveRaid(key);
                }

                _pendingFikaJoins.Remove(sessionId);

                key = $"spt:{sessionId}:{localRaidId}";
                _raids.TryAdd(key, new RaidState(sessionId, null));
                AddPlayer(key, sessionId, false);
                raid = _raids[key];
            }

            raid.LocalRaidIds[sessionId] = localRaidId;
            raid.PendingTransits.Remove(sessionId);
            if (raid.HostSessionId == sessionId || !raid.Started)
            {
                raid.Location = location;
                raid.IsNightRaid = nightTime;
                raid.Started = true;
            }

            raid.LastActivity = DateTime.UtcNow;
            _lastLocations[sessionId] = (location, nightTime);

            if (isDuplicateStart)
            {
                return;
            }

            var action = raid.FikaServerId is null ? "Started" : "Context Updated";
            LogRaidEvent(action, key, sessionId, raid, log);
        }
    }

    public void EndLocalRaid(
        string sessionId,
        string? localRaidId,
        string? transitionRaidId,
        Action clearCache,
        Action<RaidLifecycleEvent>? log = null
    )
    {
        lock (_raidLock)
        {
            if (
                !_sessionRaids.TryGetValue(sessionId, out var key)
                || !_raids[key].LocalRaidIds.TryGetValue(sessionId, out var currentRaidId)
                || currentRaidId != localRaidId
            )
            {
                return;
            }

            var raid = _raids[key];
            raid.LocalRaidIds.Remove(sessionId);

            if (!string.IsNullOrEmpty(transitionRaidId))
            {
                raid.PendingTransits[sessionId] = transitionRaidId;
                raid.LastActivity = DateTime.UtcNow;
                LogRaidEvent("In transit", key, sessionId, raid, log);
            }
            else if (raid.FikaServerId is null)
            {
                LogRaidEvent("Local ended", key, sessionId, raid, log, true);
                RemoveRaid(key);
                ClearCacheWhenIdle(clearCache);
            }
            else
            {
                LogRaidEvent("Player ended", key, sessionId, raid, log);
            }
        }
    }

    public void LeaveFikaRaid(string serverId, string sessionId, Action clearCache, Action<RaidLifecycleEvent>? log = null)
    {
        lock (_raidLock)
        {
            if (!_fikaServers.TryGetValue(serverId, out var key))
            {
                return;
            }

            if (_pendingFikaJoins.GetValueOrDefault(sessionId) == key)
            {
                _pendingFikaJoins.Remove(sessionId);
            }

            var raid = _raids[key];
            if (raid.HostSessionId == sessionId)
            {
                LogRaidEvent("Ended", key, sessionId, raid, log, true);
                RemoveRaid(key);
                ClearCacheWhenIdle(clearCache);
                return;
            }

            if (_sessionRaids.GetValueOrDefault(sessionId) != key)
            {
                return;
            }

            DetachPlayer(sessionId, raid);
            LogRaidEvent("Left", key, sessionId, raid, log);
        }
    }

    public void TouchFikaRaid(string serverId)
    {
        lock (_raidLock)
        {
            if (_fikaServers.TryGetValue(serverId, out var key))
            {
                _raids[key].LastActivity = DateTime.UtcNow;
            }
        }
    }

    public void RemoveInactiveRaids(DateTime before, Action clearCache, Action<RaidLifecycleEvent>? log = null)
    {
        lock (_raidLock)
        {
            var expired = _raids
                .Where(pair => pair.Value.FikaServerId is not null && pair.Value.LastActivity < before)
                .Select(pair => pair.Key)
                .ToArray();

            foreach (var key in expired)
            {
                var raid = _raids[key];
                LogRaidEvent("Ended (inactive)", key, raid.HostSessionId, raid, log, true);
                RemoveRaid(key);
            }

            if (expired.Length > 0)
            {
                ClearCacheWhenIdle(clearCache);
            }
        }
    }

    public void ClearCacheWhenIdle(Action clearCache)
    {
        lock (_raidLock)
        {
            if (_raids.Count == 0)
            {
                clearCache();
            }
        }
    }

    private void RememberLocation(string sessionId, string? location, bool nightTime)
    {
        lock (_raidLock)
        {
            if (!string.IsNullOrEmpty(location))
            {
                _lastLocations[sessionId] = (location, nightTime);
            }
        }
    }

    public RaidSnapshot GetSnapshot(string sessionId, bool playerScav = false)
    {
        lock (_raidLock)
        {
            if (!_profiles.TryGetValue(sessionId, out var profile))
            {
                return new RaidSnapshot(null, null, 1, 0, 0, null, false, true, playerScav);
            }

            if (playerScav)
            {
                var location = _lastLocations.GetValueOrDefault(sessionId);
                return new RaidSnapshot(
                    location.Location is null ? null : sessionId,
                    null,
                    profile.Level,
                    0,
                    1,
                    location.Location,
                    location.NightTime,
                    profile.IsFreshProfile,
                    true
                );
            }

            if (!_sessionRaids.TryGetValue(sessionId, out var key))
            {
                return new RaidSnapshot(null, null, profile.Level, profile.PrestigeLevel, 0, null, false, true, false);
            }

            var raid = _raids[key];
            raid.LastActivity = DateTime.UtcNow;
            return CreateRaidSnapshot(sessionId, key, raid);
        }
    }

    private RaidSnapshot CreateRaidSnapshot(string sessionId, string key, RaidState raid)
    {
        var players = raid
            .RecordedPlayers.Values.Where(member => !member.Player.Headless && !member.Spectator)
            .Select(member => member.Player)
            .ToArray();
        var profile = _profiles.GetValueOrDefault(sessionId);

        return new RaidSnapshot(
            raid.Started ? sessionId : null,
            key,
            players.Length == 0 ? 1 : (int)Math.Round(players.Average(player => player.Level)),
            players.Length == 0 ? 0 : players.Max(player => player.PrestigeLevel),
            players.Length,
            raid.Location,
            raid.IsNightRaid,
            profile is { Headless: false, IsFreshProfile: true },
            false
        );
    }

    private void LogRaidEvent(
        string action,
        string key,
        string sessionId,
        RaidState raid,
        Action<RaidLifecycleEvent>? log,
        bool ended = false
    )
    {
        if (log is null)
        {
            return;
        }

        var activePlayers = ended
            ? 0
            : raid.RecordedPlayers.Count(pair =>
                !pair.Value.Player.Headless && !pair.Value.Spectator && _sessionRaids.GetValueOrDefault(pair.Key) == key
            );

        log(new RaidLifecycleEvent(action, sessionId, CreateRaidSnapshot(sessionId, key, raid), activePlayers));
    }

    private bool AddPlayer(string key, string sessionId, bool spectator)
    {
        if (!_profiles.TryGetValue(sessionId, out var player))
        {
            return false;
        }

        if (_sessionRaids.TryGetValue(sessionId, out var oldKey) && oldKey != key)
        {
            if (_raids[oldKey].FikaServerId is null)
            {
                RemoveRaid(oldKey);
            }
            else
            {
                DetachPlayer(sessionId, _raids[oldKey]);
            }
        }

        _sessionRaids[sessionId] = key;
        _raids[key].RecordedPlayers.TryAdd(sessionId, (player, spectator));
        _raids[key].LastActivity = DateTime.UtcNow;
        return true;
    }

    private void DetachPlayer(string sessionId, RaidState raid)
    {
        _sessionRaids.Remove(sessionId);
        raid.LocalRaidIds.Remove(sessionId);
        raid.PendingLocalStarts.Remove(sessionId);
        raid.PendingTransits.Remove(sessionId);
    }

    private void RemoveRaid(string key)
    {
        if (!_raids.Remove(key, out var raid))
        {
            return;
        }

        var raidSessionIds = _sessionRaids.Where(session => session.Value == key).Select(session => session.Key).ToArray();
        foreach (var sessionId in raidSessionIds)
        {
            _sessionRaids.Remove(sessionId);
        }

        var serverId = raid.FikaServerId;
        if (serverId is null || _fikaServers.GetValueOrDefault(serverId) != key)
        {
            return;
        }

        _fikaServers.Remove(serverId);

        var pendingSessionIds = _pendingFikaJoins.Where(join => join.Value == key).Select(join => join.Key).ToArray();
        foreach (var sessionId in pendingSessionIds)
        {
            _pendingFikaJoins.Remove(sessionId);
        }
    }

    private sealed record PlayerState(int Level, int PrestigeLevel, bool IsFreshProfile, bool Headless);

    private sealed class RaidState(string hostSessionId, string? fikaServerId)
    {
        public string HostSessionId { get; } = hostSessionId;
        public string? FikaServerId { get; } = fikaServerId;
        public Dictionary<string, (PlayerState Player, bool Spectator)> RecordedPlayers { get; } = new();
        public Dictionary<string, string> LocalRaidIds { get; } = new();
        public HashSet<string> PendingLocalStarts { get; } = [];
        public Dictionary<string, string> PendingTransits { get; } = new();
        public string? Location { get; set; }
        public bool IsNightRaid { get; set; }
        public bool Started { get; set; }
        public DateTime LastActivity { get; set; } = DateTime.UtcNow;
    }
}
