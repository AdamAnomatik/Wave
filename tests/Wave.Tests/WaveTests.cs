using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Xunit;

namespace Wave.Tests;

public sealed class WaveTests
{
    [Theory]
    [InlineData("#E86C52", true)]
    [InlineData("#F59E0B", true)]
    [InlineData("#34D399", true)]
    [InlineData("#38BDF8", true)]
    [InlineData("#A78BFA", true)]
    [InlineData("#202020", true)]
    [InlineData("#E86C52", false)]
    [InlineData("#F59E0B", false)]
    [InlineData("#34D399", false)]
    [InlineData("#38BDF8", false)]
    [InlineData("#FFFF66", false)]
    public void WidgetTheme_EnsuresReadableAccentContrast(string hex, bool isDark)
    {
        var resources = new ResourceDictionary();
        WidgetTheme.Apply(resources, hex, isDark);

        var accent = Assert.IsType<SolidColorBrush>(resources["Accent"]);
        var card = Assert.IsType<SolidColorBrush>(resources["CardSurface"]);
        var ink = Assert.IsType<SolidColorBrush>(resources["Ink"]);

        Assert.True(accent.IsFrozen);
        Assert.True(card.IsFrozen);
        Assert.True(WidgetTheme.ContrastRatio(accent.Color, card.Color) >= 4.4);
        Assert.True(WidgetTheme.ContrastRatio(ink.Color, card.Color) >= 10.0);
    }

    [Fact]
    public void Preferences_RoundTripAndValidation_WorksCorrectly()
    {
        string dir = Path.Combine(Path.GetTempPath(), "WaveTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "settings.json");
            var original = new Preferences
            {
                X = 120,
                Y = 240,
                Pinned = true,
                Compact = true,
                ColorHex = "#38bdf8",
                Transparency = 120,
                Language = "en",
                ThemeMode = "light"
            };
            original.SaveTo(file);

            var loaded = Preferences.LoadFrom(file);
            Assert.Equal(120, loaded.X);
            Assert.Equal(240, loaded.Y);
            Assert.True(loaded.Pinned);
            Assert.True(loaded.Compact);
            Assert.Equal("#38BDF8", loaded.ColorHex);
            Assert.Equal(Preferences.MaxTransparency, loaded.Transparency);
            Assert.Equal("en", loaded.Language);
            Assert.Equal(Preferences.ThemeLight, loaded.ThemeMode);
            Assert.False(loaded.IsDarkTheme);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Preferences_InvalidValues_FallBackToSafeDefaults()
    {
        var prefs = new Preferences
        {
            ColorHex = "not-a-color",
            Transparency = -25,
            Language = "de",
            ThemeMode = "sepia"
        };
        prefs.Normalize();

        Assert.Equal(Preferences.DefaultColor, prefs.ColorHex);
        Assert.Equal(0, prefs.Transparency);
        Assert.Equal("system", prefs.Language);
        Assert.Equal(Preferences.ThemeDark, prefs.ThemeMode);
        Assert.True(prefs.IsDarkTheme);
    }

    [Theory]
    [InlineData(0, 135.0)]
    [InlineData(50, 270.0)]
    [InlineData(100, 405.0)]
    [InlineData(-10, 135.0)]
    [InlineData(150, 405.0)]
    public void RotaryDial_ValueToAngle_MapsAndClampsAccurately(int value, double expectedDeg)
    {
        Assert.Equal(expectedDeg, RotaryDial.ValueToAngle(value), precision: 3);
    }

    [Fact]
    public void RotaryDial_PointToValue_MapsCardinalPointsCorrectly()
    {
        var center = new Point(74, 74);
        // Top (270 deg) -> 50%
        Assert.Equal(50, RotaryDial.PointToValue(new Point(74, 14), center));
        // Left (180 deg) -> ~17%
        Assert.InRange(RotaryDial.PointToValue(new Point(14, 74), center), 16, 18);
        // Right (0 deg) -> ~83%
        Assert.InRange(RotaryDial.PointToValue(new Point(134, 74), center), 82, 84);
        // Bottom-left dead zone -> 0%
        Assert.Equal(0, RotaryDial.PointToValue(new Point(60, 130), center));
        // Bottom-right dead zone -> 100%
        Assert.Equal(100, RotaryDial.PointToValue(new Point(88, 130), center));
    }

    [Fact]
    public void AudioNames_FormatsHeadphonesAndSpeakersCleanly()
    {
        L.Use("ru");
        var hp = new AudioOutput("1", "Наушники (AirPods Pro)", "headphones", true);
        var (title, detail) = Widget.AudioNames(hp);
        Assert.Equal("AirPods Pro", title);
        Assert.Equal("Наушники", detail);

        var spk = new AudioOutput("2", "Audioengine A2+", "speaker", false);
        var (st, sd) = Widget.AudioNames(spk);
        Assert.Equal("Audioengine A2+", st);
        Assert.Equal("Акустика", sd);
    }

    [Fact]
    public void WpfSmoke_WidgetAndPanelRenderInDarkLightAndMiniModes()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current == null)
                {
                    var app = new App();
                    app.InitializeComponent();
                }

                var audio = new AudioSnapshot(
                [
                    new AudioOutput("out-1", "AirPods Pro", "headphones", true, null, 84),
                    new AudioOutput("out-2", "Audioengine A2+", "speaker", false),
                    new AudioOutput("out-3", "Studio Display", "monitor", false)
                ], 64, false);

                var bt = new BluetoothSnapshot(BluetoothRadioStatus.On,
                [
                    new BluetoothAccessory("bt-1", "AirPods Pro", "headphones", true, true, null, 84),
                    new BluetoothAccessory("bt-2", "MX Master 3S", "mouse", true, true, null, 62),
                    new BluetoothAccessory("bt-3", "JBL Flip 6", "speaker", true, false, null, null)
                ]);

                var widget = new Widget();
                widget.LoadDemoState(audio, bt, btTab: false, compact: false, isDark: true, accentHex: "#E86C52", language: "ru");
                widget.Measure(new Size(400, 700));
                widget.Arrange(new Rect(0, 0, 364, widget.DesiredSize.Height));
                widget.UpdateLayout();

                Assert.Equal("64", widget.DialValueText.Text);
                Assert.Equal("AirPods Pro", widget.HeroName.Text);

                // Switch to Bluetooth tab + Light theme
                widget.LoadDemoState(audio, bt, btTab: true, compact: false, isDark: false, accentHex: "#38BDF8", language: "en");
                widget.UpdateLayout();
                Assert.Equal("Bluetooth is on", widget.BtHeroTitle.Text);
                Assert.Equal("2 CONNECTED", widget.BtHeroSub.Text);

                // Switch to Mini mode
                widget.LoadDemoState(audio, bt, btTab: false, compact: true, isDark: true, accentHex: "#E86C52", language: "ru");
                widget.UpdateLayout();
                Assert.Equal(Visibility.Visible, widget.Mini.Visibility);
                Assert.Equal("OUT · 64%", widget.MiniMeta.Text);

                // Render WavePanel in Dark & Light
                var panel = new WavePanel("#E86C52", 0, true, (_, _, _) => { }, "ru", _ => { });
                panel.Measure(new Size(360, 700));
                panel.Arrange(new Rect(0, 0, 332, panel.DesiredSize.Height));
                panel.UpdateLayout();
                panel.ShowPage(true);
                panel.UpdateLayout();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
    }
}
