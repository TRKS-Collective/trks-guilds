using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace TrksGuilds.Shared;

/// <summary>Reads the player groups of the game, the ones that /group manages.</summary>
public static class PlayerGroups
{
    /// <summary>All groups of the player, without the ones the game creates for private messages.</summary>
    public static IEnumerable<PlayerGroup> Of(ICoreServerAPI api, IServerPlayer player)
        => api.Groups.PlayerGroupsById.Values.Where(group => !group.CreatedByPrivateMessage && RankOf(player.ServerData, group.Uid) != EnumPlayerGroupMemberShip.None);

    /// <summary>All members, also the ones that are offline.</summary>
    public static IEnumerable<IServerPlayerData> MembersOf(ICoreServerAPI api, int groupId)
        => api.PlayerData.PlayerDataByUid.Values.Where(data => RankOf(data, groupId) != EnumPlayerGroupMemberShip.None);

    public static EnumPlayerGroupMemberShip RankOf(IServerPlayerData data, int groupId)
        => data.PlayerGroupMemberships.TryGetValue(groupId, out var membership) ? membership.Level : EnumPlayerGroupMemberShip.None;
}
