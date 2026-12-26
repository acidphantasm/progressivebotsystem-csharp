using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Helpers;

[Injectable(InjectionType.Singleton)]
public class BotLevelPopulationHelper(TierHelper tierHelper, RandomUtil randomUtil)
{
    private const double HigherProgressChance = .1;
    private const double NewcomerChance = .023;
    private const int CacheLimit = 16;
    private readonly Lock _cacheLock = new();
    private readonly Queue<string> _cacheOrder = new();
    private readonly Dictionary<string, PopulationDistribution> _distributions = new();

    public BotLevelSelection GenerateLevel(BotGenerationDetails details, MinMax<int> templateBounds, int expTableLength)
    {
        var distribution = GetDistribution(details, templateBounds, expTableLength);
        var roll = randomUtil.GetSecureRandomNumber();

        var low = 0;
        var high = distribution.ProgressionIndices.Length - 1;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (roll < distribution.CumulativeProbabilities[middle])
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        var progress = distribution.ProgressionIndices[low];
        return new BotLevelSelection(progress % expTableLength + 1, progress / expTableLength);
    }

    private PopulationDistribution GetDistribution(BotGenerationDetails details, MinMax<int> templateBounds, int expTableLength)
    {
        var config = ModConfig.Config;
        var playerLevel = Math.Clamp(RaidInformation.CurrentRaidLevel, 1, expTableLength);
        var allowPrestigeRollover =
            details.IsPmc
            && config.PmcBots.AdditionalOptions.EnablePrestiging
            && config.PmcBots.AdditionalOptions.EnablePrestigeLevelRollover;

        var maxPrestige = allowPrestigeRollover
            ? ModConfig.PrestigeBackport
                ? 6
                : 4
            : 0;
        var playerPrestige = Math.Clamp(RaidInformation.HighestPrestigeLevel, 0, maxPrestige);

        var levelOverride =
            !details.IsPmc || config.PmcBots.AdditionalOptions.UseGroundZeroSplit ? details.LocationSpecificPmcLevelOverride : null;

        var minLevel = Math.Max(1, Math.Max(templateBounds.Min, levelOverride?.Min ?? 1));
        var maxLevel = Math.Min(expTableLength, Math.Min(templateBounds.Max, levelOverride?.Max ?? expTableLength));

        var useScavLevelSettings = !details.IsPmc && (details.Role.Contains("assault") || details.Role.Contains("marksman"));
        return GetLevelDistribution(
            playerLevel,
            playerPrestige,
            maxPrestige,
            minLevel,
            maxLevel,
            expTableLength,
            useScavLevelSettings,
            true
        );
    }

    public double[] GetExpectedCounts(int playerLevel, int levelCount, bool scav, bool custom)
    {
        var distribution = GetLevelDistribution(playerLevel, 0, 0, 1, levelCount, levelCount, scav, custom);
        var counts = new double[levelCount];
        var previous = 0d;
        for (var index = 0; index < distribution.ProgressionIndices.Length; index++)
        {
            var cumulative = distribution.CumulativeProbabilities[index];
            counts[distribution.ProgressionIndices[index]] = 1000 * (cumulative - previous);
            previous = cumulative;
        }
        return counts;
    }

    private PopulationDistribution GetLevelDistribution(
        int playerLevel,
        int playerPrestige,
        int maxPrestige,
        int minLevel,
        int maxLevel,
        int expTableLength,
        bool useScavLevelSettings,
        bool custom
    )
    {
        var config = ModConfig.Config;
        var playerProgress = playerPrestige * expTableLength + playerLevel - 1;
        var minAllowedProgression = 0;
        var maxAllowedProgression = (maxPrestige + 1) * expTableLength - 1;
        var maxSupportedProgression = maxAllowedProgression;

        var playerTier = tierHelper.GetTierInfo(playerLevel);
        var useWeightedLevels = config.LevelPickingMode == BotLevelPickingMode.Weighted;
        var defaultWeights = TierDefaults.WeightDefaults[playerTier.Tier - 1];
        var defaultPreferences = tierHelper
            .Tiers.Select(tier => new TierPreference(
                tier.PlayerMinLevel,
                Math.Min(tier.PlayerMaxLevel, expTableLength),
                defaultWeights[tier.Tier - 1]
            ))
            .Where(tier => tier.Min <= tier.Max)
            .ToArray();

        var customWeights = useScavLevelSettings ? config.CustomScavLevelWeights : config.CustomLevelWeights;
        var exactShares = custom && useWeightedLevels && customWeights.Enable;
        var preferences = exactShares
            ? tierHelper
                .Tiers.Select(tier => new TierPreference(
                    tier.PlayerMinLevel,
                    Math.Min(tier.PlayerMaxLevel, expTableLength),
                    customWeights[playerTier.Tier].FirstOrDefault(weight => weight.Tier == tier.Tier)?.Weight ?? 0
                ))
                .Where(tier => tier.Min <= tier.Max)
                .ToArray()
            : defaultPreferences;

        var defaultMinProgression = minAllowedProgression;
        var defaultMaxProgression = maxAllowedProgression;

        var broadShare = exactShares ? Math.Clamp(customWeights.BroadSharePercent, 0, 100) / 100d : 0d;
        var taper = exactShares ? customWeights.BroadTaper : LevelTaper.Linear;
        var chanceToExceed = HigherProgressChance;

        if (!useWeightedLevels || exactShares)
        {
            var defaultDeltas = (useScavLevelSettings ? TierDefaults.ScavDeltaDefaults : TierDefaults.PmcDeltaDefaults)[
                playerTier.Tier - 1
            ];
            defaultMinProgression = Math.Max(0, playerProgress - defaultDeltas.Min);
            defaultMaxProgression = Math.Min(maxSupportedProgression, playerProgress + defaultDeltas.Max);

            var customDeltas = useScavLevelSettings ? config.CustomScavLevelDeltas : config.CustomLevelDeltas;
            if (!exactShares)
            {
                if (custom && customDeltas.Enable)
                {
                    taper = customDeltas.BroadTaper;
                    chanceToExceed = Math.Clamp(customDeltas.ChanceToExceedPercent, 0, 100) / 100d;
                }
                var activeDeltas = custom && customDeltas.Enable ? customDeltas[playerTier.Tier] : defaultDeltas;
                minAllowedProgression = Math.Max(0, playerProgress - activeDeltas.Min);
                maxAllowedProgression = Math.Min(maxSupportedProgression, playerProgress + activeDeltas.Max);

                var lowerChange = Math.Abs(activeDeltas.Min - defaultDeltas.Min) / (double)Math.Max(1, defaultDeltas.Min);
                var upperChange = Math.Abs(activeDeltas.Max - defaultDeltas.Max) / (double)Math.Max(1, 79 - defaultDeltas.Max);
                broadShare = Math.Clamp(customDeltas.BroadSharePercent, 0, 100) / 100d * Math.Min(1, Math.Max(lowerChange, upperChange));
            }
        }

        var preferenceKey = useWeightedLevels
            ? string.Join(';', preferences.Select(tier => $"{tier.Min},{tier.Max},{tier.Weight}"))
            : string.Empty;
        var defaultPreferenceKey = useWeightedLevels
            ? string.Join(';', defaultPreferences.Select(tier => $"{tier.Min},{tier.Max},{tier.Weight}"))
            : string.Empty;
        var cacheKey =
            $"{playerProgress}|{expTableLength}|{maxSupportedProgression}|{minAllowedProgression}|{maxAllowedProgression}|{defaultMinProgression}|{defaultMaxProgression}|{minLevel}|{maxLevel}|{useWeightedLevels}|{exactShares}|{broadShare:R}|{taper}|{chanceToExceed:R}|{preferenceKey}|{defaultPreferenceKey}";

        lock (_cacheLock)
        {
            if (_distributions.TryGetValue(cacheKey, out var cachedDistribution))
            {
                return cachedDistribution;
            }

            var allowedCandidates = GetCandidates(
                minAllowedProgression,
                maxAllowedProgression,
                minLevel,
                maxLevel,
                preferences,
                expTableLength,
                useWeightedLevels && !exactShares,
                maxPrestige > 0
            );
            if (allowedCandidates.ProgressionIndices.Length == 0)
            {
                throw new InvalidOperationException(
                    $"No permitted bot levels for '{(useScavLevelSettings ? "scav" : "bot")}' at level {playerLevel}, prestige {playerPrestige}. Check level preferences, delta bounds and map limits."
                );
            }

            var defaultCandidates = GetCandidates(
                defaultMinProgression,
                defaultMaxProgression,
                minLevel,
                maxLevel,
                defaultPreferences,
                expTableLength,
                useWeightedLevels && !exactShares,
                maxPrestige > 0
            );

            if (defaultCandidates.ProgressionIndices.Length == 0)
            {
                defaultCandidates = GetCandidates(
                    0,
                    maxSupportedProgression,
                    minLevel,
                    maxLevel,
                    defaultPreferences,
                    expTableLength,
                    useWeightedLevels && !exactShares,
                    maxPrestige > 0
                );
            }

            var distribution = BuildDistribution(
                defaultCandidates.ProgressionIndices,
                defaultCandidates.LogPreferences,
                allowedCandidates.ProgressionIndices,
                allowedCandidates.LogPreferences,
                playerProgress,
                maxSupportedProgression,
                expTableLength,
                useWeightedLevels && !exactShares,
                broadShare,
                taper,
                chanceToExceed,
                exactShares ? preferences : null
            );

            if (_distributions.Count >= CacheLimit)
            {
                _distributions.Remove(_cacheOrder.Dequeue());
            }

            _distributions.Add(cacheKey, distribution);
            _cacheOrder.Enqueue(cacheKey);
            return distribution;
        }
    }

    private static (int[] ProgressionIndices, double[] LogPreferences) GetCandidates(
        int minimum,
        int maximum,
        int minLevel,
        int maxLevel,
        TierPreference[] preferences,
        int expTableLength,
        bool weighted,
        bool cyclic
    )
    {
        var progress = new List<int>();
        var logPreferences = new List<double>();

        for (var position = minimum; position <= maximum; position++)
        {
            var level = position % expTableLength + 1;
            if (level < minLevel || level > maxLevel)
            {
                continue;
            }

            var preference = weighted ? GetLogPreference(level, preferences, expTableLength, cyclic) : 0;
            if (!double.IsNegativeInfinity(preference))
            {
                progress.Add(position);
                logPreferences.Add(preference);
            }
        }

        return (progress.ToArray(), logPreferences.ToArray());
    }

    private static double GetLogPreference(int level, TierPreference[] tiers, int expTableLength, bool cyclic)
    {
        var tierIndex = Array.FindIndex(tiers, tier => level >= tier.Min && level <= tier.Max);
        if (tierIndex < 0 || tiers[tierIndex].Weight <= 0)
        {
            return double.NegativeInfinity;
        }

        var tier = tiers[tierIndex];
        var tierCenterLevel = (tier.Min + tier.Max) / 2d;
        var logPreference = Math.Log(tier.Weight);
        var neighborTierIndex = level < tierCenterLevel ? tierIndex - 1 : tierIndex + 1;
        var cycleOffset = 0;
        if (cyclic && neighborTierIndex < 0)
        {
            neighborTierIndex = tiers.Length - 1;
            cycleOffset = -expTableLength;
        }
        else if (cyclic && neighborTierIndex >= tiers.Length)
        {
            neighborTierIndex = 0;
            cycleOffset = expTableLength;
        }
        if (
            neighborTierIndex >= 0
            && neighborTierIndex < tiers.Length
            && neighborTierIndex != tierIndex
            && tiers[neighborTierIndex].Weight > 0
        )
        {
            var neighborTier = tiers[neighborTierIndex];
            var neighborCenterLevel = (neighborTier.Min + neighborTier.Max) / 2d + cycleOffset;

            var blendAmount = Math.Clamp((level - tierCenterLevel) / (neighborCenterLevel - tierCenterLevel), 0, 1);
            blendAmount = blendAmount * blendAmount * (3 - 2 * blendAmount);

            var neighborLogPreference = Math.Log(neighborTier.Weight);
            logPreference += (neighborLogPreference - logPreference) * blendAmount;
        }

        return logPreference;
    }

    private static PopulationDistribution BuildDistribution(
        int[] defaultProgression,
        double[] defaultLogPreferences,
        int[] allowedProgression,
        double[] allowedLogPreferences,
        int playerProgress,
        int maxSupportedProgression,
        int expTableLength,
        bool weighted,
        double broadShare,
        LevelTaper taper,
        double chanceToExceed,
        TierPreference[]? exactTiers
    )
    {
        var defaultProgressionSpan = defaultProgression[^1] - defaultProgression[0] + 1;
        var lowerSideSpread = weighted
            ? Math.Max(5, (playerProgress + 1) * .24)
            : Math.Min(Math.Max(4, (playerProgress + 1) * .18), Math.Max(1, defaultProgressionSpan / 3d));

        var upperSideSpread = weighted
            ? Math.Max(3.5, (playerProgress + 1) * .08)
            : Math.Min(Math.Max(2.5, (playerProgress + 1) * .09), Math.Max(1, defaultProgressionSpan / 4d));

        var newcomerBuffer = new double[defaultProgression.Length];
        for (var index = 0; index < defaultProgression.Length; index++)
        {
            newcomerBuffer[index] = GetNewcomerLogWeight(
                defaultProgression[index],
                defaultLogPreferences[index],
                playerProgress,
                expTableLength
            );
        }

        var newcomerShare = Normalize(newcomerBuffer, out var newcomerNormalization) ? NewcomerChance : 0;
        var coreProbabilityBuffer = new double[defaultProgression.Length];
        var curveCenter = Math.Max(0, playerProgress - 4d);
        var targetAheadChance =
            chanceToExceed * Math.Clamp((maxSupportedProgression - playerProgress) / Math.Min(10d, expTableLength), 0, 1);

        if (
            (playerProgress >= 9 || Math.Abs(chanceToExceed - HigherProgressChance) > 0.001)
            && defaultProgression[0] <= playerProgress
            && defaultProgression[^1] > playerProgress
        )
        {
            var minCurveCenter = defaultProgression[0] - defaultProgressionSpan * 3d;
            var maxCurveCenter = defaultProgression[^1] + defaultProgressionSpan * 3d;
            for (var iteration = 0; iteration < 48; iteration++)
            {
                curveCenter = (minCurveCenter + maxCurveCenter) / 2;
                FillProbabilities(
                    defaultProgression,
                    defaultLogPreferences,
                    coreProbabilityBuffer,
                    newcomerBuffer,
                    newcomerShare,
                    curveCenter,
                    lowerSideSpread,
                    upperSideSpread
                );
                var aheadProbability = 0d;
                for (var index = 0; index < defaultProgression.Length; index++)
                {
                    if (defaultProgression[index] > playerProgress)
                    {
                        aheadProbability += coreProbabilityBuffer[index];
                    }
                }

                if (aheadProbability < targetAheadChance)
                {
                    minCurveCenter = curveCenter;
                }
                else
                {
                    maxCurveCenter = curveCenter;
                }
            }
            curveCenter = (minCurveCenter + maxCurveCenter) / 2;
        }

        for (var index = 0; index < defaultProgression.Length; index++)
        {
            coreProbabilityBuffer[index] = GetCoreLogWeight(
                defaultProgression[index],
                defaultLogPreferences[index],
                curveCenter,
                lowerSideSpread,
                upperSideSpread
            );
        }

        Normalize(coreProbabilityBuffer, out var coreNormalization);
        var selectedProbabilityBuffer = new double[allowedProgression.Length];
        for (var index = 0; index < allowedProgression.Length; index++)
        {
            var coreLogContribution =
                Math.Log(1 - newcomerShare)
                + GetCoreLogWeight(allowedProgression[index], allowedLogPreferences[index], curveCenter, lowerSideSpread, upperSideSpread)
                - coreNormalization;

            var newcomerLogContribution =
                newcomerShare > 0
                    ? Math.Log(newcomerShare)
                        + GetNewcomerLogWeight(allowedProgression[index], allowedLogPreferences[index], playerProgress, expTableLength)
                        - newcomerNormalization
                    : double.NegativeInfinity;

            var maxLogContribution = Math.Max(coreLogContribution, newcomerLogContribution);
            selectedProbabilityBuffer[index] =
                maxLogContribution
                + Math.Log(Math.Exp(coreLogContribution - maxLogContribution) + Math.Exp(newcomerLogContribution - maxLogContribution));
        }

        var tierIndices = exactTiers is null
            ? null
            : allowedProgression
                .Select(position =>
                {
                    var level = position % expTableLength + 1;
                    return Array.FindIndex(exactTiers, tier => level >= tier.Min && level <= tier.Max);
                })
                .ToArray();

        if (tierIndices is not null && broadShare == 0)
        {
            // Center each tier separately so distant tiers retain their share even when their core probabilities underflow.
            foreach (var group in Enumerable.Range(0, tierIndices.Length).GroupBy(index => tierIndices[index]))
            {
                var maximum = group.Max(index => selectedProbabilityBuffer[index]);
                foreach (var index in group)
                {
                    selectedProbabilityBuffer[index] -= maximum;
                }
            }
        }
        Normalize(selectedProbabilityBuffer);
        if (broadShare > 0)
        {
            var center = Math.Clamp(playerProgress, allowedProgression[0], allowedProgression[^1]);
            var broad = new double[allowedProgression.Length];
            for (var index = 0; index < broad.Length; index++)
            {
                var offset = allowedProgression[index] - center;
                var width = offset < 0 ? center - allowedProgression[0] : allowedProgression[^1] - center;
                broad[index] = taper == LevelTaper.Flat ? 1 : 1 - .5 * Math.Abs(offset) / Math.Max(1, width);
            }
            var total = broad.Sum();
            for (var index = 0; index < broad.Length; index++)
            {
                selectedProbabilityBuffer[index] = (1 - broadShare) * selectedProbabilityBuffer[index] + broadShare * broad[index] / total;
            }
        }

        if (exactTiers is not null && tierIndices is not null)
        {
            var totals = new double[exactTiers.Length];
            for (var index = 0; index < tierIndices.Length; index++)
            {
                if (tierIndices[index] >= 0)
                {
                    totals[tierIndices[index]] += selectedProbabilityBuffer[index];
                }
            }
            for (var index = 0; index < tierIndices.Length; index++)
            {
                var tier = tierIndices[index];
                selectedProbabilityBuffer[index] =
                    tier >= 0 && exactTiers[tier].Weight > 0
                        ? selectedProbabilityBuffer[index] * exactTiers[tier].Weight / totals[tier]
                        : 0;
            }
            if (!selectedProbabilityBuffer.Any(value => value > 0))
            {
                throw new InvalidOperationException("No weighted bot tier overlaps the permitted level range.");
            }
        }

        var cumulative = new double[allowedProgression.Length];
        var normalization = selectedProbabilityBuffer.Sum();
        var cumulativeProbability = 0d;
        for (var index = 0; index < allowedProgression.Length; index++)
        {
            cumulativeProbability += selectedProbabilityBuffer[index];
            cumulative[index] = Math.Min(1, cumulativeProbability / normalization);
        }

        cumulative[^1] = 1;
        return new PopulationDistribution(allowedProgression, cumulative);
    }

    private static double GetCoreLogWeight(
        int progress,
        double preference,
        double curveCenter,
        double lowerSideSpread,
        double upperSideSpread
    )
    {
        var spread = progress <= curveCenter ? lowerSideSpread : upperSideSpread;
        var distance = (progress - curveCenter) / spread;
        return preference - .5 * distance * distance;
    }

    private static double GetNewcomerLogWeight(int progress, double preference, int playerProgress, int expTableLength)
    {
        var distance = Math.Max(0, progress - (playerProgress - 10)) / 3d;
        return progress < expTableLength && progress <= playerProgress
            ? preference - .25 * progress - .5 * distance * distance
            : double.NegativeInfinity;
    }

    private static void FillProbabilities(
        int[] defaultProgression,
        double[] defaultLogPreferences,
        double[] coreProbabilityBuffer,
        double[] newcomerBuffer,
        double newcomerShare,
        double curveCenter,
        double lowerSideSpread,
        double upperSideSpread
    )
    {
        for (var index = 0; index < defaultProgression.Length; index++)
        {
            coreProbabilityBuffer[index] = GetCoreLogWeight(
                defaultProgression[index],
                defaultLogPreferences[index],
                curveCenter,
                lowerSideSpread,
                upperSideSpread
            );
        }

        Normalize(coreProbabilityBuffer);
        for (var index = 0; index < defaultProgression.Length; index++)
        {
            coreProbabilityBuffer[index] = (1 - newcomerShare) * coreProbabilityBuffer[index] + newcomerShare * newcomerBuffer[index];
        }
    }

    private static bool Normalize(double[] values)
    {
        return Normalize(values, out _);
    }

    private static bool Normalize(double[] values, out double logNormalization)
    {
        var maximum = values.Max();
        if (double.IsNegativeInfinity(maximum))
        {
            Array.Clear(values);
            logNormalization = double.NegativeInfinity;
            return false;
        }

        var total = 0d;
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = Math.Exp(values[index] - maximum);
            total += values[index];
        }

        logNormalization = maximum + Math.Log(total);
        for (var index = 0; index < values.Length; index++)
        {
            values[index] /= total;
        }

        return true;
    }

    public static string? GetConfigurationError(ApbsServerConfig config)
    {
        foreach (var (name, weights) in new[] { ("Bot", config.CustomLevelWeights), ("Scav", config.CustomScavLevelWeights) })
        {
            if (config.LevelPickingMode != BotLevelPickingMode.Weighted || !weights.Enable)
            {
                continue;
            }

            for (var tier = 1; tier <= 7; tier++)
            {
                if (!weights[tier].Any(weight => weight.Weight > 0))
                {
                    return $"{name} level preferences for player Tier {tier} must allow at least one bot tier.";
                }
            }
        }

        foreach (var (name, deltas) in new[] { ("Bot", config.CustomLevelDeltas), ("Scav", config.CustomScavLevelDeltas) })
        {
            if (config.LevelPickingMode != BotLevelPickingMode.Delta || !deltas.Enable)
            {
                continue;
            }

            for (var tier = 1; tier <= 7; tier++)
            {
                if (deltas[tier].Min + deltas[tier].Max < 0)
                {
                    return $"{name} delta bounds for player Tier {tier} leave no permitted levels.";
                }

                if (TierDefaults.Ranges[tier - 1].PlayerMin + deltas[tier].Max < 1)
                {
                    return $"{name} delta bounds for player Tier {tier} leave no permitted levels before prestige.";
                }
            }
        }
        return null;
    }

    private readonly record struct TierPreference(int Min, int Max, int Weight);

    private sealed record PopulationDistribution(int[] ProgressionIndices, double[] CumulativeProbabilities);
}
