using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Answer = (bool Success, string Text);

namespace TrksGuilds.Guild;

/// <summary>Who is in which guild and who may do what there. Everything a member does goes through here, no matter if it comes from the window, /guild or /group.</summary>
public class Guilds
{
    private const string SelectedKey = "trksessentials:party"; // The name from TRKS Essentials 0.4.1, so players keep their choice.
    private const int MaxNameLength = 24;

    /// <summary>Position of the leader. The ranks start with 0, a lower number stands higher.</summary>
    public const int LeaderPosition = -1;

    private readonly GuildStore store;
    private readonly GameGroups groups;
    private readonly GuildLimits limits;
    private readonly GuildNotices notices;

    public Guilds(GuildStore store, GameGroups groups, GuildLimits limits, GuildNotices notices)
    {
        this.store = store;
        this.groups = groups;
        this.limits = limits;
        this.notices = notices;
    }

    public bool IsLeader(int id, string uid) => store.Find(id)?.Members.ContainsKey(uid) == true && groups.Find(id)?.OwnerUID == uid;

    public bool IsMember(int id, string uid) => store.Find(id)?.Members.ContainsKey(uid) == true;

    public int PositionOf(int id, string uid)
    {
        if (!IsMember(id, uid)) return int.MaxValue;
        var data = store.Find(id)!;
        return IsLeader(id, uid) ? LeaderPosition : data.Ranks.IndexOf(data.RankOf(uid));
    }

    public GuildRights RightsOf(int id, string uid)
    {
        if (!IsMember(id, uid)) return GuildRights.None;
        return IsLeader(id, uid) ? GuildRights.All : store.Find(id)!.RankOf(uid).Rights;
    }

    public bool May(int id, string uid, GuildRights right) => (RightsOf(id, uid) & right) == right;

    /// <summary>The group last picked in the window, or the first one. 0 if the player has none.</summary>
    public int SelectedGroup(IServerPlayer player)
    {
        int selected = player.GetModData(SelectedKey, 0);
        return groups.Find(selected) != null && groups.Contains(selected, player.PlayerUID) ? selected : groups.Of(player).FirstOrDefault()?.Uid ?? 0;
    }

    /// <summary>The guild that counts for homes, colours and the health display: the selected one, or the first one if that is only a group. 0 if there is none.</summary>
    public int ActiveGuild(IServerPlayer player)
    {
        int selected = SelectedGroup(player);
        return IsMember(selected, player.PlayerUID) ? selected : groups.Of(player).FirstOrDefault(group => IsMember(group.Uid, player.PlayerUID))?.Uid ?? 0;
    }

    public void Select(IServerPlayer player, int id) => player.SetModData(SelectedKey, id);

    public string RankName(IServerPlayer reader, int id, string uid)
        => IsLeader(id, uid) ? reader.Translate("guild-rank-leader") : RankName(reader, store.Find(id)!.RankOf(uid));

    public static string RankName(IServerPlayer reader, GuildRank rank) => RankName(reader.LanguageCode, rank);

    public static string RankName(string language, GuildRank rank) => rank.Name != "" ? rank.Name : PlayerText.In(language, rank.DefaultName);

    // ---- Members ----

    public Answer Found(IServerPlayer player, string name)
    {
        if (!IsGroupName(name)) return Fail(player, "guild-badname");
        if (limits.Reason(player) is not "" and var reason) return (false, reason);
        string error = groups.Run(player, 0, $"create {name}");
        if (error != "") return (false, error);
        if (groups.FindByName(name) is not { } group || group.OwnerUID != player.PlayerUID) return Fail(player, "guild-failed");

        var data = new GuildData { Ranks = GuildRank.Defaults() };
        data.Members[player.PlayerUID] = new GuildMembership();
        store.Add(group.Uid, data);
        limits.Joined(player.PlayerUID, group.Uid);
        Select(player, group.Uid);
        return Done(player, "guild-done-create", group.Name);
    }

    /// <summary>Makes a group a guild. Everybody in it becomes a member who can.</summary>
    public Answer Convert(IServerPlayer player, int id)
    {
        if (groups.Find(id) is not { } group) return Fail(player, "guild-gone");
        if (store.IsGuild(id)) return Fail(player, "guild-convert-already", group.Name);
        if (group.OwnerUID != player.PlayerUID || groups.LevelOf(player.PlayerUID, id) != EnumPlayerGroupMemberShip.Owner) return Fail(player, "guild-convert-owneronly");
        if (limits.Reason(player) is not "" and var reason) return (false, reason);

        int guests = MakeGuild(group);
        limits.Joined(player.PlayerUID, id);
        store.Find(id)!.Members[player.PlayerUID].Converted = false; // This player decided it, so leaving counts right away.
        return guests == 0 ? Done(player, "guild-done-convert", group.Name) : Done(player, "guild-done-convert-guests", group.Name, guests);
    }

    /// <summary>Makes a group a guild without asking who wants it. Whoever cannot be in one more guild stays as a guest, except for the owner. Check the owner before.</summary>
    /// <returns>How many guests there are.</returns>
    public int MakeGuild(PlayerGroup group)
    {
        int id = group.Uid;
        var data = new GuildData { Ranks = GuildRank.Defaults() };
        foreach (var (uid, level) in groups.MembersOf([id])[id])
        {
            if (uid != group.OwnerUID && !limits.MayJoin(uid)) data.Guests.Add(uid);
            else data.Members[uid] = new GuildMembership { RankId = data.Ranks[level == EnumPlayerGroupMemberShip.Op ? 0 : 1].Id, Converted = true };
        }
        store.Add(id, data);
        Sync(id);
        notices.Tell(id, "guild-notice-converted", group.Name);
        return data.Guests.Count;
    }

    public Answer Invite(IServerPlayer player, int id, string name)
    {
        if (!May(id, player.PlayerUID, GuildRights.Invite)) return Fail(player, "guild-notallowed");
        string error = groups.RunAsOwner(player, id, $"invite {name}");
        return error == "" ? Done(player, "guild-done-invite", name) : (false, error);
    }

    public Answer Accept(IServerPlayer player, int id)
    {
        if (groups.Find(id) is not { } group || (groups.KnowsInvites && !groups.IsInvited(id, player.PlayerUID))) return Fail(player, "guild-noinvite");
        if (store.IsGuild(id) && limits.Reason(player) is not "" and var reason) return (false, reason);
        string error = groups.Run(player, 0, $"acceptinvite {id}");
        if (!groups.Contains(id, player.PlayerUID)) return (false, error == "" ? player.Translate("guild-failed") : error);
        groups.RemoveInvite(id, player.PlayerUID);
        AddMember(id, player);
        return Done(player, "guild-done-accept", group.Name);
    }

    /// <summary>For groups that everybody can join, see /group joinpolicy, and for guests who want to become members.</summary>
    public Answer Join(IServerPlayer player, int id)
    {
        if (groups.Find(id) is not { } group || store.Find(id) is not { } data) return Fail(player, "guild-gone");
        if (data.Members.ContainsKey(player.PlayerUID)) return Fail(player, "guild-already", group.Name);
        if (limits.Reason(player) is not "" and var reason) return (false, reason);
        if (!data.Guests.Contains(player.PlayerUID))
        {
            string error = groups.Run(player, 0, $"join {id}");
            if (error != "" || !groups.Contains(id, player.PlayerUID)) return (false, error == "" ? player.Translate("guild-failed") : error);
        }
        AddMember(id, player);
        return Done(player, "guild-done-accept", group.Name);
    }

    public Answer Leave(IServerPlayer player, int id)
    {
        if (groups.Find(id) is not { } group || !groups.Contains(id, player.PlayerUID)) return Fail(player, "guild-gone");
        if (IsLeader(id, player.PlayerUID)) return Fail(player, "guild-leader-stays");
        string error = groups.Run(player, id, "leave");
        if (groups.Contains(id, player.PlayerUID)) return (false, error == "" ? player.Translate("guild-failed") : error);
        if (store.Find(id) is { } data)
        {
            if (data.Members.Remove(player.PlayerUID, out var membership)) limits.Left(player.PlayerUID, membership.Converted);
            data.Guests.Remove(player.PlayerUID);
        }
        return Done(player, "guild-done-leave", group.Name);
    }

    public Answer Kick(IServerPlayer player, int id, string name)
    {
        if (store.Find(id) is not { } data) return Fail(player, "guild-gone");
        if (!May(id, player.PlayerUID, GuildRights.Kick)) return Fail(player, "guild-notallowed");
        if (groups.UidOf(name) is not { } uid || !groups.Contains(id, uid)) return Fail(player, "guild-nomember", name);
        if (PositionOf(id, uid) <= PositionOf(id, player.PlayerUID)) return Fail(player, "guild-toohigh", groups.NameOf(uid));
        string error = groups.RunAsOwner(player, id, $"kick {name}");
        if (groups.Contains(id, uid)) return (false, error == "" ? player.Translate("guild-failed") : error);
        data.Members.Remove(uid);
        data.Guests.Remove(uid);
        groups.RemoveInvite(id, uid);
        return Done(player, "guild-done-kick", groups.NameOf(uid));
    }

    public Answer Disband(IServerPlayer player, int id)
    {
        if (groups.Find(id) is not { } group) return Fail(player, "guild-gone");
        if (!IsLeader(id, player.PlayerUID)) return Fail(player, "guild-leaderonly");

        // The window has already asked. An error here only means that the question is still open from an earlier try.
        groups.Run(player, id, "disband");
        string error = groups.Run(player, id, "confirmdisband");
        if (groups.Find(id) != null) return (false, error == "" ? player.Translate("guild-failed") : error);
        Disbanded(id, player);
        return Done(player, "guild-done-disband", group.Name);
    }

    /// <summary>Call it after the group of a guild is gone.</summary>
    /// <param name="by">The leader who did it, or null.</param>
    public void Disbanded(int id, IServerPlayer? by)
    {
        if (by != null && IsMember(id, by.PlayerUID)) limits.Left(by.PlayerUID, wasConverted: false);
        store.Remove(id);
    }

    public Answer Rename(IServerPlayer player, int id, string name)
    {
        if (!IsGroupName(name)) return Fail(player, "guild-badname");
        if (!May(id, player.PlayerUID, GuildRights.Appearance)) return Fail(player, "guild-notallowed");
        string error = groups.RunAsOwner(player, id, $"rename {name}");
        return error == "" ? Done(player, "guild-done-rename", name) : (false, error);
    }

    public Answer SetColor(IServerPlayer player, int id, int color)
    {
        if (!May(id, player.PlayerUID, GuildRights.Appearance)) return Fail(player, "guild-notallowed");
        if (!GuildColors.Exists(color)) return Fail(player, "guild-failed");
        if (GuildColors.IsTooDark(color)) return Fail(player, "guild-color-dark");
        store.Find(id)!.Color = color + 1;
        return Done(player, "guild-done-color");
    }

    /// <summary>Makes another member the leader. The old one gets the highest rank.</summary>
    public Answer HandOver(IServerPlayer player, int id, string name)
    {
        if (!IsLeader(id, player.PlayerUID)) return Fail(player, "guild-leaderonly");
        if (groups.UidOf(name) is not { } uid || !IsMember(id, uid)) return Fail(player, "guild-nomember", name);
        if (uid == player.PlayerUID) return Fail(player, "guild-already-leader");
        SetLeader(id, uid);
        return Done(player, "guild-done-handover", groups.NameOf(uid));
    }

    // ---- Ranks ----

    public Answer AssignRank(IServerPlayer player, int id, string name, int rankId)
    {
        if (!May(id, player.PlayerUID, GuildRights.AssignRanks)) return Fail(player, "guild-notallowed");
        var data = store.Find(id)!;
        if (groups.UidOf(name) is not { } uid || !data.Members.ContainsKey(uid)) return Fail(player, "guild-nomember", name);
        if (data.Ranks.Find(rank => rank.Id == rankId) is not { } rank) return Fail(player, "guild-rank-gone");
        if (PositionOf(id, uid) <= PositionOf(id, player.PlayerUID)) return Fail(player, "guild-toohigh", groups.NameOf(uid));
        if (!MayTouch(player, id, rank)) return Fail(player, "guild-rank-toohigh");
        if (data.RankOf(uid) == rank) return Fail(player, "guild-rank-same", groups.NameOf(uid));
        SetRank(id, uid, rank);
        return Done(player, "guild-done-rank", groups.NameOf(uid), RankName(player, rank));
    }

    /// <summary>Does not ask for rights. The player has to be a member and not the leader.</summary>
    public void SetRank(int id, string uid, GuildRank rank)
    {
        store.Find(id)!.Members[uid].RankId = rank.Id;
        Sync(id);
        TellRank(id, uid);
    }

    public Answer AddRank(IServerPlayer player, int id, string name)
    {
        if (!May(id, player.PlayerUID, GuildRights.EditRanks)) return Fail(player, "guild-notallowed");
        var data = store.Find(id)!;
        if (data.Ranks.Count >= GuildRank.MaxCount) return Fail(player, "guild-rank-limit", GuildRank.MaxCount);
        if (RankNameError(player, data, name) is { } error) return error;

        // Above the lowest one, so new members do not start with it, but always below the own rank.
        int position = Math.Max(data.Ranks.Count - 1, PositionOf(id, player.PlayerUID) + 1);
        data.Ranks.Insert(position, new GuildRank { Id = data.Ranks.Max(rank => rank.Id) + 1, Name = name });
        return Done(player, "guild-done-rank-add", name);
    }

    public Answer RenameRank(IServerPlayer player, int id, int rankId, string name)
        => EditRank(player, id, rankId, (data, rank) =>
        {
            if (RankNameError(player, data, name) is { } error) return error;
            rank.Name = name;
            return Done(player, "guild-done-rank-rename", name);
        });

    public Answer DeleteRank(IServerPlayer player, int id, int rankId)
        => EditRank(player, id, rankId, (data, rank) =>
        {
            if (data.Ranks.Count == 1) return Fail(player, "guild-rank-last");
            int position = data.Ranks.IndexOf(rank);

            // Its members get the rank below. For the lowest rank that is the one above, so it must be one the player could give.
            var next = data.Ranks[position == data.Ranks.Count - 1 ? position - 1 : position + 1];
            if (!MayTouch(player, id, next)) return Fail(player, "guild-rank-toohigh");
            foreach (var membership in data.Members.Values.Where(membership => membership.RankId == rankId)) membership.RankId = next.Id;
            data.Ranks.Remove(rank);
            Sync(id);
            return Done(player, "guild-done-rank-delete", RankName(player, rank));
        });

    /// <param name="step">-1 for one higher, 1 for one lower.</param>
    public Answer MoveRank(IServerPlayer player, int id, int rankId, int step)
        => EditRank(player, id, rankId, (data, rank) =>
        {
            int position = data.Ranks.IndexOf(rank);
            int target = position + Math.Sign(step);
            if (target < 0 || target >= data.Ranks.Count || target == position) return Fail(player, "guild-failed");
            if (!MayTouch(player, id, data.Ranks[target])) return Fail(player, "guild-rank-toohigh");
            (data.Ranks[position], data.Ranks[target]) = (data.Ranks[target], data.Ranks[position]);
            return Done(player, "guild-done-rank-move", RankName(player, rank));
        });

    public Answer SetRight(IServerPlayer player, int id, int rankId, GuildRights right, bool on)
        => EditRank(player, id, rankId, (_, rank) =>
        {
            if (!GuildRank.SingleRights.Contains(right)) return Fail(player, "guild-failed");
            if (!May(id, player.PlayerUID, right)) return Fail(player, "guild-right-notown");
            rank.Rights = on ? rank.Rights | right : rank.Rights & ~right;
            Sync(id);
            return Done(player, "guild-done-right", RankName(player, rank));
        });

    /// <summary>Only ranks below the own one, and none that allows more than the own one.</summary>
    public bool MayTouch(IServerPlayer player, int id, GuildRank rank)
        => PositionOf(id, player.PlayerUID) < store.Find(id)!.Ranks.IndexOf(rank) && (rank.Rights & ~RightsOf(id, player.PlayerUID)) == 0;

    private Answer EditRank(IServerPlayer player, int id, int rankId, System.Func<GuildData, GuildRank, Answer> edit)
    {
        if (!May(id, player.PlayerUID, GuildRights.EditRanks)) return Fail(player, "guild-notallowed");
        var data = store.Find(id)!;
        if (data.Ranks.Find(rank => rank.Id == rankId) is not { } rank) return Fail(player, "guild-rank-gone");
        return MayTouch(player, id, rank) ? edit(data, rank) : Fail(player, "guild-rank-toohigh");
    }

    private static Answer? RankNameError(IServerPlayer player, GuildData data, string name)
    {
        // Rank names appear in the chat, where the game reads tags.
        if (name.Length is 0 or > MaxNameLength || !name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '_' or '-')) return Fail(player, "guild-rank-badname", MaxNameLength);
        bool taken = data.Ranks.Exists(rank => RankName(player, rank).Equals(name, StringComparison.OrdinalIgnoreCase)) || name.Equals(player.Translate("guild-rank-leader"), StringComparison.OrdinalIgnoreCase);
        return taken ? Fail(player, "guild-rank-exists", name) : null;
    }

    // ---- Alliances ----

    public Answer AskAlly(IServerPlayer player, int id, string name)
    {
        if (!May(id, player.PlayerUID, GuildRights.Alliances)) return Fail(player, "guild-notallowed");
        var guild = groups.Find(id)!;
        if (groups.FindByName(name) is not { } other || !store.IsGuild(other.Uid)) return Fail(player, "guild-ally-unknown", name);
        if (other.Uid == id) return Fail(player, "guild-ally-self");
        if (store.AreAllied(id, other.Uid)) return Fail(player, "guild-ally-already", other.Name);

        if (store.HasAsked(other.Uid, id))
        {
            store.Ally(id, other.Uid);
            notices.Tell(id, "guild-notice-allied", other.Name);
            notices.Tell(other.Uid, "guild-notice-allied", guild.Name);
            return Done(player, "guild-done-ally", other.Name);
        }

        // Asking again must not send them one message after the other.
        if (store.Find(id)!.Requests.Add(other.Uid))
            notices.TellThose(other.Uid, uid => May(other.Uid, uid, GuildRights.Alliances), "guild-tell-asked", guild.Name, other.Name);
        return Done(player, "guild-done-ask", other.Name);
    }

    /// <summary>Ends an alliance, takes back a request or declines theirs.</summary>
    public Answer EndAlliance(IServerPlayer player, int id, int otherId)
    {
        if (!May(id, player.PlayerUID, GuildRights.Alliances)) return Fail(player, "guild-notallowed");
        if (groups.Find(otherId) is not { } other) return Fail(player, "guild-gone");
        bool wereAllied = store.AreAllied(id, otherId);
        if (!wereAllied && !store.HasAsked(id, otherId) && !store.HasAsked(otherId, id)) return Fail(player, "guild-failed");
        store.Separate(id, otherId);
        if (!wereAllied) return Done(player, "guild-done-norequest", other.Name);
        notices.Tell(id, "guild-notice-unallied", other.Name);
        notices.Tell(otherId, "guild-notice-unallied", groups.Find(id)!.Name);
        return Done(player, "guild-done-endalliance", other.Name);
    }

    // ---- Changes from outside ----

    /// <summary>
    /// Takes over what admins or other mods changed in the groups, for example with /group addplayer. Own changes keep both
    /// sides equal right away, so every difference comes from outside.
    /// </summary>
    public void TakeOverChanges()
    {
        foreach (int id in store.Guilds.Keys.Where(id => groups.Find(id) == null).ToList()) store.Remove(id);

        var members = groups.MembersOf(store.Guilds.Keys.ToList());
        foreach (var (id, list) in members)
        {
            if (list.Count == 0)
            {
                store.Remove(id);
                continue;
            }

            var data = store.Find(id)!;
            var group = groups.Find(id)!;
            var uids = list.Select(member => member.Uid).ToHashSet();
            foreach (string gone in data.Members.Keys.Where(uid => !uids.Contains(uid)).ToList()) data.Members.Remove(gone);
            data.Guests.RemoveWhere(uid => !uids.Contains(uid));

            string leader = group.OwnerUID;
            foreach (var (uid, level) in list)
            {
                if (level == EnumPlayerGroupMemberShip.Owner && uid != group.OwnerUID) leader = uid;
                if (data.Guests.Contains(uid) && level == EnumPlayerGroupMemberShip.Member) continue;

                bool isNew = !data.Members.TryGetValue(uid, out var membership);
                if (isNew)
                {
                    data.Guests.Remove(uid);
                    data.Members[uid] = membership = new GuildMembership { RankId = data.LowestRank.Id };
                }
                if (level == EnumPlayerGroupMemberShip.Owner || uid == group.OwnerUID || level == LevelFor(data, uid)) continue;

                // The nearest rank that fits. Without one the rank stays, and Sync puts the group right again.
                var fitting = data.Ranks.FindLast(rank => rank.IsOperator == (level == EnumPlayerGroupMemberShip.Op));
                if (level == EnumPlayerGroupMemberShip.Member) fitting = data.Ranks.Find(rank => !rank.IsOperator);
                if (fitting == null) continue;
                membership!.RankId = fitting.Id;
                if (!isNew) TellRank(id, uid);
            }

            // A guild without its leader goes to the member with the highest rank.
            if (!data.Members.ContainsKey(leader))
            {
                if (data.Members.Count == 0)
                {
                    store.Remove(id); // Only guests are left, so it is an ordinary group again.
                    continue;
                }
                leader = data.Members.Keys.OrderBy(uid => data.Ranks.IndexOf(data.RankOf(uid))).ThenBy(groups.NameOf, StringComparer.OrdinalIgnoreCase).First();
            }
            if (leader != group.OwnerUID) SetLeader(id, leader);
            else Sync(id);
        }
    }

    /// <summary>Does not ask for rights. The player has to be a member.</summary>
    public void SetLeader(int id, string uid)
    {
        var data = store.Find(id)!;
        var group = groups.Find(id)!;
        if (data.Members.TryGetValue(group.OwnerUID, out var old)) old.RankId = data.Ranks[0].Id;
        groups.SetOwner(group, uid);
        Sync(id);
        notices.Tell(id, "guild-notice-leader", groups.NameOf(uid));
    }

    /// <summary>Gives everybody the level in the group that fits to the rank.</summary>
    private void Sync(int id)
    {
        var data = store.Find(id)!;
        string leader = groups.Find(id)!.OwnerUID;
        foreach (string uid in data.Members.Keys) groups.SetLevel(uid, id, uid == leader ? EnumPlayerGroupMemberShip.Owner : LevelFor(data, uid));
        foreach (string uid in data.Guests) groups.SetLevel(uid, id, EnumPlayerGroupMemberShip.Member);
    }

    private static EnumPlayerGroupMemberShip LevelFor(GuildData data, string uid) => data.RankOf(uid).IsOperator ? EnumPlayerGroupMemberShip.Op : EnumPlayerGroupMemberShip.Member;

    private void AddMember(int id, IServerPlayer player)
    {
        Select(player, id);
        if (store.Find(id) is not { } data) return;
        data.Guests.Remove(player.PlayerUID);
        data.Members[player.PlayerUID] = new GuildMembership { RankId = data.LowestRank.Id };
        limits.Joined(player.PlayerUID, id);
        Sync(id);
    }

    private void TellRank(int id, string uid) => notices.Tell(id, reader => reader.Translate("guild-notice-rank", groups.NameOf(uid), RankName(reader, id, uid)));

    /// <summary>The commands of the game split their arguments at spaces, so "a b" would mean something else there.</summary>
    public static bool IsGroupName(string name) => name != "" && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private static Answer Done(IServerPlayer player, string key, params object[] args) => (true, player.Translate(key, args));

    private static Answer Fail(IServerPlayer player, string key, params object[] args) => (false, player.Translate(key, args));
}
