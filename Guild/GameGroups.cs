using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.Server;
using TrksGuilds.Shared;

namespace TrksGuilds.Guild;

/// <summary>
/// The player groups of the game, which are the base of every guild. Whatever /group can do is done by running that command,
/// so messages, chat tabs and saving stay the business of the game.
/// </summary>
public class GameGroups
{
    private readonly ICoreServerAPI api;
    private readonly PlayerDataManager data;
    private readonly ServerySystemPlayerGroups? system;
    private readonly Dictionary<string, string> invites; // "groupId-playerUid" to playerUid

    public GameGroups(ICoreServerAPI api, ILogger logger)
    {
        this.api = api;
        data = ((ServerMain)api.World).PlayerDataManager;

        // The mod API does not offer the open invitations, so this reads the list of the game itself.
        system = (AccessTools.Field(typeof(ServerMain), "Systems")?.GetValue(api.World) as ServerSystem[])?.OfType<ServerySystemPlayerGroups>().FirstOrDefault();
        if (system == null) logger.Warning("The guild window cannot show invitations, this game version may not be supported. They still work in the chat.");
        invites = system?.InviteRequests ?? new();
    }

    /// <summary>True while this class runs a /group command, see GroupCommands.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Null if it does not exist. Leaves out the groups the game makes for private messages.</summary>
    public PlayerGroup? Find(int id) => data.PlayerGroupsById.TryGetValue(id, out var group) && !group.CreatedByPrivateMessage ? group : null;

    /// <summary>The game does not care about capital letters here.</summary>
    public PlayerGroup? FindByName(string name) => data.GetPlayerGroupByName(name) is { CreatedByPrivateMessage: false } group ? group : null;

    public IEnumerable<PlayerGroup> Of(IServerPlayer player)
        => PlayerGroups.Of(api, player).OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase);

    public EnumPlayerGroupMemberShip LevelOf(string uid, int id)
        => data.PlayerDataByUid.TryGetValue(uid, out var player) ? PlayerGroups.RankOf(player, id) : EnumPlayerGroupMemberShip.None;

    public bool Contains(int id, string uid) => LevelOf(uid, id) != EnumPlayerGroupMemberShip.None;

    /// <summary>Uid of the player who last had this name, or null. Capital letters do not matter.</summary>
    public string? UidOf(string playerName) => data.GetServerPlayerDataByLastKnownPlayername(playerName)?.PlayerUID;

    public string NameOf(string uid) => data.PlayerDataByUid.TryGetValue(uid, out var player) ? player.LastKnownPlayername ?? "" : "";

    /// <summary>Members by group, also the ones that are offline. Looks at every player the server knows only once, so ask for all groups together.</summary>
    public Dictionary<int, List<(string Uid, EnumPlayerGroupMemberShip Level)>> MembersOf(IReadOnlyCollection<int> ids)
    {
        var members = ids.ToDictionary(id => id, _ => new List<(string, EnumPlayerGroupMemberShip)>());
        if (ids.Count == 0) return members;
        foreach (var player in data.PlayerDataByUid.Values)
        {
            foreach (var (id, membership) in player.PlayerGroupMemberShips)
            {
                if (membership.Level != EnumPlayerGroupMemberShip.None && members.TryGetValue(id, out var list)) list.Add((player.PlayerUID, membership.Level));
            }
        }
        return members;
    }

    public void SetLevel(string uid, int id, EnumPlayerGroupMemberShip level)
    {
        if (!data.PlayerDataByUid.TryGetValue(uid, out var player) || !player.PlayerGroupMemberShips.TryGetValue(id, out var membership) || membership.Level == level) return;
        membership.Level = level;
        data.playerDataDirty = true;
    }

    public void SetOwner(PlayerGroup group, string uid)
    {
        group.OwnerUID = uid;
        data.playerGroupsDirty = true;

        // Only the player who asked the game to disband a group can confirm it, and nobody else could ask again.
        system?.DisbandRequests.Remove(group.Uid);
        foreach (var player in group.OnlinePlayers.OfType<IServerPlayer>().ToList()) system?.SendPlayerGroup(player, group);
    }

    /// <summary>For admins. The command of the game only lets the owner do this. Check the name before.</summary>
    public void Rename(PlayerGroup group, string name)
    {
        string old = group.Name;
        group.Name = name;
        foreach (var player in data.PlayerDataByUid.Values)
        {
            if (player.PlayerGroupMemberShips.TryGetValue(group.Uid, out var membership)) membership.GroupName = name;
        }
        data.playerGroupsDirty = data.playerDataDirty = true;
        foreach (var player in group.OnlinePlayers.OfType<IServerPlayer>().ToList())
        {
            system?.SendPlayerGroup(player, group);
            player.SendMessage(group.Uid, player.Translate("guild-admin-renamed-notice", old, name), EnumChatType.Notification);
        }
    }

    /// <summary>For admins. The command of the game only lets the owner do this.</summary>
    public void Disband(PlayerGroup group)
    {
        var online = group.OnlinePlayers.OfType<IServerPlayer>().ToList();
        data.RemovePlayerGroup(group);
        foreach (var player in data.PlayerDataByUid.Values) player.PlayerGroupMemberShips.Remove(group.Uid);
        data.playerGroupsDirty = data.playerDataDirty = true;
        foreach (var player in online)
        {
            system?.SendPlayerGroups(player);
            player.Tell("guild-admin-disbanded-notice", group.Name);
        }
    }

    public IEnumerable<PlayerGroup> All => data.PlayerGroupsById.Values.Where(group => !group.CreatedByPrivateMessage).OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase);

    public bool IsNameFree(string name) => data.GetPlayerGroupByName(name) == null;

    public bool KnowsInvites => system != null;

    public bool IsInvited(int id, string uid) => invites.ContainsKey($"{id}-{uid}");

    /// <summary>The game keeps an invitation after it was accepted, so a kicked player could come back with it.</summary>
    public void RemoveInvite(int id, string uid) => invites.Remove($"{id}-{uid}");

    /// <summary>Groups that invited this player.</summary>
    public IEnumerable<PlayerGroup> InvitesFor(string uid)
        => data.PlayerGroupsById.Values.Where(group => IsInvited(group.Uid, uid) && !Contains(group.Uid, uid)).OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase);

    public void RemoveUsedInvites(IServerPlayer player)
    {
        foreach (int id in player.ServerData.PlayerGroupMemberships.Keys) RemoveInvite(id, player.PlayerUID);
    }

    /// <summary>Runs /group as this player, inside the chat of the group, so the game knows which one is meant. The game checks all its privileges.</summary>
    /// <returns>An empty text, or what went wrong in the language of the player.</returns>
    public string Run(IServerPlayer player, int id, string arguments)
    {
        var result = TextCommandResult.Error("");
        bool wasRunning = IsRunning;
        IsRunning = true;
        try
        {
            api.ChatCommands.Execute("group", new TextCommandCallingArgs
            {
                Caller = Caller.FromPlayer(player, id),
                RawArgs = new CmdArgs(arguments)
            }, answer => result = answer);
        }
        finally
        {
            IsRunning = wasRunning;
        }

        if (result.Status == EnumCommandStatus.Success) return "";
        string message = result.StatusMessage ?? "";
        return message == "" ? player.Translate("guild-failed") : Lang.GetL(player.LanguageCode, message, result.MessageParams ?? []);
    }

    /// <summary>The same with the rights of an owner, for members whose rank allows more than the game knows. Check the rank before.</summary>
    public string RunAsOwner(IServerPlayer player, int id, string arguments)
    {
        var level = LevelOf(player.PlayerUID, id);
        SetLevel(player.PlayerUID, id, EnumPlayerGroupMemberShip.Owner);
        try
        {
            return Run(player, id, arguments);
        }
        finally
        {
            SetLevel(player.PlayerUID, id, level);
        }
    }
}
