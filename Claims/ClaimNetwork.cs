using System.Collections.Generic;
using ProtoBuf;

namespace TrksGuilds.Claims;

/// <summary>What a guild may do on a claim. Each step includes the ones before it.</summary>
public enum ClaimAccess
{
    None = 0,
    /// <summary>Only walk through, for example through doors. The window does not offer it, but /land does.</summary>
    Walk = 1,
    Use = 2,
    Build = 3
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

    /// <summary>What the guild and its allies may do, by guild. Guilds without access are missing.</summary>
    [ProtoMember(5)] public Dictionary<int, ClaimAccess> Access { get; set; } = new();
}

/// <summary>The area the player is marking for a claim.</summary>
[ProtoContract]
public class ClaimDraft
{
    /// <summary>False if it changes a claim that exists.</summary>
    [ProtoMember(1)] public bool IsNew { get; set; }
    [ProtoMember(2)] public string Name { get; set; } = "";
    [ProtoMember(3)] public bool HasCorner1 { get; set; }
    [ProtoMember(4)] public bool HasCorner2 { get; set; }

    /// <summary>All 0 until both corners are set.</summary>
    [ProtoMember(5)] public int SizeX { get; set; }
    [ProtoMember(6)] public int SizeY { get; set; }
    [ProtoMember(7)] public int SizeZ { get; set; }

    /// <summary>How many blocks the player may still claim.</summary>
    [ProtoMember(8)] public long FreeVolume { get; set; }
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

    /// <summary>Index in GuildColors.</summary>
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
