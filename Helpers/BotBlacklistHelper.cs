using ProgressiveBotSystem.Globals;
using SPTarkov.DI.Annotations;

namespace ProgressiveBotSystem.Helpers;

[Injectable(InjectionType.Singleton)]
public class BotBlacklistHelper
{
    /// <summary>
    ///     Used to get and return the correct weapon blacklist data that was deserialized from either the preset or the
    ///     default data
    /// </summary>
    public List<string> GetWeaponBlacklistTierData(int tier)
    {
        return ModConfig.Blacklist.WeaponBlacklist.GetTier(tier, "ModConfig - Weapon Blacklist doesn't exist. Report this.");
    }

    /// <summary>
    ///     Used to get and return the correct equipment blacklist data that was deserialized from either the preset or the
    ///     default data
    /// </summary>
    public List<string> GetEquipmentBlacklistTierData(int tier)
    {
        return ModConfig.Blacklist.EquipmentBlacklist.GetTier(tier, "ModConfig - Equipment Blacklist doesn't exist. Report this.");
    }

    /// <summary>
    ///     Used to get and return the correct ammo blacklist data that was deserialized from either the preset or the default
    ///     data
    /// </summary>
    public List<string> GetAmmoBlacklistTierData(int tier)
    {
        return ModConfig.Blacklist.AmmoBlacklist.GetTier(tier, "ModConfig - Ammo Blacklist doesn't exist. Report this.");
    }

    /// <summary>
    ///     Used to get and return the correct attachment blacklist data that was deserialized from either the preset or the
    ///     default data
    /// </summary>
    public List<string> GetAttachmentBlacklistTierData(int tier)
    {
        return ModConfig.Blacklist.AttachmentBlacklist.GetTier(tier, "ModConfig - Attachment Blacklist doesn't exist. Report this.");
    }

    /// <summary>
    ///     Used to get and return the correct clothing blacklist data that was deserialized from either the preset or the
    ///     default data
    /// </summary>
    public List<string> GetClothingBlacklistTierData(int tier)
    {
        return ModConfig.Blacklist.ClothingBlacklist.GetTier(tier, "ModConfig - Clothing Blacklist doesn't exist. Report this.");
    }
}
