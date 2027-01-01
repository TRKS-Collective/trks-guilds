using System;
using System.Collections.Generic;
using System.Linq;
using TrksCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Answer = (bool Success, string Text);

namespace TrksGuilds.Companions;

/// <summary>"/companion" does the same as the menu, also for players without a mouse at hand. "/op-trks guilds tame" is for tests by admins.</summary>
public class CompanionCommands
{
    public const string Command = "companion";

    private static readonly string[] Orders = ["follow", "stay", "guard", "home", "come", "go", "pet", "search", "gather", "dig", "hunt", "stop"];
    private static readonly string[] FindWords = ["anything", "food", "animals", "danger", "resin", "ore"];
    private static readonly string[] SharingWords = ["nobody", "guild", "everybody"];

    private readonly ICoreServerAPI api;
    private readonly CompanionModule companions;

    public CompanionCommands(ICoreServerAPI api, CompanionModule companions)
    {
        this.api = api;
        this.companions = companions;
    }

    public void Register(ModCommands commands)
    {
        var parsers = api.ChatCommands.Parsers;
        var command = commands.Root.BeginSubCommand(Command)
            .WithDescription(PlayerText.Texts.Local("help-companion"))
            .RequiresPrivilege(Privilege.chat)
            .RequiresPlayer()
            .WithArgs(parsers.OptionalWord("action"), parsers.OptionalAll("name"))
            .HandleWith(args =>
            {
                string Word(int index) => args.Parsers[index].IsMissing ? "" : (args[index] as string ?? "").Trim();
                var (success, text) = Run((IServerPlayer)args.Caller.Player!, Word(0).ToLowerInvariant(), Word(1));
                return success ? TextCommandResult.Success(text) : TextCommandResult.Error(text);
            });
        string longName = $"{commands.Main} {Command}";
        commands.AddShortcut(Command, longName, () => command.WithRootAlias(Command), (player, arguments) => Suggest(player, arguments));
        commands.AddHelp(new(Command, longName, Command, longName));
    }

    /// <param name="arguments">What stands behind "/companion" already.</param>
    public IEnumerable<KeyValuePair<string, string>> Suggest(IServerPlayer player, string[] arguments)
    {
        if (arguments.Length == 0) return new[] { "list" }.Concat(Orders).Concat(["name", "share", "release"]).Select(word => KeyValuePair.Create(word, player.Translate($"companion-{word}-description")));
        var names = Own(player).Select(info => KeyValuePair.Create(info.Name, ""));
        return arguments switch
        {
            ["search"] => names.Concat(FindWords.Select(word => KeyValuePair.Create(word, ""))),
            [_] when arguments[0] != "list" => names,
            ["search", _] => FindWords.Select(word => KeyValuePair.Create(word, "")),
            ["share", _] => SharingWords.Select(word => KeyValuePair.Create(word, "")),
            ["release", _] => [KeyValuePair.Create("confirm", "")],
            _ => []
        };
    }

    private IEnumerable<CompanionInfo> Own(IServerPlayer player) => companions.ListFor(player).Companions.Where(info => info.IsMine);

    private Answer Run(IServerPlayer player, string word, string rest)
    {
        if (word is "" or "list") return List(player);

        // The name comes first and may have spaces, so the longest one that fits counts.
        var found = Own(player).Where(info => rest.StartsWith(info.Name, StringComparison.OrdinalIgnoreCase) && (rest.Length == info.Name.Length || rest[info.Name.Length] == ' ')).MaxBy(info => info.Name.Length);
        string behind = found == null ? "" : rest[found.Name.Length..].Trim();
        if (Orders.Contains(word))
        {
            // Behind "search" can stand what to look for, with or without a name before it.
            int kind = word == "search" ? Array.IndexOf(FindWords, (found == null ? rest : behind).ToLowerInvariant()) : -1;
            if (rest != "" && found == null && kind < 0) return (false, player.Translate("companion-unknown", rest));
            if (word == "search" && behind != "" && kind < 0) return (false, player.Translate("companion-usage"));
            string name = word switch { "go" => "GoTo", "stop" => "StopWork", _ => word };
            var request = new CompanionRequest { Action = Enum.Parse<CompanionAction>(name, ignoreCase: true), Id = found?.Id ?? "", Value = Math.Max(0, kind) };
            if (word == "go")
            {
                if (player.CurrentBlockSelection?.Position is not { } place) return (false, player.Translate("companion-go-where"));
                (request.X, request.Y, request.Z) = (place.X + 0.5, place.Y + 1, place.Z + 0.5);
            }
            return companions.Run(player, request);
        }

        if (word is not ("name" or "share" or "release")) return (false, player.Translate("companion-usage"));
        if (found == null) return (false, player.Translate("companion-unknown", rest));
        switch (word)
        {
            case "name":
                return companions.Run(player, new() { Action = CompanionAction.Rename, Id = found.Id, Text = behind });
            case "share":
                int value = Array.IndexOf(SharingWords, behind.ToLowerInvariant());
                return value < 0 ? (false, player.Translate("companion-usage")) : companions.Run(player, new() { Action = CompanionAction.Share, Id = found.Id, Value = value });
            default:
                return behind.Equals("confirm", StringComparison.OrdinalIgnoreCase)
                    ? companions.Run(player, new() { Action = CompanionAction.Release, Id = found.Id })
                    : (true, player.Translate("companion-release-confirm", found.Name));
        }
    }

    private Answer List(IServerPlayer player)
    {
        var lines = Own(player).Select(info => player.Translate("companion-list-line", info.Name, player.Translate("companion-state-" + StateOf(info)), info.Health, info[Trait.Food], info[Trait.Water], info[Trait.Energy], info[Trait.Trust])).ToList();
        return lines.Count == 0 ? (true, player.Translate("companion-none")) : (true, string.Join("\n", lines));
    }

    /// <summary>One word for what it does, the end of the text keys "companion-state-...".</summary>
    public static string StateOf(CompanionInfo info) => info switch
    {
        { HurtHours: > 0 } => "hurt",
        { Place: CompanionPlace.InTrap } => "trap",
        { Place: CompanionPlace.Away } => "away",
        { Work: not WorkKind.None } => "work-" + info.Work.ToString().ToLowerInvariant(),
        _ => info.Order.ToString().ToLowerInvariant()
    };

    /// <summary>Tames the animal the admin looks at, or the nearest one.</summary>
    public static Answer TameNearest(ICoreServerAPI api, CompanionModule companions, IServerPlayer? player, string language)
    {
        if (player == null) return (false, PlayerText.In(language, "debug-needs-player"));
        if (!companions.IsOn) return (false, PlayerText.In(language, "companion-off"));
        var target = player.CurrentEntitySelection?.Entity?.GetBehavior<CompanionBehavior>()
            ?? api.World.GetNearestEntity(player.Entity.Pos.XYZ, 12, 6, entity => entity.Alive && entity.GetBehavior<CompanionBehavior>() is { Data.IsTame: false })?.GetBehavior<CompanionBehavior>();
        if (target == null || target.Data.IsTame) return (false, PlayerText.In(language, "guild-admin-tame-none"));
        companions.Tame(player, target);
        return (true, PlayerText.In(language, "guild-admin-tame-done", target.Data.Name));
    }
}
