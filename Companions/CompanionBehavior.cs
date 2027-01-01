using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TrksGuilds.Guild;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace TrksGuilds.Companions;

/// <summary>
/// Turns an animal of the game into one that can be tamed. The game attaches it to every wolf and raccoon, see
/// assets/trksguilds/patches/companions.json. On the client it only shows texts, everything else happens on the server.
/// </summary>
public class CompanionBehavior : EntityBehavior
{
    public const string Code = "trkscompanion";
    public const double MaxClaimDistance = 48;

    private const float NeedsEverySeconds = 5;

    /// <summary>The energy a full day costs, as with the tiredness of players: 0.75 of 12 per hour.</summary>
    private const double EnergyPerHour = 6.25;

    /// <summary>With full trust, stability sinks 60 % slower.</summary>
    private const double TrustCalms = 0.6;

    /// <summary>Under this quality food brings no bonus, at 100 the full one.</summary>
    private const float GoodNutrition = 50;

    /// <summary>A full meal of better food is forgotten after about a week in the game.</summary>
    private const double NutritionPerDay = 10;

    /// <summary>It leaves dung after it ate this much, in points of the food bar.</summary>
    private const float DungAfter = 70;

    private const int OwnFindEveryMs = 10 * 60 * 1000;

    private EntityBehaviorHealth? health;
    private EntityBehaviorTaskAI? ai;
    private CompanionWalk? walk;
    private float secondsToLook, secondsToNeeds;
    private long arriveHomeMs;
    private float lastGameFood;
    private Vec3d? lastPlace;
    private long nextOwnFindMs;
    private bool grewUp;

    public CompanionBehavior(Entity entity) : base(entity)
    {
        Data = new CompanionData(entity);
    }

    public CompanionData Data { get; }

    public Species Species { get; private set; } = null!; // set in Initialize

    /// <summary>Only on the server. Null there too if the guilds do not run.</summary>
    public CompanionModule? Module { get; private set; }

    public CompanionMind Mind { get; private set; } = null!; // only on the server

    public CompanionSenses Senses { get; private set; } = null!; // only on the server

    public CompanionWork Work { get; private set; } = null!; // only on the server

    public IServerPlayer? Owner => entity.World.PlayerByUid(Data.OwnerUid) as IServerPlayer;

    public override string PropertyName() => Code;

    private double Now => entity.World.Calendar.TotalHours;

    private bool IsServer => entity.World.Side == EnumAppSide.Server;

    // ---- Start and end ----

    public override void Initialize(EntityProperties properties, JsonObject attributes)
    {
        base.Initialize(properties, attributes);
        Species = new Species(attributes, properties.Attributes);
    }

    public override void AfterInitialized(bool onFirstSpawn)
    {
        base.AfterInitialized(onFirstSpawn);
        if (!IsServer || entity is not EntityAgent animal) return;
        Module = entity.Api.ModLoader.GetModSystem<TrksGuildsModSystem>()?.Companions;
        if (Module == null) return;

        Mind = new CompanionMind(this, animal);
        Senses = new CompanionSenses(this, animal);
        Work = new CompanionWork(this, animal);
        nextOwnFindMs = entity.World.ElapsedMilliseconds + entity.World.Rand.Next(OwnFindEveryMs);
        health = entity.GetBehavior<EntityBehaviorHealth>();
        if (health != null) health.onDamaged += OnDamaged;

        ai = entity.GetBehavior<EntityBehaviorTaskAI>();
        if (ai != null)
        {
            walk = new CompanionWalk(this, animal);
            AddTask(walk);
            if (Species.Damage > 0)
            {
                AddTask(new CompanionChase(this, animal));
                AddTask(new CompanionBite(this, animal));
            }
            ai.TaskManager.OnShouldExecuteTask += Mind.Allows;
        }
        lastGameFood = GameFood;

        if (!Data.IsTame) return;
        if (Module.WasReleased(Data.Id)) Data.Clear();
        else Module.Add(this);
    }

    private void AddTask(IAiTask task)
    {
        ai!.TaskManager.AddTask(task);
        task.AfterInitialize();
    }

    public override void OnEntityDespawn(EntityDespawnData despawn)
    {
        base.OnEntityDespawn(despawn);
        if (Module != null && Data.IsTame && !grewUp) Module.Remove(this, despawn?.Reason ?? EnumDespawnReason.Unload);
    }

    public override void OnEntityDeath(DamageSource source)
    {
        base.OnEntityDeath(source);
        if (Module != null) DropCarried();
        if (Module != null && Data.IsTame) Module.OnDeath(this);
    }

    /// <summary>The game replaces a pup with a new, adult animal. Everything goes along.</summary>
    public void GrowInto(Entity adult)
    {
        if (!Data.IsTame && Data.Taming <= 0) return;
        Data.CopyTo(adult);
        grewUp = true;
        if (Data.IsTame) Module?.OnGrownUp(this);
    }

    // ---- Every second ----

    public override void OnGameTick(float dt)
    {
        if (Module == null || !entity.Alive || !IsServer) return;
        if ((secondsToLook -= dt) <= 0)
        {
            secondsToLook = 1;
            Mind.LookAround();
            StopForbiddenTasks();
            if (Data.IsTame || Data.Taming > 0) KeepInWorld();
            if (arriveHomeMs > 0 && entity.World.ElapsedMilliseconds > arriveHomeMs) ArriveHome();
        }
        if ((secondsToNeeds -= dt) <= 0)
        {
            secondsToNeeds = NeedsEverySeconds;
            if (Data.IsTame && Module.IsOn) UpdateNeeds();
        }
    }

    /// <summary>A task that already runs does not ask again. This ends it when the animal calms down or gets an order.</summary>
    private void StopForbiddenTasks()
    {
        if (ai == null) return;
        foreach (var task in ai.TaskManager.ActiveTasksBySlot)
        {
            if (task != null && !Mind.Allows(task)) ai.TaskManager.StopTask(task.Slot);
        }
    }

    /// <summary>The game removes wild animals after a while.</summary>
    private void KeepInWorld()
    {
        entity.WatchedAttributes.SetDouble("despawnTotalDays", entity.World.Calendar.TotalDays + 1000);
        if (entity.GetBehavior<EntityBehaviorDespawn>() is { } despawn) despawn.DeathTime = 0;
    }

    /// <summary>Lets the time that passed since the last time count for everything.</summary>
    private void UpdateNeeds()
    {
        // The game does not run places without players, and players sleep through whole nights. The animal looked after itself in the meantime.
        double hours = Math.Max(0, Now - Data.NeedsAt);
        bool wasAlone = hours > 1;
        float foodBefore = Data[Trait.Food], waterBefore = Data[Trait.Water], energyBefore = Data[Trait.Energy];
        Data.NeedsAt = Now;

        if (Data.IsBadlyHurt)
        {
            if (Now >= Data.HurtUntil) Recover();
            else if (!entity.AnimManager.IsAnimationActive(Species.SleepAnimation)) LieDown();
            return;
        }

        UpdateNutrition(hours);
        float needs = (float)(hours * Module!.Config.NeedsSpeed);
        float found = (GameFood - lastGameFood) * Species.Portion;
        Data.Digesting += Math.Max(0, found);
        Data[Trait.Food] += found - (float)(needs * 100 / Species.FoodHours);
        lastGameFood = GameFood;
        Data[Trait.Water] -= (float)(needs * 100 / Species.WaterHours);

        bool isAsleep = walk?.IsAsleep == true, isInBed = isAsleep && BedPlace is { } bed && bed.DistanceTo(entity.Pos.XYZ) < 2;
        if (isAsleep) Data[Trait.Energy] += (float)(hours * (isInBed ? 16 : 7));
        else Data[Trait.Energy] -= (float)(needs * EnergyPerHour * (Work.IsActive ? 1.5 : Data.Order == CompanionOrder.Stay ? 0.5 : 1) * Stamina);

        if (wasAlone)
        {
            // Hungry and rested, but never starved.
            Data[Trait.Food] = Math.Max(Data[Trait.Food], Math.Min(foodBefore, 25));
            Data[Trait.Water] = Math.Max(Data[Trait.Water], Math.Min(waterBefore, 25));
            Data[Trait.Energy] = Math.Max(energyBefore, 80);
        }
        UpdateStability(Math.Min(hours, 1));

        double together = Math.Min(hours, 1); // Nobody was with it before.
        bool isWell = Data[Trait.Food] > 20 && Data[Trait.Water] > 20;
        bool isMiserable = Data[Trait.Food] < 2 || Data[Trait.Water] < 2;
        if (isMiserable) Data[Trait.Trust] -= (float)together;
        else if (isWell && Owner?.Entity is { } owner && owner.Pos.DistanceTo(entity.Pos) < 20) Learn(Trait.Trust, 0.4 * together);
        if (Mates(15).Any()) Learn(Trait.Social, 0.6 * together);
        if (Data.Order == CompanionOrder.Guard) Learn(Trait.Instinct, 0.4 * together);

        // Running keeps it fit. The distance counts since the last time, which is some seconds.
        double distance = lastPlace?.DistanceTo(entity.Pos.XYZ) ?? 0;
        lastPlace = entity.Pos.XYZ;
        if (!wasAlone && !IsJumping && distance is > 6 and < 60)
        {
            Learn(Trait.Endurance, 1.5 * together);
            Learn(Trait.Agility, together);
        }
        if (!isAsleep && Data.Digesting >= DungAfter && Module.Config.Dung) LeaveDung();
        if (!isAsleep && !wasAlone) LookAroundAlone();

        if (health != null && isWell && health.Health < health.MaxHealth) health.Health = Math.Min(health.MaxHealth, health.Health + (float)(hours * health.MaxHealth * (isAsleep ? 0.12 : 0.04)));
        if (Module.Config.DieOfOldAge && AgeInYears > Species.MaxYears) Module.OnOldAge(this);
    }

    /// <summary>The same value that players feel at this place. Below 1 the place is unstable. An animal that trusts its owner stays calm longer.</summary>
    private void UpdateStability(double hours)
    {
        if (!entity.World.Config.GetBool("temporalStability", true))
        {
            Data[Trait.Stability] = 100;
            return;
        }
        float here = entity.Api.ModLoader.GetModSystem<SystemTemporalStability>()!.GetTemporalStability(entity.Pos.X, entity.Pos.Y, entity.Pos.Z);
        double calm = (1 - Data[Trait.Trust] / 100 * TrustCalms) * (1 - 0.25 * Nourished);
        Data[Trait.Stability] += (float)(hours * (here < 1 ? (here - 1) * 40 * calm : 20));
    }

    // ---- Good food ----

    /// <summary>From 0 to 1. Good food makes it healthier, calmer, more trusting, faster and tougher.</summary>
    public float Nourished => Math.Clamp((Data[Trait.Nutrition] - GoodNutrition) / (100 - GoodNutrition), 0, 1);

    /// <summary>Everything that a tame animal eats goes through here.</summary>
    public void Eat(ItemStack food)
    {
        float portion = Species.PortionOf(food), quality = Species.QualityOf(food);
        string meal = food.Collectible.Code.ToString();
        if (meal != Data.LastMeal && Data.LastMeal != "") quality = Math.Min(100, quality + 8);
        Data.LastMeal = meal;
        Data[Trait.Nutrition] += (quality - Data[Trait.Nutrition]) * Math.Min(1, portion / 100);
        Data[Trait.Food] += portion;
        Data.Digesting += portion;
        UpdateNutrition(0);
    }

    private void UpdateNutrition(double hours)
    {
        Data[Trait.Nutrition] -= (float)(hours / entity.World.Calendar.HoursPerDay * NutritionPerDay * Module!.Config.NeedsSpeed);
        health?.SetMaxHealthModifiers(Code, (float)Math.Round(health.BaseMaxHealth * 0.25f * Nourished, 1));
    }

    private void LeaveDung()
    {
        // If the place does not fit, it tries again a little later, but never saves up more than one.
        if (Module!.PlaceDung(this)) Data.Digesting = 0;
        else Data.Digesting = DungAfter;
    }

    /// <summary>Now and then it notices something without being asked.</summary>
    private void LookAroundAlone()
    {
        if (!Module!.Config.FindAlone || entity.World.ElapsedMilliseconds < nextOwnFindMs || Work.IsActive || Mind.Target != null || Data.Order == CompanionOrder.Guard) return;
        if (Species.IsYoung || Owner?.Entity is not { Alive: true } owner || owner.Pos.DistanceTo(entity.Pos) > 20) return;
        nextOwnFindMs = entity.World.ElapsedMilliseconds + OwnFindEveryMs / 2 + entity.World.Rand.Next(OwnFindEveryMs);
        if (Senses.Nearest(Data.LooksFor, Senses.Radius / 2) is not { } find) return;
        Senses.Remember(find);
        Learn(Trait.Sense, 0.5);
        Module.ReportFind(this, find, isQuiet: true);
    }

    public void DropCarried()
    {
        if (Data.Carried is not { } carried) return;
        Data.Carried = null;
        entity.World.SpawnItemEntity(carried, entity.Pos.XYZ.Add(0, 0.3, 0));
    }

    // ---- Learning and what it brings ----

    /// <summary>With more trust it learns faster. A confused animal learns nothing.</summary>
    public void Learn(Trait trait, double points)
    {
        if (Data[Trait.Stability] < 25) return;
        Data[trait] += (float)(points * (0.5 + Data[Trait.Trust] / 100) * (trait == Trait.Trust ? 1 + 0.3 * Nourished : 1));
    }

    /// <summary>How fast it gets tired: up to 40 % slower with endurance, up to 25 % slower with good food.</summary>
    private double Stamina => (1 - Data[Trait.Endurance] * 0.004) * (1 - 0.25 * Nourished);

    /// <summary>How often a bite or hit misses it, at most every fourth time.</summary>
    public double DodgeChance => Data[Trait.Energy] < 15 ? 0 : Data[Trait.Agility] * 0.002 + 0.05 * Nourished;

    /// <summary>From 8 to 24 blocks.</summary>
    public double GuardRadius => 8 + Data[Trait.Instinct] * 0.16;

    /// <summary>Up to 50 % more with strength and 15 % more next to a companion it likes. Tired animals bite weaker.</summary>
    public float BiteDamage
        => Species.Damage * (1 + Data[Trait.Strength] / 200) * (Data[Trait.Social] >= 50 && Mates(12).Any() ? 1.15f : 1) * (Data[Trait.Energy] < 15 ? 0.7f : 1);

    public float HealthShare => health is { MaxHealth: > 0 } ? health.Health / health.MaxHealth : 1;

    public double AgeInYears => Math.Max(0, (Now - Data.BornAt) / entity.World.Calendar.HoursPerDay / entity.World.Calendar.DaysPerYear);

    /// <summary>Whether it does what it hears.</summary>
    public bool Obeys()
    {
        double refuses = (100 - Data[Trait.Obedience]) * 0.003;
        if (Data[Trait.Stability] < 25) refuses += 0.3;
        if (Data[Trait.Energy] < 10) refuses += 0.2;
        bool obeys = entity.World.Rand.NextDouble() >= refuses;
        Learn(Trait.Obedience, obeys ? 0.8 : 0.3);
        return obeys;
    }

    /// <summary>The other companions of the same owner nearby.</summary>
    public IEnumerable<CompanionBehavior> Mates(double radius)
        => Module!.Of(Data.OwnerUid).Where(other => other != this && !other.Data.IsBadlyHurt && other.entity.Pos.DistanceTo(entity.Pos) <= radius);

    public void Visit(CompanionBehavior mate)
    {
        Learn(Trait.Social, 0.5);
        mate.Learn(Trait.Social, 0.5);
    }

    /// <summary>The fastest or a comfortable way to walk on land that its model has. Tired animals do not run.</summary>
    public GaitMeta? GaitFor(bool fast)
    {
        var gaits = entity.GetBehavior<EntityBehaviorGait>()?.Gaits.Values.Where(gait => gait.Environment == EnumHabitat.Land && gait.HasForwardMotion && gait.Natural).OrderBy(gait => gait.MoveSpeed).ToList();
        if (gaits is not { Count: > 0 }) return null;
        return !fast ? gaits[0] : Data.IsTame && Data[Trait.Energy] < 15 ? gaits[gaits.Count / 2] : gaits[^1];
    }

    // ---- Orders ----

    /// <param name="post">Where it should wait. Null for where it is.</param>
    public void Obey(CompanionOrder order, BlockPos? post)
    {
        Data.Order = order;
        Data.Post = post ?? entity.Pos.AsBlockPos;
        guardedClaim = null;
        arriveHomeMs = 0;
        Work.Stop();
        Mind.Forget();
        Mind.IsOnTheWay = post != null || order == CompanionOrder.Home;
        ai?.TaskManager.StopTask<CompanionWalk>();
        ai?.TaskManager.StopTask<CompanionChase>();
    }

    public void StopWalking() => ai?.TaskManager.StopTask<CompanionWalk>();

    private LandClaim? guardedClaim;

    /// <summary>If a guard stands on a claim, it watches over all of it.</summary>
    public LandClaim? GuardedClaim
        => Data.Order == CompanionOrder.Guard && Data.Post is { } post ? guardedClaim ??= entity.World.Claims.Get(post)?.FirstOrDefault() : null;

    /// <summary>Where it sleeps. Null if it has no sleeping place or if that is gone.</summary>
    public Vec3d? BedPlace
    {
        get
        {
            if (Data.Bed is not { } bed) return null;

            // An area that is not loaded has no blocks, but the place is probably still there.
            bool isLoaded = entity.World.BlockAccessor.GetChunkAtBlockPos(bed) != null;
            return isLoaded && entity.World.BlockAccessor.GetBlock(bed) is not BlockCompanionBed ? null : new Vec3d(bed.X + 0.5, bed.InternalY + 0.2, bed.Z + 0.5);
        }
    }

    public void ArriveHomeSoon()
    {
        if (arriveHomeMs == 0) arriveHomeMs = entity.World.ElapsedMilliseconds + 12000;
    }

    private void ArriveHome()
    {
        arriveHomeMs = 0;
        if (Data.Order == CompanionOrder.Home && BedPlace is { } bed) JumpTo(bed);
    }

    /// <summary>Its owner was just teleported and it follows in a moment. Until then it is far away, but not left behind.</summary>
    public bool IsTravelling { get; set; }

    public bool IsJumping => entity.Teleporting || IsTravelling;

    /// <summary>The owner lets it go. It stays calm for a day, then it is a wild animal like any other.</summary>
    public void SetFree()
    {
        DropCarried();
        Work.Stop();
        Data.Clear();
        Data.CalmUntil = Now + 24;
        entity.WatchedAttributes.SetDouble("despawnTotalDays", entity.World.Calendar.TotalDays + 1);
    }

    public void JumpTo(Vec3d place)
    {
        if (entity.Teleporting) return;
        ai?.TaskManager.StopTask<CompanionWalk>();
        entity.TeleportToDouble(place.X, place.Y, place.Z);
    }

    // ---- Food and water ----

    /// <summary>A wild animal that just ate leaves players alone.</summary>
    public bool IsCalm => Now < Data.CalmUntil;

    /// <summary>The game counts meals from troughs and bushes here.</summary>
    private float GameFood => entity.WatchedAttributes.GetTreeAttribute("hunger")?.GetFloat("saturation") ?? 0;

    public void EatFromGround(EntityItem food)
    {
        if (!food.Alive || food.Itemstack is not { StackSize: > 0 } stack) return;
        var eaten = stack.Clone();
        stack.StackSize--;
        if (stack.StackSize <= 0) food.Die(EnumDespawnReason.PickedUp);
        else food.WatchedAttributes.MarkPathDirty("itemstack");
        PlayEat();
        if (Data.IsTame) Eat(eaten);
        else Data.CalmUntil = Now + Math.Max(3, Species.HoursBetweenMeals);
    }

    public void EatFrom(BlockEntityBowl bowl)
    {
        while (Data[Trait.Food] < 85 && bowl.Food is { } stack && Species.Eats(stack))
        {
            Eat(stack);
            bowl.TakeFood();
        }
        PlayEat();
    }

    /// <param name="bowl">Null for open water.</param>
    public void Drink(BlockEntityBowl? bowl)
    {
        if (bowl == null) Data[Trait.Water] = 100;
        while (Data[Trait.Water] < 85 && bowl?.TakeWater() == true) Data[Trait.Water] += 25;
    }

    public BlockEntityBowl? NearestBowl(double radius, System.Func<BlockEntityBowl, bool> matches)
        => entity.Api.ModLoader.GetModSystem<POIRegistry>()!.GetNearestPoi(entity.Pos.XYZ, (float)radius, poi => poi is BlockEntityBowl bowl && matches(bowl)) as BlockEntityBowl;

    public void PlayEat() => entity.World.PlaySoundAt(new AssetLocation("sounds/creature/animal-eat1"), entity, null, true, 16);

    // ---- Fights ----

    private float OnDamaged(float damage, DamageSource source)
    {
        if (source.Type == EnumDamageType.Heal || Module == null) return damage;
        if (!Data.IsTame)
        {
            if (source.GetCauseEntity() is EntityPlayer) Data.CalmUntil = 0; // Whoever hits it loses its patience.
            return damage;
        }

        // Drowning in mercy is no fun: while it recovers, nothing can hurt it.
        if (Data.IsBadlyHurt || !Module.IsOn) return 0;
        var attacker = source.GetCauseEntity();
        if (attacker is EntityPlayer player && (player.PlayerUID == Data.OwnerUid || !Module.Config.PlayersCanHurt)) return 0;
        if (attacker?.GetBehavior<CompanionBehavior>()?.Data is { IsTame: true } other && (other.OwnerUid == Data.OwnerUid || !Module.Config.PlayersCanHurt)) return 0;

        Mind.HurtBy(attacker);
        if (attacker != null && entity.World.Rand.NextDouble() < DodgeChance) return 0;
        damage *= 1 - Data[Trait.Instinct] * 0.003f;
        if (Module.Config.CanDie || health == null || health.Health > damage) return damage;
        BecomeBadlyHurt();
        return 0;
    }

    public void OnBite(Entity victim)
    {
        Learn(Trait.Strength, 0.25);
        Learn(Trait.Agility, 0.25);
        if (victim.Alive) return;
        Learn(Trait.Strength, 1.5);
        if (Work.Prey == victim) Work.OnKill(victim);
        else if (Mind.IsHunting)
        {
            Data[Trait.Food] += 70;
            Data.Digesting += 70;
        }
        else Learn(Trait.Instinct, 1.5);
        Mind.Forget();
    }

    private void BecomeBadlyHurt()
    {
        health!.Health = 1;
        Data.HurtUntil = Now + Math.Max(0.1, Module!.Config.RecoveryHours);
        Data[Trait.Trust] -= 5;
        Work.Stop();
        Mind.Forget();
        ai?.TaskManager.StopTasks();
        LieDown();
        Module.OnBadlyHurt(this);

        // Its owner carries it home, so to speak. Without a sleeping place it lies where it is.
        entity.World.RegisterCallback(_ => { if (entity.Alive && Data.IsBadlyHurt && BedPlace is { } bed) JumpTo(bed); }, 4000);
    }

    private void LieDown() => entity.AnimManager.StartAnimation(new AnimationMetaData { Code = Species.SleepAnimation, Animation = Species.SleepAnimation, Weight = 10, EaseInSpeed = 4, EaseOutSpeed = 4 }.Init());

    private void Recover()
    {
        Data.HurtUntil = 0;
        entity.AnimManager.StopAnimation(Species.SleepAnimation);
        if (health != null) health.Health = health.MaxHealth;
        Data[Trait.Energy] = 100;
        Obey(BedPlace != null ? CompanionOrder.Home : CompanionOrder.Stay, null);
        Module!.OnRecovered(this);
    }

    // ---- The hand of the player ----

    public override void OnInteract(EntityAgent byEntity, ItemSlot slot, Vec3d hitPosition, EnumInteractMode mode, ref EnumHandling handled)
    {
        if (mode != EnumInteractMode.Interact || !entity.Alive || byEntity is not EntityPlayer { Player: { } player }) return;
        bool isFood = Species.Eats(slot.Itemstack);
        bool isPetting = slot.Empty && Data.IsTame;
        if (!isFood && !isPetting) return;

        // So the player does not start to eat it instead.
        handled = EnumHandling.PreventSubsequent;
        if (Module == null || player is not IServerPlayer feeder) return;
        if (isFood) Module.Feed(feeder, this, slot);
        else if (Data.Carried != null && feeder.PlayerUID == Data.OwnerUid) Module.HandOver(this);
        else Module.Pet(feeder, this);
    }

    public override WorldInteraction[] GetInteractionHelp(IClientWorldAccessor world, EntitySelection selection, IClientPlayer player, ref EnumHandling handled)
    {
        if (!entity.Alive) return [];
        var foods = ObjectCacheUtil.GetOrCreate(entity.Api, "trksguilds-food-" + Species.Kind, () => world.Collectibles
            .Where(item => item.Code != null && item.CreativeInventoryTabs is { Length: > 0 }).Select(item => new ItemStack(item)).Where(Species.Eats).ToArray());
        var feed = new WorldInteraction { ActionLangCode = TrksGuildsModSystem.LangDomain + (Data.IsTame ? ":companion-help-feed" : ":companion-help-tame"), MouseButton = EnumMouseButton.Right, Itemstacks = foods };
        if (!Data.IsTame) return [feed];
        return [feed, new() { ActionLangCode = TrksGuildsModSystem.LangDomain + ":companion-help-pet", MouseButton = EnumMouseButton.Right, RequireFreeHand = true }];
    }

    // ---- What everybody sees when they look at it ----

    public override string? GetName(ref EnumHandling handling)
    {
        if (!Data.IsTame || Data.Name == "") return null;
        handling = EnumHandling.PreventDefault;
        return Data.Name;
    }

    public override void GetInfoText(StringBuilder text)
    {
        if (!entity.Alive) return;
        if (Data.IsTame)
        {
            text.AppendLine(GuildClient.Text("companion-info-owner", Data.OwnerName));
            if (Data.Carried is { } carried) text.AppendLine(GuildClient.Text("companion-info-carries", carried.StackSize, carried.GetName()));
            if (Data.IsBadlyHurt) text.AppendLine(GuildClient.Text("companion-info-hurt", Math.Ceiling(Data.HurtUntil - Now)));
        }
        else if (Data.Taming > 0) text.AppendLine(GuildClient.Text("companion-info-taming", (int)Data.Taming));
    }
}
