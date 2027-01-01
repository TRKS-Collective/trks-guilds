using System;
using System.Collections.Generic;
using ProtoBuf;
using TrksGuilds.Claims;
using Vintagestory.API.Common;

namespace TrksGuilds.Guild;

public static class GuildNetwork
{
    public const string ChannelName = "trksguilds";

    // Order matters, it has to be the same on both sides.
    public static readonly Type[] MessageTypes = [typeof(GuildRequest), typeof(GuildState), typeof(GuildReply), typeof(GuildOverview), typeof(GuildPingRequest), typeof(GuildPing), typeof(ClaimMapState), typeof(ClaimMarkState), typeof(ClaimRightsState)];
}

public enum GuildAction
{
    /// <summary>The window opened. The server keeps sending the state until it closes.</summary>
    Open = 1,
    Close = 2,
    /// <summary>Show another group. The server remembers it.</summary>
    Select = 3,

    // For ordinary groups and for guilds.
    Rename = 10,
    Disband = 11,
    Leave = 12,
    Invite = 13,
    Kick = 14,
    AcceptInvite = 15,
    DeclineInvite = 16,

    // Only for ordinary groups.
    Promote = 20,
    Demote = 21,
    /// <summary>Make the group a guild.</summary>
    Convert = 22,

    // Only for guilds.
    Found = 30,
    /// <summary>A guest becomes a member.</summary>
    Join = 31,
    HandOver = 32,
    /// <summary>Value is a number of GuildColors.</summary>
    SetColor = 33,
    /// <summary>Give the member called Name the rank Value.</summary>
    AssignRank = 34,
    AddRank = 35,
    /// <summary>For this and the next three, TargetId is the rank.</summary>
    RenameRank = 36,
    DeleteRank = 37,
    /// <summary>Value is -1 for one higher and 1 for one lower.</summary>
    MoveRank = 38,
    /// <summary>Value is one of GuildRights.</summary>
    SetRight = 39,
    /// <summary>Ask the guild called Name for an alliance, or agree if it already asked.</summary>
    AskAlly = 40,
    /// <summary>End the alliance with TargetId, take back the request or decline theirs.</summary>
    EndAlliance = 41,
    /// <summary>Save the place of the player as the guild home called Name.</summary>
    SetHome = 42,
    DeleteHome = 43,
    /// <summary>Teleport to the home called Name of the guild TargetId.</summary>
    GoHome = 44,
    SetHomesForAllies = 45,
    /// <summary>Whether the player wants the short messages in the guild chat.</summary>
    SetNotices = 46,

    // Only for guilds, about claims. Name is the key of the claim. ClaimsModule does all of them.
    /// <summary>Give the ClaimReceiver called Receiver the ClaimRights Value.</summary>
    ShareClaim = 50,
    /// <summary>Show the borders in the world.</summary>
    ShowClaim = 51,
    /// <summary>Start to mark a new claim.</summary>
    ClaimNew = 52,
    /// <summary>Start to mark an area that is added to a claim.</summary>
    ClaimExtend = 53,
    ClaimFree = 54,
    /// <summary>Corner Value (1 or 2) is the block X, Y, Z. Also starts a new claim if there is none, because it comes from the marker.</summary>
    ClaimCorner = 55,
    /// <summary>Mark an area of a fixed size around the player.</summary>
    ClaimAround = 56,
    /// <summary>Value is the ClaimHeight.</summary>
    ClaimHeight = 57,
    /// <summary>Move the side called Name by Value blocks.</summary>
    ClaimGrow = 58,
    ClaimCancel = 59,
    /// <summary>Name is the name of a new claim. It is shared with the guild, Value is the ClaimRights.</summary>
    ClaimSave = 60,
    /// <summary>Get the marker again.</summary>
    ClaimMark = 61,
    /// <summary>Receiver is the new name.</summary>
    ClaimRename = 62,
    /// <summary>Give the player called Receiver the ClaimRights Value.</summary>
    ShareClaimWithPlayer = 63
}

/// <summary>Client to server: the player did something in the window. The server checks everything again.</summary>
[ProtoContract]
public class GuildRequest
{
    [ProtoMember(1)] public GuildAction Action { get; set; }
    [ProtoMember(2)] public int GroupId { get; set; }

    /// <summary>Name of a player, a guild, a rank or a home.</summary>
    [ProtoMember(3)] public string Name { get; set; } = "";

    /// <summary>Another guild or a rank.</summary>
    [ProtoMember(4)] public int TargetId { get; set; }
    [ProtoMember(5)] public int Value { get; set; }
    [ProtoMember(6)] public bool On { get; set; }

    /// <summary>For claims: who or what gets changed, see GuildAction.</summary>
    [ProtoMember(7)] public string Receiver { get; set; } = "";

    /// <summary>A block, only for the corners of claims.</summary>
    [ProtoMember(8)] public int X { get; set; }
    [ProtoMember(9)] public int Y { get; set; }
    [ProtoMember(10)] public int Z { get; set; }
}

public enum AllyStatus
{
    Allied = 0,
    TheyAsked = 1,
    WeAsked = 2
}

[ProtoContract]
public class GuildAlly
{
    [ProtoMember(1)] public int Id { get; set; }
    [ProtoMember(2)] public string Name { get; set; } = "";
    [ProtoMember(3)] public AllyStatus Status { get; set; }
}

[ProtoContract]
public class GuildHome
{
    [ProtoMember(1)] public string Name { get; set; } = "";
    [ProtoMember(2)] public int GuildId { get; set; }

    /// <summary>Only set for homes of allies.</summary>
    [ProtoMember(3)] public string GuildName { get; set; } = "";
}

/// <summary>A player for the health display and the coloured names.</summary>
[ProtoContract]
public class GuildPerson
{
    [ProtoMember(1)] public string Name { get; set; } = "";
    [ProtoMember(2)] public int Health { get; set; }
    [ProtoMember(3)] public int MaxHealth { get; set; }

    /// <summary>Colour of the guild. Only set for allies.</summary>
    [ProtoMember(4)] public int Color { get; set; }
}

/// <summary>Server to client, also while the window is closed: who is online. Sent when something changes.</summary>
[ProtoContract]
public class GuildOverview
{
    /// <summary>More do not fit on the screen.</summary>
    public const int MaxShown = 8;

    [ProtoMember(1)] public int Color { get; set; }

    /// <summary>Without the player. The first MaxShown are the nearest ones.</summary>
    [ProtoMember(2)] public List<GuildPerson> Members { get; set; } = new();
    [ProtoMember(3)] public List<GuildPerson> Allies { get; set; } = new();

    /// <summary>The server can switch the health display off.</summary>
    [ProtoMember(4)] public bool ShowHealth { get; set; }
}

/// <summary>A group of the player, or one with an invitation. In that case only id, name and IsGuild are set.</summary>
[ProtoContract]
public class GuildGroup
{
    [ProtoMember(1)] public int Id { get; set; }
    [ProtoMember(2)] public string Name { get; set; } = "";
    [ProtoMember(3)] public bool IsGuild { get; set; }

    /// <summary>What the player may do in the guild.</summary>
    [ProtoMember(4)] public GuildRights Rights { get; set; }

    /// <summary>Leader of the guild or owner of the group.</summary>
    [ProtoMember(5)] public bool IsLeader { get; set; }

    /// <summary>In the chat of the guild, but not a member.</summary>
    [ProtoMember(6)] public bool IsGuest { get; set; }

    /// <summary>Level in the group of the game.</summary>
    [ProtoMember(7)] public EnumPlayerGroupMemberShip Level { get; set; }
    [ProtoMember(8)] public int Color { get; set; }
}

[ProtoContract]
public class GuildMember
{
    [ProtoMember(1)] public string Name { get; set; } = "";

    /// <summary>Name of the rank in the language of the player who reads it.</summary>
    [ProtoMember(2)] public string Rank { get; set; } = "";

    /// <summary>0 for the leader, for guests and in ordinary groups.</summary>
    [ProtoMember(3)] public int RankId { get; set; }

    /// <summary>Whether the player may give this member another rank.</summary>
    [ProtoMember(4)] public bool MayAssign { get; set; }
    [ProtoMember(5)] public bool MayKick { get; set; }

    /// <summary>Whether the player can make this member the leader.</summary>
    [ProtoMember(6)] public bool MayLead { get; set; }
    [ProtoMember(7)] public EnumPlayerGroupMemberShip Level { get; set; }
    [ProtoMember(8)] public bool Online { get; set; }
    [ProtoMember(9)] public int Health { get; set; }

    /// <summary>0 if the health is not known or not shown.</summary>
    [ProtoMember(10)] public int MaxHealth { get; set; }
}

[ProtoContract]
public class GuildRankInfo
{
    /// <summary>0 for the leader.</summary>
    [ProtoMember(1)] public int Id { get; set; }
    [ProtoMember(2)] public string Name { get; set; } = "";
    [ProtoMember(3)] public GuildRights Rights { get; set; }

    /// <summary>Whether the player stands above this rank, so they can give it and change it if their own rank allows that.</summary>
    [ProtoMember(4)] public bool IsBelow { get; set; }
    [ProtoMember(5)] public int Members { get; set; }
}

/// <summary>Server to client: everything the window shows.</summary>
[ProtoContract]
public class GuildState
{
    /// <summary>All groups of the player, guilds and others.</summary>
    [ProtoMember(1)] public List<GuildGroup> Groups { get; set; } = new();

    /// <summary>The group that is shown, or 0 if the player has none.</summary>
    [ProtoMember(2)] public int SelectedId { get; set; }
    [ProtoMember(3)] public List<GuildMember> Members { get; set; } = new();

    /// <summary>Players that can be invited. The game only allows that while they are online.</summary>
    [ProtoMember(4)] public List<string> Invitable { get; set; } = new();
    [ProtoMember(5)] public List<GuildGroup> Invites { get; set; } = new();
    [ProtoMember(6)] public List<GuildAlly> Allies { get; set; } = new();

    /// <summary>From high to low, starting with the leader.</summary>
    [ProtoMember(7)] public List<GuildRankInfo> Ranks { get; set; } = new();

    /// <summary>All homes the player may use.</summary>
    [ProtoMember(8)] public List<GuildHome> Homes { get; set; } = new();

    /// <summary>0 if the server switched them off.</summary>
    [ProtoMember(9)] public int MaxHomes { get; set; }
    [ProtoMember(10)] public bool AlliesUseHomes { get; set; }

    /// <summary>Why the player cannot join or found a guild now. Empty if they can.</summary>
    [ProtoMember(11)] public string JoinBlock { get; set; } = "";
    [ProtoMember(12)] public bool NoticesOn { get; set; }

    /// <summary>Only set if the player is a member of the shown guild.</summary>
    [ProtoMember(13)] public ClaimsState? Claims { get; set; }
}

/// <summary>Client to server: the player clicked on this place of the map. The server checks if that is allowed.</summary>
[ProtoContract]
public class GuildPingRequest
{
    [ProtoMember(1)] public double X { get; set; }
    [ProtoMember(2)] public double Z { get; set; }
}

/// <summary>Server to client: show this ping on the map.</summary>
[ProtoContract]
public class GuildPing
{
    [ProtoMember(1)] public string Name { get; set; } = "";

    /// <summary>Colour of the guild, as a number of GuildColors.</summary>
    [ProtoMember(2)] public int Color { get; set; }
    [ProtoMember(3)] public double X { get; set; }
    [ProtoMember(4)] public double Z { get; set; }
    [ProtoMember(5)] public int Seconds { get; set; }
}

/// <summary>Server to client: the result of an action, already in the language of the player.</summary>
[ProtoContract]
public class GuildReply
{
    [ProtoMember(1)] public bool Success { get; set; }
    [ProtoMember(2)] public string Text { get; set; } = "";
}
