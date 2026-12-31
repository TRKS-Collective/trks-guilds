using System;
using System.Collections.Generic;
using System.Linq;
using TrksGuilds.Guild;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Answer = (bool Success, string Text);

namespace TrksGuilds.Claims;

/// <summary>
/// Lets players mark an area in the window and turns it into a claim. The claim itself is made by the commands of /land,
/// so the rules of the game and of the server decide. The checks before that only give clearer answers.
/// </summary>
public class ClaimEditor
{
    // Any numbers that no other mod uses. The claim that is being marked and the one the player looks for are shown independently.
    private const int DraftHighlight = 7351, ShownHighlight = 7352;
    private const int ShownSeconds = 20;

    // The button for a claim around the player: this wide, this high, and so far below the feet.
    private const int QuickSize = 32, QuickHeight = 64, QuickDepth = 24;
    private const int MaxNameLength = 60;
    private static readonly int DraftColor = ColorUtil.ToRgba(64, 148, 210, 246), ShownColor = ColorUtil.ToRgba(64, 100, 255, 100); // The colours of /land.

    private sealed class Draft
    {
        /// <summary>The claim that is changed. Null for a new one.</summary>
        public string? Key;
        public string Name = "";

        // Blocks, both belong to the area.
        public BlockPos? Corner1, Corner2;
    }

    private readonly ICoreServerAPI api;
    private readonly GuildClaims claims;
    private readonly System.Func<IServerPlayer, string, (bool Success, string Error)> runLand;
    private readonly Dictionary<string, Draft> drafts = new();

    // Counts how often a player looked for a claim, so an old timer does not hide a newer one.
    private readonly Dictionary<string, int> shown = new();

    /// <param name="runLand">Runs /land with these arguments as the player.</param>
    public ClaimEditor(ICoreServerAPI api, GuildClaims claims, System.Func<IServerPlayer, string, (bool Success, string Error)> runLand)
    {
        this.api = api;
        this.claims = claims;
        this.runLand = runLand;
    }

    public void Forget(IServerPlayer player)
    {
        drafts.Remove(player.PlayerUID);
        shown.Remove(player.PlayerUID);
    }

    /// <summary>Colours the borders of a claim in the world for some seconds, only for this player.</summary>
    public Answer Show(IServerPlayer player, LandClaim claim)
    {
        string uid = player.PlayerUID;
        int count = shown[uid] = shown.GetValueOrDefault(uid) + 1;
        Highlight(player, ShownHighlight, claim.Areas, ShownColor);
        api.Event.RegisterCallback(_ =>
        {
            if (shown.GetValueOrDefault(uid) == count) Highlight(player, ShownHighlight, [], ShownColor);
        }, ShownSeconds * 1000);
        return (true, player.Translate("claim-shown", ShownSeconds));
    }

    /// <summary>What the window shows about the open draft, or null if there is none.</summary>
    public ClaimDraft? StateFor(IServerPlayer player)
    {
        if (!drafts.TryGetValue(player.PlayerUID, out var draft)) return null;
        var area = AreaOf(draft);
        return new ClaimDraft
        {
            IsNew = draft.Key == null,
            Name = draft.Name,
            HasCorner1 = draft.Corner1 != null,
            HasCorner2 = draft.Corner2 != null,
            SizeX = area?.SizeX ?? 0,
            SizeY = area?.SizeY ?? 0,
            SizeZ = area?.SizeZ ?? 0,
            FreeVolume = FreeVolume(player)
        };
    }

    /// <param name="action">One of the actions from ClaimNew to ClaimFree.</param>
    /// <param name="name">The key or the new name of a claim, or a side of the area.</param>
    /// <param name="shareNew">Shares a new claim right away. Gets its key and returns what to add to the answer.</param>
    public Answer Run(IServerPlayer player, GuildAction action, string name, int value, System.Func<string, string> shareNew)
    {
        if (!claims.MayClaim(player)) return Fail(player, "claim-notallowed");
        var own = claims.OwnedBy(player);

        switch (action)
        {
            case GuildAction.ClaimNew:
                if (own.Count >= MaxClaims(player)) return Fail(player, "claim-toomany", MaxClaims(player));
                drafts[player.PlayerUID] = new Draft();
                return (true, player.Translate("claim-start"));

            case GuildAction.ClaimEdit:
                if (own.Find(claim => GuildClaims.KeyOf(claim) == name) is not { } edited) return Fail(player, "claim-gone");
                drafts[player.PlayerUID] = new Draft { Key = name, Name = edited.Description ?? "" };
                return (true, player.Translate("claim-start-edit"));

            case GuildAction.ClaimFree:
            {
                int number = own.FindIndex(claim => GuildClaims.KeyOf(claim) == name);
                if (number < 0) return Fail(player, "claim-gone");
                var (_, error) = runLand(player, $"free {number} confirm");
                return claims.OwnedBy(player).Count < own.Count ? (true, player.Translate("claim-freed")) : (false, error == "" ? player.Translate("guild-failed") : error);
            }
        }

        if (!drafts.TryGetValue(player.PlayerUID, out var draft)) return Fail(player, "claim-nodraft");
        switch (action)
        {
            case GuildAction.ClaimCorner:
                if (player.Entity.Pos.Dimension != 0) return Fail(player, "claim-dimension");
                if (value == 1) draft.Corner1 = player.Entity.Pos.AsBlockPos;
                else draft.Corner2 = player.Entity.Pos.AsBlockPos;
                break;

            case GuildAction.ClaimAround:
            {
                if (player.Entity.Pos.Dimension != 0) return Fail(player, "claim-dimension");
                var pos = player.Entity.Pos.AsBlockPos;
                int bottom = Math.Clamp(pos.Y - QuickDepth, 0, Math.Max(0, api.WorldManager.MapSizeY - QuickHeight));
                draft.Corner1 = new BlockPos(pos.X - QuickSize / 2, bottom, pos.Z - QuickSize / 2);
                draft.Corner2 = new BlockPos(pos.X + QuickSize / 2 - 1, bottom + QuickHeight - 1, pos.Z + QuickSize / 2 - 1);
                break;
            }

            case GuildAction.ClaimHeight:
                if (AreaOf(draft) == null) return Fail(player, "claim-nocorners");
                draft.Corner1!.Y = 0;
                draft.Corner2!.Y = api.WorldManager.MapSizeY - 1;
                break;

            case GuildAction.ClaimGrow:
                if (AreaOf(draft) == null) return Fail(player, "claim-nocorners");
                if (BlockFacing.FromCode(name) is not { } side || Math.Abs(value) > 64) return Fail(player, "guild-failed");
                if (!Grow(draft, side, value)) return Fail(player, "claim-notsmaller");
                break;

            case GuildAction.ClaimCancel:
                Close(player);
                return (true, player.Translate("claim-cancelled"));

            case GuildAction.ClaimSave:
                return Save(player, draft, name, own, shareNew);

            default:
                return Fail(player, "guild-failed");
        }

        Highlight(player, DraftHighlight, AreaOf(draft) is { } marked ? [marked] : [], DraftColor);
        return (true, "");
    }

    private Answer Save(IServerPlayer player, Draft draft, string name, List<LandClaim> own, System.Func<string, string> shareNew)
    {
        name = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name == "") return Fail(player, "claim-noname");
        if (name.Length > MaxNameLength) return Fail(player, "claim-longname", MaxNameLength);

        int number = own.FindIndex(claim => GuildClaims.KeyOf(claim) == draft.Key);
        var old = number < 0 ? null : own[number];
        if (draft.Key != null && old == null)
        {
            Close(player);
            return Fail(player, "claim-gone");
        }

        var area = AreaOf(draft);
        if (area == null)
        {
            if (old == null || draft.Corner1 != null || draft.Corner2 != null) return Fail(player, "claim-nocorners");

            // Only the name changed.
            old.Description = name;
            claims.SendAll();
            Close(player);
            return (true, player.Translate("claim-saved", name));
        }

        if (Problem(player, area, old, own) is { } problem) return (false, problem);

        var steps = new[]
        {
            old == null ? "claim new" : $"claim load {number}",
            $"claim start ={area.X1} ={area.Y1} ={area.Z1}",
            $"claim end ={area.X2} ={area.Y2} ={area.Z2}",
            "claim add",
            $"claim save {name}"
        };
        foreach (string step in steps)
        {
            var (success, error) = runLand(player, step);
            if (success) continue;
            runLand(player, "claim cancel");
            return (false, error == "" ? player.Translate("guild-failed") : error);
        }

        var saved = claims.OwnedBy(player).Find(claim => claim.Areas.Exists(other => other.Equals(area)));
        if (saved == null) return Fail(player, "guild-failed");

        string text = player.Translate("claim-saved", name);
        if (old == null) text += shareNew(GuildClaims.KeyOf(saved));
        else
        {
            // The game forgets these when it loads a claim to change it.
            saved.AllowUseEveryone = old.AllowUseEveryone;
            saved.AllowTraverseEveryone = old.AllowTraverseEveryone;
            saved.PermittedPlayerLastKnownPlayerName = old.PermittedPlayerLastKnownPlayerName;
            claims.SendAll();
        }
        Close(player);
        return (true, text);
    }

    /// <summary>The rules of /land, but in the language of the player and with numbers that help.</summary>
    private string? Problem(IServerPlayer player, Cuboidi area, LandClaim? old, List<LandClaim> own)
    {
        var min = player.Role.LandClaimMinSize;
        if (area.SizeX < min.X || area.SizeY < min.Y || area.SizeZ < min.Z) return player.Translate("claim-toosmall", min.X, min.Y, min.Z);
        if (old == null && own.Count >= MaxClaims(player)) return player.Translate("claim-toomany", MaxClaims(player));

        long volume = (long)area.SizeX * area.SizeY * area.SizeZ;
        if (volume > FreeVolume(player)) return player.Translate("claim-toobig", volume, FreeVolume(player));

        if (api.World.Claims.All.Find(claim => claim.Intersects(area)) is { } other)
            return other.OwnedByPlayerUid == player.PlayerUID ? player.Translate("claim-overlap-own") : player.Translate("claim-overlap", other.OwnedByPlayerUid == null ? other.LastKnownOwnerName ?? "?" : claims.OwnerNameOf(other));
        return old != null && !old.Areas.Exists(part => part.IntersectsOrTouches(area)) ? player.Translate("claim-notadjacent") : null;
    }

    private static int MaxClaims(IServerPlayer player) => player.Role.LandClaimMaxAreas + player.ServerData.ExtraLandClaimAreas;

    private long FreeVolume(IServerPlayer player)
        => Math.Max(0, (long)player.Role.LandClaimAllowance + player.ServerData.ExtraLandClaimAllowance - claims.OwnedBy(player).Sum(claim => (long)claim.SizeXYZ));

    /// <summary>With the blocks of both corners. The game does not count the last block of an area.</summary>
    private static Cuboidi? AreaOf(Draft draft)
    {
        if (draft.Corner1 is not { } a || draft.Corner2 is not { } b) return null;
        return new Cuboidi(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1, Math.Max(a.Z, b.Z) + 1);
    }

    /// <summary>Moves one side by this many blocks, inwards if negative. Returns false if nothing would be left.</summary>
    private bool Grow(Draft draft, BlockFacing side, int blocks)
    {
        var area = AreaOf(draft)!;
        var low = new BlockPos(area.X1, area.Y1, area.Z1);
        var high = new BlockPos(area.X2 - 1, area.Y2 - 1, area.Z2 - 1);
        var moved = side.Normali.X + side.Normali.Y + side.Normali.Z > 0 ? high : low;
        moved.X += side.Normali.X * blocks;
        moved.Y = Math.Clamp(moved.Y + side.Normali.Y * blocks, 0, api.WorldManager.MapSizeY - 1);
        moved.Z += side.Normali.Z * blocks;
        if (low.X > high.X || low.Y > high.Y || low.Z > high.Z) return false;
        draft.Corner1 = low;
        draft.Corner2 = high;
        return true;
    }

    private void Close(IServerPlayer player)
    {
        drafts.Remove(player.PlayerUID);
        Highlight(player, DraftHighlight, [], DraftColor);
    }

    private void Highlight(IServerPlayer player, int slot, IEnumerable<Cuboidi> areas, int color)
    {
        var corners = areas.SelectMany(area => new[] { area.Start.AsBlockPos, area.End.AsBlockPos }).ToList();
        api.World.HighlightBlocks(player, slot, corners, [color], EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cubes);
    }

    private static Answer Fail(IServerPlayer player, string key, params object[] args) => (false, player.Translate(key, args));
}
