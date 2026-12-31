using System;
using System.Collections.Generic;
using System.Linq;
using TrksGuilds.Guild;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Answer = (bool Success, string Text);

namespace TrksGuilds.Claims;

/// <summary>
/// The server side of claims in one place. GuildModule only calls this class, the work is done by
/// GuildClaims (reads and shares claims), ClaimEditor (marks new ones) and ClosedClaims (closes them when somebody leaves).
/// </summary>
public class ClaimsModule
{
    /// <summary>The words behind "/guild land".</summary>
    public static readonly string[] AccessWords = ["none", "use", "build"];

    private readonly ICoreServerAPI api;
    private readonly GuildConfig config;
    private readonly GameGroups groups;
    private readonly GuildStore store;
    private readonly Guilds guilds;
    private readonly GuildClaims claims;
    private readonly ClaimEditor editor;
    private readonly ClosedClaims closed;

    // Only valid during one refresh, so the claims are not collected again for every player.
    private List<LandClaim> current = new();

    public ClaimsModule(ICoreServerAPI api, GuildConfig config, GameGroups groups, GuildStore store, Guilds guilds, string mainCommand)
    {
        this.api = api;
        this.config = config;
        this.groups = groups;
        this.store = store;
        this.guilds = guilds;
        claims = new GuildClaims(api, groups, store);
        editor = new ClaimEditor(api, claims, RunLand);
        closed = new ClosedClaims(api, groups, store, claims, mainCommand + " reshare");
        api.Event.OnTestBlockAccessClaim += OnTestAccess;
    }

    public void Dispose() => api.Event.OnTestBlockAccessClaim -= OnTestAccess;

    /// <summary>The game asks this each time somebody uses or changes a block.</summary>
    private EnumWorldAccessResponse OnTestAccess(IPlayer player, BlockSelection selection, EnumBlockAccessFlags access, ref string claimant, LandClaim claim, EnumWorldAccessResponse answer)
    {
        bool isFineClaim = config.Claims && answer == EnumWorldAccessResponse.LandClaimed && claim is { OwnedByPlayerUid: not null, Areas.Count: > 0 };
        return isFineClaim ? ClaimRules.Answer(api.World, selection.Position, access, claims.Permissions.For(claim, player.PlayerUID), ref claimant, answer) : answer;
    }

    /// <summary>Once per second, before the players get their news.</summary>
    public void Refresh()
    {
        current = config.Claims ? claims.OfPlayers.ToList() : new();
        if (!config.Claims) return;
        closed.Check();
        claims.Permissions.Clean(current);
    }

    public void Forget(IServerPlayer player) => editor.Forget(player);

    public ClaimMapState MapFor(IServerPlayer player) => claims.MapFor(player, guilds.ActiveGuild(player), config.ClaimsOnMap ? current : []);

    public ClaimRightsState RightsFor(IServerPlayer player) => claims.RightsFor(player, current);

    public ClaimMarkState MarkFor(IServerPlayer player) => new() { Draft = config.Claims ? editor.StateFor(player) : null };

    public ClaimsState StateFor(IServerPlayer player) => new()
    {
        IsOn = config.Claims,
        MayClaim = claims.MayClaim(player),
        List = config.Claims ? claims.ListFor(player) : new(),
        Draft = editor.StateFor(player)
    };

    /// <summary>Does what the player clicked in the tab for claims.</summary>
    public Answer Run(IServerPlayer player, int guild, GuildRequest request, string name)
    {
        if (!config.Claims) return Fail(player, "claim-off");
        if (!guilds.IsMember(guild, player.PlayerUID)) return Fail(player, "guild-notallowed");
        var rights = (ClaimRights)request.Value;
        string receiver = (request.Receiver ?? "").Trim();
        switch (request.Action)
        {
            case GuildAction.ShareClaim:
                return ClaimReceiver.Read(receiver) is { } chosen && IsKnown(player, guild, chosen) ? Share(player, name, chosen, rights) : Fail(player, "guild-failed");

            case GuildAction.ShareClaimWithPlayer:
                if (groups.UidOf(receiver) is not { } uid) return Fail(player, "claim-noplayer", receiver);
                return uid == player.PlayerUID ? Fail(player, "claim-notself") : Share(player, name, ClaimReceiver.ForPlayer(uid), rights);

            case GuildAction.ClaimRename:
                return claims.MayClaim(player) ? editor.Rename(player, name, receiver) : Fail(player, "claim-notallowed");

            case GuildAction.ShowClaim:
                var shown = claims.OfPlayers.FirstOrDefault(claim => GuildClaims.KeyOf(claim) == name);
                bool mayKnow = shown != null && (shown.OwnedByPlayerUid == player.PlayerUID || claims.Permissions.For(shown, player.PlayerUID, withEveryone: false) != ClaimRights.None);
                return mayKnow ? editor.Show(player, shown!) : Fail(player, "claim-gone");

            default:
                return editor.Run(player, request, name, key => rights == ClaimRights.None ? "" : " " + Share(player, key, ClaimReceiver.ForGuild(guild), rights).Text);
        }
    }

    /// <summary>Whether the window offers this one: the own guild with its ranks, allies, everybody, and players who are already there.</summary>
    private bool IsKnown(IServerPlayer player, int guild, ClaimReceiver receiver) => receiver.Kind switch
    {
        ClaimReceiver.GuildKind => receiver.Guild == guild || store.AreAllied(guild, receiver.Guild),
        ClaimReceiver.RankKind => receiver.Guild == guild && store.Find(guild)!.Ranks.Exists(rank => rank.Id == receiver.Rank),
        ClaimReceiver.PlayerKind => receiver.Player != player.PlayerUID && groups.NameOf(receiver.Player) != "",
        _ => true
    };

    /// <summary>"/guild land": shares the claim the player stands in. This also works without the mod in the own game.</summary>
    public Answer ShareHere(IServerPlayer player, string word)
    {
        if (!config.Claims) return Fail(player, "claim-off");
        int guild = guilds.ActiveGuild(player);
        if (guild == 0) return Fail(player, "guild-chat-none");

        var here = claims.OfPlayers.FirstOrDefault(claim => claim.PositionInside(player.Entity.Pos.AsBlockPos));
        if (here == null) return Fail(player, "claim-none-here");
        if (here.OwnedByPlayerUid != player.PlayerUID) return Fail(player, "claim-not-yours");
        return Share(player, GuildClaims.KeyOf(here), ClaimReceiver.ForGuild(guild), word switch { "use" => ClaimRights.Use, "build" => ClaimRights.All, _ => ClaimRights.None });
    }

    /// <summary>Behind the links in the chat after a claim was closed.</summary>
    public Answer Reshare(IServerPlayer player, int id, bool on) => config.Claims ? closed.Share(player, id, on) : Fail(player, "claim-off");

    public IEnumerable<string> SampleNotices(IServerPlayer reader) => closed.Samples(reader);

    private Answer Share(IServerPlayer player, string key, ClaimReceiver receiver, ClaimRights rights)
    {
        if (!claims.MayClaim(player)) return Fail(player, "claim-notallowed");
        if (claims.FindOwn(player, key) is not { } claim) return Fail(player, "claim-gone");
        if ((rights & ~ClaimRights.All) != 0) return Fail(player, "guild-failed");
        if (receiver.Kind == ClaimReceiver.EveryoneKind && rights.HasFlag(ClaimRights.Build)) return Fail(player, "claim-everyone-build");

        claims.Permissions.Set(claim, receiver, rights);
        claims.SendAll();
        string name = receiver.Kind switch
        {
            ClaimReceiver.GuildKind => groups.Find(receiver.Guild)?.Name ?? "?",
            ClaimReceiver.RankKind => player.Translate("claim-from-rank", Guilds.RankName(player, store.Find(receiver.Guild)!.Ranks.Find(rank => rank.Id == receiver.Rank)!)),
            ClaimReceiver.PlayerKind => groups.NameOf(receiver.Player),
            _ => player.Translate("claim-everyone")
        };
        return rights == ClaimRights.None
            ? (true, player.Translate("claim-done-none", name))
            : (true, player.Translate("claim-done", name, string.Join(", ", RightNames(player, rights))));
    }

    private static IEnumerable<string> RightNames(IServerPlayer player, ClaimRights rights)
        => rights.HasFlag(ClaimRights.Build) ? [player.Translate("claim-short-build")]
            : ClaimRules.SingleRights.Where(right => rights.HasFlag(right)).Select(right => player.Translate("claim-short-" + right.ToString().ToLowerInvariant()));

    /// <summary>Runs /land as this player. The game checks all its rules.</summary>
    /// <returns>If it went wrong, the reason in the language of the player.</returns>
    private (bool Success, string Error) RunLand(IServerPlayer player, string arguments)
    {
        var result = TextCommandResult.Error("");
        api.ChatCommands.Execute("land", new TextCommandCallingArgs
        {
            Caller = Caller.FromPlayer(player),
            RawArgs = new CmdArgs(arguments)
        }, answer => result = answer);
        if (result.Status == EnumCommandStatus.Success) return (true, "");
        string message = result.StatusMessage ?? "";
        return (false, message == "" ? "" : Lang.GetL(player.LanguageCode, message, result.MessageParams ?? []));
    }

    private static Answer Fail(IServerPlayer player, string key, params object[] args) => (false, player.Translate(key, args));
}
