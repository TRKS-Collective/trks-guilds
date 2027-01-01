using TrksCore.Api;

namespace TrksGuilds.Guild;

/// <summary>The rules for guilds. Part of the settings file.</summary>
public class GuildConfig
{
    /// <summary>How many homes a guild can have, at most 2. 0 switches them off.</summary>
    [SettingGroup("guild")]
    [SettingRange(0, 2)]
    public int MaxHomes { get; set; } = 2;

    /// <summary>Seconds a player has to wait between two uses of a guild home. 0 disables the cooldown.</summary>
    [SettingGroup("guild")]
    [SettingRange(0)]
    public int HomeCooldownSeconds { get; set; } = 0;

    /// <summary>Lets members see the health of each other, at the edge of the screen and in the window.</summary>
    [SettingGroup("guild")]
    public bool ShowHealth { get; set; } = true;

    /// <summary>Shows the name of the guild behind the names of its members in the chat, as in "Alva [Wolves]: Hello".</summary>
    [SettingGroup("guild")]
    public bool ShowNameInChat { get; set; } = true;

    /// <summary>How many guilds a player can be in at the same time, at least 1.</summary>
    [SettingGroup("join")]
    [SettingRange(1)]
    public int MaxGuildsPerPlayer { get; set; } = 1;

    /// <summary>Real hours until a player can join or found the next guild after leaving or disbanding one. 0 switches it off.</summary>
    [SettingGroup("join")]
    [SettingRange(0, 8760)]
    public double HoursBeforeNextGuild { get; set; } = 24;

    /// <summary>How many new guilds a player can join or found within seven days. 0 means no limit.</summary>
    [SettingGroup("join")]
    [SettingRange(0)]
    public int MaxNewGuildsPerWeek { get; set; } = 2;

    /// <summary>Lets members mark claims in the guild window and share them with the guild and its allies.</summary>
    [SettingGroup("map")]
    public bool Claims { get; set; } = true;

    /// <summary>Shows the own claims and those shared with the guild on the map of each member.</summary>
    [SettingGroup("map")]
    public bool ClaimsOnMap { get; set; } = true;

    /// <summary>Lets members ping places on the map for the whole guild.</summary>
    [SettingGroup("map")]
    public bool MapPing { get; set; } = true;

    /// <summary>Seconds until a ping disappears from the map.</summary>
    [SettingGroup("map")]
    [SettingRange(1, 60)]
    public int MapPingSeconds { get; set; } = 8;

    /// <summary>How many pings in a row are allowed before a player has to wait.</summary>
    [SettingGroup("map")]
    [SettingRange(1)]
    public int MapPingMaxInARow { get; set; } = 3;

    /// <summary>Seconds of that wait. 0 switches it off.</summary>
    [SettingGroup("map")]
    [SettingRange(0, 3600)]
    public int MapPingPauseSeconds { get; set; } = 10;
}
