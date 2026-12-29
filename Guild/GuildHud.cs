using System;
using Cairo;
using Vintagestory.API.Client;

namespace TrksGuilds.Guild;

/// <summary>Name and health of the other online members, at the left edge of the screen.</summary>
public class GuildHud : HudElement
{
    // The name comes from TRKS Essentials 0.5, so players keep their choice.
    private const string HiddenSetting = "trksessentials-hideguildhud";
    private const double Width = 190, RowHeight = 38, Padding = 8, BarHeight = 9;

    private GuildOverview overview = new();

    public GuildHud(ICoreClientAPI capi) : base(capi)
    {
    }

    public override bool Focusable => false;

    public override bool ShouldReceiveKeyboardEvents() => false;

    public override bool ShouldReceiveMouseEvents() => false;

    /// <summary>The choice of the player in the guild window. The game saves it with its own settings.</summary>
    public bool Visible
    {
        get => !capi.Settings.Bool[HiddenSetting];
        set
        {
            capi.Settings.Bool[HiddenSetting] = !value;
            Update(overview);
        }
    }

    public void Update(GuildOverview newOverview)
    {
        overview = newOverview;
        var others = overview.Members;
        if (!Visible || !overview.ShowHealth || others.Count == 0)
        {
            TryClose();
            return;
        }

        int rows = Math.Min(others.Count, GuildOverview.MaxShown);
        double height = rows * RowHeight + 2 * Padding + (others.Count > rows ? 20 : 0);
        var window = ElementBounds.Fixed(EnumDialogArea.LeftTop, GuiStyle.DialogToScreenPadding, 90, Width, height);
        var nameFont = CairoFont.WhiteDetailText().WithColor(GuildColors.Rgba(overview.Color));
        var valueFont = CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Right);

        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("trksguilds-hud", window).AddGameOverlay(ElementBounds.Fixed(0, 0, Width, height));
        for (int i = 0; i < rows; i++)
        {
            var member = others[i];
            double y = Padding + i * RowHeight;
            double share = member.MaxHealth <= 0 ? 0 : Math.Clamp(member.Health / (double)member.MaxHealth, 0, 1);
            string value = member.Health <= 0 ? GuildClient.Text("guild-dead") : $"{member.Health}/{member.MaxHealth}";
            composer
                .AddStaticText(Shorten(member.Name), nameFont, ElementBounds.Fixed(Padding, y, Width - 2 * Padding - 56, 20))
                .AddStaticText(value, valueFont, ElementBounds.Fixed(Width - Padding - 56, y, 56, 20))
                .AddStaticCustomDraw(ElementBounds.Fixed(Padding, y + 21, Width - 2 * Padding, BarHeight), (context, _, bounds) => DrawBar(context, bounds, share));
        }
        if (others.Count > rows) composer.AddStaticText($"+ {others.Count - rows}", CairoFont.WhiteDetailText(), ElementBounds.Fixed(Padding, Padding + rows * RowHeight, 60, 20));
        SingleComposer = composer.Compose();
        TryOpen();
    }

    private static string Shorten(string name) => name.Length <= 16 ? name : name[..15] + "…";

    private static void DrawBar(Context context, ElementBounds bounds, double share)
    {
        context.SetSourceRGBA(0, 0, 0, 0.55);
        GuiElement.RoundRectangle(context, bounds.drawX, bounds.drawY, bounds.InnerWidth, bounds.InnerHeight, 2);
        context.Fill();
        if (share <= 0) return;

        // From green over yellow to red.
        context.SetSourceRGBA(share > 0.5 ? 1.6 * (1 - share) : 0.8, share > 0.5 ? 0.7 : 1.4 * share, 0.2, 1);
        GuiElement.RoundRectangle(context, bounds.drawX, bounds.drawY, Math.Max(4, bounds.InnerWidth * share), bounds.InnerHeight, 2);
        context.Fill();
    }
}
