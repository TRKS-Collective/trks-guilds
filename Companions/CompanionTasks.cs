using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace TrksGuilds.Companions;

/// <summary>One thing the companion walks to, and what it does there. CompanionMind decides on them, CompanionWalk carries them out.</summary>
/// <param name="Place">Where to. Asked again and again, because the owner moves. Null when there is no reason to go any more.</param>
/// <param name="Reach">How near is near enough, in blocks.</param>
public record Goal(System.Func<Vec3d?> Place, double Reach)
{
    public bool Fast { get; init; }

    /// <summary>What it plays when it is there.</summary>
    public string? Animation { get; init; }

    public double Seconds { get; init; }

    /// <summary>Stays longer than Seconds as long as this is true.</summary>
    public System.Func<bool>? StayWhile { get; init; }

    /// <summary>Drops the goal, for example because the owner walks away.</summary>
    public System.Func<bool>? StopIf { get; init; }

    /// <summary>As soon as it is there.</summary>
    public Action? Arrived { get; init; }

    /// <summary>After it arrived and stayed there.</summary>
    public Action? Done { get; init; }

    /// <summary>It found no way.</summary>
    public Action? Failed { get; init; }
}

/// <summary>
/// The game runs animals through "tasks": each one says if it wants to start, and the one with the highest priority wins. This task
/// does everything that means walking somewhere: following, going to the bowl, sleeping, strolling.
/// </summary>
public class CompanionWalk : AiTaskBase
{
    public const string Code = "trkscompanionwalk";

    private const int ThinkEveryMs = 500, MaxWalkSeconds = 45;

    private readonly CompanionBehavior companion;
    private Goal? goal;
    private Vec3d walkingTo = new();
    private double walked, stayed;
    private int tries;
    private bool isThere, noWay;
    private long nextThoughtMs;

    public CompanionWalk(CompanionBehavior companion, EntityAgent entity) : base(entity, JsonObject.FromJson("{ code: '" + Code + "', priority: 1.9 }"), JsonObject.FromJson("{}"))
    {
        this.companion = companion;
        nextThoughtMs = world.ElapsedMilliseconds + rand.Next(ThinkEveryMs);
    }

    /// <summary>It sleeps where it is now.</summary>
    public bool IsAsleep => goal != null && isThere && goal.Animation == companion.Species.SleepAnimation;

    public override bool ShouldExecute()
    {
        if (world.ElapsedMilliseconds < nextThoughtMs) return false;
        nextThoughtMs = world.ElapsedMilliseconds + ThinkEveryMs;
        goal = companion.Mind.NextGoal();
        return goal?.Place() != null;
    }

    public override void StartExecute()
    {
        base.StartExecute();
        walked = stayed = 0;
        tries = 0;
        isThere = noWay = false;
        Walk(goal!.Place()!);
    }

    public override bool ContinueExecute(float dt)
    {
        if (goal?.Place() is not { } place || goal.StopIf?.Invoke() == true) return false;
        if (isThere)
        {
            stayed += dt;
            if (stayed < goal.Seconds || goal.StayWhile?.Invoke() == true) return true;
            goal.Done?.Invoke();
            return false;
        }

        if (entity.Pos.SquareDistanceTo(place) <= goal.Reach * goal.Reach)
        {
            Arrive();
            return true;
        }

        walked += dt;
        if (walked > MaxWalkSeconds) noWay = true;
        if (noWay && ++tries > 2)
        {
            goal.Failed?.Invoke();
            return false;
        }
        if (noWay || walkingTo.SquareDistanceTo(place) > 4 || !pathTraverser.Active) Walk(place);
        return true;
    }

    /// <summary>While the way is still being searched there is nothing to continue.</summary>
    public override bool CanContinueExecute() => pathTraverser.Ready;

    public override void FinishExecute(bool cancelled)
    {
        base.FinishExecute(cancelled);
        pathTraverser.Stop();
        if (goal?.Animation is { } animation) entity.AnimManager.StopAnimation(animation);
        goal = null;
        isThere = false;
    }

    private void Walk(Vec3d place)
    {
        noWay = false;
        walkingTo = place.Clone();
        var gait = companion.GaitFor(goal!.Fast || entity.Pos.DistanceTo(place) > 8);
        pathTraverser.NavigateTo_Async(place.Clone(), gait?.MoveSpeed ?? 0.02f, (float)goal.Reach * 0.8f, () => { }, () => noWay = true, () => noWay = true, 6000, 1, null, gait);
    }

    private void Arrive()
    {
        isThere = true;
        pathTraverser.Stop();
        if (goal!.Animation != null) entity.AnimManager.StartAnimation(new AnimationMetaData { Code = goal.Animation, Animation = goal.Animation, Weight = 10, EaseInSpeed = 4, EaseOutSpeed = 4 }.Init());
        goal.Arrived?.Invoke();
    }
}

/// <summary>Runs after the creature that CompanionMind chose. The game already knows how to chase something.</summary>
public class CompanionChase : AiTaskSeekEntity
{
    public const string Code = "trkscompanionchase";

    private readonly CompanionBehavior companion;

    public CompanionChase(CompanionBehavior companion, EntityAgent entity)
        : base(entity, JsonObject.FromJson("{ code: '" + Code + "', entityCodes: ['*'], priority: 2.4, executionChance: 1, searchWaitMs: 300, mincooldown: 200, maxcooldown: 400, seekingRange: 40, leapAtTarget: false }"), JsonObject.FromJson("{}"))
    {
        this.companion = companion;
    }

    public override void AfterInitialize()
    {
        base.AfterInitialize();
        if (companion.GaitFor(fast: true) is not { } gait) return;
        PreferredGait = gait;
        moveSpeed = gait.MoveSpeed;
    }

    public override bool ShouldExecute() => companion.Mind.Target != null && base.ShouldExecute();

    /// <summary>Gives up as soon as CompanionMind does, for example because the prey ran too far away.</summary>
    public override bool ContinueExecute(float dt) => targetEntity != null && targetEntity == companion.Mind.Target && base.ContinueExecute(dt);

    public override bool CanSense(Entity other, double range) => other == companion.Mind.Target && other.Alive;

    protected override bool GetIsTamed() => false; // The game means animals that were bred for generations. Those never attack.
}

/// <summary>Bites the same creature.</summary>
public class CompanionBite : AiTaskMeleeAttack
{
    public const string Code = "trkscompanionbite";

    private readonly CompanionBehavior companion;

    public CompanionBite(CompanionBehavior companion, EntityAgent entity) : base(entity, JsonObject.FromJson(
        "{ code: '" + Code + "', entityCodes: ['*'], priority: 3, slot: 1, damage: " + companion.Species.Damage.ToString(GlobalConstants.DefaultCultureInfo) + ", damageTier: " + companion.Species.DamageTier
        + ", damageType: 'SlashingAttack', mincooldown: 700, maxcooldown: 1400, attackDurationMs: 800, damagePlayerAtMs: 500, animation: '" + companion.Species.AttackAnimation + "', animationSpeed: 1.5 }"), JsonObject.FromJson("{}"))
    {
        this.companion = companion;
    }

    public override bool ShouldExecute() => companion.Mind.Target != null && base.ShouldExecute();

    public override bool CanSense(Entity other, double range) => other == companion.Mind.Target && other.Alive;

    protected override void attackTarget()
    {
        damage = companion.BiteDamage;
        base.attackTarget();
        companion.OnBite(targetEntity!);
    }
}
