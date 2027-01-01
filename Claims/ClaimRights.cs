using System;
using System.Globalization;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace TrksGuilds.Claims;

/// <summary>What somebody may do on a claim of another player. Saved as a number, so only add new ones at the end.</summary>
[Flags]
public enum ClaimRights
{
    None = 0,
    /// <summary>Open and close doors, gates and trapdoors.</summary>
    Doors = 1,
    /// <summary>Open chests, barrels, shelves and everything else that keeps items.</summary>
    Storage = 2,
    /// <summary>Use everything else, such as a forge, a quern, a bed or a lever.</summary>
    Devices = 4,
    /// <summary>Harvest ripe crops, berries and fruit.</summary>
    Harvest = 8,
    /// <summary>Place and break blocks. Whoever may do that can take a chest apart, so it always comes with all the others.</summary>
    Build = 16,

    /// <summary>Everything without building.</summary>
    Use = Doors | Storage | Devices | Harvest,
    All = Use | Build
}

/// <summary>
/// The game knows only three permissions: walk through, use and build. The rights here are finer. As much as possible is set as a
/// permission of the game, so it also counts without this mod. The rest is granted by Answer, on the server and in the game of the player.
/// </summary>
public static class ClaimRules
{
    public static readonly ClaimRights[] SingleRights = [ClaimRights.Doors, ClaimRights.Storage, ClaimRights.Devices, ClaimRights.Harvest, ClaimRights.Build];

    /// <summary>A number of blocks such as "262 144". A comma or a point would mean something else in some languages.</summary>
    public static string Grouped(long number) => number.ToString("N0", new NumberFormatInfo { NumberGroupSeparator = "\u00a0" });

    /// <summary>The most the game can allow without allowing more than these rights.</summary>
    public static EnumBlockAccessFlags FlagsOf(ClaimRights rights)
    {
        if (rights.HasFlag(ClaimRights.Build)) return EnumBlockAccessFlags.BuildOrBreak | EnumBlockAccessFlags.Use | EnumBlockAccessFlags.Traverse;
        if (rights.HasFlag(ClaimRights.Use)) return EnumBlockAccessFlags.Use | EnumBlockAccessFlags.Traverse;
        return rights.HasFlag(ClaimRights.Doors) ? EnumBlockAccessFlags.Traverse : EnumBlockAccessFlags.None;
    }

    /// <summary>What a permission means that was given with /land. The game does not allow to harvest crops with "use".</summary>
    public static ClaimRights FromFlags(EnumBlockAccessFlags flags)
    {
        if (flags.HasFlag(EnumBlockAccessFlags.BuildOrBreak)) return ClaimRights.All;
        if (flags.HasFlag(EnumBlockAccessFlags.Use)) return ClaimRights.Doors | ClaimRights.Storage | ClaimRights.Devices;
        return flags.HasFlag(EnumBlockAccessFlags.Traverse) ? ClaimRights.Doors : ClaimRights.None;
    }

    /// <summary>Changes a "no" of the game to a "yes" if the rights of the player allow it. Never the other way round.</summary>
    public static EnumWorldAccessResponse Answer(IWorldAccessor world, BlockPos pos, EnumBlockAccessFlags access, ClaimRights rights, ref string claimant, EnumWorldAccessResponse answer)
    {
        if (answer != EnumWorldAccessResponse.LandClaimed || rights == ClaimRights.None || !rights.HasFlag(NeededFor(world, pos, access))) return answer;
        claimant = "";
        return EnumWorldAccessResponse.Granted;
    }

    private static ClaimRights NeededFor(IWorldAccessor world, BlockPos pos, EnumBlockAccessFlags access)
    {
        var block = world.BlockAccessor.GetBlock(pos);
        if (access.HasFlag(EnumBlockAccessFlags.BuildOrBreak))
            return block is BlockCrop crop && crop.CurrentCropStage >= crop.CropProps?.GrowthStages ? ClaimRights.Harvest : ClaimRights.Build;
        if (access.HasFlag(EnumBlockAccessFlags.Traverse)) return ClaimRights.Doors;

        // Big things such as a double door consist of several blocks, only one of them knows what it is.
        if (block.GetInterface<IMultiblockOffset>(world, pos) is { } part)
        {
            pos = part.GetControlBlockPos(pos);
            block = world.BlockAccessor.GetBlock(pos);
        }
        if (block.GetInterface<IClaimTraverseable>(world, pos)?.AllowTraverse() == true) return ClaimRights.Doors;
        if (block is BlockCrop) return ClaimRights.Harvest;
        return world.BlockAccessor.GetBlockEntity(pos) switch
        {
            BlockEntityBerryBush or BlockEntityWildFruitingBush or BlockEntityFruitTreePart or BlockEntityBeehive or BlockEntityHenBox => ClaimRights.Harvest,

            // These keep items too, but only while they work on them.
            BlockEntityFirepit or BlockEntityForge or BlockEntityOven or BlockEntityQuern or BlockEntityBoiler or BlockEntityCondenser
                or BlockEntityFruitPress or BlockEntityAnvilPart or BlockEntityPitKiln or BlockEntityTrough or BlockEntityOmokTable => ClaimRights.Devices,

            IBlockEntityContainer or BlockEntityItemPile or BlockEntityShelf or BlockEntityToolrack => ClaimRights.Storage,
            _ => ClaimRights.Devices
        };
    }
}
