using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace TrksGuilds.Guild;

/// <summary>Draws the names above the heads of guild members and allies in the colour of their guild. Only you see it, others see their own guild.</summary>
public class NameTagColors : IDisposable
{
    private const string HarmonyId = "trksguilds";

    // A Harmony patch has to be static. There is only one client at a time.
    private static NameTagColors? current;

    private readonly ICoreClientAPI api;
    private readonly Harmony harmony = new(HarmonyId);
    private Dictionary<string, int> colorByName = new();

    public NameTagColors(ICoreClientAPI api)
    {
        this.api = api;
    }

    public void Start(ILogger logger)
    {
        current = this;
        try
        {
            harmony.Patch(AccessTools.Method(typeof(EntityNameTagRendererRegistry), "GetNameTagRenderer"), postfix: new HarmonyMethod(typeof(NameTagColors), nameof(AfterGetRenderer)));
        }
        catch (Exception e)
        {
            logger.Warning("Names cannot be shown in the colour of the guild, this game version may not be supported: {0}", e.Message);
        }
    }

    public void Dispose()
    {
        harmony.UnpatchAll(HarmonyId);
        if (current == this) current = null;
    }

    public void Update(GuildOverview overview)
    {
        var old = colorByName;
        colorByName = new();
        foreach (var ally in overview.Allies) colorByName[ally.Name] = ally.Color;
        foreach (var member in overview.Members) colorByName[member.Name] = overview.Color; // Whoever is in both counts as a member.

        foreach (var player in api.World.AllOnlinePlayers)
        {
            if (player.PlayerName == null || player.Entity == null || ColorIn(old, player) == ColorIn(colorByName, player)) continue;

            // The game draws a name only once. This tells it to do so again.
            player.Entity.WatchedAttributes.MarkPathDirty("nametag");
        }
    }

    private static int? ColorIn(Dictionary<string, int> colors, IPlayer player) => colors.TryGetValue(player.PlayerName, out int color) ? color : null;

    /// <summary>The game keeps the renderer of a player, so it always looks up the current colour.</summary>
    private static void AfterGetRenderer(Entity entity, ref NameTagRendererDelegate __result)
    {
        if (entity is not EntityPlayer) return;
        var original = __result;
        __result = (capi, target) => current?.Draw(target) ?? original(capi, target);
    }

    private LoadedTexture? Draw(Entity entity)
    {
        if ((entity as EntityPlayer)?.Player is not { PlayerName: not null } player || ColorIn(colorByName, player) is not { } color) return null;
        string? text = entity.GetBehavior<EntityBehaviorNameTag>()?.DisplayName;
        if (string.IsNullOrEmpty(text)) return null;

        // The look of the game, only in another colour.
        return api.Gui.TextTexture.GenUnscaledTextTexture(text, CairoFont.WhiteMediumText().WithColor(GuildColors.Rgba(color)), new TextBackground
        {
            FillColor = GuiStyle.DialogLightBgColor,
            Padding = 3,
            Radius = GuiStyle.ElementBGRadius,
            Shade = true,
            BorderColor = GuiStyle.DialogBorderColor,
            BorderWidth = 3
        });
    }
}
