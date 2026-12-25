using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;

namespace ProgressiveBotSystem.Helpers;

public static class OpticHelper
{
    public static bool IsLongRangeWeapon(ItemHelper itemHelper, MongoId weaponId)
    {
        return itemHelper.IsOfBaseclasses(weaponId, [BaseClasses.SNIPER_RIFLE, BaseClasses.MARKSMAN_RIFLE]);
    }

    public static bool IsPrimaryOpticSlot(string slot, TemplateItem parent)
    {
        return slot == "mod_scope"
            || slot == "mod_scope_000" && !(parent.Properties.Slots?.Any(child => child.Name == "mod_scope") ?? false)
            || slot.StartsWith("mod_mount", StringComparison.OrdinalIgnoreCase);
    }

    private static Slot? GetMountScopeSlot(ItemHelper itemHelper, TemplateItem template)
    {
        if (!itemHelper.IsOfBaseclass(template.Id, BaseClasses.MOUNT))
        {
            return null;
        }

        var slots = template.Properties?.Slots;
        return slots?.FirstOrDefault(slot => slot.Name == "mod_scope") ?? slots?.FirstOrDefault(slot => slot.Name == "mod_scope_000");
    }

    public static bool HasSightSocket(ItemHelper itemHelper, TemplateItem template)
    {
        var scopeSlot = GetMountScopeSlot(itemHelper, template);
        return scopeSlot?.Properties?.Filters?.Any(filter => filter.Filter.Any(id => itemHelper.IsOfBaseclass(id, BaseClasses.SIGHTS)))
            == true;
    }

    public static bool HasMagnifiedOpticPath(
        ItemHelper itemHelper,
        MongoId itemId,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> mods,
        Func<MongoId, bool> isAllowed
    )
    {
        return HasOpticPath(
            itemHelper,
            itemId,
            mods,
            isAllowed,
            template => template.Properties.Zooms?.Any(zooms => zooms.Any(zoom => double.IsFinite(zoom) && zoom > 1)) == true
        );
    }

    public static bool HasOpticPath(
        ItemHelper itemHelper,
        MongoId itemId,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> mods,
        Func<MongoId, bool> isAllowed,
        Func<TemplateItem, bool> matches
    )
    {
        var visited = new HashSet<MongoId>();
        return Visit(itemId);

        bool Visit(MongoId id)
        {
            if (!visited.Add(id) || id == ItemTpl.MOUNT_NCSTAR_MPR45_BACKUP || !isAllowed(id))
            {
                return false;
            }

            var template = itemHelper.GetItem(id).Value;
            if (template?.Properties is null)
            {
                return false;
            }

            if (matches(template))
            {
                return true;
            }

            if (itemHelper.IsOfBaseclass(id, BaseClasses.SIGHTS) || !mods.TryGetValue(id, out var slots))
            {
                return false;
            }

            var scopeSlot = GetMountScopeSlot(itemHelper, template);
            foreach (var (slot, children) in slots)
            {
                if (scopeSlot is not null ? slot != scopeSlot.Name : !IsPrimaryOpticSlot(slot, template))
                {
                    continue;
                }

                var filters = template.Properties.Slots?.FirstOrDefault(child => child.Name == slot)?.Properties.Filters;
                if (children.Any(child => filters?.Any(filter => filter.Filter.Contains(child)) == true && Visit(child)))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
