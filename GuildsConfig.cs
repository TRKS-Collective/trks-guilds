using TrksGuilds.Guild;

namespace TrksGuilds;

/// <summary>The settings file.</summary>
public class GuildsConfig : GuildConfig
{
    /// <summary>Shows the list of TRKS mods with their versions and links in chat when an admin joins.</summary>
    public bool JoinMessage { get; set; } = true;

    /// <summary>Looks for newer versions and other TRKS mods on GitHub and in the ModDB and shows them in the same message.</summary>
    public bool UpdateCheck { get; set; } = true;
}
