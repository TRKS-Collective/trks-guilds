using System;
using System.Collections.Generic;
using TrksGuilds.Guild;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace TrksGuilds.Claims;

/// <summary>
/// Client part of marking a claim: the clicks with the marker, the coloured area in the world and the panel with the next steps. The
/// server keeps the corners and decides what is allowed.
/// </summary>
public sealed class ClaimMarking : IDisposable
{
    // Any number that no other mod uses.
    private const int Highlight = 7351;
    private const float LookDistance = 80;
    private const int TickMs = 100;

    /// <summary>While a mouse button is held, the game repeats the click four times a second.</summary>
    private const int RepeatMs = 400;

    // Blue like in /land, red if the area cannot be saved like that.
    private static readonly int GoodColor = ColorUtil.ToRgba(64, 148, 210, 246), BadColor = ColorUtil.ToRgba(64, 90, 90, 255);

    private readonly ICoreClientAPI api;
    private readonly Action<GuildRequest> send;
    private readonly Action openWindow;
    private readonly Func<bool> isWindowOpen;
    private readonly Action closeWindow;
    private readonly ClaimMarkPanel panel;
    private ClaimDraft? draft;
    private Dictionary<string, ClaimRights> rights = new();

    /// <summary>The player just got the marker, so it should be in the hand as soon as the game knows it.</summary>
    private bool takeInHand;
    private long lastClickMs;
    private string shown = "";
    private long tickListener;

    public ClaimMarking(ICoreClientAPI api, Action<GuildRequest> send, Action openWindow, Func<bool> isWindowOpen, Action closeWindow)
    {
        this.api = api;
        this.send = send;
        this.openWindow = openWindow;
        this.isWindowOpen = isWindowOpen;
        this.closeWindow = closeWindow;
        panel = new ClaimMarkPanel(api);
    }

    public void Start()
    {
        api.Input.InWorldAction += OnAction;
        api.Event.OnTestBlockAccessClaim += OnTestAccess;
        tickListener = api.Event.RegisterGameTickListener(_ => Tick(), TickMs);
    }

    public void Dispose()
    {
        api.Input.InWorldAction -= OnAction;
        api.Event.OnTestBlockAccessClaim -= OnTestAccess;
        api.Event.UnregisterGameTickListener(tickListener);
        panel.Dispose();
    }

    public void Update(ClaimMarkState state)
    {
        bool gotMarker = state.Draft != null && state.Draft.Round > (draft?.Round ?? 0);
        draft = state.Draft;
        if (gotMarker)
        {
            takeInHand = true;
            closeWindow();
        }
        Tick();
    }

    public void Update(ClaimRightsState state)
    {
        rights = new();
        foreach (var claim in state.Claims) rights[claim.Key] = claim.Rights;
    }

    /// <summary>The game asks this before each click on a claim. Without it, the player would not even try to open a door.</summary>
    private EnumWorldAccessResponse OnTestAccess(IPlayer player, BlockSelection selection, EnumBlockAccessFlags access, ref string claimant, LandClaim claim, EnumWorldAccessResponse answer)
        => claim is { Areas.Count: > 0 } && rights.TryGetValue(GuildClaims.KeyOf(claim), out var allowed)
            ? ClaimRules.Answer(api.World, selection.Position, access, allowed, ref claimant, answer)
            : answer;

    private void OnAction(EnumEntityAction action, bool on, ref EnumHandling handling)
    {
        if (!on || action is not (EnumEntityAction.InWorldLeftMouseDown or EnumEntityAction.InWorldRightMouseDown)) return;
        if (!ClaimMarker.IsIn(api.World.Player.InventoryManager.ActiveHotbarSlot)) return;

        // Neither hit nor open anything with the marker.
        handling = EnumHandling.PreventSubsequent;
        long now = api.ElapsedMilliseconds;
        bool isRepeat = now - lastClickMs < RepeatMs;
        lastClickMs = now;
        if (isRepeat) return;

        bool isLeft = action == EnumEntityAction.InWorldLeftMouseDown;
        if (!isLeft && api.World.Player.Entity.Controls.ShiftKey)
        {
            openWindow();
            return;
        }
        var target = FindTarget();
        send(new GuildRequest { Action = GuildAction.ClaimCorner, Value = isLeft ? 1 : 2, X = target.X, Y = target.Y, Z = target.Z });
        api.Gui.PlaySound("menubutton_press");
    }

    /// <summary>The block the player looks at, also far away. In the direction of the sky the place where the player stands.</summary>
    private BlockPos FindTarget()
    {
        var player = api.World.Player.Entity;
        BlockSelection? block = null;
        EntitySelection? creature = null;
        var eyes = new Vec3d(player.Pos.X, player.Pos.InternalY, player.Pos.Z).Add(player.LocalEyePos);
        api.World.RayTraceForSelection(eyes, player.Pos.Pitch, player.Pos.Yaw, LookDistance, ref block, ref creature, efilter: _ => false);
        return block?.Position ?? player.Pos.AsBlockPos;
    }

    private void Tick()
    {
        if (api.World.Player?.Entity == null) return; // Still joining.
        if (takeInHand && ClaimMarker.FindInHotbar(api.World.Player) is >= 0 and var slot)
        {
            takeInHand = false;
            api.World.Player.InventoryManager.ActiveHotbarSlotNumber = slot;
        }
        ShowArea();
        if (draft == null || isWindowOpen()) panel.TryClose();
        else panel.Show(draft, ClaimMarker.IsIn(api.World.Player.InventoryManager.ActiveHotbarSlot));
    }

    /// <summary>The marked area, or from the first corner to where the player looks.</summary>
    private void ShowArea()
    {
        List<BlockPos> corners = [];
        if (draft is { Area: [var x1, var y1, var z1, var x2, var y2, var z2] }) corners = [new BlockPos(x1, y1, z1), new BlockPos(x2, y2, z2)];
        else if (draft is { Corner1.Length: 3 } or { Corner2.Length: 3 })
        {
            int[] set = draft.Corner1.Length == 3 ? draft.Corner1 : draft.Corner2;
            var target = FindTarget();
            corners =
            [
                new BlockPos(Math.Min(set[0], target.X), Math.Min(set[1], target.Y), Math.Min(set[2], target.Z)),
                new BlockPos(Math.Max(set[0], target.X) + 1, Math.Max(set[1], target.Y) + 1, Math.Max(set[2], target.Z) + 1)
            ];
        }

        int color = draft is { Problem: not "" } ? BadColor : GoodColor;
        string next = corners.Count == 0 ? "" : string.Join(' ', corners) + color;
        if (next == shown) return; // The game builds the coloured blocks anew each time.
        shown = next;
        api.World.HighlightBlocks(api.World.Player, Highlight, corners, [color], EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cubes);
    }
}

/// <summary>A small panel above the hotbar while a claim is being marked: what to click and how big the area is.</summary>
public class ClaimMarkPanel : HudElement
{
    private const double Width = 470;
    private static readonly double[] GoodColor = GuiStyle.DialogDefaultTextColor, Highlighted = GuiStyle.ActiveButtonTextColor;

    private string shown = "";

    public ClaimMarkPanel(ICoreClientAPI capi) : base(capi)
    {
    }

    public void Show(ClaimDraft draft, bool isInHand)
    {
        string look = $"{isInHand} {string.Join(',', draft.Corner1)} {string.Join(',', draft.Corner2)} {string.Join(',', draft.Area)} {draft.Problem} {draft.FreeVolume} {draft.Name}";
        if (look != shown || !IsOpened())
        {
            shown = look;
            Compose(draft, isInHand);
        }
        if (!IsOpened()) TryOpen();
    }

    private static string Text(string key, params object[] args) => GuildClient.Text(key, args);

    private void Compose(ClaimDraft draft, bool isInHand)
    {
        const double line = 22;
        bool has1 = draft.Corner1.Length > 0, has2 = draft.Corner2.Length > 0;
        double y = 0;

        var window = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterBottom).WithFixedAlignmentOffset(0, -140);
        var background = ElementBounds.Fill.WithFixedPadding(10);
        background.BothSizing = ElementSizing.FitToChildren;
        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("trksguilds-claimmarking", window).AddShadedDialogBG(background, withTitleBar: false).BeginChildElements(background);

        void Line(string text, double[] color, int lines = 1)
        {
            composer.AddStaticText(text, CairoFont.WhiteSmallText().WithColor(color), ElementBounds.Fixed(0, y, Width, lines * line));
            y += lines * line;
        }

        Line(draft.IsNew ? Text("claim-panel-new") : Text("claim-panel-extend", draft.Name == "" ? Text("claim-unnamed") : draft.Name), Highlighted);
        if (!isInHand) Line(Text("claim-panel-hand"), GuiStyle.WarningTextColor);
        Line(Text(has1 ? "claim-panel-corner1-set" : "claim-panel-corner1"), has1 ? GuiStyle.SuccessTextColor : GoodColor);
        Line(Text(has2 ? "claim-panel-corner2-set" : "claim-panel-corner2"), has2 ? GuiStyle.SuccessTextColor : GoodColor);
        Line(Text(has1 && has2 ? "claim-panel-finish" : "claim-panel-cancel"), GoodColor);
        if (draft.Area is [var x1, var y1, var z1, var x2, var y2, var z2])
        {
            long volume = (long)(x2 - x1) * (y2 - y1) * (z2 - z1);
            Line(Text("claim-panel-size", x2 - x1, z2 - z1, y2 - y1, ClaimRules.Grouped(volume), ClaimRules.Grouped(draft.FreeVolume)), GoodColor);
        }
        if (draft.Problem != "") Line(draft.Problem, GuiStyle.ErrorTextColor, lines: 2);
        SingleComposer = composer.EndChildElements().Compose();
    }
}
