using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using TrksGuilds.Guild;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace TrksGuilds.Guild;

[ProtoContract]
public class GuildMembership
{
    [ProtoMember(1)] public int RankId { get; set; }

    /// <summary>Was in the group when it became a guild, so the player never decided to join one.</summary>
    [ProtoMember(2)] public bool Converted { get; set; }
}

/// <summary>A guild is a group of the game with this in addition. A group without it is an ordinary group.</summary>
[ProtoContract]
public class GuildData
{
    /// <summary>A number of GuildColors plus one. 0 means that nobody chose a colour yet.</summary>
    [ProtoMember(1)] public int Color { get; set; }
    [ProtoMember(2)] public HashSet<int> Allies { get; set; } = new();

    /// <summary>Guilds this one asked for an alliance, without an answer so far.</summary>
    [ProtoMember(3)] public HashSet<int> Requests { get; set; } = new();
    [ProtoMember(4)] public List<Home> Homes { get; set; } = new();
    [ProtoMember(5)] public bool AlliesUseHomes { get; set; }

    /// <summary>From high to low, without the leader. Never empty.</summary>
    [ProtoMember(6)] public List<GuildRank> Ranks { get; set; } = new();

    /// <summary>By player uid, with the leader. The rank of the leader has no meaning.</summary>
    [ProtoMember(7)] public Dictionary<string, GuildMembership> Members { get; set; } = new();

    /// <summary>In the group and its chat, but not in the guild, because they already were in another one when the group became a guild.</summary>
    [ProtoMember(8)] public HashSet<string> Guests { get; set; } = new();

    public GuildRank LowestRank => Ranks[^1];

    public GuildRank RankOf(string uid) => Ranks.Find(rank => rank.Id == Members[uid].RankId) ?? LowestRank;
}

/// <summary>What the limit against changing guilds all the time needs to know about a player.</summary>
[ProtoContract]
public class GuildHistory
{
    /// <summary>When the player last left or disbanded a guild, in UTC ticks. 0 if that does not count.</summary>
    [ProtoMember(1)] public long LeftAt { get; set; }

    /// <summary>Guilds the player joined or founded in the last days, with the time in UTC ticks.</summary>
    [ProtoMember(2)] public Dictionary<int, long> Joined { get; set; } = new();

    /// <summary>Leaving a guild that was made from a group is free once.</summary>
    [ProtoMember(3)] public bool UsedFreeLeave { get; set; }
}

/// <summary>All guilds, saved in the world. An alliance always stands on both sides.</summary>
public sealed class GuildStore
{
    // The names come from TRKS Essentials 0.5, so its guilds are simply still there. Never change them.
    private const string GuildsKey = "trksessentials:guilds", HistoryKey = "trksessentials:guildhistory";

    private Dictionary<int, GuildData> guilds = new();
    private Dictionary<string, GuildHistory> history = new();

    public GuildStore(ICoreServerAPI api)
    {
        // Stays subscribed: on shutdown the game disposes the mods first and saves the world after that.
        api.Event.SaveGameLoaded += () =>
        {
            guilds = api.WorldManager.SaveGame.GetData<Dictionary<int, GuildData>?>(GuildsKey, null) ?? new();
            history = api.WorldManager.SaveGame.GetData<Dictionary<string, GuildHistory>?>(HistoryKey, null) ?? new();
            foreach (var data in guilds.Values.Where(data => data.Ranks.Count == 0)) data.Ranks = GuildRank.Defaults();
        };
        api.Event.GameWorldSave += () =>
        {
            api.WorldManager.SaveGame.StoreData(GuildsKey, SerializerUtil.Serialize(guilds));
            api.WorldManager.SaveGame.StoreData(HistoryKey, SerializerUtil.Serialize(history));
        };
    }

    public IReadOnlyDictionary<int, GuildData> Guilds => guilds;

    /// <summary>Null if there is no such group or if it is not a guild.</summary>
    public GuildData? Find(int id) => guilds.GetValueOrDefault(id);

    public bool IsGuild(int id) => guilds.ContainsKey(id);

    public void Add(int id, GuildData data) => guilds[id] = data;

    public void Remove(int id)
    {
        guilds.Remove(id);
        foreach (var data in guilds.Values)
        {
            data.Allies.Remove(id);
            data.Requests.Remove(id);
        }
    }

    public GuildHistory? FindHistory(string uid) => history.GetValueOrDefault(uid);

    /// <summary>The same, but starts one if there is none.</summary>
    public GuildHistory HistoryOf(string uid)
    {
        if (!history.TryGetValue(uid, out var entry)) history[uid] = entry = new GuildHistory();
        return entry;
    }

    /// <summary>All guilds with this player, also as the leader.</summary>
    public IEnumerable<int> GuildsOf(string uid) => guilds.Where(entry => entry.Value.Members.ContainsKey(uid)).Select(entry => entry.Key);

    public int ColorOf(int id) => Find(id) is { Color: > 0 } data ? data.Color - 1 : GuildColors.DefaultFor(id);

    public IReadOnlyCollection<int> AlliesOf(int id) => Find(id)?.Allies ?? [];

    public bool AreAllied(int a, int b) => AlliesOf(a).Contains(b);

    public bool HasAsked(int from, int to) => Find(from)?.Requests.Contains(to) == true;

    /// <summary>All guilds that asked this one.</summary>
    public IEnumerable<int> AskingFor(int id) => guilds.Where(entry => entry.Value.Requests.Contains(id)).Select(entry => entry.Key);

    public void Ally(int a, int b)
    {
        Separate(a, b);
        guilds[a].Allies.Add(b);
        guilds[b].Allies.Add(a);
    }

    /// <summary>Ends the alliance of the two and forgets their open requests.</summary>
    public void Separate(int a, int b)
    {
        foreach (var (id, other) in new[] { (a, b), (b, a) })
        {
            Find(id)?.Allies.Remove(other);
            Find(id)?.Requests.Remove(other);
        }
    }

    public List<Home> HomesOf(int id) => Find(id)?.Homes ?? [];
}
