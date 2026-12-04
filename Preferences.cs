using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace Wave;

internal sealed class Preferences
{
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool Pinned { get; set; }
    public bool Compact { get; set; }
    public const string DefaultColor = "#C85F48";
    public const int MaxTransparency = 85;
    public string ColorHex { get; set; } = DefaultColor;
    public int Transparency { get; set; }
    public string Language { get; set; } = "system";
    private static string PathFor(string app) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), app, "settings.json");
    private static string FileName => PathFor("Wave");

    public static Preferences Load()
    {
        try
        {
            bool migrate = !File.Exists(FileName);
            var data = File.ReadAllText(migrate ? PathFor("Volna") : FileName);
            var prefs = JsonSerializer.Deserialize<Preferences>(data) ?? new();
            if (prefs.ColorHex == null || !Regex.IsMatch(prefs.ColorHex, @"\A#[0-9a-fA-F]{6}\z")) prefs.ColorHex = DefaultColor;
            prefs.Transparency = Math.Clamp(prefs.Transparency, 0, MaxTransparency);
            prefs.Language = L.Normalize(prefs.Language);
            if (migrate) prefs.Save();
            return prefs;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this));
            File.Move(FileName + ".tmp", FileName, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { System.Diagnostics.Trace.WriteLine($"Wave preferences: {ex.Message}"); }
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
        if (!GetWindowRect(hwnd, out var r) || !GetWindowRect(anchor, out var widget)) return;
        var area = Forms.Screen.FromHandle(anchor).WorkingArea;
        int width = r.Right - r.Left, height = r.Bottom - r.Top;
        int gap = (int)Math.Round(4 * System.Windows.Media.VisualTreeHelper.GetDpi(owner).DpiScaleX);
        bool useLeft = widget.Left - area.Left >= width + gap || area.Right - widget.Right < widget.Left - area.Left;
        int x = useLeft ? widget.Left - width - gap : widget.Right + gap;
        SetWindowPos(hwnd, IntPtr.Zero,
            Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - width)),
            Math.Clamp(widget.Top, area.Top, Math.Max(area.Top, area.Bottom - height)), 0, 0, MoveOnly);
    }

    public static void Restore(Window window, Preferences pref)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(hwnd, out var r)) return;
        var primary = Forms.Screen.PrimaryScreen?.WorkingArea ?? Forms.Screen.FromHandle(hwnd).WorkingArea;
        int x = pref.X ?? (primary.Right - (r.Right - r.Left) - 25);
        int y = pref.Y ?? (primary.Top + 35);
        var area = Forms.Screen.FromPoint(new System.Drawing.Point(x + 16, y + 16)).WorkingArea;
        SetWindowPos(hwnd, IntPtr.Zero, Math.Clamp(x,area.Left,Math.Max(area.Left,area.Right - (r.Right-r.Left))),
            Math.Clamp(y,area.Top,Math.Max(area.Top,area.Bottom-60)), 0,0,MoveOnly);
    }

    public static void Fit(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(hwnd, out var r)) return;
        var area = Forms.Screen.FromHandle(hwnd).WorkingArea;
        int x = Math.Clamp(r.Left,area.Left,Math.Max(area.Left,area.Right-(r.Right-r.Left)));
        int y = Math.Clamp(r.Top,area.Top,Math.Max(area.Top,area.Bottom-(r.Bottom-r.Top)));
        if (x != r.Left || y != r.Top) SetWindowPos(hwnd,IntPtr.Zero,x,y,0,0,MoveOnly);
    }

    public static void Capture(Window window, Preferences pref)
    {
        if (GetWindowRect(new WindowInteropHelper(window).Handle, out var r))
        { pref.X = r.Left; pref.Y = r.Top; }
    }
}
