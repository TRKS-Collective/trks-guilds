using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using TrksGuilds.Companions;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace TrksGuilds.Guild;

/// <summary>Name and health of the other online members and of the own companions. The player moves it with the mouse whenever the mouse is free. GuildHudDialog changes its size and how it looks.</summary>
public class GuildHud : HudElement
{
    public const int DefaultSize = 100, DefaultOpacity = 50;

    // The name comes from TRKS Essentials 0.5, so players keep their choice.
    private const string HiddenSetting = "trksessentials-hideguildhud";
    private const string LargeSetting = "trksguilds-hud-large", SizeSetting = "trksguilds-hud-size", OpacitySetting = "trksguilds-hud-opacity";
    private const string LeftSetting = "trksguilds-hud-left", TopSetting = "trksguilds-hud-top";
    private const int DefaultTop = 90;

    private static int DefaultLeft => (int)GuiStyle.DialogToScreenPadding;

    private GuildOverview overview = new();
    private List<CompanionInfo> companions = new();
    private bool isAdjusting, isHovered;

    // Where the player holds the display while moving it, from its corner. Null if they do not.
    private (double X, double Y)? grip;

    public GuildHud(ICoreClientAPI capi) : base(capi)
    {
        capi.Event.MouseDown += OnGrab;
        capi.Event.MouseMove += OnMove;
        capi.Event.MouseUp += OnRelease;
    }

    public override bool Focusable => false;

    public override bool ShouldReceiveKeyboardEvents() => false;

    public override bool ShouldReceiveMouseEvents() => false; // They come directly, see "Moving it".

    /// <summary>The server can switch the display off for everybody.</summary>
    public bool IsAllowed => overview.ShowHealth;

    // ---- What the player chose. The game saves it with its own settings. ----

    public bool Visible
    {
        get => !capi.Settings.Bool[HiddenSetting];
        set => Change(() => capi.Settings.Bool[HiddenSetting] = !value);
    }

    /// <summary>One line for each member instead of two.</summary>
    public bool Compact
    {
        get => !capi.Settings.Bool[LargeSetting];
        set => Change(() => capi.Settings.Bool[LargeSetting] = !value);
    }

    /// <summary>In percent.</summary>
    public int Size
    {
        get => Math.Clamp(capi.Settings.Int.Get(SizeSetting, DefaultSize), 50, 200);
        set => Change(() => capi.Settings.Int[SizeSetting] = value);
    }

    /// <summary>Of the background, in percent.</summary>
    public int Opacity
    {
        get => Math.Clamp(capi.Settings.Int.Get(OpacitySetting, DefaultOpacity), 0, 100);
        set => Change(() => capi.Settings.Int[OpacitySetting] = value);
    }

    /// <summary>Back to the look and the place of the beginning.</summary>
    public void Reset()
    {
        capi.Settings.Bool[LargeSetting] = false;
        capi.Settings.Int[SizeSetting] = DefaultSize;
        capi.Settings.Int[OpacitySetting] = DefaultOpacity;
        capi.Settings.Int[LeftSetting] = DefaultLeft;
        capi.Settings.Int[TopSetting] = DefaultTop;
        Compose();
    }

    /// <summary>While this is on, the display has a frame, and it shows invented members if nobody is online.</summary>
    public bool IsAdjusting
    {
        get => isAdjusting;
        set
        {
            if (isAdjusting == value) return;
            LetGo();
            isAdjusting = value;
            Compose();
        }
    }

    public void Update(GuildOverview newOverview)
    {
        overview = newOverview;
        Compose();
    }

    public void Update(List<CompanionInfo> newCompanions)
    {
        // The news come each time a companion gets a little hungrier, but only these are visible here.
        bool isSame = newCompanions.Select(LineOf).SequenceEqual(companions.Select(LineOf));
        companions = newCompanions;
        if (!isSame) Compose();
    }

    public override void Dispose()
    {
        capi.Event.MouseDown -= OnGrab;
        capi.Event.MouseMove -= OnMove;
        capi.Event.MouseUp -= OnRelease;
        base.Dispose();
    }

    private void Change(Action change)
    {
        change();
        Compose();
    }

    // ---- Moving it ----

    // These run before any window gets the mouse, so they have to leave alone what belongs to a window above.

    /// <summary>Whether the mouse is free, lies on the display and no window is in between.</summary>
    private bool IsUnderMouse(int x, int y)
    {
        if (!IsOpened() || capi.Input.MouseGrabbed || SingleComposer?.Bounds.PointInside(x, y) != true) return false;
        return !capi.Gui.OpenedGuis.Any(window => window != this && window.DialogType == EnumDialogType.Dialog && window.ShouldReceiveMouseEvents()
            && window.Composers.Values.Any(composer => composer.Bounds.PointInside(x, y)));
    }

    private void OnGrab(MouseEvent args)
    {
        // With an item in the hand of the mouse, the click is about the item.
        if (args.Button != EnumMouseButton.Left || !IsUnderMouse(args.X, args.Y) || capi.World.Player?.InventoryManager?.MouseItemSlot?.Empty == false) return;
        isHovered = true;
        Compose(isHeld: true); // Without the hint, it would cover the view.
        grip = (args.X - SingleComposer.Bounds.absX, args.Y - SingleComposer.Bounds.absY);
        args.Handled = true;
    }

    private void OnMove(MouseEvent args)
    {
        // The mouse went back to looking around, for example because the player closed the last window with a key.
        if (capi.Input.MouseGrabbed) LetGo();

        if (grip is not { } held || SingleComposer?.Bounds is not { } bounds)
        {
            bool isUnderMouse = IsUnderMouse(args.X, args.Y);
            if (isUnderMouse == isHovered) return;
            isHovered = isUnderMouse;
            Compose();
            return;
        }
        double scale = RuntimeEnv.GUIScale;
        var (left, top) = OnScreen((args.X - held.X) / scale, (args.Y - held.Y) / scale, bounds.fixedWidth, bounds.fixedHeight);
        bounds.fixedX = left;
        bounds.fixedY = top;
        bounds.CalcWorldBounds();
    }

    private void OnRelease(MouseEvent args)
    {
        if (grip == null || args.Button != EnumMouseButton.Left) return;
        LetGo();
        args.Handled = true;
    }

    /// <summary>Keeps the place and shows what changed in the meantime.</summary>
    private void LetGo()
    {
        if (grip == null) return;
        grip = null;
        capi.Settings.Int[LeftSetting] = (int)Math.Round(SingleComposer.Bounds.fixedX);
        capi.Settings.Int[TopSetting] = (int)Math.Round(SingleComposer.Bounds.fixedY);
        Compose();
    }

    /// <summary>The nearest place where all of it is visible, also after the player changed the size of the game window.</summary>
    private (double Left, double Top) OnScreen(double left, double top, double width, double height)
    {
        double scale = RuntimeEnv.GUIScale;
        return (Math.Max(0, Math.Min(left, capi.Render.FrameWidth / scale - width)), Math.Max(0, Math.Min(top, capi.Render.FrameHeight / scale - height)));
    }

    // ---- Drawing it ----

    private void Compose(bool isHeld = false)
    {
        // Building it anew would take it out of the hand of the player.
        if (grip != null) return;

        // Two groups below each other: the members of the guild and the companions.
        List<GuildPerson> members = overview.ShowHealth ? overview.Members : [];
        if (isAdjusting && members.Count == 0) members = [Sample("Alva", 15), Sample("Bero", 9), Sample("Cara", 3)];
        int shown = Math.Min(members.Count, GuildOverview.MaxShown);
        var lines = members.Take(shown).Select(member => new Line(member.Name, member.Health <= 0 ? GuildClient.Text("guild-dead") : $"{member.Health}/{member.MaxHealth}", member.MaxHealth <= 0 ? 0 : member.Health / (double)member.MaxHealth)).ToList();
        if (members.Count > shown) lines.Add(new($"+ {members.Count - shown}", "", null));
        if (companions.Count > 0) lines.Add(new(GuildClient.Text("companion-hud-title"), "", null));
        lines.AddRange(companions.Select(LineOf));
        if (!isAdjusting && !Visible || lines.Count == 0)
        {
            isHovered = false;
            TryClose();
            return;
        }

        double scale = Size / 100.0;
        bool compact = Compact;
        double width = (compact ? 150 : 190) * scale, padding = (compact ? 4 : 8) * scale, rowHeight = (compact ? 19 : 38) * scale, barHeight = (compact ? 16 : 9) * scale;
        double titleHeight = 18 * scale; // Lines without a bar.
        double height = lines.Sum(line => line.Share == null ? titleHeight : rowHeight) + 2 * padding;
        double valueWidth = (compact ? 48 : 56) * scale, textInset = compact ? 5 * scale : 0;
        double nameWidth = width - 2 * (padding + textInset) - valueWidth;

        // Outlined, so it stays readable without a background.
        CairoFont Font() => CairoFont.WhiteDetailText().WithFontSize((float)((compact ? 12 : 14) * scale)).WithStroke([0, 0, 0, 0.7], 1.5 * scale);
        var nameFont = compact ? Font() : Font().WithColor(GuildColors.Rgba(overview.Color));
        var valueFont = Font().WithOrientation(EnumTextOrientation.Right);

        var (left, top) = OnScreen(capi.Settings.Int.Get(LeftSetting, DefaultLeft), capi.Settings.Int.Get(TopSetting, DefaultTop), width, height);
        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("trksguilds-hud", ElementBounds.Fixed(EnumDialogArea.LeftTop, left, top, width, height))
            .AddStaticCustomDraw(ElementBounds.Fixed(0, 0, width, height), (context, _, bounds) => DrawBackground(context, bounds, GuildColors.Rgba(overview.Color)));
        double y = padding;
        foreach (var line in lines)
        {
            if (line.Share is not { } share)
            {
                composer.AddStaticText(line.Name, Font(), ElementBounds.Fixed(padding + textInset, y, width - 2 * (padding + textInset), titleHeight));
                y += titleHeight;
                continue;
            }
            double textY = compact ? y + 0.5 * scale : y;
            composer
                .AddStaticCustomDraw(ElementBounds.Fixed(padding, compact ? y : y + 21 * scale, width - 2 * padding, barHeight), (context, _, bounds) => DrawBar(context, bounds, Math.Clamp(share, 0, 1)))
                .AddStaticText(Shorten(line.Name, nameFont, nameWidth), nameFont, ElementBounds.Fixed(padding + textInset, textY, nameWidth, 20 * scale))
                .AddStaticText(line.Value, valueFont, ElementBounds.Fixed(width - padding - textInset - valueWidth, textY, valueWidth, 20 * scale));
            y += rowHeight;
        }
        if (isHovered && !isHeld && !isAdjusting) composer.AddAutoSizeHoverText(GuildClient.Text("guild-hud-drag"), CairoFont.WhiteDetailText(), 280, ElementBounds.Fixed(0, 0, width, height), "hint");
        SingleComposer = composer.Compose();
        TryOpen();
    }

    /// <param name="Share">How full the bar is, from 0 to 1. Null for a line without one.</param>
    private sealed record Line(string Name, string Value, double? Share);

    private static Line LineOf(CompanionInfo info) => new(info.Name, info.HurtHours > 0 ? $"{info.HurtHours} h" : $"{info.Health} %", info.Health / 100.0);

    private static GuildPerson Sample(string name, int health) => new() { Name = name, Health = health, MaxHealth = 15 };

    /// <summary>Cut to one line, because a second one would lie on the bar.</summary>
    private static string Shorten(string name, CairoFont font, double width)
    {
        bool Fits(string text) => font.GetTextExtents(text).Width < GuiElement.scaled(width) - 2;

        if (Fits(name)) return name;
        int length = name.Length - 1;
        while (length > 1 && !Fits(name[..length] + "…")) length--;
        return name[..length].TrimEnd() + "…";
    }

    private void DrawBackground(Context context, ElementBounds bounds, double[] color)
    {
        double radius = GuiElement.scaled(3);
        context.SetSourceRGBA(0.1, 0.08, 0.06, Opacity / 100.0);
        GuiElement.RoundRectangle(context, bounds.drawX, bounds.drawY, bounds.InnerWidth, bounds.InnerHeight, radius);
        context.Fill();
        if (!isAdjusting && !isHovered) return;

        // A frame, so the player sees that it can be moved.
        double line = GuiElement.scaled(2);
        context.LineWidth = line;
        context.SetSourceRGBA(color[0], color[1], color[2], 0.9);
        GuiElement.RoundRectangle(context, bounds.drawX + line / 2, bounds.drawY + line / 2, bounds.InnerWidth - line, bounds.InnerHeight - line, radius);
        context.Stroke();
    }

    private static void DrawBar(Context context, ElementBounds bounds, double share)
    {
        context.SetSourceRGBA(0, 0, 0, 0.45);
        GuiElement.RoundRectangle(context, bounds.drawX, bounds.drawY, bounds.InnerWidth, bounds.InnerHeight, 2);
        context.Fill();
        if (share <= 0) return;

        // From green over yellow to red.
        context.SetSourceRGBA(share > 0.5 ? 1.6 * (1 - share) : 0.8, share > 0.5 ? 0.7 : 1.4 * share, 0.2, 0.85);
        GuiElement.RoundRectangle(context, bounds.drawX, bounds.drawY, Math.Max(4, bounds.InnerWidth * share), bounds.InnerHeight, 2);
        context.Fill();
    }
}
