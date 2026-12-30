using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrksGuilds.Shared;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Answer = (bool Success, string Text);

namespace TrksGuilds;

/// <summary>Reads trksguilds.json, at the start and again for "/op-trks reload guilds".</summary>
public class SettingsFile
{
    private const string FileName = "trksguilds.json";
    private const string EssentialsFile = "trksessentials.json";

    // The list of mods and the update check are only started together with the server.
    private static readonly string[] NeedRestart = [nameof(GuildsConfig.JoinMessage), nameof(GuildsConfig.UpdateCheck),
        nameof(GuildsConfig.ConsoleReport), nameof(GuildsConfig.ConsoleLogo), nameof(GuildsConfig.UpdatePopup)];

    private readonly ICoreServerAPI api;
    private readonly ILogger logger;

    public SettingsFile(ICoreServerAPI api, ILogger logger)
    {
        this.api = api;
        this.logger = logger;
        Current = Load();
    }

    /// <summary>A reload changes this object instead of replacing it.</summary>
    public GuildsConfig Current { get; }

    /// <summary>Takes over what changed in the file. If it cannot be read, everything stays as it is.</summary>
    public Answer Reload(string language)
    {
        GuildsConfig fresh;
        try
        {
            fresh = api.LoadModConfig<GuildsConfig>(FileName) ?? new GuildsConfig();
        }
        catch (Exception e)
        {
            logger.Warning("Could not read {0} again, the settings stay as they are: {1}", FileName, e.Message);

            // The game formats every answer once more, so braces in it would be an error.
            string reason = e.Message.Replace("<", "&lt;").Replace('{', '(').Replace('}', ')');
            return (false, PlayerText.In(language, "reload-broken", FileName, reason));
        }

        var changed = new List<string>();
        var waiting = new List<string>();
        TakeOver(fresh, changed, waiting);
        logger.Notification("Settings read again. Changed: {0}. Need a restart: {1}.", ListOf(changed), ListOf(waiting));

        var lines = new List<string>();
        if (changed.Count > 0) lines.Add(PlayerText.In(language, "reload-changed", ListOf(changed)));
        if (waiting.Count > 0) lines.Add(PlayerText.In(language, "reload-restart", ListOf(waiting)));
        return (true, lines.Count > 0 ? string.Join('\n', lines) : PlayerText.In(language, "reload-same"));
    }

    private void TakeOver(GuildsConfig fresh, List<string> changed, List<string> waiting)
    {
        foreach (var property in typeof(GuildsConfig).GetProperties())
        {
            object? newValue = property.GetValue(fresh);
            if (Equals(newValue, property.GetValue(Current))) continue;

            bool needsRestart = NeedRestart.Contains(property.Name);
            (needsRestart ? waiting : changed).Add($"{property.Name} = {(newValue is bool ? newValue.ToString()!.ToLowerInvariant() : Convert.ToString(newValue, CultureInfo.InvariantCulture))}");
            if (!needsRestart) property.SetValue(Current, newValue);
        }
    }

    private static string ListOf(List<string> settings) => settings.Count == 0 ? "-" : string.Join(", ", settings);

    private GuildsConfig Load()
    {
        try
        {
            var config = api.LoadModConfig<GuildsConfig>(FileName) ?? FromEssentials();
            api.StoreModConfig(config, FileName);
            return config;
        }
        catch (Exception e)
        {
            // Do not write here, so a file with a typo is not overwritten.
            logger.Error("Could not read {0}, using default settings.", FileName);
            logger.Error(e);
            return new GuildsConfig();
        }
    }

    /// <summary>Until version 0.6.0 the guilds were a part of TRKS Essentials, so the first start takes over what admins had set there.</summary>
    private GuildsConfig FromEssentials()
    {
        var config = new GuildsConfig();
        try
        {
            var old = api.LoadModConfig(EssentialsFile);
            if (old?["Guild"] is not { Exists: true } section) return config;
            config = section.AsObject(config) ?? config;
            config.JoinMessage = old["JoinMessage"].AsBool(true);
            config.UpdateCheck = old["UpdateCheck"].AsBool(true);
            config.ConsoleReport = old["ConsoleReport"].AsBool(true);
            config.ConsoleLogo = old["ConsoleLogo"].AsString("auto");
            config.UpdatePopup = old["UpdatePopup"].AsString("admins");
            logger.Notification("Took over the guild settings from {0}.", EssentialsFile);
        }
        catch (Exception e)
        {
            logger.Warning("Could not take over the guild settings from {0}, using default settings: {1}", EssentialsFile, e.Message);
        }
        return config;
    }
}
