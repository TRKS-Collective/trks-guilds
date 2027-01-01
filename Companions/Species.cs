using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace TrksGuilds.Companions;

/// <summary>
/// What is special about one kind of animal. The values stand in assets/trksguilds/patches/companions.json, so a new animal needs
/// only a new entry there and no code.
/// </summary>
public class Species
{
    /// <summary>Attribute of our own food: which animals like it.</summary>
    private const string PetFoodAttribute = "trksPetFood";

    /// <summary>How good our own food is, from 0 to 100.</summary>
    private const string QualityAttribute = "trksPetFoodQuality";

    /// <summary>Raw meat or berries keep an animal alive, but do not make it stronger.</summary>
    private const float PlainQuality = 35;

    /// <summary>The name in our texts, such as "wolf".</summary>
    public string Kind { get; }

    public bool IsYoung { get; }

    /// <summary>Meals from the hand until it is tame.</summary>
    public int Meals { get; }

    /// <summary>Hours in the game between two meals that count.</summary>
    public double HoursBetweenMeals { get; }

    /// <summary>Hours until a full stomach is empty.</summary>
    public double FoodHours { get; }

    public double WaterHours { get; }

    /// <summary>How much of the bar one piece of food fills.</summary>
    public float Portion { get; }

    /// <summary>The highest age in nature, in years.</summary>
    public double MaxYears { get; }

    /// <summary>0 if it does not fight.</summary>
    public float Damage { get; }

    public int DamageTier { get; }
    public string AttackAnimation { get; }

    /// <summary>How it lies down to sleep, an animation of its model.</summary>
    public string SleepAnimation { get; }
    public string EatAnimation { get; }

    /// <summary>How many pieces of one thing fit into its mouth. Goes by the size of the animal.</summary>
    public int Carry { get; }

    /// <summary>What it hunts on its own, as in "hare-*".</summary>
    public string[] Prey { get; }

    private readonly CreatureDiet diet;
    private readonly CreatureDiet alsoEats;

    /// <param name="config">The entry in the patch.</param>
    /// <param name="animal">The attributes of the animal in the game. They say what it eats.</param>
    public Species(JsonObject config, JsonObject? animal)
    {
        Kind = config["kind"].AsString("wolf")!;
        IsYoung = config["young"].AsBool();
        Meals = Math.Max(1, config["meals"].AsInt(8));
        HoursBetweenMeals = config["hoursBetweenMeals"].AsDouble(6);
        FoodHours = Math.Max(1, config["foodHours"].AsDouble(48));
        WaterHours = Math.Max(1, config["waterHours"].AsDouble(48));
        Portion = config["portion"].AsFloat(25);
        MaxYears = config["maxYears"].AsDouble(15);
        Damage = config["damage"].AsFloat();
        DamageTier = config["damageTier"].AsInt();
        AttackAnimation = config["attackAnimation"].AsString("attack")!;
        SleepAnimation = config["sleepAnimation"].AsString("sleep")!;
        EatAnimation = config["eatAnimation"].AsString("eat")!;
        Carry = Math.Max(1, config["carry"].AsInt(4));
        Prey = config["prey"].AsArray<string>([])!;
        diet = animal?["creatureDiet"].AsObject<CreatureDiet>() ?? new CreatureDiet();
        alsoEats = config["alsoEats"].AsObject<CreatureDiet>() ?? new CreatureDiet();
    }

    public bool Eats(ItemStack? stack)
    {
        if (stack == null) return false;
        if (stack.Collectible.Attributes?[PetFoodAttribute].AsArray<string>() is { } kinds) return kinds.Contains(Kind);
        return diet.Matches(stack) || alsoEats.Matches(stack);
    }

    /// <summary>Our own food fills more than what it finds.</summary>
    public float PortionOf(ItemStack stack) => stack.Collectible.Attributes?[PetFoodAttribute].Exists == true ? Portion * 1.6f : Portion;

    public float QualityOf(ItemStack stack) => stack.Collectible.Attributes?[QualityAttribute].AsFloat(PlainQuality) ?? PlainQuality;

    /// <summary>Animals without prey and pups do not hunt.</summary>
    public bool CanHunt => Damage > 0 && Prey.Length > 0;

    public bool Hunts(AssetLocation code) => Prey.Any(prey => WildcardUtil.Match(new AssetLocation(prey), code));
}
