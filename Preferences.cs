using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Wave;

internal sealed class Preferences
{
    public const string DefaultColor = "#E86C52";
    public const int MaxTransparency = 85;
    public const string ThemeDark = "dark";
    public const string ThemeLight = "light";

    public int? X { get; set; }
    public int? Y { get; set; }
    public bool Pinned { get; set; }
    public bool Compact { get; set; }
    public string ColorHex { get; set; } = DefaultColor;
    public int Transparency { get; set; }
    public string Language { get; set; } = "system";
    public string ThemeMode { get; set; } = ThemeDark;

    public bool IsDarkTheme => !string.Equals(ThemeMode, ThemeLight, StringComparison.OrdinalIgnoreCase);

    internal static string PathFor(string app) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), app, "settings.json");

    private static string FileName => PathFor("Wave");

    public static Preferences Load() => LoadFrom(FileName, PathFor("Volna"));

    internal static Preferences LoadFrom(string primaryPath, string? legacyPath = null)
    {
        try
        {
            bool migrate = !File.Exists(primaryPath) && !string.IsNullOrEmpty(legacyPath) && File.Exists(legacyPath);
            string source = migrate ? legacyPath! : primaryPath;
            if (!File.Exists(source))
                return new();
            var data = File.ReadAllText(source, Encoding.UTF8);
            var prefs = JsonSerializer.Deserialize<Preferences>(data) ?? new();
            prefs.Normalize();
            if (migrate)
                prefs.SaveTo(primaryPath);
            return prefs;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    internal void Normalize()
    {
        if (ColorHex == null || !Regex.IsMatch(ColorHex, @"\A#[0-9a-fA-F]{6}\z"))
            ColorHex = DefaultColor;
        else
            ColorHex = ColorHex.ToUpperInvariant();
        Transparency = Math.Clamp(Transparency, 0, MaxTransparency);
        Language = L.Normalize(Language);
        ThemeMode = NormalizeTheme(ThemeMode);
    }

    internal static string NormalizeTheme(string? mode) =>
        string.Equals(mode, ThemeLight, StringComparison.OrdinalIgnoreCase) ? ThemeLight : ThemeDark;

    public void Save() => SaveTo(FileName);

    internal void SaveTo(string targetPath)
    {
        try
        {
            Normalize();
            string? dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            string tempPath = $"{targetPath}.{Environment.ProcessId}.tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(this), new UTF8Encoding(false));
            File.Move(tempPath, targetPath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"Wave preferences: {ex.Message}");
        }
    }
}

internal static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Wave";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (key == null) return false;
            if (enabled)
            {
                string? exe = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exe)) return false;
                key.SetValue(ValueName, $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"Wave startup: {ex.Message}");
            return false;
        }
    }
}

internal static class Placement
{
    [StructLayout(LayoutKind.Sequential)] private struct Bounds { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    private const uint MoveOnly = 0x0001 | 0x0004 | 0x0010;

    public static void Beside(Window panel, Window owner)
    {
        var hwnd = new WindowInteropHelper(panel).Handle;
        var anchor = new WindowInteropHelper(owner).Handle;
        if (hwnd == IntPtr.Zero || anchor == IntPtr.Zero) return;
        if (!GetWindowRect(hwnd, out var r) || !GetWindowRect(anchor, out var widget)) return;
        var area = Forms.Screen.FromHandle(anchor).WorkingArea;
        int width = r.Right - r.Left, height = r.Bottom - r.Top;
        int gap = (int)Math.Round(6 * System.Windows.Media.VisualTreeHelper.GetDpi(owner).DpiScaleX);
        bool useLeft = widget.Left - area.Left >= width + gap || area.Right - widget.Right < widget.Left - area.Left;
        int x = useLeft ? widget.Left - width - gap : widget.Right + gap;
        SetWindowPos(hwnd, IntPtr.Zero,
            Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - width)),
            Math.Clamp(widget.Top, area.Top, Math.Max(area.Top, area.Bottom - height)), 0, 0, MoveOnly);
    }

    public static void Restore(Window window, Preferences pref)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return;
        int width = r.Right - r.Left;
        int height = Math.Max(60, r.Bottom - r.Top);
        var primary = Forms.Screen.PrimaryScreen?.WorkingArea ?? Forms.Screen.FromHandle(hwnd).WorkingArea;
        int x = pref.X ?? (primary.Right - width - 25);
        int y = pref.Y ?? (primary.Top + 35);
        var area = Forms.Screen.FromPoint(new System.Drawing.Point(x + 16, y + 16)).WorkingArea;
        SetWindowPos(hwnd, IntPtr.Zero,
            Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - width)),
            Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - height)), 0, 0, MoveOnly);
    }

    public static void Fit(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return;
        var area = Forms.Screen.FromHandle(hwnd).WorkingArea;
        int x = Math.Clamp(r.Left, area.Left, Math.Max(area.Left, area.Right - (r.Right - r.Left)));
        int y = Math.Clamp(r.Top, area.Top, Math.Max(area.Top, area.Bottom - (r.Bottom - r.Top)));
        if (x != r.Left || y != r.Top) SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, MoveOnly);
    }

    public static void Capture(Window window, Preferences pref)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var r))
        {
            pref.X = r.Left;
            pref.Y = r.Top;
        }
    }
}
