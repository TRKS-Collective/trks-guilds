using System;
using System.Collections.Generic;
using System.Linq;
using TrksCore.Api;
using TrksCore.Internal;
using TrksGuilds.Guild;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace TrksGuilds;

/// <summary>Starts the guilds. They need TRKS Core, TRKS Essentials only adds chat completion for the commands.</summary>
public class TrksGuildsModSystem : ModSystem
{
    public const string LangDomain = "trksguilds";

    private const string SettingsFileName = "trksguilds.json", EssentialsFileName = "trksessentials.json";
    private const string Repository = "https://github.com/TRKS-Collective/trks-guilds";
    private const string ModDbPage = "";
    private const string EssentialsId = "trksessentials", FirstEssentialsWithoutGuilds = "0.6.1";

    private GuildModule? guilds;
    private GuildClient? client;

    /// <summary>In the ObjectCache of the game: a function that says whether two players are in the same guild. TRKS Companions uses it, never rename it.</summary>
    private const string SameGuildKey = "trksguilds-sameguild";

    // After TRKS Essentials (11), so it is clear whether an old version of it already runs the guilds.
    public override double ExecuteOrder() => 12;

    public override void StartServerSide(ICoreServerAPI api)
    {
        // An old version of TRKS Essentials may own the guilds. The settings are not touched then.
        if (IsRunByEssentials(api))
        {
            StayOff(api);
            return;
        }

        TrksMod.Register(api, Mod, Repository, ModDbPage);
        var settings = new SettingsFile<GuildConfig>(api, Mod.Logger, SettingsFileName, createFirst: () => FromEssentials(api));
        var commands = new ModCommands(api, Mod, PlayerText.Texts, "trks-guilds", "guilds");
        guilds = new GuildModule(api, settings.Current, commands, new SafeTeleport(api), Mod.Logger);
        guilds.Start();
        api.ObjectCache[SameGuildKey] = (System.Func<string, string, bool>)guilds.AreInSameGuild;
        commands.UseSettings(settings);
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        client = new GuildClient(api, Mod.Logger);
        client.Start();
    }

    public override void Dispose()
    {
        guilds?.Dispose();
        client?.Dispose();
    }

    /// <summary>Until version 0.6.0 the guilds were a part of TRKS Essentials, so the first start takes over what admins had set there.</summary>
    private GuildConfig FromEssentials(ICoreServerAPI api)
    {
        var config = new GuildConfig();
        try
        {
            if (api.LoadModConfig(EssentialsFileName)?["Guild"] is not { Exists: true } section) return config;
            config = section.AsObject(config) ?? config;
            Mod.Logger.Notification("Took over the guild settings from {0}.", EssentialsFileName);
        }
        catch (Exception e)
        {
            Mod.Logger.Warning("Could not take over the guild settings from {0}, using default settings: {1}", EssentialsFileName, e.Message);
        }
        return config;
    }

    private static bool IsRunByEssentials(ICoreServerAPI api)
        => api.ModLoader.GetMod(EssentialsId) is { } essentials
            && GameVersion.IsNewerVersionThan(FirstEssentialsWithoutGuilds, essentials.Info!.Version)
            && api.ChatCommands.Get("guild") != null;

    /// <summary>TRKS Essentials 0.5.0 and 0.6.0 still have the guilds themselves. Two mods must never change the same guilds.</summary>
    private void StayOff(ICoreServerAPI api)
    {
        Mod.Logger.Warning("TRKS Guilds stays off, because this version of TRKS Essentials still has the guilds itself. Update TRKS Essentials to 0.6.1 or newer.");
        ConsoleReport.AddNotes(api, LangDomain, language => [new(ConsoleReport.Off, PlayerText.In(language, "console-off-essentials"))]);
        api.Event.PlayerNowPlaying += player =>
        {
            if (player.HasPrivilege(Privilege.controlserver)) player.Tell("stays-off-essentials");
        };
    }
}
