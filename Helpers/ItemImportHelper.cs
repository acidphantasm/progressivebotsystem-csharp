using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Diagnostics;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Models.Enums;
using ProgressiveBotSystem.Services;
using ProgressiveBotSystem.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using Path = System.IO.Path;

namespace ProgressiveBotSystem.Helpers;

using Path = Path;

[Injectable(InjectionType.Singleton)]
public class ItemImportHelper(
    ApbsLogger apbsLogger,
    JsonUtil jsonUtil,
    ItemHelper itemHelper,
    TemplateTable templateTable,
    BotBlacklistHelper botBlacklistHelper,
    DateHelper dateHelper,
    ItemImportTierHelper itemImportTierHelper,
    ModItemOwnershipService modItemOwnershipService,
    InventoryMagGenHelper inventoryMagGenHelper
)
{
    private static readonly (string FileName, string Caliber)[] _vanillaAmmoFiles =
    [
        ("Caliber9x18PM.json", "Caliber9x18PM"),
        ("Caliber9x19PARA.json", "Caliber9x19PARA"),
        ("Caliber9x21.json", "Caliber9x21"),
        ("Caliber9x33R.json", "Caliber9x33R"),
        ("Caliber9x39.json", "Caliber9x39"),
        ("Caliber12g.json", "Caliber12g"),
        ("Caliber20g.json", "Caliber20g"),
        ("Caliber23x75.json", "Caliber23x75"),
        ("Caliber40mmRU.json", "Caliber40mmRU"),
        ("Caliber40x46.json", "Caliber40x46"),
        ("Caliber46x30.json", "Caliber46x30"),
        ("Caliber57x28.json", "Caliber57x28"),
        ("Caliber58x42.json", "Caliber58x42"),
        ("Caliber68x51.json", "Caliber68x51"),
        ("Caliber86x70.json", "Caliber86x70"),
        ("Caliber93x64.json", "Caliber93x64"),
        ("Caliber127x33.json", "Caliber127x33"),
        ("Caliber127x55.json", "Caliber127x55"),
        ("Caliber127x99.json", "Caliber127x99"),
        ("Caliber366TKM.json", "Caliber366TKM"),
        ("Caliber545x39.json", "Caliber545x39"),
        ("Caliber556x45NATO.json", "Caliber556x45NATO"),
        ("Caliber725.json", "Caliber725"),
        ("Caliber762x25TT.json", "Caliber762x25TT"),
        ("Caliber762x35.json", "Caliber762x35"),
        ("Caliber762x39.json", "Caliber762x39"),
        ("Caliber762x51.json", "Caliber762x51"),
        ("Caliber762x54R.json", "Caliber762x54R"),
        ("Caliber784x49.json", "Caliber784x49"),
        ("Caliber1143x23ACP.json", "Caliber1143x23ACP"),
    ];

    // Custom Base classes
    private static readonly MongoId _baseClassPackNStrapBelt = "6815465859b8c6ff13f94026";

    private readonly FrozenSet<MongoId> _allImportableEquipmentBaseClasses =
    [
        BaseClasses.ARM_BAND,
        BaseClasses.ARMOR,
        BaseClasses.BACKPACK,
        BaseClasses.HEADPHONES,
        BaseClasses.VISORS,
        BaseClasses.FACE_COVER,
        BaseClasses.HEADWEAR,
        BaseClasses.VEST,
        _baseClassPackNStrapBelt,
    ];

    private readonly FrozenSet<MongoId> _allImportableWeaponBaseClasses =
    [
        BaseClasses.ASSAULT_CARBINE,
        BaseClasses.ASSAULT_RIFLE,
        BaseClasses.SNIPER_RIFLE,
        BaseClasses.MARKSMAN_RIFLE,
        BaseClasses.GRENADE_LAUNCHER,
        BaseClasses.MACHINE_GUN,
        BaseClasses.ROCKET_LAUNCHER,
        BaseClasses.SHOTGUN,
        BaseClasses.PISTOL,
        BaseClasses.REVOLVER,
        BaseClasses.SMG,
        BaseClasses.KNIFE,
    ];

    private readonly FrozenSet<MongoId> _armouryBossVariantWeapons =
    [
        "677ca3e62e9e964a11a55d8e", // golden ae50 (reshala) holster
        "679a6a534f3d279c99b135b9", // custom aen94 (gluhar) primary
        "690ebacfc047a9a9f1a98782", // RO991 SMG (gluhar) secondary
        "676b4e2ff185a450a0b300b4", // wages of sin (killa) primary
        "68677d09339b397ed3d37522", // sr2 udav (killa)  holster
        "6868d249cdee524f8c0ba45f", // beretta 92fs (knight + bigpipe + birdeye) holster
        "6657bd4d3a4d6e7c33fd2fdc", // camo svd (shturman) primary
        "686093d590c3dce07984c38a", // aek973 (shturman) secondary
        "68e0002a0d6a4dab56810fbd", // m78 lmg (parmesan) primary
        "6840ebf5b8687ba34f8dfbca", // browning auto-5 shotty (parmesan) secondary
        "684e32eaec9f5eb3cacc7ca7", // msr .300 (lighthouse shitter) primary
        "68a3836826dffa87b5767c04", // axmc .300 (lighthouse shitter) primary
        "6945dc69fe52c2415de357f7", // xm AMR op af (lighthouse shitter) primary
        "6761b213607f9a6f79017c7e", // pdw .300 (big pipe) primary
        "69161a1d649768162e8219ef", // custom masada (big pipe) primary
        "66e718dc498d978477e0ba75", // m249 lmg (big pipe) secondary
        "deee28079e76d537f532021c", // .338 lm (birdeye) primary
        "1bf618e47cce6d69bec01e9f", // .338 lm (birdeye) primary
        "68fd7d14ff5a09197b5ab82a", // cheytac m2000 (birdeye) primary
        "682d460e951a926af552d764", // ak5c custom (birdeye) secondary
        "68b7f4060a4536984f82cf4b", // mk23 .45 (birdeye) holster
    ];

    private readonly FrozenSet<MongoId> _bannedAttachments =
    [
        "686a5a6247c881f613196f91", // canted aiming attachment from echos of tarkov
        "b098f4d751ddc6246acdf160", // B-22 Attachment from EpicRangeTime-Weapons
        "b2d57758abe9bb9345c58e4a", // 34mm gieselle mount from EpicRangeTime-Weapons
        "67ea8b32e0d7701fc6bfc5bf", // 34mm gieselle mount from EpicRangeTime-Weapons
        "6cec33dd595d9c2d4e531eb7", // Weird split handguard from EpicRangeTime-Weapons
        "7422ca92107da0fc0e26f7d9", // Weird split handguard from EpicRangeTime-Weapons
        "cbba369e0fbb09a1eda36c83", // Weird split handguard from EpicRangeTime-Weapons
        "672e2e75c7c7c5232e513062", // Transparent dust cover from MoxoPixel-TGC
        "672e37d178e24689d6ff50ce", // Range finder from Black-Core
        "5c110624d174af029e69734c", // NVG/Thermals
        "5d1b5e94d7ad1a2b865a96b0", // FLIR
        "6478641c19d732620e045e17", // ECHO1
        "5a1eaa87fcdbcb001865f75e", // REAPIR
        "609bab8b455afd752b2e6138", // T12W Thermal
        "63fc44e2429a8a166c7f61e6", // Zues
        "5a1ead28fcdbcb001912fa9f", // DLOC
        "5ae30e795acfc408fb139a0b", // M4A1 Dumb Gasblock
        "63fc449f5bd61c6cf3784a88", // Zues sight mount
        "5b3b6dc75acfc47a8773fb1e", // Vulcan base
        "5c11046cd174af02a012e42b", // PVS-7
        "5a7c74b3e899ef0014332c29", // DOVETAILNV
        "544a3f024bdc2d1d388b4568", // Bugged optics
        "544a3d0a4bdc2d1b388b4567", // NXS Scope
        "5cf638cbd7f00c06595bc936",
        "576fd4ec2459777f0b518431",
        "5c82343a2e221644f31c0611",
        "5d0a29ead7ad1a0026013f27",
        "5dfe6104585a0c3e995c7b82",
        "618b9643526131765025ab35",
        "618bab21526131765025ab3f",
        "6171407e50224f204c1da3c5",
        "5aa66a9be5b5b0214e506e89", // 34mm optic mounts
        "5aa66be6e5b5b0214e506e97",
        "5aa66c72e5b5b00016327c93",
        "5c86592b2e2216000e69e77c",
        "61713cc4d8e3106d9806c109",
        "62811f461d5df4475f46a332",
        "6761759e7ee06333f108bf86",
        "676175789dcee773150c6925",
        "5648b62b4bdc2d9d488b4585", // General Attachments
        "5c0e2ff6d174af02a1659d4a",
        "5c0e2f5cd174af02a012cfc9",
        "5c6592372e221600133e47d7",
        "544a378f4bdc2d30388b4567",
        "5d1340bdd7ad1a0e8d245aab",
        "6764139c44b3c96e7b0e2f7b",
        "67641a851b2899700609901a",
        "67641b461c2eb66ade05dba6",
        "676176a162e0497044079f46",
        "67641bec4ad898aa100c1079",
        "628120f210e26c1f344e6558", // AXMC .308 conversion part
        "62811d61578c54356d6d67ea", // AXMC .308 conversion part
        "628120415631d45211793c99", // AXMC .308 conversion part
        "6281214c1d5df4475f46a33a", // AXMC .308 conversion part
        "6281215b4fa03b6b6c35dc6c", // AXMC .308 conversion part
        "628121651d5df4475f46a33c", // AXMC .308 conversion part
        "6761765f1f08ed5e8800b7a6",
        "671d85439ae8365d69117ba6",
        "6241c2c2117ad530666a5108", // airsoft mag
        "670e8eab8c1bb0e5a7075acf",
        "671d8617a3e45c1f5908278c",
        "671d8ac8a3e45c1f59082799",
        "671d8b38b769f0d88c0950f8",
        "671d8b8c0959c721a50ca838",
        "55d5f46a4bdc2d1b198b4567",
        "57ffb0062459777a045af529",
        "5926d2be86f774134d668e4e",
        "5a37cb10c4a282329a73b4e7",
        "5d0a29fed7ad1a002769ad08",
        "57dc334d245977597164366f",
        "618a75c9a3884f56c957ca1b",
        "59e5f5a486f7746c530b3ce2",
        "55d481904bdc2d8c2f8b456a",
        "5b1fb3e15acfc4001637f068",
        "564ca9df4bdc2d35148b4569",
        "61a4cda622af7f4f6a3ce617", // Rhino speedloader
    ];

    private readonly FrozenSet<MongoId> _bannedItems =
    [
        ItemTpl.ASSAULTRIFLE_MASTER_HAND,
        ItemTpl.BACKPACK_MYSTERY_RANCH_TERRAPLANE,
        ItemTpl.STATIONARYWEAPON_NSV_UTYOS_127X108_HEAVY_MACHINE_GUN,
        ItemTpl.STATIONARYWEAPON_AGS30_30X29MM_AUTOMATIC_GRENADE_LAUNCHER,
        ItemTpl.STATIONARYWEAPON_KALASHNIKOV_PKTM_762X54R_MODERNIZED_TANK_MACHINE_GUN,
        ItemTpl.SIGNALPISTOL_ZID_SP81_26X75_SIGNAL_PISTOL,
        ItemTpl.FLARE_RSP30_REACTIVE_SIGNAL_CARTRIDGE_BLUE,
        ItemTpl.FLARE_RSP30_REACTIVE_SIGNAL_CARTRIDGE_FIREWORK,
        ItemTpl.FLARE_RSP30_REACTIVE_SIGNAL_CARTRIDGE_GREEN,
        ItemTpl.FLARE_RSP30_REACTIVE_SIGNAL_CARTRIDGE_RED,
        ItemTpl.FLARE_RSP30_REACTIVE_SIGNAL_CARTRIDGE_SPECIAL_YELLOW,
        ItemTpl.FLARE_RSP30_REACTIVE_SIGNAL_CARTRIDGE_YELLOW,
        ItemTpl.FLARE_ROP30_REACTIVE_FLARE_CARTRIDGE_WHITE,
        ItemTpl.GRENADELAUNCHER_FN40GL_02,
        ItemTpl.GRENADELAUNCHER_FN40GL_03,
        ItemTpl.TWOHANDEDMELEE_SUPERFORS_DB_2020_DEAD_BLOW_HAMMER,
        ItemTpl.ONEHANDEDSHORTMELEE_INFECTIOUS_STRIKE,
        ItemTpl.ONEHANDEDSHORTMELEE_INFECTIOUS_POWERFUL_STRIKE,
        ItemTpl.TWOHANDEDMELEE_CHAINED_LABRYS,
        ItemTpl.AMMO_23X75_CHER7M,
        ItemTpl.AMMO_40X46_M716,
        ItemTpl.AMMO_556X45_6MM_BB,
        "683df636e1e3fa1bf165f7ed", // Weird dual caliber gun from, uhhh, ECOT? I dont member
        "660b2d05cec10101410e7d7b", // avenger a10 warthog weapon from fire support
        "68f5333abc75f09d96d97500", // FPV Drone mod ID (probably not needed, but I'm not chancing it)
        "690e9265772bfce1d043966d", // FPV Drone mod ID (probably not needed, but I'm not chancing it)
        "695f8753d24480b7b1921023", // FPV Drone mod ID (probably not needed, but I'm not chancing it)
        "68f51bfb3e92385d1908db68", // FPV Drone mod ID (probably not needed, but I'm not chancing it)
        "696504ca8ce4c9b2404e1b32", // FPV Drone mod ID (probably not needed, but I'm not chancing it)
        "6964ea3a5e4c1218314e1b2f", // FPV Drone mod ID (probably not needed, but I'm not chancing it)
        "69669ea64847b58fd5393f71", // FPV Drone mod ID (probably not needed, but I'm not chancing it)
    ];

    private readonly Dictionary<MongoId, string[]> _bossWeaponLookup = new()
    {
        ["677ca3e62e9e964a11a55d8e"] = ["bossbully"],

        ["679a6a534f3d279c99b135b9"] = ["bossgluhar"],
        ["690ebacfc047a9a9f1a98782"] = ["bossgluhar"],

        ["676b4e2ff185a450a0b300b4"] = ["bosskilla"],
        ["68677d09339b397ed3d37522"] = ["bosskilla"],

        ["6868d249cdee524f8c0ba45f"] = ["bossknight", "followerbigpipe", "followerbirdeye"],

        ["6657bd4d3a4d6e7c33fd2fdc"] = ["bosskojaniy"],
        ["686093d590c3dce07984c38a"] = ["bosskojaniy"],

        ["68e0002a0d6a4dab56810fbd"] = ["bosspartisan"],
        ["6840ebf5b8687ba34f8dfbca"] = ["bosspartisan"],

        ["684e32eaec9f5eb3cacc7ca7"] = ["bosszryachiy"],
        ["68a3836826dffa87b5767c04"] = ["bosszryachiy"],
        ["6945dc69fe52c2415de357f7"] = ["bosszryachiy"],

        ["6761b213607f9a6f79017c7e"] = ["followerbigpipe"],
        ["69161a1d649768162e8219ef"] = ["followerbigpipe"],
        ["66e718dc498d978477e0ba75"] = ["followerbigpipe"],

        ["deee28079e76d537f532021c"] = ["followerbirdeye"],
        ["1bf618e47cce6d69bec01e9f"] = ["followerbirdeye"],
        ["68fd7d14ff5a09197b5ab82a"] = ["followerbirdeye"],
        ["682d460e951a926af552d764"] = ["followerbirdeye"],
        ["68b7f4060a4536984f82cf4b"] = ["followerbirdeye"],
    };

    private readonly FrozenSet<MongoId> _foldingModSights =
    [
        "5caf16a2ae92152ac412efbc",
        "61816fcad92c473c770215cc",
        "61817865d3a39d50044c13a4",
        "5bb20e49d4351e3bac1212de",
        "5ba26b01d4351e0085325a51",
        "5ba26b17d4351e00367f9bdd",
        "5c1780312e221602b66cc189",
        "5c17804b2e2216152006c02f",
        "5dfa3d7ac41b2312ea33362a",
        "5dfa3d950dee1b22f862eae0",
        "5fb6564947ce63734e3fa1da",
        "5fb6567747ce63734e3fa1dc",
        "5bc09a18d4351e003562b68e",
        "5bc09a30d4351e00367fb7c8",
        "5c18b90d2e2216152142466b",
        "5c18b9192e2216398b5a8104",
        "5fc0fa362770a0045c59c677",
        "5fc0fa957283c4046c58147e",
        "5894a73486f77426d259076c",
        "5894a81786f77427140b8347",
    ];

    private readonly FrozenSet<MongoId> _longRangeBaseClasses =
    [
        BaseClasses.ASSAULT_CARBINE,
        BaseClasses.SNIPER_RIFLE,
        BaseClasses.MARKSMAN_RIFLE,
    ];

    private readonly ApbsEquipmentSlots[] _longRangeSlots =
    [
        ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange,
        ApbsEquipmentSlots.SecondPrimaryWeapon_LongRange,
    ];

    private readonly FrozenSet<MongoId> _modScope000Whitelist =
    [
        "5b2388675acfc4771e1be0be",
        "5b3b99475acfc432ff4dcbee",
        "5a37cb10c4a282329a73b4e7",
        "617151c1d92c473c770214ab",
        "57c5ac0824597754771e88a9",
        "6567e7681265c8a131069b0f",
        "67617ec9ea1e82ea5e103054",
        "672e37d19f3e60fb0cbbe568",
    ];

    private readonly FrozenSet<MongoId> _primaryModScope000Parents =
    [
        "696e43e31a038d893a04a424", // MSBS Grot receiver
        "696fe281cf7469bf3805173d", // MSBS Grot receiver (FDE)
        "69555be939fb0a1a6f0ad12e", // A-545 primary optic rail
    ];

    private readonly FrozenSet<MongoId> _shortRangeBaseClasses =
    [
        BaseClasses.ASSAULT_RIFLE,
        BaseClasses.GRENADE_LAUNCHER,
        BaseClasses.MACHINE_GUN,
        BaseClasses.ROCKET_LAUNCHER,
        BaseClasses.SHOTGUN,
        BaseClasses.PISTOL,
        BaseClasses.REVOLVER,
        BaseClasses.SMG,
    ];

    private readonly ApbsEquipmentSlots[] _shortRangeSlots =
    [
        ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange,
        ApbsEquipmentSlots.SecondPrimaryWeapon_ShortRange,
    ];

    private readonly FrozenSet<MongoId> _tier4Optics =
    [
        "5c0517910db83400232ffee5",
        "558022b54bdc2dac148b458d",
        "58491f3324597764bc48fa02",
        "584924ec24597768f12ae244",
        "60a23797a37c940de7062d02",
        "59f9d81586f7744c7506ee62",
        "5b2389515acfc4771e1be0c0",
        "5b3b99265acfc4704b4a1afb",
        "5b31163c5acfc400153b71cb",
        "64785e7c19d732620e045e15",
        "655f13e0a246670fb0373245",
        "6567e751a715f85433025998",
        "67617ec9ea1e82ea5e103054",
        "672e37d19f3e60fb0cbbe568",
        "5649a2464bdc2d91118b45a8",
    ];

    /// <summary>
    ///     Helper to skip importing entirely
    /// </summary>
    public bool ShouldSkipImport(ImportRunContext run)
    {
        return !run.Config.CompatibilityConfig.EnableModdedEquipment
            && !run.Config.CompatibilityConfig.EnableModdedAttachments
            && !run.Config.CompatibilityConfig.EnableModdedWeapons
            && !run.Config.CompatibilityConfig.EnableModdedAmmoForExistingCalibers
            && (!run.Config.CompatibilityConfig.EnableModdedClothing || run.Config.PmcBots.AdditionalOptions.SeasonalPmcAppearance);
    }

    /// <summary>
    ///     Validates any configuration options, corrects them if needed and logs if they're invalid
    /// </summary>
    public void ValidateConfig(ImportRunContext run)
    {
        if (run.Config.CompatibilityConfig.InitalTierAppearance < 1 || run.Config.CompatibilityConfig.InitalTierAppearance > 7)
        {
            run.Config.CompatibilityConfig.InitalTierAppearance = 3;
            apbsLogger.Error("Compatibility Config -> InitialTierAppearance is invalid. Defaulting to 3. Fix your config in the WebApp.");
        }

        run._fullModConfigBlacklist = BuildFullModConfigBlacklistByTier(run);
    }

    private Dictionary<int, HashSet<MongoId>> BuildFullModConfigBlacklistByTier(ImportRunContext run)
    {
        var result = new Dictionary<int, HashSet<MongoId>>();

        for (var tier = 1; tier <= 7; tier++)
        {
            var tierSet = new HashSet<MongoId>();

            Add(tierSet, botBlacklistHelper.GetWeaponBlacklistTierData(tier, run.Blacklist));
            Add(tierSet, botBlacklistHelper.GetAmmoBlacklistTierData(tier, run.Blacklist));
            Add(tierSet, botBlacklistHelper.GetAttachmentBlacklistTierData(tier, run.Blacklist));
            Add(tierSet, botBlacklistHelper.GetClothingBlacklistTierData(tier, run.Blacklist));
            Add(tierSet, botBlacklistHelper.GetEquipmentBlacklistTierData(tier, run.Blacklist));

            result[tier] = tierSet;
        }

        return result;
    }

    private void Add(HashSet<MongoId> set, List<string>? list)
    {
        if (list is null)
        {
            return;
        }

        foreach (var id in list)
        {
            set.Add(id);
        }
    }

    /// <summary>
    ///     Build the vanilla dictionaries that get generated the first time you run the server after installing APBS
    ///     This is the dictionary that contains all vanilla items that live in the same types of data APBS can import
    /// </summary>
    public async Task BuildVanillaDictionaries(ImportRunContext run)
    {
        if (run._alreadyRan)
        {
            return;
        }

        var equipmentTask = ValidateVanillaEquipmentDatabase();
        var ammoTask = ValidateVanillaAmmoDatabase();
        var attachmentTask = ValidateVanillaAttachmentDatabase();
        var clothingTask = ValidateVanillaClothingDatabase();

        await Task.WhenAll(equipmentTask, ammoTask, attachmentTask, clothingTask);

        run._vanillaEquipmentSlotDictionary = equipmentTask.Result;
        run._vanillaAmmoDictionary = ammoTask.Result;
        run._vanillaAttachmentLookup = attachmentTask.Result;
        run._vanillaClothingBotSlotDictionary = clothingTask.Result;

        run._vanillaEquipmentLookup = run._vanillaEquipmentSlotDictionary.SelectMany(x => x.Value).ToHashSet();

        run._vanillaAmmoLookup = run._vanillaAmmoDictionary.SelectMany(x => x.Value).ToHashSet();

        run._vanillaClothingLookup = run._vanillaClothingBotSlotDictionary.SelectMany(x => x.Value).SelectMany(x => x.Value).ToHashSet();

        run._alreadyRan = true;
    }

    /// <summary>
    ///     Deserializes all the weapon / equipment JSON's from the VanillaMappings and adds those items to the dictionary
    /// </summary>
    private async Task<Dictionary<ApbsEquipmentSlots, HashSet<MongoId>>> ValidateVanillaEquipmentDatabase()
    {
        var returnDictionary = Enum.GetValues<ApbsEquipmentSlots>().ToDictionary(slot => slot, _ => new HashSet<MongoId>());

        var primaryPath = Path.Combine(ModConfig.ModPath, "GeneratedVanillaMappings-DO_NOT_TOUCH", "PrimaryWeapon.json");
        var primary =
            await jsonUtil.DeserializeFromFileAsync<Dictionary<MongoId, string>>(primaryPath)
            ?? throw new ArgumentNullException(nameof(primaryPath));

        foreach (var kvp in primary)
        {
            var itemId = kvp.Key;
            var item = itemHelper.GetItem(itemId);
            if (item.Value is null)
            {
                continue;
            }

            foreach (var slot in GetSlotsForPrimaryWeapon(itemId))
            {
                returnDictionary[slot].Add(itemId);
            }
        }

        var equipmentFiles = new (string FileName, ApbsEquipmentSlots Slot)[]
        {
            ("Holster.json", ApbsEquipmentSlots.Holster),
            ("Headwear.json", ApbsEquipmentSlots.Headwear),
            ("ArmorVest.json", ApbsEquipmentSlots.ArmorVest),
            ("ArmouredRig.json", ApbsEquipmentSlots.ArmouredRig),
            ("Backpack.json", ApbsEquipmentSlots.Backpack),
            ("Earpiece.json", ApbsEquipmentSlots.Earpiece),
            ("Eyewear.json", ApbsEquipmentSlots.Eyewear),
            ("FaceCover.json", ApbsEquipmentSlots.FaceCover),
            ("Scabbard.json", ApbsEquipmentSlots.Scabbard),
            ("TacticalVest.json", ApbsEquipmentSlots.TacticalVest),
            ("ArmBand.json", ApbsEquipmentSlots.ArmBand),
        };

        foreach (var (fileName, slot) in equipmentFiles)
        {
            await AddEquipmentToSlotAsync(returnDictionary, fileName, slot);
        }

        return returnDictionary;
    }

    /// <summary>
    ///     Adds item to the vanilla dictionary, this is a helper method
    ///     Called from ValidateVanillaEquipmentDatabase
    /// </summary>
    private async Task AddEquipmentToSlotAsync(
        Dictionary<ApbsEquipmentSlots, HashSet<MongoId>> dictionary,
        string fileName,
        ApbsEquipmentSlots slot
    )
    {
        var items =
            await jsonUtil.DeserializeFromFileAsync<Dictionary<MongoId, string>>(
                Path.Combine(ModConfig.ModPath, "GeneratedVanillaMappings-DO_NOT_TOUCH", fileName)
            ) ?? throw new ArgumentNullException(fileName);
        foreach (var itemId in items.Keys)
        {
            var item = itemHelper.GetItem(itemId);
            if (item.Value is null)
            {
                continue;
            }

            dictionary[slot].Add(itemId);
        }
    }

    public static bool IsExistingAmmoCaliber(string? caliber)
    {
        var normalized = caliber == "Caliber9x18PMM" ? "Caliber9x18PM" : caliber;
        return _vanillaAmmoFiles.Any(file => file.Caliber == normalized);
    }

    /// <summary>
    ///     Deserializes all the ammo JSON's from the VanillaMappings and adds those items to the dictionary
    ///     We probably don't need these, but it's very quick to build this dictionary so we might as well
    /// </summary>
    private async Task<Dictionary<string, HashSet<MongoId>>> ValidateVanillaAmmoDatabase()
    {
        var returnDictionary = new Dictionary<string, HashSet<MongoId>>();

        foreach (var (fileName, caliber) in _vanillaAmmoFiles)
        {
            await AddAmmoToCaliberAsync(returnDictionary, fileName, caliber);
        }

        return returnDictionary;
    }

    /// <summary>
    ///     Adds item to the vanilla dictionary, this is a helper method
    ///     Called from ValidateVanillaAmmoDatabase
    /// </summary>
    private async Task AddAmmoToCaliberAsync(Dictionary<string, HashSet<MongoId>> dictionary, string fileName, string caliber)
    {
        var items =
            await jsonUtil.DeserializeFromFileAsync<Dictionary<MongoId, string>>(
                Path.Combine(ModConfig.ModPath, "GeneratedVanillaMappings-DO_NOT_TOUCH", fileName)
            ) ?? throw new ArgumentNullException(fileName);
        foreach (var itemId in items.Keys)
        {
            var item = itemHelper.GetItem(itemId);
            if (item.Value is null)
            {
                continue;
            }

            if (!dictionary.TryGetValue(caliber, out var list))
            {
                list = [];
                dictionary[caliber] = list;
            }
            list.Add(itemId);
        }
    }

    /// <summary>
    ///     Deserializes the mods JSON from the VanillaMappings and adds those items to the list
    /// </summary>
    private async Task<HashSet<MongoId>> ValidateVanillaAttachmentDatabase()
    {
        var hashSet = new HashSet<MongoId>();

        await AddAttachmentsToModAsync(hashSet, "Mods.json");
        await AddAttachmentsToModAsync(hashSet, "ArmourPlates.json");

        // Debug Logging
        return hashSet;
    }

    /// <summary>
    ///     Adds item to the vanilla list, this is a helper method
    ///     Called from ValidateVanillaAttachmentDatabase
    /// </summary>
    private async Task AddAttachmentsToModAsync(HashSet<MongoId> hashSet, string fileName)
    {
        var items =
            await jsonUtil.DeserializeFromFileAsync<Dictionary<MongoId, string>>(
                Path.Combine(ModConfig.ModPath, "GeneratedVanillaMappings-DO_NOT_TOUCH", fileName)
            ) ?? throw new ArgumentNullException(fileName);
        foreach (var itemId in items.Keys)
        {
            var item = itemHelper.GetItem(itemId);
            if (item.Value is null)
            {
                continue;
            }

            hashSet.Add(itemId);
        }
    }

    /// <summary>
    ///     Deserializes all the clothing JSON's from the VanillaMappings and adds those items to the dictionary
    /// </summary>
    private async Task<Dictionary<string, Dictionary<string, HashSet<MongoId>>>> ValidateVanillaClothingDatabase()
    {
        var returnDictionary = new Dictionary<string, Dictionary<string, HashSet<MongoId>>>();

        var clothingFiles = new (string FileName, string Side, string Slot)[]
        {
            ("BearFeet.json", "pmcBEAR", "feet"),
            ("BearHands.json", "pmcBEAR", "hands"),
            ("BearHead.json", "pmcBEAR", "head"),
            ("BearBody.json", "pmcBEAR", "body"),
            ("UsecFeet.json", "pmcUSEC", "feet"),
            ("UsecHands.json", "pmcUSEC", "hands"),
            ("UsecHead.json", "pmcUSEC", "head"),
            ("UsecBody.json", "pmcUSEC", "body"),
        };

        foreach (var (fileName, side, slot) in clothingFiles)
        {
            await AddClothingToModAsync(returnDictionary, fileName, side, slot);
        }

        return returnDictionary;
    }

    /// <summary>
    ///     Adds clothing items to the vanilla dictionary
    /// </summary>
    private async Task AddClothingToModAsync(
        Dictionary<string, Dictionary<string, HashSet<MongoId>>> dictionary,
        string fileName,
        string side,
        string slot
    )
    {
        var clothingData =
            await jsonUtil.DeserializeFromFileAsync<Dictionary<MongoId, string>>(
                Path.Combine(ModConfig.ModPath, "GeneratedVanillaMappings-DO_NOT_TOUCH", fileName)
            ) ?? throw new ArgumentNullException(fileName);

        if (!dictionary.TryGetValue(side, out var slotDict))
        {
            slotDict = new Dictionary<string, HashSet<MongoId>>();
            dictionary[side] = slotDict;
        }

        if (!slotDict.TryGetValue(slot, out var items))
        {
            items = [];
            slotDict[slot] = items;
        }

        foreach (var itemId in clothingData.Keys)
        {
            var item = templateTable.Customization;
            if (!item.TryGetValue(itemId, out _))
            {
                continue;
            }

            items.Add(itemId);
        }
    }

    /// <summary>
    ///     Dry-run classification of which slot an item would be routed to during import.
    ///     Returns null if the item would be skipped (mountable headphones, unrecognized, etc.)
    /// </summary>
    public ApbsEquipmentSlots? ClassifyEquipmentSlot(TemplateItem templateItem, ConcurrentDictionary<MongoId, byte> mountedHeadphones)
    {
        var itemId = templateItem.Id;

        var weaponSlots = GetWeaponSlots(itemId);
        if (weaponSlots.Count > 0)
        {
            return weaponSlots[0];
        }
        if (IsScabbard(itemId))
        {
            return ApbsEquipmentSlots.Scabbard;
        }
        if (IsHeadwear(itemId))
        {
            return ApbsEquipmentSlots.Headwear;
        }
        if (IsArmourVest(itemId))
        {
            return ApbsEquipmentSlots.ArmorVest;
        }
        if (IsBackpack(itemId))
        {
            return ApbsEquipmentSlots.Backpack;
        }
        if (IsFacecover(itemId))
        {
            return ApbsEquipmentSlots.FaceCover;
        }
        if (IsEyeglasses(itemId))
        {
            return ApbsEquipmentSlots.Eyewear;
        }

        if (IsPackNStrapBelt(itemId) || IsArmband(itemId))
        {
            return ApbsEquipmentSlots.ArmBand;
        }

        if (IsRigSlot(itemId))
        {
            return IsArmouredRig(templateItem) ? ApbsEquipmentSlots.ArmouredRig : ApbsEquipmentSlots.TacticalVest;
        }

        if (IsHeadphones(itemId))
        {
            if (mountedHeadphones.ContainsKey(itemId))
            {
                return null;
            }
            if (AreHeadphonesMountable(templateItem))
            {
                return null;
            }
            return ApbsEquipmentSlots.Earpiece;
        }

        return null;
    }

    /// <summary>
    ///     Return the proper slot types for specific weapon base classes
    /// </summary>
    private IReadOnlyList<ApbsEquipmentSlots> GetSlotsForPrimaryWeapon(MongoId itemId)
    {
        if (IsHolster(itemId))
        {
            return [];
        }

        var slots =
            itemHelper.IsOfBaseclasses(itemId, _shortRangeBaseClasses) ? _shortRangeSlots
            : itemHelper.IsOfBaseclasses(itemId, _longRangeBaseClasses) ? _longRangeSlots
            : [];

        return slots
            .Where(slot =>
                IsWeaponAllowedInSlot(
                    itemId,
                    slot is ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange or ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange
                        ? "FirstPrimaryWeapon"
                        : "SecondPrimaryWeapon"
                )
            )
            .ToArray();
    }

    /// <summary>
    ///     Check if the item is banned from import
    ///     Check if the import is even enabled, and if it's importable
    ///     If neither the weapon nor equipment check pass, go ahead and return false so we skip this item for import
    ///     If either of them pass, go ahead and check if the vanilla dictionary contains that item, if it does then skip it
    ///     If all checks are completed, go ahead and mark the item for import
    /// </summary>
    public bool EquipmentNeedsImporting(ImportRunContext run, MongoId itemId)
    {
        if (_bannedItems.Contains(itemId))
        {
            return false;
        }

        if (run._vanillaEquipmentLookup.Contains(itemId))
        {
            var isVanillaWeapon = itemHelper.IsOfBaseclasses(itemId, _allImportableWeaponBaseClasses);
            return isVanillaWeapon
                && (
                    run.Config.CompatibilityConfig.EnableModdedAttachments
                    || run.Config.CompatibilityConfig.EnableModdedAmmoForExistingCalibers
                );
        }

        var isWeapon =
            run.Config.CompatibilityConfig.EnableModdedWeapons
            && itemHelper.IsOfBaseclasses(itemId, _allImportableWeaponBaseClasses)
            && !modItemOwnershipService.IsExcluded(itemId, ModImportCategory.Weapons, run.Config.CompatibilityConfig);

        var isEquipment =
            run.Config.CompatibilityConfig.EnableModdedEquipment
            && itemHelper.IsOfBaseclasses(itemId, _allImportableEquipmentBaseClasses)
            && !modItemOwnershipService.IsExcluded(itemId, ModImportCategory.Equipment, run.Config.CompatibilityConfig);

        if (itemHelper.IsOfBaseclass(itemId, BaseClasses.HEADWEAR) && dateHelper.IsHalloweenEnabled())
        {
            return false;
        }

        return isWeapon || isEquipment;
    }

    /// <summary>
    ///     Check if the item is banned from import
    ///     If it's a customization and also enabled return that
    /// </summary>
    public bool CustomizationNeedsImporting(ImportRunContext run, CustomizationItem templateItem)
    {
        if (_bannedItems.Contains(templateItem.Id))
        {
            return false;
        }

        var allowedParents = new List<MongoId>
        {
            "5cc0868e14c02e000c6bea68",
            "5cc0869814c02e000a4cad94",
            "5cc086a314c02e000c6bea69",
            "5cc085e214c02e000c6bea67",
        };

        var isCustomization =
            run.Config.CompatibilityConfig.EnableModdedClothing
            && !run.Config.PmcBots.AdditionalOptions.SeasonalPmcAppearance
            && !run._vanillaClothingLookup.Contains(templateItem.Id)
            && allowedParents.Contains(templateItem.Parent);

        if (!isCustomization)
        {
            return false;
        }

        if (!templateItem.Properties.Side.Contains("Bear") && !templateItem.Properties.Side.Contains("Usec"))
        {
            return false;
        }

        return templateItem.Properties.BodyPart is "Body" or "Feet";
    }

    /// <summary>
    ///     Check if the weapon is vanilla
    /// </summary>
    public bool WeaponOrEquipmentIsVanilla(ImportRunContext run, MongoId itemId)
    {
        return run._vanillaEquipmentLookup.Contains(itemId);
    }

    /// <summary>
    ///     Check if the item is banned from import
    ///     Check if the item is ammo
    ///     The Caliber9x18PM caliber is also used for grenade shrapnel, so lets check those and skip if they are shrapnel
    ///     Go ahead and check specific calibers to skip, these are usually used for mounted weapons on the map. We don't spawn
    ///     these
    ///     If all of these pass, go ahead and check if the vanilla dictionary contains the item, if it does then skip it
    ///     If all checks are completed, go ahead and mark the item for import
    /// </summary>
    public bool AmmoNeedsImporting(ImportRunContext run, MongoId itemId, string caliber)
    {
        if (
            !AmmoCaliberNeedsAdded(run, caliber)
            && modItemOwnershipService.IsExcluded(itemId, ModImportCategory.Ammunition, run.Config.CompatibilityConfig, caliber)
        )
        {
            return false;
        }

        if (_bannedItems.Contains(itemId))
        {
            return false;
        }
        if (!itemHelper.IsOfBaseclass(itemId, BaseClasses.AMMO))
        {
            return false;
        }
        if (caliber == string.Empty)
        {
            return false;
        }

        // Specifically check grenade shrapnel which also happens to always have 9x18PM as the caliber
        if (caliber == "Caliber9x18PM" && GetItemName(run, itemId).Contains("shrapnel"))
        {
            return false;
        }
        // Skip these calibers as they are for things we don't spawn on bots (or we already have like the disks)
        if (caliber == "Caliber127x108" || caliber == "Caliber30x29" || caliber == "Caliber26x75" || caliber == "Caliber20x1mm")
        {
            return false;
        }

        if (run._vanillaAmmoLookup.Contains(itemId))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    ///     Check if the item is banned from import
    ///     Check if the item is ammo
    ///     The Caliber9x18PM caliber is also used for grenade shrapnel, so lets check those and skip if they are shrapnel
    ///     Go ahead and check specific calibers to skip, these are usually used for mounted weapons on the map. We don't spawn
    ///     these
    ///     If all of these pass, go ahead and check if the vanilla dictionary contains the item, if it does then skip it
    ///     If all checks are completed, go ahead and mark the item for import
    /// </summary>
    public bool AmmoCaliberNeedsAdded(ImportRunContext run, string caliber)
    {
        return !run._vanillaAmmoDictionary.ContainsKey(caliber);
    }

    public string GetAmmoCaliber(TemplateItem weaponTemplate)
    {
        var properties = weaponTemplate.Properties;
        var caliber = properties?.Caliber;
        if (string.IsNullOrEmpty(caliber))
        {
            caliber = properties?.AmmoCaliber;
        }

        return caliber == "Caliber9x18PMM" ? "Caliber9x18PM" : caliber ?? string.Empty;
    }

    /// <summary>
    ///     Get the cartridge ids from a weapon's magazine template that work with the weapon
    /// </summary>
    /// <param name="weaponTemplate">Weapon db template to get magazine cartridges for</param>
    /// <returns>Hashset of cartridge tpls</returns>
    /// <exception cref="ArgumentNullException">Thrown when weaponTemplate is null.</exception>
    public HashSet<MongoId> GetCompatibleCartridgesFromMagazineTemplate(TemplateItem weaponTemplate)
    {
        var magazineSlot = weaponTemplate.Properties?.Slots?.FirstOrDefault(slot => slot.Name == "mod_magazine");
        if (magazineSlot is null)
        {
            return [];
        }

        var magazineTemplate = itemHelper.GetItem(
            magazineSlot.Properties?.Filters?.FirstOrDefault()?.Filter?.FirstOrDefault() ?? MongoId.Empty()
        );
        if (magazineTemplate.Value?.Properties == null)
        {
            return [];
        }

        var cartridges =
            magazineTemplate.Value.Properties.Slots?.FirstOrDefault()?.Properties?.Filters?.FirstOrDefault()?.Filter
            ?? magazineTemplate.Value.Properties.Cartridges?.FirstOrDefault()?.Properties?.Filters?.FirstOrDefault()?.Filter;

        return cartridges ?? [];
    }

    /// <summary>
    ///     Return the weapon slots allowed by the loaded inventory filters, preferring Holster.
    /// </summary>
    public IReadOnlyList<ApbsEquipmentSlots> GetWeaponSlots(MongoId itemId)
    {
        if (!itemHelper.IsOfBaseclasses(itemId, _allImportableWeaponBaseClasses) || IsScabbard(itemId))
        {
            return [];
        }

        return IsHolster(itemId) ? [ApbsEquipmentSlots.Holster] : GetSlotsForPrimaryWeapon(itemId);
    }

    private bool IsWeaponAllowedInSlot(MongoId itemId, string slotName)
    {
        var defaultInventory = itemHelper.GetItem(ItemTpl.INVENTORY_DEFAULT).Value;
        var allowedItems =
            defaultInventory
                ?.Properties?.Slots?.FirstOrDefault(slot => string.Equals(slot.Name, slotName, StringComparison.OrdinalIgnoreCase))
                ?.Properties?.Filters?.SelectMany(filter => filter.Filter ?? [])
                .ToHashSet()
            ?? [];

        return allowedItems.Contains(itemId) || itemHelper.IsOfBaseclasses(itemId, allowedItems);
    }

    /// <summary>
    ///     Is the item or one of its parents allowed in the Holster slot?
    /// </summary>
    public bool IsHolster(MongoId itemId)
    {
        return IsWeaponAllowedInSlot(itemId, "Holster");
    }

    /// <summary>
    ///     Is the item eligible for at least one primary slot instead of Holster?
    /// </summary>
    public bool IsPrimaryWeapon(MongoId itemId)
    {
        return GetSlotsForPrimaryWeapon(itemId).Count > 0;
    }

    /// <summary>
    ///     Is the item supposed to go in the PrimaryLongRange slot?
    /// </summary>
    public bool IsLongRangePrimaryWeapon(MongoId itemId)
    {
        return itemHelper.IsOfBaseclasses(itemId, _longRangeBaseClasses);
    }

    /// <summary>
    ///     Is the item supposed to go in the Backpack slot?
    /// </summary>
    public bool IsBackpack(MongoId itemId)
    {
        return itemHelper.IsOfBaseclass(itemId, BaseClasses.BACKPACK);
    }

    /// <summary>
    ///     Is the item supposed to go in the Face cover slot?
    /// </summary>
    public bool IsFacecover(MongoId itemId)
    {
        return itemHelper.IsOfBaseclass(itemId, BaseClasses.FACE_COVER);
    }

    /// <summary>
    ///     Is the item supposed to go in the Tactical Rig slot?
    /// </summary>
    public bool IsRigSlot(MongoId itemId)
    {
        return itemHelper.IsOfBaseclass(itemId, BaseClasses.VEST);
    }

    /// <summary>
    ///     Is the item supposed to go in the ArmouredRig Data slot?
    /// </summary>
    public bool IsArmouredRig(TemplateItem? itemDetails)
    {
        // Armoured Rigs have Slots, Tactical Rigs do not
        return itemDetails?.Properties?.Slots != null && itemDetails.Properties.Slots.Any();
    }

    /// <summary>
    ///     Is the item supposed to go in the ArmourVest slot?
    /// </summary>
    public bool IsArmourVest(MongoId itemId)
    {
        return itemHelper.IsOfBaseclass(itemId, BaseClasses.ARMOR);
    }

    /// <summary>
    ///     Is the item supposed to go in the Armband slot?
    /// </summary>
    public bool IsArmband(MongoId itemId)
    {
        return itemHelper.IsOfBaseclass(itemId, BaseClasses.ARM_BAND);
    }

    /// <summary>
    ///     Is the item supposed to go in the Headphones slot?
    /// </summary>
    public bool IsHeadphones(MongoId itemId)
    {
        return itemHelper.IsOfBaseclass(itemId, BaseClasses.HEADPHONES);
    }

    /// <summary>
    ///     Is the item supposed to go in the Headwear slot?
    /// </summary>
    public bool IsHeadwear(MongoId itemId)
    {
        return itemHelper.IsOfBaseclass(itemId, BaseClasses.HEADWEAR);
    }

    /// <summary>
    ///     Is the item supposed to go in the Knife slot?
    /// </summary>
    public bool IsScabbard(MongoId itemId)
    {
        return itemHelper.IsOfBaseclass(itemId, BaseClasses.KNIFE);
    }

    /// <summary>
    ///     Is the item supposed to go in the Eyeglasses slot?
    /// </summary>
    public bool IsEyeglasses(MongoId itemId)
    {
        return itemHelper.IsOfBaseclass(itemId, BaseClasses.VISORS);
    }

    /// <summary>
    ///     Is the item a pack n strap belt?
    /// </summary>
    public bool IsPackNStrapBelt(MongoId itemId)
    {
        return itemHelper.IsOfBaseclass(itemId, _baseClassPackNStrapBelt);
    }

    /// <summary>
    ///     Marks the pack n strap belts as unlootable
    ///     Controlled by the mod config
    /// </summary>
    public void MarkPackNStrapUnlootable(TemplateItem itemDetails)
    {
        if (itemDetails.Properties is null)
        {
            return;
        }

        var unlootableFromSide = new List<PlayerSideMask> { PlayerSideMask.Bear, PlayerSideMask.Usec, PlayerSideMask.Savage };
        itemDetails.Properties.Unlootable = true;
        itemDetails.Properties.UnlootableFromSide = unlootableFromSide;
        itemDetails.Properties.UnlootableFromSlot = "ArmBand";
    }

    /// <summary>
    ///     Returns the weight for an imported weapon in the given slot.
    ///     If using DynamicWeighting return the following:
    ///     At multiplier 1.0 each modded weapon has the same individual selection chance as the average vanilla weapon.
    ///     Below 1.0 = modded less likely than average vanilla, above 1.0 = modded more likely than average vanilla.
    /// </summary>
    public double GetWeaponSlotWeight(
        ImportRunContext run,
        ApbsEquipmentSlots slot,
        string botType,
        double vanillaWeightSum = 0,
        int vanillaCount = 0
    )
    {
        var staticWeight = IsPrimary(slot) ? GetPrimaryWeaponWeight(run, botType) : GetStaticNonPrimaryWeight(slot, botType);

        if (!run.Config.CompatibilityConfig.UseDynamicWeaponWeights || vanillaCount == 0 || vanillaWeightSum == 0)
        {
            return staticWeight;
        }

        var averageVanillaWeight = vanillaWeightSum / vanillaCount;
        var multiplier = botType.ToLowerInvariant() switch
        {
            "pmc" => run.Config.CompatibilityConfig.DynamicWeaponWeightMultipliers.Pmc,
            "scav" => run.Config.CompatibilityConfig.DynamicWeaponWeightMultipliers.Scav,
            _ => run.Config.CompatibilityConfig.DynamicWeaponWeightMultipliers.Follower,
        };
        return Math.Max(1, Math.Round(averageVanillaWeight * multiplier, 2));
    }

    private double GetStaticNonPrimaryWeight(ApbsEquipmentSlots slot, string botType)
    {
        return botType switch
        {
            "pmc" => slot switch
            {
                ApbsEquipmentSlots.Holster => 5,
                ApbsEquipmentSlots.Scabbard => 6,
                _ => 1,
            },
            "scav" => slot switch
            {
                _ => 1,
            },
            _ => slot switch
            {
                ApbsEquipmentSlots.Holster => 3,
                ApbsEquipmentSlots.Scabbard => 3,
                _ => 1,
            },
        };
    }

    /// <summary>
    ///     Is the slot being checked a primary weapon slot?
    /// </summary>
    private bool IsPrimary(ApbsEquipmentSlots slot)
    {
        return slot
            is ApbsEquipmentSlots.FirstPrimaryWeapon_LongRange
                or ApbsEquipmentSlots.FirstPrimaryWeapon_ShortRange
                or ApbsEquipmentSlots.SecondPrimaryWeapon_LongRange
                or ApbsEquipmentSlots.SecondPrimaryWeapon_ShortRange;
    }

    /// <summary>
    ///     Returns the Mod Config values for the imported weapon weights
    ///     This is a shortcut helper method for GetWeaponSlotWeight so we don't need additional logic there
    /// </summary>
    private int GetPrimaryWeaponWeight(ImportRunContext run, string botType)
    {
        return botType switch
        {
            "pmc" => run.Config.CompatibilityConfig.PmcWeaponWeights,
            "scav" => run.Config.CompatibilityConfig.ScavWeaponWeights,
            "default" => run.Config.CompatibilityConfig.FollowerWeaponWeights,
            _ => 1,
        };
    }

    /// <summary>
    ///     Returns the weight for an imported equipment item in the given slot.
    ///     Follows the same individual parity logic as weapons — at 1.0 each modded item matches the average vanilla item
    ///     weight for that slot.
    /// </summary>
    public double GetGearSlotWeight(
        ImportRunContext run,
        ApbsEquipmentSlots slot,
        TemplateItem templateItem,
        bool isScav = false,
        double vanillaWeightSum = 0,
        int vanillaCount = 0,
        int tier = 0,
        Dictionary<MongoId, double>? vanillaPool = null
    )
    {
        double weight;
        if (isScav && run.Config.CompatibilityConfig.ForceScavEquipmentWeight)
        {
            weight = run.Config.CompatibilityConfig.ForceScavEquipmentWeightValue;
        }
        else if (!run.Config.CompatibilityConfig.UseDynamicEquipmentWeights || vanillaCount == 0 || vanillaWeightSum == 0)
        {
            weight = GetStaticGearSlotWeight(run, slot, templateItem);
        }
        else
        {
            var multiplier = GetEquipmentSlotMultiplier(run, slot, templateItem);
            var averageVanillaWeight = vanillaWeightSum / vanillaCount;

            weight = Math.Max(1, Math.Round(averageVanillaWeight * multiplier, 2));
        }

        if (!run.Config.CompatibilityConfig.EnableModdedEquipment || !run.Config.CompatibilityConfig.BalanceVariantEquipment)
        {
            return weight;
        }

        var variantCount = run._equipmentVariantCounts.GetValueOrDefault((templateItem.Id, tier), 1);
        var splitWeight = variantCount > 1 ? Math.Max(1, Math.Round(weight / variantCount)) : weight;
        if (splitWeight < weight)
        {
            run._splitEquipmentVariants.TryAdd(templateItem.Id, 0);
        }

        if (vanillaPool is not null && run._equipmentVariantMatches.TryGetValue(templateItem.Id, out var matches))
        {
            var vanillaWeight = matches
                .Where(id => !IsBlacklistedViaModConfig(run, id, tier))
                .Select(id => vanillaPool.GetValueOrDefault(id))
                .Where(value => double.IsFinite(value) && value > 0)
                .DefaultIfEmpty(0)
                .Min();
            if (vanillaWeight > 0)
            {
                return Math.Min(splitWeight, Math.Abs(vanillaWeight - 1) < 0.001 ? 1 : vanillaWeight / 2);
            }
        }

        return splitWeight;
    }

    /// <summary>Read an item name from the current import's locale dictionary.</summary>
    /// <param name="run">Settings, target pools and state for this import run.</param>
    /// <param name="itemId">Item to name.</param>
    public string GetItemName(ImportRunContext run, MongoId itemId)
    {
        var localeDb = run._localeDb;
        if (localeDb is null)
        {
            return itemHelper.GetItemName(itemId);
        }

        if (localeDb.TryGetValue($"{itemId} Name", out var name) && name.Length > 0)
        {
            return name;
        }

        return localeDb.GetValueOrDefault($"{itemId} ShortName") ?? string.Empty;
    }

    private static string GetEquipmentVariantName(string name)
    {
        name = name.Trim();
        var suffixStart = name.LastIndexOf('(');
        if (suffixStart < 0 || !name.EndsWith(')'))
        {
            return name;
        }

        var suffix = name[(suffixStart + 1)..^1];
        var separator = suffix.LastIndexOf(',');
        var baseName = name[..suffixStart].TrimEnd();
        return separator < 0 ? baseName : $"{baseName} ({suffix[..separator].Trim()})";
    }

    public void BuildEquipmentVariantCounts(ImportRunContext run, IEnumerable<TemplateItem> candidates)
    {
        if (!run.Config.CompatibilityConfig.EnableModdedEquipment || !run.Config.CompatibilityConfig.BalanceVariantEquipment)
        {
            return;
        }

        var vanillaNames = run._vanillaEquipmentSlotDictionary.ToDictionary(
            entry => entry.Key,
            entry =>
                entry
                    .Value.Select(id => GetEquipmentVariantName(GetItemName(run, id)))
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(name => name.Length)
                    .ToList()
        );

        var variants = new List<(MongoId ItemId, ApbsEquipmentSlots Slot, string Name)>();
        foreach (var item in candidates)
        {
            if (WeaponOrEquipmentIsVanilla(run, item.Id) || GetWeaponSlots(item.Id).Count > 0 || IsScabbard(item.Id))
            {
                continue;
            }

            var slot = ClassifyEquipmentSlot(item, run._mountedHeadphones);
            if (slot is null)
            {
                continue;
            }

            var itemName = GetEquipmentVariantName(GetItemName(run, item.Id));
            if (!string.IsNullOrWhiteSpace(itemName))
            {
                variants.Add((item.Id, slot.Value, itemName));
            }
        }

        var families = variants
            .Select(variant =>
            {
                var vanillaName = vanillaNames
                    .GetValueOrDefault(variant.Slot)
                    ?.FirstOrDefault(name => variant.Name.Contains(name, StringComparison.OrdinalIgnoreCase));

                var familyName =
                    vanillaName
                    ?? variants
                        .Where(other => other.Slot == variant.Slot && variant.Name.Contains(other.Name, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(other => other.Name.Length)
                        .First()
                        .Name;
                if (vanillaName is not null)
                {
                    run._equipmentVariantMatches[variant.ItemId] = run._vanillaEquipmentSlotDictionary[variant.Slot]
                        .Where(id =>
                            string.Equals(GetEquipmentVariantName(GetItemName(run, id)), vanillaName, StringComparison.OrdinalIgnoreCase)
                        )
                        .ToHashSet();
                }

                run._equipmentVariantFamilies[variant.ItemId] = (variant.Slot, familyName.ToUpperInvariant());
                return variant with { Name = familyName.ToUpperInvariant() };
            })
            .ToList();

        var startTier = Math.Clamp(run.Config.CompatibilityConfig.InitalTierAppearance, 1, 7);
        for (var tier = startTier; tier <= 7; tier++)
        {
            var innerTier = tier;
            var groups = families
                .Where(variant =>
                    !IsBlacklistedViaModConfig(run, variant.ItemId, innerTier)
                    && itemHelper.GetItem(variant.ItemId).Value is { } templateItem
                    && !IfArmouredHelmetAndShouldSkip(templateItem, innerTier)
                )
                .GroupBy(variant => (variant.Slot, variant.Name));

            foreach (var group in groups)
            {
                var count = group.Count();
                foreach (var variant in group)
                {
                    run._equipmentVariantCounts[(variant.ItemId, tier)] = count;
                }
            }
        }
    }

    /// <summary>Summarise matched equipment variants and actual weight splits once per import run.</summary>
    public void LogEquipmentVariantSummary(ImportRunContext run)
    {
        if (
            run.IsPreview
            || !run.Config.CompatibilityConfig.EnableModdedEquipment
            || !run.Config.CompatibilityConfig.BalanceVariantEquipment
        )
        {
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var imported = run._uniqueEquipment.Keys.ToHashSet();
        var vanillaMatched = run._equipmentVariantMatches.Keys.Where(imported.Contains).ToHashSet();

        var variants = run
            ._equipmentVariantCounts.Where(entry => entry.Value > 1 && imported.Contains(entry.Key.ItemId))
            .Select(entry => entry.Key.ItemId)
            .ToHashSet();
        variants.UnionWith(vanillaMatched);

        var groupCount = variants.Select(id => run._equipmentVariantFamilies[id]).Distinct().Count();
        var splitItems = run._splitEquipmentVariants.Keys.Where(imported.Contains).ToList();
        var splitGroups = splitItems.Select(id => run._equipmentVariantFamilies[id]).Distinct().Count();
        apbsLogger.Debug(
            $"[IMPORT] [{stopwatch.ElapsedMilliseconds}ms] Equipment variants: {groupCount:N0} groups containing {variants.Count:N0} items ({vanillaMatched.Count:N0} matched to vanilla); {splitGroups:N0} groups containing {splitItems.Count:N0} items had weights split."
        );
    }

    private int GetStaticGearSlotWeight(ImportRunContext run, ApbsEquipmentSlots slot, TemplateItem templateItem)
    {
        var gridLength = templateItem.Properties?.Grids?.Count() ?? 0;
        var equipmentSlotsLength = templateItem.Properties?.Slots?.Count() ?? 0;
        var armorClass = templateItem.Properties?.ArmorClass ?? 0;
        return slot switch
        {
            ApbsEquipmentSlots.ArmBand => run.Config.CompatibilityConfig.ArmBandWeight,
            ApbsEquipmentSlots.ArmorVest => run.Config.CompatibilityConfig.ArmourVestWeight,
            ApbsEquipmentSlots.ArmouredRig => run.Config.CompatibilityConfig.ArmouredRigWeight,
            ApbsEquipmentSlots.Backpack => run.Config.CompatibilityConfig.BackpackWeight,
            ApbsEquipmentSlots.Eyewear => run.Config.CompatibilityConfig.EyewearWeight,
            ApbsEquipmentSlots.Earpiece => run.Config.CompatibilityConfig.EarpieceWeight,
            ApbsEquipmentSlots.FaceCover when armorClass > 2 => run.Config.CompatibilityConfig.FaceCoverAc2Weight,
            ApbsEquipmentSlots.FaceCover when armorClass > 0 => run.Config.CompatibilityConfig.FaceCoverAc0Weight,
            ApbsEquipmentSlots.FaceCover => run.Config.CompatibilityConfig.FaceCoverWeight,
            ApbsEquipmentSlots.Headwear when equipmentSlotsLength > 0 => run.Config.CompatibilityConfig.HeadwearESlotWeight,
            ApbsEquipmentSlots.Headwear => run.Config.CompatibilityConfig.HeadwearWeight,
            ApbsEquipmentSlots.TacticalVest when gridLength > 10 => run.Config.CompatibilityConfig.TacticalVestGLengthWeight,
            ApbsEquipmentSlots.TacticalVest => run.Config.CompatibilityConfig.TacticalVestWeight,
            _ => 15,
        };
    }

    public double GetEquipmentSlotMultiplierPublic(ImportRunContext run, ApbsEquipmentSlots slot, TemplateItem? templateItem = null)
    {
        return GetEquipmentSlotMultiplier(run, slot, templateItem);
    }

    private double GetEquipmentSlotMultiplier(ImportRunContext run, ApbsEquipmentSlots slot, TemplateItem? templateItem = null)
    {
        var config = run.Config.CompatibilityConfig.DynamicEquipmentWeightMultipliers;

        return slot switch
        {
            ApbsEquipmentSlots.Headwear => templateItem?.Properties?.Slots?.Any() == true ? config.HeadwearWithSlots : config.Headwear,
            ApbsEquipmentSlots.FaceCover => (templateItem?.Properties?.ArmorClass ?? 0) switch
            {
                > 2 => config.FaceCoverAc2,
                > 0 => config.FaceCoverAc0,
                _ => config.FaceCover,
            },
            ApbsEquipmentSlots.TacticalVest => (templateItem?.Properties?.Grids?.Count() ?? 0) > 10
                ? config.TacticalVestLargeGrid
                : config.TacticalVest,
            ApbsEquipmentSlots.ArmorVest => config.ArmorVest,
            ApbsEquipmentSlots.ArmouredRig => config.ArmouredRig,
            ApbsEquipmentSlots.Backpack => config.Backpack,
            ApbsEquipmentSlots.Eyewear => config.Eyewear,
            ApbsEquipmentSlots.Earpiece => config.Earpiece,
            ApbsEquipmentSlots.ArmBand => config.ArmBand,
            _ => 1.0,
        };
    }

    /// <summary>
    ///     Tier imported helmets by their highest supported armour class, including inserts.
    ///     Non-armoured headwear keeps its existing tier availability.
    /// </summary>
    public bool IfArmouredHelmetAndShouldSkip(TemplateItem templateItem, int currentTier)
    {
        if (!itemHelper.IsOfBaseclass(templateItem.Id, BaseClasses.HEADWEAR))
        {
            return false;
        }

        var armorClass = templateItem.Properties?.ArmorClass ?? 0;
        var visited = new HashSet<MongoId> { templateItem.Id };
        var pending = new Queue<TemplateItem>();
        pending.Enqueue(templateItem);

        while (pending.TryDequeue(out var parent))
        {
            foreach (var slot in parent.Properties?.Slots ?? [])
            {
                foreach (var itemId in slot.Properties?.Filters?.SelectMany(filter => filter.Filter ?? []) ?? [])
                {
                    if (!visited.Add(itemId) || !templateTable.Items.TryGetValue(itemId, out var child))
                    {
                        continue;
                    }

                    armorClass = Math.Max(armorClass, child.Properties?.ArmorClass ?? 0);
                    pending.Enqueue(child);
                }
            }
        }

        if (armorClass >= 4)
        {
            return currentTier < 3;
        }

        if (armorClass == 3)
        {
            return currentTier > 4;
        }

        if (armorClass > 0)
        {
            return currentTier > 2;
        }

        return false;
    }

    public bool AreHeadphonesMountable(TemplateItem headphoneTemplateItem)
    {
        return headphoneTemplateItem.Properties?.BlocksEarpiece != null && (bool)headphoneTemplateItem.Properties?.BlocksEarpiece.Value;
    }

    /// <summary>Includes magazines and cylinders needed to feed bot weapons, even when marked optional.</summary>
    public static bool IsRequiredWeaponSlot(Slot slot)
    {
        return slot.Required || slot.Name?.StartsWith("mod_magazine", StringComparison.OrdinalIgnoreCase) == true;
    }

    public bool IsBannedAttachment(MongoId itemId)
    {
        return _bannedAttachments.Contains(itemId);
    }

    public bool AttachmentNeedsImporting(ImportRunContext run, TemplateItem parentItem, TemplateItem itemToAdd, string slot)
    {
        var category = itemHelper.IsOfBaseclass(itemToAdd.Id, BaseClasses.AMMO)
            ? ModImportCategory.Ammunition
            : ModImportCategory.Attachments;
        if (
            category == ModImportCategory.Ammunition
            && !AmmoCaliberNeedsAdded(run, GetAmmoCaliber(itemToAdd))
            && modItemOwnershipService.IsExcluded(itemToAdd.Id, category, run.Config.CompatibilityConfig)
        )
        {
            return false;
        }

        if (_bannedAttachments.Contains(itemToAdd.Id))
        {
            return false;
        }

        if (
            (IsVanillaAttachment(run, parentItem.Id) || WeaponOrEquipmentIsVanilla(run, parentItem.Id))
            && (
                !run.Config.CompatibilityConfig.EnableModdedAttachments
                || modItemOwnershipService.IsExcluded(itemToAdd.Id, ModImportCategory.Attachments, run.Config.CompatibilityConfig)
            )
        )
        {
            return false;
        }

        if (run.Config.CompatibilityConfig.EnableSafeGuard)
        {
            if (
                (IsVanillaAttachment(run, parentItem.Id) || WeaponOrEquipmentIsVanilla(run, parentItem.Id))
                && IsVanillaAttachment(run, itemToAdd.Id)
            )
            {
                return false;
            }
        }

        if (VssValCheck(parentItem, slot))
        {
            return false;
        }

        if (Ar15Mod1Check(parentItem, slot))
        {
            return false;
        }

        if (parentItem.Id == "66839591f4d0cba7b041b2af") // Patriot M4A1 - specific compat since it always has a blocking front sight for mod_scope slots
        {
            if (slot == "mod_scope")
            {
                return false;
            }

            if (slot == "mod_sight_rear")
            {
                return itemToAdd.Id == "6683957f2e516f6146af483d"; // Patriot carry handle - always allow this because its the only thing in the slot that allows visibility over the front sight
            }
        }

        if (MagazineWithNoCount(itemToAdd, slot))
        {
            return false;
        }

        if (IsFrontOrRearSightAndVanillaItem(run, parentItem, slot))
        {
            return false;
        }

        if (IsBannedModScope000(parentItem, itemToAdd, slot))
        {
            return false;
        }

        if (IsFrontOrRearSightAndDoesntFold(parentItem, itemToAdd, slot))
        {
            return false;
        }

        return true;
    }

    public bool IsVanillaAttachment(ImportRunContext run, MongoId itemId)
    {
        return run._vanillaAttachmentLookup.Contains(itemId);
    }

    private bool VssValCheck(TemplateItem parentItem, string slot)
    {
        return (
                parentItem.Id == ItemTpl.MARKSMANRIFLE_VSS_VINTOREZ_9X39_SPECIAL_SNIPER_RIFLE
                || parentItem.Id == ItemTpl.ASSAULTRIFLE_AS_VAL_9X39_SPECIAL_ASSAULT_RIFLE
                || parentItem.Id == ItemTpl.ASSAULTRIFLE_AS_VAL_MOD4_9X39_SPECIAL_ASSAULT_RIFLE
            )
            && slot == "mod_mount_000";
    }

    private bool Ar15Mod1Check(TemplateItem parentItem, string slot)
    {
        return parentItem.Id == ItemTpl.HANDGUARD_AR15_AB_ARMS_MOD1 && slot == "mod_scope";
    }

    private bool MagazineWithNoCount(TemplateItem itemToAdd, string slot)
    {
        return slot.StartsWith("mod_magazine", StringComparison.OrdinalIgnoreCase) && GetMagazineCapacity(itemToAdd) <= 0;
    }

    private bool IsFrontOrRearSightAndVanillaItem(ImportRunContext run, TemplateItem parentItem, string slot)
    {
        return slot.StartsWith("mod_sight_") && run._vanillaAttachmentLookup.Contains(parentItem.Id);
    }

    private bool IsBannedModScope000(TemplateItem parentItem, TemplateItem itemToAdd, string slot)
    {
        return slot == "mod_scope_000"
            && !_primaryModScope000Parents.Contains(parentItem.Id)
            && !_modScope000Whitelist.Contains(itemToAdd.Id);
    }

    private bool IsFrontOrRearSightAndDoesntFold(TemplateItem parentItem, TemplateItem itemToAdd, string slot)
    {
        if (!slot.StartsWith("mod_sight_") || _foldingModSights.Contains(itemToAdd.Id))
        {
            return false;
        }

        var filters = parentItem
            .Properties?.Slots?.FirstOrDefault(s => s.Name == slot)
            ?.Properties?.Filters?.FirstOrDefault(f => f.Filter != null && f.Filter.Count > 0)
            ?.Filter;

        if (filters != null && filters.All(id => !_foldingModSights.Contains(id)))
        {
            return false;
        }

        return true;
    }

    public void BuildVanillaAttachmentTierLookup(ImportRunContext run)
    {
        run._vanillaAttachmentsByTier = Enumerable
            .Range(1, 7)
            .ToDictionary(
                tier => tier,
                tier =>
                    itemImportTierHelper
                        .GetModsTierData(tier, true)
                        .Values.SelectMany(slots => slots.Values)
                        .SelectMany(items => items)
                        .Where(id => IsVanillaAttachment(run, id))
                        .ToHashSet()
            );
    }

    public bool AttachmentShouldBeInTier(
        ImportRunContext run,
        TemplateItem parentItem,
        TemplateItem itemToAdd,
        string slot,
        int tier,
        TemplateItem? weaponTemplate = null
    )
    {
        var isScopeSlot = slot.StartsWith("mod_scope");
        var isOpticMount =
            itemHelper.IsOfBaseclass(itemToAdd.Id, BaseClasses.MOUNT)
            && (itemToAdd.Properties?.Slots?.Any(childSlot => childSlot.Name?.StartsWith("mod_scope") == true) ?? false);
        if (IsVanillaAttachment(run, itemToAdd.Id) && (isScopeSlot || isOpticMount))
        {
            return run._vanillaAttachmentsByTier.TryGetValue(tier, out var attachments) && attachments.Contains(itemToAdd.Id);
        }

        if (slot.StartsWith("mod_magazine", StringComparison.OrdinalIgnoreCase))
        {
            return GetMagazinePoolForTier(run, parentItem, slot, tier, weaponTemplate).Contains(itemToAdd.Id);
        }

        var isRequired = parentItem.Properties?.Slots?.FirstOrDefault(x => x.Name == slot)?.Required ?? false;
        if (isRequired)
        {
            return true;
        }

        if (slot.StartsWith("mod_scope"))
        {
            return tier >= 4 && _tier4Optics.Contains(itemToAdd.Id);
        }

        if (slot.StartsWith("mod_charge"))
        {
            var ergo = itemToAdd.Properties?.Ergonomics ?? 0;

            if (!ChargeHandlePoolCoversAllTiers(parentItem, slot))
            {
                return true;
            }

            return tier switch
            {
                1 or 2 => ergo == 0,
                3 => ergo <= 1,
                _ => ergo >= 1,
            };
        }

        if (
            !slot.StartsWith("mod_stock")
            && !slot.StartsWith("mod_handguard")
            && !slot.StartsWith("mod_reciever")
            && !slot.StartsWith("mod_pistol_grip")
        )
        {
            return true;
        }

        var stat = GetStatForSlot(itemToAdd, slot);
        if (!stat.HasValue || stat.Value <= 0)
        {
            return true;
        }

        var sortedValues = GetSortedErgoValues(run, parentItem, slot);
        if (!ErgoPoolCoversAllTiers(sortedValues))
        {
            return true;
        }

        var percentile = GetPercentile(sortedValues, stat.Value);
        return IsInPercentileBandForTier(percentile, tier);
    }

    private bool ChargeHandlePoolCoversAllTiers(TemplateItem parentItem, string slot)
    {
        var hasZeroErgo = false;
        var hasPositiveErgo = false;

        foreach (var itemId in GetItemFilters(parentItem, slot))
        {
            var itemData = itemHelper.GetItem(itemId).Value;
            if (itemData == null || _bannedAttachments.Contains(itemData.Id))
            {
                continue;
            }

            var ergo = itemData.Properties?.Ergonomics ?? 0;
            if (ergo <= 0)
            {
                hasZeroErgo = true;
            }
            if (ergo >= 1)
            {
                hasPositiveErgo = true;
            }

            if (hasZeroErgo && hasPositiveErgo)
            {
                break;
            }
        }

        // T1-2 need ergo == 0, T4+ need ergo >= 1
        // If either side is missing, tiering would leave some tiers empty
        return hasZeroErgo && hasPositiveErgo;
    }

    public static int GetMagazineCapacity(TemplateItem magazine)
    {
        var chambers =
            magazine.Properties?.Slots?.Count(slot => slot.Name?.StartsWith("camora", StringComparison.OrdinalIgnoreCase) == true) ?? 0;
        return chambers > 0
            ? chambers
            : (int)(magazine.Properties?.Cartridges?.Select(slot => slot.MaxCount ?? 0).DefaultIfEmpty(0).Max() ?? 0);
    }

    public HashSet<MongoId> GetMagazinePoolForTier(
        ImportRunContext run,
        TemplateItem parentItem,
        string slot,
        int tier,
        TemplateItem? weaponTemplate = null
    )
    {
        var weapon = weaponTemplate ?? parentItem;
        return run._magazineProfiles.GetOrAdd(
            (weapon.Id, parentItem.Id, slot, tier),
            _ =>
            {
                var candidates = new Dictionary<MongoId, int>();
                var filters =
                    parentItem
                        .Properties?.Slots?.FirstOrDefault(parentSlot => parentSlot.Name == slot)
                        ?.Properties?.Filters?.SelectMany(filter => filter.Filter ?? [])
                        .Distinct()
                    ?? [];
                foreach (var id in filters)
                {
                    var magazine = itemHelper.GetItem(id).Value;
                    if (magazine is null || _bannedAttachments.Contains(id) || IsBlacklistedViaModConfig(run, id, tier))
                    {
                        continue;
                    }

                    var capacity = GetMagazineCapacity(magazine);
                    if (
                        capacity <= 0
                        || !IsVanillaAttachment(run, id) && !AttachmentNeedsImporting(run, parentItem, magazine, slot)
                        || !inventoryMagGenHelper
                            .GetCompatibleAmmo(weapon, magazine)
                            .Any(ammo => !IsBlacklistedViaModConfig(run, ammo, tier))
                    )
                    {
                        continue;
                    }
                    candidates[id] = capacity;
                }

                if (candidates.Count == 0)
                {
                    return [];
                }

                var maximum = candidates.Values.Max();
                IEnumerable<KeyValuePair<MongoId, int>> selected;
                if (tier <= 2)
                {
                    selected =
                        maximum <= 30
                            ? candidates.Where(magazine => magazine.Value < 30)
                            : candidates.Where(magazine => magazine.Value <= 30);
                    if (!selected.Any())
                    {
                        var smallest = candidates.Values.Min();
                        selected = candidates.Where(magazine => magazine.Value == smallest);
                    }
                }
                else if (maximum <= 30)
                {
                    selected = candidates.Where(magazine => magazine.Value == maximum);
                }
                else if (tier == 3)
                {
                    var target = candidates.Values.Where(capacity => capacity <= 30).DefaultIfEmpty(candidates.Values.Min()).Max();
                    selected = candidates.Where(magazine => magazine.Value == target);
                }
                else
                {
                    selected = candidates.Where(magazine => magazine.Value >= 30);
                }

                return selected.Select(magazine => magazine.Key).ToHashSet();
            }
        );
    }

    private List<double> GetSortedErgoValues(ImportRunContext run, TemplateItem parentItem, string slot)
    {
        if (VssValCheck(parentItem, slot) || Ar15Mod1Check(parentItem, slot) || IsFrontOrRearSightAndVanillaItem(run, parentItem, slot))
        {
            return [];
        }

        var values = new List<double>();
        foreach (var itemId in GetItemFilters(parentItem, slot))
        {
            var itemData = itemHelper.GetItem(itemId).Value;
            if (itemData == null || _bannedAttachments.Contains(itemData.Id))
            {
                continue;
            }

            if (IsBannedModScope000(parentItem, itemData, slot))
            {
                continue;
            }
            if (IsFrontOrRearSightAndDoesntFold(parentItem, itemData, slot))
            {
                continue;
            }

            var stat = GetStatForSlot(itemData, slot);

            if (!stat.HasValue || stat.Value <= 0)
            {
                continue;
            }

            values.Add(stat.Value);
        }

        values.Sort();
        return values;
    }

    private bool ErgoPoolCoversAllTiers(List<double> sortedValues)
    {
        if (sortedValues.Count < 8)
        {
            return false;
        }

        var range = sortedValues.Last() - sortedValues.First();
        var uniqueValues = sortedValues.Distinct().Count();

        return range >= 6 && uniqueValues >= 5;
    }

    private HashSet<MongoId> GetItemFilters(TemplateItem parentItem, string slot)
    {
        return parentItem.Properties?.Slots?.FirstOrDefault(x => x.Name == slot)?.Properties?.Filters?.FirstOrDefault()?.Filter ?? [];
    }

    private double GetPercentile(List<double> sortedValues, double stat)
    {
        var rank = sortedValues.Count(v => v <= stat);
        return (double)rank / sortedValues.Count;
    }

    private double? GetStatForSlot(TemplateItem item, string slot)
    {
        if (
            slot.StartsWith("mod_stock")
            || slot.StartsWith("mod_handguard")
            || slot.StartsWith("mod_reciever")
            || slot.StartsWith("mod_pistol_grip")
        )
        {
            return item.Properties?.Ergonomics;
        }

        return null;
    }

    private bool IsInPercentileBandForTier(double percentile, int tier)
    {
        return tier switch
        {
            1 => percentile <= 0.35, // bottom 35%
            2 => percentile <= 0.50, // bottom 50%
            3 => percentile <= 0.65, // bottom 65%
            4 => percentile >= 0.35, // top 65% (overlap t3)
            5 => percentile >= 0.45, // top 55%
            6 => percentile >= 0.55, // top 45%
            7 => percentile >= 0.70, // top 30%
            _ => true,
        };
    }

    /// <summary>
    ///     Check if the item is banned from import
    /// </summary>
    public bool IsBlacklistedViaModConfig(ImportRunContext run, MongoId itemId, int tier)
    {
        return run._fullModConfigBlacklist[tier].Contains(itemId);
    }

    public bool IsWttBossWeapon(ImportRunContext run, MongoId itemId)
    {
        return _armouryBossVariantWeapons.Contains(itemId);
    }

    public string[] BossAssignmentPerWtt(MongoId itemId)
    {
        return _bossWeaponLookup.TryGetValue(itemId, out var bossList) ? bossList : [];
    }
}
