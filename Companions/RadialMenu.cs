using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using TrksGuilds.Guild;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace TrksGuilds.Companions;

/// <summary>
/// A wheel with the orders around the middle of the screen. A click on a part gives the order. The middle says for whom it is, a click
/// there or the mouse wheel changes to the next companion or to all. "Work" opens a second wheel.
/// </summary>
public class RadialMenu : GuiDialog
{
    private const double OuterRadius = 200, InnerRadius = 78, Gap = 0.018, Size = 420;

    /// <summary>What a part does that is not an order.</summary>
    private enum Opens { Nothing, Window, Work, Orders }

    private sealed record Part(string TextKey, CompanionAction? Action, Opens Opens = Opens.Nothing);

    // Clockwise, the first one is at the top.
    private static readonly Part[] OrderParts =
    [
        new("companion-menu-follow", CompanionAction.Follow),
        new("companion-menu-come", CompanionAction.Come),
        new("companion-menu-goto", CompanionAction.GoTo),
        new("companion-menu-guard", CompanionAction.Guard),
        new("companion-menu-work", null, Opens.Work),
        new("companion-menu-window", null, Opens.Window),
        new("companion-menu-home", CompanionAction.Home),
        new("companion-menu-stay", CompanionAction.Stay),
        new("companion-menu-pet", CompanionAction.Pet)
    ];

    private static readonly Part[] WorkParts =
    [
        new("companion-menu-search", CompanionAction.Search),
        new("companion-menu-gather", CompanionAction.Gather),
        new("companion-menu-dig", CompanionAction.Dig),
        new("companion-menu-back", null, Opens.Orders),
        new("companion-menu-stopwork", CompanionAction.StopWork),
        new("companion-menu-hunt", CompanionAction.Hunt)
    ];

    private bool showsWork;

    private Part[] Parts => showsWork ? WorkParts : OrderParts;

    private readonly Action<CompanionRequest> send;
    private readonly Action<string> openWindow;
    private CompanionList list = new();
    private Vec3d? place;

    // The companion the menu is for. Empty means all.
    private string selected = "";
    private int hovered = -1;

    public RadialMenu(ICoreClientAPI capi, Action<CompanionRequest> send, Action<string> openWindow) : base(capi)
    {
        this.send = send;
        this.openWindow = openWindow;
    }

    public override string ToggleKeyCombinationCode => null!;

    public override bool PrefersUngrabbedMouse => true;

    /// <param name="lookedAt">For "Go there". Null if the player looks into the sky.</param>
    public void Open(CompanionList newList, Vec3d? lookedAt)
    {
        list = newList;
        place = lookedAt;
        hovered = -1;
        showsWork = false;
        KeepSelection();
        Compose();
        TryOpen();
    }

    public void Update(CompanionList newList)
    {
        list = newList;
        if (!IsOpened()) return;
        KeepSelection();
        Compose();
    }

    // ---- For whom ----

    /// <summary>All ids that can be chosen. "All" only makes sense with two or more own ones.</summary>
    private List<string> Choices
    {
        get
        {
            var ids = list.Companions.Select(info => info.Id).ToList();
            if (list.Companions.Count(info => info.IsMine) > 1) ids.Add("");
            return ids;
        }
    }

    private CompanionInfo? Selected => list.Companions.Find(info => info.Id == selected);

    private void KeepSelection()
    {
        var choices = Choices;
        if (choices.Count > 0 && !choices.Contains(selected)) selected = choices[0];
    }

    private void Next(int step)
    {
        var choices = Choices;
        if (choices.Count < 2) return;
        selected = choices[GameMath.Mod(choices.IndexOf(selected) + step, choices.Count)];
        capi.Gui.PlaySound("menubutton_press");
        Compose();
    }

    // ---- The mouse ----

    /// <summary>The number of the part, -1 for the middle, -2 outside.</summary>
    private int PartAt(int mouseX, int mouseY)
    {
        var bounds = SingleComposer.Bounds;
        double x = (mouseX - bounds.absX - bounds.OuterWidth / 2) / RuntimeEnv.GUIScale, y = (mouseY - bounds.absY - bounds.OuterHeight / 2) / RuntimeEnv.GUIScale;
        double distance = Math.Sqrt(x * x + y * y);
        if (distance < InnerRadius) return -1;
        if (distance > OuterRadius + 15) return -2;

        // The angle from the top, clockwise.
        double angle = GameMath.Mod(Math.Atan2(x, -y) + Math.PI / Parts.Length, 2 * Math.PI);
        return (int)(angle / (2 * Math.PI) * Parts.Length) % Parts.Length;
    }

    public override void OnMouseMove(MouseEvent args)
    {
        base.OnMouseMove(args);
        int part = PartAt(args.X, args.Y);
        if (part == hovered) return;
        hovered = part;
        Compose();
    }

    public override void OnMouseDown(MouseEvent args)
    {
        args.Handled = true;
        int part = PartAt(args.X, args.Y);
        if (part == -1) Next(args.Button == EnumMouseButton.Right ? -1 : 1);
        else if (part == -2) TryClose();
        else if (IsPossible(Parts[part])) Choose(Parts[part]);
    }

    public override void OnMouseWheel(MouseWheelEventArgs args)
    {
        Next(args.DeltaYInt > 0 ? -1 : 1);
        args.SetHandled();
    }

    private bool IsPossible(Part part)
    {
        if (part.Opens == Opens.Work) return list.CanWork && (Selected == null || Selected is { HurtHours: 0, Place: CompanionPlace.Near, IsYoung: false });
        if (part.Action == null) return true;
        if (part.Action == CompanionAction.GoTo && place == null) return false;
        if (Selected is not { } info) return true;
        return info is { HurtHours: 0, Place: CompanionPlace.Near } && (part.Action != CompanionAction.Follow || info.IsMine) && (part.Action != CompanionAction.Home || info.HasBed)
            && (part.Action != CompanionAction.Hunt || info.CanHunt) && (part.Action != CompanionAction.StopWork || info.Work != WorkKind.None);
    }

    private void Choose(Part part)
    {
        if (part.Opens is Opens.Work or Opens.Orders)
        {
            showsWork = part.Opens == Opens.Work;
            hovered = -2;
            capi.Gui.PlaySound("menubutton_press");
            Compose();
            return;
        }
        TryClose();
        if (part.Action is not { } action)
        {
            openWindow(selected);
            return;
        }
        send(new CompanionRequest { Action = action, Id = selected, X = place?.X ?? 0, Y = place?.Y ?? 0, Z = place?.Z ?? 0 });
    }

    // ---- Drawing it ----

    private void Compose()
    {
        SingleComposer?.Dispose();
        var bounds = ElementBounds.Fixed(EnumDialogArea.CenterMiddle, 0, 0, Size, Size);
        var composer = capi.Gui.CreateCompo("trksguilds-companionmenu", bounds).AddStaticCustomDraw(ElementBounds.Fixed(0, 0, Size, Size), Draw);

        var font = CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Center);
        for (int i = 0; i < Parts.Length; i++)
        {
            double angle = i * 2 * Math.PI / Parts.Length, radius = (InnerRadius + OuterRadius) / 2;
            double x = Size / 2 + Math.Sin(angle) * radius, y = Size / 2 - Math.Cos(angle) * radius;
            string text = GuildClient.Text(Parts[i].TextKey);
            var partFont = IsPossible(Parts[i]) ? font : font.Clone().WithColor([1, 1, 1, 0.35]);

            // Long words in two lines, so the text is as high as it needs and stands in the middle.
            double height = capi.Gui.Text.GetMultilineTextHeight(partFont, text, GuiElement.scaled(96)) / RuntimeEnv.GUIScale;
            composer.AddStaticText(text, partFont, ElementBounds.Fixed(x - 48, y - height / 2, 96, height + 4));
        }

        // The middle: name, what it does, health.
        string name = Selected?.Name ?? GuildClient.Text("companion-menu-all");
        composer.AddStaticText(name, CairoFont.WhiteSmallishText().WithOrientation(EnumTextOrientation.Center).WithFontSize(name.Length > 12 ? 14 : 18), ElementBounds.Fixed(Size / 2 - 64, Size / 2 - 32, 128, 24));
        var small = CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Center);
        if (Selected is { } info) composer.AddStaticText(GuildClient.Text("companion-state-" + CompanionCommands.StateOf(info)), small, ElementBounds.Fixed(Size / 2 - 62, Size / 2 - 7, 124, 20));
        if (Choices.Count > 1) composer.AddStaticText(GuildClient.Text("companion-menu-change"), small.Clone().WithFontSize(11).WithColor([1, 1, 1, 0.6]), ElementBounds.Fixed(Size / 2 - 50, Size / 2 + 22, 100, 32));
        SingleComposer = composer.Compose();
    }

    private void Draw(Context context, ImageSurface surface, ElementBounds bounds)
    {
        double scale = RuntimeEnv.GUIScale, x = bounds.drawX + bounds.InnerWidth / 2, y = bounds.drawY + bounds.InnerHeight / 2;
        double step = 2 * Math.PI / Parts.Length;
        for (int i = 0; i < Parts.Length; i++)
        {
            // Cairo counts angles from the right side.
            double from = i * step - step / 2 - Math.PI / 2 + Gap, to = from + step - 2 * Gap;
            context.NewPath();
            context.Arc(x, y, OuterRadius * scale, from, to);
            context.ArcNegative(x, y, (InnerRadius + 5) * scale, to, from);
            context.ClosePath();
            bool isLit = i == hovered && IsPossible(Parts[i]);
            context.SetSourceRGBA(isLit ? 0.42 : 0.16, isLit ? 0.3 : 0.12, isLit ? 0.14 : 0.09, 0.9);
            context.FillPreserve();
            context.LineWidth = (isLit ? 2.5 : 1.2) * scale;
            context.SetSourceRGBA(1, 0.72, 0.25, isLit ? 1 : 0.35);
            context.Stroke();
        }
        context.NewPath();
        context.Arc(x, y, (InnerRadius - 2) * scale, 0, 2 * Math.PI);
        context.SetSourceRGBA(hovered == -1 && Choices.Count > 1 ? 0.24 : 0.12, 0.09, 0.07, 0.95);
        context.Fill();

        // A ring that shows the health.
        if (Selected is not { } info) return;
        double share = Math.Clamp(info.Health / 100.0, 0, 1);
        context.LineWidth = 4 * scale;
        context.Arc(x, y, (InnerRadius - 5) * scale, -Math.PI / 2, -Math.PI / 2 + Math.Max(0.01, share * 2 * Math.PI));
        context.SetSourceRGBA(share > 0.5 ? 1.6 * (1 - share) : 0.8, share > 0.5 ? 0.7 : 1.4 * share, 0.2, 0.95);
        context.Stroke();
    }
}
