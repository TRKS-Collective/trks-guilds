using System.Linq;
using Vintagestory.API.Client;

namespace TrksGuilds.Guild;

/// <summary>Small window for the look of the health display. While it is open, the display can be moved with the mouse.</summary>
public class GuildHudDialog : GuiDialog
{
    private const double Width = 340, ButtonWidth = 162;

    private readonly GuildHud hud;

    public GuildHudDialog(ICoreClientAPI capi, GuildHud hud) : base(capi)
    {
        this.hud = hud;
    }

    public override string ToggleKeyCombinationCode => null!;

    public override bool PrefersUngrabbedMouse => true;

    public override void OnGuiOpened()
    {
        base.OnGuiOpened();
        Compose();
        hud.Visible = true;
        hud.IsCovered = (x, y) => Composers.Values.Any(composer => composer.Bounds.PointInside(x, y));
        hud.IsAdjusting = true;
    }

    public override void OnGuiClosed()
    {
        base.OnGuiClosed();
        hud.IsAdjusting = false;
    }

    private static string Text(string key) => GuildClient.Text(key);

    private void Compose()
    {
        var font = CairoFont.WhiteSmallText();
        var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
        background.BothSizing = ElementSizing.FitToChildren;
        double y = GuiStyle.TitleBarHeight + 8;

        SingleComposer?.Dispose();
        SingleComposer = capi.Gui.CreateCompo("trksguilds-hudlook", ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle))
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(Text("guild-hud-title"), () => TryClose())
            .BeginChildElements(background)
            .AddStaticText(Text("guild-hud-move"), font, ElementBounds.Fixed(0, y, Width, 44))
            .AddSwitch(on => hud.Compact = on, ElementBounds.Fixed(0, y + 52, 24, 24), "compact", 24)
            .AddStaticText(Text("guild-hud-compact"), font, ElementBounds.Fixed(36, y + 55, Width - 36, 22))
            .AddStaticText(Text("guild-hud-size"), font, ElementBounds.Fixed(0, y + 92, 130, 22))
            .AddSlider(value => Set(() => hud.Size = value), ElementBounds.Fixed(140, y + 90, Width - 140, 22), "size")
            .AddStaticText(Text("guild-hud-opacity"), font, ElementBounds.Fixed(0, y + 126, 130, 22))
            .AddSlider(value => Set(() => hud.Opacity = value), ElementBounds.Fixed(140, y + 124, Width - 140, 22), "opacity")
            .AddSmallButton(Text("guild-hud-reset"), OnReset, ElementBounds.Fixed(0, y + 166, ButtonWidth, 30))
            .AddSmallButton(Text("guild-hud-done"), TryClose, ElementBounds.Fixed(Width - ButtonWidth, y + 166, ButtonWidth, 30))
            .EndChildElements()
            .Compose(focusFirstElement: false);
        ShowValues();
    }

    private void ShowValues()
    {
        SingleComposer.GetSwitch("compact").SetValue(hud.Compact);
        SingleComposer.GetSlider("size").SetValues(hud.Size, 60, 160, 5, " %");
        SingleComposer.GetSlider("opacity").SetValues(hud.Opacity, 0, 100, 5, " %");
    }

    private bool OnReset()
    {
        hud.Reset();
        ShowValues();
        return true;
    }

    private static bool Set(System.Action change)
    {
        change();
        return true;
    }
}
