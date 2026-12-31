using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace TrksGuilds.Companions;

/// <summary>What we remember about a companion while it is far away and the game does not have it in memory.</summary>
[ProtoContract]
public class CompanionRecord
{
    [ProtoMember(1)] public string OwnerUid { get; set; } = "";

    /// <summary>As it was when we last saw it.</summary>
    [ProtoMember(2)] public CompanionInfo Info { get; set; } = new();
    [ProtoMember(3)] public double X { get; set; }
    [ProtoMember(4)] public double Y { get; set; }
    [ProtoMember(5)] public double Z { get; set; }

    public Vec3d Position => new(X, Y, Z);
}

/// <summary>Something that happened while the owner was not in the game.</summary>
[ProtoContract]
public class MissedNotice
{
    [ProtoMember(1)] public string Key { get; set; } = "";
    [ProtoMember(2)] public List<string> Words { get; set; } = new();
}

/// <summary>All tame animals of the world, so everybody finds theirs again and the limit counts the ones far away too. Saved in the world.</summary>
public class CompanionStore
{
    private const string Key = "trksguilds:companions", ReleasedKey = "trksguilds:companions-released", MissedKey = "trksguilds:companions-missed";
    private const int MaxMissed = 8;

    private Dictionary<string, CompanionRecord> records = new();
    private HashSet<string> released = new();
    private Dictionary<string, List<MissedNotice>> missed = new();

    public CompanionStore(ICoreServerAPI api)
    {
        // Stays subscribed: on shutdown the game disposes the mods first and saves the world after that.
        api.Event.SaveGameLoaded += () =>
        {
            var save = api.WorldManager.SaveGame;
            records = save.GetData<Dictionary<string, CompanionRecord>?>(Key, null) ?? new();
            released = save.GetData<HashSet<string>?>(ReleasedKey, null) ?? new();
            missed = save.GetData<Dictionary<string, List<MissedNotice>>?>(MissedKey, null) ?? new();
        };
        api.Event.GameWorldSave += () =>
        {
            var save = api.WorldManager.SaveGame;
            save.StoreData(Key, SerializerUtil.Serialize(records));
            save.StoreData(ReleasedKey, SerializerUtil.Serialize(released));
            save.StoreData(MissedKey, SerializerUtil.Serialize(missed));
        };
    }

    public IEnumerable<CompanionRecord> Of(string ownerUid) => records.Values.Where(record => record.OwnerUid == ownerUid);

    public CompanionRecord? Find(string id) => records.GetValueOrDefault(id);

    public void Set(CompanionRecord record) => records[record.Info.Id] = record;

    public void Remove(string id) => records.Remove(id);

    /// <summary>For an animal that is far away: it becomes wild as soon as the game loads it again.</summary>
    public void Release(string id)
    {
        records.Remove(id);
        released.Add(id);
    }

    public bool TakeReleased(string id) => released.Remove(id);

    public void AddMissed(string ownerUid, string key, IEnumerable<object> words)
    {
        if (!missed.TryGetValue(ownerUid, out var list)) missed[ownerUid] = list = new();
        list.Add(new() { Key = key, Words = words.Select(word => word.ToString() ?? "").ToList() });
        if (list.Count > MaxMissed) list.RemoveAt(0);
    }

    public List<MissedNotice> TakeMissed(string ownerUid) => missed.Remove(ownerUid, out var list) ? list : [];
}
