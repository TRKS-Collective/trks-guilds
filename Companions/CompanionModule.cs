using System;
using System.Collections.Generic;
using System.Linq;
using TrksCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Answer = (bool Success, string Text);

namespace TrksGuilds.Companions;

/// <summary>
/// The server side of companions: who owns which animal, taming, orders and notices. What a single animal does all day is in
/// CompanionBehavior (its condition) and CompanionMind (its decisions).
/// </summary>
public sealed class CompanionModule : IDisposable
{
    /// <summary>From this trust on it also listens to people its owner chose.</summary>
    public const int TrustToShare = 85;

    private const int RefreshMs = 1000, MaxNameLength = 24;
    private const double HearingDistance = 60, SharedDistance = 30, LostDistance = 100, PetDistance = 5;
    private const int FightMs = 10000, WarnAgainMs = 90000;

    private readonly ICoreServerAPI api;
    private readonly System.Func<string, string, bool> areInSameGuild;
    private readonly CompanionStore store;

    // The animals the game has in memory at the moment, by id.
    private readonly Dictionary<string, CompanionBehavior> loaded = new();

    // What each player got last, so only changes are sent.
    private readonly Dictionary<string, byte[]> lastSent = new();

    // What owners are fighting against, so followers help.
    private readonly Dictionary<string, (long EntityId, long UntilMs)> fights = new();
    private readonly Dictionary<string, long> nextWarningMs = new();
    private IServerNetworkChannel? channel;
    private long refreshListener;

    public CompanionModule(ICoreServerAPI api, CompanionConfig config, System.Func<string, string, bool> areInSameGuild)
    {
        this.api = api;
        this.areInSameGuild = areInSameGuild;
        Config = config;
        store = new CompanionStore(api);
    }

    public CompanionConfig Config { get; }

    public bool IsOn => Config.Enabled;

    private double Now => api.World.Calendar.TotalHours;

    public void Start(ModCommands commands)
    {
        channel = api.Network.RegisterChannel(CompanionNetwork.ChannelName);
        foreach (var type in CompanionNetwork.MessageTypes) channel.RegisterMessageType(type);
        channel.SetMessageHandler<CompanionRequest>(OnRequest);

        new CompanionCommands(api, this).Register(commands);
        DebugCommand.Add(api, PlayerText.Texts, "companion-notices", "debug-companion-notices", ShowSampleNotices);
        api.Event.OnPlayerInteractEntity += OnPlayerHits;
        api.Event.PlayerNowPlaying += TellMissed;
        api.Event.PlayerDisconnect += Forget;
        api.Event.RegisterEventBusListener(OnTeleport, filterByEventName: SafeTeleport.TeleportingEvent);
        refreshListener = api.Event.RegisterGameTickListener(_ => Refresh(), RefreshMs);
    }

    public void Dispose()
    {
        api.Event.OnPlayerInteractEntity -= OnPlayerHits;
        api.Event.PlayerNowPlaying -= TellMissed;
        api.Event.PlayerDisconnect -= Forget;
        api.Event.UnregisterGameTickListener(refreshListener);
    }

    // ---- Which animals there are ----

    /// <summary>The companions of a player that are in memory.</summary>
    public IEnumerable<CompanionBehavior> Of(string ownerUid) => loaded.Values.Where(companion => companion.Data.OwnerUid == ownerUid);

    public CompanionBehavior? Find(string id) => loaded.GetValueOrDefault(id);

    public void Add(CompanionBehavior companion)
    {
        loaded[companion.Data.Id] = companion;
        Remember(companion, CompanionPlace.Near);
    }

    public void Remove(CompanionBehavior companion, EnumDespawnReason reason)
    {
        // Traps take the animal out of the world and keep it as an item.
        string id = companion.Data.Id;
        if (loaded.GetValueOrDefault(id) != companion) return;
        if (reason != EnumDespawnReason.Death) Remember(companion, reason == EnumDespawnReason.PickedUp ? CompanionPlace.InTrap : CompanionPlace.Away);
        loaded.Remove(id);
    }

    public bool WasReleased(string id) => store.TakeReleased(id);

    /// <summary>Its adult body follows right after this with the same id.</summary>
    public void OnGrownUp(CompanionBehavior companion)
    {
        loaded.Remove(companion.Data.Id);
        Tell(companion.Data, "companion-notice-grown", companion.Data.Name);
    }

    public void OnDeath(CompanionBehavior companion)
    {
        loaded.Remove(companion.Data.Id);
        store.Remove(companion.Data.Id);
        Tell(companion.Data, "companion-notice-died", companion.Data.Name);
    }

    public void OnOldAge(CompanionBehavior companion) => companion.entity.Die(EnumDespawnReason.Death, new DamageSource { Source = EnumDamageSource.Internal, Type = EnumDamageType.Injury });

    private void Remember(CompanionBehavior companion, CompanionPlace place)
    {
        var info = InfoOf(companion);
        info.Place = place;
        var position = companion.entity.Pos;
        store.Set(new() { OwnerUid = companion.Data.OwnerUid, Info = info, X = position.X, Y = position.Y, Z = position.Z });
    }

    // ---- Taming ----

    /// <summary>A player holds food out to the animal.</summary>
    public void Feed(IServerPlayer player, CompanionBehavior companion, ItemSlot slot)
    {
        var data = companion.Data;
        if (!IsOn)
        {
            Refuse(player, "companion-off");
            return;
        }
        if (data.IsTame)
        {
            if (data[Trait.Food] > 95)
            {
                Refuse(player, "companion-full", data.Name);
                return;
            }
            data[Trait.Food] += companion.Species.PortionOf(slot.Itemstack!);
            if (player.PlayerUID == data.OwnerUid && Now - data.LastFed > 2) companion.Learn(Trait.Trust, 2);
            data.LastFed = Now;
            TakeOne(player, companion, slot);
            return;
        }

        if (store.Of(player.PlayerUID).Count() >= Config.MaxPerPlayer)
        {
            Refuse(player, "companion-toomany", Config.MaxPerPlayer);
            return;
        }

        // Whoever begins gets two days in the game until somebody else may go on.
        bool isTamedByOther = data.Taming > 0 && data.OwnerUid != player.PlayerUID;
        if (isTamedByOther && Now - data.LastFed < 48)
        {
            Refuse(player, "companion-taming-other", data.OwnerName);
            return;
        }
        double wait = companion.Species.HoursBetweenMeals - (Now - data.LastFed);
        if (wait > 0)
        {
            Refuse(player, "companion-nothungry", Math.Ceiling(wait));
            return;
        }

        double meal = companion.Species.PortionOf(slot.Itemstack!) / companion.Species.Portion; // Our own food counts more.
        data.OwnerUid = player.PlayerUID;
        data.OwnerName = player.PlayerName;
        data.LastFed = Now;
        data.CalmUntil = Now + companion.Species.HoursBetweenMeals + 2;
        data.Taming = (isTamedByOther ? 0 : data.Taming) + (float)(100.0 / companion.Species.Meals * Config.TamingSpeed * meal);
        TakeOne(player, companion, slot);
        if (data.Taming >= 99.9) Tame(player, companion);
        else api.SendIngameDiscovery(player, "companion-taming", player.Translate("companion-taming", (int)data.Taming));
    }

    private void TakeOne(IServerPlayer player, CompanionBehavior companion, ItemSlot slot)
    {
        if (player.WorldData.CurrentGameMode != EnumGameMode.Creative)
        {
            slot.TakeOut(1);
            slot.MarkDirty();
        }
        companion.PlayEat();
    }

    public void Tame(IServerPlayer player, CompanionBehavior companion)
    {
        var data = companion.Data;
        var species = companion.Species;
        data.Id = Guid.NewGuid().ToString("N");
        data.OwnerUid = player.PlayerUID;
        data.OwnerName = player.PlayerName;
        data.Name = player.Translate("companion-kind-" + species.Kind);
        data.TamedAt = data.NeedsAt = Now;

        // Nobody knows how old a wild animal is. A pup is young, an adult somewhere in the first third of its life.
        double hoursPerYear = api.World.Calendar.DaysPerYear * api.World.Calendar.HoursPerDay;
        data.BornAt = Now - (species.IsYoung ? 0.05 : 1 + api.World.Rand.NextDouble() * species.MaxYears * 0.25) * hoursPerYear;

        // Pups trust faster, but listen less.
        data[Trait.Food] = 70;
        data[Trait.Water] = 70;
        data[Trait.Energy] = 80;
        data[Trait.Stability] = 100;
        data[Trait.Trust] = species.IsYoung ? 35 : 25;
        data[Trait.Obedience] = species.IsYoung ? 20 : 30;
        data[Trait.Social] = 30;
        data[Trait.Strength] = 10;
        data[Trait.Instinct] = 10;
        companion.Obey(CompanionOrder.Follow, null);
        Add(companion);
        Tell(data, "companion-notice-tamed", data.Name);
    }

    public Answer Pet(IServerPlayer player, CompanionBehavior companion)
    {
        var data = companion.Data;
        if (player.Entity.Pos.DistanceTo(companion.entity.Pos) > PetDistance) return (false, player.Translate("companion-toofar", data.Name));
        if (Now - data.LastPetted < 1) return (true, player.Translate("companion-petted-enough", data.Name));
        data.LastPetted = Now;
        if (player.PlayerUID == data.OwnerUid) companion.Learn(Trait.Trust, 1.5);
        companion.Learn(Trait.Social, 1);
        data[Trait.Stability] += 5;
        return (true, player.Translate("companion-petted", data.Name));
    }

    // ---- Orders ----

    /// <summary>The owner always. Others only if the owner allowed it and the animal trusts people enough.</summary>
    private bool Hears(CompanionBehavior companion, IServerPlayer player)
    {
        var data = companion.Data;
        if (data.OwnerUid == player.PlayerUID) return true;
        if (data[Trait.Trust] < TrustToShare) return false;
        return data.Sharing == CompanionSharing.Everybody || (data.Sharing == CompanionSharing.Guild && areInSameGuild(data.OwnerUid, player.PlayerUID));
    }

    private void OnRequest(IServerPlayer player, CompanionRequest request)
    {
        var (success, text) = Run(player, request);
        channel!.SendPacket(new CompanionReply { Success = success, Text = text }, player);
        SendTo(player);
    }

    /// <summary>Does what a player chose in the menu, in the window or with a command.</summary>
    public Answer Run(IServerPlayer player, CompanionRequest request)
    {
        if (!IsOn) return (false, player.Translate("companion-off"));
        if (request.Action >= CompanionAction.Rename) return Manage(player, request);

        if (request.Id != "")
        {
            if (Find(request.Id) is { } one && Hears(one, player)) return Order(player, one, request);
            string name = store.Find(request.Id)?.Info.Name ?? "?";
            return (false, player.Translate("companion-away", name));
        }

        var all = Of(player.PlayerUID).ToList();
        if (all.Count == 0) return (false, player.Translate(store.Of(player.PlayerUID).Any() ? "companion-all-away" : "companion-none"));
        var answers = all.Select(companion => Order(player, companion, request)).ToList();
        return (answers.Exists(answer => answer.Success), string.Join("\n", answers.Select(answer => answer.Text)));
    }

    private Answer Order(IServerPlayer player, CompanionBehavior companion, CompanionRequest request)
    {
        var data = companion.Data;
        Answer Say(bool success, string key) => (success, player.Translate(key, data.Name));

        if (data.IsBadlyHurt) return Say(false, "companion-hurt");
        if (request.Action == CompanionAction.Pet) return Pet(player, companion);
        if (companion.entity.Pos.Dimension != player.Entity.Pos.Dimension || companion.entity.Pos.DistanceTo(player.Entity.Pos) > HearingDistance) return Say(false, "companion-toofar");
        if (request.Action == CompanionAction.Home && companion.BedPlace == null) return Say(false, "companion-nobed");

        BlockPos? place = null;
        if (request.Action == CompanionAction.Come) place = player.Entity.Pos.AsBlockPos;
        if (request.Action == CompanionAction.GoTo)
        {
            var target = new Vec3d(request.X, request.Y, request.Z);
            if (!(player.Entity.Pos.DistanceTo(target) <= HearingDistance)) return Say(false, "companion-toofar"); // Also refuses values that are not numbers.
            place = target.AsBlockPos;
            place.dimension = player.Entity.Pos.Dimension;
        }
        if (!companion.Obeys()) return Say(false, "companion-disobeys");

        // Only its owner is followed, everybody else can still call it.
        var order = request.Action switch
        {
            CompanionAction.Follow => CompanionOrder.Follow,
            CompanionAction.Guard => CompanionOrder.Guard,
            CompanionAction.Home => CompanionOrder.Home,
            _ => CompanionOrder.Stay
        };
        if (order == CompanionOrder.Follow && player.PlayerUID != data.OwnerUid) return Say(false, "companion-follows-owner");
        companion.Obey(order, place);
        Remember(companion, CompanionPlace.Near);
        return Say(true, "companion-order-" + request.Action.ToString().ToLowerInvariant());
    }

    /// <summary>Name, sharing and letting go. These also work for animals far away, except for the name.</summary>
    private Answer Manage(IServerPlayer player, CompanionRequest request)
    {
        if (store.Find(request.Id) is not { } record || record.OwnerUid != player.PlayerUID) return (false, player.Translate("companion-none"));
        var companion = Find(request.Id);
        string name = companion?.Data.Name ?? record.Info.Name;
        if (request.Action == CompanionAction.Release)
        {
            loaded.Remove(request.Id);
            if (companion == null) store.Release(request.Id);
            else
            {
                store.Remove(request.Id);
                companion.SetFree();
            }
            return (true, player.Translate("companion-released", name));
        }

        if (companion == null) return (false, player.Translate("companion-away", name));
        if (request.Action == CompanionAction.Rename)
        {
            // The game reads < and > in names as formatting.
            string newName = new string((request.Text ?? "").Where(letter => !char.IsControl(letter) && letter is not ('<' or '>')).ToArray()).Trim();
            if (newName.Length is 0 or > MaxNameLength) return (false, player.Translate("companion-name-length", MaxNameLength));
            companion.Data.Name = newName;
            Remember(companion, CompanionPlace.Near);
            return (true, player.Translate("companion-renamed", newName));
        }

        var sharing = (CompanionSharing)request.Value;
        if (!Enum.IsDefined(sharing)) return (false, player.Translate("companion-none"));
        if (sharing != CompanionSharing.Nobody && companion.Data[Trait.Trust] < TrustToShare) return (false, player.Translate("companion-share-trust", name, TrustToShare));
        companion.Data.Sharing = sharing;
        Remember(companion, CompanionPlace.Near);
        return (true, player.Translate("companion-share-" + sharing.ToString().ToLowerInvariant() + "-done", name));
    }

    /// <summary>A click on a sleeping place gives it to the next companion of the player.</summary>
    public void ChooseBed(IServerPlayer player, BlockPos place)
    {
        var next = Of(player.PlayerUID).Where(companion => companion.entity.Pos.DistanceTo(place.ToVec3d()) < SharedDistance).OrderBy(companion => companion.Data.Bed != null).FirstOrDefault(companion => !place.Equals(companion.Data.Bed));
        if (next == null)
        {
            var sleeper = Of(player.PlayerUID).FirstOrDefault(companion => place.Equals(companion.Data.Bed));
            Refuse(player, sleeper == null ? "companion-bed-nobody" : "companion-bed-already", sleeper?.Data.Name ?? "");
            return;
        }
        next.Data.Bed = place.Copy();
        api.SendIngameDiscovery(player, "companion-bed", player.Translate("companion-bed-chosen", next.Data.Name));
    }

    // ---- Fights ----

    private void OnPlayerHits(Entity entity, IPlayer player, ItemSlot slot, Vec3d hitPosition, int mode, ref EnumHandling handling)
    {
        if (mode != (int)EnumInteractMode.Attack || entity is EntityPlayer or not EntityAgent) return;
        fights[player.PlayerUID] = (entity.EntityId, api.World.ElapsedMilliseconds + FightMs);
    }

    /// <summary>Whether the owner hit this creature a moment ago.</summary>
    public bool IsFightOf(string ownerUid, Entity other)
        => fights.TryGetValue(ownerUid, out var fight) && fight.EntityId == other.EntityId && api.World.ElapsedMilliseconds < fight.UntilMs;

    /// <summary>Tells the owner about a danger, but not again and again.</summary>
    public void WarnAbout(CompanionBehavior companion, Entity threat)
    {
        long now = api.World.ElapsedMilliseconds;
        if (now < nextWarningMs.GetValueOrDefault(companion.Data.Id) || IsFightOf(companion.Data.OwnerUid, threat)) return;
        nextWarningMs[companion.Data.Id] = now + WarnAgainMs;
        if (companion.Owner is { } owner) Tell(companion.Data, "companion-notice-threat", companion.Data.Name, Lang.GetL(owner.LanguageCode, threat.Code.Domain + ":item-creature-" + threat.Code.Path));
    }

    public void OnBadlyHurt(CompanionBehavior companion)
        => Tell(companion.Data, companion.BedPlace != null ? "companion-notice-hurt" : "companion-notice-hurt-nobed", companion.Data.Name, Math.Ceiling(Config.RecoveryHours));

    public void OnRecovered(CompanionBehavior companion) => Tell(companion.Data, "companion-notice-recovered", companion.Data.Name);

    // ---- Teleports ----

    /// <summary>All TRKS mods send this right before they move a player.</summary>
    private void OnTeleport(string eventName, ref EnumHandling handling, IAttribute data)
    {
        if (!IsOn || (data as StringAttribute)?.value is not { } uid || api.World.PlayerByUid(uid) is not IServerPlayer owner) return;
        var followers = Of(uid).Where(companion => companion.Data.Order == CompanionOrder.Follow && !companion.Data.IsBadlyHurt).ToList();
        foreach (var companion in followers)
        {
            bool comesAlong = Config.TravelAlong && companion.entity.Pos.Dimension == owner.Entity.Pos.Dimension && companion.entity.Pos.DistanceTo(owner.Entity.Pos) <= Config.TravelDistance;
            if (!comesAlong)
            {
                LeaveBehind(companion);
                continue;
            }

            // A moment later, when the owner is there.
            companion.IsTravelling = true;
            api.Event.RegisterCallback(_ =>
            {
                companion.IsTravelling = false;
                if (companion.entity.Alive && owner.Entity is { Alive: true } player) companion.JumpTo(player.Pos.XYZ);
            }, 300);
        }
    }

    private void LeaveBehind(CompanionBehavior companion)
    {
        companion.Obey(CompanionOrder.Stay, null);
        Tell(companion.Data, "companion-notice-behind", companion.Data.Name);
    }

    // ---- What players see ----

    private void Refresh()
    {
        foreach (var companion in loaded.Values.ToList())
        {
            // It lost its owner, for example because they rode away.
            if (companion.Data.Order == CompanionOrder.Follow && !companion.Data.IsBadlyHurt && companion.Owner?.Entity is { } owner && owner.Pos.DistanceTo(companion.entity.Pos) > LostDistance && !companion.IsJumping) LeaveBehind(companion);
            Remember(companion, CompanionPlace.Near);
        }
        foreach (var player in api.World.AllOnlinePlayers.OfType<IServerPlayer>()) SendTo(player);
    }

    private void SendTo(IServerPlayer player)
    {
        if (player is not { ConnectionState: EnumClientState.Playing, Entity: not null }) return;
        byte[] data = SerializerUtil.Serialize(ListFor(player));
        if (lastSent.TryGetValue(player.PlayerUID, out var last) && data.AsSpan().SequenceEqual(last)) return;
        lastSent[player.PlayerUID] = data;
        channel!.SendPacket(ListFor(player), player);
    }

    public CompanionList ListFor(IServerPlayer player)
    {
        var list = new CompanionList { IsOn = IsOn, MaxPerPlayer = Config.MaxPerPlayer };
        foreach (var record in store.Of(player.PlayerUID).OrderBy(record => record.Info.Id))
        {
            record.Info.IsMine = true;
            list.Companions.Add(record.Info);
        }
        foreach (var companion in loaded.Values.Where(companion => companion.Data.OwnerUid != player.PlayerUID && Hears(companion, player) && companion.entity.Pos.DistanceTo(player.Entity.Pos) < SharedDistance))
        {
            list.Companions.Add(InfoOf(companion));
        }
        return list;
    }

    private CompanionInfo InfoOf(CompanionBehavior companion)
    {
        var data = companion.Data;
        return new CompanionInfo
        {
            Id = data.Id,
            Name = data.Name,
            Kind = companion.Species.Kind,
            IsYoung = companion.Species.IsYoung,
            Order = data.Order,
            Sharing = data.Sharing,
            Health = (int)Math.Ceiling(companion.HealthShare * 100),
            HurtHours = data.IsBadlyHurt ? Math.Max(1, (int)Math.Ceiling(data.HurtUntil - Now)) : 0,
            Traits = Enum.GetValues<Trait>().Select(trait => (int)Math.Round(data[trait])).ToList(),
            OwnerName = data.OwnerName,
            HasBed = companion.BedPlace != null,
            Age = (int)(companion.AgeInYears * 10)
        };
    }

    private void Forget(IServerPlayer player)
    {
        lastSent.Remove(player.PlayerUID);
        fights.Remove(player.PlayerUID);
    }

    // ---- Notices ----

    /// <summary>To the owner, now or when they are back.</summary>
    private void Tell(CompanionData data, string key, params object[] words)
    {
        if (api.World.PlayerByUid(data.OwnerUid) is IServerPlayer { ConnectionState: EnumClientState.Playing } owner) Show(owner, owner.Translate(key, words));
        else store.AddMissed(data.OwnerUid, key, words);
    }

    /// <summary>In the chat, so it can be read again, and in the middle of the screen.</summary>
    private void Show(IServerPlayer player, string text)
    {
        player.SendMessage(GlobalConstants.GeneralChatGroup, text, EnumChatType.Notification);
        api.SendIngameDiscovery(player, "companion-notice", text);
    }

    private void TellMissed(IServerPlayer player)
    {
        foreach (var notice in store.TakeMissed(player.PlayerUID))
        {
            player.SendMessage(GlobalConstants.GeneralChatGroup, player.Translate(notice.Key, notice.Words.ToArray<object>()), EnumChatType.Notification);
        }
    }

    private static void Refuse(IServerPlayer player, string key, params object[] args) => player.SendIngameError(key, player.Translate(key, args));

    /// <summary>For /op-trks debug, nothing of it is saved.</summary>
    private Answer ShowSampleNotices(IServerPlayer? asking, string language)
    {
        var receivers = DebugCommand.Receivers(api, asking);
        if (receivers.Count == 0) return (false, PlayerText.In(language, "debug-nobody"));
        foreach (var player in receivers)
        {
            string wolf = Lang.GetL(player.LanguageCode, "game:item-creature-wolf-eurasian-adult-male");
            void Sample(string name, params object[] words) => Show(player, DebugCommand.Mark + player.Translate("companion-notice-" + name, ["Alva", .. words]));
            Sample("tamed");
            Sample("threat", wolf);
            Sample("hurt", Config.RecoveryHours);
            Sample("recovered");
            Sample("behind");
        }
        return (true, PlayerText.In(language, "debug-companion-notices-done"));
    }
}
