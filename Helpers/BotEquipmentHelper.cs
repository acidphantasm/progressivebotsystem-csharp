using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Helpers;

[Injectable(InjectionType.Singleton)]
public class BotEquipmentHelper(RandomUtil randomUtil, DataLoader dataLoader, ApbsLogger apbsLogger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        apbsLogger.Debug("BotEquipmentHelper.OnLoad()");
        return Task.CompletedTask;
    }

    private int CheckChadOrChill(int tierNumber)
    {
        if (ModConfig.Config.GeneralConfig.OnlyChads)
        {
            return ModConfig.Config.GeneralConfig.TarkovAndChill ? randomUtil.GetInt(1, 7) : 7;
        }

        if (ModConfig.Config.GeneralConfig.TarkovAndChill)
        {
            return 1;
        }

        return ModConfig.Config.GeneralConfig.BlickyMode ? 0 : tierNumber;
    }

    private Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> GetTierMods(int tierNumber, bool ignoreCheck = false)
    {
        if (!ignoreCheck)
        {
            tierNumber = CheckChadOrChill(tierNumber);
        }
        if (dataLoader.AllTierDataDirty.Tiers.TryGetValue(tierNumber, out var tierData))
        {
            return new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>(tierData.ModsData);
        }

        apbsLogger.Error("Mods Data Unknown tier number: " + tierNumber);
        return new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>(dataLoader.AllTierDataDirty.Tiers[1].ModsData)
            ?? throw new InvalidOperationException(); // fallback to tier 1
    }

    private ChancesTierData GetTierChances(int tierNumber, out int resolvedTier)
    {
        resolvedTier = CheckChadOrChill(tierNumber);
        if (dataLoader.AllTierDataDirty.Tiers.TryGetValue(resolvedTier, out var tierData))
        {
            return tierData.ChancesData ?? throw new InvalidOperationException();
        }

        apbsLogger.Error("Chances Unknown tier number: " + resolvedTier);
        resolvedTier = 1;
        return dataLoader.AllTierDataDirty.Tiers[1].ChancesData ?? throw new InvalidOperationException(); // fallback to tier 1
    }

    private AmmoTierData GetTierAmmo(int tierNumber, bool ignoreCheck = false)
    {
        if (!ignoreCheck)
        {
            tierNumber = CheckChadOrChill(tierNumber);
        }

        if (dataLoader.AllTierDataDirty.Tiers.TryGetValue(tierNumber, out var tierData))
        {
            return tierData.AmmoData ?? throw new InvalidOperationException();
        }

        apbsLogger.Error("Ammo Data Unknown tier number: " + tierNumber);
        return dataLoader.AllTierDataDirty.Tiers[1].AmmoData ?? throw new InvalidOperationException(); // fallback to tier 1
    }

    private EquipmentTierData GetTierEquipment(int tierNumber, out int resolvedTier)
    {
        resolvedTier = CheckChadOrChill(tierNumber);

        if (dataLoader.AllTierDataDirty.Tiers.TryGetValue(resolvedTier, out var tierData))
        {
            return tierData.EquipmentData ?? throw new InvalidOperationException();
        }

        apbsLogger.Error("Equipment Data Unknown tier number: " + resolvedTier);
        resolvedTier = 1;
        return dataLoader.AllTierDataDirty.Tiers[1].EquipmentData ?? throw new InvalidOperationException(); // fallback to tier 1
    }

    private AppearanceTierData GetTierAppearance(int tierNumber, bool ignoreCheck = false)
    {
        if (!ignoreCheck)
        {
            tierNumber = CheckChadOrChill(tierNumber);
        }

        if (dataLoader.AllTierDataDirty.Tiers.TryGetValue(tierNumber, out var tierData))
        {
            return tierData.AppearanceData ?? throw new InvalidOperationException();
        }

        apbsLogger.Error("Appearance Data Unknown tier number: " + tierNumber);
        return dataLoader.AllTierDataDirty.Tiers[1].AppearanceData ?? throw new InvalidOperationException(); // fallback to tier 1
    }

    public Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> GetModsByBotRole(string botRole, int tierNumber)
    {
        switch (botRole)
        {
            case "bossboar":
            case "bossboarsniper":
            case "bossbully":
            case "bossgluhar":
            case "bosskilla":
            case "bosskillaagro":
            case "bosskojaniy":
            case "bosskolontay":
            case "bosssanitar":
            case "bosstagilla":
            case "bosstagillaagro":
            case "bosspartisan":
            case "bossknight":
            case "followerbigpipe":
            case "followerbirdeye":
            case "sectantpriest":
            case "sectantwarrior":
            case "exusec":
            case "arenafighterevent":
            case "arenafighter":
            case "pmcbot":
                return tierNumber < 4 ? GetTierMods(4) : GetTierMods(tierNumber);
            case "marksman":
            case "cursedassault":
            case "assault":
            case "crazyassaultevent":
            case "assaultgroup":
            case "crazyassault":
                if (
                    ModConfig.Config.GeneralConfig.BlickyMode
                    || ModConfig.Config.GeneralConfig.OnlyChads
                    || ModConfig.Config.ScavBots.AdditionalOptions.EnableScavAttachmentTiering
                )
                {
                    return GetTierMods(tierNumber);
                }
                return GetTierMods(1);
            default:
                return GetTierMods(tierNumber);
        }
    }

    internal BotGenerationLogScope BeginGenerationLog(QuestData? quest)
    {
        return new BotGenerationLogScope(dataLoader.ActivePresetName, quest);
    }

    private static bool UseDefaultFollowerData(string botRole)
    {
        return ModConfig.Config.FollowerBots.UseDefaultFollowerData
            && FollowerBots.Roles.Contains(botRole)
            && botRole is not ("bossboarsniper" or "followerbullyblackdiv" or "followerwedgelab");
    }

    public Dictionary<ApbsEquipmentSlots, Dictionary<MongoId, double>> GetEquipmentByBotRole(string botRole, int tierNumber)
    {
        var tieredEquipmentData = GetTierEquipment(tierNumber, out var resolvedTier);
        if (UseDefaultFollowerData(botRole))
        {
            botRole = "default";
        }

        var (entry, pool) = botRole switch
        {
            "pmcusec" => ("pmcUSEC", tieredEquipmentData.PmcUsec.Equipment),
            "pmcbear" => ("pmcBEAR", tieredEquipmentData.PmcBear.Equipment),
            "marksman" or "cursedassault" or "assault" or "crazyassaultevent" or "assaultgroup" or "crazyassault" => (
                "scav",
                tieredEquipmentData.Scav.Equipment
            ),
            "bossboar" => ("bossboar", tieredEquipmentData.BossBoar.Equipment),
            "bossboarsniper" => ("bossboarsniper", tieredEquipmentData.BossBoarSniper.Equipment),
            "bossbully" => ("bossbully", tieredEquipmentData.BossBully.Equipment),
            "bossgluhar" => ("bossgluhar", tieredEquipmentData.BossGluhar.Equipment),
            "bosskilla" => ("bosskilla", tieredEquipmentData.BossKilla.Equipment),
            "bosskillaagro" => ("bosskillaagro", tieredEquipmentData.BossKillaAgro.Equipment),
            "bosskojaniy" => ("bosskojaniy", tieredEquipmentData.BossKojaniy.Equipment),
            "bosskolontay" => ("bosskolontay", tieredEquipmentData.BossKolontay.Equipment),
            "bosssanitar" => ("bosssanitar", tieredEquipmentData.BossSanitar.Equipment),
            "bosstagilla" => ("bosstagilla", tieredEquipmentData.BossTagilla.Equipment),
            "bosstagillaagro" => ("bosstagillaagro", tieredEquipmentData.BossTagillaAgro.Equipment),
            "bosspartisan" => ("bosspartisan", tieredEquipmentData.BossPartisan.Equipment),
            "bosszryachiy" => ("bosszryachiy", tieredEquipmentData.BossZryachiy.Equipment),
            "bossknight" => ("bossknight", tieredEquipmentData.BossKnight.Equipment),
            "followerbigpipe" => ("followerbigpipe", tieredEquipmentData.FollowerBigPipe.Equipment),
            "followerbirdeye" => ("followerbirdeye", tieredEquipmentData.FollowerBirdeye.Equipment),
            "sectantpriest" => ("sectantpriest", tieredEquipmentData.SectantPriest.Equipment),
            "sectantwarrior" => ("sectantwarrior", tieredEquipmentData.SectantWarrior.Equipment),
            "exusec" or "arenafighterevent" or "arenafighter" => ("exusec", tieredEquipmentData.ExUsec.Equipment),
            "pmcbot" => ("pmcbot", tieredEquipmentData.PmcBot.Equipment),
            "assaulttutorial" => ("assaulttutorial", tieredEquipmentData.AssaultTutorial.Equipment),
            "blackdivision" => ("blackdivision", tieredEquipmentData.BlackDivision.Equipment),
            "bossbullyblackdiv" => ("bossbullyblackdiv", tieredEquipmentData.BossBullyBlackDiv.Equipment),
            "bosswedge" => ("bosswedge", tieredEquipmentData.BossWedge.Equipment),
            "bosswedgelab" => ("bosswedgelab", tieredEquipmentData.BossWedgeLab.Equipment),
            "exusecfree" => ("exusecfree", tieredEquipmentData.ExUsecFree.Equipment),
            "followerbullyblackdiv" => ("followerbullyblackdiv", tieredEquipmentData.FollowerBullyBlackDiv.Equipment),
            "followerwedgelab" => ("followerwedgelab", tieredEquipmentData.FollowerWedgeLab.Equipment),
            "pmcbotblackdiv" => ("pmcbotblackdiv", tieredEquipmentData.PmcBotBlackDiv.Equipment),
            "sentry" => ("sentry", tieredEquipmentData.Sentry.Equipment),
            "vsrf" => ("vsrf", tieredEquipmentData.Vsrf.Equipment),
            "vsrfsniper" => ("vsrfsniper", tieredEquipmentData.VsrfSniper.Equipment),
            "followerboar" => ("followerboar", tieredEquipmentData.FollowerBoar.Equipment),
            "followerboarclose1" => ("followerboarclose1", tieredEquipmentData.FollowerBoarClose1.Equipment),
            "followerboarclose2" => ("followerboarclose2", tieredEquipmentData.FollowerBoarClose2.Equipment),
            "followerbully" => ("followerbully", tieredEquipmentData.FollowerBully.Equipment),
            "followergluharassault" => ("followergluharassault", tieredEquipmentData.FollowerGluharAssault.Equipment),
            "followergluharscout" => ("followergluharscout", tieredEquipmentData.FollowerGluharScout.Equipment),
            "followergluharsecurity" => ("followergluharsecurity", tieredEquipmentData.FollowerGluharSecurity.Equipment),
            "followerkojaniy" => ("followerkojaniy", tieredEquipmentData.FollowerKojaniy.Equipment),
            "followerkolontayassault" => ("followerkolontayassault", tieredEquipmentData.FollowerKolontayAssault.Equipment),
            "followerkolontaysecurity" => ("followerkolontaysecurity", tieredEquipmentData.FollowerKolontaySecurity.Equipment),
            "followersanitar" => ("followersanitar", tieredEquipmentData.FollowerSanitar.Equipment),
            "followertagilla" => ("followertagilla", tieredEquipmentData.FollowerTagilla.Equipment),
            "followerzryachiy" => ("followerzryachiy", tieredEquipmentData.FollowerZryachiy.Equipment),
            "tagillahelperagro" => ("tagillahelperagro", tieredEquipmentData.TagillaHelperAgro.Equipment),
            _ => ("default", tieredEquipmentData.Default.Equipment),
        };
        BotGenerationLogScope.Current?.EquipmentEntries.Add($"Tier{resolvedTier}_equipment.json / {entry} / equipment");
        return pool.ToDictionary(kvp => kvp.Key, kvp => new Dictionary<MongoId, double>(kvp.Value));
    }

    public Dictionary<MongoId, double> GetEquipmentByBotRoleAndSlot(string botRole, int tierNumber, ApbsEquipmentSlots slot)
    {
        return GetEquipmentByBotRole(botRole, tierNumber)[slot];
    }

    public ApbsChances GetChancesByBotRole(string botRole, int tierNumber)
    {
        return GetChancesByBotRole(botRole, tierNumber, out _);
    }

    public ApbsChances GetChancesByBotRole(string botRole, int tierNumber, out int resolvedTier)
    {
        var tieredChancesData = GetTierChances(tierNumber, out resolvedTier);
        if (UseDefaultFollowerData(botRole))
        {
            botRole = "default";
        }

        var (entry, pool) = botRole switch
        {
            "pmcusec" => ("pmcUSEC", tieredChancesData.PmcUsec.Chances),
            "pmcbear" => ("pmcBEAR", tieredChancesData.PmcBear.Chances),
            "marksman" or "cursedassault" or "assault" or "crazyassaultevent" or "assaultgroup" or "crazyassault" => (
                "scav",
                tieredChancesData.Scav.Chances
            ),
            "bossboar" => ("bossboar", tieredChancesData.BossBoar.Chances),
            "bossboarsniper" => ("bossboarsniper", tieredChancesData.BossBoarSniper.Chances),
            "bossbully" => ("bossbully", tieredChancesData.BossBully.Chances),
            "bossgluhar" => ("bossgluhar", tieredChancesData.BossGluhar.Chances),
            "bosskilla" => ("bosskilla", tieredChancesData.BossKilla.Chances),
            "bosskillaagro" => ("bosskillaagro", tieredChancesData.BossKillaAgro.Chances),
            "bosskojaniy" => ("bosskojaniy", tieredChancesData.BossKojaniy.Chances),
            "bosskolontay" => ("bosskolontay", tieredChancesData.BossKolontay.Chances),
            "bosssanitar" => ("bosssanitar", tieredChancesData.BossSanitar.Chances),
            "bosstagilla" => ("bosstagilla", tieredChancesData.BossTagilla.Chances),
            "bosstagillaagro" => ("bosstagillaagro", tieredChancesData.BossTagillaAgro.Chances),
            "bosspartisan" => ("bosspartisan", tieredChancesData.BossPartisan.Chances),
            "bosszryachiy" => ("bosszryachiy", tieredChancesData.BossZryachiy.Chances),
            "bossknight" => ("bossknight", tieredChancesData.BossKnight.Chances),
            "followerbigpipe" => ("followerbigpipe", tieredChancesData.FollowerBigPipe.Chances),
            "followerbirdeye" => ("followerbirdeye", tieredChancesData.FollowerBirdeye.Chances),
            "sectantpriest" => ("sectantpriest", tieredChancesData.SectantPriest.Chances),
            "sectantwarrior" => ("sectantwarrior", tieredChancesData.SectantWarrior.Chances),
            "exusec" or "arenafighterevent" or "arenafighter" => ("exusec", tieredChancesData.ExUsec.Chances),
            "pmcbot" => ("pmcbot", tieredChancesData.PmcBot.Chances),
            "assaulttutorial" => ("assaulttutorial", tieredChancesData.AssaultTutorial.Chances),
            "blackdivision" => ("blackdivision", tieredChancesData.BlackDivision.Chances),
            "bossbullyblackdiv" => ("bossbullyblackdiv", tieredChancesData.BossBullyBlackDiv.Chances),
            "bosswedge" => ("bosswedge", tieredChancesData.BossWedge.Chances),
            "bosswedgelab" => ("bosswedgelab", tieredChancesData.BossWedgeLab.Chances),
            "exusecfree" => ("exusecfree", tieredChancesData.ExUsecFree.Chances),
            "followerbullyblackdiv" => ("followerbullyblackdiv", tieredChancesData.FollowerBullyBlackDiv.Chances),
            "followerwedgelab" => ("followerwedgelab", tieredChancesData.FollowerWedgeLab.Chances),
            "pmcbotblackdiv" => ("pmcbotblackdiv", tieredChancesData.PmcBotBlackDiv.Chances),
            "sentry" => ("sentry", tieredChancesData.Sentry.Chances),
            "vsrf" => ("vsrf", tieredChancesData.Vsrf.Chances),
            "vsrfsniper" => ("vsrfsniper", tieredChancesData.VsrfSniper.Chances),
            "followerboar" => ("followerboar", tieredChancesData.FollowerBoar.Chances),
            "followerboarclose1" => ("followerboarclose1", tieredChancesData.FollowerBoarClose1.Chances),
            "followerboarclose2" => ("followerboarclose2", tieredChancesData.FollowerBoarClose2.Chances),
            "followerbully" => ("followerbully", tieredChancesData.FollowerBully.Chances),
            "followergluharassault" => ("followergluharassault", tieredChancesData.FollowerGluharAssault.Chances),
            "followergluharscout" => ("followergluharscout", tieredChancesData.FollowerGluharScout.Chances),
            "followergluharsecurity" => ("followergluharsecurity", tieredChancesData.FollowerGluharSecurity.Chances),
            "followerkojaniy" => ("followerkojaniy", tieredChancesData.FollowerKojaniy.Chances),
            "followerkolontayassault" => ("followerkolontayassault", tieredChancesData.FollowerKolontayAssault.Chances),
            "followerkolontaysecurity" => ("followerkolontaysecurity", tieredChancesData.FollowerKolontaySecurity.Chances),
            "followersanitar" => ("followersanitar", tieredChancesData.FollowerSanitar.Chances),
            "followertagilla" => ("followertagilla", tieredChancesData.FollowerTagilla.Chances),
            "followerzryachiy" => ("followerzryachiy", tieredChancesData.FollowerZryachiy.Chances),
            "tagillahelperagro" => ("tagillahelperagro", tieredChancesData.TagillaHelperAgro.Chances),
            _ => ("default", tieredChancesData.Default.Chances),
        };
        BotGenerationLogScope.Current?.ChancesEntries.Add($"Tier{resolvedTier}_chances.json / {entry} / chances");
        return pool;
    }

    public Dictionary<string, Dictionary<MongoId, double>> GetAmmoByBotRole(string botRole, int tierNumber)
    {
        if (botRole is "pmcusec" or "pmcbear" && ModConfig.Config.PmcBots.AdditionalOptions.AmmoTierSliding.Enable)
        {
            if (randomUtil.GetChance100(ModConfig.Config.PmcBots.AdditionalOptions.AmmoTierSliding.SlideChance))
            {
                var slideAmount = ModConfig.Config.PmcBots.AdditionalOptions.AmmoTierSliding.SlideAmount;
                var minTier = tierNumber - slideAmount <= 0 ? 1 : tierNumber - slideAmount;
                var maxTier = tierNumber - 1 <= 0 ? 1 : tierNumber - 1;
                tierNumber = NewTierCalc(tierNumber, minTier, maxTier);
            }
        }

        var tieredAmmoData = GetTierAmmo(tierNumber);

        return botRole switch
        {
            "marksman" or "cursedassault" or "assault" or "crazyassaultevent" or "assaultgroup" or "crazyassault" =>
                tieredAmmoData.ScavAmmo,
            "pmcusec" or "pmcbear" => tieredAmmoData.PmcAmmo,
            _ => tieredAmmoData.BossAmmo,
        };
    }

    public Appearance GetAppearanceByBotRole(string botRole, int tierNumber, Season season, bool seasonal = false)
    {
        var tieredAppearanceData = GetTierAppearance(tierNumber);
        if (!seasonal || tierNumber == 0)
        {
            return botRole is "pmcBEAR" ? tieredAppearanceData.PmcBear["appearance"] : tieredAppearanceData.PmcUsec["appearance"];
        }

        return botRole switch
        {
            "pmcUSEC" => season switch
            {
                Season.SPRING_EARLY => tieredAppearanceData.SpringEarly.PmcUsec["appearance"],
                Season.SPRING => tieredAppearanceData.Spring.PmcUsec["appearance"],
                Season.SUMMER or Season.STORM => tieredAppearanceData.Summer.PmcUsec["appearance"],
                Season.AUTUMN or Season.AUTUMN_LATE => tieredAppearanceData.Autumn.PmcUsec["appearance"],
                Season.WINTER => tieredAppearanceData.Winter.PmcUsec["appearance"],
                _ => tieredAppearanceData.Summer.PmcUsec["appearance"],
            },
            "pmcBEAR" => season switch
            {
                Season.SPRING_EARLY => tieredAppearanceData.SpringEarly.PmcBear["appearance"],
                Season.SPRING => tieredAppearanceData.Spring.PmcBear["appearance"],
                Season.SUMMER or Season.STORM => tieredAppearanceData.Summer.PmcBear["appearance"],
                Season.AUTUMN or Season.AUTUMN_LATE => tieredAppearanceData.Autumn.PmcBear["appearance"],
                Season.WINTER => tieredAppearanceData.Winter.PmcBear["appearance"],
                _ => tieredAppearanceData.Summer.PmcBear["appearance"],
            },
            _ => botRole is "pmcBEAR" ? tieredAppearanceData.PmcBear["appearance"] : tieredAppearanceData.PmcUsec["appearance"],
        };
    }

    private int NewTierCalc(int tierNumber, int minTier, int maxTier)
    {
        var random = new Random();
        if (minTier == maxTier)
        {
            return minTier;
        }

        var newTier =
            Math.Floor(random.NextDouble() * (maxTier - minTier + 1) + minTier) >= tierNumber
                ? tierNumber - 1
                : Math.Floor(random.NextDouble() * (maxTier - minTier + 1) + minTier);
        return (int)newTier;
    }
}
