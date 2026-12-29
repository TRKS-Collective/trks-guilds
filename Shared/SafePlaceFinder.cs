using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace TrksGuilds.Shared;

/// <summary>Finds a place where a player can stand without being hurt. The chunks around the target have to be loaded.</summary>
public class SafePlaceFinder
{
    private readonly IBlockAccessor blocks;
    private readonly Cuboidf playerBox;
    private readonly CollisionTester collisions = new();

    public SafePlaceFinder(IBlockAccessor blocks, Cuboidf playerBox)
    {
        this.blocks = blocks;
        this.playerBox = playerBox;
    }

    /// <summary>Returns the target itself if it is safe, otherwise the nearest safe place, or null if there is none.</summary>
    public Vec3d? Find(Vec3d target, int radius)
    {
        return ExactPlace(target) ?? NearestPlace(target.AsBlockPos, radius);
    }

    private Vec3d? ExactPlace(Vec3d target)
    {
        // On a slab or similar the feet are inside the cell of that block, so the free cell is the one above.
        for (int up = 0; up <= 1; up++)
        {
            var cell = new BlockPos((int)Math.Floor(target.X), (int)Math.Floor(target.Y + 0.01) + up, (int)Math.Floor(target.Z), 0);
            var center = StandingPlace(cell);
            if (center == null || Math.Abs(center.Y - target.Y) > 0.6) continue;

            var exact = new Vec3d(target.X, center.Y, target.Z);
            return IsFree(exact) ? exact : center;
        }
        return null;
    }

    /// <summary>
    /// Spreads out from the target through everything that is not solid. This way the place can be reached from the target
    /// on foot or by swimming, and is not in a closed cave or in a house behind the next wall.
    /// </summary>
    private Vec3d? NearestPlace(BlockPos target, int radius)
    {
        int size = radius * 2 + 1;
        var seen = new bool[size * size * size];
        var queue = new Queue<Vec3i>();

        // Somebody filled the place in the meantime: then go through walls, otherwise nothing could be found at all.
        bool buried = !IsPassable(target) && !IsPassable(target.UpCopy());

        void Visit(int x, int y, int z)
        {
            if (Math.Abs(x) > radius || Math.Abs(y) > radius || Math.Abs(z) > radius) return;
            int index = ((y + radius) * size + z + radius) * size + x + radius;
            if (seen[index]) return;
            seen[index] = true;
            queue.Enqueue(new Vec3i(x, y, z));
        }

        Visit(0, 0, 0);
        Visit(0, 1, 0);
        while (queue.TryDequeue(out var offset))
        {
            var cell = target.AddCopy(offset.X, offset.Y, offset.Z);
            if (cell.Y < 1 || cell.Y >= blocks.MapSizeY - 2) continue;

            bool isStart = offset.X == 0 && offset.Z == 0 && offset.Y is (0 or 1);
            if (!buried && !isStart && !IsPassable(cell)) continue;

            var place = StandingPlace(cell);
            if (place != null) return place;

            Visit(offset.X + 1, offset.Y, offset.Z);
            Visit(offset.X - 1, offset.Y, offset.Z);
            Visit(offset.X, offset.Y, offset.Z + 1);
            Visit(offset.X, offset.Y, offset.Z - 1);
            Visit(offset.X, offset.Y + 1, offset.Z);
            Visit(offset.X, offset.Y - 1, offset.Z);
        }
        return null;
    }

    /// <summary>The position of the feet in the middle of this cell, or null if a player cannot stand there safely.</summary>
    private Vec3d? StandingPlace(BlockPos cell)
    {
        if (!IsPassable(cell)) return null;

        var groundPos = cell.DownCopy();
        float? top = TopInTheMiddle(groundPos);
        if (top is null or > 1) return null; // nothing to stand on, or a fence

        var feet = new Vec3d(cell.X + 0.5, groundPos.Y + top.Value, cell.Z + 0.5);
        if (!IsFree(feet)) return null;

        if (IsLiquid(cell) || IsLiquid(cell.UpCopy())) return null;

        // One block of distance to everything that burns, scalds or stings.
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 2; y++)
        for (int z = -1; z <= 1; z++)
        {
            if (IsDangerous(cell.AddCopy(x, y, z))) return null;
        }
        return feet;
    }

    private bool IsFree(Vec3d feet) => !collisions.IsColliding(blocks, playerBox, feet, 0, alsoCheckTouch: false);

    private bool IsPassable(BlockPos pos) => blocks.GetBlock(pos).GetCollisionBoxes(blocks, pos) is not { Length: > 0 };

    private float? TopInTheMiddle(BlockPos pos)
    {
        var boxes = blocks.GetBlock(pos).GetCollisionBoxes(blocks, pos)?
            .Where(box => box.X1 <= 0.5f && box.X2 >= 0.5f && box.Z1 <= 0.5f && box.Z2 >= 0.5f)
            .ToArray();
        return boxes is { Length: > 0 } ? boxes.Max(box => box.Y2) : null;
    }

    private bool IsLiquid(BlockPos pos) => blocks.GetBlock(pos, BlockLayersAccess.Fluid).IsLiquid();

    private bool IsDangerous(BlockPos pos)
    {
        var fluid = blocks.GetBlock(pos, BlockLayersAccess.Fluid);
        if (fluid.BlockMaterial == EnumBlockMaterial.Lava || fluid.LiquidCode is "lava" or "boilingwater") return true;

        var block = blocks.GetBlock(pos);
        return block.BlockMaterial is EnumBlockMaterial.Fire or EnumBlockMaterial.Lava
            || block is BlockDamageOnTouch or BlockPlantDamageOnTouch or BlockFirepit or BlockForge or BlockCoalPile
            || block.HasBehavior<BlockBehaviorDamageOnTouch>();
    }
}
