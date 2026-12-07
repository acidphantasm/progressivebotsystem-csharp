using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Helpers;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton)]
public class BotGenerationTestService(
    BotTable botTable,
    BotGenerator botGenerator,
    BotHelper botHelper,
    BotActivityHelper botActivityHelper,
    ProfileHelper profileHelper,
    PmcConfig pmcConfig,
    BotLogService botLogService,
    ApbsLogger apbsLogger
)
{
    private const int BatchSize = 25;
    private readonly string _logDirectory = Path.Combine(
        Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!,
        "logs",
        "bot-tests"
    );
    private readonly SemaphoreSlim _runLock = new(1);

    public IReadOnlyList<string> GetRoles()
    {
        return botTable
            .Types.Where(bot => bot.Value is not null && !PmcBots.Roles.Contains(bot.Key))
            .Select(bot => bot.Key)
            .Concat(["pmcusec", "pmcbear"])
            .Where(role =>
                !AlwaysDisabledBots.Roles.Contains(role)
                && !EventBots.Roles.Contains(role)
                && (
                    PmcBots.Roles.Contains(role)
                    || ScavBots.Roles.Contains(role)
                    || SpecialBots.Roles.Contains(role)
                    || BossBots.Roles.Contains(role)
                    || FollowerBots.Roles.Contains(role)
                )
            )
            .OrderBy(role => role, StringComparer.Ordinal)
            .ToArray();
    }

    public IReadOnlyList<string> GetMaps()
    {
        return ModConfig.Config.GeneralConfig.MapRangeWeighting.ToDictionary().Keys.Where(map => map != "factory4_night").ToArray();
    }

    public IReadOnlyDictionary<string, string> GetProfiles()
    {
        return profileHelper
            .GetProfiles()
            .Where(profile => profile.Value.CharacterData?.PmcData?.Info?.Nickname is not null)
            .OrderBy(profile => profile.Value.CharacterData!.PmcData!.Info!.Nickname)
            .ToDictionary(profile => profile.Key.ToString(), profile => profile.Value.CharacterData!.PmcData!.Info!.Nickname!);
    }

    public IReadOnlyList<string> GetRuns()
    {
        return Directory.Exists(_logDirectory)
            ? Directory
                .EnumerateFiles(_logDirectory, "*.jsonl")
                .Select(path => Path.GetFileNameWithoutExtension(path)!)
                .OrderByDescending(id => id, StringComparer.Ordinal)
                .ToArray()
            : [];
    }

    public async Task<List<BotLogData>> ReadRunAsync(string run)
    {
        if (!GetRuns().Contains(run, StringComparer.Ordinal))
        {
            return [];
        }

        var bots = new List<BotLogData>();
        await using var stream = File.Open(
            Path.Combine(_logDirectory, run + ".jsonl"),
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite
        );
        using var reader = new StreamReader(stream);
        while (await reader.ReadLineAsync() is { } line)
        {
            try
            {
                if (JsonSerializer.Deserialize<BotLogData>(line) is { } bot)
                {
                    bots.Add(bot);
                }
            }
            catch
            {
                // ignored
            }
        }

        return bots;
    }

    public async Task<BotGenerationTestResult> GenerateAsync(
        ClaimsPrincipal user,
        IAuthorizationService authorizationService,
        string profileId,
        string map,
        bool nightRaid,
        IReadOnlyList<int> levels,
        IReadOnlyCollection<string> roles,
        int botsPerRole,
        Func<BotGenerationTestProgress, Task> reportProgress,
        CancellationToken cancellationToken
    )
    {
        if (!(await authorizationService.AuthorizeAsync(user, "Administrator")).Succeeded)
        {
            throw new UnauthorizedAccessException("Administrator access is required to generate test bots.");
        }

        if (botsPerRole is < 1 or > 500 || levels.Count is < 1 or > 10 || levels.Any(level => level is < 1 or > 100))
        {
            throw new ArgumentException("Enter 1–10 player levels from 1–100 and 1–500 bots per role.");
        }

        var availableRoles = GetRoles().ToHashSet(StringComparer.Ordinal);
        if (roles.Count == 0 || roles.Any(role => !availableRoles.Contains(role)))
        {
            throw new ArgumentException("Select at least one supported APBS bot role.");
        }

        if (!GetMaps().Contains(map, StringComparer.Ordinal))
        {
            throw new ArgumentException("Select a supported map.");
        }

        if (!GetProfiles().TryGetValue(profileId, out var playerName))
        {
            throw new ArgumentException("Select an existing SPT profile.");
        }

        if (!await _runLock.WaitAsync(0, cancellationToken))
        {
            throw new InvalidOperationException("A bot generation test is already running.");
        }

        try
        {
            var sessionId = new MongoId(profileId);
            var location = map == "factory4_day" && nightRaid ? "factory4_night" : map;
            var run = $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
            Directory.CreateDirectory(_logDirectory);
            var path = Path.Combine(_logDirectory, run + ".jsonl");
            await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            await using var writer = new StreamWriter(stream);
            var attempted = 0;
            var generated = 0;
            var skipped = 0;

            foreach (var level in levels)
            {
                foreach (var role in roles)
                {
                    for (var offset = 0; offset < botsPerRole; offset += BatchSize)
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            return new BotGenerationTestResult(run, attempted, generated, skipped, true);
                        }

                        if (!botActivityHelper.IsBotEnabled(role))
                        {
                            skipped += botsPerRole - offset;
                            await reportProgress(new BotGenerationTestProgress(attempted, generated, skipped, level, role));
                            break;
                        }

                        var count = Math.Min(BatchSize, botsPerRole - offset);
                        var bots = await Task.Run(
                            () =>
                                RaidInformation.RunBotGenerationTest(
                                    level,
                                    profileId,
                                    location,
                                    nightRaid,
                                    () => GenerateBatch(sessionId, role, playerName, level, location, nightRaid, count)
                                ),
                            cancellationToken
                        );
                        foreach (var bot in bots)
                        {
                            await writer.WriteLineAsync(JsonSerializer.Serialize(bot));
                        }

                        await writer.FlushAsync(cancellationToken);
                        attempted += count;
                        generated += bots.Count;
                        await reportProgress(new BotGenerationTestProgress(attempted, generated, skipped, level, role));
                    }
                }
            }

            return new BotGenerationTestResult(run, attempted, generated, skipped, false);
        }
        finally
        {
            _runLock.Release();
        }
    }

    private List<BotLogData> GenerateBatch(
        MongoId sessionId,
        string role,
        string playerName,
        int level,
        string location,
        bool nightRaid,
        int count
    )
    {
        var isPmc = botHelper.IsBotPmc(role);
        var details = new BotGenerationDetails
        {
            IsPmc = isPmc,
            Role = role,
            Side = isPmc ? botHelper.GetPmcSideByRole(role) : "Savage",
            BotDifficulty = "normal",
            BotCountToGenerate = count,
            PlayerLevel = level,
            PlayerName = playerName,
            Location = location,
            LocationSpecificPmcLevelOverride = pmcConfig.LocationSpecificPmcLevelOverride?.GetValueOrDefault(location.ToLowerInvariant()),
            BotRelativeLevelDeltaMax = pmcConfig.BotRelativeLevelDelta.Max,
            BotRelativeLevelDeltaMin = pmcConfig.BotRelativeLevelDelta.Min,
        };
        var bots = new List<BotLogData>(count);
        var loggedError = false;

        for (var i = 0; i < count; i++)
        {
            try
            {
                var bot = botGenerator.PrepareAndGenerateBot(sessionId, details with { });
                if (botLogService.CreateBotLogData(bot) is { } log)
                {
                    log.TestPlayerLevel = level;
                    log.TestMap = location;
                    log.TestNightRaid = nightRaid;
                    bots.Add(log);
                }
            }
            catch (Exception ex)
            {
                if (!loggedError)
                {
                    apbsLogger.Warning($"[BOT TEST] Failed to generate {role} at player level {level}. {ex.Message}");
                    loggedError = true;
                }
            }
        }

        return bots;
    }
}

public record BotGenerationTestProgress(int Attempted, int Generated, int Skipped, int PlayerLevel, string Role);

public record BotGenerationTestResult(string Run, int Attempted, int Generated, int Skipped, bool Cancelled);
