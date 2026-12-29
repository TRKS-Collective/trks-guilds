using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TrksGuilds.Guild;
using TrksGuilds.Shared;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace TrksGuilds.Guild;

/// <summary>Homes that belong to a guild. The ranks decide who may set and who may use them.</summary>
public partial class GuildHomes
{
    /// <summary>No server setting allows more.</summary>
    private const int Limit = 2;

    private const string GeneratedName = "home";

    // Only used if the saved place is no longer safe, for example because something was built there.
    private const int SafeSearchRadius = 8;

    private readonly ICoreServerAPI api;
    private readonly GuildConfig config;
    private readonly GuildStore store;
    private readonly Guilds guilds;
    private readonly SafeTeleport teleport;
    private readonly Dictionary<string, long> lastUseMs = new();

    public GuildHomes(ICoreServerAPI api, GuildConfig config, GuildStore store, Guilds guilds, SafeTeleport teleport)
    {
        this.api = api;
        this.config = config;
        this.store = store;
        this.guilds = guilds;
        this.teleport = teleport;
    }

    /// <summary>How many homes a guild can have here. 0 means that they are switched off.</summary>
    public int Max => Math.Clamp(config.MaxHomes, 0, Limit);

    /// <summary>The homes this player may use: those of the guild first, then those of its allies.</summary>
    public IEnumerable<GuildHome> For(IServerPlayer player, int guildId)
    {
        if (Max == 0 || !MayUse(player, guildId)) return [];
        var own = store.HomesOf(guildId).Select(home => new GuildHome { Name = home.Name, GuildId = guildId });
        var allies = store.AlliesOf(guildId)
            .Where(ally => store.Find(ally)?.AlliesUseHomes == true && api.Groups.PlayerGroupsById.ContainsKey(ally))
            .SelectMany(ally => store.HomesOf(ally).Select(home => new GuildHome { Name = home.Name, GuildId = ally, GuildName = api.Groups.PlayerGroupsById[ally].Name }));
        return own.Concat(allies);
    }

    public bool MaySet(IServerPlayer player, int guildId) => guilds.May(guildId, player.PlayerUID, GuildRights.SetHomes);

    private bool MayUse(IServerPlayer player, int guildId) => guilds.May(guildId, player.PlayerUID, GuildRights.UseHomes);

    /// <summary>Opens the homes for allies or closes them.</summary>
    public (bool Success, string Text) SetForAllies(IServerPlayer player, int guildId, bool on)
    {
        if (!MaySet(player, guildId)) return Fail(player, "guild-home-maynotset");
        store.Find(guildId)!.AlliesUseHomes = on;
        return (true, player.Translate(on ? "guild-home-allies-on" : "guild-home-allies-off"));
    }

    public (bool Success, string Text) Set(IServerPlayer player, int guildId, string name)
    {
        if (Max == 0) return Fail(player, "guild-home-off");
        if (guildId == 0) return Fail(player, "guild-chat-none");
        if (!MaySet(player, guildId)) return Fail(player, "guild-home-maynotset");
        if (!player.Entity.Alive) return Fail(player, "home-dead");
        if (player.Entity.Pos.Dimension != 0) return Fail(player, "home-dimension");

        var homes = store.HomesOf(guildId);
        if (homes.Count >= Max) return Fail(player, "guild-home-limit", Max);
        if (name == "") name = Enumerable.Range(1, Limit).Select(number => GeneratedName + number).First(free => !homes.Exists(home => Matches(home.Name, free)));
        if (!ValidName().IsMatch(name)) return Fail(player, "home-badname");
        if (homes.Exists(home => Matches(home.Name, name))) return Fail(player, "guild-home-exists", name);

        var pos = player.Entity.Pos;
        store.HomesOf(guildId).Add(new Home { Name = name, X = pos.X, Y = pos.Y, Z = pos.Z });
        return (true, player.Translate("guild-home-set", name));
    }

    public (bool Success, string Text) Delete(IServerPlayer player, int guildId, string name)
    {
        if (guildId == 0) return Fail(player, "guild-chat-none");
        if (!MaySet(player, guildId)) return Fail(player, "guild-home-maynotset");
        var home = store.HomesOf(guildId).Find(home => Matches(home.Name, name));
        if (home == null) return Fail(player, "guild-home-unknown", NameList(For(player, guildId)));
        store.HomesOf(guildId).Remove(home);
        return (true, player.Translate("guild-home-deleted", home.Name));
    }

    /// <summary>Starts the teleport. The player gets the result in the chat, because the area has to be loaded first.</summary>
    /// <param name="name">Can be empty if there is only one.</param>
    /// <param name="ofGuildId">The guild the home belongs to, or 0 to look for the name everywhere.</param>
    public (bool Success, string Text) Go(IServerPlayer player, int guildId, string name, int ofGuildId = 0)
    {
        if (Max == 0) return Fail(player, "guild-home-off");
        if (guildId == 0) return Fail(player, "guild-chat-none");
        if (!player.Entity.Alive) return Fail(player, "home-dead");
        if (player.Entity.Pos.Dimension != 0) return Fail(player, "home-dimension");

        var usable = For(player, guildId).ToList();
        if (usable.Count == 0) return Fail(player, MayUse(player, guildId) ? "guild-home-none" : "guild-home-maynotuse");

        GuildHome? chosen;
        if (name != "") chosen = usable.Find(home => Matches(home.Name, name) && (ofGuildId == 0 || home.GuildId == ofGuildId));
        else if (usable.Count(home => home.GuildId == guildId) == 1) chosen = usable[0];
        else chosen = usable.Count == 1 ? usable[0] : null;
        if (chosen == null) return Fail(player, name == "" ? "home-which" : "guild-home-unknown", NameList(usable));

        int wait = RemainingCooldownSeconds(player);
        if (wait > 0) return Fail(player, "home-cooldown", wait);

        var target = store.HomesOf(chosen.GuildId).Find(home => home.Name == chosen.Name)!;
        teleport.Start(player, new Vec3d(target.X, target.Y, target.Z), SafeSearchRadius, result =>
        {
            if (result == TeleportResult.NoSafePlace)
            {
                player.Tell("home-unsafe", target.Name);
                return;
            }
            lastUseMs[player.PlayerUID] = api.World.ElapsedMilliseconds;
            player.Tell(result == TeleportResult.Exact ? "home-go" : "home-go-near", target.Name);
        });
        return (true, "");
    }

    private int RemainingCooldownSeconds(IServerPlayer player)
    {
        if (config.HomeCooldownSeconds <= 0 || !lastUseMs.TryGetValue(player.PlayerUID, out long last)) return 0;
        long remainingMs = last + config.HomeCooldownSeconds * 1000L - api.World.ElapsedMilliseconds;
        return remainingMs <= 0 ? 0 : (int)Math.Ceiling(remainingMs / 1000.0);
    }

    private static bool Matches(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static string NameList(IEnumerable<GuildHome> homes) => string.Join(", ", homes.Select(home => home.GuildName == "" ? home.Name : $"{home.Name} ({home.GuildName})"));

    private static (bool Success, string Text) Fail(IServerPlayer player, string key, params object[] args) => (false, player.Translate(key, args));

    [GeneratedRegex(@"^[\p{L}\p{N}_-]{1,32}$")]
    private static partial Regex ValidName();
}
