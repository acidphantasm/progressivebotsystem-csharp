using ProgressiveBotSystem.Helpers;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Generators.WeaponGen.Implementations;

[Injectable]
public class ApbsUbglExternalMagGen(
    BotWeaponGeneratorHelper botWeaponGeneratorHelper,
    RandomUtil randomUtil,
    BotEquipmentHelper botEquipmentHelper,
    InventoryMagGenHelper inventoryMagGenHelper
) : ApbsInventoryMagGen, IApbsInventoryMagGen
{
    public int GetPriority()
    {
        return 1;
    }

    public bool CanHandleInventoryMagGen(ApbsInventoryMagGen inventoryMagGen)
    {
        return inventoryMagGen.GetWeaponTemplate().Parent == BaseClasses.LAUNCHER;
    }

    public void Process(ApbsInventoryMagGen inventoryMagGen)
    {
        var bulletCount = inventoryMagGenHelper.GetRandomizedBulletCount(
            inventoryMagGen.GetMagCount(),
            inventoryMagGen.GetMagazineTemplate()
        );

        var selectedAmmoTpl = inventoryMagGen.GetAmmoTemplate().Id;
        var rerollConfig = inventoryMagGen.GetRerollDetails();
        if (rerollConfig.Enable && randomUtil.GetChance100(rerollConfig.Chance))
        {
            var weapon = inventoryMagGen.GetWeaponTemplate();
            var ammoTable = botEquipmentHelper.GetAmmoByBotRole(inventoryMagGen.GetBotRole(), inventoryMagGen.GetTier());
            selectedAmmoTpl = inventoryMagGenHelper.GetWeightedCompatibleAmmo(
                ammoTable,
                weapon,
                weapon,
                inventoryMagGen.GetAmmoTemplate().Id
            );
        }

        if (selectedAmmoTpl.IsEmpty)
        {
            return;
        }

        botWeaponGeneratorHelper.AddAmmoIntoEquipmentSlots(
            inventoryMagGen.GetBotId(),
            selectedAmmoTpl,
            (int)bulletCount,
            inventoryMagGen.GetPmcInventory(),
            [EquipmentSlots.TacticalVest, EquipmentSlots.Pockets]
        );
    }
}
