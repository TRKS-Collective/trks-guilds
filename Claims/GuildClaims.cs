using System.Collections.Generic;
using System.Linq;
using TrksGuilds.Guild;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.Server;

namespace TrksGuilds.Claims;

/// <summary>
/// Reads the land claims of the game and shares them with guilds. Sharing sets the same permission as "/land claim grantgroup", so the
/// game itself checks who may do what, and /land shows and changes the same. A claim always belongs to one player, never to a guild.
/// </summary>
public class GuildClaims
{
    /// <summary>The colour on the map for own claims that are not shared: white.</summary>
    private const int NotSharedColor = 7;

    private readonly ICoreServerAPI api;
    private readonly GameGroups groups;
    private readonly GuildStore store;

    public GuildClaims(ICoreServerAPI api, GameGroups groups, GuildStore store)
    {
        this.api = api;
        this.groups = groups;
        this.store = store;
    }

    /// <summary>All claims of players. Leaves out the ones the game makes, for example around traders.</summary>
    public IEnumerable<LandClaim> OfPlayers => api.World.Claims.All.Where(claim => claim.OwnedByPlayerUid != null && claim.Areas.Count > 0);

    /// <summary>The same two rules as in /land claim.</summary>
    public bool MayClaim(IServerPlayer player) => player.HasPrivilege(Privilege.claimland) && api.World.Config.GetBool("allowLandClaiming", true);

    /// <summary>The own claims, in the order and with the numbers of /land list.</summary>
    public List<LandClaim> OwnedBy(IServerPlayer player) => api.World.Claims.All.FindAll(claim => claim.OwnedByPlayerUid == player.PlayerUID);

    /// <summary>For the window: the claims of the player, then those of others that are shared with the guild.</summary>
    public List<ClaimInfo> ListFor(IServerPlayer player, int guild)
    {
        int[] receivers = [guild, .. store.AlliesOf(guild)];
        var own = OwnedBy(player).Select((claim, number) => new ClaimInfo
        {
            Key = KeyOf(claim),
            Number = number,
            Name = claim.Description ?? "",
            Access = receivers.Where(id => AccessOf(claim, id) != ClaimAccess.None).ToDictionary(id => id, id => AccessOf(claim, id))
        });
        var others = OfPlayers
            .Where(claim => claim.OwnedByPlayerUid != player.PlayerUID && AccessOf(claim, guild) != ClaimAccess.None)
            .Select(claim => new ClaimInfo { Key = KeyOf(claim), Name = claim.Description ?? "", Owner = OwnerNameOf(claim), Access = { [guild] = AccessOf(claim, guild) } })
            .OrderBy(claim => claim.Owner).ThenBy(claim => claim.Name);
        return [.. own, .. others];
    }

    /// <summary>For the map: the same claims, coloured by guild.</summary>
    /// <param name="claims">OfPlayers as a list, because this runs for every player.</param>
    /// <param name="guild">The guild of the player, or 0. Then only the own claims remain.</param>
    public ClaimMapState MapFor(IServerPlayer player, int guild, IReadOnlyList<LandClaim> claims)
    {
        var map = new ClaimMapState();
        foreach (var claim in claims)
        {
            bool isOwn = claim.OwnedByPlayerUid == player.PlayerUID;
            bool isShared = guild != 0 && AccessOf(claim, guild) != ClaimAccess.None;
            if (!isOwn && !isShared) continue;

            // Claims of allies get the colour of their guild.
            int from = guild;
            if (!isOwn && !IsMember(guild, claim)) from = store.AlliesOf(guild).FirstOrDefault(ally => IsMember(ally, claim), guild);
            map.Claims.Add(new MapClaim
            {
                Name = claim.Description ?? "",
                Owner = isOwn ? "" : OwnerNameOf(claim),
                Color = isShared ? store.ColorOf(from) : NotSharedColor,
                Edges = claim.Areas.SelectMany(area => new[] { area.MinX, area.MinZ, area.MaxX, area.MaxZ }).ToList()
            });
        }
        return map;
    }

    /// <summary>Shares an own claim or takes that back. Returns false if the player has no such claim (any more).</summary>
    public bool Share(IServerPlayer player, string key, int guild, ClaimAccess access)
    {
        if (FindOwn(player, key) is not { } claim) return false;
        if (access == ClaimAccess.None) claim.PermittedPlayerGroupIds.Remove(guild);
        else claim.PermittedPlayerGroupIds[guild] = FlagsOf(access);
        SendAll();
        return true;
    }

    public LandClaim? FindOwn(IServerPlayer player, string key) => OwnedBy(player).Find(claim => claim.Areas.Count > 0 && KeyOf(claim) == key);

    // Claims have no id. They cannot overlap, so a corner of the first area is unique.
    public static string KeyOf(LandClaim claim) => $"{claim.Areas[0].MinX}/{claim.Areas[0].MinY}/{claim.Areas[0].MinZ}";

    public static ClaimAccess AccessOf(LandClaim claim, int guild)
    {
        var flags = claim.PermittedPlayerGroupIds.GetValueOrDefault(guild);
        if (flags.HasFlag(EnumBlockAccessFlags.BuildOrBreak)) return ClaimAccess.Build;
        if (flags.HasFlag(EnumBlockAccessFlags.Use)) return ClaimAccess.Use;
        return flags.HasFlag(EnumBlockAccessFlags.Traverse) ? ClaimAccess.Walk : ClaimAccess.None;
    }

    /// <summary>Clients check claims themselves too, so everybody has to know. The mod API only does this for new and removed claims.</summary>
    public void SendAll() => (api.World.Claims as ServerWorldMap)?.BroadcastClaims(api.World.Claims.All, null);

    private bool IsMember(int guild, LandClaim claim) => store.Find(guild)?.Members.ContainsKey(claim.OwnedByPlayerUid) == true;

    /// <summary>The game itself remembers only names such as "Player Alva".</summary>
    public string OwnerNameOf(LandClaim claim) => groups.NameOf(claim.OwnedByPlayerUid) is { Length: > 0 } name ? name : claim.LastKnownOwnerName ?? "?";

    private static EnumBlockAccessFlags FlagsOf(ClaimAccess access) => access switch
    {
        ClaimAccess.Build => EnumBlockAccessFlags.BuildOrBreak | EnumBlockAccessFlags.Use | EnumBlockAccessFlags.Traverse,
        ClaimAccess.Use => EnumBlockAccessFlags.Use | EnumBlockAccessFlags.Traverse,
        ClaimAccess.Walk => EnumBlockAccessFlags.Traverse,
        _ => EnumBlockAccessFlags.None
    };
}
