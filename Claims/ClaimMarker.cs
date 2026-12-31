using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace TrksGuilds.Claims;

/// <summary>
/// The item to mark the corners of a claim. A player gets it for that and it goes away afterwards. What its clicks do is in
/// ClaimMarking, because only the game of the player knows where the player looks.
/// </summary>
public static class ClaimMarker
{
    public static readonly AssetLocation Code = new(TrksGuildsModSystem.LangDomain, "claimmarker");

    /// <summary>The slots of the number keys. Behind them the game keeps bags and the second hand.</summary>
    public const int HotbarSlots = 10;

    // Not the ones that only show items, such as the list in creative mode.
    private static readonly string[] Inventories = [GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName, GlobalConstants.mousecursorInvClassName, GlobalConstants.craftingInvClassName];

    public static bool IsIn(ItemSlot? slot) => slot?.Itemstack?.Collectible?.Code.Equals(Code) == true;

    /// <summary>The number of the hotbar slot with the marker, or -1.</summary>
    public static int FindInHotbar(IPlayer player)
    {
        var hotbar = player.InventoryManager.GetHotbarInventory();
        for (int i = 0; hotbar != null && i < HotbarSlots; i++)
        {
            if (IsIn(hotbar[i])) return i;
        }
        return -1;
    }

    /// <summary>Puts the marker into a free slot of the hotbar. Returns false if there is none.</summary>
    public static bool Give(ICoreServerAPI api, IServerPlayer player)
    {
        if (FindInHotbar(player) >= 0) return true;
        TakeBack(player); // It may be somewhere in the bags.

        var free = player.InventoryManager.GetHotbarInventory()?.Take(HotbarSlots).FirstOrDefault(slot => slot.Empty);
        if (free == null || api.World.GetItem(Code) is not { } item) return false;
        free.Itemstack = new ItemStack(item);
        free.MarkDirty();
        return true;
    }

    public static void TakeBack(IServerPlayer player)
    {
        foreach (string name in Inventories)
        {
            if (player.InventoryManager.GetOwnInventory(name) is not { } inventory) continue;
            foreach (var slot in inventory.Where(IsIn))
            {
                slot.Itemstack = null;
                slot.MarkDirty();
            }
        }
    }
}
