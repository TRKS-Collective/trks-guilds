using System.Collections.Generic;
using HarmonyLib;
using TrksGuilds.Shared;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Answer = (bool Success, string Text);

namespace TrksGuilds.Guild;

/// <summary>
/// Makes /group follow the ranks when it is used for a guild, so nobody gets around them. Ordinary groups are not touched.
/// If a game update makes this impossible, the levels of the game still only allow a part of what the ranks do.
/// </summary>
public class GroupCommands
{
    private readonly ICoreServerAPI api;
    private readonly GameGroups groups;
    private readonly GuildStore store;
    private readonly Guilds guilds;

    public GroupCommands(ICoreServerAPI api, GameGroups groups, GuildStore store, Guilds guilds)
    {
        this.api = api;
        this.groups = groups;
        this.store = store;
        this.guilds = guilds;
    }

    public void Start(ILogger logger)
    {
        // With one word the command means the chat it is typed in, with two the first one is the group.
        Wrap("invite", logger, args => TargetOf(args, 1), (player, id, args) => guilds.Invite(player, id, LastWord(args)));
        Wrap("kick", logger, args => TargetOf(args, 1), (player, id, args) => guilds.Kick(player, id, LastWord(args)));
        Wrap("rename", logger, args => TargetOf(args, 1), (player, id, args) => guilds.Rename(player, id, LastWord(args)));
        Wrap("leave", logger, args => TargetOf(args, 0), (player, id, _) => guilds.Leave(player, id));
        Wrap("op", logger, args => TargetOf(args, 1), (player, _, _) => (false, player.Translate("guild-group-op")));
        Wrap("deop", logger, args => TargetOf(args, 1), (player, _, _) => (false, player.Translate("guild-group-op")));
        Wrap("join", logger, args => NamedGroup(args), (player, id, _) => groups.Find(id)?.JoinPolicy == "everyone" ? guilds.Join(player, id) : (false, player.Translate("guild-noinvite")));
        Wrap("acceptinvite", logger, args => NamedGroup(args), (player, id, _) => guilds.Accept(player, id));

        // The game asks first, so this one only has to notice when it is done.
        WrapWith("confirmdisband", logger, original => args =>
        {
            int id = TargetOf(args, 0);
            var result = original(args);
            if (!groups.IsRunning && store.IsGuild(id) && groups.Find(id) == null) guilds.Disbanded(id, args.Caller.Player as IServerPlayer);
            return result;
        });
    }

    private void Wrap(string name, ILogger logger, System.Func<TextCommandCallingArgs, int> target, System.Func<IServerPlayer, int, TextCommandCallingArgs, Answer> action)
        => WrapWith(name, logger, original => args =>
        {
            int id = target(args);
            if (groups.IsRunning || !store.IsGuild(id) || args.Caller.Player is not IServerPlayer player) return original(args);
            var (success, text) = action(player, id, args);
            return success ? TextCommandResult.Success(text) : TextCommandResult.Error(text);
        });

    private void WrapWith(string name, ILogger logger, System.Func<OnCommandDelegate, OnCommandDelegate> wrap)
    {
        var command = api.ChatCommands.Get("group")?.AllSubcommands.GetValueOrDefault(name);
        if (command == null || AccessTools.Field(command.GetType(), "handler")?.GetValue(command) is not OnCommandDelegate original)
        {
            logger.Warning("\"/group {0}\" does not follow the ranks of guilds, this game version may not be supported.", name);
            return;
        }
        command.HandleWith(wrap(original));
    }

    /// <summary>The group a command of the game is about.</summary>
    /// <param name="optional">Position of the word that is missing if the command means the chat it is typed in.</param>
    private int TargetOf(TextCommandCallingArgs args, int optional)
        => args.Parsers[optional].IsMissing ? args.Caller.FromChatGroupId : groups.FindByName(args[0] as string ?? "")?.Uid ?? 0;

    private int NamedGroup(TextCommandCallingArgs args)
        => int.TryParse(args[0] as string, out int id) ? id : groups.FindByName(args[0] as string ?? "")?.Uid ?? 0;

    private static string LastWord(TextCommandCallingArgs args) => (args.Parsers[1].IsMissing ? args[0] : args[1]) as string ?? "";
}
