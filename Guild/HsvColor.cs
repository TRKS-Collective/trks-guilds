using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace TrksGuilds.Guild;

/// <summary>A colour the way the sliders show it.</summary>
/// <param name="Hue">0 to 360: red, yellow, green, blue, violet and back to red.</param>
/// <param name="Saturation">0 is grey, 100 the full colour.</param>
/// <param name="Brightness">0 is black.</param>
public readonly partial record struct HsvColor(int Hue, int Saturation, int Brightness)
{
    /// <summary>Red, green and blue from 0 to 1.</summary>
    public (double Red, double Green, double Blue) ToRgb()
    {
        double high = Brightness / 100.0, low = high * (1 - Saturation / 100.0);
        double hue = Hue;

        // Each part is fully there around its own place on the circle, and fades out within 60 degrees.
        double Part(double place)
        {
            double distance = Math.Abs(hue - place) % 360;
            distance = Math.Min(distance, 360 - distance);
            return low + (high - low) * Math.Clamp(2 - distance / 60, 0, 1);
        }

        return (Part(0), Part(120), Part(240));
    }

    /// <summary>Such as "#FF9D1C".</summary>
    public string ToHex()
    {
        var (red, green, blue) = ToRgb();
        return $"#{(int)Math.Round(red * 255):X2}{(int)Math.Round(green * 255):X2}{(int)Math.Round(blue * 255):X2}";
    }

    /// <summary>Reads "#ff9d1c", also without the "#".</summary>
    public static bool TryParse(string? text, out HsvColor color)
    {
        color = default;
        text = (text ?? "").Trim().TrimStart('#');
        if (!SixDigits().IsMatch(text)) return false;

        int rgb = int.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        double red = (rgb >> 16 & 255) / 255.0, green = (rgb >> 8 & 255) / 255.0, blue = (rgb & 255) / 255.0;
        double high = Math.Max(red, Math.Max(green, blue)), range = high - Math.Min(red, Math.Min(green, blue));
        double hue = range == 0 ? 0
            : high == red ? 60 * ((green - blue) / range)
            : high == green ? 60 * ((blue - red) / range + 2)
            : 60 * ((red - green) / range + 4);
        color = new((int)Math.Round((hue + 360) % 360), (int)Math.Round(high == 0 ? 0 : range / high * 100), (int)Math.Round(high * 100));
        return true;
    }

    [GeneratedRegex("^[0-9A-Fa-f]{6}$")]
    private static partial Regex SixDigits();
}
