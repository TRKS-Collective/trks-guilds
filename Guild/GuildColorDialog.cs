using System;
using Cairo;
using TrksCore.Internal.Ui;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace TrksGuilds.Guild;

/// <summary>Window to mix a colour for the guild with three sliders or to type its code. The map of TRKS Essentials has a similar one for waypoints.</summary>
public class GuildColorDialog : UiWindow
{
    private const double Width = 340;

    private readonly string guild;
    private readonly Action<string> use;

    // The exact colour, such as "#FF9D1C", and where the sliders are for it. They only know whole steps, so the code is what counts.
    private string code = "";
    private HsvColor color;

    // Writing the code into the field is not typing.
    private bool isUpdating;

    /// <param name="use">Runs with the chosen colour, then the window closes.</param>
    public GuildColorDialog(ICoreClientAPI capi, string guild, string start, Action<string> use) : base(capi)
    {
        this.guild = guild;
        this.use = use;
        TakeCode(start);
    }

    public override bool UnregisterOnClose => true;

    protected override string WindowId => "trksguilds-color";

    protected override string Title => Text("guild-color-title");

    protected override (double Width, double Height) ContentSize => (Width, 296);

    // In front of the guild window.
    public override double DrawOrder => 0.2;

    private static string Text(string key) => GuildClient.Text(key);

    protected override void Build(UiPage page)
    {
        page.Add(new UiSwatch(capi, page.At(0, 0, 60, 52), code, null), "preview", isInteractive: true);
        page.Text(76, 0, Width - 76, Text("guild-color-code"));
        page.Input(76, 22, 130, code, onTyped: OnCode, key: "code").SetMaxLength(7);
        page.ChangingText(0, 62, Width, 40, "", key: "sample");

        double y = 106;
        page.Text(0, y, Width, Text("guild-color-hue"));
        page.Add(new UiDrawing(capi, page.At(0, y + 21, Width - 52, 5), DrawRainbow));
        page.Slider(0, y + 27, Width, color.Hue, 0, 360, "°", value => OnSlider(color with { Hue = value }), "hue");
        y += 54;
        page.Text(0, y, Width, Text("guild-color-saturation"));
        page.Slider(0, y + 21, Width, color.Saturation, 0, 100, " %", value => OnSlider(color with { Saturation = value }), "saturation");
        y += 48;
        page.Text(0, y, Width, Text("guild-color-brightness"));
        page.Slider(0, y + 21, Width, color.Brightness, 0, 100, " %", value => OnSlider(color with { Brightness = value }), "brightness");
        y += 56;

        page.Button(0, y, 140, Text("guild-cancel"), () => TryClose());
        page.Button(Width - 140, y, 140, Text("guild-color-use"), OnUse, UiButtonKind.Primary, "use");
    }

    protected override void OnBuilt(UiPage page) => ShowColor(writeCode: false);

    /// <summary>Brings every part of the window in line with the colour.</summary>
    private void ShowColor(bool writeCode)
    {
        Page!.Get<UiSlider>("hue")!.Value = color.Hue;
        Page.Get<UiSlider>("saturation")!.Value = color.Saturation;
        Page.Get<UiSlider>("brightness")!.Value = color.Brightness;
        Page.Get<UiSwatch>("preview")!.Code = code;
        isUpdating = true;
        if (writeCode) Page.Get<UiTextInput>("code")!.SetValue(code);
        isUpdating = false;

        // The way it looks in the chat, or why it does not work.
        bool isTooDark = GuildColors.IsTooDark(GuildColors.FromHex(code));
        var sample = Page.Get<GuiElementDynamicText>("sample")!;
        sample.Font.Color = isTooDark ? GuiStyle.ErrorTextColor : ColorUtil.Hex2Doubles(code);
        sample.SetNewText(isTooDark ? Text("guild-color-dark") : $"[{guild}]", forceRedraw: true);
        Page.Get<UiButton>("use")!.Enabled = !isTooDark;
    }

    /// <summary>False if this is not a colour.</summary>
    private bool TakeCode(string text)
    {
        if (!HsvColor.TryParse(text, out var read)) return false;
        code = "#" + text.Trim().TrimStart('#').ToUpperInvariant();
        color = read;
        return true;
    }

    private void OnSlider(HsvColor changed)
    {
        color = changed;
        code = color.ToHex();
        ShowColor(writeCode: true);
    }

    private void OnCode(string text)
    {
        if (isUpdating) return;
        if (TakeCode(text)) ShowColor(writeCode: false);
        else Page!.Get<UiButton>("use")!.Enabled = false;
    }

    private void OnUse()
    {
        TryClose();
        use(code);
    }

    private static void DrawRainbow(Context context, double left, double top, double width, double height)
    {
        using var rainbow = new LinearGradient(left, 0, left + width, 0);
        for (int hue = 0; hue <= 360; hue += 60)
        {
            var (red, green, blue) = new HsvColor(hue, 100, 100).ToRgb();
            rainbow.AddColorStop(hue / 360.0, new Color(red, green, blue));
        }
        context.SetSource(rainbow);
        context.Rectangle(left, top, width, height);
        context.Fill();
    }
}
