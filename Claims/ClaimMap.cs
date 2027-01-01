using System;
using System.Collections.Generic;
using System.Text;
using TrksGuilds.Guild;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace TrksGuilds.Claims;

/// <summary>Client part: the own claims and those shared with the guild, as coloured areas on the map. The map gets a tab to switch them off.</summary>
public sealed class ClaimMap : IDisposable
{
    // The tab in the map is called like the text "game:maplayer-" with this code behind it.
    private const string LayerCode = "trksguilds-claims";

    // Above the terrain (50) and below players and waypoints (60).
    private const float Depth = 55;
    private const int BorderWidth = 2;

    // The map creates its layers by itself and hands nothing over. There is only one client at a time.
    private static ClaimMap? current;

    private readonly ICoreClientAPI api;
    private List<MapClaim> claims = new();
    private LoadedTexture? white;

    public ClaimMap(ICoreClientAPI api) => this.api = api;

    public void Start()
    {
        current = this;
        api.ModLoader.GetModSystem<WorldMapManager>()?.RegisterMapLayer<Layer>(LayerCode, 0.9);
    }

    public void Dispose()
    {
        white?.Dispose();
        if (current == this) current = null;
    }

    public void Update(ClaimMapState state) => claims = state.Claims;

    private void Draw(GuiElementMap element)
    {
        foreach (var claim in claims)
        {
            var color = GuildColors.Rgba(claim.Color);
            for (int i = 0; i + 3 < claim.Edges.Count; i += 4)
            {
                if (OnScreen(element, claim.Edges, i) is not { } area) continue;
                DrawBox(element, area.X1, area.Y1, area.X2, area.Y2, color, 0.22f);
                DrawBox(element, area.X1, area.Y1, area.X2, area.Y1 + BorderWidth, color, 0.9f);
                DrawBox(element, area.X1, area.Y2 - BorderWidth, area.X2, area.Y2, color, 0.9f);
                DrawBox(element, area.X1, area.Y1 + BorderWidth, area.X1 + BorderWidth, area.Y2 - BorderWidth, color, 0.9f);
                DrawBox(element, area.X2 - BorderWidth, area.Y1 + BorderWidth, area.X2, area.Y2 - BorderWidth, color, 0.9f);
            }
        }
    }

    /// <summary>Where an area lies in the map element. Null if it is outside.</summary>
    private static (float X1, float Y1, float X2, float Y2)? OnScreen(GuiElementMap element, List<int> edges, int index)
    {
        Vec2f from = new(), to = new();
        element.TranslateWorldPosToViewPos(new Vec3d(edges[index], 0, edges[index + 1]), ref from);
        element.TranslateWorldPosToViewPos(new Vec3d(edges[index + 2], 0, edges[index + 3]), ref to);
        bool isVisible = to.X > 0 && to.Y > 0 && from.X < element.Bounds.InnerWidth && from.Y < element.Bounds.InnerHeight;
        return isVisible ? (from.X, from.Y, Math.Max(to.X, from.X + 2 * BorderWidth), Math.Max(to.Y, from.Y + 2 * BorderWidth)) : null; // Never too small to see.
    }

    private void DrawBox(GuiElementMap element, float x1, float y1, float x2, float y2, double[] color, float alpha)
    {
        // A claim can be far bigger than the map, so only the part inside gets drawn.
        x1 = Math.Max(x1, 0);
        y1 = Math.Max(y1, 0);
        x2 = Math.Min(x2, (float)element.Bounds.InnerWidth);
        y2 = Math.Min(y2, (float)element.Bounds.InnerHeight);
        if (x2 <= x1 || y2 <= y1) return;

        white ??= CreateWhite();
        var tint = new Vec4f((float)color[0], (float)color[1], (float)color[2], alpha);
        api.Render.Render2DTexture(white.TextureId, (float)element.Bounds.renderX + x1, (float)element.Bounds.renderY + y1, x2 - x1, y2 - y1, Depth, tint);
    }

    /// <summary>One white dot. Stretched and tinted it becomes any box.</summary>
    private LoadedTexture CreateWhite()
    {
        var texture = new LoadedTexture(api);
        api.Render.LoadOrUpdateTextureFromRgba([ColorUtil.WhiteArgb], linearMag: false, clampMode: 0, ref texture);
        return texture;
    }

    /// <summary>The name of a claim while the mouse is over it.</summary>
    private void OnHover(MouseEvent mouse, GuiElementMap element, StringBuilder text)
    {
        var place = new Vec3d();
        element.TranslateViewPosToWorldPos(new Vec2f((float)(mouse.X - element.Bounds.absX), (float)(mouse.Y - element.Bounds.absY)), ref place);
        foreach (var claim in claims)
        {
            if (!Contains(claim, place)) continue;
            string name = claim.Name == "" ? GuildClient.Text("claim-unnamed") : claim.Name;
            text.AppendLine(claim.Owner == "" ? GuildClient.Text("claim-own", name) : GuildClient.Text("claim-of", name, claim.Owner));
        }
    }

    private static bool Contains(MapClaim claim, Vec3d place)
    {
        var edges = claim.Edges;
        for (int i = 0; i + 3 < edges.Count; i += 4)
        {
            if (place.X >= edges[i] && place.Z >= edges[i + 1] && place.X < edges[i + 2] && place.Z < edges[i + 3]) return true;
        }
        return false;
    }

    public sealed class Layer(ICoreAPI api, IWorldMapManager mapSink) : MapLayer(api, mapSink)
    {
        public override string Title => "Guild claims";
        public override string LayerGroupCode => LayerCode;
        public override EnumMapAppSide DataSide => EnumMapAppSide.Client;

        public override void Render(GuiElementMap mapElem, float dt)
        {
            if (Active) current?.Draw(mapElem);
        }

        public override void OnMouseMoveClient(MouseEvent args, GuiElementMap mapElem, StringBuilder hoverText)
        {
            if (Active) current?.OnHover(args, mapElem, hoverText);
        }
    }
}
