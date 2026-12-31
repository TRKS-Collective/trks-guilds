using System;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace TrksGuilds.Guild;

/// <summary>Window to mix a colour for the guild with three sliders or to type its code. The map of TRKS Essentials has a similar one for waypoints.</summary>
public class GuildColorDialog : GuiDialog
{
    private const double Width = 300;

    private readonly string guild;
    private readonly Action<string> use;

    // The exact colour, such as "#FF9D1C", and where the sliders are for it. They only know whole steps, so the code is what counts.
    private string code = "";
    private HsvColor color;

    // Changing a slider writes the code and the other way round. This keeps them from answering each other without end.
    private bool isUpdating;

    /// <param name="use">Runs with the chosen colour, then the window closes.</param>
    public GuildColorDialog(ICoreClientAPI capi, string guild, string start, Action<string> use) : base(capi)
    {
        this.guild = guild;
        this.use = use;
        TakeCode(start);
        Compose();
    }

    public override string ToggleKeyCombinationCode => null!; // No hotkey.

    public override bool UnregisterOnClose => true;

    public override bool PrefersUngrabbedMouse => true;

    // In front of the guild window.
    public override double DrawOrder => 0.2;

    private static string Text(string key) => GuildClient.Text(key);

    private void Compose()
    {
        double y = GuiStyle.TitleBarHeight + 8;
        ElementBounds Row(double x, double width, double height) => ElementBounds.Fixed(x, y, width, height);

        var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
        background.BothSizing = ElementSizing.FitToChildren;
        var normal = CairoFont.WhiteSmallText();

        var composer = capi.Gui.CreateCompo("trksguilds-color", ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle))
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(Text("guild-color-title"), () => TryClose())
            .BeginChildElements(background)
            .AddDynamicCustomDraw(Row(0, 60, 56), DrawPreview, "preview")
            .AddStaticText(Text("guild-color-code"), normal, Row(75, Width - 75, 22));
        y += 24;
        composer.AddTextInput(Row(75, 130, 30), OnCode, CairoFont.WhiteSmallishText(), "code");
        y += 40;
        composer.AddDynamicText("", normal, Row(0, Width, 40), "sample");
        y += 44;

        void Slider(string key, Vintagestory.API.Common.ActionConsumable<int> onChanged, bool withRainbow = false)
        {
            composer.AddStaticText(Text("guild-color-" + key), normal, Row(0, Width, 20));
            y += 22;
            if (withRainbow)
            {
                composer.AddStaticCustomDraw(Row(0, Width, 8), DrawRainbow);
                y += 11;
            }
            composer.AddSlider(onChanged, Row(0, Width, 20), key);
            y += 30;
        }
        Slider("hue", value => OnSlider(color with { Hue = value }), withRainbow: true);
        Slider("saturation", value => OnSlider(color with { Saturation = value }));
        Slider("brightness", value => OnSlider(color with { Brightness = value }));
        y += 6;

        composer
            .AddSmallButton(Text("guild-cancel"), TryClose, Row(0, 140, 30))
            .AddSmallButton(Text("guild-color-use"), OnUse, Row(Width - 140, 140, 30), key: "use");

        SingleComposer = composer.EndChildElements().Compose(focusFirstElement: false);
        SingleComposer.GetTextInput("code").SetMaxLength(7);
        ShowColor(writeCode: true);
    }

    /// <summary>Brings every part of the window in line with the colour.</summary>
    private void ShowColor(bool writeCode)
    {
        isUpdating = true;
        SingleComposer.GetSlider("hue").SetValues(color.Hue, 0, 360, 1, "°");
        SingleComposer.GetSlider("saturation").SetValues(color.Saturation, 0, 100, 1, "%");
        SingleComposer.GetSlider("brightness").SetValues(color.Brightness, 0, 100, 1, "%");
        if (writeCode) SingleComposer.GetTextInput("code").SetValue(code);
        isUpdating = false;
        SingleComposer.GetCustomDraw("preview").Redraw();

        // The way it looks in the chat, or why it does not work.
        bool isTooDark = GuildColors.IsTooDark(GuildColors.FromHex(code));
        var sample = SingleComposer.GetDynamicText("sample");
        sample.Font.Color = isTooDark ? GuiStyle.ErrorTextColor : ColorUtil.Hex2Doubles(code);
        sample.SetNewText(isTooDark ? Text("guild-color-dark") : $"[{guild}]", forceRedraw: true);
        SingleComposer.GetButton("use").Enabled = !isTooDark;
    }

    /// <summary>False if this is not a colour.</summary>
    private bool TakeCode(string text)
    {
        if (!HsvColor.TryParse(text, out var read)) return false;
        code = "#" + text.Trim().TrimStart('#').ToUpperInvariant();
        color = read;
        return true;
    }

    private bool OnSlider(HsvColor changed)
    {
        if (isUpdating) return true;
        color = changed;
        code = color.ToHex();
        ShowColor(writeCode: true);
        return true;
    }

    private void OnCode(string text)
    {
        if (isUpdating) return;
        if (TakeCode(text)) ShowColor(writeCode: false);
        else SingleComposer.GetButton("use").Enabled = false;
    }

    private bool OnUse()
    {
        TryClose();
        use(code);
        return true;
    }

    private void DrawPreview(Context context, ImageSurface surface, ElementBounds bounds)
    {
        double[] rgb = ColorUtil.Hex2Doubles(code);
        GuiElement.RoundRectangle(context, 0, 0, bounds.InnerWidth, bounds.InnerHeight, 3);
        context.SetSourceRGB(rgb[0], rgb[1], rgb[2]);
        context.Fill();
    }

    private static void DrawRainbow(Context context, ImageSurface surface, ElementBounds bounds)
    {
        using var rainbow = new LinearGradient(bounds.drawX, 0, bounds.drawX + bounds.InnerWidth, 0);
        for (int hue = 0; hue <= 360; hue += 60)
        {
            var (red, green, blue) = new HsvColor(hue, 100, 100).ToRgb();
            rainbow.AddColorStop(hue / 360.0, new Color(red, green, blue));
        }
        context.SetSource(rainbow);
        context.Rectangle(bounds.drawX, bounds.drawY, bounds.InnerWidth, bounds.InnerHeight);
        context.Fill();
    }
}
