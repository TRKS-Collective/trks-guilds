using System;
using System.Collections.Generic;
using System.Linq;
using TrksCore.Api;
using TrksCore.Internal;
using TrksGuilds.Companions;
using TrksGuilds.Guild;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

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
    private CompanionClient? companionClient;

    /// <summary>Only on the server. Null if the guilds do not run.</summary>
    public CompanionModule? Companions { get; private set; }

    // After TRKS Essentials (11), so it is clear whether an old version of it already runs the guilds.
    public override double ExecuteOrder() => 12;

    /// <summary>Everything the game has to know on both sides before it reads the animals and blocks.</summary>
    public override void Start(ICoreAPI api)
    {
        api.RegisterEntityBehaviorClass(CompanionBehavior.Code, typeof(CompanionBehavior));
        api.RegisterBlockClass("TrksBowl", typeof(BlockBowl));
        api.RegisterBlockEntityClass("TrksBowl", typeof(BlockEntityBowl));
        api.RegisterBlockClass("TrksCompanionBed", typeof(BlockCompanionBed));
        api.RegisterBlockBehaviorClass(LiveTrapBehavior.Code, typeof(LiveTrapBehavior));
        if (api.Side != EnumAppSide.Server) return;

        AiTaskRegistry.Register<CompanionWalk>(CompanionWalk.Code);
        AiTaskRegistry.Register<CompanionChase>(CompanionChase.Code);
        AiTaskRegistry.Register<CompanionBite>(CompanionBite.Code);
        GrowUpPatch.Start(Mod.Logger);
    }

    public override void AssetsFinalize(ICoreAPI api) => LiveTrapBehavior.AllowAllAnimals(api);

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
        Companions = new CompanionModule(api, settings.Current.Companions, guilds.AreInSameGuild);
        guilds.Companions = Companions;
        guilds.Start();
        Companions.Start(commands);
        commands.UseSettings(settings);
    }

    /// <summary>Only runs for players who installed the mod. Everybody else can join and use the commands.</summary>
    public override void StartClientSide(ICoreClientAPI api)
    {
        client = new GuildClient(api, Mod.Logger);
        client.Start();
        companionClient = new CompanionClient(api, client);
        companionClient.Start();
    }

    public override void Dispose()
    {
        guilds?.Dispose();
        Companions?.Dispose();
        GrowUpPatch.Stop();
        companionClient?.Dispose();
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
