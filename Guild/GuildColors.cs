using Vintagestory.API.MathTools;

namespace TrksGuilds.Guild;

/// <summary>The colours a guild can have. Saved and sent as an index, so only add new ones at the end.</summary>
public static class GuildColors
{
    private static readonly string[] Hex = ["#ff9d1c", "#a970ff", "#22c8ff", "#62d962", "#ff5f5f", "#ffe14d", "#ff7ac8", "#f0f0f0"];

    public static int Count => Hex.Length;

    /// <summary>Guilds that did not choose one get different colours too.</summary>
    public static int DefaultFor(int groupId) => groupId % Hex.Length;

    public static double[] Rgba(int index) => ColorUtil.Hex2Doubles(HexOf(index));

    /// <summary>Such as "#ff9d1c", for the chat.</summary>
    public static string HexOf(int index) => Hex[index >= 0 && index < Hex.Length ? index : 0];

    /// <summary>All colours as the colour picker of the game wants them.</summary>
    public static int[] ForPicker()
    {
        var colors = new int[Hex.Length];
        for (int i = 0; i < colors.Length; i++) colors[i] = ColorUtil.Hex2Int(Hex[i]);
        return colors;
    }
}
