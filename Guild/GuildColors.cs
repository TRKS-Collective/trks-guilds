using Vintagestory.API.MathTools;

namespace TrksGuilds.Guild;

/// <summary>
/// The colour of a guild as one number, saved and sent like that. Small numbers are one of the ready colours, so only add new ones at the
/// end. Own colours start at FirstOwn: that number plus red, green and blue, as in 0x1ff9d1c.
/// </summary>
public static class GuildColors
{
    private const int FirstOwn = 0x1000000;

    /// <summary>Darker colours cannot be read on the dark background of the chat. 0 is black, 1 is white.</summary>
    private const double MinBrightness = 0.35;

    private static readonly string[] Hex = ["#ff9d1c", "#a970ff", "#22c8ff", "#62d962", "#ff5f5f", "#ffe14d", "#ff7ac8", "#f0f0f0"];

    public static int Count => Hex.Length;

    /// <summary>Guilds that did not choose one get different colours too.</summary>
    public static int DefaultFor(int groupId) => groupId % Hex.Length;

    public static bool Exists(int color) => (color >= 0 && color < Hex.Length) || (color >= FirstOwn && color < 2 * FirstOwn);

    /// <param name="hex">Such as "#ff9d1c".</param>
    public static int FromHex(string hex) => FirstOwn + (ColorUtil.Hex2Int(hex) & 0xffffff);

    public static bool IsTooDark(int color)
    {
        double[] rgb = Rgba(color);
        return 0.299 * rgb[0] + 0.587 * rgb[1] + 0.114 * rgb[2] < MinBrightness; // Eyes see green best and blue worst.
    }

    public static double[] Rgba(int color) => ColorUtil.Hex2Doubles(HexOf(color));

    /// <summary>Such as "#ff9d1c", for the chat.</summary>
    public static string HexOf(int color) => color >= FirstOwn ? $"#{color & 0xffffff:x6}" : Hex[color >= 0 && color < Hex.Length ? color : 0];

    /// <summary>The ready colours as the colour picker of the game wants them.</summary>
    public static int[] ForPicker()
    {
        var colors = new int[Hex.Length];
        for (int i = 0; i < colors.Length; i++) colors[i] = ColorUtil.Hex2Int(Hex[i]);
        return colors;
    }
}
