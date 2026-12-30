using TrksGuilds.Guild;

namespace TrksGuilds;

/// <summary>The settings file.</summary>
public class GuildsConfig : GuildConfig
{
    /// <summary>Shows the list of TRKS mods with their versions and links in chat when an admin joins.</summary>
    public bool JoinMessage { get; set; } = true;

    /// <summary>Looks for newer versions and other TRKS mods on GitHub and in the ModDB and shows them in the same message.</summary>
    public bool UpdateCheck { get; set; } = true;

    /// <summary>Shows the TRKS logo and the state of all TRKS mods in the console of a dedicated server. False in one TRKS mod switches it off for all.</summary>
    public bool ConsoleReport { get; set; } = true;

    /// <summary>The logo in it: "auto" takes simple characters if the console cannot show the real logo, "full" and "plain" force one of them, "off" leaves it out.</summary>
    public string ConsoleLogo { get; set; } = "auto";

    /// <summary>Who sees a popup in the game when there is a new version: "admins", "all" or "off". It is the same popup for all TRKS mods, so "off" in one of them counts for all.</summary>
    public string UpdatePopup { get; set; } = "admins";
}
