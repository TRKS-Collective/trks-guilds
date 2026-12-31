using System;
using System.Collections.Generic;
using System.Linq;
using TrksGuilds.Guild;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace TrksGuilds.Companions;

/// <summary>Client part: the key for the menu, the menu itself, the window and what the display at the edge of the screen shows.</summary>
public class CompanionClient : IDisposable
{
    private const string HotkeyCode = "trksguilds-companions";

    /// <summary>How far a companion can be sent with "Go there".</summary>
    private const float PointDistance = 50;

    private readonly ICoreClientAPI api;
    private readonly GuildClient guild;
    private IClientNetworkChannel? channel;
    private CompanionList list = new();
    private RadialMenu? menu;
    private CompanionDialog? dialog;

    public CompanionClient(ICoreClientAPI api, GuildClient guild)
    {
        this.api = api;
        this.guild = guild;
    }

    public void Start()
    {
        channel = api.Network.RegisterChannel(CompanionNetwork.ChannelName);
        foreach (var type in CompanionNetwork.MessageTypes) channel.RegisterMessageType(type);
        channel.SetMessageHandler<CompanionList>(OnList);
        channel.SetMessageHandler<CompanionReply>(OnReply);

        // The numpad is free in the game. 0 to 3 belong to other TRKS windows.
        api.Input.RegisterHotKey(HotkeyCode, GuildClient.Text("companion-hotkey"), GlKeys.Keypad4, HotkeyType.GUIOrOtherControls);
        api.Input.SetHotKeyHandler(HotkeyCode, _ => ToggleMenu());
    }

    public void Dispose()
    {
        menu?.Dispose();
        dialog?.Dispose();
    }

    private void OnList(CompanionList newList)
    {
        list = newList;
        guild.ShowCompanions(newList.Companions.Where(info => info.IsMine).ToList());
        menu?.Update(newList);
        dialog?.Update(newList);
    }

    private void OnReply(CompanionReply reply)
    {
        if (reply.Text == "") return;
        if (dialog?.IsOpened() == true) dialog.ShowReply(reply);
        else if (reply.Success) api.TriggerIngameDiscovery(this, "companion", reply.Text);
        else api.TriggerIngameError(this, "companion", reply.Text);
    }

    private bool ToggleMenu()
    {
        if (channel is not { Connected: true }) return false; // The server does not have the mod.
        if (menu?.IsOpened() == true) return menu.TryClose();
        if (dialog?.IsOpened() == true) return dialog.TryClose();
        if (list.Companions.Count == 0)
        {
            api.TriggerIngameError(this, "companion", GuildClient.Text(list.IsOn ? "companion-menu-none" : "companion-off"));
            return true;
        }

        // Where the player looks right now. When the menu is open, the mouse no longer looks around.
        menu ??= new RadialMenu(api, Send, OpenWindow);
        menu.Open(list, LookedAtPlace());
        return true;
    }

    private Vec3d? LookedAtPlace()
    {
        var player = api.World.Player.Entity;
        BlockSelection? block = null;
        EntitySelection? entity = null;
        api.World.RayTraceForSelection(player.Pos.XYZ.Add(player.LocalEyePos), player.Pos.Pitch, player.Pos.Yaw, PointDistance, ref block, ref entity, efilter: _ => false);
        if (block == null) return null;
        var place = block.Position.AddCopy(block.Face);
        return new Vec3d(place.X + 0.5, place.Y, place.Z + 0.5);
    }

    private void OpenWindow(string id)
    {
        dialog ??= new CompanionDialog(api, Send);
        dialog.Open(list, id);
    }

    private void Send(CompanionRequest request) => channel!.SendPacket(request);
}
