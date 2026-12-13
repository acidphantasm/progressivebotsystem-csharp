using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Models;
using SPTarkov.DI.Annotations;

namespace ProgressiveBotSystem.Helpers;

[Injectable(InjectionType.Singleton)]
public class TierHelper(TierInformation tierInformation, DateHelper dateHelper)
{
    public IReadOnlyList<TierData> Tiers
    {
        get { return tierInformation.Tiers; }
    }

    public TierData GetTierInfo(int level)
    {
        var tiers = tierInformation.Tiers;
        var matchingData = tiers.First(x => level >= x.PlayerMinLevel && level <= x.PlayerMaxLevel);

        if (!dateHelper.IsAprilFoolsEnabled())
        {
            return matchingData;
        }

        var ordered = tiers.OrderBy(x => x.Tier).ToList();
        var index = ordered.FindIndex(x => x.Tier == matchingData.Tier);
        var invertedIndex = ordered.Count - 1 - index;

        return ordered[invertedIndex];
    }

    public int GetTierByLevel(int level)
    {
        return GetTierInfo(level).Tier;
    }
}
