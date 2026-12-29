using System;
using System.Collections.Generic;
using Cairo;
using Vintagestory.API.Client;

namespace TrksGuilds.Shared;

/// <summary>One line in a RowList.</summary>
/// <param name="Value">What the line stands for. Lines with an equal value count as the same one after an update.</param>
/// <param name="Label">What the line shows.</param>
/// <param name="Hint">Small text on the right.</param>
public sealed record ListRow(object Value, string Label, string Hint);

/// <summary>Scrollable list. Draws only the visible lines, because a server can know thousands of players.</summary>
public class RowList : GuiElement
{
    public const int RowHeight = 28;

    private static readonly double[] HintColor = { 0.62, 0.65, 0.72, 1 };

    private readonly Action onSelected;
    private readonly Dictionary<ListRow, LoadedTexture> texts = new();
    private LoadedTexture highlight;
    private List<ListRow> rows = new();
    private readonly List<ListRow> selected = new();
    private bool mouseDown;

    public RowList(ICoreClientAPI capi, ElementBounds bounds, Action onSelected) : base(capi, bounds)
    {
        this.onSelected = onSelected;
        highlight = new LoadedTexture(capi);
    }

    /// <summary>Scroll position in pixels, set by the scrollbar.</summary>
    public float ScrollOffset { get; set; }

    /// <summary>The selected line, or the first one if there are several.</summary>
    public ListRow? Selected => selected.Count == 0 ? null : selected[0];

    /// <summary>All selected lines, in the order in which they were clicked.</summary>
    public IReadOnlyList<ListRow> AllSelected => selected;

    /// <summary>Every click adds a line to the selection or takes it out. The selection also stays while a search hides it.</summary>
    public bool MultiSelect { get; init; }

    public float TotalHeight => (float)(rows.Count * scaled(RowHeight));

    public void SetRows(List<ListRow> newRows)
    {
        rows = newRows;
        if (!MultiSelect) selected.RemoveAll(old => !rows.Exists(row => row.Value.Equals(old.Value)));
        ClearTexts();
    }

    public override void ComposeElements(Context ctxStatic, ImageSurface surface)
    {
        Bounds.CalcWorldBounds();
        ClearTexts();
        using var image = new ImageSurface(Format.Argb32, 1, 1);
        using var context = genContext(image);
        context.SetSourceRGBA(1, 1, 1, 0.14);
        context.Paint();
        generateTexture(image, ref highlight);
    }

    public override void RenderInteractiveElements(float deltaTime)
    {
        double rowHeight = scaled(RowHeight);
        int first = Math.Max(0, (int)(ScrollOffset / rowHeight));
        int last = Math.Min(rows.Count - 1, (int)((ScrollOffset + Bounds.InnerHeight) / rowHeight));
        int hovered = RowAt(api.Input.MouseX, api.Input.MouseY);
        if (texts.Count > 200) ClearTexts();

        api.Render.PushScissor(Bounds);
        for (int i = first; i <= last; i++)
        {
            var row = rows[i];
            double y = Bounds.renderY + i * rowHeight - ScrollOffset;

            // The selected line gets it twice, so it stays brighter than the one under the mouse pointer.
            if (i == hovered) DrawHighlight(y, rowHeight);
            if (IsSelected(row))
            {
                DrawHighlight(y, rowHeight);
                DrawHighlight(y, rowHeight);
            }
            if (!texts.TryGetValue(row, out var text)) texts[row] = text = DrawText(row);
            api.Render.Render2DTexturePremultipliedAlpha(text.TextureId, (int)Bounds.renderX, (int)y, text.Width, text.Height);
        }
        api.Render.PopScissor();
    }

    public override void OnMouseDownOnElement(ICoreClientAPI api, MouseEvent args)
    {
        mouseDown = true;
        args.Handled = true;
    }

    public override void OnMouseUp(ICoreClientAPI api, MouseEvent args)
    {
        int clicked = mouseDown ? RowAt(args.X, args.Y) : -1;
        mouseDown = false;
        if (clicked < 0) return;

        api.Gui.PlaySound("menubutton_press");
        args.Handled = true;
        Select(clicked);
        onSelected();
    }

    /// <summary>The line that stands for this value, or -1.</summary>
    public int IndexOf(object value) => rows.FindIndex(row => row.Value.Equals(value));

    /// <summary>The same as a click on this line, but without sound and callback.</summary>
    public void Select(int index)
    {
        var row = rows[index];
        bool wasSelected = selected.RemoveAll(other => other.Value.Equals(row.Value)) > 0;
        if (!MultiSelect) selected.Clear();
        if (!MultiSelect || !wasSelected) selected.Add(row);
    }

    private bool IsSelected(ListRow row) => selected.Exists(other => other.Value.Equals(row.Value));

    public override void Dispose()
    {
        base.Dispose();
        ClearTexts();
        highlight.Dispose();
    }

    private void DrawHighlight(double y, double rowHeight)
        => api.Render.Render2DTexture(highlight.TextureId, (float)Bounds.renderX, (float)y, (float)Bounds.InnerWidth, (float)rowHeight);

    private int RowAt(int x, int y)
    {
        if (!Bounds.PointInside(x, y)) return -1;
        int row = (int)((y - Bounds.absY + ScrollOffset) / scaled(RowHeight));
        return row < rows.Count ? row : -1;
    }

    private LoadedTexture DrawText(ListRow row)
    {
        int width = (int)Bounds.InnerWidth;
        int height = (int)scaled(RowHeight);
        using var image = new ImageSurface(Format.Argb32, width, height);
        using var context = genContext(image);

        var hintFont = CairoFont.WhiteDetailText();
        hintFont.Color = HintColor;
        hintFont.SetupContext(context);
        double hintWidth = context.TextExtents(row.Hint).XAdvance;
        context.MoveTo(width - hintWidth - scaled(10), Baseline(context, height));
        context.ShowText(row.Hint);

        CairoFont.WhiteSmallText().SetupContext(context);
        double labelWidth = width - hintWidth - scaled(30);
        string label = row.Label;
        while (label.Length > 1 && context.TextExtents(label).XAdvance > labelWidth) label = label[..^2].TrimEnd() + "…";
        context.MoveTo(scaled(10), Baseline(context, height));
        context.ShowText(label);

        var texture = new LoadedTexture(api);
        generateTexture(image, ref texture);
        return texture;
    }

    private static double Baseline(Context context, int height) => (height + context.FontExtents.Ascent - context.FontExtents.Descent) / 2;

    private void ClearTexts()
    {
        foreach (var text in texts.Values) text.Dispose();
        texts.Clear();
    }
}
