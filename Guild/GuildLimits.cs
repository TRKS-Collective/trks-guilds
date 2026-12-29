using System;
using System.Linq;
using TrksGuilds.Shared;
using Vintagestory.API.Server;

namespace TrksGuilds.Guild;

/// <summary>Keeps players from changing their guild all the time. All times are real time and also pass while the server is off.</summary>
public class GuildLimits
{
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);

    private readonly GuildConfig config;
    private readonly GuildStore store;

    public GuildLimits(GuildConfig config, GuildStore store)
    {
        this.config = config;
        this.store = store;
    }

    private int MaxGuilds => Math.Max(1, config.MaxGuildsPerPlayer);

    /// <summary>Whether this player can become a member of one more guild now.</summary>
    public bool MayJoin(string uid) => IsFull(uid) is false && WaitUntil(uid) <= DateTime.UtcNow;

    /// <summary>Why the player cannot join or found a guild now, in the language of the player. Empty if nothing stands in the way.</summary>
    public string Reason(IServerPlayer player)
    {
        if (IsFull(player.PlayerUID)) return MaxGuilds == 1 ? player.Translate("guild-limit-one") : player.Translate("guild-limit-many", MaxGuilds);
        var wait = WaitUntil(player.PlayerUID) - DateTime.UtcNow;
        return wait <= TimeSpan.Zero ? "" : player.Translate("guild-limit-wait", Duration(player, wait));
    }

    /// <summary>The player decided to join or found this guild.</summary>
    public void Joined(string uid, int guildId)
    {
        var history = store.HistoryOf(uid);
        history.Joined[guildId] = DateTime.UtcNow.Ticks;
        foreach (int old in history.Joined.Where(entry => IsOver(entry.Value, Week)).Select(entry => entry.Key).ToList()) history.Joined.Remove(old);
    }

    /// <summary>The player decided to leave or disband a guild. Do not call it for players who were removed.</summary>
    public void Left(string uid, bool wasConverted)
    {
        var history = store.HistoryOf(uid);
        if (wasConverted && !history.UsedFreeLeave) history.UsedFreeLeave = true;
        else history.LeftAt = DateTime.UtcNow.Ticks;
    }

    /// <summary>Lets the player join or found a guild right away.</summary>
    /// <returns>False if the player did not have to wait.</returns>
    public bool Forgive(string uid)
    {
        if (WaitUntil(uid) <= DateTime.UtcNow) return false;
        var history = store.HistoryOf(uid);
        history.LeftAt = 0;
        history.Joined.Clear();
        return true;
    }

    /// <summary>Whether the player is in as many guilds as the server allows.</summary>
    public bool IsFull(string uid) => store.GuildsOf(uid).Count() >= MaxGuilds;

    private DateTime WaitUntil(string uid)
    {
        if (store.FindHistory(uid) is not { } history) return DateTime.MinValue;
        var afterLeaving = config.HoursBeforeNextGuild > 0 && history.LeftAt > 0 ? new DateTime(history.LeftAt, DateTimeKind.Utc).AddHours(Math.Min(config.HoursBeforeNextGuild, 24 * 365)) : DateTime.MinValue;

        var recent = history.Joined.Values.Where(ticks => !IsOver(ticks, Week)).Order().ToList();
        var afterWeek = config.MaxNewGuildsPerWeek > 0 && recent.Count >= config.MaxNewGuildsPerWeek
            ? new DateTime(recent[^config.MaxNewGuildsPerWeek], DateTimeKind.Utc) + Week
            : DateTime.MinValue;
        return afterLeaving > afterWeek ? afterLeaving : afterWeek;
    }

    private static bool IsOver(long ticks, TimeSpan span) => new DateTime(ticks, DateTimeKind.Utc) + span <= DateTime.UtcNow;

    private static string Duration(IServerPlayer player, TimeSpan time)
    {
        int minutes = (int)Math.Ceiling(time.TotalMinutes);
        if (minutes >= 24 * 60) return player.Translate("guild-time-days", minutes / (24 * 60), minutes / 60 % 24);
        return minutes >= 60 ? player.Translate("guild-time-hours", minutes / 60, minutes % 60) : player.Translate("guild-time-minutes", minutes);
    }
}
