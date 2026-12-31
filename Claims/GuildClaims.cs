using System.Collections.Generic;
using System.Linq;
using TrksGuilds.Guild;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.Server;

namespace TrksGuilds.Claims;

/// <summary>
/// Reads the land claims of the game and shares them with guilds. ClaimPermissions knows what is shared.
/// A claim always belongs to one player, never to a guild.
/// </summary>
public class GuildClaims
{
    /// <summary>The colour on the map for claims that are not shared with the guild: white.</summary>
    private const int NotSharedColor = 7;

    private readonly ICoreServerAPI api;
    private readonly GameGroups groups;
    private readonly GuildStore store;

    public ClaimPermissions Permissions { get; }

    public GuildClaims(ICoreServerAPI api, GameGroups groups, GuildStore store)
    {
        this.api = api;
        this.groups = groups;
        this.store = store;
        Permissions = new ClaimPermissions(api, groups, store);
    }

    /// <summary>All claims of players. Leaves out the ones the game makes, for example around traders.</summary>
    public IEnumerable<LandClaim> OfPlayers => api.World.Claims.All.Where(claim => claim.OwnedByPlayerUid != null && claim.Areas.Count > 0);

    /// <summary>The same two rules as in /land claim.</summary>
    public bool MayClaim(IServerPlayer player) => player.HasPrivilege(Privilege.claimland) && api.World.Config.GetBool("allowLandClaiming", true);

    /// <summary>The own claims, in the order and with the numbers of /land list.</summary>
    public List<LandClaim> OwnedBy(IServerPlayer player) => api.World.Claims.All.FindAll(claim => claim.OwnedByPlayerUid == player.PlayerUID);

    /// <summary>For the window: the claims of the player, then those of others where the player has rights.</summary>
    public List<ClaimInfo> ListFor(IServerPlayer player)
    {
        var mine = OwnedBy(player).Select((claim, number) => (claim, number)).Where(entry => entry.claim.Areas.Count > 0).Select(own => new ClaimInfo
        {
            Key = KeyOf(own.claim),
            Number = own.number,
            Name = own.claim.Description ?? "",
            Grants = Permissions.All(own.claim).Select(entry => new ClaimGrant { Receiver = entry.Receiver.ToString(), Name = NameOf(entry.Receiver), Rights = entry.Rights }).ToList()
        });
        var others = OfPlayers
            .Where(claim => claim.OwnedByPlayerUid != player.PlayerUID)
            .Select(claim => new ClaimInfo { Key = KeyOf(claim), Name = claim.Description ?? "", Owner = OwnerNameOf(claim), OwnRights = Permissions.For(claim, player.PlayerUID, withEveryone: false) })
            .Where(claim => claim.OwnRights != ClaimRights.None)
            .OrderBy(claim => claim.Owner).ThenBy(claim => claim.Name);
        return [.. mine, .. others];
    }

    /// <summary>The name of the guild or the player. Ranks are only named in the window, because every reader has another language.</summary>
    private string NameOf(ClaimReceiver receiver) => receiver.Kind switch
    {
        ClaimReceiver.PlayerKind => groups.NameOf(receiver.Player),
        ClaimReceiver.EveryoneKind => "",
        _ => groups.Find(receiver.Guild)?.Name ?? "?"
    };

    /// <summary>For the game of a player, which checks claims itself too: what this mod allows there in addition.</summary>
    public ClaimRightsState RightsFor(IServerPlayer player, IReadOnlyList<LandClaim> claims) => new()
    {
        Claims = claims
            .Where(claim => claim.OwnedByPlayerUid != player.PlayerUID)
            .Select(claim => new ClaimRight { Key = KeyOf(claim), Rights = Permissions.For(claim, player.PlayerUID) })
            .Where(right => right.Rights != ClaimRights.None)
            .ToList()
    };

    /// <summary>For the map: the same claims, coloured by guild. White if they have nothing to do with it.</summary>
    /// <param name="claims">OfPlayers as a list, because this runs for every player.</param>
    /// <param name="guild">The guild of the player, or 0. Then only the own claims remain.</param>
    public ClaimMapState MapFor(IServerPlayer player, int guild, IReadOnlyList<LandClaim> claims)
    {
        var map = new ClaimMapState();
        foreach (var claim in claims)
        {
            bool isOwn = claim.OwnedByPlayerUid == player.PlayerUID;
            bool isShared = guild != 0 && Permissions.IsSharedWith(claim, guild);
            if (!isOwn && Permissions.For(claim, player.PlayerUID, withEveryone: false) == ClaimRights.None) continue;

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

    public LandClaim? FindOwn(IServerPlayer player, string key) => OwnedBy(player).Find(claim => claim.Areas.Count > 0 && KeyOf(claim) == key);

    // Claims have no id. They cannot overlap, so a corner of the first area is unique.
    public static string KeyOf(LandClaim claim) => $"{claim.Areas[0].MinX}/{claim.Areas[0].MinY}/{claim.Areas[0].MinZ}";

    /// <summary>Clients check claims themselves too, so everybody has to know. The mod API only does this for new and removed claims.</summary>
    public void SendAll() => (api.World.Claims as ServerWorldMap)?.BroadcastClaims(api.World.Claims.All, null);

    private bool IsMember(int guild, LandClaim claim) => store.Find(guild)?.Members.ContainsKey(claim.OwnedByPlayerUid) == true;

    /// <summary>The game itself remembers only names such as "Player Alva".</summary>
    public string OwnerNameOf(LandClaim claim) => groups.NameOf(claim.OwnedByPlayerUid) is { Length: > 0 } name ? name : claim.LastKnownOwnerName ?? "?";
}
