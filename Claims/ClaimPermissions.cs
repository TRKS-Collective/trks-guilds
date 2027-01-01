using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using TrksGuilds.Guild;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace TrksGuilds.Claims;

/// <summary>
/// Somebody who can get rights on a claim: a guild, a rank of a guild together with all ranks above it, a single player, or everybody.
/// Saved and sent as the text it makes with ToString, for example "rank:12:3".
/// </summary>
public readonly record struct ClaimReceiver(string Kind, int Guild = 0, int Rank = 0, string Player = "")
{
    public const string GuildKind = "guild", RankKind = "rank", PlayerKind = "player", EveryoneKind = "everyone";

    public static readonly ClaimReceiver Everyone = new(EveryoneKind);

    public static ClaimReceiver ForGuild(int guild) => new(GuildKind, guild);

    public static ClaimReceiver ForRank(int guild, int rank) => new(RankKind, guild, rank);

    public static ClaimReceiver ForPlayer(string uid) => new(PlayerKind, Player: uid);

    public override string ToString() => Kind switch
    {
        GuildKind => $"{Kind}:{Guild}",
        RankKind => $"{Kind}:{Guild}:{Rank}",
        PlayerKind => $"{Kind}:{Player}",
        _ => Kind
    };

    public static ClaimReceiver? Read(string text)
    {
        string[] parts = text.Split(':', 2);
        string rest = parts.Length > 1 ? parts[1] : "";
        switch (parts[0])
        {
            case EveryoneKind:
                return Everyone;
            case PlayerKind when rest != "":
                return ForPlayer(rest);
            case GuildKind when int.TryParse(rest, out int guild):
                return ForGuild(guild);
            case RankKind:
                string[] ids = rest.Split(':');
                return ids.Length == 2 && int.TryParse(ids[0], out int id) && int.TryParse(ids[1], out int rank) ? ForRank(id, rank) : null;
            default:
                return null;
        }
    }
}

/// <summary>The rights on one claim, by receiver.</summary>
[ProtoContract]
public class SavedRights
{
    [ProtoMember(1)] public Dictionary<string, ClaimRights> ByReceiver { get; set; } = new();
}

/// <summary>
/// Knows who may do what on the claims of players. The permissions of the game always count. What is finer than those is saved here, and
/// only as long as it fits to them: whoever changes a permission with /land gets exactly that.
/// </summary>
public class ClaimPermissions
{
    private const string StorageKey = "trksguilds:claimrights";

    private readonly GameGroups groups;
    private readonly GuildStore store;
    private Dictionary<string, SavedRights> saved = new();

    public ClaimPermissions(ICoreServerAPI api, GameGroups groups, GuildStore store)
    {
        this.groups = groups;
        this.store = store;

        // Stays subscribed: on shutdown the game disposes the mods first and saves the world after that.
        api.Event.SaveGameLoaded += () => saved = api.WorldManager.SaveGame.GetData<Dictionary<string, SavedRights>?>(StorageKey, null) ?? new();
        api.Event.GameWorldSave += () => api.WorldManager.SaveGame.StoreData(StorageKey, SerializerUtil.Serialize(saved));
    }

    /// <summary>Forgets claims that do not exist any more, so a new one at the same place starts without rights.</summary>
    public void Clean(IEnumerable<LandClaim> claims)
    {
        if (saved.Count == 0) return;
        var keys = claims.Select(GuildClaims.KeyOf).ToHashSet();
        foreach (string key in saved.Keys.Where(key => !keys.Contains(key)).ToList()) saved.Remove(key);
    }

    public ClaimRights Of(LandClaim claim, ClaimReceiver receiver)
    {
        var fine = Saved(claim, receiver);

        // Taking a claim away from a guild also takes it away from its ranks.
        if (receiver.Kind == ClaimReceiver.RankKind) return claim.PermittedPlayerGroupIds.ContainsKey(receiver.Guild) ? fine : ClaimRights.None;
        if (FlagsOf(claim, receiver) is not { } flags) return ClaimRights.None;
        return ClaimRules.FlagsOf(fine) == flags ? fine : ClaimRules.FromFlags(flags);
    }

    /// <summary>The caller has to send the claims to the players after that.</summary>
    public void Set(LandClaim claim, ClaimReceiver receiver, ClaimRights rights)
    {
        if (rights.HasFlag(ClaimRights.Build)) rights = ClaimRights.All;
        string key = GuildClaims.KeyOf(claim);
        if (!saved.TryGetValue(key, out var entry)) saved[key] = entry = new SavedRights();

        // The guild had no access any more, so what its ranks could do before that is over.
        if (receiver.Guild != 0 && !claim.PermittedPlayerGroupIds.ContainsKey(receiver.Guild))
        {
            foreach (var rank in RanksOf(receiver.Guild)) entry.ByReceiver.Remove(ClaimReceiver.ForRank(receiver.Guild, rank.Id).ToString());
        }
        if (rights == ClaimRights.None) entry.ByReceiver.Remove(receiver.ToString());
        else entry.ByReceiver[receiver.ToString()] = rights;

        var flags = ClaimRules.FlagsOf(rights);
        switch (receiver.Kind)
        {
            case ClaimReceiver.GuildKind:
                claim.PermittedPlayerGroupIds[receiver.Guild] = flags;
                break;
            case ClaimReceiver.RankKind:
                claim.PermittedPlayerGroupIds.TryAdd(receiver.Guild, EnumBlockAccessFlags.None);
                break;
            case ClaimReceiver.PlayerKind when rights == ClaimRights.None:
                claim.PermittedPlayerUids.Remove(receiver.Player);
                claim.PermittedPlayerLastKnownPlayerName.Remove(receiver.Player);
                break;
            case ClaimReceiver.PlayerKind:
                claim.PermittedPlayerUids[receiver.Player] = flags;
                claim.PermittedPlayerLastKnownPlayerName[receiver.Player] = groups.NameOf(receiver.Player);
                break;
            default:
                claim.AllowUseEveryone = flags.HasFlag(EnumBlockAccessFlags.Use);
                claim.AllowTraverseEveryone = flags.HasFlag(EnumBlockAccessFlags.Traverse);
                break;
        }

        // Nobody in the guild has a right any more.
        if (receiver.Guild != 0 && !IsSharedWith(claim, receiver.Guild)) claim.PermittedPlayerGroupIds.Remove(receiver.Guild);
        if (entry.ByReceiver.Count == 0) saved.Remove(key);
    }

    /// <summary>Takes the claim away from a guild, but remembers what it and its ranks could do.</summary>
    public static void Close(LandClaim claim, int guild) => claim.PermittedPlayerGroupIds.Remove(guild);

    /// <summary>Gives a guild and its ranks back what they had before Close.</summary>
    public void Reopen(LandClaim claim, int guild, ClaimRights rights)
    {
        claim.PermittedPlayerGroupIds.TryAdd(guild, EnumBlockAccessFlags.None);
        Set(claim, ClaimReceiver.ForGuild(guild), rights);
    }

    /// <summary>The key of a claim is made from its first area, and that can change when the game saves it again.</summary>
    public void Move(string oldKey, LandClaim claim)
    {
        string key = GuildClaims.KeyOf(claim);
        if (key != oldKey && saved.Remove(oldKey, out var entry)) saved[key] = entry;
    }

    /// <summary>Everybody with rights on this claim. Leaves out ranks that were deleted.</summary>
    public IEnumerable<(ClaimReceiver Receiver, ClaimRights Rights)> All(LandClaim claim)
    {
        IEnumerable<ClaimReceiver> receivers =
        [
            .. claim.PermittedPlayerGroupIds.Keys.SelectMany(guild => RanksOf(guild).Select(rank => ClaimReceiver.ForRank(guild, rank.Id)).Prepend(ClaimReceiver.ForGuild(guild))),
            .. claim.PermittedPlayerUids.Keys.Select(ClaimReceiver.ForPlayer),
            ClaimReceiver.Everyone
        ];
        return receivers.Select(receiver => (receiver, Of(claim, receiver))).Where(entry => entry.Item2 != ClaimRights.None);
    }

    /// <summary>Whether the guild or one of its ranks has any right.</summary>
    public bool IsSharedWith(LandClaim claim, int guild)
        => claim.PermittedPlayerGroupIds.ContainsKey(guild)
            && (Of(claim, ClaimReceiver.ForGuild(guild)) != ClaimRights.None || RanksOf(guild).Any(rank => Of(claim, ClaimReceiver.ForRank(guild, rank.Id)) != ClaimRights.None));

    /// <summary>All that a player who is not the owner may do there, no matter why.</summary>
    /// <param name="withEveryone">False leaves out what everybody may do.</param>
    public ClaimRights For(LandClaim claim, string uid, bool withEveryone = true)
    {
        var rights = Of(claim, ClaimReceiver.ForPlayer(uid));
        if (withEveryone) rights |= Of(claim, ClaimReceiver.Everyone);
        foreach (int guild in claim.PermittedPlayerGroupIds.Keys)
        {
            if (!groups.Contains(guild, uid)) continue;
            rights |= Of(claim, ClaimReceiver.ForGuild(guild));
            if (store.Find(guild)?.Members.ContainsKey(uid) != true) continue; // Guests have no rank.

            // Ranks go from high to low. A rank gets what was given to it and to the ones below it.
            var ranks = RanksOf(guild);
            int own = groups.Find(guild)?.OwnerUID == uid ? 0 : ranks.IndexOf(store.Find(guild)!.RankOf(uid));
            foreach (var rank in ranks.Skip(own)) rights |= Of(claim, ClaimReceiver.ForRank(guild, rank.Id));
        }
        return rights;
    }

    private List<GuildRank> RanksOf(int guild) => store.Find(guild)?.Ranks ?? [];

    private ClaimRights Saved(LandClaim claim, ClaimReceiver receiver)
        => saved.TryGetValue(GuildClaims.KeyOf(claim), out var entry) ? entry.ByReceiver.GetValueOrDefault(receiver.ToString()) : ClaimRights.None;

    /// <summary>The permission in the game, or null if there is none at all.</summary>
    private static EnumBlockAccessFlags? FlagsOf(LandClaim claim, ClaimReceiver receiver)
    {
        EnumBlockAccessFlags flags;
        switch (receiver.Kind)
        {
            case ClaimReceiver.GuildKind: return claim.PermittedPlayerGroupIds.TryGetValue(receiver.Guild, out flags) ? flags : null;
            case ClaimReceiver.PlayerKind: return claim.PermittedPlayerUids.TryGetValue(receiver.Player, out flags) ? flags : null;
            default:
                if (claim.AllowUseEveryone) return EnumBlockAccessFlags.Use | EnumBlockAccessFlags.Traverse;
                return claim.AllowTraverseEveryone ? EnumBlockAccessFlags.Traverse : EnumBlockAccessFlags.None;
        }
    }
}
