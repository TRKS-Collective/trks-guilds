using System.Collections.Generic;
using Vintagestory.API.MathTools;

namespace TrksGuilds.Companions;

/// <summary>Notices when a player pings the same place twice in a row.</summary>
public class PingOrders
{
    /// <summary>TRKS Essentials sends this for every ping, as a tree with "uid", "x", "y" and "z".</summary>
    public const string EventName = "trks-ping";

    private const int TogetherMs = 2500;
    private const double SamePlace = 3;

    private readonly Dictionary<string, (Vec3d Place, long AtMs)> last = new();

    public bool IsSecond(string uid, Vec3d place, long now)
    {
        bool isSecond = last.Remove(uid, out var before) && now - before.AtMs <= TogetherMs && before.Place.DistanceTo(place) <= SamePlace;
        if (!isSecond) last[uid] = (place, now);
        return isSecond;
    }

    public void Forget(string uid) => last.Remove(uid);
}
