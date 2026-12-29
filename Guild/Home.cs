using ProtoBuf;

namespace TrksGuilds.Guild;

/// <summary>A place a guild saved. Stored in the savegame, so the member numbers must not change.</summary>
[ProtoContract]
public class Home
{
    [ProtoMember(1)] public string Name { get; set; } = "";
    [ProtoMember(2)] public double X { get; set; }
    [ProtoMember(3)] public double Y { get; set; }
    [ProtoMember(4)] public double Z { get; set; }
}
