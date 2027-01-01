using System;
using System.Collections.Generic;
using System.Linq;
using TrksCore.Internal.Ui;
using TrksCore.Internal.Window;
using TrksGuilds.Claims;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.Client.NoObf;

namespace TrksGuilds.Guild;

/// <summary>Client part: the guild window and the key that opens it.</summary>
public class GuildClient : IDisposable
{
    // The name comes from the party window of TRKS Essentials 0.4.3. The game saves changed keys under it, so players keep theirs.
    private const string HotkeyCode = "trksessentials-partywindow";

    private readonly ICoreClientAPI api;
    private IClientNetworkChannel? channel;
    private GuildDialog? dialog;
    private GuildHud? hud;
    private UiHudDialog? hudDialog;
    private GuildPings? pings;
    private ClaimMap? claimMap;
    private ClaimMarking? claimMarking;
    private readonly NameTagColors nameTags;
    private readonly ILogger logger;

    public GuildClient(ICoreClientAPI api, ILogger logger)
    {
        this.api = api;
        this.logger = logger;
        nameTags = new NameTagColors(api);
    }

    public static string Text(string key, params object[] args) => Lang.Get($"{TrksGuildsModSystem.LangDomain}:{key}", args);

    public void Start()
    {
        channel = api.Network.RegisterChannel(GuildNetwork.ChannelName);
        foreach (var type in GuildNetwork.MessageTypes) channel.RegisterMessageType(type);
        channel.SetMessageHandler<GuildState>(OnState);
        channel.SetMessageHandler<GuildReply>(reply => dialog?.ShowReply(reply));
        channel.SetMessageHandler<GuildOverview>(OnOverview);
        channel.SetMessageHandler<GuildPing>(ping => pings?.Add(ping));
        pings = new GuildPings(api, () => channel is { Connected: true }, request => channel!.SendPacket(request));
        pings.Start();
        claimMap = new ClaimMap(api);
        claimMap.Start();
        channel.SetMessageHandler<ClaimMapState>(state => claimMap.Update(state));
        claimMarking = new ClaimMarking(api, request => channel!.SendPacket(request), OpenWindow, () => dialog?.IsOpened() == true, () => dialog?.TryClose());
        claimMarking.Start();
        channel.SetMessageHandler<ClaimMarkState>(state => claimMarking.Update(state));
        channel.SetMessageHandler<ClaimRightsState>(state => claimMarking.Update(state));
        nameTags.Start(logger);

        // Not P alone: the game uses it for visors and the night vision device.
        api.Input.RegisterHotKey(HotkeyCode, Text("guild-hotkey"), GlKeys.P, HotkeyType.GUIOrOtherControls, ctrlPressed: true);
        api.Input.SetHotKeyHandler(HotkeyCode, OnHotkey);

        TrksWindow.AddButton(api, TrksGuildsModSystem.LangDomain, () => Text("guild-title"), () => Text("guild-window-about"), OpenWindow, () => channel is { Connected: true });

        // The game gives a key to the first hotkey that takes it, and some take every press. This event comes before all of them.
        api.Event.KeyDown += OnKeyDown;
    }

    public void Dispose()
    {
        dialog?.Dispose();
        hudDialog?.Dispose();
        pings?.Dispose();
        claimMap?.Dispose();
        claimMarking?.Dispose();
        hud?.Dispose();
        nameTags.Dispose();
    }

    private GuildHud Hud => hud ??= new GuildHud(api);

    private void OnOverview(GuildOverview overview)
    {
        Hud.Update(overview);
        nameTags.Update(overview);
    }

    private void OnKeyDown(KeyEvent key)
    {
        var hotkey = api.Input.GetHotKeyByCode(HotkeyCode);
        if (hotkey == null || !hotkey.DidPress(key, api.World, api.World.Player, allowCharacterControls: true)) return;

        // Not while the player chooses a new key in the settings or types a letter into a text field.
        var windows = api.Gui.OpenedGuis;
        if (windows.Exists(window => window.CaptureAllInputs())) return;
        bool isLetter = !hotkey.CurrentMapping.Ctrl && !hotkey.CurrentMapping.Alt;
        if (isLetter && windows.Exists(window => window.Focused && (window is HudDialogChat || window.Composers.Values.Any(composer => composer.CurrentTabIndexElement is GuiElementEditableTextBase)))) return;

        key.Handled = OnHotkey(hotkey.CurrentMapping);
    }

    private bool OnHotkey(KeyCombination keys)
    {
        if (channel is not { Connected: true }) return false; // The server does not have the mod.
        if (dialog?.IsOpened() == true) dialog.TryClose();
        else OpenWindow();
        return true;
    }

    /// <summary>The window opens as soon as the server answers with what it shows.</summary>
    private void OpenWindow() => channel!.SendPacket(new GuildRequest { Action = GuildAction.Open });

    /// <summary>The guild window closes, so the player sees the whole screen while choosing a place.</summary>
    private void AdjustHud()
    {
        dialog?.TryClose();
        hudDialog ??= new UiHudDialog(api, Hud, "trksguilds-hudlook", () => Text("guild-hud-title"));
        hudDialog.TryOpen();
    }

    private void OnState(GuildState state)
    {
        dialog ??= new GuildDialog(api, Hud, request => channel!.SendPacket(request), AdjustHud);
        dialog.Show(state);
    }
}
