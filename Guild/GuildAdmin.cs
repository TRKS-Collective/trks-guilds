using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TrksGuilds.Companions;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Answer = (bool Success, string Text);

namespace TrksGuilds.Guild;

/// <summary>
/// "/op-trks guilds" lets server admins change every guild, also from the server console and without being a member.
/// </summary>
public class GuildAdmin
{
    public const string Area = "guilds", OldCommand = "op-guild";

    private const string Confirm = "confirm";

    private readonly ICoreServerAPI api;
    private readonly GameGroups groups;
    private readonly GuildStore store;
    private readonly Guilds guilds;
    private readonly GuildLimits limits;
    private readonly CompanionModule companions;

    public GuildAdmin(ICoreServerAPI api, GameGroups groups, GuildStore store, Guilds guilds, GuildLimits limits, CompanionModule companions)
    {
        this.api = api;
        this.groups = groups;
        this.store = store;
        this.guilds = guilds;
        this.limits = limits;
        this.companions = companions;
    }

    /// <param name="command">Gets all subcommands.</param>
    /// <param name="wrap">Changes every handler, for the old name of the command.</param>
    public IChatCommand Register(IChatCommand command, System.Func<OnCommandDelegate, OnCommandDelegate>? wrap = null)
    {
        var parsers = api.ChatCommands.Parsers;
        command.WithDescription(Text(Lang.CurrentLocale, "guild-admin-description"))
            .RequiresPrivilege(Privilege.controlserver);

        void Add(string name, ICommandArgumentParser[] arguments, System.Func<string, string[], Answer> action)
            => command.BeginSubCommand(name)
                .WithDescription(Text(Lang.CurrentLocale, $"guild-admin-{name}-description"))
                .WithArgs(arguments)
                .HandleWith((wrap ?? (handler => handler))(args =>
                {
                    guilds.TakeOverChanges(); // So the answer fits to what admins did with /group just before.
                    string[] words = arguments.Select((_, index) => args.Parsers[index].IsMissing ? "" : (args[index] as string ?? "").Trim()).ToArray();
                    var (success, text) = action(PlayerText.LanguageOf(args.Caller), words);
                    return success ? TextCommandResult.Success(text) : TextCommandResult.Error(text);
                }))
                .EndSubCommand();

        Add("list", [], (language, _) => List(language));
        Add("convert", [parsers.Word("group")], (language, words) => Convert(language, words[0]));
        Add("leader", [parsers.Word("guild"), parsers.Word("player")], (language, words) => SetLeader(language, words[0], words[1]));
        Add("rank", [parsers.Word("guild"), parsers.Word("player"), parsers.All("rank")], (language, words) => SetRank(language, words[0], words[1], words[2]));
        Add("rename", [parsers.Word("guild"), parsers.Word("name")], (language, words) => Rename(language, words[0], words[1]));
        Add("delhome", [parsers.Word("guild"), parsers.Word("home")], (language, words) => DeleteHome(language, words[0], words[1]));
        Add("disband", [parsers.Word("guild"), parsers.OptionalWord(Confirm)], (language, words) => Disband(language, words[0], words[1]));
        Add("clearwait", [parsers.Word("player")], (language, words) => ClearWait(language, words[0]));

        // This one needs the player and not only words.
        command.BeginSubCommand("tame")
            .WithDescription(Text(Lang.CurrentLocale, "guild-admin-tame-description"))
            .HandleWith((wrap ?? (handler => handler))(args =>
            {
                var (success, text) = CompanionCommands.TameNearest(api, companions, args.Caller.Player as IServerPlayer, PlayerText.LanguageOf(args.Caller));
                return success ? TextCommandResult.Success(text) : TextCommandResult.Error(text);
            }))
            .EndSubCommand();
        return command;
    }

    public IEnumerable<Suggestion> Suggest(IServerPlayer player, string[] arguments)
    {
        if (arguments.Length == 0)
        {
            return new[] { "list", "convert", "leader", "rank", "rename", "delhome", "disband", "clearwait", "tame" }
                .Select(name => new Suggestion(name, player.Translate($"guild-admin-{name}-description")));
        }

        string subcommand = arguments[0].ToLowerInvariant();
        if (arguments.Length == 1)
        {
            return subcommand switch
            {
                "convert" => PlainGroups().Select(group => new Suggestion(group.Name)),
                "leader" or "rank" or "rename" or "delhome" or "disband" => AllGuilds().Select(group => new Suggestion(group.Name)),
                "clearwait" => api.World.AllOnlinePlayers.Where(other => other.PlayerName != null).Select(other => new Suggestion(other.PlayerName)),
                _ => []
            };
        }

        if (FindGuild(arguments[1]) is not var (group, data)) return [];
        return (subcommand, arguments.Length) switch
        {
            ("leader" or "rank", 2) => data.Members.Keys.Where(uid => uid != group.OwnerUID).Select(uid => new Suggestion(groups.NameOf(uid), guilds.RankName(player, group.Uid, uid))),
            ("rank", 3) => data.Ranks.Select(rank => new Suggestion(Guilds.RankName(player, rank))),
            ("delhome", 2) => data.Homes.Select(home => new Suggestion(home.Name)),
            ("disband", 2) => [new(Confirm)],
            _ => []
        };
    }

    private Answer List(string language)
    {
        var text = new StringBuilder();
        foreach (var group in AllGuilds()) text.Append(text.Length > 0 ? "\n" : "").Append(Text(language, "guild-admin-list-line", group.Name, groups.NameOf(group.OwnerUID), store.Find(group.Uid)!.Members.Count));
        if (text.Length == 0) text.Append(Text(language, "guild-admin-list-none"));

        string plain = string.Join(", ", PlainGroups().Select(group => group.Name));
        if (plain != "") text.Append('\n').Append(Text(language, "guild-admin-list-groups", plain));
        return (true, text.ToString());
    }

    private Answer Convert(string language, string name)
    {
        if (groups.FindByName(name) is not { } group) return Fail(language, "guild-admin-nogroup", name);
        if (store.IsGuild(group.Uid)) return Fail(language, "guild-convert-already", group.Name);

        // Waiting times do not matter here, because the owner did not decide this. Being in too many guilds does.
        bool hasOwner = groups.Contains(group.Uid, group.OwnerUID);
        if (hasOwner && limits.IsFull(group.OwnerUID)) return Fail(language, "guild-admin-ownerfull", group.Name, groups.NameOf(group.OwnerUID));

        // Without an owner the best remaining member leads, so there has to be one.
        if (!hasOwner && !groups.MembersOf([group.Uid])[group.Uid].Exists(member => limits.MayJoin(member.Uid))) return Fail(language, "guild-admin-nobody", group.Name);

        int guests = guilds.MakeGuild(group);
        guilds.TakeOverChanges();
        return guests == 0 ? Done(language, "guild-done-convert", group.Name) : Done(language, "guild-done-convert-guests", group.Name, guests);
    }

    private Answer SetLeader(string language, string guildName, string playerName)
    {
        if (FindGuild(guildName) is not var (group, data)) return Fail(language, "guild-admin-noguild", guildName);
        if (FindMember(data, playerName) is not { } uid) return Fail(language, "guild-nomember", playerName);
        if (uid == group.OwnerUID) return Fail(language, "guild-admin-leads", groups.NameOf(uid), group.Name);
        guilds.SetLeader(group.Uid, uid);
        return Done(language, "guild-admin-done-leader", groups.NameOf(uid), group.Name);
    }

    private Answer SetRank(string language, string guildName, string playerName, string rankName)
    {
        if (FindGuild(guildName) is not var (group, data)) return Fail(language, "guild-admin-noguild", guildName);
        if (FindMember(data, playerName) is not { } uid) return Fail(language, "guild-nomember", playerName);
        if (uid == group.OwnerUID) return Fail(language, "guild-admin-rank-leader", groups.NameOf(uid), group.Name);

        var rank = data.Ranks.Find(rank => Same(Guilds.RankName(language, rank), rankName));
        if (rank == null) return Fail(language, "guild-rank-which", string.Join(", ", data.Ranks.Select(rank => Guilds.RankName(language, rank))));
        if (data.RankOf(uid) == rank) return Fail(language, "guild-rank-same", groups.NameOf(uid));
        guilds.SetRank(group.Uid, uid, rank);
        return Done(language, "guild-done-rank", groups.NameOf(uid), Guilds.RankName(language, rank));
    }

    private Answer Rename(string language, string guildName, string name)
    {
        if (FindGuild(guildName) is not var (group, _)) return Fail(language, "guild-admin-noguild", guildName);
        if (!Guilds.IsGroupName(name)) return Fail(language, "guild-badname");
        if (!groups.IsNameFree(name) && !(Same(group.Name, name) && group.Name != name)) return Fail(language, "guild-admin-nametaken", name);
        groups.Rename(group, name);
        return Done(language, "guild-done-rename", name);
    }

    private Answer DeleteHome(string language, string guildName, string homeName)
    {
        if (FindGuild(guildName) is not var (_, data)) return Fail(language, "guild-admin-noguild", guildName);
        if (data.Homes.Find(home => Same(home.Name, homeName)) is not { } home) return Fail(language, "guild-home-unknown", string.Join(", ", data.Homes.Select(home => home.Name)));
        data.Homes.Remove(home);
        return Done(language, "guild-home-deleted", home.Name);
    }

    private Answer Disband(string language, string guildName, string confirm)
    {
        if (FindGuild(guildName) is not var (group, data)) return Fail(language, "guild-admin-noguild", guildName);
        if (!Same(confirm, Confirm)) return Done(language, "guild-admin-disband-confirm", group.Name, data.Members.Count);
        groups.Disband(group);
        guilds.Disbanded(group.Uid, by: null);
        return Done(language, "guild-done-disband", group.Name);
    }

    private Answer ClearWait(string language, string playerName)
    {
        if (groups.UidOf(playerName) is not { } uid) return Fail(language, "guild-admin-noplayer", playerName);
        return limits.Forgive(uid) ? Done(language, "guild-admin-done-clearwait", groups.NameOf(uid)) : Fail(language, "guild-admin-nowait", groups.NameOf(uid));
    }

    private IEnumerable<PlayerGroup> AllGuilds() => groups.All.Where(group => store.IsGuild(group.Uid));

    private IEnumerable<PlayerGroup> PlainGroups() => groups.All.Where(group => !store.IsGuild(group.Uid));

    private (PlayerGroup Group, GuildData Data)? FindGuild(string name)
        => groups.FindByName(name) is { } group && store.Find(group.Uid) is { } data ? (group, data) : null;

    private string? FindMember(GuildData data, string name) => groups.UidOf(name) is { } uid && data.Members.ContainsKey(uid) ? uid : null;

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static string Text(string language, string key, params object[] args) => PlayerText.In(language, key, args);

    private static Answer Done(string language, string key, params object[] args) => (true, Text(language, key, args));

    private static Answer Fail(string language, string key, params object[] args) => (false, Text(language, key, args));
}
