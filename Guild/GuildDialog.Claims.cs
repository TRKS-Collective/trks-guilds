using System;
using System.Collections.Generic;
using System.Linq;
using TrksCore.Api;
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

    private void AddClaimsTab(GuiComposer composer, double y)
    {
        if (Draft != null) AddDraft(composer, y);
        else if (OpenClaim is { } claim) AddClaimRights(composer, y, claim);
        else AddListTab(composer, y);
    }

    private void UpdateClaims()
    {
        if (Draft != null) UpdateDraft();
        else if (OpenClaim is { } claim) UpdateClaimRights(claim);
    }

    // ---- The list ----

    private void AddClaimButtons(GuiComposer composer, double y)
    {
        composer
            .AddSmallButton(Text("claim-rights"), OnOpenRights, Column(0, y), key: "claim-rights")
            .AddSmallButton(Text("claim-extend"), () => SendForClaim(GuildAction.ClaimExtend), Column(1, y), key: "claim-extend")
            .AddSmallButton(Text("claim-show"), () => SendForClaim(GuildAction.ShowClaim), Column(2, y), key: "claim-show")
            .AddSmallButton(Text("claim-new"), () => Send(GuildAction.ClaimNew, ""), Column(0, y + 38), key: "claim-new")
            .AddSmallButton(Text("claim-free"), OnFreeClaim, Column(2, y + 38), key: "claim-free");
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

    private bool SendForClaim(GuildAction action) => SelectedClaim is not { } claim || Send(action, claim.Key);

    private bool OnFreeClaim()
    {
        if (SelectedClaim is { } claim && IsSure("claim " + claim.Key, "claim-free-sure", ClaimLabel(claim))) Send(GuildAction.ClaimFree, claim.Key);
        return true;
    }

    private bool OnOpenRights()
    {
        if (SelectedClaim is not { Owner: "" } claim) return true;
        openClaim = claim.Key;
        claimName = claim.Name;
        claimPlayer = asking = "";
        claimReceiver = ClaimReceiver.ForGuild(state.SelectedId).ToString();
        Compose();
        return true;
    }

    // ---- The rights on one claim ----

    private void AddClaimRights(GuiComposer composer, double y, ClaimInfo claim)
    {
        var font = CairoFont.WhiteSmallText();
        const double inputWidth = Width - ClaimLabelWidth - ButtonWidth - 14;
        void Row(string label) => composer.AddStaticText(Text(label), font, ElementBounds.Fixed(0, y + 6, ClaimLabelWidth - 10, 24));

        Row("claim-label-name");
        composer
            .AddTextInput(ElementBounds.Fixed(ClaimLabelWidth, y, inputWidth, 30), text => claimName = text, CairoFont.WhiteSmallishText(), "claim")
            .AddSmallButton(Text("guild-rename"), () => SendClaim(GuildAction.ClaimRename, openClaim, receiver: claimName), ElementBounds.Fixed(Width - ButtonWidth, y, ButtonWidth, 30));
        y += 38;

        Row("claim-label-who");
        var receivers = Receivers(claim);
        if (!receivers.Contains(claimReceiver)) claimReceiver = receivers[0];
        composer.AddDropDown(receivers.ToArray(), receivers.Select(receiver => ReceiverName(receiver, claim)).ToArray(), receivers.IndexOf(claimReceiver), (receiver, _) => OnReceiver(receiver), ElementBounds.Fixed(ClaimLabelWidth, y, Width - ClaimLabelWidth, 30), "claim-receiver");
        y += 40;

        // Building for everybody is not possible, the game does not know that.
        foreach (var right in RightsFor(claimReceiver))
        {
            composer
                .AddSwitch(on => OnClaimRight(right, on), ElementBounds.Fixed(ClaimLabelWidth, y, 24, 24), ClaimRightKey(right), 24)
                .AddStaticText(Text(ClaimRightKey(right)), font, ElementBounds.Fixed(ClaimLabelWidth + 36, y - 1, Width - ClaimLabelWidth - 36, 20))
                .AddStaticText(Text(ClaimRightKey(right) + "-hint"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(ClaimLabelWidth + 36, y + 17, Width - ClaimLabelWidth - 36, 18));
            y += 39;
        }
        y += 4;

        Row("claim-label-player");
        composer
            .AddTextInput(ElementBounds.Fixed(ClaimLabelWidth, y, inputWidth, 30), text => claimPlayer = text, CairoFont.WhiteSmallishText(), "claim-player")
            .AddSmallButton(Text("claim-add-player"), () => SendClaim(GuildAction.ShareClaimWithPlayer, openClaim, (int)ClaimRights.Use, claimPlayer), ElementBounds.Fixed(Width - ButtonWidth, y, ButtonWidth, 30));
        y += 38;

        composer
            .AddDynamicText("", CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, Width - ButtonWidth - 14, 52), "claim-summary")
            .AddSmallButton(Text("claim-back"), OnCloseRights, ElementBounds.Fixed(Width - ButtonWidth, y + 4, ButtonWidth, 30));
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
            var toggle = SingleComposer.GetSwitch(ClaimRightKey(right));
            toggle.SetValue(rights.HasFlag(right));
            toggle.Enabled = state.Claims!.MayClaim;
        }
        string summary = claim.Grants.Count == 0 ? Text("claim-only-you")
            : string.Join("; ", claim.Grants.Select(grant => Text("claim-summary-entry", ReceiverName(grant.Receiver, claim), RightNames(grant.Rights))));
        SingleComposer.GetDynamicText("claim-summary").SetNewText(Text("claim-summary", summary));
    }

    private void OnReceiver(string receiver)
    {
        bool hadBuild = claimReceiver != ClaimReceiver.EveryoneKind;
        claimReceiver = receiver;
        if (hadBuild != (receiver != ClaimReceiver.EveryoneKind)) Compose();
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

    private bool OnCloseRights()
    {
        string key = openClaim;
        openClaim = "";
        Compose();
        Reselect(key);
        return true;
    }

    // ---- Finishing an area. The corners were marked in the world, see ClaimMarking. ----

    private void AddDraft(GuiComposer composer, double y)
    {
        var font = CairoFont.WhiteSmallText();
        const double gap = 8, half = (Width - ClaimLabelWidth - gap) / 2;
        void Row(string label) => composer.AddStaticText(Text(label), font, ElementBounds.Fixed(0, y + 6, ClaimLabelWidth - 10, 24));
        ElementBounds Part(int column) => ElementBounds.Fixed(ClaimLabelWidth + column * (half + gap), y, half, 30);
        ElementBounds Whole() => ElementBounds.Fixed(ClaimLabelWidth, y, Width - ClaimLabelWidth, 30);

        composer.AddStaticText(Draft!.IsNew ? Text("claim-help") : Text("claim-help-extend", Draft.Name == "" ? Text("claim-unnamed") : Draft.Name), font, ElementBounds.Fixed(0, y, Width, 44));
        y += 52;

        Row("claim-label-area");
        composer
            .AddSmallButton(Text("claim-mark"), () => SendClaim(GuildAction.ClaimMark), Part(0))
            .AddSmallButton(Text("claim-around"), () => SendClaim(GuildAction.ClaimAround), Part(1));
        y += 40;

        Row("claim-label-height");
        var heights = Enum.GetValues<ClaimHeight>();
        composer.AddDropDown(heights.Select(height => ((int)height).ToString()).ToArray(),
            heights.Select(height => Text(height == ClaimHeight.Automatic && !Draft.IsNew ? "claim-height-same" : "claim-height-" + height.ToString().ToLowerInvariant())).ToArray(),
            Array.IndexOf(heights, Draft.Height), (value, _) => SendClaim(GuildAction.ClaimHeight, value: int.Parse(value)), Whole(), "claim-height");
        y += 40;

        Row("claim-label-side");
        composer.AddDropDown(Sides, Sides.Select(side => Text($"claim-side-{side}")).ToArray(), Array.IndexOf(Sides, growSide), (side, _) => growSide = side, Part(0), "side");
        const double small = (half - 3 * 4) / 4;
        double x = ClaimLabelWidth + half + gap;
        foreach (int step in new[] { -5, -1, 1, 5 })
        {
            composer.AddSmallButton(step > 0 ? $"+{step}" : $"−{-step}", () => SendClaim(GuildAction.ClaimGrow, growSide, step), ElementBounds.Fixed(x, y, small, 30));
            x += small + 4;
        }
        y += 40;

        if (Draft.IsNew)
        {
            Row("claim-label-name");
            composer.AddTextInput(Whole(), text => claimName = text, CairoFont.WhiteSmallishText(), "claim");
            y += 40;
            Row("claim-label-share");
            composer.AddDropDown(NewClaimChoices.Select(choice => ((int)choice).ToString()).ToArray(), [Text("claim-only-you"), Text("claim-share-use"), Text("claim-share-build")],
                Array.IndexOf(NewClaimChoices, newClaimRights), (value, _) => newClaimRights = (ClaimRights)int.Parse(value), Whole(), "claim-share");
            y += 40;
        }

        composer
            .AddDynamicText("", font, ElementBounds.Fixed(0, y + 6, Width, 44), "draft-size")
            .AddDynamicText("", font.Clone().WithColor(GuiStyle.ErrorTextColor), ElementBounds.Fixed(0, y + 52, Width, 44), "draft-problem");
        y += 104;
        composer
            .AddSmallButton(Text("guild-cancel"), () => Send(GuildAction.ClaimCancel, ""), Column(0, y))
            .AddSmallButton(Text(Draft.IsNew ? "claim-save" : "claim-save-extend"), () => SendClaim(GuildAction.ClaimSave, claimName, (int)newClaimRights), Column(2, y), key: "claim-save");
    }

    private void UpdateDraft()
    {
        var draft = Draft!;
        string size = Text("claim-nocorners");
        if (draft.Area is [var x1, var y1, var z1, var x2, var y2, var z2])
            size = Text("claim-size", x2 - x1, z2 - z1, y2 - y1, ClaimRules.Grouped((long)(x2 - x1) * (y2 - y1) * (z2 - z1)));
        SingleComposer.GetDynamicText("draft-size").SetNewText($"{size}\n{Text("claim-freevolume", ClaimRules.Grouped(draft.FreeVolume))}");
        SingleComposer.GetDynamicText("draft-problem").SetNewText(draft.Problem);
        SingleComposer.GetButton("claim-save").Enabled = draft.Area.Length > 0 && draft.Problem == "";
    }

    private bool SendClaim(GuildAction action, string name = "", int value = 0, string receiver = "")
    {
        send(new GuildRequest { Action = action, GroupId = state.SelectedId, Name = name, Value = value, Receiver = receiver });
        return true;
    }
}
