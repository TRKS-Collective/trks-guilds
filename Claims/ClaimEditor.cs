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
    // Any number that no other mod uses. The area that is being marked is shown by ClaimMarking with another one.
    private const int ShownHighlight = 7352;
    private const int ShownSeconds = 20;

    // With ClaimHeight.Automatic: so far below the lower corner and above the higher one. Enough for a cellar and a house.
    private const int AutomaticDepth = 8, AutomaticHeight = 24;

    /// <summary>The button for an area around the player.</summary>
    private const int QuickSize = 32;

    /// <summary>The marker works from afar, but the player should still see what gets marked.</summary>
    private const int MaxDistance = 160;
    private const int MaxNameLength = 60;
    private static readonly int ShownColor = ColorUtil.ToRgba(64, 100, 255, 100); // The colour of /land.

    private sealed class Draft
    {
        /// <summary>The claim that gets bigger. Null for a new one.</summary>
        public string? Key;
        public string Name = "";

        /// <summary>From the bottom to the top of that claim, both belong to it.</summary>
        public (int Low, int High)? OldHeight;

        // The marked blocks, both belong to the area.
        public BlockPos? Corner1, Corner2;
        public ClaimHeight Height;

        /// <summary>By how many blocks each side was moved outwards after marking, by the index of its BlockFacing.</summary>
        public readonly int[] Moved = new int[BlockFacing.NumberOfFaces];
        public int Round;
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
        if (drafts.ContainsKey(player.PlayerUID)) ClaimMarker.TakeBack(player);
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
            Corner1 = Numbers(draft.Corner1),
            Corner2 = Numbers(draft.Corner2),
            Area = area == null ? [] : [area.X1, area.Y1, area.Z1, area.X2, area.Y2, area.Z2],
            Height = draft.Height,
            FreeVolume = FreeVolume(player),
            Problem = area == null ? "" : Problem(player, area, claims.OwnedBy(player).Find(claim => GuildClaims.KeyOf(claim) == draft.Key), claims.OwnedBy(player)) ?? "",
            Round = draft.Round
        };
    }

    private static int[] Numbers(BlockPos? pos) => pos == null ? [] : [pos.X, pos.Y, pos.Z];

    /// <param name="name">The key of a claim, a side of the area or the name for a new claim.</param>
    /// <param name="shareNew">Shares a new claim right away. Gets its key and returns what to add to the answer.</param>
    public Answer Run(IServerPlayer player, GuildRequest request, string name, System.Func<string, string> shareNew)
    {
        if (!claims.MayClaim(player)) return Fail(player, "claim-notallowed");
        var own = claims.OwnedBy(player);
        var draft = drafts.GetValueOrDefault(player.PlayerUID);

        // A click with the marker starts a new claim too, so the item is useful without the window.
        bool isFirstClick = request.Action == GuildAction.ClaimCorner && draft == null;
        if (request.Action == GuildAction.ClaimNew || isFirstClick)
        {
            if (own.Count >= MaxClaims(player)) return Fail(player, "claim-toomany", MaxClaims(player));
            draft = drafts[player.PlayerUID] = new Draft { Round = draft?.Round ?? 0 };
            if (!isFirstClick) return GiveMarker(player, draft);
        }

        switch (request.Action)
        {
            case GuildAction.ClaimExtend:
                if (claims.FindOwn(player, name) is not { } old) return Fail(player, "claim-gone");
                draft = drafts[player.PlayerUID] = new Draft
                {
                    Key = name,
                    Name = old.Description ?? "",
                    OldHeight = (old.Areas.Min(area => area.MinY), old.Areas.Max(area => area.MaxY) - 1),
                    Round = draft?.Round ?? 0
                };
                return GiveMarker(player, draft);

            case GuildAction.ClaimFree:
            {
                int number = own.FindIndex(claim => GuildClaims.KeyOf(claim) == name);
                if (number < 0) return Fail(player, "claim-gone");
                var (_, error) = runLand(player, $"free {number} confirm");
                return claims.OwnedBy(player).Count < own.Count ? (true, player.Translate("claim-freed")) : (false, error == "" ? player.Translate("guild-failed") : error);
            }
        }

        if (draft == null) return Fail(player, "claim-nodraft");
        switch (request.Action)
        {
            case GuildAction.ClaimMark:
                return GiveMarker(player, draft);

            case GuildAction.ClaimCorner:
            {
                if (player.Entity.Pos.Dimension != 0) return Fail(player, "claim-dimension");
                var corner = new BlockPos(request.X, request.Y, request.Z);
                bool isInWorld = corner.Y >= 0 && corner.Y < api.WorldManager.MapSizeY && corner.X >= 0 && corner.X < api.WorldManager.MapSizeX && corner.Z >= 0 && corner.Z < api.WorldManager.MapSizeZ;
                if (!isInWorld || corner.DistanceTo(player.Entity.Pos.AsBlockPos) > MaxDistance) return Fail(player, "guild-failed");
                if (request.Value == 1) draft.Corner1 = corner;
                else draft.Corner2 = corner;
                Array.Clear(draft.Moved); // That was about the old area.
                break;
            }

            case GuildAction.ClaimAround:
            {
                if (player.Entity.Pos.Dimension != 0) return Fail(player, "claim-dimension");
                draft.Corner1 = player.Entity.Pos.AsBlockPos.Add(-QuickSize / 2, 0, -QuickSize / 2);
                draft.Corner2 = draft.Corner1.AddCopy(QuickSize - 1, 0, QuickSize - 1);
                Array.Clear(draft.Moved);
                break;
            }

            case GuildAction.ClaimHeight:
                if (!Enum.IsDefined((ClaimHeight)request.Value)) return Fail(player, "guild-failed");
                draft.Height = (ClaimHeight)request.Value;
                draft.Moved[BlockFacing.UP.Index] = draft.Moved[BlockFacing.DOWN.Index] = 0;
                break;

            case GuildAction.ClaimGrow:
                if (AreaOf(draft) == null) return Fail(player, "claim-nocorners");
                if (BlockFacing.FromCode(name) is not { } side || Math.Abs(request.Value) > 64) return Fail(player, "guild-failed");
                draft.Moved[side.Index] += request.Value;
                if (AreaOf(draft) is { } grown && grown.X1 < grown.X2 && grown.Y1 < grown.Y2 && grown.Z1 < grown.Z2) break; // The sizes are never negative.
                draft.Moved[side.Index] -= request.Value;
                return Fail(player, "claim-notsmaller");

            case GuildAction.ClaimCancel:
                Close(player);
                return (true, player.Translate("claim-cancelled"));

            case GuildAction.ClaimSave:
                return Save(player, draft, name, own, shareNew);

            default:
                return Fail(player, "guild-failed");
        }
        return (true, "");
    }

    private Answer GiveMarker(IServerPlayer player, Draft draft)
    {
        if (!ClaimMarker.Give(api, player)) return Fail(player, "claim-nomarker");
        draft.Round++;
        return (true, player.Translate("claim-start"));
    }

    public Answer Rename(IServerPlayer player, string key, string name)
    {
        if (claims.FindOwn(player, key) is not { } claim) return Fail(player, "claim-gone");
        name = OneLine(name);
        if (NameProblem(player, name) is { } problem) return (false, problem);
        claim.Description = name;
        claims.SendAll();
        return (true, player.Translate("claim-renamed", name));
    }

    private static string OneLine(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string? NameProblem(IServerPlayer player, string name)
        => name == "" ? player.Translate("claim-noname") : name.Length > MaxNameLength ? player.Translate("claim-longname", MaxNameLength) : null;

    private Answer Save(IServerPlayer player, Draft draft, string name, List<LandClaim> own, System.Func<string, string> shareNew)
    {
        int number = own.FindIndex(claim => GuildClaims.KeyOf(claim) == draft.Key);
        var old = number < 0 ? null : own[number];
        if (draft.Key != null && old == null)
        {
            Close(player);
            return Fail(player, "claim-gone");
        }
        name = old == null ? OneLine(name) : old.Description ?? "";
        if (old == null && NameProblem(player, name) is { } wrongName) return (false, wrongName);

        var area = AreaOf(draft);
        if (area == null) return Fail(player, "claim-nocorners");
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

        string text = player.Translate("claim-saved", name == "" ? player.Translate("claim-unnamed") : name);
        if (old == null) text += shareNew(GuildClaims.KeyOf(saved));
        else
        {
            // The game forgets these when it loads a claim to change it.
            saved.AllowUseEveryone = old.AllowUseEveryone;
            saved.AllowTraverseEveryone = old.AllowTraverseEveryone;
            saved.PermittedPlayerLastKnownPlayerName = old.PermittedPlayerLastKnownPlayerName;
            claims.Permissions.Move(draft.Key!, saved);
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
        if (volume > FreeVolume(player)) return player.Translate("claim-toobig", ClaimRules.Grouped(volume), ClaimRules.Grouped(FreeVolume(player)));

        if (api.World.Claims.All.Find(claim => claim.Intersects(area)) is { } other)
            return other.OwnedByPlayerUid == player.PlayerUID ? player.Translate("claim-overlap-own") : player.Translate("claim-overlap", other.OwnedByPlayerUid == null ? other.LastKnownOwnerName ?? "?" : claims.OwnerNameOf(other));
        return old != null && !old.Areas.Exists(part => part.IntersectsOrTouches(area)) ? player.Translate("claim-notadjacent") : null;
    }

    private static int MaxClaims(IServerPlayer player) => player.Role.LandClaimMaxAreas + player.ServerData.ExtraLandClaimAreas;

    private long FreeVolume(IServerPlayer player)
        => Math.Max(0, (long)player.Role.LandClaimAllowance + player.ServerData.ExtraLandClaimAllowance - claims.OwnedBy(player).Sum(claim => (long)claim.SizeXYZ));

    /// <summary>The area with the blocks of both corners, its height and the sides that were moved. The game does not count the last block of an area.</summary>
    private Cuboidi? AreaOf(Draft draft)
    {
        if (draft.Corner1 is not { } a || draft.Corner2 is not { } b) return null;
        int top = api.WorldManager.MapSizeY - 1;
        var (low, high) = (Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y));
        if (draft.Height == ClaimHeight.WholeWorld) (low, high) = (0, top);
        else if (draft.Height == ClaimHeight.Automatic) (low, high) = draft.OldHeight ?? (low - AutomaticDepth, high + AutomaticHeight);

        int Moved(BlockFacing side) => draft.Moved[side.Index];
        return new Cuboidi(
            Math.Min(a.X, b.X) - Moved(BlockFacing.WEST), Math.Clamp(low - Moved(BlockFacing.DOWN), 0, top), Math.Min(a.Z, b.Z) - Moved(BlockFacing.NORTH),
            Math.Max(a.X, b.X) + 1 + Moved(BlockFacing.EAST), Math.Clamp(high + Moved(BlockFacing.UP), 0, top) + 1, Math.Max(a.Z, b.Z) + 1 + Moved(BlockFacing.SOUTH));
    }

    private void Close(IServerPlayer player)
    {
        drafts.Remove(player.PlayerUID);
        ClaimMarker.TakeBack(player);
    }

    private void Highlight(IServerPlayer player, int slot, IEnumerable<Cuboidi> areas, int color)
    {
        var corners = areas.SelectMany(area => new[] { area.Start.AsBlockPos, area.End.AsBlockPos }).ToList();
        api.World.HighlightBlocks(player, slot, corners, [color], EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cubes);
    }

    private static Answer Fail(IServerPlayer player, string key, params object[] args) => (false, player.Translate(key, args));
}
