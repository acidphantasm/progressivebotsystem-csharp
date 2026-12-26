using System.Text.Json.Serialization;
using ProgressiveBotSystem.Models.Enums;

namespace ProgressiveBotSystem.Models;

public class ApbsServerConfig
{
    [JsonPropertyName("usePreset")]
    public bool UsePreset { get; set; }

    [JsonPropertyName("presetName")]
    public string PresetName { get; set; } = "";

    [JsonPropertyName("compatibilityConfig")]
    public ModCompatibilityConfig CompatibilityConfig { get; set; } = new();

    [JsonPropertyName("normalizedHealthPool")]
    public NormalizeHealthConfig NormalizedHealthPool { get; set; } = new();

    [JsonPropertyName("playerScavConfig")]
    public PlayerScavConfig PlayerScavConfig { get; set; } = new();

    [JsonPropertyName("generalConfig")]
    public GeneralConfig GeneralConfig { get; set; } = new();

    [JsonPropertyName("pmcBots")]
    public PmcBotData PmcBots { get; set; } = new();

    [JsonPropertyName("scavBots")]
    public ScavBotData ScavBots { get; set; } = new();

    [JsonPropertyName("bossBots")]
    public GeneralBotData<BossPlateChanceConfig> BossBots { get; set; } =
        new()
        {
            ResourceRandomization = new ResourceRandomizationConfig
            {
                Enable = true,
                FoodRateMaxChance = 50,
                FoodRateUsagePercent = 50,
                MedRateMaxChance = 50,
                MedRateUsagePercent = 50,
            },
            WeaponDurability = new WeaponDurabilityConfig
            {
                Enable = true,
                Min = 90,
                Max = 100,
                MinDelta = 0,
                MaxDelta = 5,
                MinLimitPercent = 85,
                EnhancementChance = 0,
            },
            ArmourDurability = new ArmourDurabilityConfig
            {
                Enable = true,
                Min = 90,
                Max = 100,
                MinDelta = 0,
                MaxDelta = 5,
                MinLimitPercent = 85,
            },
            LootConfig = new LootConfig { Enable = true },
            RerollConfig = new EnableChance { Enable = true, Chance = 50 },
        };

    [JsonPropertyName("followerBots")]
    public FollowerBotData FollowerBots { get; set; } =
        new()
        {
            ResourceRandomization = new ResourceRandomizationConfig
            {
                Enable = true,
                FoodRateMaxChance = 25,
                FoodRateUsagePercent = 25,
                MedRateMaxChance = 25,
                MedRateUsagePercent = 25,
            },
            WeaponDurability = new WeaponDurabilityConfig
            {
                Enable = true,
                Min = 90,
                Max = 100,
                MinDelta = 0,
                MaxDelta = 15,
                MinLimitPercent = 75,
                EnhancementChance = 0,
            },
            ArmourDurability = new ArmourDurabilityConfig
            {
                Enable = true,
                Min = 90,
                Max = 100,
                MinDelta = 0,
                MaxDelta = 15,
                MinLimitPercent = 75,
            },
            LootConfig = new LootConfig { Enable = true },
            RerollConfig = new EnableChance { Enable = true, Chance = 50 },
        };

    [JsonPropertyName("specialBots")]
    public GeneralBotData<PlateChanceConfig> SpecialBots { get; set; } =
        new()
        {
            ResourceRandomization = new ResourceRandomizationConfig
            {
                Enable = true,
                FoodRateMaxChance = 15,
                FoodRateUsagePercent = 25,
                MedRateMaxChance = 15,
                MedRateUsagePercent = 25,
            },
            WeaponDurability = new WeaponDurabilityConfig
            {
                Enable = true,
                Min = 90,
                Max = 100,
                MinDelta = 0,
                MaxDelta = 10,
                MinLimitPercent = 80,
                EnhancementChance = 0,
            },
            ArmourDurability = new ArmourDurabilityConfig
            {
                Enable = true,
                Min = 90,
                Max = 100,
                MinDelta = 0,
                MaxDelta = 10,
                MinLimitPercent = 80,
            },
            LootConfig = new LootConfig { Enable = true },
            RerollConfig = new EnableChance { Enable = true, Chance = 50 },
        };

    [JsonPropertyName("levelPickingMode")]
    public BotLevelPickingMode LevelPickingMode { get; set; } = BotLevelPickingMode.Weighted;

    [JsonPropertyName("customLevelDeltas")]
    public CustomLevelDelta CustomLevelDeltas { get; set; } = new();

    [JsonPropertyName("customScavLevelDeltas")]
    public CustomLevelDelta CustomScavLevelDeltas { get; set; } = new();

    [JsonPropertyName("customLevelWeights")]
    public CustomLevelWeight CustomLevelWeights { get; set; } = new();

    [JsonPropertyName("customScavLevelWeights")]
    public CustomLevelWeight CustomScavLevelWeights { get; set; } = new();

    [JsonPropertyName("debug")]
    public DebugSettings Debug { get; set; } = new();

    [JsonPropertyName("configAppSettings")]
    public ConfigAppSettings ConfigAppSettings { get; set; } = new();

    public PlateChanceConfig GetPlateChances(BotRoleGroup group)
    {
        return group switch
        {
            BotRoleGroup.Pmc => PmcBots.PlateChances,
            BotRoleGroup.Scav => ScavBots.PlateChances,
            BotRoleGroup.Boss => BossBots.PlateChances,
            BotRoleGroup.Follower => FollowerBots.PlateChances,
            BotRoleGroup.Special => SpecialBots.PlateChances,
            _ => throw new ArgumentOutOfRangeException(nameof(group)),
        };
    }
}

public class DebugSettings
{
    [JsonPropertyName("enableBotEquipmentLog")]
    public bool EnableBotEquipmentLog { get; set; } = true;

    [JsonPropertyName("enableDebugLog")]
    public bool EnableDebugLog { get; set; }

    [JsonPropertyName("bypassModImportValidation")]
    public bool BypassModImportValidation { get; set; }

    [JsonPropertyName("modImportTuning")]
    public ModImportTuning ModImportTuning { get; set; } = new();
}

public class ModImportTuning
{
    [JsonPropertyName("enableModImportTuningSuccessLogs")]
    public bool EnableModImportTuningSuccessLogs { get; set; }

    [JsonPropertyName("botTypeToCheck")]
    public string BotTypeToCheck { get; set; } = "pmc";

    [JsonPropertyName("tierToCheck")]
    public int TierToCheck { get; set; } = 3;
}

public class PlayerScavConfig
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("usePmcSkills")]
    public bool UsePmcSkills { get; set; }

    [JsonPropertyName("writebackSkillsToPmc")]
    public bool WritebackSkillsToPmc { get; set; }

    [JsonPropertyName("allowBossRegeneration")]
    public bool AllowBossRegeneration { get; set; }

    [JsonPropertyName("chance")]
    public int Chance { get; set; } = 5;

    [JsonPropertyName("useBossHealth")]
    public bool UseBossHealth { get; set; }

    [JsonPropertyName("allowedBosses")]
    public List<string> AllowedBosses { get; set; } = [];
}

public class GeneralBotData<TPlateChanceConfig>
    where TPlateChanceConfig : PlateChanceConfig, new()
{
    [JsonPropertyName("plateChances")]
    public TPlateChanceConfig PlateChances { get; set; } = new();

    [JsonPropertyName("enable")]
    public bool Enable { get; set; } = true;

    [JsonPropertyName("resourceRandomization")]
    public ResourceRandomizationConfig ResourceRandomization { get; set; } = new();

    [JsonPropertyName("weaponDurability")]
    public WeaponDurabilityConfig WeaponDurability { get; set; } = new();

    [JsonPropertyName("armourDurability")]
    public ArmourDurabilityConfig ArmourDurability { get; set; } = new();

    [JsonPropertyName("lootConfig")]
    public LootConfig LootConfig { get; set; } = new();

    [JsonPropertyName("rerollConfig")]
    public EnableChance RerollConfig { get; set; } = new();

    [JsonPropertyName("toploadConfig")]
    public ToploadConfig ToploadConfig { get; set; } = new();

    [JsonPropertyName("skipBackPlateIfMissingFrontPlate")]
    public bool SkipBackPlateIfMissingFrontPlate { get; set; }

    [JsonPropertyName("limitPlateClassToFrontPlateClass")]
    public bool LimitPlateClassToFrontPlateClass { get; set; }
}

public class FollowerBotData : GeneralBotData<PlateChanceConfig>
{
    [JsonPropertyName("useDefaultFollowerData")]
    public bool UseDefaultFollowerData { get; set; }
}

public class PmcBotData
{
    [JsonPropertyName("plateChances")]
    public PmcPlateChanceConfig PlateChances { get; set; } = new();

    [JsonPropertyName("enable")]
    public bool Enable { get; set; } = true;

    [JsonPropertyName("resourceRandomization")]
    public ResourceRandomizationConfig ResourceRandomization { get; set; } =
        new()
        {
            Enable = true,
            FoodRateMaxChance = 10,
            FoodRateUsagePercent = 33,
            MedRateMaxChance = 10,
            MedRateUsagePercent = 33,
        };

    [JsonPropertyName("weaponDurability")]
    public WeaponDurabilityConfig WeaponDurability { get; set; } =
        new()
        {
            Enable = true,
            Min = 95,
            Max = 100,
            MinDelta = 0,
            MaxDelta = 5,
            MinLimitPercent = 90,
            EnhancementChance = 10,
        };

    [JsonPropertyName("armourDurability")]
    public ArmourDurabilityConfig ArmourDurability { get; set; } =
        new()
        {
            Enable = true,
            Min = 95,
            Max = 100,
            MinDelta = 0,
            MaxDelta = 5,
            MinLimitPercent = 90,
        };

    [JsonPropertyName("lootConfig")]
    public LootConfig LootConfig { get; set; } = new() { Enable = false, Blacklist = [] };

    [JsonPropertyName("rerollConfig")]
    public EnableChance RerollConfig { get; set; } = new() { Enable = false, Chance = 50 };

    [JsonPropertyName("toploadConfig")]
    public ToploadConfig ToploadConfig { get; set; } =
        new()
        {
            Enable = true,
            Chance = 30,
            Percent = 30,
        };

    [JsonPropertyName("skipBackPlateIfMissingFrontPlate")]
    public bool SkipBackPlateIfMissingFrontPlate { get; set; } = true;

    [JsonPropertyName("limitPlateClassToFrontPlateClass")]
    public bool LimitPlateClassToFrontPlateClass { get; set; } = true;

    [JsonPropertyName("questConfig")]
    public EnableChance QuestConfig { get; set; } = new() { Enable = true, Chance = 5 };

    [JsonPropertyName("povertyConfig")]
    public EnableChance PovertyConfig { get; set; } = new() { Enable = true, Chance = 5 };

    [JsonPropertyName("additionalOptions")]
    public PmcSpecificConfig AdditionalOptions { get; set; } = new();

    [JsonPropertyName("secrets")]
    public PmcSecrets Secrets { get; set; } = new();
}

public class ScavBotData
{
    [JsonPropertyName("plateChances")]
    public ScavPlateChanceConfig PlateChances { get; set; } = new();

    [JsonPropertyName("enable")]
    public bool Enable { get; set; } = true;

    [JsonPropertyName("resourceRandomization")]
    public ResourceRandomizationConfig ResourceRandomization { get; set; } =
        new()
        {
            Enable = true,
            FoodRateMaxChance = 10,
            FoodRateUsagePercent = 10,
            MedRateMaxChance = 10,
            MedRateUsagePercent = 10,
        };

    [JsonPropertyName("weaponDurability")]
    public WeaponDurabilityConfig WeaponDurability { get; set; } =
        new()
        {
            Enable = true,
            Min = 70,
            Max = 90,
            MinDelta = 5,
            MaxDelta = 20,
            MinLimitPercent = 50,
            EnhancementChance = 1,
        };

    [JsonPropertyName("armourDurability")]
    public ArmourDurabilityConfig ArmourDurability { get; set; } =
        new()
        {
            Enable = true,
            Min = 70,
            Max = 90,
            MinDelta = 5,
            MaxDelta = 20,
            MinLimitPercent = 50,
        };

    [JsonPropertyName("lootConfig")]
    public LootConfig LootConfig { get; set; } = new() { Enable = true, Blacklist = [] };

    [JsonPropertyName("rerollConfig")]
    public EnableChance RerollConfig { get; set; } = new() { Enable = true, Chance = 50 };

    [JsonPropertyName("toploadConfig")]
    public ToploadConfig ToploadConfig { get; set; } =
        new()
        {
            Enable = false,
            Chance = 30,
            Percent = 30,
        };

    [JsonPropertyName("skipBackPlateIfMissingFrontPlate")]
    public bool SkipBackPlateIfMissingFrontPlate { get; set; }

    [JsonPropertyName("limitPlateClassToFrontPlateClass")]
    public bool LimitPlateClassToFrontPlateClass { get; set; }

    [JsonPropertyName("keyConfig")]
    public KeyConfig KeyConfig { get; set; } = new();

    [JsonPropertyName("additionalOptions")]
    public ScavSpecificConfig AdditionalOptions { get; set; } = new();

    [JsonPropertyName("secrets")]
    public ScavSecrets Secrets { get; set; } = new();
}

public class ApbsBlacklistConfig
{
    [JsonPropertyName("weaponBlacklist")]
    public TierBlacklistConfig WeaponBlacklist { get; set; } = new();

    [JsonPropertyName("equipmentBlacklist")]
    public TierBlacklistConfig EquipmentBlacklist { get; set; } = new();

    [JsonPropertyName("ammoBlacklist")]
    public TierBlacklistConfig AmmoBlacklist { get; set; } = new();

    [JsonPropertyName("attachmentBlacklist")]
    public TierBlacklistConfig AttachmentBlacklist { get; set; } = new();

    [JsonPropertyName("clothingBlacklist")]
    public TierBlacklistConfig ClothingBlacklist { get; set; } = new();
}

public class PmcSpecificConfig
{
    [JsonPropertyName("forceArmband")]
    public bool ForceArmband { get; set; }

    [JsonPropertyName("enablePrestiging")]
    public bool EnablePrestiging { get; set; } = true;

    [JsonPropertyName("enablePrestigeAnyLevel")]
    public bool EnablePrestigeLevelRollover { get; set; } = true;

    [JsonPropertyName("prestigeArmbandChance")]
    public int PrestigeArmbandChance { get; set; } = 25;

    [JsonPropertyName("seasonalPmcAppearance")]
    public bool SeasonalPmcAppearance { get; set; } = true;

    [JsonPropertyName("ammoTierSliding")]
    public AmmoTierSlideConfig AmmoTierSliding { get; set; } = new();

    [JsonPropertyName("gameVersionDogtagChance")]
    public int GameVersionDogtagChance { get; set; } = 50;

    [JsonPropertyName("gameVersionWeighting")]
    public GameVersionWeightConfig GameVersionWeighting { get; set; } = new();

    [JsonPropertyName("useGroundZeroSplit")]
    public bool UseGroundZeroSplit { get; set; } = true;
}

public class EnableChance
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("chance")]
    public int Chance { get; set; } = 50;
}

public class ToploadConfig
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("chance")]
    public int Chance { get; set; } = 30;

    [JsonPropertyName("percent")]
    public int Percent { get; set; } = 30;
}

public class ScavSpecificConfig
{
    [JsonPropertyName("armouredRigChance")]
    public int ArmouredRigChance { get; set; } = 50;

    [JsonPropertyName("enableScavAttachmentTiering")]
    public bool EnableScavAttachmentTiering { get; set; }

    [JsonPropertyName("enableScavEqualEquipmentTiering")]
    public bool EnableScavEqualEquipmentTiering { get; set; }
}

public class ResourceRandomizationConfig
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; } = true;

    [JsonPropertyName("foodRateMaxChance")]
    public int FoodRateMaxChance { get; set; } = 10;

    [JsonPropertyName("foodRateUsagePercent")]
    public int FoodRateUsagePercent { get; set; } = 33;

    [JsonPropertyName("medRateMaxChance")]
    public int MedRateMaxChance { get; set; } = 10;

    [JsonPropertyName("medRateUsagePercent")]
    public int MedRateUsagePercent { get; set; } = 33;
}

public class WeaponDurabilityConfig
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; } = true;

    [JsonPropertyName("min")]
    public int Min { get; set; } = 95;

    [JsonPropertyName("max")]
    public int Max { get; set; } = 100;

    [JsonPropertyName("minDelta")]
    public int MinDelta { get; set; }

    [JsonPropertyName("maxDelta")]
    public int MaxDelta { get; set; } = 5;

    [JsonPropertyName("minLimitPercent")]
    public int MinLimitPercent { get; set; } = 90;

    [JsonPropertyName("enhancementChance")]
    public int EnhancementChance { get; set; } = 10;
}

public class ArmourDurabilityConfig
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; } = true;

    [JsonPropertyName("min")]
    public int Min { get; set; } = 95;

    [JsonPropertyName("max")]
    public int Max { get; set; } = 100;

    [JsonPropertyName("minDelta")]
    public int MinDelta { get; set; }

    [JsonPropertyName("maxDelta")]
    public int MaxDelta { get; set; } = 5;

    [JsonPropertyName("minLimitPercent")]
    public int MinLimitPercent { get; set; } = 90;
}

public class LootConfig
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("blacklist")]
    public List<string> Blacklist { get; set; } = [];
}

public class KeyConfig
{
    [JsonPropertyName("addAllKeysToScavs")]
    public bool AddAllKeysToScavs { get; set; }

    [JsonPropertyName("addOnlyMechanicalKeysToScavs")]
    public bool AddOnlyMechanicalKeysToScavs { get; set; }

    [JsonPropertyName("addOnlyKeyCardsToScavs")]
    public bool AddOnlyKeyCardsToScavs { get; set; }

    [JsonPropertyName("keyProbability")]
    public double KeyProbability { get; set; } = 0.15;
}

public class GeneralConfig
{
    [JsonPropertyName("enablePerWeaponTypeAttachmentChances")]
    public bool EnablePerWeaponTypeAttachmentChances { get; set; } = true;

    [JsonPropertyName("enableLooseAmmoOnBots")]
    public bool EnableLooseAmmoOnBots { get; set; } = true;

    [JsonPropertyName("looseAmmoChance")]
    public int LooseAmmoChance { get; set; } = 33;

    [JsonPropertyName("looseAmmoLimit")]
    public int LooseAmmoLimit { get; set; } = 60;

    [JsonPropertyName("enableLargeCapacityMagazineLimit")]
    public bool EnableLargeCapacityMagazineLimit { get; set; } = true;

    [JsonPropertyName("largeCapacityMagazineCount")]
    public int LargeCapacityMagazineCount { get; set; } = 2;

    [JsonPropertyName("forceStock")]
    public bool ForceStock { get; set; }

    [JsonPropertyName("stockButtpadChance")]
    public int StockButtpadChance { get; set; } = 50;

    [JsonPropertyName("forceDustCover")]
    public bool ForceDustCover { get; set; }

    [JsonPropertyName("forceScopeSlot")]
    public bool ForceScopeSlot { get; set; }

    [JsonPropertyName("forceMuzzle")]
    public bool ForceMuzzle { get; set; }

    [JsonPropertyName("muzzleChance")]
    public List<int> MuzzleChance { get; set; } = [10, 25, 40, 55, 65, 75, 75];

    [JsonPropertyName("forceChildrenMuzzle")]
    public bool ForceChildrenMuzzle { get; set; }

    [JsonPropertyName("forceWeaponModLimits")]
    public bool ForceWeaponModLimits { get; set; } = true;

    [JsonPropertyName("handguardOpticChance")]
    public int HandguardOpticChance { get; set; } = 10;

    [JsonPropertyName("scopeLimit")]
    public int ScopeLimit { get; set; } = 2;

    [JsonPropertyName("tacticalLimit")]
    public int TacticalLimit { get; set; } = 1;

    [JsonPropertyName("onlyChads")]
    public bool OnlyChads { get; set; }

    [JsonPropertyName("tarkovAndChill")]
    public bool TarkovAndChill { get; set; }

    [JsonPropertyName("blickyMode")]
    public bool BlickyMode { get; set; }

    [JsonPropertyName("enableT7Thermals")]
    public bool EnableT7Thermals { get; set; }

    [JsonPropertyName("startTier")]
    public int StartTier { get; set; } = 6;

    [JsonPropertyName("mapRangeWeighting")]
    public MapRangeWeights MapRangeWeighting { get; set; } = new();

    [JsonPropertyName("plateClasses")]
    public PlateClasses PlateClasses { get; set; } = new();
}

public class MapRangeWeights
{
    [JsonPropertyName("bigmap")]
    public LongShortRange Bigmap { get; set; } = new() { LongRange = 20, ShortRange = 80 };

    [JsonPropertyName("RezervBase")]
    public LongShortRange RezervBase { get; set; } = new() { LongRange = 20, ShortRange = 80 };

    [JsonPropertyName("laboratory")]
    public LongShortRange Laboratory { get; set; } = new() { LongRange = 10, ShortRange = 90 };

    [JsonPropertyName("factory4_night")]
    public LongShortRange Factory4Night { get; set; } = new() { LongRange = 5, ShortRange = 95 };

    [JsonPropertyName("factory4_day")]
    public LongShortRange Factory4Day { get; set; } = new() { LongRange = 5, ShortRange = 95 };

    [JsonPropertyName("Interchange")]
    public LongShortRange Interchange { get; set; } = new() { LongRange = 20, ShortRange = 80 };

    [JsonPropertyName("Sandbox")]
    public LongShortRange Sandbox { get; set; } = new() { LongRange = 15, ShortRange = 85 };

    [JsonPropertyName("Sandbox_high")]
    public LongShortRange SandboxHigh { get; set; } = new() { LongRange = 15, ShortRange = 85 };

    [JsonPropertyName("Woods")]
    public LongShortRange Woods { get; set; } = new() { LongRange = 60, ShortRange = 40 };

    [JsonPropertyName("Shoreline")]
    public LongShortRange Shoreline { get; set; } = new() { LongRange = 50, ShortRange = 50 };

    [JsonPropertyName("Lighthouse")]
    public LongShortRange Lighthouse { get; set; } = new() { LongRange = 30, ShortRange = 70 };

    [JsonPropertyName("TarkovStreets")]
    public LongShortRange TarkovStreets { get; set; } = new() { LongRange = 20, ShortRange = 80 };

    [JsonPropertyName("Labyrinth")]
    public LongShortRange Labyrinth { get; set; } = new() { LongRange = 5, ShortRange = 95 };

    public LongShortRange this[string? key]
    {
        get
        {
            return key switch
            {
                "bigmap" => Bigmap,
                "RezervBase" => RezervBase,
                "laboratory" => Laboratory,
                "factory4_night" => Factory4Night,
                "factory4_day" => Factory4Day,
                "Interchange" => Interchange,
                "Sandbox" => Sandbox,
                "Sandbox_high" => SandboxHigh,
                "Woods" => Woods,
                "Shoreline" => Shoreline,
                "Lighthouse" => Lighthouse,
                "TarkovStreets" => TarkovStreets,
                "Labyrinth" => Labyrinth,
                _ => new LongShortRange { LongRange = 10, ShortRange = 90 },
            };
        }
    }

    internal Dictionary<string, LongShortRange> ToDictionary()
    {
        return new Dictionary<string, LongShortRange>
        {
            ["bigmap"] = Bigmap,
            ["RezervBase"] = RezervBase,
            ["laboratory"] = Laboratory,
            ["factory4_night"] = Factory4Night,
            ["factory4_day"] = Factory4Day,
            ["Interchange"] = Interchange,
            ["Sandbox"] = Sandbox,
            ["Sandbox_high"] = SandboxHigh,
            ["Woods"] = Woods,
            ["Shoreline"] = Shoreline,
            ["Lighthouse"] = Lighthouse,
            ["TarkovStreets"] = TarkovStreets,
            ["Labyrinth"] = Labyrinth,
        };
    }
}

public class LongShortRange
{
    [JsonPropertyName("LongRange")]
    public double LongRange { get; set; } = 20;

    [JsonPropertyName("ShortRange")]
    public double ShortRange { get; set; } = 80;

    public Dictionary<string, double> ToDictionary()
    {
        return new Dictionary<string, double>(2) { ["LongRange"] = LongRange, ["ShortRange"] = ShortRange };
    }
}

public enum BotRoleGroup
{
    Pmc,
    Scav,
    Boss,
    Follower,
    Special,
}

public class PlateChanceConfig
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("mainPlateChance")]
    public List<int> MainPlateChance { get; set; } = [75, 75, 75, 75, 75, 75, 75];

    [JsonPropertyName("sidePlateChance")]
    public List<int> SidePlateChance { get; set; } = [50, 50, 50, 50, 50, 50, 50];
}

public class PmcPlateChanceConfig : PlateChanceConfig
{
    public PmcPlateChanceConfig()
    {
        MainPlateChance = [65, 75, 90, 90, 95, 100, 100];
        SidePlateChance = [15, 25, 35, 55, 75, 95, 100];
    }
}

public class ScavPlateChanceConfig : PlateChanceConfig
{
    public ScavPlateChanceConfig()
    {
        MainPlateChance = [25, 25, 25, 25, 25, 25, 25];
        SidePlateChance = [10, 10, 10, 10, 10, 10, 10];
    }
}

public class BossPlateChanceConfig : PlateChanceConfig
{
    public BossPlateChanceConfig()
    {
        MainPlateChance = [90, 90, 90, 90, 90, 90, 90];
        SidePlateChance = [75, 75, 75, 75, 75, 75, 75];
    }
}

public class PlateClasses
{
    [JsonPropertyName("pmc")]
    public PlateClassList Pmc { get; set; } =
        new()
        {
            Tier1 = DefaultPmcTier(
                new Dictionary<string, double>
                {
                    ["2"] = 0,
                    ["3"] = 90,
                    ["4"] = 10,
                    ["5"] = 0,
                    ["6"] = 0,
                }
            ),
            Tier2 = DefaultPmcTier(
                new Dictionary<string, double>
                {
                    ["2"] = 0,
                    ["3"] = 55,
                    ["4"] = 44,
                    ["5"] = 1,
                    ["6"] = 0,
                }
            ),
            Tier3 = DefaultPmcTier(
                new Dictionary<string, double>
                {
                    ["2"] = 0,
                    ["3"] = 5,
                    ["4"] = 60,
                    ["5"] = 34,
                    ["6"] = 1,
                }
            ),
            Tier4 = DefaultPmcTier(
                new Dictionary<string, double>
                {
                    ["2"] = 0,
                    ["3"] = 0,
                    ["4"] = 15,
                    ["5"] = 80,
                    ["6"] = 5,
                }
            ),
            Tier5 = DefaultPmcTier(
                new Dictionary<string, double>
                {
                    ["2"] = 0,
                    ["3"] = 0,
                    ["4"] = 0,
                    ["5"] = 90,
                    ["6"] = 10,
                }
            ),
            Tier6 = DefaultPmcTier(
                new Dictionary<string, double>
                {
                    ["2"] = 0,
                    ["3"] = 0,
                    ["4"] = 0,
                    ["5"] = 85,
                    ["6"] = 15,
                }
            ),
            Tier7 = DefaultPmcTier(
                new Dictionary<string, double>
                {
                    ["2"] = 0,
                    ["3"] = 0,
                    ["4"] = 0,
                    ["5"] = 80,
                    ["6"] = 20,
                }
            ),
        };

    [JsonPropertyName("scav")]
    public PlateClassList Scav { get; set; } =
        new()
        {
            Tier1 = DefaultScavTier(),
            Tier2 = DefaultScavTier(),
            Tier3 = DefaultScavTier(),
            Tier4 = DefaultScavTier(),
            Tier5 = DefaultScavTier(),
            Tier6 = DefaultScavTier(),
            Tier7 = DefaultScavTier(),
        };

    [JsonPropertyName("bossAndSpecial")]
    public PlateClassList BossAndSpecial { get; set; } =
        new()
        {
            Tier1 = DefaultBossTier(),
            Tier2 = DefaultBossTier(),
            Tier3 = DefaultBossTier(),
            Tier4 = DefaultBossTier(),
            Tier5 = DefaultBossTier(),
            Tier6 = DefaultBossTier(),
            Tier7 = DefaultBossTier(),
        };

    private static Dictionary<string, Dictionary<string, double>> DefaultPmcTier(Dictionary<string, double> weights)
    {
        return new Dictionary<string, Dictionary<string, double>>
        {
            ["front_plate"] = weights,
            ["back_plate"] = weights,
            ["left_side_plate"] = weights,
            ["right_side_plate"] = weights,
        };
    }

    private static Dictionary<string, Dictionary<string, double>> DefaultScavTier()
    {
        return DefaultPmcTier(
            new Dictionary<string, double>
            {
                ["2"] = 0,
                ["3"] = 85,
                ["4"] = 9,
                ["5"] = 5,
                ["6"] = 1,
            }
        );
    }

    private static Dictionary<string, Dictionary<string, double>> DefaultBossTier()
    {
        return DefaultPmcTier(
            new Dictionary<string, double>
            {
                ["2"] = 0,
                ["3"] = 10,
                ["4"] = 50,
                ["5"] = 35,
                ["6"] = 5,
            }
        );
    }
}

public class PlateClassList
{
    [JsonPropertyName("tier1")]
    public required Dictionary<string, Dictionary<string, double>> Tier1 { get; set; }

    [JsonPropertyName("tier2")]
    public required Dictionary<string, Dictionary<string, double>> Tier2 { get; set; }

    [JsonPropertyName("tier3")]
    public required Dictionary<string, Dictionary<string, double>> Tier3 { get; set; }

    [JsonPropertyName("tier4")]
    public required Dictionary<string, Dictionary<string, double>> Tier4 { get; set; }

    [JsonPropertyName("tier5")]
    public required Dictionary<string, Dictionary<string, double>> Tier5 { get; set; }

    [JsonPropertyName("tier6")]
    public required Dictionary<string, Dictionary<string, double>> Tier6 { get; set; }

    [JsonPropertyName("tier7")]
    public required Dictionary<string, Dictionary<string, double>> Tier7 { get; set; }
}

public class AmmoTierSlideConfig
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("slideAmount")]
    public int SlideAmount { get; set; } = 1;

    [JsonPropertyName("slideChance")]
    public int SlideChance { get; set; } = 33;
}

public class GameVersionWeightConfig
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("standard")]
    public int Standard { get; set; } = 20;

    [JsonPropertyName("leftBehind")]
    public int LeftBehind { get; set; } = 10;

    [JsonPropertyName("prepareForEscape")]
    public int PrepareForEscape { get; set; } = 10;

    [JsonPropertyName("edgeOfDarkness")]
    public int EdgeOfDarkness { get; set; } = 25;

    [JsonPropertyName("unheardEdition")]
    public int UnheardEdition { get; set; } = 10;
}

public class NormalizeHealthConfig
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("setHead")]
    public bool SetHead { get; set; } = true;

    [JsonPropertyName("healthHead")]
    public int HealthHead { get; set; } = 35;

    [JsonPropertyName("setChest")]
    public bool SetChest { get; set; } = true;

    [JsonPropertyName("healthChest")]
    public int HealthChest { get; set; } = 85;

    [JsonPropertyName("setStomach")]
    public bool SetStomach { get; set; } = true;

    [JsonPropertyName("healthStomach")]
    public int HealthStomach { get; set; } = 70;

    [JsonPropertyName("setLeftArm")]
    public bool SetLeftArm { get; set; } = true;

    [JsonPropertyName("healthLeftArm")]
    public int HealthLeftArm { get; set; } = 60;

    [JsonPropertyName("setRightArm")]
    public bool SetRightArm { get; set; } = true;

    [JsonPropertyName("healthRightArm")]
    public int HealthRightArm { get; set; } = 60;

    [JsonPropertyName("setLeftLeg")]
    public bool SetLeftLeg { get; set; } = true;

    [JsonPropertyName("healthLeftLeg")]
    public int HealthLeftLeg { get; set; } = 65;

    [JsonPropertyName("setRightLeg")]
    public bool SetRightLeg { get; set; } = true;

    [JsonPropertyName("healthRightLeg")]
    public int HealthRightLeg { get; set; } = 65;

    [JsonPropertyName("excludedBots")]
    public List<string> ExcludedBots { get; set; } = [];

    [JsonPropertyName("normalizeSkills")]
    public bool NormalizeSkills { get; set; }
}

public class TierBlacklistConfig
{
    [JsonInclude]
    [JsonPropertyName("tier1Blacklist")]
    private List<string> Tier1Blacklist { get; set; } = [];

    [JsonInclude]
    [JsonPropertyName("tier2Blacklist")]
    private List<string> Tier2Blacklist { get; set; } = [];

    [JsonInclude]
    [JsonPropertyName("tier3Blacklist")]
    private List<string> Tier3Blacklist { get; set; } = [];

    [JsonInclude]
    [JsonPropertyName("tier4Blacklist")]
    private List<string> Tier4Blacklist { get; set; } = [];

    [JsonInclude]
    [JsonPropertyName("tier5Blacklist")]
    private List<string> Tier5Blacklist { get; set; } = [];

    [JsonInclude]
    [JsonPropertyName("tier6Blacklist")]
    private List<string> Tier6Blacklist { get; set; } = [];

    [JsonInclude]
    [JsonPropertyName("tier7Blacklist")]
    private List<string> Tier7Blacklist { get; set; } = [];

    public List<string> GetTier(int tier, string? errorMessage = null)
    {
        return tier switch
        {
            1 => Tier1Blacklist,
            2 => Tier2Blacklist,
            3 => Tier3Blacklist,
            4 => Tier4Blacklist,
            5 => Tier5Blacklist,
            6 => Tier6Blacklist,
            7 => Tier7Blacklist,
            _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, errorMessage),
        };
    }
}

public class CustomLevelWeight
{
    private static readonly int[][] _weightDefaults = TierDefaults.WeightDefaults;

    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("broadSharePercent")]
    public int BroadSharePercent { get; set; } = 75;

    [JsonPropertyName("broadTaper")]
    public LevelTaper BroadTaper { get; set; } = LevelTaper.Linear;

    [JsonPropertyName("tier1")]
    public List<WeightedTierChance> Tier1 { get; set; } = BuildDefaultWeights(1);

    [JsonPropertyName("tier2")]
    public List<WeightedTierChance> Tier2 { get; set; } = BuildDefaultWeights(2);

    [JsonPropertyName("tier3")]
    public List<WeightedTierChance> Tier3 { get; set; } = BuildDefaultWeights(3);

    [JsonPropertyName("tier4")]
    public List<WeightedTierChance> Tier4 { get; set; } = BuildDefaultWeights(4);

    [JsonPropertyName("tier5")]
    public List<WeightedTierChance> Tier5 { get; set; } = BuildDefaultWeights(5);

    [JsonPropertyName("tier6")]
    public List<WeightedTierChance> Tier6 { get; set; } = BuildDefaultWeights(6);

    [JsonPropertyName("tier7")]
    public List<WeightedTierChance> Tier7 { get; set; } = BuildDefaultWeights(7);

    public List<WeightedTierChance> this[int tier]
    {
        get
        {
            return tier switch
            {
                1 => Tier1,
                2 => Tier2,
                3 => Tier3,
                4 => Tier4,
                5 => Tier5,
                6 => Tier6,
                7 => Tier7,
                _ => throw new KeyNotFoundException($"Tier '{tier}' not found."),
            };
        }
        set
        {
            switch (tier)
            {
                case 1:
                    Tier1 = value;
                    break;
                case 2:
                    Tier2 = value;
                    break;
                case 3:
                    Tier3 = value;
                    break;
                case 4:
                    Tier4 = value;
                    break;
                case 5:
                    Tier5 = value;
                    break;
                case 6:
                    Tier6 = value;
                    break;
                case 7:
                    Tier7 = value;
                    break;
                default:
                    throw new KeyNotFoundException($"Tier '{tier}' not found.");
            }
        }
    }

    private static List<WeightedTierChance> BuildDefaultWeights(int sourceTier)
    {
        var weights = _weightDefaults[sourceTier - 1];
        var result = new List<WeightedTierChance>(7);

        for (var targetTier = 1; targetTier <= 7; targetTier++)
        {
            result.Add(new WeightedTierChance { Tier = targetTier, Weight = weights[targetTier - 1] });
        }

        return result;
    }
}

public class CustomLevelDelta
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("broadSharePercent")]
    public int BroadSharePercent { get; set; } = 75;

    [JsonPropertyName("broadTaper")]
    public LevelTaper BroadTaper { get; set; } = LevelTaper.Linear;

    [JsonPropertyName("chanceToExceedPercent")]
    public int ChanceToExceedPercent { get; set; } = 10;

    [JsonPropertyName("tier1")]
    public MinMax Tier1 { get; set; } = new() { Min = 79, Max = 15 };

    [JsonPropertyName("tier2")]
    public MinMax Tier2 { get; set; } = new() { Min = 79, Max = 15 };

    [JsonPropertyName("tier3")]
    public MinMax Tier3 { get; set; } = new() { Min = 79, Max = 15 };

    [JsonPropertyName("tier4")]
    public MinMax Tier4 { get; set; } = new() { Min = 79, Max = 15 };

    [JsonPropertyName("tier5")]
    public MinMax Tier5 { get; set; } = new() { Min = 79, Max = 15 };

    [JsonPropertyName("tier6")]
    public MinMax Tier6 { get; set; } = new() { Min = 79, Max = 15 };

    [JsonPropertyName("tier7")]
    public MinMax Tier7 { get; set; } = new() { Min = 79, Max = 15 };

    public MinMax this[int tier]
    {
        get
        {
            return tier switch
            {
                1 => Tier1,
                2 => Tier2,
                3 => Tier3,
                4 => Tier4,
                5 => Tier5,
                6 => Tier6,
                7 => Tier7,
                _ => throw new KeyNotFoundException($"Tier '{tier}' not found."),
            };
        }
        set
        {
            switch (tier)
            {
                case 1:
                    Tier1 = value;
                    break;
                case 2:
                    Tier2 = value;
                    break;
                case 3:
                    Tier3 = value;
                    break;
                case 4:
                    Tier4 = value;
                    break;
                case 5:
                    Tier5 = value;
                    break;
                case 6:
                    Tier6 = value;
                    break;
                case 7:
                    Tier7 = value;
                    break;
                default:
                    throw new KeyNotFoundException($"Tier '{tier}' not found.");
            }
        }
    }
}

public class MinMax
{
    [JsonPropertyName("min")]
    public int Min { get; set; }

    [JsonPropertyName("max")]
    public int Max { get; set; }
}

public class ModCompatibilityConfig
{
    [JsonPropertyName("excludedModImports")]
    public Dictionary<string, HashSet<ModImportCategory>> ExcludedModImports { get; set; } = new();

    [JsonPropertyName("enableModdedWeapons")]
    public bool EnableModdedWeapons { get; set; }

    [JsonPropertyName("useDynamicWeaponWeights")]
    public bool UseDynamicWeaponWeights { get; set; } = true;

    [JsonPropertyName("dynamicWeaponWeightMultipliers")]
    public DynamicWeaponWeightConfig DynamicWeaponWeightMultipliers { get; set; } = new();

    [JsonPropertyName("pmcWeaponWeights")]
    public int PmcWeaponWeights { get; set; } = 80;

    [JsonPropertyName("scavWeaponWeights")]
    public int ScavWeaponWeights { get; set; } = 10;

    [JsonPropertyName("followerWeaponWeights")]
    public int FollowerWeaponWeights { get; set; } = 60;

    [JsonPropertyName("enableModdedAmmoForExistingCalibers")]
    public bool EnableModdedAmmoForExistingCalibers { get; set; }

    [JsonPropertyName("useDynamicAmmoWeights")]
    public bool UseDynamicAmmoWeights { get; set; } = true;

    [JsonPropertyName("dynamicAmmoWeightMultiplier")]
    public double DynamicAmmoWeightMultiplier { get; set; } = 0.5;

    [JsonPropertyName("moddedAmmoWeight")]
    public int ModdedAmmoWeight { get; set; } = 300;

    [JsonPropertyName("enableModdedEquipment")]
    public bool EnableModdedEquipment { get; set; }

    [JsonPropertyName("balanceVariantEquipment")]
    public bool BalanceVariantEquipment { get; set; } = true;

    [JsonPropertyName("forceScavEquipmentWeight")]
    public bool ForceScavEquipmentWeight { get; set; } = true;

    [JsonPropertyName("forceScavEquipmentWeightValue")]
    public int ForceScavEquipmentWeightValue { get; set; } = 25;

    [JsonPropertyName("useDynamicEquipmentWeights")]
    public bool UseDynamicEquipmentWeights { get; set; } = true;

    [JsonPropertyName("dynamicEquipmentWeightMultipliers")]
    public DynamicEquipmentWeightConfig DynamicEquipmentWeightMultipliers { get; set; } = new();

    [JsonPropertyName("armBandWeight")]
    public int ArmBandWeight { get; set; } = 400;

    [JsonPropertyName("armourVestWeight")]
    public int ArmourVestWeight { get; set; } = 1000;

    [JsonPropertyName("armouredRigWeight")]
    public int ArmouredRigWeight { get; set; } = 700;

    [JsonPropertyName("backpackWeight")]
    public int BackpackWeight { get; set; } = 500;

    [JsonPropertyName("eyewearWeight")]
    public int EyewearWeight { get; set; } = 100;

    [JsonPropertyName("earpieceWeight")]
    public int EarpieceWeight { get; set; } = 500;

    [JsonPropertyName("faceCoverAc2Weight")]
    public int FaceCoverAc2Weight { get; set; } = 100;

    [JsonPropertyName("faceCoverAc0Weight")]
    public int FaceCoverAc0Weight { get; set; } = 200;

    [JsonPropertyName("faceCoverWeight")]
    public int FaceCoverWeight { get; set; } = 400;

    [JsonPropertyName("headwearESlotWeight")]
    public int HeadwearESlotWeight { get; set; } = 600;

    [JsonPropertyName("headwearWeight")]
    public int HeadwearWeight { get; set; } = 100;

    [JsonPropertyName("tacticalVestGLengthWeight")]
    public int TacticalVestGLengthWeight { get; set; } = 1000;

    [JsonPropertyName("tacticalVestWeight")]
    public int TacticalVestWeight { get; set; } = 100;

    [JsonPropertyName("enableModdedClothing")]
    public bool EnableModdedClothing { get; set; }

    [JsonPropertyName("enableModdedAttachments")]
    public bool EnableModdedAttachments { get; set; }

    [JsonPropertyName("initalTierAppearance")]
    public int InitalTierAppearance { get; set; } = 3;

    [JsonPropertyName("enableSafeGuard")]
    public bool EnableSafeGuard { get; set; } = true;

    [JsonPropertyName("enableMPRSafeGuard")]
    public bool EnableMprSafeGuard { get; set; } = true;

    [JsonPropertyName("PackNStrap_UnlootablePMCArmbandBelts")]
    public bool PackNStrapUnlootablePmcArmbandBelts { get; set; } = true;

    [JsonPropertyName("WttBackPort_AllowDogtags")]
    public bool WttBackPortAllowDogtags { get; set; } = true;

    [JsonPropertyName("WttArmoury_AddBossVariantsToBosses")]
    public bool WttArmouryAddBossVariantsToBosses { get; set; } = true;

    [JsonPropertyName("WttArmoury_AddBossVariantsToOthers")]
    public bool WttArmouryAddBossVariantsToOthers { get; set; } = true;

    [JsonPropertyName("Realism_AddGasMasksToBots")]
    public bool RealismAddGasMasksToBots { get; set; }

    [JsonPropertyName("General_SecureContainerAmmoStacks")]
    public int GeneralSecureContainerAmmoStacks { get; set; } = 20;

    [JsonPropertyName("secrets")]
    public ModSecrets Secrets { get; set; } = new();
}

public class DynamicWeaponWeightConfig
{
    [JsonPropertyName("pmc")]
    public double Pmc { get; set; } = 0.5;

    [JsonPropertyName("scav")]
    public double Scav { get; set; } = 0.1;

    [JsonPropertyName("follower")]
    public double Follower { get; set; } = 0.1;
}

public class DynamicEquipmentWeightConfig
{
    [JsonPropertyName("headwear")]
    public double Headwear { get; set; } = 0.1;

    [JsonPropertyName("headwearWithSlots")]
    public double HeadwearWithSlots { get; set; } = 0.5;

    [JsonPropertyName("armorVest")]
    public double ArmorVest { get; set; } = 0.8;

    [JsonPropertyName("armouredRig")]
    public double ArmouredRig { get; set; } = 0.6;

    [JsonPropertyName("tacticalVest")]
    public double TacticalVest { get; set; } = 0.8;

    [JsonPropertyName("tacticalVestLargeGrid")]
    public double TacticalVestLargeGrid { get; set; } = 0.7;

    [JsonPropertyName("backpack")]
    public double Backpack { get; set; } = 0.8;

    [JsonPropertyName("faceCover")]
    public double FaceCover { get; set; } = 0.5;

    [JsonPropertyName("faceCoverAc0")]
    public double FaceCoverAc0 { get; set; } = 0.4;

    [JsonPropertyName("faceCoverAc2")]
    public double FaceCoverAc2 { get; set; } = 0.4;

    [JsonPropertyName("eyewear")]
    public double Eyewear { get; set; } = 0.8;

    [JsonPropertyName("earpiece")]
    public double Earpiece { get; set; } = 0.7;

    [JsonPropertyName("armBand")]
    public double ArmBand { get; set; } = 0.6;
}

public class ModSecrets
{
    [JsonPropertyName("AprilFoolsEvent")]
    public bool AprilFoolsEvent { get; set; } = true;

    [JsonPropertyName("HalloweenEvent")]
    public bool HalloweenEvent { get; set; } = true;

    [JsonPropertyName("ChristmasEvent")]
    public bool ChristmasEvent { get; set; } = true;
}

public class PmcSecrets
{
    [JsonPropertyName("developerSettings")]
    public DeveloperSettings DeveloperSettings { get; set; } = new();
}

public class ScavSecrets
{
    [JsonPropertyName("jackpotScavRoubleStack")]
    public bool JackpotScavRoubleStack { get; set; } = true;
}

public class DeveloperSettings
{
    [JsonPropertyName("devNames")]
    public DeveloperNames DevNames { get; set; } = new();

    [JsonPropertyName("devLevels")]
    public DeveloperLevels DevLevels { get; set; } = new();
}

public class DeveloperNames
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; } = true;

    [JsonPropertyName("nameList")]
    public List<string> NameList { get; set; } =
    ["Chomp", "Dirtbikercj", "Clodan", "CWX", "DrakiaXYZ", "Kaeno", "Refringe", "Waffle", "AcidPhantasm", "Archangel"];
}

public class DeveloperLevels
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }

    [JsonPropertyName("min")]
    public int Min { get; set; } = 30;

    [JsonPropertyName("max")]
    public int Max { get; set; } = 79;
}

public class ConfigAppSettings
{
    [JsonPropertyName("showUndo")]
    public bool ShowUndo { get; set; } = true;

    [JsonPropertyName("showDefault")]
    public bool ShowDefault { get; set; }

    [JsonPropertyName("allowUpdateChecks")]
    public bool AllowUpdateChecks { get; set; } = true;

    [JsonPropertyName("reduceAnimation")]
    public bool ReduceAnimation { get; set; }
}
