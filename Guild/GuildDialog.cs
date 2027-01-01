using System;
using System.Collections.Generic;
using System.Linq;
using TrksCore.Api;
using TrksCore.Internal.Ui;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace TrksGuilds.Guild;

/// <summary>The guild window. It only shows what the server sends and sends back what the player clicks.</summary>
public partial class GuildDialog : UiWindow
{
    private const double Width = 760;
    private const double ListHeight = RowList.RowHeight * 9;
    private const double BodyHeight = 38 + ListHeight + 10 + 32 + 8 + 32 + 12;
    private const double GroupHeight = 42, TabsHeight = 40, AboutHeight = 26, StatusHeight = 52;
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

    // GuildClient handles the key, because the server has to answer first.

    protected override string WindowId => "trksguilds";

    protected override string Title => Text("guild-title");

    protected override (double Width, double Height) ContentSize => (Width, GroupHeight + TabsHeight + AboutHeight + BodyHeight + StatusHeight);

    private GuildGroup? Group => state.Groups.Find(group => group.Id == state.SelectedId);

    private bool IsGuild => Group?.IsGuild == true;

    private bool IsMember => IsGuild && !Group!.IsGuest;

    private bool IsGroupOwner => Group is { IsGuild: false, IsLeader: true };

    private bool CanInvite => IsGuild ? May(GuildRights.Invite) : Group?.Level is EnumPlayerGroupMemberShip.Op or EnumPlayerGroupMemberShip.Owner;

    private bool CanFound => state.JoinBlock == "";

    private RowList? List => Page?.Get<RowList>("list");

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

        var line = Page!.Get<GuiElementDynamicText>("status")!;
        var (status, color) = (line.GetText(), line.Font.Color);
        object? selected = List?.Selected?.Value;
        Rebuild(toTop: true);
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

    protected override void Build(UiPage page)
    {
        double y = 0;
        if (state.Groups.Count > 0)
        {
            string[] ids = state.Groups.Select(group => group.Id.ToString()).ToArray();
            string[] names = state.Groups.Select(group => group.IsGuild ? group.Name : Text("guild-only-group", group.Name)).ToArray();
            page.DropDown(0, y, Width, ids, names, state.SelectedId.ToString(), OnGroup, "group");
        }
        y += GroupHeight;

        page.Tabs(0, y - 4, Width, VisibleTabs().Select(item => (item.ToString(), TabName(item))).ToList(), tab.ToString(), OnTab);
        y += TabsHeight;
        page.Muted(0, y, Width, Text("guild-about-" + tab.ToString().ToLowerInvariant()));
        y += AboutHeight;

        if (tab == Tab.Manage) AddManageTab(page, y);
        else if (tab == Tab.Ranks) AddRanksTab(page, y);
        else if (tab == Tab.Claims) AddClaimsTab(page, y);
        else AddListTab(page, y);

        double bottom = page.Height - StatusHeight;
        page.Inset(0, bottom, Width, StatusHeight);
        page.ChangingText(14, bottom + 7, Width - 28, StatusHeight - 10, "", key: "status");
    }

    protected override void OnBuilt(UiPage page)
    {
        if (tab == Tab.Ranks) List!.SetRows(RankRows());
        if (tab == Tab.Ranks) List!.Select(Math.Min(1, state.Ranks.Count - 1));

        UpdateRows();
        if (tab == Tab.Homes && state.Homes.Count == 0) ShowStatus(Text(May(GuildRights.UseHomes) ? "guild-home-none" : "guild-home-maynotuse"));
        else if (tab == Tab.Allies && state.Allies.Count == 0) ShowStatus(Text("guild-ally-empty"));
        else if (tab == Tab.Claims && !state.Claims!.MayClaim) ShowStatus(Text("claim-notallowed"));
        else if (tab == Tab.Claims && Draft == null && state.Claims!.List.Count == 0) ShowStatus(Text("claim-empty"));
        else if (tab == Tab.Members && Group?.IsGuest == true) ShowStatus(Text("guild-guest-hint"));
    }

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

    /// <summary>One of three buttons next to each other.</summary>
    private static UiButton ColumnButton(UiPage page, int column, double y, string text, System.Action onClick, string? key = null, UiButtonKind kind = UiButtonKind.Normal)
        => page.Button(column * (Third + 8), y, Third, text, onClick, kind, key);

    private void AddListTab(UiPage page, double y)
    {
        void AddInputRow(bool allowed, string key, string value, Action<string> onTyped, string button, System.Action onClick, string notAllowed)
        {
            if (!allowed)
            {
                page.Text(0, y + 4, Width, Text(notAllowed));
                return;
            }
            page.Input(0, y, Width - ButtonWidth - 14, value, onTyped: onTyped, key: key, placeholder: Text($"guild-{key}-name"));
            page.Button(Width - ButtonWidth, y - 1, ButtonWidth, Text(button), onClick);
        }

        if (tab == Tab.Allies) AddInputRow(May(GuildRights.Alliances), "ally", allyName, text => allyName = text, "guild-ally-ask", () => Send(GuildAction.AskAlly, allyName), "guild-ally-maynot");
        else if (tab == Tab.Homes) AddInputRow(May(GuildRights.SetHomes), "home", homeName, text => homeName = text, "guild-home-sethere", () => Send(GuildAction.SetHome, homeName), "guild-home-maynotset");
        else page.Input(0, y, Width, search, onTyped: OnSearch, key: "search", placeholder: Text(tab == Tab.Invitations && CanInvite ? "guild-search-online" : "guild-search"));
        y += 38;

        AddList(page, y, Width);
        y += ListHeight + 10;

        switch (tab)
        {
            case Tab.Members when IsGuild:
                var ranks = state.Ranks.Where(rank => rank.IsBelow).ToList();
                if (May(GuildRights.AssignRanks) && ranks.Count > 0)
                {
                    page.DropDown(0, y + 1, 2 * Third + 8, ranks.Select(rank => rank.Id.ToString()).ToArray(), ranks.Select(rank => rank.Name).ToArray(), ranks[0].Id.ToString(), _ => { }, "newrank");
                    ColumnButton(page, 2, y, Text("guild-assign"), OnAssign, "assign");
                }
                y += 40;
                if (Group!.IsLeader) ColumnButton(page, 0, y, Text("guild-handover"), OnHandOver, "handover");
                if (IsMember && hud.IsAllowed) ColumnButton(page, 1, y, Text(hud.Visible ? "guild-hud-hide" : "guild-hud-show"), OnToggleHud);
                if (May(GuildRights.Kick)) ColumnButton(page, 2, y, Text("guild-kick"), () => SendForSelected(GuildAction.Kick), "kick");
                break;
            case Tab.Members:
                if (IsGroupOwner)
                {
                    ColumnButton(page, 0, y, Text("guild-promote"), () => SendForSelected(GuildAction.Promote), "promote");
                    ColumnButton(page, 1, y, Text("guild-demote"), () => SendForSelected(GuildAction.Demote), "demote");
                }
                if (CanInvite) ColumnButton(page, 2, y, Text("guild-kick"), () => SendForSelected(GuildAction.Kick), "kick");
                break;
            case Tab.Invitations:
                ColumnButton(page, 0, y, Text("guild-decline"), () => SendForInvitation(GuildAction.DeclineInvite), "decline");
                ColumnButton(page, 1, y, Text("guild-accept"), () => SendForInvitation(GuildAction.AcceptInvite), "accept");
                if (CanInvite) ColumnButton(page, 2, y, Text("guild-invite"), () => SendForSelected(GuildAction.Invite), "invite");
                AddJoinBlock(page, 0, y + 40, Width);
                break;
            case Tab.Homes:
                if (May(GuildRights.SetHomes))
                {
                    ColumnButton(page, 0, y, Text("guild-home-delete"), () => SendForHome(GuildAction.DeleteHome), "home-delete");
                    AddSwitch(page, 0, y + 46, Width, Text("guild-home-allies-label"), "home-allies", state.AlliesUseHomes, on => send(new GuildRequest { Action = GuildAction.SetHomesForAllies, GroupId = state.SelectedId, On = on }));
                }
                ColumnButton(page, 2, y, Text("guild-home-go"), GoHome, "home-go", UiButtonKind.Primary);
                break;
            case Tab.Claims:
                AddClaimButtons(page, y);
                break;
            case Tab.Allies when May(GuildRights.Alliances):
                ColumnButton(page, 0, y, Text("guild-ally-end"), EndAlliance, "ally-end");
                ColumnButton(page, 2, y, Text("guild-accept"), AcceptAlliance, "ally-accept");
                break;
        }
    }

    private void AddList(UiPage page, double y, double width)
    {
        double listWidth = width - UiScrollbar.Width - 6;
        page.Inset(0, y, listWidth, ListHeight);
        page.Add(new RowList(capi, page.At(0, y, listWidth, ListHeight), OnSelected), "list", isInteractive: true);
        page.Scrollbar(width - UiScrollbar.Width, y, ListHeight, offset => List!.ScrollOffset = offset, "listbar");
    }

    /// <summary>The ranks on the left, what the selected one allows on the right.</summary>
    private void AddRanksTab(UiPage page, double y)
    {
        const double listWidth = 290, space = 14;
        bool mayEdit = May(GuildRights.EditRanks);
        if (mayEdit)
        {
            page.Input(0, y, Width - 2 * ButtonWidth - 22, rankName, onTyped: text => rankName = text, key: "rank", placeholder: Text("guild-rank-name"));
            page.Button(Width - 2 * ButtonWidth - 8, y - 1, ButtonWidth, Text("guild-rank-add"), () => Send(GuildAction.AddRank, rankName));
            page.Button(Width - ButtonWidth, y - 1, ButtonWidth, Text("guild-rename"), () => SendForRank(GuildAction.RenameRank), key: "rank-rename");
        }
        else page.Text(0, y + 4, Width, Text("guild-rank-maynotedit"));
        y += 38;

        AddList(page, y, listWidth);
        const double left = listWidth + space, width = Width - left;
        page.Inset(left, y, width, ListHeight);
        var rights = GuildRank.SingleRights.ToList();
        double row = (ListHeight - 8) / rights.Count;
        for (int i = 0; i < rights.Count; i++)
        {
            var right = rights[i];
            if (i > 0) page.Divider(left + space, y + 4 + i * row, width - 2 * space);
            AddSwitch(page, left + space, y + 4 + i * row + (row - UiSwitch.Height) / 2, width - 2 * space, Text(RightLabel(right)), RightKey(right), false, on => OnRight(right, on));
        }
        y += ListHeight + 10;

        if (!mayEdit) return;
        ColumnButton(page, 0, y, Text("guild-rank-up"), () => SendForRank(GuildAction.MoveRank, -1), "rank-up");
        ColumnButton(page, 1, y, Text("guild-rank-down"), () => SendForRank(GuildAction.MoveRank, 1), "rank-down");
        ColumnButton(page, 2, y, Text("guild-rank-delete"), OnDeleteRank, "rank-delete");
        page.Muted(0, y + 42, Width, Text("guild-rank-hint"));
    }

    private static string RightKey(GuildRights right) => "right-" + right.ToString().ToLowerInvariant();

    private static string RightLabel(GuildRights right) => "guild-" + RightKey(right);

    /// <summary>The name on the left, the switch on the right.</summary>
    private static void AddSwitch(UiPage page, double x, double y, double width, string label, string key, bool isOn, Action<bool> onChanged)
    {
        page.Text(x, y + 2, width - UiSwitch.Width - 10, label);
        page.Switch(x + width - UiSwitch.Width, y, isOn, onChanged, key);
    }

    private static void AddJoinBlock(UiPage page, double x, double y, double width) => page.ChangingText(x, y, width, 36, "", UiLook.Current.Muted, "joinblock");

    /// <summary>Everything about the guild itself, one thing below the other with a line in between.</summary>
    private void AddManageTab(UiPage page, double top)
    {
        const double border = 6, space = 14, rowSpace = 11;
        double height = BodyHeight - 8;
        page.Inset(0, top, Width, height);
        Scroll(page, border, top + border, Width - 2 * border, height - 2 * border, list =>
        {
            double y = 0, width = list.Width - 2 * space, right = list.Width - space - ButtonWidth, textWidth = width - ButtonWidth - space;
            void Line()
            {
                if (y > 0) list.Divider(space, y, width);
                y += rowSpace;
            }
            void AddNameRow(string label, string button, string key, string value, Action<string> onTyped, System.Action onClick)
            {
                Line();
                y += list.Text(space, y, width, Text(label)) + 5;
                list.Input(space, y, textWidth, value, onTyped: onTyped, key: key, placeholder: Text("guild-name-hint"));
                list.Button(right, y - 1, ButtonWidth, Text(button), onClick);
                y += 32 + rowSpace;
            }
            void AddButtonRow(string text, string button, System.Action onClick, bool withCancel = false)
            {
                Line();
                double textHeight = list.HeightOf(text, UiLook.Current.Text, textWidth), rowHeight = Math.Max(withCancel ? 72 : 32, textHeight);
                list.Text(space, y + (rowHeight - textHeight) / 2, textWidth, text);
                list.Button(right, withCancel ? y : y + (rowHeight - 32) / 2, ButtonWidth, button, onClick);
                if (withCancel) list.Button(right, y + 40, ButtonWidth, Text("guild-cancel"), () => Ask(""));
                y += rowHeight + rowSpace;
            }

            // While the guild still has a question open, its answer is all that counts.
            if (asking == "")
            {
                if (Group != null && (IsGroupOwner || May(GuildRights.Appearance)))
                    AddNameRow(IsGuild ? "guild-rename-label" : "guild-grouprename-label", "guild-rename", "rename", newName, text => newName = text, () => Send(GuildAction.Rename, newName));
                if (Group != null && May(GuildRights.Appearance))
                {
                    Line();
                    list.Text(space, y + 6, 170, Text("guild-color-label"));
                    double x = space + 180;
                    bool isOwn = true;
                    for (int i = 0; i < GuildColors.Count; i++)
                    {
                        int color = i;
                        list.Add(new UiSwatch(capi, list.At(x, y + 3, 26, 26), GuildColors.HexOf(i), () => OnColor(color)) { IsSelected = Group.Color == i }, isInteractive: true);
                        isOwn &= Group.Color != i;
                        x += 32;
                    }
                    if (isOwn) list.Add(new UiSwatch(capi, list.At(x + 8, y + 3, 40, 26), GuildColors.HexOf(Group.Color), null) { IsSelected = true }, isInteractive: true);
                    list.Button(right, y, ButtonWidth, Text("guild-color-own"), OnOwnColor);
                    y += 32 + rowSpace;
                }

                Line();
                AddSwitch(list, space, y, width, Text("guild-hud-label"), "hud", hud.Visible, on => hud.Visible = on);
                y += UiSwitch.Height + 8;
                list.Button(right, y, ButtonWidth, Text("guild-hud-adjust"), adjustHud);
                list.Muted(space, y + 7, textWidth, Text("guild-hud-adjust-about"));
                y += 32 + rowSpace;
                Line();
                AddSwitch(list, space, y, width, Text("guild-notices-label"), "notices", state.NoticesOn, on => send(new GuildRequest { Action = GuildAction.SetNotices, On = on }));
                y += UiSwitch.Height + rowSpace;

                if (CanFound) AddNameRow("guild-create-label", "guild-create", "create", createName, text => createName = text, () => Send(GuildAction.Found, createName));
                else
                {
                    Line();
                    AddJoinBlock(list, space, y, width);
                    y += 36 + rowSpace;
                }
                if (Group != null && IsGroupOwner && CanFound) AddButtonRow(Text("guild-convert-label", Group.Name), Text("guild-convert"), () => Send(GuildAction.Convert, ""));
                if (Group is { IsGuest: true } && CanFound) AddButtonRow(Text("guild-guest-hint"), Text("guild-join"), () => Send(GuildAction.Join, ""));
            }
            if (Group == null) return;

            // Without a leader nobody could manage the group any more, so leaders can only disband it here.
            string action = Group.IsLeader ? "disband" : "leave";
            bool isSure = asking == action;
            AddButtonRow(Text(isSure ? $"guild-{action}-sure" : $"guild-{action}-label", Group.Name), Text($"guild-{action}"),
                () =>
                {
                    if (isSure) Send(Group.IsLeader ? GuildAction.Disband : GuildAction.Leave, "");
                    else Ask(action);
                }, withCancel: isSure);
        });
    }

    private void Ask(string action)
    {
        asking = action;
        Rebuild(toTop: true);
    }

    // ---- Filling it ----

    private void UpdateRows()
    {
        if (Page!.Get<GuiElementDynamicText>("joinblock") is { } block) block.SetNewText(state.JoinBlock);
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
        Page.Get<UiScrollbar>("listbar")!.SetHeights((float)list.Bounds.InnerHeight, Math.Max(1, list.TotalHeight));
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
        if (SelectedMember is { RankId: > 0 } member && Page!.Get<UiDropDown>("newrank") is { } dropDown) dropDown.SetSelectedValue(member.RankId.ToString());
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        void Enable(string key, bool enabled)
        {
            if (Page!.Get<UiButton>(key) is { } button) button.Enabled = enabled;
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
            var toggle = Page!.Get<UiSwitch>(RightKey(right))!;
            toggle.IsOn = rank?.Rights.HasFlag(right) == true;
            toggle.Enabled = mayEdit && May(right);
        }
    }

    private static string MemberHint(GuildMember member)
    {
        string hint = $"{member.Rank}, {Text(member.Online ? "guild-online" : "guild-offline")}";
        return member.MaxHealth > 0 ? Text("guild-health", member.Health, member.MaxHealth) + ", " + hint : hint;
    }

    // ---- What the player does ----

    private void OnToggleHud()
    {
        hud.Visible = !hud.Visible;
        object? selected = List?.Selected?.Value;
        Rebuild(toTop: true);
        if (selected != null) Reselect(selected);
    }

    private void OnAssign()
    {
        if (SelectedMember is { } member && int.TryParse(Page?.Get<UiDropDown>("newrank")?.SelectedValue, out int rank))
            send(new GuildRequest { Action = GuildAction.AssignRank, GroupId = state.SelectedId, Name = member.Name, Value = rank });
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

    private void OnHandOver()
    {
        if (SelectedMember is { } member && IsSure("handover " + member.Name, "guild-handover-sure", member.Name)) Send(GuildAction.HandOver, member.Name);
    }

    private void OnDeleteRank()
    {
        if (SelectedRank is { } rank && (rank.Members == 0 || IsSure("rank " + rank.Id, "guild-rank-delete-sure", rank.Name, rank.Members))) SendForRank(GuildAction.DeleteRank);
    }

    private void OnRight(GuildRights right, bool on)
    {
        if (SelectedRank is { } rank) send(new GuildRequest { Action = GuildAction.SetRight, GroupId = state.SelectedId, TargetId = rank.Id, Value = (int)right, On = on });
    }

    private void SendForRank(GuildAction action, int value = 0)
    {
        if (SelectedRank is { } rank) send(new GuildRequest { Action = action, GroupId = state.SelectedId, TargetId = rank.Id, Name = rankName, Value = value });
    }

    private void EndAlliance()
    {
        if (SelectedAlly is { } ally) send(new GuildRequest { Action = GuildAction.EndAlliance, GroupId = state.SelectedId, TargetId = ally.Id });
    }

    private void AcceptAlliance()
    {
        if (SelectedAlly is { } ally) Send(GuildAction.AskAlly, ally.Name);
    }

    private void GoHome() => SendForHome(GuildAction.GoHome);

    private void SendForHome(GuildAction action)
    {
        if (SelectedHome is { } home) send(new GuildRequest { Action = action, GroupId = state.SelectedId, TargetId = home.GuildId, Name = home.Name });
    }

    private void OnColor(int index) => send(new GuildRequest { Action = GuildAction.SetColor, GroupId = state.SelectedId, Value = index });

    private void OnOwnColor()
    {
        new GuildColorDialog(capi, Group!.Name, GuildColors.HexOf(Group.Color), hex => OnColor(GuildColors.FromHex(hex))).TryOpen();
    }

    private void OnSearch(string text)
    {
        if (text == search) return;
        search = text;
        Page!.Get<UiScrollbar>("listbar")!.CurrentYPosition = 0;
        List!.ScrollOffset = 0;
        UpdateRows();
    }

    private void OnTab(string newTab)
    {
        tab = Enum.Parse<Tab>(newTab);
        search = asking = openClaim = "";
        Rebuild(toTop: true);
    }

    private void OnGroup(string id)
    {
        if (id != state.SelectedId.ToString()) send(new GuildRequest { Action = GuildAction.Select, GroupId = int.Parse(id) });
    }

    private void SendForSelected(GuildAction action)
    {
        if (List?.Selected?.Value is string name) Send(action, name);
    }

    private void SendForInvitation(GuildAction action)
    {
        if (List?.Selected?.Value is int groupId) send(new GuildRequest { Action = action, GroupId = groupId });
    }

    private void Send(GuildAction action, string name)
    {
        send(new GuildRequest { Action = action, GroupId = state.SelectedId, Name = name });
    }

    private void ShowStatus(string text, double[]? color = null)
    {
        var status = Page!.Get<GuiElementDynamicText>("status")!;
        status.Font.Color = color ?? UiLook.Current.TextColor;
        status.SetNewText(text, forceRedraw: true);
    }
}
