using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace TrksGuilds.Companions;

/// <summary>Decides what an animal wants to do right now. CompanionTasks.cs does it. Only runs on the server.</summary>
public class CompanionMind
{
    public const double FollowDistance = 4;

    /// <summary>Between these two the companion jumps to its owner, because it will not find a way any more. Farther away it stays behind.</summary>
    private const double CatchUpFrom = 40, CatchUpTo = 100;

    private const double LureRadius = 9, BowlRadius = 24, WaterRadius = 10, BedRadius = 40;
    private const double AlertRadius = 14, HuntingDistance = 45;

    /// <summary>Some tasks of the game fit for a companion too. All others, such as hunting players or fleeing from them, are blocked.</summary>
    private static readonly string[] HarmlessTasks = ["idle", "lookaround", "getoutofwater", "followleadholder"];

    private readonly CompanionBehavior companion;
    private readonly EntityAgent animal;
    private readonly IWorldAccessor world;
    private readonly Random random;

    // Searching for places costs time, so after a search without a result it waits a while.
    private readonly Dictionary<string, long> notBefore = new();
    private long nextStrollMs;
    private bool isHunting;
    private long preyRestsUntilMs;

    // Who hurt it last, for a while.
    private Entity? attacker;
    private long attackedMs;

    public CompanionMind(CompanionBehavior companion, EntityAgent animal)
    {
        this.companion = companion;
        this.animal = animal;
        world = animal.World;
        random = world.Rand;
    }

    /// <summary>What it fights or hunts. Null if there is nothing.</summary>
    public Entity? Target { get; private set; }

    /// <summary>It got a place to go to and is not there yet.</summary>
    public bool IsOnTheWay { get; set; }

    public bool IsHunting => Target != null && isHunting;

    private CompanionData Data => companion.Data;

    private CompanionModule Module => companion.Module!;

    /// <summary>The owner, if they are in the game and alive.</summary>
    private EntityPlayer? Owner => companion.Owner is { Entity: { Alive: true } entity } && entity.Pos.Dimension == animal.Pos.Dimension ? entity : null;

    private bool IsFollowing => Data.Order == CompanionOrder.Follow;

    // ---- Where to go ----

    /// <summary>The most important thing first. Null if there is nothing to do, then the game plays its own small animations such as sitting and sniffing.</summary>
    public Goal? NextGoal()
    {
        if (!Module.IsOn) return null;
        if (!Data.IsTame) return LureGoal();
        if (Data.IsBadlyHurt) return null;

        // While it works, only the work counts. A find in its mouth comes first.
        if (companion.Work.IsActive)
        {
            var work = companion.Work.NextGoal() ?? DeliverGoal();
            if (work != null || companion.Work.IsActive) return work;
        }
        return DeliverGoal() ?? FollowGoal() ?? BackToPostGoal() ?? DrinkGoal() ?? EatGoal() ?? SleepGoal() ?? StrollGoal();
    }

    /// <summary>A wild animal comes for food that lies on the ground.</summary>
    private Goal? LureGoal()
    {
        if (companion.IsCalm || FoodOnGround(LureRadius) is not { } food) return null;
        return new Goal(() => food.Alive ? food.Pos.XYZ : null, 1.4)
        {
            Animation = companion.Species.EatAnimation,
            Seconds = 1.5,
            Done = () => companion.EatFromGround(food)
        };
    }

    private Goal? FollowGoal()
    {
        if (!IsFollowing || Owner is not { } owner) return null;
        double distance = animal.Pos.DistanceTo(owner.Pos);
        if (distance <= FollowDistance + (IsOwnerResting(owner) ? 3 : 0) || distance > CatchUpTo) return null;
        if (distance > CatchUpFrom)
        {
            companion.JumpTo(owner.Pos.XYZ);
            return null;
        }
        return new Goal(() => IsFollowing && owner.Alive ? owner.Pos.XYZ : null, 2.5)
        {
            Fast = distance > 7,
            Failed = () => { if (animal.Pos.DistanceTo(owner.Pos) > 12 && owner.OnGround) companion.JumpTo(owner.Pos.XYZ); }
        };
    }

    /// <summary>Brings its owner what it has in its mouth.</summary>
    public Goal? DeliverGoal()
    {
        if (Data.Carried == null || Owner is not { } owner || animal.Pos.DistanceTo(owner.Pos) > CompanionModule.HearingDistance) return null;
        return new Goal(() => owner.Alive ? owner.Pos.XYZ : null, 2.5) { Fast = true, Done = () => Module.HandOver(companion) };
    }

    /// <summary>Guards and waiting animals return when something led them away, and animals sent home walk there.</summary>
    private Goal? BackToPostGoal()
    {
        if (IsFollowing || Place() is not { } post) return null;
        double distance = animal.Pos.DistanceTo(post);
        if (distance <= (IsOnTheWay ? 2.5 : StrollRadius + 4))
        {
            IsOnTheWay = false;
            return null;
        }

        // Far ways are too long to search. It walks out of sight and arrives a little later.
        if (distance > CatchUpFrom)
        {
            if (Data.Order == CompanionOrder.Home) companion.ArriveHomeSoon();
            Vec3d direction = post.SubCopy(animal.Pos.XYZ).Normalize();
            var step = animal.Pos.XYZ.Add(direction.X * 20, 0, direction.Z * 20);
            step.Y = world.BlockAccessor.GetRainMapHeightAt((int)step.X, (int)step.Z) + 1;
            return new Goal(() => step, 3) { Fast = true };
        }
        return new Goal(() => IsFollowing ? null : post, 2) { Fast = true, Failed = () => IsOnTheWay = false };
    }

    private Goal? DrinkGoal()
    {
        if (Data[Trait.Water] > 60 || !MayLookAfterItself || !IsTimeFor("water")) return null;
        var bowl = companion.NearestBowl(BowlRadius, bowl => bowl.HasWater);
        Vec3d? place = bowl?.Position ?? OpenWater();
        if (place == null)
        {
            Wait("water", 20);
            return null;
        }
        return new Goal(() => place, bowl == null ? 2.3 : 1.7)
        {
            Animation = companion.Species.EatAnimation,
            Seconds = 2.5,
            StopIf = OwnerLeaves,
            Done = () => companion.Drink(bowl),
            Failed = () => Wait("water", 60)
        };
    }

    private Goal? EatGoal()
    {
        if (Data[Trait.Food] > 60 || !MayLookAfterItself || !IsTimeFor("food")) return null;
        if (FoodOnGround(12) is { } food)
        {
            return new Goal(() => food.Alive ? food.Pos.XYZ : null, 1.4)
            {
                Animation = companion.Species.EatAnimation,
                Seconds = 1.5,
                StopIf = OwnerLeaves,
                Done = () => companion.EatFromGround(food),
                Failed = () => Wait("food", 60)
            };
        }
        if (companion.NearestBowl(BowlRadius, bowl => companion.Species.Eats(bowl.Food)) is not { } bowl)
        {
            Wait("food", 20);
            return null;
        }
        return new Goal(() => bowl.Position, 1.7)
        {
            Animation = companion.Species.EatAnimation,
            Seconds = 2.5,
            StopIf = OwnerLeaves,
            Done = () => companion.EatFrom(bowl),
            Failed = () => Wait("food", 60)
        };
    }

    /// <summary>Sleeps when it is tired, at night also earlier. Guards only sleep when they cannot go on.</summary>
    private Goal? SleepGoal()
    {
        float hour = world.Calendar.HourOfDay / world.Calendar.HoursPerDay * 24;
        bool isNight = hour is < 5 or > 21;
        float tiredBelow = Data.Order == CompanionOrder.Guard || IsFollowing ? 10 : isNight ? 85 : 25;
        if (Data[Trait.Energy] >= tiredBelow || !MayLookAfterItself) return null;

        Vec3d here = animal.Pos.XYZ;
        Vec3d place = companion.BedPlace is { } bed && bed.DistanceTo(here) < BedRadius && !IsFollowing && IsTimeFor("bed") ? bed : here;
        return new Goal(() => place, 1)
        {
            Animation = companion.Species.SleepAnimation,
            Seconds = 5,
            StayWhile = () => Data[Trait.Energy] < 95,
            StopIf = OwnerLeaves,
            Failed = () => Wait("bed", 120)
        };
    }

    /// <summary>Animals are never quite still: they walk around a little, and companions visit each other.</summary>
    private Goal? StrollGoal()
    {
        if (world.ElapsedMilliseconds < nextStrollMs || Place() is not { } middle) return null;
        nextStrollMs = world.ElapsedMilliseconds + 5000 + random.Next(12000);
        if (IsFollowing && (Owner == null || !IsOwnerResting(Owner))) return null;

        if (companion.Mates(12).FirstOrDefault(other => other.entity.Pos.DistanceTo(animal.Pos) > 3) is { } mate && random.NextDouble() < 0.2 + Data[Trait.Social] / 200)
        {
            return new Goal(() => mate.entity.Alive ? mate.entity.Pos.XYZ : null, 1.8) { Animation = "sit", Seconds = 4, StopIf = OwnerLeaves, Done = () => companion.Visit(mate) };
        }

        double angle = random.NextDouble() * Math.PI * 2, distance = Math.Sqrt(random.NextDouble()) * StrollRadius;
        if (distance < 1) distance = 1;
        var place = middle.AddCopy(Math.Cos(angle) * distance, 0, Math.Sin(angle) * distance);

        // On the ground there, but not down a cliff.
        var ground = place.AsBlockPos;
        for (int step = 0; step < 4 && !IsSolid(ground.DownCopy()); step++) ground.Down();
        for (int step = 0; step < 4 && IsSolid(ground); step++) ground.Up();
        if (!IsSolid(ground.DownCopy()) || world.BlockAccessor.GetBlock(ground, BlockLayersAccess.Fluid).IsLiquid()) return null;
        return new Goal(() => new Vec3d(ground.X + 0.5, ground.InternalY, ground.Z + 0.5), 0.8) { StopIf = OwnerLeaves };
    }

    /// <summary>How far it strolls from the middle of its area.</summary>
    private double StrollRadius => Data.Order switch
    {
        CompanionOrder.Follow => 5,
        CompanionOrder.Stay => 2.5,
        CompanionOrder.Guard => companion.GuardRadius * 0.6,
        _ => 12
    };

    /// <summary>The middle of the area it lives in at the moment.</summary>
    private Vec3d? Place() => Data.Order switch
    {
        CompanionOrder.Follow => Owner is { } owner && owner.Pos.DistanceTo(animal.Pos) < CatchUpTo ? owner.Pos.XYZ : null,
        CompanionOrder.Home => companion.BedPlace ?? Middle(Data.Post),
        _ => Middle(Data.Post)
    };

    private static Vec3d? Middle(BlockPos? place) => place == null ? null : new Vec3d(place.X + 0.5, place.InternalY, place.Z + 0.5);

    private bool IsOwnerResting(EntityPlayer owner) => !owner.Controls.TriesToMove && !owner.Controls.IsFlying;

    /// <summary>Eating, drinking and sleeping wait while the owner is on the move.</summary>
    private bool MayLookAfterItself => !IsFollowing || Owner is not { } owner || IsOwnerResting(owner);

    private bool OwnerLeaves() => IsFollowing && Owner is { } owner && animal.Pos.DistanceTo(owner.Pos) > 10;

    private bool IsSolid(BlockPos place) => world.BlockAccessor.GetBlock(place).SideSolid[BlockFacing.UP.Index];

    private bool IsTimeFor(string search) => world.ElapsedMilliseconds >= notBefore.GetValueOrDefault(search);

    private void Wait(string search, int seconds) => notBefore[search] = world.ElapsedMilliseconds + seconds * 1000;

    private EntityItem? FoodOnGround(double radius)
        => world.GetNearestEntity(animal.Pos.XYZ, (float)radius, 4, other => other is EntityItem { Alive: true } item && companion.Species.Eats(item.Itemstack)) as EntityItem;

    private Vec3d? OpenWater()
    {
        var here = animal.Pos.AsBlockPos;
        Vec3d? nearest = null;
        double best = double.MaxValue;
        int radius = (int)WaterRadius;
        world.BlockAccessor.WalkBlocks(here.AddCopy(-radius, -3, -radius), here.AddCopy(radius, 2, radius), (block, x, y, z) =>
        {
            if (!DrinkingWater.Is(block)) return;
            double distance = here.DistanceSqTo(x, y, z);
            if (distance >= best) return;
            best = distance;
            nearest = new Vec3d(x + 0.5, y + 1, z + 0.5);
        }, centerOrder: false);
        return nearest;
    }

    // ---- What to fight ----

    /// <summary>Once per second.</summary>
    public void LookAround()
    {
        if (!Module.IsOn || !Data.IsTame || Data.IsBadlyHurt)
        {
            Target = null;
            return;
        }

        bool isStrongEnough = companion.Species.Damage > 0 && companion.HealthShare > 0.3 && Data[Trait.Energy] > 5;
        if (Target != null && (!Target.Alive || !isStrongEnough || IsTooFar(Target))) Target = null;
        if (Target != null && !isHunting) return;

        if (NearestThreat() is { } threat)
        {
            Module.WarnAbout(companion, threat);
            if (isStrongEnough)
            {
                Target = threat;
                isHunting = false;
            }
            return;
        }
        if (Target != null) TirePrey(Target);
        else if (isStrongEnough && !companion.Work.IsActive) LookForPrey();
    }

    public void HurtBy(Entity? other)
    {
        if (other == null || other == animal) return;
        attacker = other;
        attackedMs = world.ElapsedMilliseconds;
    }

    public void Forget() => Target = null;

    private bool IsTooFar(Entity other)
    {
        Vec3d middle = (IsFollowing ? Owner?.Pos.XYZ : Middle(Data.Post)) ?? animal.Pos.XYZ;
        double allowed = Data.Order == CompanionOrder.Guard ? companion.GuardRadius : AlertRadius;
        return other.Pos.DistanceTo(middle) > (isHunting ? HuntingDistance : allowed + 12) && !IsOnGuardedClaim(other);
    }

    private Entity? NearestThreat()
    {
        bool isGuard = Data.Order == CompanionOrder.Guard;
        Vec3d middle = (isGuard ? Middle(Data.Post) : IsFollowing ? Owner?.Pos.XYZ : null) ?? animal.Pos.XYZ;
        float radius = (float)(isGuard ? Math.Max(companion.GuardRadius, companion.GuardedClaim != null ? CompanionBehavior.MaxClaimDistance : 0) : AlertRadius);

        return world.GetEntitiesAround(middle, radius, radius, other => other is EntityAgent { Alive: true } and not EntityPlayer && other != animal && IsThreat(other))
            .Where(other => !isGuard || other.Pos.DistanceTo(middle) <= companion.GuardRadius || IsOnGuardedClaim(other))
            .MinBy(other => other.Pos.SquareDistanceTo(animal.Pos));
    }

    private bool IsThreat(Entity other)
    {
        if (other.GetBehavior<CompanionBehavior>()?.Data.IsTame == true) return false;
        if (other == attacker && world.ElapsedMilliseconds - attackedMs < 15000) return true;
        if (Owner is { } owner && (IsAfter(other, owner) || (IsFollowing && Module.IsFightOf(Data.OwnerUid, other)))) return true;
        return IsAfter(other, animal) || (Data.Order == CompanionOrder.Guard && IsHostileKind(other));
    }

    /// <summary>Whether the other creature is hunting the victim at the moment.</summary>
    private static bool IsAfter(Entity other, Entity victim)
        => other.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager.ActiveTasksBySlot.Any(task => task is AiTaskBaseTargetable { AggressiveTargeting: true } hunt and not AiTaskFleeEntity && hunt.TargetEntity == victim) == true;

    /// <summary>The game sorts the creatures it spawns. Wolves, bears and drifters are "hostile".</summary>
    public static bool IsHostileKind(Entity other) => other.Properties.Server?.SpawnConditions?.Runtime?.Group == "hostile";

    private bool IsOnGuardedClaim(Entity other) => Data.Order == CompanionOrder.Guard && companion.GuardedClaim?.PositionInside(other.Pos.AsBlockPos) == true;

    /// <summary>Hungry animals sometimes help themselves. Never to animals that were bred by players or that stand on a claim.</summary>
    private void LookForPrey()
    {
        if (!Module.Config.HuntAlone || Data[Trait.Food] > 50 || Data.Order == CompanionOrder.Guard || !MayLookAfterItself || companion.Species.Prey.Length == 0 || !IsTimeFor("prey")) return;
        Wait("prey", 30);
        if (companion.Senses.NearestPrey(16) is { } prey) HuntDown(prey);
    }

    public void HuntDown(Entity prey)
    {
        Target = prey;
        isHunting = true;
        preyRestsUntilMs = 0;
        if (prey.GetBehavior<EntityBehaviorTaskAI>() is { } ai) ai.TaskManager.OnShouldExecuteTask += _ => Target != prey || world.ElapsedMilliseconds > preyRestsUntilMs;
    }

    /// <summary>Hares run faster than wolves. A hunt only succeeds because the prey gets tired and stops now and then.</summary>
    private void TirePrey(Entity prey)
    {
        if (world.ElapsedMilliseconds < preyRestsUntilMs || prey.Pos.DistanceTo(animal.Pos) > 24 || random.NextDouble() > 0.3 + Data[Trait.Agility] * 0.003) return;
        preyRestsUntilMs = world.ElapsedMilliseconds + 3500;
        prey.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager.StopTasks();
    }

    // ---- Which tasks of the game may run ----

    /// <summary>The game asks this before each task of the animal starts.</summary>
    public bool Allows(IAiTask task)
    {
        if (task is CompanionWalk or CompanionChase or CompanionBite) return true;
        if (!Data.IsTame)
        {
            // Wild animals live as always, but a calm one leaves players alone.
            return !Module.IsOn || !LeavesPlayersAlone(task) || task is not AiTaskBaseTargetable { TargetEntity: EntityPlayer };
        }
        if (Data.IsBadlyHurt) return false;

        string code = AiTaskRegistry.TaskCodes.GetValueOrDefault(task.GetType()) ?? "";

        // Looks for berries and troughs on its own. How much that fills is worked out in CompanionBehavior.
        if (code == "seekfoodandeat") return Data[Trait.Food] < 70 && !IsFollowing && Data.Order != CompanionOrder.Guard;

        // The game lets animals sleep for a whole day. Ours sleep when they are tired.
        bool sleeps = task is AiTaskIdle { animMeta.Code: "sleep" };
        return HarmlessTasks.Contains(code) && !sleeps && Target == null;
    }

    private bool LeavesPlayersAlone(IAiTask task)
    {
        if (companion.IsCalm) return true;

        // Food on the ground is more interesting than the player next to it. Pups and timid animals also trust somebody who crouches and holds out food.
        if (FoodOnGround(LureRadius) != null) return true;
        return task is AiTaskFleeEntity { TargetEntity: EntityPlayer player } && player.Controls.Sneak && companion.Species.Eats(player.RightHandItemSlot?.Itemstack);
    }
}
