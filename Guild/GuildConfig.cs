namespace TrksGuilds.Guild;

/// <summary>The rules for guilds. Part of the settings file.</summary>
public class GuildConfig
{
    /// <summary>Lets members see the health of each other, at the edge of the screen and in the window.</summary>
    public bool ShowHealth { get; set; } = true;

    /// <summary>How many homes a guild can have, at most 2. 0 switches them off.</summary>
    public int MaxHomes { get; set; } = 2;

    /// <summary>Seconds a player has to wait between two uses of a guild home. 0 disables the cooldown.</summary>
    public int HomeCooldownSeconds { get; set; } = 0;

    /// <summary>How many guilds a player can be in at the same time, at least 1.</summary>
    public int MaxGuildsPerPlayer { get; set; } = 1;

    /// <summary>Real hours until a player can join or found the next guild after leaving or disbanding one. 0 switches it off.</summary>
    public double HoursBeforeNextGuild { get; set; } = 24;

    /// <summary>How many new guilds a player can join or found within seven days. 0 means no limit.</summary>
    public int MaxNewGuildsPerWeek { get; set; } = 2;
}
