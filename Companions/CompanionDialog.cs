using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cairo;
using TrksGuilds.Guild;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace TrksGuilds.Companions;

/// <summary>The window with everything about one companion: how it feels, what it learned, its name and who may give it orders.</summary>
public class CompanionDialog : GuiDialog
{
    private const double Width = 700, Half = 335, Row = 25, Column = 140;

    // What it needs now on the left, and what it learns over time on the right.
    private static readonly Trait[] Needs = [Trait.Food, Trait.Water, Trait.Energy, Trait.Stability, Trait.Nutrition];
    private static readonly Trait[] Learned = [Trait.Trust, Trait.Obedience, Trait.Social, Trait.Strength, Trait.Instinct, Trait.Endurance, Trait.Agility, Trait.Sense];

    private readonly Action<CompanionRequest> send;
    private CompanionList list = new();
    private string selected = "";
    private string typedName = "";
    private bool isSure;
    private CompanionReply reply = new();

    public CompanionDialog(ICoreClientAPI capi, Action<CompanionRequest> send) : base(capi)
    {
        this.send = send;
    }

    public override string ToggleKeyCombinationCode => null!;

    public override bool PrefersUngrabbedMouse => true;

    private List<CompanionInfo> Own => list.Companions.Where(info => info.IsMine).ToList();

    private static string Text(string key, params object[] args) => GuildClient.Text(key, args);

    public void Open(CompanionList newList, string id)
    {
        list = newList;
        reply = new();
        Select(id);
        TryOpen();
    }

    public void Update(CompanionList newList)
    {
        list = newList;
        if (!IsOpened()) return;

        // While the player types a name, the window must not lose the cursor. The bars follow a moment later.
        if (SingleComposer?.GetTextInput("name")?.HasFocus == true) return;
        Compose();
    }

    public void ShowReply(CompanionReply newReply)
    {
        reply = newReply;
        isSure = false;
        SingleComposer?.UnfocusOwnElements();
        Compose();
    }

    private void Select(string id)
    {
        var own = Own;
        selected = own.Exists(info => info.Id == id) ? id : own.FirstOrDefault()?.Id ?? "";
        typedName = own.Find(info => info.Id == selected)?.Name ?? "";
        isSure = false;
        Compose();
    }

    private void Compose()
    {
        var own = Own;
        var info = own.Find(info => info.Id == selected) ?? own.FirstOrDefault();
        if (info != null && info.Id != selected)
        {
            selected = info.Id;
            typedName = info.Name;
        }

        var font = CairoFont.WhiteSmallText();
        var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
        background.BothSizing = ElementSizing.FitToChildren;
        double y = GuiStyle.TitleBarHeight + 8;

        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("trksguilds-companions", ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle))
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(Text("companion-title", own.Count, list.MaxPerPlayer), () => TryClose())
            .BeginChildElements(background);
        if (info == null)
        {
            SingleComposer = composer.AddStaticText(Text("companion-window-none"), font, ElementBounds.Fixed(0, y, Width, 110)).EndChildElements().Compose();
            return;
        }

        // One button for each companion.
        if (own.Count > 1)
        {
            double width = Math.Min(150, (Width + 8) / own.Count - 8);
            for (int i = 0; i < own.Count; i++)
            {
                string id = own[i].Id;
                composer.AddSmallButton(own[i].Name, () => { Select(id); return true; }, ElementBounds.Fixed(i * (width + 8), y, width, 28), id == selected ? EnumButtonStyle.Normal : EnumButtonStyle.Small, "tab" + i);
            }
            y += 38;
        }

        string kind = Text((info.IsYoung ? "companion-young-" : "companion-kind-") + info.Kind);
        string state = info.HurtHours > 0 ? Text("companion-window-hurt", info.HurtHours) : Text("companion-state-" + CompanionCommands.StateOf(info));
        composer.AddStaticText(Text("companion-window-about", kind, (info.Age / 10.0).ToString("0.#", CultureOf(Lang.CurrentLocale)), state), font, ElementBounds.Fixed(0, y, Width, 22));
        y += 30;

        double top = y, left = 0;
        void Bars(string titleKey, IEnumerable<(string Key, int Value, bool IsHealth)> bars)
        {
            composer.AddStaticText(Text(titleKey), CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(left, y, Half, 22));
            y += 24;
            foreach (var (key, value, isHealth) in bars)
            {
                composer
                    .AddStaticText(Text("companion-trait-" + key), font, ElementBounds.Fixed(left, y, Column - 8, 22))
                    .AddStaticCustomDraw(ElementBounds.Fixed(left + Column, y + 4, Half - Column - 52, 13), (context, _, bounds) => DrawBar(context, bounds, value / 100.0, isHealth))
                    .AddStaticText($"{value} %", CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Right), ElementBounds.Fixed(left + Half - 48, y, 48, 22))
                    .AddHoverText(Text("companion-trait-" + key + "-hint"), CairoFont.WhiteDetailText(), 300, ElementBounds.Fixed(left, y, Half, Row - 1));
                y += Row;
            }
            y += 8;
        }
        IEnumerable<(string, int, bool)> Of(Trait[] traits, bool isHealth) => traits.Select(trait => (trait.ToString().ToLowerInvariant(), info[trait], isHealth));
        Bars("companion-window-needs", Of(Needs, true).Prepend(("health", info.Health, true)));
        y = top;
        left = Width - Half;
        Bars("companion-window-learned", Of(Learned, false));

        // What it looks for when it is sent to search.
        var finds = Enum.GetValues<FindKind>();
        composer
            .AddStaticText(Text("companion-window-lookfor"), font, ElementBounds.Fixed(0, y + 5, Column - 8, 22))
            .AddDropDown(finds.Select(value => ((int)value).ToString()).ToArray(), finds.Select(value => Text("companion-lookfor-" + value.ToString().ToLowerInvariant())).ToArray(), (int)info.LooksFor, OnLookFor, ElementBounds.Fixed(Column, y, Half - Column, 29), "lookfor")
            .AddHoverText(Text("companion-window-lookfor-hint"), CairoFont.WhiteDetailText(), 300, ElementBounds.Fixed(0, y, Column - 8, 29));

        // Who else may give orders.
        var sharing = Enum.GetValues<CompanionSharing>();
        composer
            .AddStaticText(Text("companion-window-share"), font, ElementBounds.Fixed(Width - Half, y + 5, Column - 8, 22))
            .AddDropDown(sharing.Select(value => ((int)value).ToString()).ToArray(), sharing.Select(value => Text("companion-share-" + value.ToString().ToLowerInvariant())).ToArray(), (int)info.Sharing, OnShare, ElementBounds.Fixed(Width - Half + Column, y, Half - Column, 29), "share")
            .AddHoverText(Text("companion-window-share-hint", CompanionModule.TrustToShare), CairoFont.WhiteDetailText(), 300, ElementBounds.Fixed(Width - Half, y, Column - 8, 29));
        y += 38;

        // Name.
        composer
            .AddStaticText(Text("companion-window-name"), font, ElementBounds.Fixed(0, y + 5, Column - 8, 22))
            .AddTextInput(ElementBounds.Fixed(Column, y, Half - Column, 29), text => typedName = text, CairoFont.TextInput(), "name")
            .AddSmallButton(Text("companion-window-rename"), OnRename, ElementBounds.Fixed(Width - Half, y, 140, 29));
        y += 40;

        composer
            .AddDynamicText(reply.Text, CairoFont.WhiteDetailText().WithColor(reply.Success ? GuiStyle.SuccessTextColor : GuiStyle.ErrorTextColor), ElementBounds.Fixed(0, y, Width, 34), "reply")
            .AddSmallButton(Text(isSure ? "companion-window-release-sure" : "companion-window-release"), OnRelease, ElementBounds.Fixed(0, y + 38, 260, 30))
            .AddSmallButton(Text("guild-hud-done"), TryClose, ElementBounds.Fixed(Width - 140, y + 38, 140, 30));
        SingleComposer = composer.EndChildElements().Compose(focusFirstElement: false);
        SingleComposer.GetTextInput("name").SetValue(typedName);
    }

    /// <summary>For the comma or the point in numbers. Not every language code of the game is known to .NET.</summary>
    private static CultureInfo CultureOf(string language)
    {
        try
        {
            return CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    private bool OnRename()
    {
        send(new CompanionRequest { Action = CompanionAction.Rename, Id = selected, Text = typedName });
        return true;
    }

    private void OnLookFor(string value, bool isSelected) => send(new CompanionRequest { Action = CompanionAction.LookFor, Id = selected, Value = int.Parse(value) });

    private void OnShare(string value, bool isSelected) => send(new CompanionRequest { Action = CompanionAction.Share, Id = selected, Value = int.Parse(value) });

    /// <summary>The second click counts, because it cannot be taken back.</summary>
    private bool OnRelease()
    {
        if (isSure) send(new CompanionRequest { Action = CompanionAction.Release, Id = selected });
        isSure = !isSure;
        Compose();
        return true;
    }

    /// <param name="isHealth">From green to red. Otherwise in the orange of TRKS, because little is not bad there.</param>
    private static void DrawBar(Context context, ElementBounds bounds, double share, bool isHealth)
    {
        context.SetSourceRGBA(0, 0, 0, 0.45);
        GuiElement.RoundRectangle(context, bounds.drawX, bounds.drawY, bounds.InnerWidth, bounds.InnerHeight, 2);
        context.Fill();
        if (share <= 0) return;
        if (isHealth) context.SetSourceRGBA(share > 0.5 ? 1.6 * (1 - share) : 0.8, share > 0.5 ? 0.7 : 1.4 * share, 0.2, 0.85);
        else context.SetSourceRGBA(0.92, 0.62, 0.2, 0.85);
        GuiElement.RoundRectangle(context, bounds.drawX, bounds.drawY, Math.Max(4, bounds.InnerWidth * Math.Min(1, share)), bounds.InnerHeight, 2);
        context.Fill();
    }
}
