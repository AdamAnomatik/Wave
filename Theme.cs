using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Wave;

public partial class Widget
{
    internal void ApplyTheme(string hex, bool isDark)
    {
        WidgetTheme.Apply(Application.Current.Resources, hex, isDark);
    }
}

internal static class WidgetTheme
{
    internal static readonly Color Default = Color.FromRgb(0xE8, 0x6C, 0x52);

    internal static void Apply(ResourceDictionary resources, string hex, bool isDark)
    {
        var seed = Parse(hex);

        void SetBrush(string key, Color value)
        {
            var brush = new SolidColorBrush(value);
            brush.Freeze();
            resources[key] = brush;
        }

        resources["WaveColor"] = seed;

        if (isDark)
        {
            var surface = Blend(Color.FromRgb(0x14, 0x16, 0x1E), seed, 0.035);
            var card = Blend(Color.FromRgb(0x1D, 0x20, 0x2B), seed, 0.03);
            var control = Blend(Color.FromRgb(0x26, 0x2B, 0x38), seed, 0.04);
            var track = Blend(Color.FromRgb(0x30, 0x36, 0x46), seed, 0.05);
            var dialInner = Blend(Color.FromRgb(0x15, 0x17, 0x20), seed, 0.03);
            var accent = ContrastingLightInk(seed, card, 4.5);
            var accentFill = ContrastingLightInk(seed, track, 3.2);
            var accentSoft = Color.FromArgb(0x2E, accent.R, accent.G, accent.B);
            var accentBorder = Color.FromArgb(0x78, accent.R, accent.G, accent.B);

            SetBrush("Surface", surface);
            SetBrush("CardSurface", card);
            SetBrush("ControlSurface", control);
            SetBrush("TrackSurface", track);
            SetBrush("DialInner", dialInner);
            SetBrush("Ink", Color.FromRgb(0xF3, 0xF5, 0xFA));
            SetBrush("MutedInk", Color.FromRgb(0x8E, 0x96, 0xAA));
            SetBrush("BorderSubtle", Color.FromArgb(0x1B, 0xFF, 0xFF, 0xFF));
            SetBrush("BorderStrong", Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
            SetBrush("HoverSurface", Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
            SetBrush("PressedSurface", Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
            SetBrush("TabActiveSurface", Color.FromRgb(0x36, 0x3D, 0x52));
            SetBrush("MenuSurface", Color.FromRgb(0x1B, 0x1E, 0x28));
            SetBrush("Accent", accent);
            SetBrush("AccentSoft", accentSoft);
            SetBrush("AccentBorder", accentBorder);
            SetBrush("AccentFill", accentFill);
            SetBrush("AccentOnFill", Luminance(accent) > 0.38 ? Color.FromRgb(0x14, 0x16, 0x1E) : Colors.White);
            SetBrush("Danger", Color.FromRgb(0xF8, 0x71, 0x71));
            SetBrush("DangerSoft", Color.FromArgb(0x2C, 0xEF, 0x44, 0x44));
            SetBrush("Success", Color.FromRgb(0x34, 0xD3, 0x99));
            SetBrush("SuccessSoft", Color.FromArgb(0x24, 0x34, 0xD3, 0x99));
            SetBrush("ShadowColor", Color.FromRgb(0x05, 0x06, 0x0A));
        }
        else
        {
            var surface = Blend(Color.FromRgb(0xF6, 0xF5, 0xF3), seed, 0.035);
            var card = Colors.White;
            var control = Blend(Color.FromRgb(0xEC, 0xEA, 0xE6), seed, 0.045);
            var track = Blend(Color.FromRgb(0xDF, 0xDC, 0xD7), seed, 0.06);
            var dialInner = Blend(Color.FromRgb(0xF5, 0xF4, 0xF2), seed, 0.03);
            var accent = ContrastingDarkInk(seed, card, 4.5);
            var accentFill = ContrastingDarkInk(seed, track, 3.0);
            var accentSoft = Color.FromArgb(0x22, accent.R, accent.G, accent.B);
            var accentBorder = Color.FromArgb(0x70, accent.R, accent.G, accent.B);

            SetBrush("Surface", surface);
            SetBrush("CardSurface", card);
            SetBrush("ControlSurface", control);
            SetBrush("TrackSurface", track);
            SetBrush("DialInner", dialInner);
            SetBrush("Ink", Color.FromRgb(0x18, 0x1A, 0x20));
            SetBrush("MutedInk", Color.FromRgb(0x61, 0x67, 0x76));
            SetBrush("BorderSubtle", Color.FromArgb(0x16, 0x0F, 0x17, 0x2A));
            SetBrush("BorderStrong", Color.FromArgb(0x26, 0x0F, 0x17, 0x2A));
            SetBrush("HoverSurface", Color.FromArgb(0x0E, 0x0F, 0x17, 0x2A));
            SetBrush("PressedSurface", Color.FromArgb(0x1A, 0x0F, 0x17, 0x2A));
            SetBrush("TabActiveSurface", Colors.White);
            SetBrush("MenuSurface", Colors.White);
            SetBrush("Accent", accent);
            SetBrush("AccentSoft", accentSoft);
            SetBrush("AccentBorder", accentBorder);
            SetBrush("AccentFill", accentFill);
            SetBrush("AccentOnFill", Colors.White);
            SetBrush("Danger", Color.FromRgb(0xDC, 0x26, 0x26));
            SetBrush("DangerSoft", Color.FromArgb(0x1E, 0xDC, 0x26, 0x26));
            SetBrush("Success", Color.FromRgb(0x05, 0x96, 0x69));
            SetBrush("SuccessSoft", Color.FromArgb(0x1C, 0x05, 0x96, 0x69));
            SetBrush("ShadowColor", Color.FromRgb(0x1E, 0x20, 0x28));
        }
    }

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

    internal static Color ContrastingDarkInk(Color color, Color background, double ratio)
    {
        double limit = (Luminance(background) + 0.05) / ratio - 0.05;
        if (Luminance(color) <= limit) return color;
        double lo = 0, hi = 1;
        for (int i = 0; i < 12; i++)
        {
            double mid = (lo + hi) / 2;
            if (Luminance(Blend(color, Colors.Black, mid)) > limit) lo = mid;
            else hi = mid;
        }
        return Blend(color, Colors.Black, hi);
    }

    internal static Color ContrastingLightInk(Color color, Color background, double ratio)
    {
        double minLum = ratio * (Luminance(background) + 0.05) - 0.05;
        if (Luminance(color) >= minLum) return color;
        double lo = 0, hi = 1;
        for (int i = 0; i < 12; i++)
        {
            double mid = (lo + hi) / 2;
            if (Luminance(Blend(color, Colors.White, mid)) < minLum) lo = mid;
            else hi = mid;
        }
        return Blend(color, Colors.White, hi);
    }

    internal static double ContrastRatio(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte value)
        {
            double s = value / 255d;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}
