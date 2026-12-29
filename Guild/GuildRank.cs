using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;

namespace TrksGuilds.Guild;

/// <summary>What a rank allows. Saved and sent as a number, so only add new ones at the end.</summary>
[Flags]
public enum GuildRights
{
    None = 0,
    UseHomes = 1,
    Invite = 2,
    Kick = 4,
    /// <summary>Give a rank below the own one to members below the own rank.</summary>
    AssignRanks = 8,
    SetHomes = 16,
    Alliances = 32,
    /// <summary>Name and colour of the guild.</summary>
    Appearance = 64,
    /// <summary>Create, change and delete ranks below the own one.</summary>
    EditRanks = 128,
    All = 255
}

/// <summary>A rank below the leader. Every guild has its own.</summary>
[ProtoContract]
public class GuildRank
{
    public const int MaxCount = 10;

    /// <summary>Stays the same when the ranks are sorted. 1 or higher.</summary>
    [ProtoMember(1)] public int Id { get; set; }

    /// <summary>The name the guild chose. Empty as long as it is one of the ranks every guild starts with.</summary>
    [ProtoMember(2)] public string Name { get; set; } = "";

    /// <summary>Text key of the name while Name is empty, so every player reads it in their language.</summary>
    [ProtoMember(3)] public string DefaultName { get; set; } = "";
    [ProtoMember(4)] public GuildRights Rights { get; set; }

    /// <summary>
    /// The game only knows members and operators. Operators may always invite and kick, also with /group, so only ranks that
    /// may do both become one.
    /// </summary>
    public bool IsOperator => (Rights & (GuildRights.Invite | GuildRights.Kick)) == (GuildRights.Invite | GuildRights.Kick);

    public static IEnumerable<GuildRights> SingleRights => Enum.GetValues<GuildRights>().Where(right => right is not (GuildRights.None or GuildRights.All));

    /// <summary>From high to low. New members get the last one.</summary>
    public static List<GuildRank> Defaults() =>
    [
        new() { Id = 1, DefaultName = "guild-rank-officer", Rights = GuildRights.UseHomes | GuildRights.Invite | GuildRights.Kick | GuildRights.AssignRanks | GuildRights.SetHomes },
        new() { Id = 2, DefaultName = "guild-rank-member", Rights = GuildRights.UseHomes },
        new() { Id = 3, DefaultName = "guild-rank-recruit" }
    ];
}
