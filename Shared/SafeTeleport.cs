using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace TrksGuilds.Shared;

public enum TeleportResult
{
    /// <summary>The target was safe.</summary>
    Exact,

    /// <summary>The target was dangerous or blocked, the player is at the nearest safe place.</summary>
    Nearby,

    /// <summary>The player was not moved.</summary>
    NoSafePlace
}

/// <summary>Moves players to a target, but never into lava, water, fire or walls.</summary>
public class SafeTeleport
{
    /// <summary>Sent through the event bus of the game right before a player is moved, with the uid. Other TRKS mods use the same name.</summary>
    public const string TeleportingEvent = "trks-teleporting";

    private const int MaxRadius = 48;
    private const int ChunkSize = 32;

    private readonly ICoreServerAPI api;
    private readonly HashSet<string> underway = new();

    public SafeTeleport(ICoreServerAPI api)
    {
        this.api = api;
    }

    /// <summary>Loads the area around the target, then moves the player. Calls done afterwards, unless the player left or died in the meantime.</summary>
    public void Start(IServerPlayer player, Vec3d target, int radius, Action<TeleportResult> done)
    {
        radius = Math.Clamp(radius, 1, MaxRadius);
        if (!underway.Add(player.PlayerUID)) return;

        int ChunkX(double x) => (int)Math.Clamp(x, 0, api.WorldManager.MapSizeX - 1) / ChunkSize;
        int ChunkZ(double z) => (int)Math.Clamp(z, 0, api.WorldManager.MapSizeZ - 1) / ChunkSize;

        api.WorldManager.LoadChunkColumnPriority(
            ChunkX(target.X - radius), ChunkZ(target.Z - radius), ChunkX(target.X + radius), ChunkZ(target.Z + radius),
            new ChunkLoadOptions
            {
                OnLoaded = () =>
                {
                    if (underway.Remove(player.PlayerUID)) Finish(player, target, radius, done);
                }
            });
    }

    private void Finish(IServerPlayer player, Vec3d target, int radius, Action<TeleportResult> done)
    {
        if (player.ConnectionState != EnumClientState.Playing || !player.Entity.Alive) return;

        var place = new SafePlaceFinder(api.World.BlockAccessor, player.Entity.CollisionBox).Find(target, radius);
        if (place == null)
        {
            done(TeleportResult.NoSafePlace);
            return;
        }

        api.Event.PushEvent(TeleportingEvent, new StringAttribute(player.PlayerUID));
        player.Entity.TeleportToDouble(place.X, place.Y, place.Z);
        done(place.DistanceTo(target) < 1 ? TeleportResult.Exact : TeleportResult.Nearby);
    }
}
