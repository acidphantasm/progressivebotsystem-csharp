using System.Collections.Concurrent;
using ProgressiveBotSystem.Models.Enums;
using SPTarkov.Server.Core.Models.Common;

namespace ProgressiveBotSystem.Models;

public sealed class ImportRunContext(
    ApbsServerConfig config,
    ApbsBlacklistConfig blacklist,
    AllTierData cleanData,
    AllTierData data,
    bool isPreview = false
)
{
    internal readonly Lock _ammoLock = new();

    internal readonly Lock _equipmentLock = new();
    internal readonly Dictionary<(MongoId ItemId, int Tier), int> _equipmentVariantCounts = new();
    internal readonly Dictionary<MongoId, (ApbsEquipmentSlots Slot, string Name)> _equipmentVariantFamilies = new();
    internal readonly Dictionary<MongoId, HashSet<MongoId>> _equipmentVariantMatches = new();

    internal readonly ConcurrentDictionary<MongoId, byte> _loggedRecursiveItems = new();
    internal readonly ConcurrentDictionary<(MongoId Weapon, MongoId Parent, string Slot, int Tier), HashSet<MongoId>> _magazineProfiles =
        new();
    internal readonly Lock _modsLock = new();

    internal readonly ConcurrentDictionary<MongoId, byte> _mountedHeadphones = new();

    internal readonly ConcurrentDictionary<(MongoId ParentId, string Slot, MongoId ChildId, int Tier), byte> _processedModCombos = new();
    internal readonly ConcurrentDictionary<
        (MongoId ParentId, string Slot, MongoId ChildId, int Tier),
        byte
    > _processedVanillaWeaponModCombos = new();

    internal readonly ConcurrentDictionary<ApbsEquipmentSlots, int> _slotImportCounts = new();
    internal readonly ConcurrentDictionary<MongoId, byte> _splitEquipmentVariants = new();
    internal readonly bool _testMode = false;
    internal readonly ConcurrentDictionary<MongoId, byte> _uniqueAmmo = new();
    internal readonly ConcurrentDictionary<string, byte> _uniqueCalibers = new();

    internal readonly ConcurrentDictionary<MongoId, byte> _uniqueEquipment = new();
    internal readonly ConcurrentDictionary<MongoId, byte> _uniqueEquipmentAttachments = new();

    internal readonly ConcurrentDictionary<MongoId, byte> _uniqueVanillaWeaponModAttachment = new();
    internal readonly ConcurrentDictionary<MongoId, byte> _uniqueWeaponAttachments = new();

    internal readonly ConcurrentDictionary<MongoId, byte> _uniqueWeapons = new();

    internal bool _alreadyRan;
    internal int _ammoPoolEntries;
    internal Dictionary<(ApbsEquipmentSlots Slot, int Tier, string BotType), (double WeightSum, int ItemCount)> _baselineSlotData = new();

    internal int _bearClothingCounter;
    internal int _caliberCounter;
    internal int _equipmentAttachmentCounter;
    internal int _equipmentCounter;

    internal Dictionary<int, HashSet<MongoId>> _fullModConfigBlacklist = new();
    internal IReadOnlyDictionary<string, string>? _localeDb;
    internal int _usecClothingCounter;

    internal Dictionary<string, HashSet<MongoId>> _vanillaAmmoDictionary = new();
    internal HashSet<MongoId> _vanillaAmmoLookup = [];
    internal HashSet<MongoId> _vanillaAttachmentLookup = [];
    internal Dictionary<int, HashSet<MongoId>> _vanillaAttachmentsByTier = new();
    internal Dictionary<string, Dictionary<string, HashSet<MongoId>>> _vanillaClothingBotSlotDictionary = new();
    internal HashSet<MongoId> _vanillaClothingLookup = [];

    internal HashSet<MongoId> _vanillaEquipmentLookup = [];

    internal Dictionary<ApbsEquipmentSlots, HashSet<MongoId>> _vanillaEquipmentSlotDictionary = new();
    internal int _vanillaWeaponModAttachmentCounter;
    internal int _weaponAttachmentCounter;
    internal int _weaponCounter;
    public ApbsServerConfig Config { get; } = config;
    public ApbsBlacklistConfig Blacklist { get; } = blacklist;
    public AllTierData CleanData { get; } = cleanData;
    public AllTierData Data { get; } = data;
    public bool IsPreview { get; } = isPreview;
}
