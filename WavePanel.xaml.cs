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
    private static readonly (string Name, string Hex)[] Palette =
    [
        ("Коралловый", DefaultColor), ("Янтарный", "#B07927"), ("Зелёный", "#368365"),
        ("Синий", "#426FB6"), ("Сиреневый", "#8963AC"), ("Графитовый", "#5B606C")
    ];

    private readonly Action<string, int> _changed;
    private string _colorHex;
    private int _transparency;

    public WavePanel(string colorHex, int transparency, Action<string,int> changed)
    {
        _colorHex = colorHex is { Length: 7 } && colorHex[0] == '#' && colorHex.Skip(1).All(Uri.IsHexDigit)
            ? colorHex.ToUpperInvariant() : DefaultColor;
        _transparency = Math.Clamp(transparency, 0, Preferences.MaxTransparency);
        _changed = changed;
        InitializeComponent();
        foreach (var color in Palette) AddSwatch(color.Name, color.Hex);
        PaintControls();
        var assembly = typeof(WavePanel).Assembly;
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        VersionText.Text = $"Версия {version.Split('+')[0]}";
        CompanyText.Text = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? "EmDiSoftware";
        ShowPage(false);
    }

    public void ShowPage(bool about)
    {
        Title = about ? "Wave — О программе" : "Wave — Оформление";
        AppearancePane.Visibility = about ? Visibility.Collapsed : Visibility.Visible;
        AboutPane.Visibility = about ? Visibility.Visible : Visibility.Collapsed;
        AppearanceTab.Background = about ? Brushes.Transparent : Brushes.White;
        AboutTab.Background = about ? Brushes.White : Brushes.Transparent;
        AutomationProperties.SetItemStatus(AppearanceTab, about ? "" : "Выбрано");
        AutomationProperties.SetItemStatus(AboutTab, about ? "Выбрано" : "");
    }

    private static SolidColorBrush BrushFrom(string hex) =>
        new((Color)ColorConverter.ConvertFromString(hex));

    private void AddSwatch(string name, string hex)
    {
        var dot = new Grid { Width = 25, Height = 25 };
        dot.Children.Add(new Ellipse { Fill = BrushFrom(hex) });
        dot.Children.Add(new Path {
            Data = Geometry.Parse("M6,13 L10,17 L19,8"), Stroke = Brushes.White,
            StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        });
        var button = new Button { Content = dot, Tag = hex, ToolTip = name, HorizontalContentAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(button,name);
        button.Click += (_, _) => SetAppearance(hex,_transparency);
        Swatches.Children.Add(button);
    }

    private void SetAppearance(string hex, int transparency)
    {
        if (hex == _colorHex && transparency == _transparency) return;
        _colorHex = hex;
        _transparency = transparency;
        PaintControls();
        _changed(hex,transparency);
    }

    private void PaintControls()
    {
        TransparencySlider.Value = _transparency;
        TransparencyValue.Text = $"{_transparency}%";
        ColorCode.Text = _colorHex;
        ColorName.Text = Palette.FirstOrDefault(c => c.Hex == _colorHex).Name ?? "Свой цвет";
        foreach (Button button in Swatches.Children)
        {
            bool selected = (string)button.Tag == _colorHex;
            ((Grid)button.Content).Children[1].Visibility = selected ? Visibility.Visible : Visibility.Hidden;
            AutomationProperties.SetItemStatus(button,selected ? "Выбрано" : "");
        }
    }

    private void ChooseCustom(object sender, RoutedEventArgs e)
    {
        using var picker = new Forms.ColorDialog {
            FullOpen = true, Color = System.Drawing.ColorTranslator.FromHtml(_colorHex)
        };
        if (picker.ShowDialog(new DialogOwner(new WindowInteropHelper(this).Handle)) == Forms.DialogResult.OK)
            SetAppearance($"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}",_transparency);
    }

    private sealed class DialogOwner(IntPtr handle) : Forms.IWin32Window
    {
        public IntPtr Handle => handle;
    }

    private void TransparencyChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (IsInitialized) SetAppearance(_colorHex,(int)Math.Round(e.NewValue));
    }

    private void ResetAppearance(object sender, RoutedEventArgs e) => SetAppearance(DefaultColor,0);
    private void OpenAppearance(object sender, RoutedEventArgs e) => ShowPage(false);
    private void OpenAbout(object sender, RoutedEventArgs e) => ShowPage(true);
    private void CloseClick(object sender, RoutedEventArgs e) => Close();

    private void OpenLink(object sender, RoutedEventArgs e)
    {
        string url = (string)((Button)sender).Tag;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"Не удалось открыть ссылку в браузере.\n{url}", "Wave",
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
