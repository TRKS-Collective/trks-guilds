using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrksCore.Api;
using TrksGuilds.Claims;
using Vintagestory.API.Client;

namespace TrksGuilds.Guild;

/// <summary>The tab for claims: a list to share them, and a second view to mark the area of one.</summary>
public partial class GuildDialog
{
    private static readonly string[] Sides = ["north", "east", "south", "west", "up", "down"];
    private static readonly ClaimAccess[] ShareChoices = [ClaimAccess.None, ClaimAccess.Use, ClaimAccess.Build];

    /// <summary>The guild the buttons share with: the own one or an ally. 0 for the own one.</summary>
    private int claimTarget;
    private string claimName = "";
    private string growSide = Sides[0];
    private ClaimAccess newClaimAccess = ClaimAccess.Build;

    private ClaimDraft? Draft => state.Claims?.Draft;

    private int ClaimTarget => state.Allies.Exists(ally => ally.Id == claimTarget && ally.Status == AllyStatus.Allied) ? claimTarget : state.SelectedId;

    /// <summary>Only the own claims can be changed.</summary>
    private ClaimInfo? SelectedClaim => tab == Tab.Claims ? state.Claims?.List.Find(claim => claim.Key.Equals(List?.Selected?.Value)) : null;

    /// <summary>The player started or finished marking a claim, so the name in the text field is about something else.</summary>
    private void TakeOverDraft(ClaimDraft? old)
    {
        if (old == null != (Draft == null)) claimName = Draft?.Name ?? "";
    }

    // ---- The list ----

    private void AddClaimFilters(GuiComposer composer, double y)
    {
        const double half = (Width - 14) / 2;
        var allies = state.Allies.Where(ally => ally.Status == AllyStatus.Allied).ToList();
        int[] ids = [state.SelectedId, .. allies.Select(ally => ally.Id)];
        string[] names = [Text("claim-for", Group!.Name), .. allies.Select(ally => Text("claim-for-ally", ally.Name))];
        composer
            .AddTextInput(ElementBounds.Fixed(0, y, half, 30), OnSearch, CairoFont.WhiteSmallishText(), "search")
            .AddDropDown(ids.Select(id => id.ToString()).ToArray(), names, Array.IndexOf(ids, ClaimTarget), (id, _) => OnClaimTarget(int.Parse(id)), ElementBounds.Fixed(Width - half, y, half, 30), "claim-target");
    }

    private void AddClaimButtons(GuiComposer composer, double y)
    {
        composer
            .AddSmallButton(Text("claim-none"), () => ShareClaim(ClaimAccess.None), Column(0, y), key: "claim-none")
            .AddSmallButton(Text("claim-use"), () => ShareClaim(ClaimAccess.Use), Column(1, y), key: "claim-use")
            .AddSmallButton(Text("claim-build"), () => ShareClaim(ClaimAccess.Build), Column(2, y), key: "claim-build");

        const double quarter = (Width - 3 * 8) / 4;
        ElementBounds Quarter(int column) => ElementBounds.Fixed(column * (quarter + 8), y + 38, quarter, 30);
        composer
            .AddSmallButton(Text("claim-new"), () => Send(GuildAction.ClaimNew, ""), Quarter(0), key: "claim-new")
            .AddSmallButton(Text("claim-edit"), () => SendForClaim(GuildAction.ClaimEdit), Quarter(1), key: "claim-edit")
            .AddSmallButton(Text("claim-show"), () => SendForClaim(GuildAction.ShowClaim), Quarter(2), key: "claim-show")
            .AddSmallButton(Text("claim-free"), OnFreeClaim, Quarter(3), key: "claim-free");
    }

    /// <summary>The own claims with what the chosen guild may do there. Claims of others only belong to the view for the own guild.</summary>
    private IEnumerable<ListRow> ClaimRows()
        => state.Claims!.List
            .Where(claim => claim.Owner == "" || ClaimTarget == state.SelectedId)
            .Select(claim => new ListRow(claim.Key, ClaimLabel(claim), Text("claim-is-" + claim.Access.GetValueOrDefault(ClaimTarget).ToString().ToLowerInvariant())));

    private static string ClaimLabel(ClaimInfo claim)
    {
        string name = claim.Name == "" ? Text("claim-unnamed") : claim.Name;
        return claim.Owner == "" ? $"{claim.Number}: {name}" : Text("claim-of", name, claim.Owner);
    }

    private void UpdateClaimButtons(Action<string, bool> enable)
    {
        bool mayClaim = state.Claims!.MayClaim;
        bool isOwn = SelectedClaim is { Owner: "" } && mayClaim;
        var access = SelectedClaim?.Access.GetValueOrDefault(ClaimTarget);
        enable("claim-new", mayClaim);
        enable("claim-edit", isOwn);
        enable("claim-free", isOwn);
        enable("claim-show", SelectedClaim != null);
        enable("claim-none", isOwn && access != ClaimAccess.None);
        enable("claim-use", isOwn && access != ClaimAccess.Use);
        enable("claim-build", isOwn && access != ClaimAccess.Build);
    }

    private void OnClaimTarget(int guild)
    {
        claimTarget = guild;
        asking = "";
        UpdateRows();
    }

    private bool ShareClaim(ClaimAccess access)
    {
        if (SelectedClaim is { } claim) send(new GuildRequest { Action = GuildAction.ShareClaim, GroupId = state.SelectedId, TargetId = ClaimTarget, Name = claim.Key, Value = (int)access });
        return true;
    }

    private bool SendForClaim(GuildAction action) => SelectedClaim is not { } claim || Send(action, claim.Key);

    private bool OnFreeClaim()
    {
        if (SelectedClaim is { } claim && IsSure("claim " + claim.Key, "claim-free-sure", ClaimLabel(claim))) Send(GuildAction.ClaimFree, claim.Key);
        return true;
    }

    // ---- Marking an area. The player walks to the corners, the window can be closed in between. ----

    private void AddDraft(GuiComposer composer, double y)
    {
        var font = CairoFont.WhiteSmallText();
        const double left = 130, gap = 8, third = (Width - left - 2 * gap) / 3;
        void Step(string label) => composer.AddStaticText(Text(label), font, ElementBounds.Fixed(0, y + 6, left - 10, 24));
        ElementBounds Part(int column) => ElementBounds.Fixed(left + column * (third + gap), y, third, 30);

        composer.AddStaticText(Text(Draft!.IsNew ? "claim-help" : "claim-help-edit"), font, ElementBounds.Fixed(0, y, Width, 66));
        y += 76;
        Step("claim-step-area");
        composer
            .AddSmallButton(Text("claim-corner1"), () => SendValue(GuildAction.ClaimCorner, 1), Part(0))
            .AddSmallButton(Text("claim-corner2"), () => SendValue(GuildAction.ClaimCorner, 2), Part(1))
            .AddSmallButton(Text("claim-around"), () => SendValue(GuildAction.ClaimAround), Part(2));
        y += 42;

        Step("claim-step-size");
        composer.AddDropDown(Sides, Sides.Select(side => Text($"claim-side-{side}")).ToArray(), Array.IndexOf(Sides, growSide), (side, _) => growSide = side, Part(0), "side");
        const double small = (third - 3 * 4) / 4;
        double x = left + third + gap;
        foreach (int step in new[] { -5, -1, 1, 5 })
        {
            composer.AddSmallButton(step > 0 ? $"+{step}" : $"−{-step}", () => Grow(step), ElementBounds.Fixed(x, y, small, 30));
            x += small + 4;
        }
        composer.AddSmallButton(Text("claim-height"), () => SendValue(GuildAction.ClaimHeight), Part(2));
        y += 42;

        Step("claim-step-name");
        composer.AddTextInput(ElementBounds.Fixed(left, y, Draft.IsNew ? 2 * third + gap : Width - left, 30), text => claimName = text, CairoFont.WhiteSmallishText(), "claim");
        if (Draft.IsNew)
        {
            composer.AddDropDown(ShareChoices.Select(choice => ((int)choice).ToString()).ToArray(), [Text("claim-share-none"), Text("claim-share-use"), Text("claim-share-build")],
                Array.IndexOf(ShareChoices, newClaimAccess), (value, _) => newClaimAccess = (ClaimAccess)int.Parse(value), Part(2), "claim-share");
        }
        y += 48;

        composer.AddDynamicText("", font, ElementBounds.Fixed(0, y, Width, 66), "draft");
        y += 78;
        composer
            .AddSmallButton(Text("guild-cancel"), () => Send(GuildAction.ClaimCancel, ""), Column(0, y))
            .AddSmallButton(Text("claim-save"), () => SendValue(GuildAction.ClaimSave, (int)newClaimAccess, claimName), Column(2, y), key: "claim-save");
    }

    private void UpdateDraft()
    {
        var draft = Draft!;
        long volume = (long)draft.SizeX * draft.SizeY * draft.SizeZ;
        string size = volume > 0 ? Text("claim-size", draft.SizeX, draft.SizeZ, draft.SizeY, Grouped(volume))
            : draft.HasCorner1 ? Text("claim-need2")
            : draft.HasCorner2 ? Text("claim-need1")
            : Text("claim-needboth");

        var info = SingleComposer.GetDynamicText("draft");
        info.Font.Color = volume > draft.FreeVolume ? GuiStyle.ErrorTextColor : GuiStyle.DialogDefaultTextColor;
        info.SetNewText($"{size}\n{Text("claim-freevolume", Grouped(draft.FreeVolume))}", forceRedraw: true);

        // Without any corner only the name of an existing claim changes.
        SingleComposer.GetButton("claim-save").Enabled = volume > 0 || (!draft.IsNew && !draft.HasCorner1 && !draft.HasCorner2);
    }

    /// <summary>Such as "262 144". A comma or a point would mean something else in some languages.</summary>
    private static string Grouped(long number) => number.ToString("N0", new NumberFormatInfo { NumberGroupSeparator = "\u00a0" });

    private bool Grow(int blocks) => SendValue(GuildAction.ClaimGrow, blocks, growSide);

    private bool SendValue(GuildAction action, int value = 0, string name = "")
    {
        send(new GuildRequest { Action = action, GroupId = state.SelectedId, Name = name, Value = value });
        return true;
    }
}
