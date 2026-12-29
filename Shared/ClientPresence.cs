using System;
using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace TrksGuilds.Shared;

/// <summary>Client to server, once after joining: "I have the mod."</summary>
[ProtoContract]
public class ClientHello
{
}

/// <summary>Server to client as the answer: the commands of the TRKS mods on this server, without prefix.</summary>
[ProtoContract]
public class ServerCommands
{
    [ProtoMember(1)] public List<string> Names { get; set; } = new();
}

/// <summary>Knows which online players installed the mod, so commands can offer the others something that works without it.</summary>
public class ClientPresence
{
    private const string ChannelName = "trksguilds-client";

    private readonly HashSet<string> playersWithMod = new();

    public ClientPresence(ICoreServerAPI api)
    {
        var channel = api.Network.RegisterChannel(ChannelName)
            .RegisterMessageType<ClientHello>()
            .RegisterMessageType<ServerCommands>();
        channel.SetMessageHandler<ClientHello>((player, _) =>
        {
            playersWithMod.Add(player.PlayerUID);
            channel.SendPacket(new ServerCommands { Names = [.. Commands()] }, player);
        });
        api.Event.PlayerDisconnect += player => playersWithMod.Remove(player.PlayerUID);
    }

    /// <summary>What the clients get to know as commands of the TRKS mods.</summary>
    public System.Func<IEnumerable<string>> Commands { get; set; } = () => [];

    public bool HasMod(IPlayer player) => playersWithMod.Contains(player.PlayerUID);

    /// <summary>Client part. Call in StartClientSide.</summary>
    public static void Announce(ICoreClientAPI api, Action<List<string>> onCommands)
    {
        var channel = api.Network.RegisterChannel(ChannelName)
            .RegisterMessageType<ClientHello>()
            .RegisterMessageType<ServerCommands>()
            .SetMessageHandler<ServerCommands>(message => onCommands(message.Names));
        api.Event.LevelFinalize += () =>
        {
            if (channel.Connected) channel.SendPacket(new ClientHello());
        };
    }
}
