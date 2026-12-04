using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Wave;

public partial class Widget
{
    internal void ApplyWidgetColor(string hex)
    {
        var seed = WidgetTheme.Parse(hex);
        var resources = Application.Current.Resources;
        var soft = WidgetTheme.Blend(Colors.White, seed, .19);
        var track = WidgetTheme.Blend(Color.FromRgb(228, 228, 230), seed, .10);
        var accent = WidgetTheme.ContrastingInk(seed, soft, 4.5);

        void SetBrush(string key, Color value)
        {
            var brush = new SolidColorBrush(value);
            brush.Freeze();
            resources[key] = brush;
        }

        resources["WaveColor"] = seed;
        SetBrush("Surface", WidgetTheme.Blend(Color.FromRgb(253, 253, 253), seed, .07));
        SetBrush("Accent", accent);
        SetBrush("AccentSoft", soft);
        SetBrush("AccentFill", WidgetTheme.ContrastingInk(seed, track, 3));
        SetBrush("ControlSurface", WidgetTheme.Blend(Color.FromRgb(240, 240, 241), seed, .08));
        SetBrush("TrackSurface", track);
        SetBrush("HeroHint", WidgetTheme.Blend(Colors.White, seed, .10));
    }
}

internal static class WidgetTheme
{
    internal static readonly Color Default = Color.FromRgb(0xC8, 0x5F, 0x48);

    internal static Color Parse(string? hex)
    {
        if (hex?.Length != 7 || hex[0] != '#' ||
            !uint.TryParse(hex.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
            return Default;
        return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    internal static Color Blend(Color from, Color to, double amount)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return Color.FromRgb(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }

    internal static Color ContrastingInk(Color color, Color background, double ratio)
    {
        double limit = (Luminance(background) + .05) / ratio - .05;
        if (Luminance(color) <= limit) return color;
        // All channel values decrease monotonically as the chosen color approaches black.
        // Find the lightest related shade that keeps its contrast on this surface.
        double lo = 0, hi = 1;
        for (int i = 0; i < 10; i++)
        {
            double mid = (lo + hi) / 2;
            if (Luminance(Blend(color, Colors.Black, mid)) > limit) lo = mid;
            else hi = mid;
        }
        return Blend(color, Colors.Black, hi);
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte value)
        {
            double s = value / 255d;
            return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4);
        }
        return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
    }
}
