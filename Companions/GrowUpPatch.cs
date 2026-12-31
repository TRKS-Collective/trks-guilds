using System;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace TrksGuilds.Companions;

/// <summary>When a pup grows up, the game makes a new animal and knows nothing about owners. This hands everything over.</summary>
public static class GrowUpPatch
{
    private const string HarmonyId = "trksguilds-growup";

    public static void Start(ILogger logger)
    {
        try
        {
            new Harmony(HarmonyId).Patch(AccessTools.Method(typeof(EntityBehaviorGrow), "BecomeAdult"), prefix: new HarmonyMethod(typeof(GrowUpPatch), nameof(BeforeBecomeAdult)));
        }
        catch (Exception e)
        {
            logger.Warning("Tame pups will be wild when they grow up, this game version may not be supported: {0}", e.Message);
        }
    }

    public static void Stop() => new Harmony(HarmonyId).UnpatchAll(HarmonyId);

    private static void BeforeBecomeAdult(EntityBehaviorGrow __instance, Entity adult) => __instance.entity.GetBehavior<CompanionBehavior>()?.GrowInto(adult);
}
