using System.Collections.Generic;
using ProtoBuf;

namespace TrksGuilds.Claims;

/// <summary>Somebody with rights on a claim.</summary>
[ProtoContract]
public class ClaimGrant
{
    /// <summary>A ClaimReceiver as text.</summary>
    [ProtoMember(1)] public string Receiver { get; set; } = "";

    /// <summary>The name of the guild or the player.</summary>
    [ProtoMember(2)] public string Name { get; set; } = "";
    [ProtoMember(3)] public ClaimRights Rights { get; set; }
}

/// <summary>One line in the list of claims in the guild window.</summary>
[ProtoContract]
public class ClaimInfo
{
    /// <summary>Tells the claims apart, see GuildClaims.KeyOf.</summary>
    [ProtoMember(1)] public string Key { get; set; } = "";
    [ProtoMember(2)] public string Name { get; set; } = "";

    /// <summary>Empty for the own claims.</summary>
    [ProtoMember(3)] public string Owner { get; set; } = "";

    /// <summary>The number in /land list, only for the own claims.</summary>
    [ProtoMember(4)] public int Number { get; set; }

    /// <summary>Who has rights there. Only for the own claims.</summary>
    [ProtoMember(5)] public List<ClaimGrant> Grants { get; set; } = new();

    /// <summary>What the player may do on a claim of somebody else.</summary>
    [ProtoMember(6)] public ClaimRights OwnRights { get; set; }
}

/// <summary>From where to where a marked area goes. The corners often lie on uneven ground, so they rarely fit by themselves.</summary>
public enum ClaimHeight
{
    /// <summary>Some blocks below the lower corner to some above the higher one. A claim that gets bigger keeps its height.</summary>
    Automatic = 0,
    AsMarked = 1,
    WholeWorld = 2
}

/// <summary>The area the player is marking for a claim.</summary>
[ProtoContract]
public class ClaimDraft
{
    /// <summary>False if the area is added to a claim that exists.</summary>
    [ProtoMember(1)] public bool IsNew { get; set; }

    /// <summary>The name of that claim.</summary>
    [ProtoMember(2)] public string Name { get; set; } = "";

    /// <summary>The marked blocks as x, y and z. Empty until they are marked.</summary>
    [ProtoMember(3, IsPacked = true)] public int[] Corner1 { get; set; } = [];
    [ProtoMember(4, IsPacked = true)] public int[] Corner2 { get; set; } = [];

    /// <summary>x, y and z of the first block and of the one behind the last. Empty until both corners are marked.</summary>
    [ProtoMember(5, IsPacked = true)] public int[] Area { get; set; } = [];
    [ProtoMember(6)] public ClaimHeight Height { get; set; }

    /// <summary>How many blocks the player may still claim.</summary>
    [ProtoMember(7)] public long FreeVolume { get; set; }

    /// <summary>Why the area cannot be saved like this, in the language of the player. Empty if it can.</summary>
    [ProtoMember(8)] public string Problem { get; set; } = "";

    /// <summary>Goes up each time the player gets the marker, so the window knows when to close.</summary>
    [ProtoMember(9)] public int Round { get; set; }
}

/// <summary>Server to client, also while the window is closed: the area that is being marked. Without a draft there is none.</summary>
[ProtoContract]
public class ClaimMarkState
{
    [ProtoMember(1)] public ClaimDraft? Draft { get; set; }
}

[ProtoContract]
public class ClaimRight
{
    [ProtoMember(1)] public string Key { get; set; } = "";
    [ProtoMember(2)] public ClaimRights Rights { get; set; }
}

/// <summary>Server to client: what the player may do on claims of others. The game checks claims on both sides.</summary>
[ProtoContract]
public class ClaimRightsState
{
    [ProtoMember(1)] public List<ClaimRight> Claims { get; set; } = new();
}

/// <summary>Everything the tab for claims shows. A part of GuildState.</summary>
[ProtoContract]
public class ClaimsState
{
    /// <summary>False if the server switched the claims off. Then there is no tab.</summary>
    [ProtoMember(1)] public bool IsOn { get; set; }

    /// <summary>Whether the game allows this player to manage claims.</summary>
    [ProtoMember(2)] public bool MayClaim { get; set; }
    [ProtoMember(3)] public List<ClaimInfo> List { get; set; } = new();

    /// <summary>The claim that is being marked, if there is one.</summary>
    [ProtoMember(4)] public ClaimDraft? Draft { get; set; }
}

/// <summary>A claim on the map, seen from above.</summary>
[ProtoContract]
public class MapClaim
{
    [ProtoMember(1)] public string Name { get; set; } = "";

    /// <summary>Empty for the own claims.</summary>
    [ProtoMember(2)] public string Owner { get; set; } = "";

    /// <summary>A number of GuildColors.</summary>
    [ProtoMember(3)] public int Color { get; set; }

    /// <summary>Four numbers for each area: west, north, east and south edge in blocks.</summary>
    [ProtoMember(4, IsPacked = true)] public List<int> Edges { get; set; } = new();
}

/// <summary>Server to client, also while the window is closed: the claims for the map. Sent when something changes.</summary>
[ProtoContract]
public class ClaimMapState
{
    [ProtoMember(1)] public List<MapClaim> Claims { get; set; } = new();
}
