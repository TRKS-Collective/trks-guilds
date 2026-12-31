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

/// <summary>The kinds of animals that can be tamed. Read once from what the patch added to the animals of the game.</summary>
public static class AllSpecies
{
    public static List<Species> Of(ICoreAPI api) => ObjectCacheUtil.GetOrCreate(api, "trksguilds-species", () => api.World.EntityTypes
        .Select(type => (Type: type, Config: (api.Side == EnumAppSide.Server ? type.Server?.BehaviorsAsJsonObj : type.Client?.BehaviorsAsJsonObj)?.FirstOrDefault(behavior => behavior["code"].AsString() == CompanionBehavior.Code)))
        .Where(entry => entry.Config != null)
        .Select(entry => new Species(entry.Config!, entry.Type.Attributes))
        .ToList());

    public static bool AnyEats(ICoreAPI api, ItemStack? stack) => stack != null && Of(api).Exists(species => species.Eats(stack));
}

/// <summary>
/// Which water an animal drinks. Other mods bring their own kinds, for example "Hydrate or Diedrate" with
/// "waterportion-boiled-rain-clean" and "wellwater-salt-tainted-...". We go by the words in the name, so we do not need those mods.
/// </summary>
public static class DrinkingWater
{
    private static readonly string[] BadWords = ["salt", "tainted", "poisoned"];

    /// <summary>A block of water in the world.</summary>
    public static bool Is(Block block) => block.IsLiquid() && block.LiquidCode == "water" && IsGood(block.Code);

    /// <summary>Water in a bucket, no matter if it is good.</summary>
    public static bool IsWater(ItemStack? content) => content?.Collectible.Code.FirstCodePart() is "waterportion" or "saltwaterportion";

    public static bool IsGood(AssetLocation code) => code.Path != "saltwaterportion" && !code.Path.Split('-').Any(BadWords.Contains);
}

/// <summary>A bowl for food or water. What is in it stands in BlockEntityBowl, the look is a variant of the block.</summary>
public class BlockBowl : Block
{
    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer player, BlockSelection selection)
    {
        if (!world.Claims.TryAccess(player, selection.Position, EnumBlockAccessFlags.Use)) return false;
        if (world.BlockAccessor.GetBlockEntity<BlockEntityBowl>(selection.Position)?.OnInteract(player) == true) return true;
        return base.OnBlockInteractStart(world, player, selection);
    }

    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos position, IPlayer player, float dropQuantityMultiplier = 1)
    {
        var drops = new List<ItemStack> { new(world.GetBlock(CodeWithVariant("content", "empty"))) };
        if (world.BlockAccessor.GetBlockEntity<BlockEntityBowl>(position)?.Food is { } food) drops.Add(food.Clone());
        return drops.ToArray();
    }

    public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos position) => new(world.GetBlock(CodeWithVariant("content", "empty")));

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer player)
    {
        var foods = ObjectCacheUtil.GetOrCreate(api, "trksguilds-bowlfood", () => world.Collectibles.Where(item => item.Code != null && item.CreativeInventoryTabs is { Length: > 0 })
            .Select(item => new ItemStack(item)).Where(stack => AllSpecies.AnyEats(api, stack)).ToArray());
        return
        [
            new() { ActionLangCode = "trksguilds:bowl-help-food", MouseButton = EnumMouseButton.Right, Itemstacks = foods },
            new() { ActionLangCode = "trksguilds:bowl-help-water", MouseButton = EnumMouseButton.Right },
            new() { ActionLangCode = "trksguilds:bowl-help-empty", MouseButton = EnumMouseButton.Right, HotKeyCode = "shift", RequireFreeHand = true }
        ];
    }
}

/// <summary>The content of a bowl: up to 8 pieces of one food, or 8 portions of water, which are 2 litres.</summary>
public class BlockEntityBowl : BlockEntity, IPointOfInterest
{
    private const int MaxFood = 8, MaxWater = 8;
    private const float LitresPerPortion = 0.25f;

    private int water;

    public ItemStack? Food { get; private set; }

    public bool HasWater => water > 0;

    /// <summary>Where the animals of the game look for places. Ours ask for this class, others do not know the type.</summary>
    public string Type => "trkscompanionbowl";

    public Vec3d Position => Pos.ToVec3d().Add(0.5, 0.1, 0.5);

    public override void Initialize(ICoreAPI api)
    {
        base.Initialize(api);
        Food?.ResolveBlockOrItem(api.World);
        if (api.Side == EnumAppSide.Server) api.ModLoader.GetModSystem<POIRegistry>()!.AddPOI(this);
    }

    public override void OnBlockRemoved()
    {
        base.OnBlockRemoved();
        Leave();
    }

    public override void OnBlockUnloaded()
    {
        base.OnBlockUnloaded();
        Leave();
    }

    private void Leave()
    {
        if (Api?.Side == EnumAppSide.Server) Api.ModLoader.GetModSystem<POIRegistry>()!.RemovePOI(this);
    }

    /// <summary>One piece is eaten.</summary>
    public void TakeFood()
    {
        if (Food == null) return;
        if (--Food.StackSize <= 0) Food = null;
        Changed();
    }

    /// <summary>One portion is gone.</summary>
    public bool TakeWater()
    {
        if (water <= 0) return false;
        water--;
        Changed();
        return true;
    }

    /// <summary>False if the click means something else.</summary>
    public bool OnInteract(IPlayer player)
    {
        var slot = player.InventoryManager.ActiveHotbarSlot;
        if (slot == null) return false;
        if (slot.Empty) return player.Entity.Controls.ShiftKey && Empty(player);
        if (slot.Itemstack!.Collectible is BlockLiquidContainerBase container) return FillWater(player, slot, container);
        return AllSpecies.AnyEats(Api, slot.Itemstack) && FillFood(slot);
    }

    private bool FillFood(ItemSlot slot)
    {
        if (water > 0) return false;
        if (Food != null && !Food.Equals(Api.World, slot.Itemstack!, GlobalConstants.IgnoredStackAttributes)) return false;
        int amount = System.Math.Min(slot.StackSize, MaxFood - (Food?.StackSize ?? 0));
        if (amount <= 0) return false;
        if (Api.Side == EnumAppSide.Client) return true;

        var added = slot.TakeOut(amount);
        slot.MarkDirty();
        if (Food == null) Food = added;
        else Food.StackSize += added!.StackSize;
        Api.World.PlaySoundAt(new AssetLocation("sounds/player/build"), Pos, 0, null, true, 16);
        Changed();
        return true;
    }

    private bool FillWater(IPlayer player, ItemSlot slot, BlockLiquidContainerBase container)
    {
        if (Food != null || water >= MaxWater || container.GetContent(slot.Itemstack!) is not { } content || !DrinkingWater.IsWater(content)) return false;
        if (Api.Side == EnumAppSide.Client) return true;
        if (!DrinkingWater.IsGood(content.Collectible.Code))
        {
            if (player is IServerPlayer owner) owner.SendIngameError("trksguilds-bowl-badwater", owner.Translate("bowl-bad-water"));
            return true;
        }

        int portions = System.Math.Min(MaxWater - water, (int)System.Math.Ceiling(container.GetCurrentLitres(slot.Itemstack!) / LitresPerPortion));
        if (portions <= 0) return true;

        // Several full buckets on one stack: only one of them loses water.
        var one = slot.TakeOut(1)!;
        container.TryTakeLiquid(one, portions * LitresPerPortion);
        if (slot.Empty) slot.Itemstack = one;
        else if (!player.InventoryManager.TryGiveItemstack(one)) Api.World.SpawnItemEntity(one, player.Entity.Pos.XYZ);
        slot.MarkDirty();
        water += portions;
        Api.World.PlaySoundAt(new AssetLocation("sounds/effect/water-pour"), Pos, 0, null, true, 16);
        Changed();
        return true;
    }

    private bool Empty(IPlayer player)
    {
        if (Food == null && water == 0) return false;
        if (Api.Side == EnumAppSide.Client) return true;
        if (Food != null && !player.InventoryManager.TryGiveItemstack(Food)) Api.World.SpawnItemEntity(Food, Position);
        Food = null;
        water = 0;
        Changed();
        return true;
    }

    /// <summary>Saves the content and shows the fitting variant of the block.</summary>
    private void Changed()
    {
        string content = water > 0 ? "water" : Food != null ? "food" : "empty";
        if (Block.Variant["content"] != content && Api.World.GetBlock(Block.CodeWithVariant("content", content)) is { } block)
        {
            Api.World.BlockAccessor.ExchangeBlock(block.Id, Pos);
            Block = block;
        }
        MarkDirty(true);
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        tree.SetInt("water", water);
        if (Food != null) tree.SetItemstack("food", Food);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
    {
        base.FromTreeAttributes(tree, world);
        water = tree.GetInt("water");
        Food = tree.GetItemstack("food");
        if (Food?.ResolveBlockOrItem(world) == false) Food = null; // From a mod that is gone.
    }

    public override void GetBlockInfo(IPlayer player, StringBuilder text)
    {
        base.GetBlockInfo(player, text);
        if (Food != null) text.AppendLine(GuildClient.Text("bowl-food", Food.StackSize, MaxFood, Food.GetName()));
        else text.AppendLine(water > 0 ? GuildClient.Text("bowl-water", water * LitresPerPortion, MaxWater * LitresPerPortion) : GuildClient.Text("bowl-empty"));
    }
}

/// <summary>A sleeping place. A click gives it to a companion.</summary>
public class BlockCompanionBed : Block
{
    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer player, BlockSelection selection)
    {
        if (!world.Claims.TryAccess(player, selection.Position, EnumBlockAccessFlags.Use)) return false;
        if (player is IServerPlayer owner) api.ModLoader.GetModSystem<TrksGuildsModSystem>()?.Companions?.ChooseBed(owner, selection.Position);
        return true;
    }

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer player)
        => [new() { ActionLangCode = "trksguilds:bed-help", MouseButton = EnumMouseButton.Right }];
}

/// <summary>
/// The live trap works like the traps of the game, which bring everything for catching, carrying and letting go. This adds two
/// things: owners can pick up their companion with it, and animals stay alive longer inside.
/// </summary>
public class LiveTrapBehavior : BlockBehavior
{
    public const string Code = "TrksLiveTrap";

    /// <summary>The kind of trap. Every animal gets a chance for it in AllowAllAnimals.</summary>
    private const string TrapType = "trkslive";

    private double survivalDays = 14;

    public LiveTrapBehavior(Block block) : base(block)
    {
    }

    public override void Initialize(JsonObject properties)
    {
        base.Initialize(properties);
        survivalDays = properties["survivalDays"].AsDouble(14);
    }

    public override void OnLoaded(ICoreAPI api)
    {
        base.OnLoaded(api);
        if (block.GetBehavior<BlockBehaviorCreatureContainer>() is { } container) container.CreatureSurvivalDays = survivalDays;
    }

    /// <summary>Every animal that eats something can be lured, also those of other mods.</summary>
    public static void AllowAllAnimals(ICoreAPI api)
    {
        foreach (var type in api.World.EntityTypes)
        {
            if (type.Attributes?["creatureDiet"].Exists != true || type.Attributes.Token is not Newtonsoft.Json.Linq.JObject attributes) continue;
            if (attributes["trappable"] is not Newtonsoft.Json.Linq.JObject trappable) attributes["trappable"] = trappable = new Newtonsoft.Json.Linq.JObject();
            trappable[TrapType] = new Newtonsoft.Json.Linq.JObject { ["trapChance"] = 1, ["trapDestroyChance"] = 0 };
        }
    }

    public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSelection, EntitySelection entitySelection, bool firstEvent, ref EnumHandHandling handHandling, ref EnumHandling handling)
    {
        if (!firstEvent || byEntity is not EntityPlayer { Player: { } player } || entitySelection?.Entity is not { Alive: true } animal || slot.Itemstack?.Attributes.HasAttribute("animalSerialized") == true) return;
        if (animal.GetBehavior<CompanionBehavior>()?.Data is not { IsTame: true } data || data.OwnerUid != player.PlayerUID) return;

        // The game would say that the animal is too wild.
        handHandling = EnumHandHandling.PreventDefault;
        handling = EnumHandling.PreventSubsequent;
        if (player is not IServerPlayer owner) return;
        var back = player.InventoryManager.GetOwnInventory(GlobalConstants.backpackInvClassName)?.FirstOrDefault(other => other is ItemSlotBackpack && other.Empty);
        if (back == null)
        {
            owner.SendIngameError("trksguilds-trap-full", owner.Translate("trap-needs-backpack"));
            return;
        }
        var trap = new DummySlot(slot.TakeOut(1));
        BlockBehaviorCreatureContainer.CatchCreature(trap, animal);
        back.Itemstack = trap.Itemstack;
        slot.MarkDirty();
        back.MarkDirty();
    }
}
