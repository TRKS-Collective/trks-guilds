using System;
using System.Collections.Generic;
using System.Linq;
using TrksGuilds.Guild;
using TrksGuilds.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace TrksGuilds;

/// <summary>Starts the guilds. They run without any other mod, TRKS Essentials only adds chat completion for the commands.</summary>
public class TrksGuildsModSystem : ModSystem
{
    public const string LangDomain = "trksguilds";

    private const string HelpTopic = "guilds";
    private const string Repository = "https://github.com/TRKS-Collective/trks-guilds";
    private const string ModDbPage = "";
    private const string EssentialsId = "trksessentials";

    private GuildModule? guilds;
    private GuildClient? client;
    private UpdateCheck? updateCheck;

    // After TRKS Essentials (11), so it is clear whether an old version of it already runs the guilds.
    public override double ExecuteOrder() => 12;

    public override void StartServerSide(ICoreServerAPI api)
    {
        // Another mod may own the guilds, an old version of TRKS Essentials for example. The settings are not touched then.
        if (api.ChatCommands.Get("guild") != null)
        {
            StayOff(api);
            return;
        }

        var settings = new SettingsFile(api, Mod.Logger);
        new ConsoleReport(api, Mod, settings.Current.ConsoleReport, settings.Current.ConsoleLogo, _ => []);
        UpdatePopup.Start(api, settings.Current.UpdatePopup);
        var clients = new ClientPresence(api);
        guilds = new GuildModule(api, settings.Current, clients, new SafeTeleport(api), Mod.Logger);
        guilds.Start();
        foreach (string command in guilds.Commands.Concat(guilds.Aliases))
        {
            SharedCommands.Add(api, command, (player, arguments) => guilds.Suggest(player, command, arguments).Select(word => KeyValuePair.Create(word.Value, word.Hint)));
        }

        string[] reload = ReloadCommand.Register(api, Mod.Logger, HelpTopic, settings.Reload) ? [ReloadCommand.Command] : [];
        string[] debug = DebugCommand.Register(api, Mod.Logger) ? [DebugCommand.Command] : [];
        clients.Commands = () => [.. guilds.Commands, .. guilds.Aliases, HelpTopic, .. reload, .. debug];
        new CommandHelp(api, Mod.Info!, HelpTopic, [.. guilds.Commands, .. reload, .. debug]).Start(Mod.Logger);

        if (!settings.Current.JoinMessage) return;
        var message = new ActiveModsMessage(api, Mod.Info!, Repository, ModDbPage);
        updateCheck = new UpdateCheck(api, Mod.Logger, message.SetPublishedMods);
        if (settings.Current.UpdateCheck) updateCheck.Start();
    }

    /// <summary>Only runs for players who installed the mod. Everybody else can join and use the commands.</summary>
    public override void StartClientSide(ICoreClientAPI api)
    {
        ClientPresence.Announce(api, new DotCommands(api).SetNames);
        client = new GuildClient(api, Mod.Logger);
        client.Start();
        UpdatePopup.Start(api);
    }

    public override void Dispose()
    {
        guilds?.Dispose();
        client?.Dispose();
        updateCheck?.Dispose();
    }

    /// <summary>TRKS Essentials 0.5.0 and 0.6.0 still have the guilds themselves. Two mods must never change the same guilds.</summary>
    private void StayOff(ICoreServerAPI api)
    {
        bool isEssentials = api.ModLoader.IsModEnabled(EssentialsId);
        Mod.Logger.Warning(isEssentials
            ? "TRKS Guilds stays off, because this version of TRKS Essentials still has the guilds itself. Update TRKS Essentials to 0.6.1 or newer."
            : "TRKS Guilds stays off, because another mod already uses /guild.");
        new ConsoleReport(api, Mod, true, null, language => [new(ConsoleReport.Off, PlayerText.In(language, isEssentials ? "console-off-essentials" : "console-off-other"))]);
        UpdatePopup.Start(api, null);
        api.Event.PlayerNowPlaying += player =>
        {
            if (player.HasPrivilege(Privilege.controlserver)) player.Tell(isEssentials ? "stays-off-essentials" : "stays-off-other");
        };
    }
}
