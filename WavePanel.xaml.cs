using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

namespace Wave;

internal partial class WavePanel : Window
{
    private const string DefaultColor = Preferences.DefaultColor;
    private static readonly (string Ru, string En, string Hex)[] Palette =
    [
        ("Коралловый", "Coral", DefaultColor),
        ("Янтарный", "Amber", "#F59E0B"),
        ("Изумрудный", "Emerald", "#34D399"),
        ("Неон-синий", "Sky", "#38BDF8"),
        ("Сиреневый", "Violet", "#A78BFA"),
        ("Графитовый", "Slate", "#8B95A5")
    ];

    private readonly Action<string, int, bool> _changed;
    private readonly Action<string> _changeLanguage;
    private readonly string _version;
    private bool _ready;
    private string _colorHex;
    private int _transparency;
    private bool _isDark;

    public WavePanel(
        string colorHex,
        int transparency,
        bool isDark,
        Action<string, int, bool> changed,
        string language,
        Action<string> changeLanguage)
    {
        _colorHex = colorHex is { Length: 7 } && colorHex[0] == '#' && colorHex.Skip(1).All(Uri.IsHexDigit)
            ? colorHex.ToUpperInvariant() : DefaultColor;
        _transparency = Math.Clamp(transparency, 0, Preferences.MaxTransparency);
        _isDark = isDark;
        _changed = changed;
        _changeLanguage = changeLanguage;
        InitializeComponent();
        LanguageChoice.SelectedValue = language;
        StartupToggle.IsChecked = StartupService.IsEnabled();
        foreach (var color in Palette) AddSwatch(color.Hex);
        var assembly = typeof(WavePanel).Assembly;
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3) ?? "1.3.0";
        _version = version.Split('+')[0];
        CompanyText.Text = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? "EmDiSoftware";
        _ready = true;
        PaintControls();
        ShowPage(false);
    }

    public void ShowPage(bool about)
    {
        Title = "Wave — " + (about ? L.T("О программе", "About") : L.T("Оформление", "Appearance"));
        VersionText.Text = $"{L.T("Версия", "Version")} {_version}";
        AppearancePane.Visibility = about ? Visibility.Collapsed : Visibility.Visible;
        AboutPane.Visibility = about ? Visibility.Visible : Visibility.Collapsed;

        AppearanceTab.SetResourceReference(BackgroundProperty, about ? "ControlSurface" : "TabActiveSurface");
        if (about) AppearanceTab.Background = Brushes.Transparent;
        AboutTab.SetResourceReference(BackgroundProperty, about ? "TabActiveSurface" : "ControlSurface");
        if (!about) AboutTab.Background = Brushes.Transparent;

        AutomationProperties.SetItemStatus(AppearanceTab, about ? "" : L.T("Выбрано", "Selected"));
        AutomationProperties.SetItemStatus(AboutTab, about ? L.T("Выбрано", "Selected") : "");
    }

    private void LanguageChosen(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || LanguageChoice.SelectedValue is not string value) return;
        _changeLanguage(value);
        PaintControls();
        ShowPage(AboutPane.Visibility == Visibility.Visible);
    }

    private void StartupToggled(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        bool desired = StartupToggle.IsChecked == true;
        if (!StartupService.SetEnabled(desired))
            StartupToggle.IsChecked = !desired;
    }

    private static SolidColorBrush BrushFrom(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private void AddSwatch(string hex)
    {
        var dot = new Grid { Width = 24, Height = 24 };
        dot.Children.Add(new Ellipse { Fill = BrushFrom(hex) });
        dot.Children.Add(new Path
        {
            Data = Geometry.Parse("M6,12.5 L10,16.5 L18.5,8"),
            Stroke = Brushes.White,
            StrokeThickness = 2.1,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        });
        var button = new Button { Content = dot, Tag = hex, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) => SetAppearance(hex, _transparency, _isDark);
        Swatches.Children.Add(button);
    }

    private void SetAppearance(string hex, int transparency, bool isDark)
    {
        if (hex == _colorHex && transparency == _transparency && isDark == _isDark) return;
        _colorHex = hex;
        _transparency = transparency;
        _isDark = isDark;
        PaintControls();
        _changed(hex, transparency, isDark);
    }

    private void PaintControls()
    {
        DarkThemeBtn.SetResourceReference(BackgroundProperty, _isDark ? "TabActiveSurface" : "ControlSurface");
        if (!_isDark) DarkThemeBtn.Background = Brushes.Transparent;
        LightThemeBtn.SetResourceReference(BackgroundProperty, _isDark ? "ControlSurface" : "TabActiveSurface");
        if (_isDark) LightThemeBtn.Background = Brushes.Transparent;
        DarkThemeLabel.SetResourceReference(TextBlock.ForegroundProperty, _isDark ? "Ink" : "MutedInk");
        LightThemeLabel.SetResourceReference(TextBlock.ForegroundProperty, _isDark ? "MutedInk" : "Ink");

        TransparencySlider.Value = _transparency;
        TransparencyValue.Text = $"{_transparency}%";
        ColorCode.Text = _colorHex;
        ColorName.Text = L.T("Свой цвет", "Custom");
        for (int i = 0; i < Palette.Length; i++)
        {
            var button = (Button)Swatches.Children[i];
            var color = Palette[i];
            string name = L.T(color.Ru, color.En);
            button.ToolTip = name;
            AutomationProperties.SetName(button, name);
            bool selected = color.Hex.Equals(_colorHex, StringComparison.OrdinalIgnoreCase);
            if (selected) ColorName.Text = name;
            ((Grid)button.Content).Children[1].Visibility = selected ? Visibility.Visible : Visibility.Hidden;
            AutomationProperties.SetItemStatus(button, selected ? L.T("Выбрано", "Selected") : "");
        }
    }

    private void ChooseDarkTheme(object sender, RoutedEventArgs e) => SetAppearance(_colorHex, _transparency, true);
    private void ChooseLightTheme(object sender, RoutedEventArgs e) => SetAppearance(_colorHex, _transparency, false);

    private void ChooseCustom(object sender, RoutedEventArgs e)
    {
        using var picker = new Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.ColorTranslator.FromHtml(_colorHex)
        };
        if (picker.ShowDialog(new DialogOwner(new WindowInteropHelper(this).Handle)) == Forms.DialogResult.OK)
            SetAppearance($"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}", _transparency, _isDark);
    }

    private sealed class DialogOwner(IntPtr handle) : Forms.IWin32Window
    {
        public IntPtr Handle => handle;
    }

    private void TransparencyChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_ready) SetAppearance(_colorHex, (int)Math.Round(e.NewValue), _isDark);
    }

    private void ResetAppearance(object sender, RoutedEventArgs e) => SetAppearance(DefaultColor, 0, true);
    private void OpenAppearance(object sender, RoutedEventArgs e) => ShowPage(false);
    private void OpenAbout(object sender, RoutedEventArgs e) => ShowPage(true);
    private void CloseClick(object sender, RoutedEventArgs e) => Close();

    private void OpenLink(object sender, RoutedEventArgs e)
    {
        string url = (string)((Button)sender).Tag;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, L.T("Не удалось открыть ссылку в браузере.", "Couldn’t open the link in your browser.") + "\n" + url, "Wave",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }

    private void HeaderDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
