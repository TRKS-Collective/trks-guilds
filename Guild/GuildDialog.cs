using System;
using System.Collections.Generic;
using System.Linq;
using TrksCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace TrksGuilds.Guild;

/// <summary>The guild window. It only shows what the server sends and sends back what the player clicks.</summary>
public partial class GuildDialog : GuiDialog
{
    private const double Width = 700;
    private const double ListHeight = RowList.RowHeight * 9;
    private const double BodyHeight = 38 + ListHeight + 10 + 30 + 8 + 30 + 14;
    private const double ButtonWidth = 156;
    private const double Third = (Width - 16) / 3;

    private enum Tab
    {
        Members,
        Invitations,
        Homes,
        Allies,
        Ranks,
        Claims,
        Manage
    }

    private readonly GuildHud hud;
    private readonly Action<GuildRequest> send;
    private readonly Action adjustHud;
    private GuildState state = new();
    private Tab tab;

    // What the player typed. It has to survive when the window is built again.
    private string search = "";
    private string newName = "";
    private string createName = "";
    private string allyName = "";
    private string homeName = "";
    private string rankName = "";

    /// <summary>The button that waits for a second click, together with what it is about. Empty if there is none.</summary>
    private string asking = "";

    public GuildDialog(ICoreClientAPI capi, GuildHud hud, Action<GuildRequest> send, Action adjustHud) : base(capi)
    {
        this.hud = hud;
        this.send = send;
        this.adjustHud = adjustHud;
    }

    public override string ToggleKeyCombinationCode => null!; // GuildClient handles the key, because the server has to answer first.

    public override bool PrefersUngrabbedMouse => true;

    private GuildGroup? Group => state.Groups.Find(group => group.Id == state.SelectedId);

    private bool IsGuild => Group?.IsGuild == true;

    private bool IsMember => IsGuild && !Group!.IsGuest;

    private bool IsGroupOwner => Group is { IsGuild: false, IsLeader: true };

    private bool CanInvite => IsGuild ? May(GuildRights.Invite) : Group?.Level is EnumPlayerGroupMemberShip.Op or EnumPlayerGroupMemberShip.Owner;

    private bool CanFound => state.JoinBlock == "";

    private RowList? List => SingleComposer.GetElement("list") as RowList;

    private GuildMember? SelectedMember => tab == Tab.Members ? state.Members.Find(member => member.Name.Equals(List?.Selected?.Value)) : null;

    private GuildHome? SelectedHome => tab == Tab.Homes ? state.Homes.Find(home => (home.GuildId, home.Name).Equals(List?.Selected?.Value)) : null;

    private GuildAlly? SelectedAlly => tab == Tab.Allies ? state.Allies.Find(ally => ally.Id.Equals(List?.Selected?.Value)) : null;

    private GuildRankInfo? SelectedRank => tab == Tab.Ranks ? state.Ranks.Find(rank => rank.Id.Equals(List?.Selected?.Value)) : null;

    private bool May(GuildRights right) => Group?.Rights.HasFlag(right) == true;

    /// <summary>Opens the window or updates it if it is already open.</summary>
    public void Show(GuildState newState)
    {
        var old = state;
        state = newState;

        if (!IsOpened())
        {
            // Whoever is marking a claim closes the window to walk to the next corner.
            tab = Draft != null ? Tab.Claims : Group != null ? Tab.Members : state.Invites.Count > 0 ? Tab.Invitations : Tab.Manage;
            search = newName = createName = allyName = homeName = rankName = asking = "";
            openClaim = claimPlayer = "";
            if (Draft == null) claimName = "";
            Compose();
            TryOpen();
            return;
        }

        if (HasSameLayout(old, newState))
        {
            UpdateRows();
            return;
        }

        if (old.Claims?.Draft != null && Draft == null) claimName = "";

        // The question was about the old group or the old rank.
        asking = "";

        // After joining or founding a guild the members are the interesting part.
        if (old.SelectedId != newState.SelectedId)
        {
            newName = createName = allyName = homeName = rankName = "";
            tab = Group != null ? Tab.Members : tab;
        }
        if (!VisibleTabs().Contains(tab)) tab = VisibleTabs()[0];

        string status = SingleComposer.GetDynamicText("status").GetText();
        var color = SingleComposer.GetDynamicText("status").Font.Color;
        object? selected = List?.Selected?.Value;
        Compose();
        if (selected != null) Reselect(selected);
        ShowStatus(status, color);
    }

    public void ShowReply(GuildReply reply)
    {
        if (!IsOpened()) return;
        ShowStatus(reply.Text, reply.Success ? GuiStyle.SuccessTextColor : GuiStyle.ErrorTextColor);
        if (!reply.Success) UpdateRows(); // The switches already moved.
    }

    public override void OnGuiClosed()
    {
        base.OnGuiClosed();
        send(new GuildRequest { Action = GuildAction.Close });
    }

    private static string Text(string key, params object[] args) => GuildClient.Text(key, args);

    /// <summary>Whether it is enough to fill the lists again. Building the window anew would interrupt the player.</summary>
    private static bool HasSameLayout(GuildState a, GuildState b)
    {
        static object Layout(GuildState state) => (state.SelectedId, state.Invites.Count, state.MaxHomes, state.AlliesUseHomes, state.NoticesOn, state.JoinBlock == "", state.Allies.Count, ClaimLayout(state));
        return Layout(a).Equals(Layout(b))
            && a.Groups.Select(group => (group.Id, group.Name, group.IsGuild, group.IsGuest, group.IsLeader, group.Rights, group.Level, group.Color)).SequenceEqual(b.Groups.Select(group => (group.Id, group.Name, group.IsGuild, group.IsGuest, group.IsLeader, group.Rights, group.Level, group.Color)))
            && a.Allies.Select(ally => (ally.Id, ally.Status)).SequenceEqual(b.Allies.Select(ally => (ally.Id, ally.Status)))
            && a.Ranks.Select(rank => (rank.Id, rank.Name, rank.IsBelow)).SequenceEqual(b.Ranks.Select(rank => (rank.Id, rank.Name, rank.IsBelow)));
    }

    private List<Tab> VisibleTabs()
    {
        var tabs = new List<Tab>();
        if (Group != null) tabs.Add(Tab.Members);
        tabs.Add(Tab.Invitations);
        if (IsMember && state.MaxHomes > 0) tabs.Add(Tab.Homes);
        if (IsMember) tabs.AddRange([Tab.Allies, Tab.Ranks]);
        if (state.Claims?.IsOn == true) tabs.Add(Tab.Claims);
        tabs.Add(Tab.Manage);
        return tabs;
    }

    // ---- Building the window ----

    private void Compose()
    {
        var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
        background.BothSizing = ElementSizing.FitToChildren;
        var window = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);

        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("trksguilds", window)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(Text("guild-title"), () => TryClose())
            .BeginChildElements(background);

        double y = GuiStyle.TitleBarHeight + 8;
        if (state.Groups.Count > 0)
        {
            string[] ids = state.Groups.Select(group => group.Id.ToString()).ToArray();
            string[] names = state.Groups.Select(group => group.IsGuild ? group.Name : Text("guild-only-group", group.Name)).ToArray();
            composer.AddDropDown(ids, names, Array.IndexOf(ids, state.SelectedId.ToString()), (id, _) => OnGroup(id), ElementBounds.Fixed(0, y, Width, 30), "group");
            y += 42;
        }

        var tabs = VisibleTabs();
        var tabItems = tabs.Select(item => new GuiTab { DataInt = (int)item, Name = TabName(item) }).ToArray();
        var tabFont = CairoFont.WhiteSmallText();
        composer.AddHorizontalTabs(tabItems, ElementBounds.Fixed(0, y, Width, 26), OnTab, tabFont, tabFont.Clone().WithColor(GuiStyle.ActiveButtonTextColor), "tabs");
        y += 36;

        if (tab == Tab.Manage) AddManageTab(composer, y);
        else if (tab == Tab.Ranks) AddRanksTab(composer, y);
        else if (tab == Tab.Claims) AddClaimsTab(composer, y);
        else AddListTab(composer, y);
        y += BodyHeight;

        composer.AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, Width, 42), "status");
        SingleComposer = composer.EndChildElements().Compose(focusFirstElement: false);
        SingleComposer.GetHorizontalTabs("tabs").SetValue(tabs.IndexOf(tab), callhandler: false);

        FillInput("create", createName, "guild-name-hint");
        FillInput("rename", newName, "guild-name-hint");
        FillInput("home", homeName, "guild-home-name");
        FillInput("ally", allyName, "guild-ally-name");
        FillInput("rank", rankName, "guild-rank-name");
        FillInput("claim", claimName, "claim-name");
        FillInput("claim-player", claimPlayer, "claim-player-name");
        FillInput("search", search, tab == Tab.Invitations && CanInvite ? "guild-search-online" : "guild-search");
        if (tab == Tab.Ranks) List!.SetRows(RankRows());
        if (tab == Tab.Ranks) List!.Select(Math.Min(1, state.Ranks.Count - 1));
        SetSwitch("hud", hud.Visible);
        SetSwitch("notices", state.NoticesOn);
        SetSwitch("home-allies", state.AlliesUseHomes);
        if (tab == Tab.Manage && Group != null && May(GuildRights.Appearance)) SingleComposer.ColorListPickerSetValue("color", Group.Color); // Marks none if it is an own colour.

        UpdateRows();
        if (tab == Tab.Homes && state.Homes.Count == 0) ShowStatus(Text(May(GuildRights.UseHomes) ? "guild-home-none" : "guild-home-maynotuse"), GuiStyle.DialogDefaultTextColor);
        else if (tab == Tab.Allies && state.Allies.Count == 0) ShowStatus(Text("guild-ally-empty"), GuiStyle.DialogDefaultTextColor);
        else if (tab == Tab.Claims && !state.Claims!.MayClaim) ShowStatus(Text("claim-notallowed"), GuiStyle.DialogDefaultTextColor);
        else if (tab == Tab.Claims && Draft == null && state.Claims!.List.Count == 0) ShowStatus(Text("claim-empty"), GuiStyle.DialogDefaultTextColor);
        else if (tab == Tab.Members && Group?.IsGuest == true) ShowStatus(Text("guild-guest-hint"), GuiStyle.DialogDefaultTextColor);
    }

    private void FillInput(string key, string value, string placeholder)
    {
        if (SingleComposer.GetTextInput(key) is not { } input) return;
        input.SetPlaceHolderText(Text(placeholder));
        input.SetValue(value);
    }

    private void SetSwitch(string key, bool on) => SingleComposer.GetSwitch(key)?.SetValue(on);

    private string TabName(Tab item) => item switch
    {
        Tab.Members => Text("guild-tab-members"),
        Tab.Invitations => Counted("guild-tab-invitations", state.Invites.Count),
        Tab.Homes => Text("guild-tab-homes"),
        Tab.Allies => Counted("guild-tab-allies", state.Allies.Count(ally => ally.Status == AllyStatus.TheyAsked)),
        Tab.Ranks => Text("guild-tab-ranks"),
        Tab.Claims => Text("guild-tab-claims"),
        _ => Text("guild-tab-manage")
    };

    private static string Counted(string key, int count) => count == 0 ? Text(key) : $"{Text(key)} ({count})";

    private static ElementBounds Column(int column, double y) => ElementBounds.Fixed(column * (Third + 8), y, Third, 30);

    private void AddListTab(GuiComposer composer, double y)
    {
        void AddInputRow(bool allowed, string key, Action<string> onChanged, string button, ActionConsumable onClick, string notAllowed)
        {
            if (!allowed)
            {
                composer.AddStaticText(Text(notAllowed), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y + 4, Width, 24));
                return;
            }
            composer
                .AddTextInput(ElementBounds.Fixed(0, y, Width - ButtonWidth - 14, 30), onChanged, CairoFont.WhiteSmallishText(), key)
                .AddSmallButton(Text(button), onClick, ElementBounds.Fixed(Width - ButtonWidth, y, ButtonWidth, 30));
        }

        if (tab == Tab.Allies) AddInputRow(May(GuildRights.Alliances), "ally", text => allyName = text, "guild-ally-ask", () => Send(GuildAction.AskAlly, allyName), "guild-ally-maynot");
        else if (tab == Tab.Homes) AddInputRow(May(GuildRights.SetHomes), "home", text => homeName = text, "guild-home-sethere", () => Send(GuildAction.SetHome, homeName), "guild-home-maynotset");
        else composer.AddTextInput(ElementBounds.Fixed(0, y, Width, 30), OnSearch, CairoFont.WhiteSmallishText(), "search");
        y += 38;

        AddList(composer, y, Width);
        y += ListHeight + 10;

        switch (tab)
        {
            case Tab.Members when IsGuild:
                var ranks = state.Ranks.Where(rank => rank.IsBelow).ToList();
                if (May(GuildRights.AssignRanks) && ranks.Count > 0)
                {
                    composer
                        .AddDropDown(ranks.Select(rank => rank.Id.ToString()).ToArray(), ranks.Select(rank => rank.Name).ToArray(), 0, (_, _) => { }, ElementBounds.Fixed(0, y, 2 * Third + 8, 30), "newrank")
                        .AddSmallButton(Text("guild-assign"), OnAssign, Column(2, y), key: "assign");
                }
                y += 38;
                if (IsMember && hud.IsAllowed) composer.AddSmallButton(Text(hud.Visible ? "guild-hud-hide" : "guild-hud-show"), OnToggleHud, Column(1, y));
                if (Group!.IsLeader) composer.AddSmallButton(Text("guild-handover"), OnHandOver, Column(0, y), key: "handover");
                if (May(GuildRights.Kick)) composer.AddSmallButton(Text("guild-kick"), () => SendForSelected(GuildAction.Kick), Column(2, y), key: "kick");
                break;
            case Tab.Members:
                if (IsGroupOwner)
                {
                    composer
                        .AddSmallButton(Text("guild-promote"), () => SendForSelected(GuildAction.Promote), Column(0, y), key: "promote")
                        .AddSmallButton(Text("guild-demote"), () => SendForSelected(GuildAction.Demote), Column(1, y), key: "demote");
                }
                if (CanInvite) composer.AddSmallButton(Text("guild-kick"), () => SendForSelected(GuildAction.Kick), Column(2, y), key: "kick");
                break;
            case Tab.Invitations:
                composer
                    .AddSmallButton(Text("guild-decline"), () => SendForInvitation(GuildAction.DeclineInvite), Column(0, y), key: "decline")
                    .AddSmallButton(Text("guild-accept"), () => SendForInvitation(GuildAction.AcceptInvite), Column(1, y), key: "accept");
                if (CanInvite) composer.AddSmallButton(Text("guild-invite"), () => SendForSelected(GuildAction.Invite), Column(2, y), key: "invite");
                AddJoinBlock(composer, y + 38);
                break;
            case Tab.Homes:
                if (May(GuildRights.SetHomes))
                {
                    composer.AddSmallButton(Text("guild-home-delete"), () => SelectedHome is not { } home || Send(GuildAction.DeleteHome, home.Name), Column(0, y), key: "home-delete");
                    AddSwitch(composer, 0, y + 40, "guild-home-allies-label", "home-allies", on => send(new GuildRequest { Action = GuildAction.SetHomesForAllies, GroupId = state.SelectedId, On = on }));
                }
                composer.AddSmallButton(Text("guild-home-go"), GoHome, Column(2, y), key: "home-go");
                break;
            case Tab.Claims:
                AddClaimButtons(composer, y);
                break;
            case Tab.Allies when May(GuildRights.Alliances):
                composer
                    .AddSmallButton(Text("guild-ally-end"), EndAlliance, Column(0, y), key: "ally-end")
                    .AddSmallButton(Text("guild-accept"), () => SelectedAlly is not { } ally || Send(GuildAction.AskAlly, ally.Name), Column(2, y), key: "ally-accept");
                break;
        }
    }

    private void AddList(GuiComposer composer, double y, double width)
    {
        var bounds = ElementBounds.Fixed(0, y, width - 26, ListHeight);
        composer
            .AddInset(bounds.FlatCopy(), 3)
            .AddInteractiveElement(new RowList(capi, bounds, OnSelected), "list")
            .AddVerticalScrollbar(offset => List!.ScrollOffset = offset, ElementBounds.Fixed(width - 20, y, 20, ListHeight), "scrollbar");
    }

    /// <summary>The ranks on the left, what the selected one allows on the right.</summary>
    private void AddRanksTab(GuiComposer composer, double y)
    {
        const double listWidth = 270;
        bool mayEdit = May(GuildRights.EditRanks);
        if (mayEdit)
        {
            composer
                .AddTextInput(ElementBounds.Fixed(0, y, Width - 2 * ButtonWidth - 22, 30), text => rankName = text, CairoFont.WhiteSmallishText(), "rank")
                .AddSmallButton(Text("guild-rank-add"), () => Send(GuildAction.AddRank, rankName), ElementBounds.Fixed(Width - 2 * ButtonWidth - 8, y, ButtonWidth, 30))
                .AddSmallButton(Text("guild-rename"), () => SendForRank(GuildAction.RenameRank), ElementBounds.Fixed(Width - ButtonWidth, y, ButtonWidth, 30), key: "rank-rename");
        }
        else composer.AddStaticText(Text("guild-rank-maynotedit"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y + 4, Width, 24));
        y += 38;

        AddList(composer, y, listWidth);
        double rightY = y + 6;
        foreach (var right in GuildRank.SingleRights)
        {
            AddSwitch(composer, listWidth + 16, rightY, RightLabel(right), RightKey(right), on => OnRight(right, on));
            rightY += 30;
        }
        y += ListHeight + 10;

        if (!mayEdit) return;
        composer
            .AddSmallButton(Text("guild-rank-up"), () => SendForRank(GuildAction.MoveRank, -1), Column(0, y), key: "rank-up")
            .AddSmallButton(Text("guild-rank-down"), () => SendForRank(GuildAction.MoveRank, 1), Column(1, y), key: "rank-down")
            .AddSmallButton(Text("guild-rank-delete"), OnDeleteRank, Column(2, y), key: "rank-delete")
            .AddStaticText(Text("guild-rank-hint"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y + 40, Width, 22));
    }

    private static string RightKey(GuildRights right) => "right-" + right.ToString().ToLowerInvariant();

    private static string RightLabel(GuildRights right) => "guild-" + RightKey(right);

    private static void AddSwitch(GuiComposer composer, double x, double y, string label, string key, Action<bool> onChanged)
        => composer
            .AddSwitch(onChanged, ElementBounds.Fixed(x, y, 24, 24), key, 24)
            .AddStaticText(Text(label), CairoFont.WhiteSmallText(), ElementBounds.Fixed(x + 36, y + 3, Width - x - 36, 22));

    private static void AddJoinBlock(GuiComposer composer, double y) => composer.AddDynamicText("", CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, Width, 36), "joinblock");

    private void AddManageTab(GuiComposer composer, double y)
    {
        var font = CairoFont.WhiteSmallText();
        void AddNameRow(string label, string button, string key, Action<string> onChanged, ActionConsumable onClick)
        {
            composer.AddStaticText(Text(label), font, ElementBounds.Fixed(0, y, Width, 22));
            y += 24;
            composer
                .AddTextInput(ElementBounds.Fixed(0, y, Width - ButtonWidth - 14, 30), onChanged, CairoFont.WhiteSmallishText(), key)
                .AddSmallButton(Text(button), onClick, ElementBounds.Fixed(Width - ButtonWidth, y, ButtonWidth, 30));
            y += 42;
        }
        void AddButtonRow(string text, string button, ActionConsumable onClick, bool withCancel = false)
        {
            composer
                .AddStaticText(text, font, ElementBounds.Fixed(0, y, Width - ButtonWidth - 14, 44))
                .AddSmallButton(button, onClick, ElementBounds.Fixed(Width - ButtonWidth, y, ButtonWidth, 30));
            if (withCancel) composer.AddSmallButton(Text("guild-cancel"), () => Ask(""), ElementBounds.Fixed(Width - ButtonWidth, y + 38, ButtonWidth, 30));
            y += 56;
        }

        AddSwitch(composer, 0, y, "guild-hud-label", "hud", on => hud.Visible = on);
        composer.AddSmallButton(Text("guild-hud-adjust"), OnAdjustHud, ElementBounds.Fixed(Width - ButtonWidth, y - 3, ButtonWidth, 30));
        AddSwitch(composer, 0, y + 30, "guild-notices-label", "notices", on => send(new GuildRequest { Action = GuildAction.SetNotices, On = on }));
        y += 66;

        // While the guild still has a question open, its answer is all that counts.
        if (CanFound && asking == "") AddNameRow("guild-create-label", "guild-create", "create", text => createName = text, () => Send(GuildAction.Found, createName));
        else if (asking == "")
        {
            AddJoinBlock(composer, y);
            y += 40;
        }
        if (Group == null) return;

        if (asking == "" && (IsGroupOwner || May(GuildRights.Appearance)))
            AddNameRow(IsGuild ? "guild-rename-label" : "guild-grouprename-label", "guild-rename", "rename", text => newName = text, () => Send(GuildAction.Rename, newName));
        if (May(GuildRights.Appearance))
        {
            composer
                .AddStaticText(Text("guild-color-label"), font, ElementBounds.Fixed(0, y + 2, 200, 22))
                .AddStaticCustomDraw(ElementBounds.Fixed(210, y, 48, 24), DrawColor)
                .AddColorListPicker(GuildColors.ForPicker(), OnColor, ElementBounds.Fixed(274, y, 24, 24), (int)(Width - ButtonWidth - 14 - 274), "color")
                .AddSmallButton(Text("guild-color-own"), OnOwnColor, ElementBounds.Fixed(Width - ButtonWidth, y - 3, ButtonWidth, 30));
            y += 38;
        }
        if (asking == "" && IsGroupOwner && CanFound) AddButtonRow(Text("guild-convert-label", Group.Name), Text("guild-convert"), () => Send(GuildAction.Convert, ""));
        if (asking == "" && Group.IsGuest && CanFound) AddButtonRow(Text("guild-guest-hint"), Text("guild-join"), () => Send(GuildAction.Join, ""));

        // Without a leader nobody could manage the group any more, so leaders can only disband it here.
        string action = Group.IsLeader ? "disband" : "leave";
        bool isSure = asking == action;
        AddButtonRow(Text(isSure ? $"guild-{action}-sure" : $"guild-{action}-label", Group.Name), Text($"guild-{action}"),
            () => isSure ? Send(Group.IsLeader ? GuildAction.Disband : GuildAction.Leave, "") : Ask(action), withCancel: isSure);
    }

    private bool Ask(string action)
    {
        asking = action;
        Compose();
        return true;
    }

    // ---- Filling it ----

    private void UpdateRows()
    {
        if (SingleComposer.GetDynamicText("joinblock") is { } block) block.SetNewText(state.JoinBlock);
        if (tab == Tab.Claims) UpdateClaims();
        if (List is not { } list) return;

        IEnumerable<ListRow> rows = tab switch
        {
            Tab.Members => state.Members.Select(member => new ListRow(member.Name, member.Name, MemberHint(member))),
            Tab.Homes => state.Homes.Select(home => new ListRow((home.GuildId, home.Name), home.Name, home.GuildName == "" ? "" : Text("guild-home-of", home.GuildName))),
            Tab.Allies => state.Allies.Select(ally => new ListRow(ally.Id, ally.Name, Text($"guild-ally-is-{ally.Status.ToString().ToLowerInvariant()}"))),
            Tab.Ranks => RankRows(),
            Tab.Claims => ClaimRows(),
            _ => state.Invites.Select(group => new ListRow(group.Id, group.Name, Text(group.IsGuild ? "guild-row-invites" : "guild-row-groupinvites")))
                .Concat(CanInvite ? state.Invitable.Select(name => new ListRow(name, name, Text("guild-online"))) : [])
        };
        string filter = tab is Tab.Members or Tab.Invitations or Tab.Claims ? search.Trim() : "";
        list.SetRows(rows.Where(row => row.Label.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList());
        SingleComposer.GetScrollbar("scrollbar").SetHeights((float)list.Bounds.InnerHeight, Math.Max(1, list.TotalHeight));
        UpdateButtons();
    }

    private List<ListRow> RankRows() => state.Ranks.Select(rank => new ListRow(rank.Id, rank.Name, Text("guild-rank-members", rank.Members))).ToList();

    private void Reselect(object value)
    {
        if (List is not { } list || list.Selected?.Value.Equals(value) == true || list.IndexOf(value) is not (>= 0 and var index)) return;
        list.Select(index);
        UpdateButtons();
    }

    private void OnSelected()
    {
        asking = "";
        if (SelectedMember is { RankId: > 0 } member && SingleComposer.GetDropDown("newrank") is { } dropDown) dropDown.SetSelectedValue(member.RankId.ToString());
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        void Enable(string key, bool enabled)
        {
            if (SingleComposer.GetButton(key) is { } button) button.Enabled = enabled;
        }

        object? selected = List?.Selected?.Value;
        var member = SelectedMember;
        Enable("assign", member?.MayAssign == true);
        Enable("handover", member?.MayLead == true);
        Enable("kick", member?.MayKick == true);
        Enable("promote", member?.Level == EnumPlayerGroupMemberShip.Member);
        Enable("demote", member?.Level == EnumPlayerGroupMemberShip.Op);
        Enable("invite", selected is string);
        Enable("accept", selected is int id && (CanFound || !state.Invites.Exists(group => group.Id == id && group.IsGuild)));
        Enable("decline", selected is int);
        Enable("home-go", SelectedHome != null);
        Enable("home-delete", SelectedHome?.GuildId == state.SelectedId);
        Enable("ally-end", SelectedAlly != null);
        Enable("ally-accept", SelectedAlly?.Status == AllyStatus.TheyAsked);

        if (tab == Tab.Claims) UpdateClaimButtons(Enable);
        if (tab != Tab.Ranks) return;
        var rank = SelectedRank;
        int position = rank == null ? 0 : state.Ranks.IndexOf(rank);
        bool mayEdit = rank?.IsBelow == true && May(GuildRights.EditRanks);
        Enable("rank-rename", mayEdit);
        Enable("rank-delete", mayEdit && state.Ranks.Count > 2);
        Enable("rank-up", mayEdit && state.Ranks[position - 1].IsBelow);
        Enable("rank-down", mayEdit && position < state.Ranks.Count - 1);
        foreach (var right in GuildRank.SingleRights)
        {
            var toggle = SingleComposer.GetSwitch(RightKey(right));
            toggle.SetValue(rank?.Rights.HasFlag(right) == true);
            toggle.Enabled = mayEdit && May(right);
        }
    }

    private static string MemberHint(GuildMember member)
    {
        string hint = $"{member.Rank}, {Text(member.Online ? "guild-online" : "guild-offline")}";
        return member.MaxHealth > 0 ? Text("guild-health", member.Health, member.MaxHealth) + ", " + hint : hint;
    }

    // ---- What the player does ----

    private bool OnToggleHud()
    {
        hud.Visible = !hud.Visible;
        object? selected = List?.Selected?.Value;
        Compose();
        if (selected != null) Reselect(selected);
        return true;
    }

    private bool OnAdjustHud()
    {
        adjustHud();
        return true;
    }

    private bool OnAssign()
    {
        if (SelectedMember is { } member && int.TryParse(SingleComposer.GetDropDown("newrank")?.SelectedValue, out int rank))
            send(new GuildRequest { Action = GuildAction.AssignRank, GroupId = state.SelectedId, Name = member.Name, Value = rank });
        return true;
    }

    /// <summary>For buttons where one click too many would hurt. True with the second click.</summary>
    private bool IsSure(string question, string key, params object[] args)
    {
        if (asking == question)
        {
            asking = "";
            return true;
        }
        asking = question;
        ShowStatus(Text(key, args), GuiStyle.ErrorTextColor);
        return false;
    }

    private bool OnHandOver()
    {
        if (SelectedMember is { } member && IsSure("handover " + member.Name, "guild-handover-sure", member.Name)) Send(GuildAction.HandOver, member.Name);
        return true;
    }

    private bool OnDeleteRank()
    {
        if (SelectedRank is { } rank && (rank.Members == 0 || IsSure("rank " + rank.Id, "guild-rank-delete-sure", rank.Name, rank.Members))) SendForRank(GuildAction.DeleteRank);
        return true;
    }

    private void OnRight(GuildRights right, bool on)
    {
        if (SelectedRank is { } rank) send(new GuildRequest { Action = GuildAction.SetRight, GroupId = state.SelectedId, TargetId = rank.Id, Value = (int)right, On = on });
    }

    private bool SendForRank(GuildAction action, int value = 0)
    {
        if (SelectedRank is { } rank) send(new GuildRequest { Action = action, GroupId = state.SelectedId, TargetId = rank.Id, Name = rankName, Value = value });
        return true;
    }

    private bool EndAlliance()
    {
        if (SelectedAlly is { } ally) send(new GuildRequest { Action = GuildAction.EndAlliance, GroupId = state.SelectedId, TargetId = ally.Id });
        return true;
    }

    private bool GoHome()
    {
        if (SelectedHome is { } home) send(new GuildRequest { Action = GuildAction.GoHome, GroupId = state.SelectedId, TargetId = home.GuildId, Name = home.Name });
        return true;
    }

    private void OnColor(int index) => send(new GuildRequest { Action = GuildAction.SetColor, GroupId = state.SelectedId, Value = index });

    private bool OnOwnColor()
    {
        new GuildColorDialog(capi, Group!.Name, GuildColors.HexOf(Group.Color), hex => OnColor(GuildColors.FromHex(hex))).TryOpen();
        return true;
    }

    /// <summary>The colour the guild has now.</summary>
    private void DrawColor(Cairo.Context context, Cairo.ImageSurface surface, ElementBounds bounds)
    {
        double[] rgb = GuildColors.Rgba(Group!.Color);
        GuiElement.RoundRectangle(context, bounds.drawX, bounds.drawY, bounds.InnerWidth, bounds.InnerHeight, 3);
        context.SetSourceRGB(rgb[0], rgb[1], rgb[2]);
        context.Fill();
    }

    private void OnSearch(string text)
    {
        if (text == search) return;
        search = text;
        SingleComposer.GetScrollbar("scrollbar").CurrentYPosition = 0;
        List!.ScrollOffset = 0;
        UpdateRows();
    }

    private void OnTab(int newTab)
    {
        tab = (Tab)newTab;
        search = asking = openClaim = "";
        Compose();
    }

    private void OnGroup(string id)
    {
        if (id != state.SelectedId.ToString()) send(new GuildRequest { Action = GuildAction.Select, GroupId = int.Parse(id) });
    }

    private bool SendForSelected(GuildAction action) => List?.Selected?.Value is not string name || Send(action, name);

    private bool SendForInvitation(GuildAction action)
    {
        if (List?.Selected?.Value is int groupId) send(new GuildRequest { Action = action, GroupId = groupId });
        return true;
    }

    private bool Send(GuildAction action, string name)
    {
        send(new GuildRequest { Action = action, GroupId = state.SelectedId, Name = name });
        return true;
    }

    private void ShowStatus(string text, double[] color)
    {
        var status = SingleComposer.GetDynamicText("status");
        status.Font.Color = color;
        status.SetNewText(text, forceRedraw: true);
    }
}
