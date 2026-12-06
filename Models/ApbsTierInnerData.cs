using System.Text.Json.Serialization;
using ProgressiveBotSystem.Models.Enums;
using SPTarkov.Server.Core.Models.Common;

namespace ProgressiveBotSystem.Models;

public class BotChancesData
{
    [JsonPropertyName("chances")]
    public ApbsChances Chances { get; set; }
}

public class ApbsChances
{
    [JsonPropertyName("equipment")]
    public Dictionary<string, double> EquipmentChances { get; set; }

    [JsonPropertyName("equipmentMods")]
    public Dictionary<string, double> EquipmentModsChances { get; set; }

    [JsonPropertyName("weaponMods")]
    public Dictionary<string, double> WeaponModsChances { get; set; }

    [JsonPropertyName("assaultCarbine")]
    public Dictionary<string, double> AssaultCarbineChances { get; set; }

    [JsonPropertyName("sniperRifle")]
    public Dictionary<string, double> SniperRifleChances { get; set; }

    [JsonPropertyName("marksmanRifle")]
    public Dictionary<string, double> MarksmanRifleChances { get; set; }

    [JsonPropertyName("assaultRifle")]
    public Dictionary<string, double> AssaultRifleChances { get; set; }

    [JsonPropertyName("machinegun")]
    public Dictionary<string, double> MachineGunChances { get; set; }

    [JsonPropertyName("smg")]
    public Dictionary<string, double> SubmachineGunChances { get; set; }

    [JsonPropertyName("handgun")]
    public Dictionary<string, double> HandgunChances { get; set; }

    [JsonPropertyName("revolver")]
    public Dictionary<string, double> RevolverChances { get; set; }

    [JsonPropertyName("shotgun")]
    public Dictionary<string, double> ShotgunChances { get; set; }

    [JsonPropertyName("generation")]
    public ApbsGeneration Generation { get; set; }

    public IEnumerable<(string Name, Dictionary<string, double> Data)> GetChanceGroups()
    {
        foreach (var group in GetEquipmentChanceGroups())
        {
            yield return group;
        }

        foreach (var group in GetWeaponChanceGroups())
        {
            yield return group;
        }
    }

    public IEnumerable<Dictionary<string, double>> GetWeaponChances()
    {
        foreach (var (_, chances) in GetWeaponChanceGroups())
        {
            yield return chances;
        }
    }

    public IEnumerable<(string Name, Dictionary<string, double> Data)> GetEquipmentChanceGroups()
    {
        yield return (nameof(EquipmentChances), EquipmentChances);
        yield return (nameof(EquipmentModsChances), EquipmentModsChances);
    }

    public IEnumerable<(string Name, Dictionary<string, double> Data)> GetWeaponChanceGroups()
    {
        yield return (nameof(WeaponModsChances), WeaponModsChances);
        yield return (nameof(AssaultCarbineChances), AssaultCarbineChances);
        yield return (nameof(SniperRifleChances), SniperRifleChances);
        yield return (nameof(MarksmanRifleChances), MarksmanRifleChances);
        yield return (nameof(AssaultRifleChances), AssaultRifleChances);
        yield return (nameof(MachineGunChances), MachineGunChances);
        yield return (nameof(SubmachineGunChances), SubmachineGunChances);
        yield return (nameof(HandgunChances), HandgunChances);
        yield return (nameof(RevolverChances), RevolverChances);
        yield return (nameof(ShotgunChances), ShotgunChances);
    }
}

public class ApbsGeneration
{
    [JsonPropertyName("items")]
    public ApbsGenerationWeightingItems Items { get; set; }
}

public record ApbsGenerationWeightingItems
{
    [JsonPropertyName("grenades")]
    public ApbsGenerationData Grenades { get; set; }

    [JsonPropertyName("healing")]
    public ApbsGenerationData Healing { get; set; }

    [JsonPropertyName("drugs")]
    public ApbsGenerationData Drugs { get; set; }

    [JsonPropertyName("food")]
    public ApbsGenerationData Food { get; set; }

    [JsonPropertyName("drink")]
    public ApbsGenerationData Drink { get; set; }

    [JsonPropertyName("currency")]
    public ApbsGenerationData Currency { get; set; }

    [JsonPropertyName("stims")]
    public ApbsGenerationData Stims { get; set; }

    [JsonPropertyName("backpackLoot")]
    public ApbsGenerationData BackpackLoot { get; set; }

    [JsonPropertyName("pocketLoot")]
    public ApbsGenerationData PocketLoot { get; set; }

    [JsonPropertyName("vestLoot")]
    public ApbsGenerationData VestLoot { get; set; }

    [JsonPropertyName("magazines")]
    public ApbsGenerationData Magazines { get; set; }

    [JsonPropertyName("specialItems")]
    public ApbsGenerationData SpecialItems { get; set; }

    public IEnumerable<(string Name, ApbsGenerationData Data)> GetGenerationGroups()
    {
        yield return (nameof(Grenades), Grenades);
        yield return (nameof(Healing), Healing);
        yield return (nameof(Drugs), Drugs);
        yield return (nameof(Food), Food);
        yield return (nameof(Drink), Drink);
        yield return (nameof(Currency), Currency);
        yield return (nameof(Stims), Stims);
        yield return (nameof(BackpackLoot), BackpackLoot);
        yield return (nameof(PocketLoot), PocketLoot);
        yield return (nameof(VestLoot), VestLoot);
        yield return (nameof(Magazines), Magazines);
        yield return (nameof(SpecialItems), SpecialItems);
    }
}

public record ApbsGenerationData
{
    [JsonPropertyName("weights")]
    public Dictionary<double, double> Weights { get; set; }

    [JsonPropertyName("whitelist")]
    public Dictionary<MongoId, double> Whitelist { get; set; }
}

public class ApbsEquipmentBot
{
    [JsonPropertyName("equipment")]
    public Dictionary<ApbsEquipmentSlots, Dictionary<MongoId, double>> Equipment { get; set; }
}
