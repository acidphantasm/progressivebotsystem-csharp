namespace ProgressiveBotSystem.Constants;

using System.Collections.Frozen;

public class AlwaysDisabledBots
{
    private const string BossLegion = "bosslegion";
    private const string BossPunisher = "bosspunisher";
    private const string BossUntarLeader = "bossuntarlead";
    private const string BossUntarOfficer = "bossuntarofficer";
    private const string FollowerUntar = "followeruntar";
    private const string FollowerUntarMarksman = "followeruntarmarksman";

    public static FrozenSet<string> Roles { get; } = new[]
    {
        BossLegion,
        BossPunisher,
        BossUntarLeader,
        BossUntarOfficer,
        FollowerUntar,
        FollowerUntarMarksman,
    }.ToFrozenSet(StringComparer.Ordinal);
}

public class BossBots
{
    private const string BossBoar = "bossboar";
    private const string BossBully = "bossbully";
    private const string BossGluhar = "bossgluhar";
    private const string BossKilla = "bosskilla";
    private const string BossKojaniy = "bosskojaniy";
    private const string BossKolontay = "bosskolontay";
    private const string BossPartisan = "bosspartisan";
    private const string BossSanitar = "bosssanitar";
    private const string BossTagilla = "bosstagilla";
    private const string BossZryachiy = "bosszryachiy";
    private const string BossKnight = "bossknight";
    private const string FollowerBigPipe = "followerbigpipe";
    private const string FollowerBirdEye = "followerbirdeye";
    private const string BossLegion = "bosslegion";
    private const string BossPunisher = "bosspunisher";
    private const string Boss = "boss";
    private const string BossKillaAgro = "bosskillaagro";
    private const string BossTagillaAgro = "bosstagillaagro";

    public static FrozenSet<string> Roles { get; } = new[]
    {
        BossBoar,
        BossBully,
        BossGluhar,
        BossKilla,
        BossKojaniy,
        BossKolontay,
        BossPartisan,
        BossSanitar,
        BossTagilla,
        BossZryachiy,
        BossKnight,
        FollowerBigPipe,
        FollowerBirdEye,
        BossLegion,
        BossPunisher,
        Boss,
        BossKillaAgro,
        BossTagillaAgro,
    }.ToFrozenSet(StringComparer.Ordinal);
}

public class FollowerBots
{
    private const string FollowerBossBoarSniper = "bossboarsniper";
    private const string FollowerBoar = "followerboar";
    private const string FollowerBoarClose1 = "followerboarclose1";
    private const string FollowerBoarClose2 = "followerboarclose2";
    private const string FollowerBully = "followerbully";
    private const string FollowerGluharAssault = "followergluharassault";
    private const string FollowerGluharScout = "followergluharscout";
    private const string FollowerGluharSnipe = "followergluharsnipe";
    private const string FollowerGluharSecurity = "followergluharsecurity";
    private const string FollowerKojaniy = "followerkojaniy";
    private const string FollowerKolontayAssault = "followerkolontayassault";
    private const string FollowerKolontaySecurity = "followerkolontaysecurity";
    private const string FollowerSanitar = "followersanitar";
    private const string FollowerTagilla = "followertagilla";
    private const string FollowerZryachiy = "followerzryachiy";
    private const string Follower = "follower";
    private const string TagillaHelperAgro = "tagillahelperagro";

    public static FrozenSet<string> Roles { get; } = new[]
    {
        FollowerBossBoarSniper,
        FollowerBoar,
        FollowerBoarClose1,
        FollowerBoarClose2,
        FollowerBully,
        FollowerGluharAssault,
        FollowerGluharScout,
        FollowerGluharSnipe,
        FollowerGluharSecurity,
        FollowerKojaniy,
        FollowerKolontayAssault,
        FollowerKolontaySecurity,
        FollowerSanitar,
        FollowerTagilla,
        FollowerZryachiy,
        Follower,
        TagillaHelperAgro,
    }.ToFrozenSet(StringComparer.Ordinal);
}

public class SpecialBots
{
    private const string ArenaFighter = "arenafighter";
    private const string ArenaFighterEvent = "arenafighterevent";
    private const string ExUsec = "exusec";
    private const string PmcBot = "pmcbot";
    private const string SectantPriest = "sectantpriest";
    private const string SectantWarrior = "sectantwarrior";

    public static FrozenSet<string> Roles { get; } = new[]
    {
        ArenaFighter,
        ArenaFighterEvent,
        ExUsec,
        PmcBot,
        SectantPriest,
        SectantWarrior,
    }.ToFrozenSet(StringComparer.Ordinal);
}

public class PmcBots
{
    private const string PmcUsec = "pmcusec";
    private const string PmcBear = "pmcbear";
    private const string Usec = "usec";
    private const string Bear = "bear";
    private const string Pmc = "pmc";

    public static FrozenSet<string> Roles { get; } = new[]
    {
        PmcUsec,
        PmcBear,
        Usec,
        Bear,
        Pmc,
    }.ToFrozenSet(StringComparer.Ordinal);
}

public class ScavBots
{
    private const string Assault = "assault";
    private const string AssaultGroup = "assaultgroup";
    private const string CrazyAssault = "crazyassault";
    private const string CrazyAssaultEvent = "crazyassaultevent";
    private const string CursedAssault = "cursedassault";
    private const string Marksman = "marksman";

    public static FrozenSet<string> Roles { get; } = new[]
    {
        Assault,
        AssaultGroup,
        CrazyAssault,
        CrazyAssaultEvent,
        CursedAssault,
        Marksman,
    }.ToFrozenSet(StringComparer.Ordinal);
}

public class EventBots
{
    private const string Gifter = "gifter";
    private const string Zombie = "zombie";
    private const string InfectedAssault = "infectedassault";
    private const string InfectedCivil = "infectedcivil";
    private const string InfectedLaborant = "infectedlaborant";
    private const string InfectedPmc = "infectedpmc";
    private const string InfectedTagilla = "infectedtagilla";
    private const string PeacefullZryachiyEvent = "peacefullzryachiyevent";
    private const string Peacemaker = "peacemaker";
    private const string RavangeZryachiyEvent = "ravangezryachiyevent";
    private const string SectactPriestEvent = "sectactpriestevent";
    private const string SectantOni = "sectantoni";
    private const string SectantPredvestnik = "sectantpredvestnik";
    private const string SectantPrizrak = "sectantprizrak";
    private const string ShooterBtr = "shooterbtr";
    private const string Skier = "skier";
    private const string SpiritSpring = "springspring";
    private const string SpiritWinter = "spiritwinter";
    private const string Test = "test";
    private const string FollowerTest = "followertest";
    private const string BossTest = "bosstest";

    public static FrozenSet<string> Roles { get; } = new[]
    {
        Gifter,
        Zombie,
        InfectedAssault,
        InfectedCivil,
        InfectedLaborant,
        InfectedPmc,
        InfectedTagilla,
        PeacefullZryachiyEvent,
        Peacemaker,
        RavangeZryachiyEvent,
        SectactPriestEvent,
        SectantOni,
        SectantPredvestnik,
        SectantPrizrak,
        ShooterBtr,
        Skier,
        SpiritSpring,
        SpiritWinter,
        Test,
        FollowerTest,
        BossTest,
    }.ToFrozenSet(StringComparer.Ordinal);
}
