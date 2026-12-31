using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TrksCore.Api;
using TrksCore.Internal;
using TrksGuilds.Claims;
using TrksGuilds.Companions;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Answer = (bool Success, string Text);

namespace TrksGuilds.Guild;

/// <summary>
/// /guild opens a window for the groups of the game and for guilds. A guild is one of these groups with ranks, allies, homes
/// and a colour in addition, so its chat and its invitations are the ones players know from /group.
/// </summary>
public sealed class GuildModule : IDisposable
{
    private const string Command = "guild", OldCommand = "party";
    private const int RefreshMs = 1000;
    private const int SampleSeconds = 30;

    private readonly ICoreServerAPI api;
    private readonly GuildConfig config;
    private readonly ModCommands commands;
    private readonly SafeTeleport teleport;
    private readonly ILogger logger;
    private readonly GuildStore store;
    private readonly GuildLimits limits;
    private readonly GuildNotices notices;
    private readonly PingLimit pingLimit = new();

    // Players with an open window and what they were sent last.
    private readonly Dictionary<string, byte[]> viewers = new();

    // What players with the mod know about their guild while the window is closed.
    private readonly Dictionary<string, byte[]> overviews = new();

    // The same for the claims on their map.
    private readonly Dictionary<string, byte[]> maps = new();
    private readonly Dictionary<string, byte[]> claimMarks = new();
    private readonly Dictionary<string, byte[]> claimRights = new();

    // Players who see invented members in the health display for a moment, and until when.
    private readonly Dictionary<string, long> sampleUntilMs = new();
    private GameGroups groups = null!; // These five are set in Start.
    private Guilds guilds = null!;
    private GuildHomes homes = null!;
    private GuildAdmin admin = null!;
    private ClaimsModule claims = null!;
    private IServerNetworkChannel? channel;
    private long refreshListener;

    public GuildModule(ICoreServerAPI api, GuildConfig config, ModCommands commands, SafeTeleport teleport, ILogger logger)
    {
        this.api = api;
        this.config = config;
        this.commands = commands;
        this.teleport = teleport;
        this.logger = logger;
        store = new GuildStore(api);
        limits = new GuildLimits(config, store);
        notices = new GuildNotices(api, store);
    }

    /// <summary>Set before Start. The commands of the guilds and of the companions share one main command.</summary>
    public CompanionModule? Companions { get; set; }

    public bool AreInSameGuild(string uid, string otherUid) => store.GuildsOf(uid).Any(guild => guilds.IsMember(guild, otherUid));

    public void Start()
    {
        groups = new GameGroups(api, logger);
        guilds = new Guilds(store, groups, limits, notices);
        homes = new GuildHomes(api, config, store, guilds, teleport);
        claims = new ClaimsModule(api, config, groups, store, guilds, commands.Main);

        channel = api.Network.RegisterChannel(GuildNetwork.ChannelName);
        foreach (var type in GuildNetwork.MessageTypes) channel.RegisterMessageType(type);
        channel.SetMessageHandler<GuildRequest>(OnRequest);
        channel.SetMessageHandler<GuildPingRequest>(OnPing);

        RegisterCommands();
        new GroupCommands(api, groups, store, guilds).Start(logger);

        ChatNames.AddTag(api, TagOf);
        api.Event.PlayerDeath += notices.OnDeath;
        api.Event.PlayerDisconnect += OnDisconnect;
        DebugCommand.Add(api, PlayerText.Texts, "guild-health", "debug-guild-health", ShowSampleHealth);
        DebugCommand.Add(api, PlayerText.Texts, "map-ping", "debug-map-ping", ShowSamplePing);
        DebugCommand.Add(api, PlayerText.Texts, "guild-notices", "debug-guild-notices", ShowSampleNotices);
        DebugCommand.Add(api, PlayerText.Texts, "guild-chat", "debug-guild-chat", ShowSampleChat);
        DebugCommand.Add(api, PlayerText.Texts, "guild-claims", "debug-guild-claims", ShowSampleClaims);
        refreshListener = api.Event.RegisterGameTickListener(_ => Refresh(), RefreshMs);
    }

    public void Dispose()
    {
        api.Event.PlayerDeath -= notices.OnDeath;
        api.Event.PlayerDisconnect -= OnDisconnect;
        api.Event.UnregisterGameTickListener(refreshListener);
        claims.Dispose();
    }

    // ---- Chat ----

    /// <summary>The guild behind the name in the chat. In the chat of that guild everybody knows it.</summary>
    private ChatTag? TagOf(IServerPlayer player, int group)
    {
        if (!config.ShowNameInChat) return null;
        int guild = guilds.ActiveGuild(player);
        return guild == 0 || guild == group || groups.Find(guild) is not { } found ? null : new ChatTag(found.Name, GuildColors.HexOf(store.ColorOf(guild)));
    }

    private void RegisterCommands()
    {
        // "/trks-guilds" lists the commands, "/guild" opens the window. What follows behind them is the same.
        AddSubcommands(commands.Root);
        commands.OwnWords = SuggestAll;
        commands.AddShortcut(Command, commands.Main, () => CreateShortcut(Command), Suggest);
        commands.AddHelp(new(Command, commands.Main, Command, $"{commands.Main} open"));

        // The name until TRKS Essentials 0.4.3. Another mod may own it by now.
        commands.AddShortcut(OldCommand, commands.Main, () => CreateShortcut(OldCommand), Suggest, isOptional: true);

        admin = new GuildAdmin(api, groups, store, guilds, limits, Companions!);
        IEnumerable<KeyValuePair<string, string>> AdminWords(IServerPlayer player, string[] arguments) => ToWords(admin.Suggest(player, arguments));
        if (commands.AddAdmin(GuildAdmin.Area, AdminWords) is not { } command) return;
        admin.Register(command);
        AdminCommands.ListSubcommands(command, GuildAdmin.Area, (language, name) => PlayerText.In(language, $"guild-admin-{name}-description"));

        // The name before /op-trks. Remove it in the version after the next release.
        string newName = $"{AdminCommands.Command} {GuildAdmin.Area}";
        commands.AddShortcut(GuildAdmin.OldCommand, newName, () => admin.Register(api.ChatCommands.Create(GuildAdmin.OldCommand), handler => ModCommands.Renamed(handler, "/" + newName)), AdminWords, isOptional: true);
    }

    private IChatCommand CreateShortcut(string name)
        => AddSubcommands(api.ChatCommands.Create(name)
            .WithDescription(Text("guild-description"))
            .RequiresPrivilege(Privilege.chat)
            .RequiresPlayer()
            .HandleWith(OnCommand));

    private IChatCommand AddSubcommands(IChatCommand command)
    {
        var parsers = api.ChatCommands.Parsers;

        void Add(string name, ICommandArgumentParser[] arguments, System.Func<IServerPlayer, TextCommandCallingArgs, Answer> action)
            => command.BeginSubCommand(name)
                .WithDescription(Text($"guild-{name}-description"))
                .RequiresPlayer()
                .WithArgs(arguments)
                .HandleWith(args => ToResult(action((IServerPlayer)args.Caller.Player!, args)))
                .EndSubCommand();

        command.BeginSubCommand("open").WithDescription(Text("guild-open-description")).RequiresPlayer().HandleWith(OnCommand).EndSubCommand();
        Add("home", [parsers.OptionalWord("name")], (player, args) => homes.Go(player, guilds.ActiveGuild(player), Word(args, 0)));
        Add("sethome", [parsers.OptionalWord("name")], (player, args) => homes.Set(player, guilds.ActiveGuild(player), Word(args, 0)));
        Add("delhome", [parsers.Word("name")], (player, args) => homes.Delete(player, guilds.ActiveGuild(player), Word(args, 0)));
        Add("create", [parsers.Word("name")], (player, args) => guilds.Found(player, Word(args, 0)));
        Add("convert", [], (player, args) => guilds.Convert(player, GroupFor(player, args)));
        Add("join", [], (player, args) => guilds.Join(player, GroupFor(player, args)));
        Add("rank", [parsers.Word("player"), parsers.OptionalAll("rank")], (player, args) => GiveRank(player, guilds.ActiveGuild(player), Word(args, 0), Word(args, 1)));
        Add("leader", [parsers.Word("player"), parsers.OptionalWord("confirm")], (player, args)
            => Word(args, 1).Equals("confirm", StringComparison.OrdinalIgnoreCase)
                ? guilds.HandOver(player, guilds.ActiveGuild(player), Word(args, 0))
                : (true, player.Translate("guild-leader-confirm", Word(args, 0))));
        Add("notices", [parsers.WordRange("state", "on", "off")], (player, args) => SetNotices(player, Word(args, 0) == "on"));
        Add("land", [parsers.WordRange("access", ClaimsModule.AccessWords)], (player, args) => claims.ShareHere(player, Word(args, 0)));

        // Only for the links in the chat, so nothing suggests or lists it.
        Add("reshare", [parsers.Int("id"), parsers.WordRange("state", "on", "off")], (player, args) => claims.Reshare(player, (int)args[0], Word(args, 1) == "on"));
        return command;
    }

    private static IEnumerable<KeyValuePair<string, string>> ToWords(IEnumerable<Suggestion> suggestions) => suggestions.Select(word => KeyValuePair.Create(word.Value, word.Hint));

    /// <summary>Behind /trks-guilds there are also the companions, which /guild does not have.</summary>
    private IEnumerable<KeyValuePair<string, string>> SuggestAll(IServerPlayer player, string[] arguments)
    {
        if (arguments is [CompanionCommands.Command, ..]) return new CompanionCommands(api, Companions!).Suggest(player, arguments[1..]);
        var words = Suggest(player, arguments);
        return arguments.Length == 0 ? words.Append(KeyValuePair.Create(CompanionCommands.Command, player.Translate("help-companion"))) : words;
    }

    private IEnumerable<KeyValuePair<string, string>> Suggest(IServerPlayer player, string[] arguments) => ToWords(FindWords(player, arguments));

    /// <summary>Words the chat can offer for the next argument of /guild and /trks-guilds.</summary>
    /// <param name="arguments">The finished arguments before it.</param>
    private IEnumerable<Suggestion> FindWords(IServerPlayer player, string[] arguments)
    {
        int guild = guilds.ActiveGuild(player);
        if (arguments.Length == 0)
        {
            var rights = guilds.RightsOf(guild, player.PlayerUID);
            var words = new List<string> { "open" };
            if (homes.Max > 0 && rights.HasFlag(GuildRights.UseHomes)) words.Add("home");
            if (homes.Max > 0 && rights.HasFlag(GuildRights.SetHomes)) words.AddRange(["sethome", "delhome"]);
            if (rights.HasFlag(GuildRights.AssignRanks)) words.Add("rank");
            if (guilds.IsLeader(guild, player.PlayerUID)) words.Add("leader");
            if (config.Claims && guild != 0) words.Add("land");
            words.AddRange(["create", "convert", "join", "notices"]);
            return words.Select(word => new Suggestion(word, player.Translate($"guild-{word}-description")));
        }

        string subcommand = arguments[0].ToLowerInvariant();
        if (arguments.Length == 1)
        {
            return subcommand switch
            {
                "home" => homes.For(player, guild).Select(home => new Suggestion(home.Name, home.GuildName)),
                "delhome" => store.HomesOf(guild).Select(home => new Suggestion(home.Name)),
                "rank" or "leader" => (store.Find(guild)?.Members.Keys ?? Enumerable.Empty<string>()).Where(uid => uid != player.PlayerUID).Select(uid => new Suggestion(groups.NameOf(uid), guilds.RankName(player, guild, uid))),
                "notices" => [new("on"), new("off")],
                "land" => ClaimsModule.AccessWords.Select(word => new Suggestion(word, player.Translate("claim-access-" + word))),
                _ => []
            };
        }
        if (arguments.Length == 2 && subcommand == "rank") return (store.Find(guild)?.Ranks ?? []).Where(rank => guilds.MayTouch(player, guild, rank)).Select(rank => new Suggestion(Guilds.RankName(player, rank)));
        if (arguments.Length == 2 && subcommand == "leader") return [new("confirm")];
        return [];
    }

    private TextCommandResult OnCommand(TextCommandCallingArgs args)
    {
        var player = (IServerPlayer)args.Caller.Player!; // guaranteed by RequiresPlayer()
        if (ClientMods.Has(api, player, TrksGuildsModSystem.LangDomain))
        {
            Open(player);
            return TextCommandResult.Success();
        }

        // Without the mod there is no window, so show the members here.
        var state = BuildState(player);
        if (state.SelectedId == 0) return TextCommandResult.Success(player.Translate("guild-chat-none"));

        var text = new StringBuilder(player.Translate("guild-chat-members", state.Groups.First(group => group.Id == state.SelectedId).Name));
        foreach (var member in state.Members)
        {
            string health = member.MaxHealth > 0 ? $", {member.Health}/{member.MaxHealth}" : "";
            text.Append($"\n{member.Name} ({member.Rank}, {player.Translate(member.Online ? "guild-online" : "guild-offline")}{health})");
        }
        var allies = state.Allies.Where(ally => ally.Status == AllyStatus.Allied).Select(ally => ally.Name).ToList();
        if (allies.Count > 0) text.Append('\n').Append(player.Translate("guild-chat-allies", string.Join(", ", allies)));
        return TextCommandResult.Success(text.Append('\n').Append(player.Translate("guild-chat-hint")).ToString());
    }

    private Answer GiveRank(IServerPlayer player, int guild, string name, string rankName)
    {
        if (store.Find(guild) is not { } data) return (false, player.Translate("guild-chat-none"));
        var rank = data.Ranks.Find(rank => Guilds.RankName(player, rank).Equals(rankName, StringComparison.OrdinalIgnoreCase));
        return rank != null
            ? guilds.AssignRank(player, guild, name, rank.Id)
            : (false, player.Translate("guild-rank-which", string.Join(", ", data.Ranks.Select(rank => Guilds.RankName(player, rank)))));
    }

    private static Answer SetNotices(IServerPlayer player, bool on)
    {
        GuildNotices.Set(player, on);
        return (true, player.Translate(on ? "guild-notices-on" : "guild-notices-off"));
    }

    /// <summary>The group in whose chat the player types, or else the selected one.</summary>
    private int GroupFor(IServerPlayer player, TextCommandCallingArgs args)
        => groups.Contains(args.Caller.FromChatGroupId, player.PlayerUID) ? args.Caller.FromChatGroupId : guilds.SelectedGroup(player);

    private static string Word(TextCommandCallingArgs args, int index) => args.Parsers[index].IsMissing ? "" : (args[index] as string ?? "").Trim();

    private static string Text(string key) => Lang.Get($"{TrksGuildsModSystem.LangDomain}:{key}");

    private static TextCommandResult ToResult(Answer answer) => answer.Success ? TextCommandResult.Success(answer.Text) : TextCommandResult.Error(answer.Text);

    // ---- What the players see ----

    private void OnDisconnect(IServerPlayer player)
    {
        viewers.Remove(player.PlayerUID);
        overviews.Remove(player.PlayerUID);
        maps.Remove(player.PlayerUID);
        claimMarks.Remove(player.PlayerUID);
        claimRights.Remove(player.PlayerUID);
        claims.Forget(player);
        sampleUntilMs.Remove(player.PlayerUID);
    }

    // ---- Tests for /op-trks debug, nothing of them is saved ----

    private Answer ShowSampleHealth(IServerPlayer? player, string language)
    {
        string Text(string key, params object[] args) => PlayerText.In(language, "debug-" + key, args);

        if (player == null) return (false, Text("needs-player"));
        if (!ClientMods.Has(api, player, TrksGuildsModSystem.LangDomain)) return (false, Text("guild-health-nomod"));
        if (!config.ShowHealth) return (false, Text("guild-health-off"));
        sampleUntilMs[player.PlayerUID] = api.World.ElapsedMilliseconds + SampleSeconds * 1000;
        return (true, Text("guild-health-done", SampleSeconds));
    }

    /// <summary>A ping of an invented member near the player, only for whoever asks.</summary>
    private Answer ShowSamplePing(IServerPlayer? player, string language)
    {
        string Text(string key, params object[] args) => PlayerText.In(language, "debug-" + key, args);

        if (player == null) return (false, Text("needs-player"));
        if (!ClientMods.Has(api, player, TrksGuildsModSystem.LangDomain)) return (false, Text("map-ping-nomod"));
        channel!.SendPacket(new GuildPing { Name = DebugCommand.Mark + "Alva", X = player.Entity.Pos.X + 30, Z = player.Entity.Pos.Z - 30, Seconds = config.MapPingSeconds }, player);
        return (true, Text("map-ping-done", config.MapPingSeconds));
    }

    private Answer ShowSampleNotices(IServerPlayer? asking, string language)
    {
        var receivers = DebugCommand.Receivers(api, asking);
        if (receivers.Count == 0) return (false, PlayerText.In(language, "debug-nobody"));
        foreach (var player in receivers)
        {
            // In the general chat, because a real guild must not read them.
            void Tell(string key, params object[] args)
                => player.SendMessage(GlobalConstants.GeneralChatGroup, DebugCommand.Mark + player.Translate("guild-notice-" + key, args), EnumChatType.Notification);
            Tell("death", "Alva");
            Tell("rank", "Bero", player.Translate("guild-rank-officer"));
            Tell("leader", "Cara");
            Tell("allied", "Wolves");
            Tell("unallied", "Wolves");
        }
        return (true, PlayerText.In(language, "debug-guild-notices-done"));
    }

    /// <summary>What owners and leaders read when a claim gets closed.</summary>
    private Answer ShowSampleClaims(IServerPlayer? asking, string language)
    {
        var receivers = DebugCommand.Receivers(api, asking);
        if (receivers.Count == 0) return (false, PlayerText.In(language, "debug-nobody"));
        foreach (var player in receivers)
        {
            foreach (string text in claims.SampleNotices(player)) player.SendMessage(GlobalConstants.GeneralChatGroup, DebugCommand.Mark + text, EnumChatType.Notification);
        }
        return (true, PlayerText.In(language, "debug-guild-claims-done"));
    }

    private (bool Success, string Text) ShowSampleChat(IServerPlayer? asking, string language)
    {
        var receivers = DebugCommand.Receivers(api, asking);
        if (receivers.Count == 0) return (false, PlayerText.In(language, "debug-nobody"));
        var lines = Enumerable.Range(0, GuildColors.Count).Select(color => ChatNames.Sample("Alva", "...", null, new ChatTag("Wolves", GuildColors.HexOf(color))));
        foreach (var player in receivers) player.SendMessage(GlobalConstants.GeneralChatGroup, DebugCommand.Mark + "\r\n" + string.Join("\r\n", lines), EnumChatType.Notification);
        return (true, PlayerText.In(language, "debug-guild-chat-done"));
    }

    /// <summary>Four invented members in front of the real ones, while the test runs.</summary>
    private GuildOverview WithSamples(IServerPlayer player, GuildOverview overview)
    {
        if (!sampleUntilMs.TryGetValue(player.PlayerUID, out long until)) return overview;
        if (api.World.ElapsedMilliseconds >= until) sampleUntilMs.Remove(player.PlayerUID);
        else overview.Members.InsertRange(0, new[] { ("Alva", 15), ("Bero", 9), ("Cara", 3), ("Dorn", 0) }.Select(sample => new GuildPerson { Name = DebugCommand.Mark + sample.Item1, Health = sample.Item2, MaxHealth = 15 }));
        return overview;
    }

    private void Open(IServerPlayer player)
    {
        viewers[player.PlayerUID] = [];
        SendState(player);
    }

    /// <summary>Changes also come from /group, from other players and from joining and leaving, so the open windows are compared once per second.</summary>
    private void Refresh()
    {
        guilds.TakeOverChanges();
        claims.Refresh();
        foreach (var player in OnlinePlayers().ToList())
        {
            groups.RemoveUsedInvites(player);
            if (ClientMods.Has(api, player, TrksGuildsModSystem.LangDomain))
            {
                SendIfChanged(player, overviews, WithSamples(player, BuildOverview(player)));
                SendIfChanged(player, maps, claims.MapFor(player));
                SendIfChanged(player, claimMarks, claims.MarkFor(player));
                SendIfChanged(player, claimRights, claims.RightsFor(player));
            }
            SendState(player);
        }
    }

    private void SendState(IServerPlayer player)
    {
        if (viewers.ContainsKey(player.PlayerUID)) SendIfChanged(player, viewers, BuildState(player));
    }

    private void SendIfChanged<T>(IServerPlayer player, Dictionary<string, byte[]> lastSent, T message)
    {
        byte[] data = SerializerUtil.Serialize(message);
        if (lastSent.TryGetValue(player.PlayerUID, out var last) && data.AsSpan().SequenceEqual(last)) return;
        lastSent[player.PlayerUID] = data;
        channel!.SendPacket(message, player);
    }

    private GuildOverview BuildOverview(IServerPlayer player)
    {
        var overview = new GuildOverview { ShowHealth = config.ShowHealth };
        int guild = guilds.ActiveGuild(player);
        if (guild == 0) return overview;

        overview.Color = store.ColorOf(guild);
        var others = OnlineMembersOf(guild).Where(member => member != player).ToList();
        if (others.Count > GuildOverview.MaxShown)
        {
            var nearest = others.OrderBy(member => member.Entity.Pos.SquareDistanceTo(player.Entity.Pos)).Take(GuildOverview.MaxShown).ToHashSet();
            others = others.OrderBy(member => !nearest.Contains(member)).ToList(); // Keeps the order by name inside both parts.
        }
        foreach (var member in others)
        {
            var (health, maxHealth) = HealthOf(member);
            overview.Members.Add(new GuildPerson { Name = member.PlayerName, Health = health, MaxHealth = maxHealth });
        }
        foreach (int ally in store.AlliesOf(guild))
        {
            foreach (var member in OnlineMembersOf(ally)) overview.Allies.Add(new GuildPerson { Name = member.PlayerName, Color = store.ColorOf(ally) });
        }
        return overview;
    }

    private IEnumerable<IServerPlayer> OnlineMembersOf(int guild)
        => OnlinePlayers().Where(player => guilds.IsMember(guild, player.PlayerUID)).OrderBy(player => player.PlayerName, StringComparer.OrdinalIgnoreCase);

    private IEnumerable<IServerPlayer> OnlinePlayers()
        => api.World.AllOnlinePlayers.OfType<IServerPlayer>().Where(player => player is { ConnectionState: EnumClientState.Playing, Entity: not null });

    /// <summary>Whole points, rounded up, so only the dead have 0. Both are 0 if the health is not shown.</summary>
    private (int Health, int MaxHealth) HealthOf(IPlayer player)
    {
        if (!config.ShowHealth || player.Entity.WatchedAttributes.GetTreeAttribute("health") is not { } health) return (0, 0);
        int now = player.Entity.Alive ? (int)Math.Ceiling(health.GetFloat("currenthealth")) : 0;
        return (now, (int)Math.Ceiling(health.GetFloat("maxhealth")));
    }

    private GuildState BuildState(IServerPlayer player)
    {
        string own = player.PlayerUID;
        int selected = guilds.SelectedGroup(player);
        var state = new GuildState
        {
            SelectedId = selected,
            Groups = groups.Of(player).Select(group => new GuildGroup
            {
                Id = group.Uid,
                Name = group.Name,
                IsGuild = store.IsGuild(group.Uid),
                Rights = guilds.RightsOf(group.Uid, own),
                IsLeader = store.IsGuild(group.Uid) ? guilds.IsLeader(group.Uid, own) : groups.LevelOf(own, group.Uid) == EnumPlayerGroupMemberShip.Owner,
                IsGuest = store.Find(group.Uid)?.Guests.Contains(own) == true,
                Level = groups.LevelOf(own, group.Uid),
                Color = store.ColorOf(group.Uid)
            }).ToList(),
            Invites = groups.InvitesFor(own).Select(group => new GuildGroup { Id = group.Uid, Name = group.Name, IsGuild = store.IsGuild(group.Uid) }).ToList(),
            JoinBlock = limits.Reason(player),
            NoticesOn = GuildNotices.IsOn(player)
        };
        if (selected == 0) return state;

        var members = groups.MembersOf([selected])[selected];
        var online = OnlinePlayers().ToDictionary(other => other.PlayerUID);
        var memberIds = members.Select(member => member.Uid).ToHashSet();
        state.Invitable = online.Values.Where(other => !memberIds.Contains(other.PlayerUID)).Select(other => other.PlayerName).Order(StringComparer.OrdinalIgnoreCase).ToList();

        var data = store.Find(selected);
        state.Members = members
            .Where(member => groups.NameOf(member.Uid) != "")
            .OrderByDescending(member => online.ContainsKey(member.Uid))
            .ThenBy(member => data == null ? -(int)member.Level : guilds.PositionOf(selected, member.Uid))
            .ThenBy(member => groups.NameOf(member.Uid), StringComparer.OrdinalIgnoreCase)
            .Select(member =>
            {
                var info = data == null ? GroupMember(player, selected, member.Uid, member.Level) : GuildMemberInfo(player, selected, data, member.Uid);
                info.Online = online.TryGetValue(member.Uid, out var other);
                if (info.Online && guilds.IsMember(selected, own) && guilds.IsMember(selected, member.Uid)) (info.Health, info.MaxHealth) = HealthOf(other!);
                return info;
            })
            .ToList();
        if (data == null) return state;

        var ownRights = guilds.RightsOf(selected, own);
        int position = guilds.PositionOf(selected, own);
        string leader = groups.Find(selected)!.OwnerUID;
        state.Ranks =
        [
            new() { Name = player.Translate("guild-rank-leader"), Rights = GuildRights.All, Members = 1 },
            .. data.Ranks.Select((rank, index) => new GuildRankInfo
            {
                Id = rank.Id,
                Name = Guilds.RankName(player, rank),
                Rights = rank.Rights,
                IsBelow = index > position && (rank.Rights & ~ownRights) == 0,
                Members = data.Members.Count(member => member.Key != leader && data.RankOf(member.Key) == rank)
            })
        ];

        IEnumerable<GuildAlly> Relations(IEnumerable<int> ids, AllyStatus status)
            => ids.Select(groups.Find).OfType<PlayerGroup>()
                .Select(group => new GuildAlly { Id = group.Uid, Name = group.Name, Status = status })
                .OrderBy(ally => ally.Name, StringComparer.OrdinalIgnoreCase);
        state.Allies =
        [
            .. Relations(store.AskingFor(selected), AllyStatus.TheyAsked),
            .. Relations(data.Allies, AllyStatus.Allied),
            .. Relations(data.Requests, AllyStatus.WeAsked)
        ];
        state.Homes = homes.For(player, selected).ToList();
        state.MaxHomes = homes.Max;
        state.AlliesUseHomes = data.AlliesUseHomes;
        if (guilds.IsMember(selected, own)) state.Claims = claims.StateFor(player);
        return state;
    }

    private GuildMember GroupMember(IServerPlayer reader, int id, string uid, EnumPlayerGroupMemberShip level)
    {
        var ownLevel = groups.LevelOf(reader.PlayerUID, id);
        return new GuildMember
        {
            Name = groups.NameOf(uid),
            Rank = reader.Translate($"guild-level-{level.ToString().ToLowerInvariant()}"),
            Level = level,
            MayKick = uid != reader.PlayerUID && (ownLevel == EnumPlayerGroupMemberShip.Owner || (ownLevel == EnumPlayerGroupMemberShip.Op && level == EnumPlayerGroupMemberShip.Member))
        };
    }

    private GuildMember GuildMemberInfo(IServerPlayer reader, int id, GuildData data, string uid)
    {
        bool isMember = data.Members.ContainsKey(uid);
        var rights = guilds.RightsOf(id, reader.PlayerUID);
        bool isBelow = guilds.PositionOf(id, uid) > guilds.PositionOf(id, reader.PlayerUID);
        return new GuildMember
        {
            Name = groups.NameOf(uid),
            Rank = isMember ? guilds.RankName(reader, id, uid) : reader.Translate("guild-guest"),
            RankId = isMember && !guilds.IsLeader(id, uid) ? data.RankOf(uid).Id : 0,
            MayAssign = isMember && isBelow && rights.HasFlag(GuildRights.AssignRanks),
            MayKick = isBelow && rights.HasFlag(GuildRights.Kick),
            MayLead = isMember && isBelow && guilds.IsLeader(id, reader.PlayerUID)
        };
    }

    // ---- Pings on the map ----

    private void OnPing(IServerPlayer player, GuildPingRequest request)
    {
        // In the lower part of the screen, where the game says why something does not work.
        void Refuse(string key, params object[] args) => player.SendIngameError(key, player.Translate(key, args));

        if (!config.MapPing)
        {
            Refuse("guild-ping-off");
            return;
        }
        int guild = guilds.ActiveGuild(player);
        if (guild == 0)
        {
            Refuse("guild-ping-noguild");
            return;
        }

        // Written this way it also refuses values that are not numbers.
        bool isInWorld = request.X >= 0 && request.X <= api.WorldManager.MapSizeX && request.Z >= 0 && request.Z <= api.WorldManager.MapSizeZ;
        if (!isInWorld) return;

        int wait = pingLimit.Use(player.PlayerUID, api.World.ElapsedMilliseconds, config.MapPingMaxInARow, config.MapPingPauseSeconds);
        if (wait > 0)
        {
            Refuse("guild-ping-wait", wait);
            return;
        }
        var receivers = OnlineMembersOf(guild).Where(member => ClientMods.Has(api, member, TrksGuildsModSystem.LangDomain)).ToArray();
        channel!.SendPacket(new GuildPing { Name = player.PlayerName, Color = store.ColorOf(guild), X = request.X, Z = request.Z, Seconds = config.MapPingSeconds }, receivers);
    }

    // ---- What the players do in the window ----

    private void OnRequest(IServerPlayer player, GuildRequest request)
    {
        switch (request.Action)
        {
            case GuildAction.Open:
                Open(player);
                return;

            case GuildAction.Close:
                viewers.Remove(player.PlayerUID);
                return;

            case GuildAction.Select:
                guilds.Select(player, request.GroupId);
                SendState(player);
                return;

            default:
                var (success, text) = Run(player, request, request.GroupId, (request.Name ?? "").Trim());
                channel!.SendPacket(new GuildReply { Success = success, Text = text }, player);
                if (!success && !viewers.ContainsKey(player.PlayerUID)) player.SendIngameError(TrksGuildsModSystem.LangDomain, text); // The marker works without the window.
                Refresh();
                return;
        }
    }

    private Answer Run(IServerPlayer player, GuildRequest request, int id, string name)
    {
        if (id == 0 && request.Action == GuildAction.ClaimCorner) id = guilds.ActiveGuild(player); // The marker does not know the guild.
        if (id == 0 && request.Action == GuildAction.ClaimCorner) return (false, player.Translate("guild-chat-none"));
        bool isGuild = store.IsGuild(id);
        switch (request.Action)
        {
            case GuildAction.Found: return guilds.Found(player, name);
            case GuildAction.SetNotices: return SetNotices(player, request.On);
            case GuildAction.AcceptInvite: return guilds.Accept(player, id);
            case GuildAction.DeclineInvite:
                groups.RemoveInvite(id, player.PlayerUID);
                return (true, player.Translate("guild-done-decline", groups.Find(id)?.Name ?? ""));
        }

        if (groups.Find(id) is not { } group || !groups.Contains(id, player.PlayerUID)) return (false, player.Translate("guild-gone"));
        switch (request.Action)
        {
            // The commands of the game would read a second word as something else.
            case GuildAction.Rename or GuildAction.Invite or GuildAction.Kick or GuildAction.Promote or GuildAction.Demote or GuildAction.HandOver or GuildAction.AskAlly when !Guilds.IsGroupName(name):
                return (false, player.Translate("guild-badname"));
            case GuildAction.Convert: return guilds.Convert(player, id);
            case GuildAction.Leave: return guilds.Leave(player, id);
        }
        return isGuild ? RunForGuild(player, request, id, name) : RunForGroup(player, request.Action, group, name);
    }

    private Answer RunForGuild(IServerPlayer player, GuildRequest request, int id, string name) => request.Action switch
    {
        GuildAction.Rename => guilds.Rename(player, id, name),
        GuildAction.Disband => guilds.Disband(player, id),
        GuildAction.Invite => guilds.Invite(player, id, name),
        GuildAction.Kick => guilds.Kick(player, id, name),
        GuildAction.Join => guilds.Join(player, id),
        GuildAction.HandOver => guilds.HandOver(player, id, name),
        GuildAction.SetColor => guilds.SetColor(player, id, request.Value),
        GuildAction.AssignRank => guilds.AssignRank(player, id, name, request.Value),
        GuildAction.AddRank => guilds.AddRank(player, id, name),
        GuildAction.RenameRank => guilds.RenameRank(player, id, request.TargetId, name),
        GuildAction.DeleteRank => guilds.DeleteRank(player, id, request.TargetId),
        GuildAction.MoveRank => guilds.MoveRank(player, id, request.TargetId, request.Value),
        GuildAction.SetRight => guilds.SetRight(player, id, request.TargetId, (GuildRights)request.Value, request.On),
        GuildAction.AskAlly => guilds.AskAlly(player, id, name),
        GuildAction.EndAlliance => guilds.EndAlliance(player, id, request.TargetId),
        GuildAction.SetHome => homes.Set(player, id, name),
        GuildAction.DeleteHome => homes.Delete(player, id, name),
        GuildAction.GoHome => homes.Go(player, id, name, request.TargetId),
        GuildAction.SetHomesForAllies => homes.SetForAllies(player, id, request.On),
        >= GuildAction.ShareClaim and <= GuildAction.ShareClaimWithPlayer => claims.Run(player, id, request, name),
        _ => (false, player.Translate("guild-failed"))
    };

    /// <summary>Ordinary groups follow only the rules of the game.</summary>
    private Answer RunForGroup(IServerPlayer player, GuildAction action, PlayerGroup group, string name)
    {
        string? uid = groups.UidOf(name);
        var (arguments, done, worked) = action switch
        {
            GuildAction.Rename => ($"rename {name}", "guild-group-rename", () => group.Name == name),
            GuildAction.Disband => ("confirmdisband", "guild-done-disband", () => groups.Find(group.Uid) == null),
            GuildAction.Invite => ($"invite {name}", "guild-done-invite", () => true),
            GuildAction.Kick => ($"kick {name}", "guild-done-kick", () => uid != null && !groups.Contains(group.Uid, uid)),
            GuildAction.Promote => ($"op {name}", "guild-done-promote", () => uid != null && groups.LevelOf(uid, group.Uid) == EnumPlayerGroupMemberShip.Op),
            GuildAction.Demote => ($"deop {name}", "guild-done-demote", (System.Func<bool>)(() => uid != null && groups.LevelOf(uid, group.Uid) == EnumPlayerGroupMemberShip.Member)),
            _ => ("", "", () => false)
        };
        if (arguments == "") return (false, player.Translate("guild-failed"));

        if (action == GuildAction.Disband) groups.Run(player, group.Uid, "disband"); // The window has already asked.
        string error = groups.Run(player, group.Uid, arguments);
        if (error != "" || !worked()) return (false, error == "" ? player.Translate("guild-failed") : error);
        if (action == GuildAction.Kick) groups.RemoveInvite(group.Uid, uid!);
        return (true, player.Translate(done, name == "" ? group.Name : name));
    }
}
