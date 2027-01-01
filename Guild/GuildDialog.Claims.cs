using System;
using System.Collections.Generic;
using System.Linq;
using TrksCore.Api;
using TrksCore.Internal.Ui;
using TrksGuilds.Claims;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace TrksGuilds.Guild;

/// <summary>
/// The tab for claims with three views: the list, the rights on one claim, and finishing an area that was marked with the marker.
/// </summary>
public partial class GuildDialog
{
    private const double ClaimLabelWidth = 150;
    private static readonly string[] Sides = ["north", "east", "south", "west", "up", "down"];
    private static readonly ClaimRights[] NewClaimChoices = [ClaimRights.None, ClaimRights.Use, ClaimRights.All];

    /// <summary>The key of the own claim whose rights are shown. Empty for the list.</summary>
    private string openClaim = "";

    /// <summary>Whose rights are shown, a ClaimReceiver as text.</summary>
    private string claimReceiver = "";
    private string claimName = "", claimPlayer = "";
    private string growSide = Sides[0];
    private ClaimRights newClaimRights = ClaimRights.All;

    private ClaimDraft? Draft => state.Claims?.Draft;

    private ClaimInfo? OpenClaim => Draft == null ? state.Claims?.List.Find(claim => claim.Key == openClaim && claim.Owner == "") : null;

    private ClaimInfo? SelectedClaim => tab == Tab.Claims ? state.Claims?.List.Find(claim => claim.Key.Equals(List?.Selected?.Value)) : null;

    /// <summary>What decides which of the views is built, and how. Everything else can change without building it again.</summary>
    private static object ClaimLayout(GuildState state)
        => (state.Claims?.IsOn, state.Claims?.MayClaim, state.Claims?.Draft?.IsNew, state.Claims?.Draft?.Height, state.Claims == null ? "" : string.Join('|', state.Claims.List.SelectMany(claim => claim.Grants).Select(grant => grant.Receiver).Where(receiver => receiver.StartsWith(ClaimReceiver.PlayerKind)).Distinct()));

    private void AddClaimsTab(UiPage page, double y)
    {
        if (Draft != null) AddDraft(page, y);
        else if (OpenClaim is { } claim) AddClaimRights(page, y, claim);
        else AddListTab(page, y);
    }

    private void UpdateClaims()
    {
        if (Draft != null) UpdateDraft();
        else if (OpenClaim is { } claim) UpdateClaimRights(claim);
    }

    // ---- The list ----

    private void AddClaimButtons(UiPage page, double y)
    {
        ColumnButton(page, 0, y, Text("claim-rights"), OnOpenRights, "claim-rights");
        ColumnButton(page, 1, y, Text("claim-extend"), () => SendForClaim(GuildAction.ClaimExtend), "claim-extend");
        ColumnButton(page, 2, y, Text("claim-show"), () => SendForClaim(GuildAction.ShowClaim), "claim-show");
        ColumnButton(page, 0, y + 40, Text("claim-new"), () => Send(GuildAction.ClaimNew, ""), "claim-new", UiButtonKind.Primary);
        ColumnButton(page, 2, y + 40, Text("claim-free"), OnFreeClaim, "claim-free");
    }

    /// <summary>For own claims who has rights, for others what the player may do there.</summary>
    private IEnumerable<ListRow> ClaimRows()
        => state.Claims!.List.Select(claim => new ListRow(claim.Key, ClaimLabel(claim), claim.Owner == "" ? GrantHint(claim) : Text("claim-you-may", RightNames(claim.OwnRights))));

    private static string ClaimLabel(ClaimInfo claim)
    {
        string name = claim.Name == "" ? Text("claim-unnamed") : claim.Name;
        return claim.Owner == "" ? $"{claim.Number}: {name}" : Text("claim-of", name, claim.Owner);
    }

    private string GrantHint(ClaimInfo claim) => claim.Grants.Count switch
    {
        0 => Text("claim-only-you"),
        1 => Text("claim-shared-with", ReceiverName(claim.Grants[0].Receiver, claim)),
        _ => Text("claim-shared-with-more", ReceiverName(claim.Grants[0].Receiver, claim), claim.Grants.Count - 1)
    };

    private void UpdateClaimButtons(Action<string, bool> enable)
    {
        bool mayClaim = state.Claims!.MayClaim;
        bool isOwn = SelectedClaim is { Owner: "" } && mayClaim;
        enable("claim-new", mayClaim);
        enable("claim-rights", isOwn);
        enable("claim-extend", isOwn);
        enable("claim-free", isOwn);
        enable("claim-show", SelectedClaim != null);
    }

    private void SendForClaim(GuildAction action)
    {
        if (SelectedClaim is { } claim) Send(action, claim.Key);
    }

    private void OnFreeClaim()
    {
        if (SelectedClaim is { } claim && IsSure("claim " + claim.Key, "claim-free-sure", ClaimLabel(claim))) Send(GuildAction.ClaimFree, claim.Key);
    }

    private void OnOpenRights()
    {
        if (SelectedClaim is not { Owner: "" } claim) return;
        openClaim = claim.Key;
        claimName = claim.Name;
        claimPlayer = asking = "";
        claimReceiver = ClaimReceiver.ForGuild(state.SelectedId).ToString();
        Rebuild(toTop: true);
    }

    // ---- The rights on one claim ----

    private void AddClaimRights(UiPage page, double y, ClaimInfo claim)
    {
        const double inputWidth = Width - ClaimLabelWidth - ButtonWidth - 14;
        void Row(string label) => page.Text(0, y + 5, ClaimLabelWidth - 10, Text(label));

        Row("claim-label-name");
        page.Input(ClaimLabelWidth, y, inputWidth, claimName, onTyped: text => claimName = text, key: "claim", placeholder: Text("claim-name"));
        page.Button(Width - ButtonWidth, y - 1, ButtonWidth, Text("guild-rename"), () => SendClaim(GuildAction.ClaimRename, openClaim, receiver: claimName));
        y += 38;

        Row("claim-label-who");
        var receivers = Receivers(claim);
        if (!receivers.Contains(claimReceiver)) claimReceiver = receivers[0];
        page.DropDown(ClaimLabelWidth, y, Width - ClaimLabelWidth, receivers.ToArray(), receivers.Select(receiver => ReceiverName(receiver, claim)).ToArray(), claimReceiver, OnReceiver, "claim-receiver");
        y += 38;

        // Building for everybody is not possible, the game does not know that.
        const double space = 14, row = 42, width = Width - ClaimLabelWidth - 2 * space;
        int count = RightsFor(claimReceiver).Count();
        page.Inset(ClaimLabelWidth, y, Width - ClaimLabelWidth, count * row);
        foreach (var right in RightsFor(claimReceiver))
        {
            page.Text(ClaimLabelWidth + space, y + 3, width - UiSwitch.Width - space, Text(ClaimRightKey(right)), UiLook.Current.Name);
            page.Muted(ClaimLabelWidth + space, y + 22, width - UiSwitch.Width - space, Text(ClaimRightKey(right) + "-hint"));
            page.Switch(Width - space - UiSwitch.Width, y + (row - UiSwitch.Height) / 2, false, on => OnClaimRight(right, on), ClaimRightKey(right));
            y += row;
            if (--count > 0) page.Divider(ClaimLabelWidth + space, y, width);
        }
        y += 8;

        Row("claim-label-player");
        page.Input(ClaimLabelWidth, y, inputWidth, claimPlayer, onTyped: text => claimPlayer = text, key: "claim-player", placeholder: Text("claim-player-name"));
        page.Button(Width - ButtonWidth, y - 1, ButtonWidth, Text("claim-add-player"), () => SendClaim(GuildAction.ShareClaimWithPlayer, openClaim, (int)ClaimRights.Use, claimPlayer));
        y += 36;

        page.ChangingText(0, y, Width - ButtonWidth - 14, 38, "", UiLook.Current.Muted, "claim-summary");
        page.Button(Width - ButtonWidth, y, ButtonWidth, Text("claim-back"), OnCloseRights);
    }

    private static string ClaimRightKey(ClaimRights right) => "claim-right-" + right.ToString().ToLowerInvariant();

    private static IEnumerable<ClaimRights> RightsFor(string receiver)
        => ClaimRules.SingleRights.Where(right => right != ClaimRights.Build || receiver != ClaimReceiver.EveryoneKind);

    /// <summary>The own guild, its ranks, the allies, players who already have rights, and everybody.</summary>
    private List<string> Receivers(ClaimInfo claim)
    {
        IEnumerable<ClaimReceiver> known =
        [
            ClaimReceiver.ForGuild(state.SelectedId),
            .. state.Ranks.Where(rank => rank.Id != 0).Select(rank => ClaimReceiver.ForRank(state.SelectedId, rank.Id)),
            .. state.Allies.Where(ally => ally.Status == AllyStatus.Allied).Select(ally => ClaimReceiver.ForGuild(ally.Id))
        ];
        return [.. known.Select(receiver => receiver.ToString()), .. claim.Grants.Select(grant => grant.Receiver).Where(receiver => receiver.StartsWith(ClaimReceiver.PlayerKind)), ClaimReceiver.EveryoneKind];
    }

    private string ReceiverName(string receiver, ClaimInfo claim)
    {
        string name = claim.Grants.Find(grant => grant.Receiver == receiver)?.Name ?? "";
        if (ClaimReceiver.Read(receiver) is not { } who) return name;
        return who.Kind switch
        {
            ClaimReceiver.GuildKind when who.Guild == state.SelectedId => Text("claim-for-guild", Group!.Name),
            ClaimReceiver.GuildKind when state.Allies.Find(ally => ally.Id == who.Guild) is { } ally => Text("claim-for-ally", ally.Name),
            ClaimReceiver.GuildKind => Text("claim-for-guild", name),
            ClaimReceiver.RankKind when who.Guild == state.SelectedId && state.Ranks.Find(rank => rank.Id == who.Rank) is { } rank => Text("claim-from-rank", rank.Name),
            ClaimReceiver.RankKind => Text("claim-for-guild", name),
            ClaimReceiver.PlayerKind => Text("claim-for-player", name),
            _ => Text("claim-everyone")
        };
    }

    private static string RightNames(ClaimRights rights)
        => rights.HasFlag(ClaimRights.Build) ? Text("claim-short-build")
            : string.Join(", ", ClaimRules.SingleRights.Where(right => rights.HasFlag(right)).Select(right => Text("claim-short-" + right.ToString().ToLowerInvariant())));

    private static ClaimRights RightsOf(ClaimInfo claim, string receiver) => claim.Grants.Find(grant => grant.Receiver == receiver)?.Rights ?? ClaimRights.None;

    private void UpdateClaimRights(ClaimInfo claim)
    {
        var rights = RightsOf(claim, claimReceiver);
        foreach (var right in RightsFor(claimReceiver))
        {
            var toggle = Page!.Get<UiSwitch>(ClaimRightKey(right))!;
            toggle.IsOn = rights.HasFlag(right);
            toggle.Enabled = state.Claims!.MayClaim;
        }
        string summary = claim.Grants.Count == 0 ? Text("claim-only-you")
            : string.Join("; ", claim.Grants.Select(grant => Text("claim-summary-entry", ReceiverName(grant.Receiver, claim), RightNames(grant.Rights))));
        Page!.Get<GuiElementDynamicText>("claim-summary")!.SetNewText(Text("claim-summary", summary));
    }

    private void OnReceiver(string receiver)
    {
        bool hadBuild = claimReceiver != ClaimReceiver.EveryoneKind;
        claimReceiver = receiver;
        if (hadBuild != (receiver != ClaimReceiver.EveryoneKind)) Rebuild(toTop: true);
        else UpdateRows();
    }

    private void OnClaimRight(ClaimRights right, bool on)
    {
        if (OpenClaim is not { } claim) return;
        var rights = RightsOf(claim, claimReceiver);
        if (on) rights |= right == ClaimRights.Build ? ClaimRights.All : right;
        else rights &= ~(right | ClaimRights.Build); // Building includes all the others, so it goes with each of them.
        SendClaim(GuildAction.ShareClaim, claim.Key, (int)rights, claimReceiver);
    }

    private void OnCloseRights()
    {
        string key = openClaim;
        openClaim = "";
        Rebuild(toTop: true);
        Reselect(key);
    }

    // ---- Finishing an area. The corners were marked in the world, see ClaimMarking. ----

    private void AddDraft(UiPage page, double y)
    {
        const double gap = 8, half = (Width - ClaimLabelWidth - gap) / 2, whole = Width - ClaimLabelWidth;
        void Row(string label) => page.Text(0, y + 5, ClaimLabelWidth - 10, Text(label));

        y += page.Text(0, y, Width, Draft!.IsNew ? Text("claim-help") : Text("claim-help-extend", Draft.Name == "" ? Text("claim-unnamed") : Draft.Name)) + 10;

        Row("claim-label-area");
        page.Button(ClaimLabelWidth, y, half, Text("claim-mark"), () => SendClaim(GuildAction.ClaimMark));
        page.Button(ClaimLabelWidth + half + gap, y, half, Text("claim-around"), () => SendClaim(GuildAction.ClaimAround));
        y += 40;

        Row("claim-label-height");
        var heights = Enum.GetValues<ClaimHeight>();
        page.DropDown(ClaimLabelWidth, y, whole, heights.Select(height => ((int)height).ToString()).ToArray(),
            heights.Select(height => Text(height == ClaimHeight.Automatic && !Draft.IsNew ? "claim-height-same" : "claim-height-" + height.ToString().ToLowerInvariant())).ToArray(),
            ((int)Draft.Height).ToString(), value => SendClaim(GuildAction.ClaimHeight, value: int.Parse(value)), "claim-height");
        y += 40;

        Row("claim-label-side");
        page.DropDown(ClaimLabelWidth, y, half, Sides, Sides.Select(side => Text($"claim-side-{side}")).ToArray(), growSide, side => growSide = side, "side");
        const double small = (half - 3 * 4) / 4;
        double x = ClaimLabelWidth + half + gap;
        foreach (int step in new[] { -5, -1, 1, 5 })
        {
            page.Button(x, y - 1, small, step > 0 ? $"+{step}" : $"−{-step}", () => SendClaim(GuildAction.ClaimGrow, growSide, step));
            x += small + 4;
        }
        y += 40;

        if (Draft.IsNew)
        {
            Row("claim-label-name");
            page.Input(ClaimLabelWidth, y, whole, claimName, onTyped: text => claimName = text, key: "claim", placeholder: Text("claim-name"));
            y += 40;
            Row("claim-label-share");
            page.DropDown(ClaimLabelWidth, y, whole, NewClaimChoices.Select(choice => ((int)choice).ToString()).ToArray(), [Text("claim-only-you"), Text("claim-share-use"), Text("claim-share-build")],
                ((int)newClaimRights).ToString(), value => newClaimRights = (ClaimRights)int.Parse(value), "claim-share");
            y += 40;
        }

        page.ChangingText(0, y + 2, Width, 42, "", key: "draft-size");
        page.ChangingText(0, y + 46, Width, 42, "", UiLook.Current.Text.WithColor(GuiStyle.ErrorTextColor), "draft-problem");
        y += 92;
        ColumnButton(page, 0, y, Text("guild-cancel"), () => Send(GuildAction.ClaimCancel, ""));
        ColumnButton(page, 2, y, Text(Draft.IsNew ? "claim-save" : "claim-save-extend"), () => SendClaim(GuildAction.ClaimSave, claimName, (int)newClaimRights), "claim-save", UiButtonKind.Primary);
    }

    private void UpdateDraft()
    {
        var draft = Draft!;
        string size = Text("claim-nocorners");
        if (draft.Area is [var x1, var y1, var z1, var x2, var y2, var z2])
            size = Text("claim-size", x2 - x1, z2 - z1, y2 - y1, ClaimRules.Grouped((long)(x2 - x1) * (y2 - y1) * (z2 - z1)));
        Page!.Get<GuiElementDynamicText>("draft-size")!.SetNewText($"{size}\n{Text("claim-freevolume", ClaimRules.Grouped(draft.FreeVolume))}");
        Page!.Get<GuiElementDynamicText>("draft-problem")!.SetNewText(draft.Problem);
        Page!.Get<UiButton>("claim-save")!.Enabled = draft.Area.Length > 0 && draft.Problem == "";
    }

    private void SendClaim(GuildAction action, string name = "", int value = 0, string receiver = "")
    {
        send(new GuildRequest { Action = action, GroupId = state.SelectedId, Name = name, Value = value, Receiver = receiver });
    }
}
