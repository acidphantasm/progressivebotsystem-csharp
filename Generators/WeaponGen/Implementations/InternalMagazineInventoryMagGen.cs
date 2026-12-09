using ProgressiveBotSystem.Helpers;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Utils;

namespace ProgressiveBotSystem.Generators.WeaponGen.Implementations;

[Injectable]
public class ApbsInternalMagazineInventoryMagGen(
    ItemHelper itemHelper,
    BotWeaponGeneratorHelper botWeaponGeneratorHelper,
    RandomUtil randomUtil,
    BotEquipmentHelper botEquipmentHelper,
    InventoryMagGenHelper inventoryMagGenHelper
) : ApbsInventoryMagGen, IApbsInventoryMagGen
{
    public int GetPriority()
    {
        return 0;
    }

    public bool CanHandleInventoryMagGen(ApbsInventoryMagGen inventoryMagGen)
    {
        return inventoryMagGen.GetMagazineTemplate().Properties.ReloadMagType == ReloadMode.InternalMagazine;
    }

    public void Process(ApbsInventoryMagGen inventoryMagGen)
    {
        var originalAmmo = inventoryMagGen.GetAmmoTemplate();
        var rerollConfig = inventoryMagGen.GetRerollDetails();
        if (rerollConfig.Enable && randomUtil.GetChance100(rerollConfig.Chance))
        {
            var weapon = inventoryMagGen.GetWeaponTemplate();
            var ammoTable = botEquipmentHelper.GetAmmoByBotRole(inventoryMagGen.GetBotRole(), inventoryMagGen.GetTier());
            var rerolledAmmoTpl = inventoryMagGenHelper.GetWeightedCompatibleAmmo(
                ammoTable,
                weapon,
                inventoryMagGen.GetMagazineTemplate(),
                originalAmmo.Id
            );
            var isShotgun = itemHelper.IsOfBaseclass(weapon.Id, BaseClasses.SHOTGUN);

            AddSpareAmmo(inventoryMagGen, originalAmmo, isShotgun);
            if (!rerolledAmmoTpl.IsEmpty && rerolledAmmoTpl != originalAmmo.Id)
            {
                var rerolledAmmo = itemHelper.GetItem(rerolledAmmoTpl).Value;
                AddSpareAmmo(inventoryMagGen, rerolledAmmo, isShotgun);
            }

            return;
        }

        var bulletCount = inventoryMagGenHelper.GetRandomizedBulletCount(
            inventoryMagGen.GetMagCount(),
            inventoryMagGen.GetMagazineTemplate()
        );

        botWeaponGeneratorHelper.AddAmmoIntoEquipmentSlots(
            inventoryMagGen.GetBotId(),
            originalAmmo.Id,
            (int)bulletCount,
            inventoryMagGen.GetPmcInventory()
        );
    }

    private void AddSpareAmmo(ApbsInventoryMagGen inventoryMagGen, TemplateItem ammoTemplate, bool isShotgun)
    {
        var maxStackSize = ammoTemplate.Properties.StackMaxSize ?? 1;
        var bulletCount = isShotgun
            ? maxStackSize
            : randomUtil.GetInt(Math.Max(1, (int)Math.Ceiling(maxStackSize * 0.5)), Math.Max(1, (int)(maxStackSize * 0.8)));

        botWeaponGeneratorHelper.AddAmmoIntoEquipmentSlots(
            inventoryMagGen.GetBotId(),
            ammoTemplate.Id,
            bulletCount,
            inventoryMagGen.GetPmcInventory()
        );
    }
}
