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
    }

    /// <summary>Once per second, before the players get their news.</summary>
    public void Refresh()
    {
        if (config.Claims) closed.Check();
        current = config is { Claims: true, ClaimsOnMap: true } ? claims.OfPlayers.ToList() : new();
    }

    public void Forget(IServerPlayer player) => editor.Forget(player);

    public ClaimMapState MapFor(IServerPlayer player) => claims.MapFor(player, guilds.ActiveGuild(player), current);

    public ClaimsState StateFor(IServerPlayer player, int guild) => new()
    {
        IsOn = config.Claims,
        MayClaim = claims.MayClaim(player),
        List = config.Claims ? claims.ListFor(player, guild) : new(),
        Draft = editor.StateFor(player)
    };

    /// <summary>Does what the player clicked in the tab for claims.</summary>
    public Answer Run(IServerPlayer player, int guild, GuildRequest request, string name)
    {
        if (!config.Claims) return Fail(player, "claim-off");
        if (!guilds.IsMember(guild, player.PlayerUID)) return Fail(player, "guild-notallowed");
        var access = (ClaimAccess)request.Value;
        switch (request.Action)
        {
            case GuildAction.ShareClaim:
                bool isReceiver = request.TargetId == guild || store.AreAllied(guild, request.TargetId);
                return isReceiver && Enum.IsDefined(access) ? Share(player, name, request.TargetId, access) : Fail(player, "guild-failed");

            case GuildAction.ShowClaim:
                var shown = claims.OfPlayers.FirstOrDefault(claim => GuildClaims.KeyOf(claim) == name);
                bool mayKnow = shown != null && (shown.OwnedByPlayerUid == player.PlayerUID || GuildClaims.AccessOf(shown, guild) != ClaimAccess.None);
                return mayKnow ? editor.Show(player, shown!) : Fail(player, "claim-gone");

            default:
                return editor.Run(player, request.Action, name, request.Value, key =>
                    access is ClaimAccess.Use or ClaimAccess.Build ? " " + Share(player, key, guild, access).Text : "");
        }
    }

    /// <summary>"/guild land": shares the claim the player stands in. This also works without the mod in the own game.</summary>
    public Answer ShareHere(IServerPlayer player, string word)
    {
        if (!config.Claims) return Fail(player, "claim-off");
        int guild = guilds.ActiveGuild(player);
        if (guild == 0) return Fail(player, "guild-chat-none");

        var here = claims.OfPlayers.FirstOrDefault(claim => claim.PositionInside(player.Entity.Pos.AsBlockPos));
        if (here == null) return Fail(player, "claim-none-here");
        if (here.OwnedByPlayerUid != player.PlayerUID) return Fail(player, "claim-not-yours");
        return Share(player, GuildClaims.KeyOf(here), guild, word switch { "use" => ClaimAccess.Use, "build" => ClaimAccess.Build, _ => ClaimAccess.None });
    }

    /// <summary>Behind the links in the chat after a claim was closed.</summary>
    public Answer Reshare(IServerPlayer player, int id, bool on) => config.Claims ? closed.Share(player, id, on) : Fail(player, "claim-off");

    public IEnumerable<string> SampleNotices(IServerPlayer reader) => closed.Samples(reader);

    private Answer Share(IServerPlayer player, string key, int guild, ClaimAccess access)
    {
        if (!claims.MayClaim(player)) return Fail(player, "claim-notallowed");
        if (!claims.Share(player, key, guild, access)) return Fail(player, "claim-gone");
        return (true, player.Translate("claim-done-" + access.ToString().ToLowerInvariant(), groups.Find(guild)?.Name ?? "?"));
    }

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
