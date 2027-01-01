using System;
using System.Collections.Generic;
using TrksCore.Internal;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace TrksGuilds.Guild;

/// <summary>Client part: the pings on the map. The middle mouse button on the map sets one, all online members of the guild see it for some seconds.</summary>
public sealed class GuildPings : IDisposable
{
    // The same name as in PingMark of TRKS Core 0.2.0. Written here again, because TRKS Guilds also runs with 0.1.0.
    private const string MutedSetting = "trks-ping-muted";

    private const string LayerCode = "trksguilds-pings";

    // The map creates its layers by itself and hands nothing over. There is only one client at a time.
    private static GuildPings? current;

    private readonly ICoreClientAPI api;
    private readonly System.Func<bool> isConnected;
    private readonly Action<GuildPingRequest> send;
    private readonly List<(PingMark Mark, Vec3d Place)> pings = new();
    private WorldMapManager? map;

    /// <param name="isConnected">False on a server without the mod.</param>
    public GuildPings(ICoreClientAPI api, System.Func<bool> isConnected, Action<GuildPingRequest> send)
    {
        this.api = api;
        this.isConnected = isConnected;
        this.send = send;
    }

    public void Start()
    {
        current = this;
        map = api.ModLoader.GetModSystem<WorldMapManager>();
        map?.RegisterMapLayer<Layer>(LayerCode, 1);
    }

    public void Dispose()
    {
        foreach (var ping in pings) ping.Mark.Dispose();
        pings.Clear();
        if (current == this) current = null;
    }

    public void Add(GuildPing ping)
    {
        // Without a map nobody could see where it is.
        if (map?.mapAllowedClient() != true) return;
        pings.Add((new PingMark(api, ping.Name, GuildColors.HexOf(ping.Color), ping.Seconds), new Vec3d(ping.X, 0, ping.Z)));
        // The player switches it off in the TRKS window, on the page of TRKS Essentials.
        if (!api.Settings.Bool[MutedSetting]) api.Gui.PlaySound(PingMark.Sound, randomizePitch: false, PingMark.Volume);
    }

    private void RemoveOld()
    {
        for (int i = pings.Count - 1; i >= 0; i--)
        {
            if (!pings[i].Mark.IsOver) continue;
            pings[i].Mark.Dispose();
            pings.RemoveAt(i);
        }
    }

    private void Draw(GuiElementMap element)
    {
        const int border = 10;
        foreach (var (mark, place) in pings)
        {
            // What is outside stays at the edge, in the right direction, also on the small map.
            var point = new Vec2f();
            element.TranslateWorldPosToViewPos(place, ref point);
            element.ClampButPreserveAngle(ref point, border);
            mark.Draw(element.Bounds.renderX + point.X, element.Bounds.renderY + point.Y, 70, inside: element.Bounds);
        }
    }

    private void OnClick(MouseEvent click, GuiElementMap element)
    {
        if (click.Button != EnumMouseButton.Middle || !isConnected() || !element.Bounds.PointInside(click.X, click.Y)) return;
        var place = new Vec3d();
        element.TranslateViewPosToWorldPos(new Vec2f((float)(click.X - element.Bounds.absX), (float)(click.Y - element.Bounds.absY)), ref place);
        send(new GuildPingRequest { X = place.X, Z = place.Z });
        click.Handled = true;
    }

    /// <summary>Belongs to the tab "terrain" of the map, like the players, so it does not add another tab.</summary>
    public sealed class Layer(ICoreAPI api, IWorldMapManager mapSink) : MapLayer(api, mapSink)
    {
        public override string Title => "Guild pings";
        public override string LayerGroupCode => "terrain";
        public override EnumMapAppSide DataSide => EnumMapAppSide.Client;

        public override void OnTick(float dt) => current?.RemoveOld();

        // Shown even if the tab is off, because a ping is a message.
        public override void Render(GuiElementMap mapElem, float dt) => current?.Draw(mapElem);

        public override void OnMouseUpClient(MouseEvent args, GuiElementMap mapElem) => current?.OnClick(args, mapElem);
    }
}
