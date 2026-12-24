namespace ProgressiveBotSystem.Models;

using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

public record AllTierData
{
    public required Dictionary<int, TierInnerData> Tiers { get; set; }
}

public record TierInnerData
{
    public EquipmentTierData EquipmentData { get; set; }
    public Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> ModsData { get; set; }
    public AmmoTierData AmmoData { get; set; }
    public ChancesTierData ChancesData { get; set; }
    public AppearanceTierData AppearanceData { get; set; }
}

public class EquipmentTierData
{
    [JsonPropertyName("pmcUSEC")]
    public required ApbsEquipmentBot PmcUsec { get; set; }

    [JsonPropertyName("pmcBEAR")]
    public required ApbsEquipmentBot PmcBear { get; set; }

    [JsonPropertyName("scav")]
    public required ApbsEquipmentBot Scav { get; set; }

    [JsonPropertyName("bossboar")]
    public required ApbsEquipmentBot BossBoar { get; set; }

    [JsonPropertyName("bossboarsniper")]
    public required ApbsEquipmentBot BossBoarSniper { get; set; }

    [JsonPropertyName("bossbully")]
    public required ApbsEquipmentBot BossBully { get; set; }

    [JsonPropertyName("bossgluhar")]
    public required ApbsEquipmentBot BossGluhar { get; set; }

    [JsonPropertyName("bosskilla")]
    public required ApbsEquipmentBot BossKilla { get; set; }

    [JsonPropertyName("bosskillaagro")]
    public required ApbsEquipmentBot BossKillaAgro { get; set; }

    [JsonPropertyName("bossknight")]
    public required ApbsEquipmentBot BossKnight { get; set; }

    [JsonPropertyName("bosskojaniy")]
    public required ApbsEquipmentBot BossKojaniy { get; set; }

    [JsonPropertyName("bosskolontay")]
    public required ApbsEquipmentBot BossKolontay { get; set; }

    [JsonPropertyName("bosssanitar")]
    public required ApbsEquipmentBot BossSanitar { get; set; }

    [JsonPropertyName("bosstagilla")]
    public required ApbsEquipmentBot BossTagilla { get; set; }

    [JsonPropertyName("bosstagillaagro")]
    public required ApbsEquipmentBot BossTagillaAgro { get; set; }

    [JsonPropertyName("bosspartisan")]
    public required ApbsEquipmentBot BossPartisan { get; set; }

    [JsonPropertyName("bosszryachiy")]
    public required ApbsEquipmentBot BossZryachiy { get; set; }

    [JsonPropertyName("followerbigpipe")]
    public required ApbsEquipmentBot FollowerBigPipe { get; set; }

    [JsonPropertyName("followerbirdeye")]
    public required ApbsEquipmentBot FollowerBirdeye { get; set; }

    [JsonPropertyName("sectantpriest")]
    public required ApbsEquipmentBot SectantPriest { get; set; }

    [JsonPropertyName("sectantwarrior")]
    public required ApbsEquipmentBot SectantWarrior { get; set; }

    [JsonPropertyName("exusec")]
    public required ApbsEquipmentBot ExUsec { get; set; }

    [JsonPropertyName("pmcbot")]
    public required ApbsEquipmentBot PmcBot { get; set; }

    [JsonPropertyName("assaulttutorial")]
    public required ApbsEquipmentBot AssaultTutorial { get; set; }

    [JsonPropertyName("blackdivision")]
    public required ApbsEquipmentBot BlackDivision { get; set; }

    [JsonPropertyName("bossbullyblackdiv")]
    public required ApbsEquipmentBot BossBullyBlackDiv { get; set; }

    [JsonPropertyName("bosswedge")]
    public required ApbsEquipmentBot BossWedge { get; set; }

    [JsonPropertyName("bosswedgelab")]
    public required ApbsEquipmentBot BossWedgeLab { get; set; }

    [JsonPropertyName("exusecfree")]
    public required ApbsEquipmentBot ExUsecFree { get; set; }

    [JsonPropertyName("followerbullyblackdiv")]
    public required ApbsEquipmentBot FollowerBullyBlackDiv { get; set; }

    [JsonPropertyName("followerwedgelab")]
    public required ApbsEquipmentBot FollowerWedgeLab { get; set; }

    [JsonPropertyName("pmcbotblackdiv")]
    public required ApbsEquipmentBot PmcBotBlackDiv { get; set; }

    [JsonPropertyName("sentry")]
    public required ApbsEquipmentBot Sentry { get; set; }

    [JsonPropertyName("vsrf")]
    public required ApbsEquipmentBot Vsrf { get; set; }

    [JsonPropertyName("vsrfsniper")]
    public required ApbsEquipmentBot VsrfSniper { get; set; }

    [JsonPropertyName("followerboar")]
    public required ApbsEquipmentBot FollowerBoar { get; set; }

    [JsonPropertyName("followerboarclose1")]
    public required ApbsEquipmentBot FollowerBoarClose1 { get; set; }

    [JsonPropertyName("followerboarclose2")]
    public required ApbsEquipmentBot FollowerBoarClose2 { get; set; }

    [JsonPropertyName("followerbully")]
    public required ApbsEquipmentBot FollowerBully { get; set; }

    [JsonPropertyName("followergluharassault")]
    public required ApbsEquipmentBot FollowerGluharAssault { get; set; }

    [JsonPropertyName("followergluharscout")]
    public required ApbsEquipmentBot FollowerGluharScout { get; set; }

    [JsonPropertyName("followergluharsecurity")]
    public required ApbsEquipmentBot FollowerGluharSecurity { get; set; }

    [JsonPropertyName("followerkojaniy")]
    public required ApbsEquipmentBot FollowerKojaniy { get; set; }

    [JsonPropertyName("followerkolontayassault")]
    public required ApbsEquipmentBot FollowerKolontayAssault { get; set; }

    [JsonPropertyName("followerkolontaysecurity")]
    public required ApbsEquipmentBot FollowerKolontaySecurity { get; set; }

    [JsonPropertyName("followersanitar")]
    public required ApbsEquipmentBot FollowerSanitar { get; set; }

    [JsonPropertyName("followertagilla")]
    public required ApbsEquipmentBot FollowerTagilla { get; set; }

    [JsonPropertyName("followerzryachiy")]
    public required ApbsEquipmentBot FollowerZryachiy { get; set; }

    [JsonPropertyName("tagillahelperagro")]
    public required ApbsEquipmentBot TagillaHelperAgro { get; set; }

    [JsonPropertyName("default")]
    public required ApbsEquipmentBot Default { get; set; }

    public IEnumerable<ApbsEquipmentBot> GetAllBots()
    {
        return GetNamedBots().Select(bot => bot.Data);
    }

    public ApbsEquipmentBot? GetBot(string name)
    {
        return GetNamedBots().FirstOrDefault(bot => bot.Name == name).Data;
    }

    public IEnumerable<(string Name, ApbsEquipmentBot Data)> GetNamedBots()
    {
        yield return (nameof(PmcUsec), PmcUsec);
        yield return (nameof(PmcBear), PmcBear);
        yield return (nameof(Scav), Scav);
        yield return (nameof(BossBoar), BossBoar);
        yield return (nameof(BossBoarSniper), BossBoarSniper);
        yield return (nameof(BossBully), BossBully);
        yield return (nameof(BossGluhar), BossGluhar);
        yield return (nameof(BossKilla), BossKilla);
        yield return (nameof(BossKillaAgro), BossKillaAgro);
        yield return (nameof(BossKnight), BossKnight);
        yield return (nameof(BossKojaniy), BossKojaniy);
        yield return (nameof(BossKolontay), BossKolontay);
        yield return (nameof(BossSanitar), BossSanitar);
        yield return (nameof(BossTagilla), BossTagilla);
        yield return (nameof(BossTagillaAgro), BossTagillaAgro);
        yield return (nameof(BossPartisan), BossPartisan);
        yield return (nameof(BossZryachiy), BossZryachiy);
        yield return (nameof(FollowerBigPipe), FollowerBigPipe);
        yield return (nameof(FollowerBirdeye), FollowerBirdeye);
        yield return (nameof(SectantPriest), SectantPriest);
        yield return (nameof(SectantWarrior), SectantWarrior);
        yield return (nameof(ExUsec), ExUsec);
        yield return (nameof(PmcBot), PmcBot);
        yield return (nameof(AssaultTutorial), AssaultTutorial);
        yield return (nameof(BlackDivision), BlackDivision);
        yield return (nameof(BossBullyBlackDiv), BossBullyBlackDiv);
        yield return (nameof(BossWedge), BossWedge);
        yield return (nameof(BossWedgeLab), BossWedgeLab);
        yield return (nameof(ExUsecFree), ExUsecFree);
        yield return (nameof(FollowerBullyBlackDiv), FollowerBullyBlackDiv);
        yield return (nameof(FollowerWedgeLab), FollowerWedgeLab);
        yield return (nameof(PmcBotBlackDiv), PmcBotBlackDiv);
        yield return (nameof(Sentry), Sentry);
        yield return (nameof(Vsrf), Vsrf);
        yield return (nameof(VsrfSniper), VsrfSniper);
        yield return (nameof(FollowerBoar), FollowerBoar);
        yield return (nameof(FollowerBoarClose1), FollowerBoarClose1);
        yield return (nameof(FollowerBoarClose2), FollowerBoarClose2);
        yield return (nameof(FollowerBully), FollowerBully);
        yield return (nameof(FollowerGluharAssault), FollowerGluharAssault);
        yield return (nameof(FollowerGluharScout), FollowerGluharScout);
        yield return (nameof(FollowerGluharSecurity), FollowerGluharSecurity);
        yield return (nameof(FollowerKojaniy), FollowerKojaniy);
        yield return (nameof(FollowerKolontayAssault), FollowerKolontayAssault);
        yield return (nameof(FollowerKolontaySecurity), FollowerKolontaySecurity);
        yield return (nameof(FollowerSanitar), FollowerSanitar);
        yield return (nameof(FollowerTagilla), FollowerTagilla);
        yield return (nameof(FollowerZryachiy), FollowerZryachiy);
        yield return (nameof(TagillaHelperAgro), TagillaHelperAgro);
        yield return (nameof(Default), Default);
    }
}

public class ChancesTierData
{
    [JsonPropertyName("pmcUSEC")]
    public required BotChancesData PmcUsec { get; set; }

    [JsonPropertyName("pmcBEAR")]
    public required BotChancesData PmcBear { get; set; }

    [JsonPropertyName("scav")]
    public required BotChancesData Scav { get; set; }

    [JsonPropertyName("bossboar")]
    public required BotChancesData BossBoar { get; set; }

    [JsonPropertyName("bossboarsniper")]
    public required BotChancesData BossBoarSniper { get; set; }

    [JsonPropertyName("bossbully")]
    public required BotChancesData BossBully { get; set; }

    [JsonPropertyName("bossgluhar")]
    public required BotChancesData BossGluhar { get; set; }

    [JsonPropertyName("bosskilla")]
    public required BotChancesData BossKilla { get; set; }

    [JsonPropertyName("bosskillaagro")]
    public required BotChancesData BossKillaAgro { get; set; }

    [JsonPropertyName("bossknight")]
    public required BotChancesData BossKnight { get; set; }

    [JsonPropertyName("bosskojaniy")]
    public required BotChancesData BossKojaniy { get; set; }

    [JsonPropertyName("bosskolontay")]
    public required BotChancesData BossKolontay { get; set; }

    [JsonPropertyName("bosssanitar")]
    public required BotChancesData BossSanitar { get; set; }

    [JsonPropertyName("bosstagilla")]
    public required BotChancesData BossTagilla { get; set; }

    [JsonPropertyName("bosstagillaagro")]
    public required BotChancesData BossTagillaAgro { get; set; }

    [JsonPropertyName("bosspartisan")]
    public required BotChancesData BossPartisan { get; set; }

    [JsonPropertyName("bosszryachiy")]
    public required BotChancesData BossZryachiy { get; set; }

    [JsonPropertyName("followerbigpipe")]
    public required BotChancesData FollowerBigPipe { get; set; }

    [JsonPropertyName("followerbirdeye")]
    public required BotChancesData FollowerBirdeye { get; set; }

    [JsonPropertyName("sectantpriest")]
    public required BotChancesData SectantPriest { get; set; }

    [JsonPropertyName("sectantwarrior")]
    public required BotChancesData SectantWarrior { get; set; }

    [JsonPropertyName("exusec")]
    public required BotChancesData ExUsec { get; set; }

    [JsonPropertyName("pmcbot")]
    public required BotChancesData PmcBot { get; set; }

    [JsonPropertyName("assaulttutorial")]
    public required BotChancesData AssaultTutorial { get; set; }

    [JsonPropertyName("blackdivision")]
    public required BotChancesData BlackDivision { get; set; }

    [JsonPropertyName("bossbullyblackdiv")]
    public required BotChancesData BossBullyBlackDiv { get; set; }

    [JsonPropertyName("bosswedge")]
    public required BotChancesData BossWedge { get; set; }

    [JsonPropertyName("bosswedgelab")]
    public required BotChancesData BossWedgeLab { get; set; }

    [JsonPropertyName("exusecfree")]
    public required BotChancesData ExUsecFree { get; set; }

    [JsonPropertyName("followerbullyblackdiv")]
    public required BotChancesData FollowerBullyBlackDiv { get; set; }

    [JsonPropertyName("followerwedgelab")]
    public required BotChancesData FollowerWedgeLab { get; set; }

    [JsonPropertyName("pmcbotblackdiv")]
    public required BotChancesData PmcBotBlackDiv { get; set; }

    [JsonPropertyName("sentry")]
    public required BotChancesData Sentry { get; set; }

    [JsonPropertyName("vsrf")]
    public required BotChancesData Vsrf { get; set; }

    [JsonPropertyName("vsrfsniper")]
    public required BotChancesData VsrfSniper { get; set; }

    [JsonPropertyName("followerboar")]
    public required BotChancesData FollowerBoar { get; set; }

    [JsonPropertyName("followerboarclose1")]
    public required BotChancesData FollowerBoarClose1 { get; set; }

    [JsonPropertyName("followerboarclose2")]
    public required BotChancesData FollowerBoarClose2 { get; set; }

    [JsonPropertyName("followerbully")]
    public required BotChancesData FollowerBully { get; set; }

    [JsonPropertyName("followergluharassault")]
    public required BotChancesData FollowerGluharAssault { get; set; }

    [JsonPropertyName("followergluharscout")]
    public required BotChancesData FollowerGluharScout { get; set; }

    [JsonPropertyName("followergluharsecurity")]
    public required BotChancesData FollowerGluharSecurity { get; set; }

    [JsonPropertyName("followerkojaniy")]
    public required BotChancesData FollowerKojaniy { get; set; }

    [JsonPropertyName("followerkolontayassault")]
    public required BotChancesData FollowerKolontayAssault { get; set; }

    [JsonPropertyName("followerkolontaysecurity")]
    public required BotChancesData FollowerKolontaySecurity { get; set; }

    [JsonPropertyName("followersanitar")]
    public required BotChancesData FollowerSanitar { get; set; }

    [JsonPropertyName("followertagilla")]
    public required BotChancesData FollowerTagilla { get; set; }

    [JsonPropertyName("followerzryachiy")]
    public required BotChancesData FollowerZryachiy { get; set; }

    [JsonPropertyName("tagillahelperagro")]
    public required BotChancesData TagillaHelperAgro { get; set; }

    [JsonPropertyName("default")]
    public required BotChancesData Default { get; set; }

    public IEnumerable<BotChancesData> GetAllBots()
    {
        return GetNamedBots().Select(bot => bot.Data);
    }

    public BotChancesData? GetBot(string name)
    {
        return GetNamedBots().FirstOrDefault(bot => bot.Name == name).Data;
    }

    public IEnumerable<(string Name, BotChancesData Data)> GetNamedBots()
    {
        yield return (nameof(PmcUsec), PmcUsec);
        yield return (nameof(PmcBear), PmcBear);
        yield return (nameof(Scav), Scav);
        yield return (nameof(BossBoar), BossBoar);
        yield return (nameof(BossBoarSniper), BossBoarSniper);
        yield return (nameof(BossBully), BossBully);
        yield return (nameof(BossGluhar), BossGluhar);
        yield return (nameof(BossKilla), BossKilla);
        yield return (nameof(BossKillaAgro), BossKillaAgro);
        yield return (nameof(BossKnight), BossKnight);
        yield return (nameof(BossKojaniy), BossKojaniy);
        yield return (nameof(BossKolontay), BossKolontay);
        yield return (nameof(BossSanitar), BossSanitar);
        yield return (nameof(BossTagilla), BossTagilla);
        yield return (nameof(BossTagillaAgro), BossTagillaAgro);
        yield return (nameof(BossPartisan), BossPartisan);
        yield return (nameof(BossZryachiy), BossZryachiy);
        yield return (nameof(FollowerBigPipe), FollowerBigPipe);
        yield return (nameof(FollowerBirdeye), FollowerBirdeye);
        yield return (nameof(SectantPriest), SectantPriest);
        yield return (nameof(SectantWarrior), SectantWarrior);
        yield return (nameof(ExUsec), ExUsec);
        yield return (nameof(PmcBot), PmcBot);
        yield return (nameof(AssaultTutorial), AssaultTutorial);
        yield return (nameof(BlackDivision), BlackDivision);
        yield return (nameof(BossBullyBlackDiv), BossBullyBlackDiv);
        yield return (nameof(BossWedge), BossWedge);
        yield return (nameof(BossWedgeLab), BossWedgeLab);
        yield return (nameof(ExUsecFree), ExUsecFree);
        yield return (nameof(FollowerBullyBlackDiv), FollowerBullyBlackDiv);
        yield return (nameof(FollowerWedgeLab), FollowerWedgeLab);
        yield return (nameof(PmcBotBlackDiv), PmcBotBlackDiv);
        yield return (nameof(Sentry), Sentry);
        yield return (nameof(Vsrf), Vsrf);
        yield return (nameof(VsrfSniper), VsrfSniper);
        yield return (nameof(FollowerBoar), FollowerBoar);
        yield return (nameof(FollowerBoarClose1), FollowerBoarClose1);
        yield return (nameof(FollowerBoarClose2), FollowerBoarClose2);
        yield return (nameof(FollowerBully), FollowerBully);
        yield return (nameof(FollowerGluharAssault), FollowerGluharAssault);
        yield return (nameof(FollowerGluharScout), FollowerGluharScout);
        yield return (nameof(FollowerGluharSecurity), FollowerGluharSecurity);
        yield return (nameof(FollowerKojaniy), FollowerKojaniy);
        yield return (nameof(FollowerKolontayAssault), FollowerKolontayAssault);
        yield return (nameof(FollowerKolontaySecurity), FollowerKolontaySecurity);
        yield return (nameof(FollowerSanitar), FollowerSanitar);
        yield return (nameof(FollowerTagilla), FollowerTagilla);
        yield return (nameof(FollowerZryachiy), FollowerZryachiy);
        yield return (nameof(TagillaHelperAgro), TagillaHelperAgro);
        yield return (nameof(Default), Default);
    }
}

public class AmmoTierData
{
    [JsonPropertyName("scavAmmo")]
    public Dictionary<string, Dictionary<MongoId, double>> ScavAmmo { get; set; }

    [JsonPropertyName("pmcAmmo")]
    public Dictionary<string, Dictionary<MongoId, double>> PmcAmmo { get; set; }

    [JsonPropertyName("bossAmmo")]
    public Dictionary<string, Dictionary<MongoId, double>> BossAmmo { get; set; }

    public Dictionary<string, Dictionary<MongoId, double>>? GetAmmo(string name)
    {
        return GetAmmoGroups().FirstOrDefault(group => group.Name == name).Data;
    }

    public IEnumerable<(string Name, Dictionary<string, Dictionary<MongoId, double>> Data)> GetAmmoGroups()
    {
        yield return (nameof(ScavAmmo), ScavAmmo);
        yield return (nameof(PmcAmmo), PmcAmmo);
        yield return (nameof(BossAmmo), BossAmmo);
    }
}

public class AppearanceTierData
{
    [JsonPropertyName("pmcUSEC")]
    public Dictionary<string, Appearance> PmcUsec { get; set; }

    [JsonPropertyName("pmcBEAR")]
    public Dictionary<string, Appearance> PmcBear { get; set; }

    [JsonPropertyName("springEarly")]
    public SeasonAppearance SpringEarly { get; set; }

    [JsonPropertyName("spring")]
    public SeasonAppearance Spring { get; set; }

    [JsonPropertyName("summer")]
    public SeasonAppearance Summer { get; set; }

    [JsonPropertyName("autumn")]
    public SeasonAppearance Autumn { get; set; }

    [JsonPropertyName("winter")]
    public SeasonAppearance Winter { get; set; }

    public IEnumerable<(string Name, Dictionary<string, Appearance> Data)> GetAppearances()
    {
        yield return (nameof(PmcUsec), PmcUsec);
        yield return (nameof(PmcBear), PmcBear);

        foreach (var (name, season) in GetSeasons())
        {
            yield return ($"{name}-{nameof(SeasonAppearance.PmcUsec)}", season.PmcUsec);
            yield return ($"{name}-{nameof(SeasonAppearance.PmcBear)}", season.PmcBear);
        }
    }

    private IEnumerable<(string Name, SeasonAppearance Data)> GetSeasons()
    {
        yield return (nameof(SpringEarly), SpringEarly);
        yield return (nameof(Spring), Spring);
        yield return (nameof(Summer), Summer);
        yield return (nameof(Autumn), Autumn);
        yield return (nameof(Winter), Winter);
    }

    public static IEnumerable<(string Name, Dictionary<MongoId, double> Weights)> GetSlots(Appearance appearance)
    {
        yield return ("body", appearance.Body);
        yield return ("feet", appearance.Feet);
        yield return ("hands", appearance.Hands);
        yield return ("head", appearance.Head);
        yield return ("voice", appearance.Voice);
    }
}

public class SeasonAppearance
{
    [JsonPropertyName("pmcUSEC")]
    public Dictionary<string, Appearance> PmcUsec { get; set; }

    [JsonPropertyName("pmcBEAR")]
    public Dictionary<string, Appearance> PmcBear { get; set; }
}
