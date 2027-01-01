using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using TrksGuilds.Guild;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Answer = (bool Success, string Text);

namespace TrksGuilds.Claims;

/// <summary>Saved as a number, so only add new ones at the end.</summary>
public enum CloseReason
{
    /// <summary>The owner of the claim left the guild or was removed.</summary>
    Left = 0,
    /// <summary>The guild of the owner is no longer allied, or the owner is no longer in it.</summary>
    AllianceEnded = 1,
    Disbanded = 2
}

/// <summary>A claim that was closed for a guild. Kept for some days, so players who are offline get to know it too.</summary>
[ProtoContract]
public class ClosedClaim
{
    [ProtoMember(1)] public int Id { get; set; }
    [ProtoMember(2)] public string OwnerUid { get; set; } = "";
    [ProtoMember(3)] public string ClaimKey { get; set; } = "";
    [ProtoMember(4)] public string ClaimName { get; set; } = "";
    [ProtoMember(5)] public int GuildId { get; set; }
    [ProtoMember(6)] public string GuildName { get; set; } = "";

    [ProtoMember(8)] public CloseReason Reason { get; set; }

    /// <summary>The leader of the guild. Empty if nobody has to be told.</summary>
    [ProtoMember(9)] public string LeaderUid { get; set; } = "";
    [ProtoMember(10)] public bool OwnerKnows { get; set; }
    [ProtoMember(11)] public bool LeaderKnows { get; set; }

    /// <summary>In UTC ticks.</summary>
    [ProtoMember(12)] public long Time { get; set; }

    /// <summary>What the guild was allowed to do. Its ranks are still in ClaimPermissions.</summary>
    [ProtoMember(13)] public ClaimRights Rights { get; set; }
}

[ProtoContract]
public class ShareMemory
{
    /// <summary>"claim|guild" of all claims that are shared with the guild of the owner (true) or with an ally (false).</summary>
    [ProtoMember(1)] public Dictionary<string, bool> Active { get; set; } = new();
    [ProtoMember(2)] public List<ClosedClaim> Closed { get; set; } = new();

    /// <summary>Names of the guilds, because a disbanded one can no longer be asked.</summary>
    [ProtoMember(3)] public Dictionary<int, string> GuildNames { get; set; } = new();
}

/// <summary>
/// Closes a claim for a guild as soon as its owner has nothing to do with that guild any more, and tells the owner and the leader. The
/// owner decides if it is shared again. Claims that were shared with a foreign group on purpose, with /land, stay as they are.
/// </summary>
public class ClosedClaims
{
    private const string StorageKey = "trksguilds:claimshares";
    private const int KeepDays = 14;

    private readonly ICoreServerAPI api;
    private readonly GameGroups groups;
    private readonly GuildStore store;
    private readonly GuildClaims claims;
    private readonly string shareCommand;
    private ShareMemory memory = new();

    /// <param name="shareCommand">The command behind the link in the chat, without the slash. It gets the id and "on" or "off".</param>
    public ClosedClaims(ICoreServerAPI api, GameGroups groups, GuildStore store, GuildClaims claims, string shareCommand)
    {
        this.api = api;
        this.groups = groups;
        this.store = store;
        this.claims = claims;
        this.shareCommand = shareCommand;

        // Stays subscribed: on shutdown the game disposes the mods first and saves the world after that.
        api.Event.SaveGameLoaded += () => memory = api.WorldManager.SaveGame.GetData<ShareMemory?>(StorageKey, null) ?? new();
        api.Event.GameWorldSave += () =>
        {
            memory.Closed.RemoveAll(closed => (DateTime.UtcNow - new DateTime(closed.Time, DateTimeKind.Utc)).TotalDays > KeepDays);
            api.WorldManager.SaveGame.StoreData(StorageKey, SerializerUtil.Serialize(memory));
        };
    }

    /// <summary>Members leave in many ways, also with commands of the game or of admins, so this compares once per second.</summary>
    public void Check()
    {
        var active = new Dictionary<string, bool>();
        var names = new Dictionary<int, string>();
        bool changed = false;
        foreach (var claim in claims.OfPlayers.Where(claim => claim.PermittedPlayerGroupIds.Count > 0))
        {
            string owner = claim.OwnedByPlayerUid;
            foreach (int guild in claim.PermittedPlayerGroupIds.Keys.ToList())
            {
                string entry = $"{GuildClaims.KeyOf(claim)}|{guild}";
                var group = store.IsGuild(guild) ? groups.Find(guild) : null;
                bool isMember = group != null && IsMember(guild, owner);
                if (isMember || (group != null && store.AlliesOf(guild).Any(ally => IsMember(ally, owner))))
                {
                    active[entry] = isMember;
                    names[guild] = group!.Name;
                    continue;
                }
                if (!memory.Active.TryGetValue(entry, out bool wasMember)) continue;

                memory.Closed.Add(new ClosedClaim
                {
                    Id = api.World.Rand.Next(1, int.MaxValue),
                    OwnerUid = owner,
                    ClaimKey = GuildClaims.KeyOf(claim),
                    ClaimName = claim.Description ?? "",
                    GuildId = guild,
                    GuildName = group?.Name ?? memory.GuildNames.GetValueOrDefault(guild, "?"),
                    Rights = claims.Permissions.Of(claim, ClaimReceiver.ForGuild(guild)),
                    Reason = group == null ? CloseReason.Disbanded : wasMember ? CloseReason.Left : CloseReason.AllianceEnded,
                    LeaderUid = group != null && group.OwnerUID != owner ? group.OwnerUID ?? "" : "",
                    Time = DateTime.UtcNow.Ticks
                });
                ClaimPermissions.Close(claim, guild);
                changed = true;
            }
        }
        memory.Active = active;
        memory.GuildNames = names;
        if (changed) claims.SendAll();
        foreach (var closed in memory.Closed) TellWhoIsOnline(closed);
    }

    /// <summary>The links in the chat: share a closed claim again after all, or take that back.</summary>
    public Answer Share(IServerPlayer player, int id, bool on)
    {
        var closed = memory.Closed.Find(other => other.Id == id && other.OwnerUid == player.PlayerUID);
        if (closed == null || groups.Find(closed.GuildId) is not { } guild) return (false, player.Translate("claim-reshare-gone"));
        if (on && !claims.MayClaim(player)) return (false, player.Translate("claim-notallowed"));
        if (claims.FindOwn(player, closed.ClaimKey) is not { } claim) return (false, player.Translate("claim-gone"));
        if (on) claims.Permissions.Reopen(claim, guild.Uid, closed.Rights);
        else ClaimPermissions.Close(claim, guild.Uid);
        claims.SendAll();
        return on
            ? (true, player.Translate("claim-reshared", Shown(player, closed.ClaimName), guild.Name) + " " + Link(player, id, on: false))
            : (true, player.Translate("claim-done-none", guild.Name));
    }

    /// <summary>For the test mode: what the owner and the leader read, with invented names.</summary>
    public IEnumerable<string> Samples(IServerPlayer reader)
    {
        foreach (var reason in Enum.GetValues<CloseReason>())
        {
            var sample = new ClosedClaim { ClaimName = "Mill", GuildName = "Wolves", Reason = reason };
            yield return OwnerText(reader, sample);
            if (reason != CloseReason.Disbanded) yield return LeaderText(reader, sample, "Alva");
        }
    }

    private void TellWhoIsOnline(ClosedClaim closed)
    {
        if (!closed.OwnerKnows && Online(closed.OwnerUid) is { } owner)
        {
            closed.OwnerKnows = true;
            Tell(owner, OwnerText(owner, closed));
        }
        if (!closed.LeaderKnows && closed.LeaderUid != "" && Online(closed.LeaderUid) is { } leader)
        {
            closed.LeaderKnows = true;
            Tell(leader, LeaderText(leader, closed, groups.NameOf(closed.OwnerUid)));
        }
    }

    private string OwnerText(IServerPlayer owner, ClosedClaim closed)
    {
        string text = owner.Translate("claim-closed-" + TextOf(closed.Reason), Shown(owner, closed.ClaimName), closed.GuildName);
        return closed.Reason == CloseReason.Disbanded ? text : $"{text} {owner.Translate("claim-closed-ask")} {Link(owner, closed.Id, on: true)}";
    }

    private static string LeaderText(IServerPlayer leader, ClosedClaim closed, string owner)
        => leader.Translate("claim-closed-leader-" + TextOf(closed.Reason), Shown(leader, closed.ClaimName), closed.GuildName, owner);

    private static string TextOf(CloseReason reason) => reason switch
    {
        CloseReason.Left => "left",
        CloseReason.AllianceEnded => "alliance",
        _ => "disbanded"
    };

    private string Link(IServerPlayer player, int id, bool on)
        => $"<a href=\"command:///{shareCommand} {id} {(on ? "on" : "off")}\">{player.Translate(on ? "claim-link-share" : "claim-link-unshare")}</a>";

    private static void Tell(IServerPlayer player, string text) => player.SendMessage(Vintagestory.API.Config.GlobalConstants.GeneralChatGroup, text, EnumChatType.Notification);

    private bool IsMember(int guild, string uid) => store.Find(guild)?.Members.ContainsKey(uid) == true;

    private IServerPlayer? Online(string uid) => api.World.PlayerByUid(uid) is IServerPlayer { ConnectionState: EnumClientState.Playing } player ? player : null;

    /// <summary>The name of a claim for the chat. Players choose it themselves, and the chat reads tags.</summary>
    public static string Shown(IServerPlayer reader, string claimName)
        => claimName == "" ? reader.Translate("claim-unnamed") : claimName.Replace("<", "&lt;").Replace(">", "&gt;");
}
