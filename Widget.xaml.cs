using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Wave;

public partial class Widget : Window
{
    private readonly Preferences _prefs = Preferences.Load();
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly DispatcherTimer _volumeDelay = new() { Interval = TimeSpan.FromMilliseconds(65) };
    private readonly DispatcherTimer _appearanceSave = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private WavePanel? _panel;
    private readonly CancellationTokenSource _life = new();
    private Forms.NotifyIcon? _tray;
    private AudioSnapshot? _audio;
    private BluetoothSnapshot? _bluetooth;
    private CancellationTokenSource? _scan;
    private IReadOnlyList<BluetoothAccessory> _discovered = [];
    private AudioOutput? Current => _audio?.Outputs.FirstOrDefault(x => x.IsDefault);
    private bool _btTab, _compact, _readingAudio, _readingBt, _syncVolume, _choosing, _search, _btAction, _closing;
    private bool _audioDirty, _audioFailed;
    private int _revision;
    private string? _volumeId;
    private int _targetVolume;
    private string? _audioKey, _btKey;
    private Point _miniDown;

    public Widget()
    {
        L.Use(_prefs.Language);
        InitializeComponent();
        ApplyWidgetColor(_prefs.ColorHex);
        Opacity = 1 - _prefs.Transparency / 100d;
        _appearanceSave.Tick += (_, _) => { _appearanceSave.Stop(); Save(); };
        _poll.Tick += async (_, _) => await RefreshVisible();
        _volumeDelay.Tick += (_, _) => FlushVolume();
        MiniOpen.PreviewMouseLeftButtonDown += (_, e) => _miniDown = e.GetPosition(MiniOpen);
        MiniOpen.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || !MiniOpen.IsMouseCaptured) return;
            Vector move = e.GetPosition(MiniOpen) - _miniDown;
            if (Math.Abs(move.X) + Math.Abs(move.Y) < 7) return;
            MiniOpen.ReleaseMouseCapture();
            MoveWidget();
        };
        Topmost = _prefs.Pinned;
        UpdateModes();
        SetCompact(_prefs.Compact);
        SourceInitialized += (_, _) => Placement.Restore(this, _prefs);
        LocationChanged += (_, _) => ConstrainHeight();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(ConstrainHeight);
        Loaded += async (_, _) =>
        {
            ConstrainHeight();
            CreateTray();
            await RefreshVisible();
            if (IsVisible && !_closing) _poll.Start();
        };
        SizeChanged += (_, _) =>
        {
            if (IsLoaded && IsVisible) Dispatcher.BeginInvoke(() => Placement.Fit(this), DispatcherPriority.Loaded);
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && IsLoaded) _poll.Start();
            else { _poll.Stop(); StopSearch(); }
        };
        Closing += (_, _) =>
        {
            _closing = true;
            _appearanceSave.Stop();
            FlushVolume();
            Save();
            _poll.Stop();
            _life.Cancel();
            StopSearch();
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.ContextMenuStrip?.Dispose();
                _tray.Icon?.Dispose();
                _tray.Dispose();
            }
        };
    }

    private void ConstrainHeight()
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || FullScroll == null) return;
        double height = Forms.Screen.FromHandle(hwnd).WorkingArea.Height / VisualTreeHelper.GetDpi(this).DpiScaleY;
        FullScroll.MaxHeight = Math.Max(100, height - Shell.Margin.Top - Shell.Margin.Bottom);
    }

    private void CreateTray()
    {
        if (_tray != null) return;
        _tray = new Forms.NotifyIcon {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone()
        };
        RefreshTrayLanguage();
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Reveal(); };
        _tray.Visible = true;
    }

    private void RefreshTrayLanguage()
    {
        if (_tray == null) return;
        var oldMenu = _tray.ContextMenuStrip;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(L.T("Открыть Wave", "Open Wave"), null, (_, _) => Reveal());
        menu.Items.Add(L.T("Оформление", "Appearance"), null, (_, _) => OpenPanel(false));
        menu.Items.Add(L.T("О программе", "About"), null, (_, _) => OpenPanel(true));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(L.T("Выход", "Exit"), null, (_, _) => Close());
        _tray.Text = L.T("Wave · Звук и Bluetooth", "Wave · Sound and Bluetooth");
        _tray.ContextMenuStrip = menu;
        oldMenu?.Dispose();
    }

    internal void RefreshWidgetLanguage()
    {
        _audioKey = _btKey = null;
        RefreshNoticeLanguage();
        RefreshTrayLanguage();
        if (_btTab) PaintAudio(); // MiniName always follows the audio output.
        UpdateModes();
    }

    public void Reveal()
    {
        Show();
        WindowState = WindowState.Normal;
        SetCompact(false);
        Placement.Fit(this);
        Activate();
        _ = RefreshVisible();
    }

    private void HeaderDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) MoveWidget();
    }

    private void MoveWidget()
    {
        if (Mouse.LeftButton != MouseButtonState.Pressed) return;
        DragMove();
        Placement.Fit(this);
        Save();
    }

    private void ToggleCompact(object sender, RoutedEventArgs e)
    {
        SetCompact(!_compact);
        Save();
        _ = RefreshVisible();
    }

    private void SetCompact(bool compact)
    {
        _compact = compact;
        if (compact) StopSearch();
        Full.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        FullScroll.Visibility = Full.Visibility;
        Mini.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        Width = compact ? 236 : 360;
        Shell.CornerRadius = new CornerRadius(compact ? 19 : 23);
    }

    private void Save()
    {
        _prefs.Compact = _compact;
        _prefs.Pinned = Topmost;
        Placement.Capture(this, _prefs);
        _prefs.Save();
    }

    private void OpenMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (Button)sender, Placement = PlacementMode.Bottom, FontFamily = FontFamily, FontSize = 13 };
        menu.Items.Add(Menu(L.T("Поверх окон", "Always on top"), () => { Topmost = !Topmost; Save(); }, Topmost));
        menu.Items.Add(Menu(L.T("Скрыть в трей", "Hide in system tray"), () => { _panel?.Close(); Save(); Hide(); }));
        menu.Items.Add(new Separator());
        menu.Items.Add(Menu(L.T("Оформление", "Appearance"), () => OpenPanel(false)));
        menu.Items.Add(Menu(L.T("О программе", "About"), () => OpenPanel(true)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Menu(L.T("Параметры Bluetooth", "Bluetooth settings"), () => LaunchSystem(true)));
        menu.Items.Add(Menu(L.T("Параметры звука", "Sound settings"), () => LaunchSystem(false)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Menu(L.T("Закрыть Wave", "Quit Wave"), Close));
        menu.IsOpen = true;
    }

    private void OpenPanel(bool about)
    {
        if (!IsVisible) Show();
        if (_panel == null)
        {
            var panel = new WavePanel(_prefs.ColorHex, _prefs.Transparency, ChangeAppearance, _prefs.Language, ChangeLanguage)
            {
                Owner = this, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual
            };
            _panel = panel;
            panel.SourceInitialized += (_, _) => Placement.Beside(panel, this);
            panel.SizeChanged += (_, _) => Dispatcher.BeginInvoke(() =>
            {
                if (panel.IsVisible) Placement.Beside(panel, this);
            }, DispatcherPriority.ContextIdle);
            panel.Closed += (_, _) => _panel = null;
        }
        var screen = Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        _panel.MaxHeight = screen.WorkingArea.Height / VisualTreeHelper.GetDpi(this).DpiScaleY;
        _panel.ShowPage(about);
        _panel.Show();
        Placement.Beside(_panel, this);
        _panel.Activate();
    }

    private void ChangeAppearance(string color, int transparency)
    {
        if (_prefs.ColorHex != color)
        {
            _prefs.ColorHex = color;
            ApplyWidgetColor(color);
        }
        _prefs.Transparency = Math.Clamp(transparency, 0, Preferences.MaxTransparency);
        Opacity = 1 - _prefs.Transparency / 100d;
        _appearanceSave.Stop();
        _appearanceSave.Start();
    }

    private void ChangeLanguage(string language)
    {
        _prefs.Language = L.Normalize(language);
        L.Use(_prefs.Language);
        RefreshWidgetLanguage();
        Save();
    }

    private static MenuItem Menu(string label, Action click, bool? check = null)
    {
        var item = new MenuItem { Header = label, IsCheckable = check.HasValue, IsChecked = check == true };
        item.Click += (_, _) => click();
        return item;
    }

    private async void ShowSound(object sender, RoutedEventArgs e)
    {
        if (!_btTab) return;
        StopSearch();
        _btTab = false;
        ClearNotice();
        UpdateModes();
        await ReadAudio();
    }

    private async void ShowBt(object sender, RoutedEventArgs e)
    {
        if (_btTab) return;
        _btTab = true;
        ClearNotice();
        UpdateModes();
        await ReadBluetooth();
    }

    private void UpdateModes()
    {
        SoundTab.Background = _btTab ? Brushes.Transparent : Brushes.White;
        BluetoothTab.Background = _btTab ? Brushes.White : Brushes.Transparent;
        string selected = L.T("Выбрано", "Selected");
        AutomationProperties.SetItemStatus(SoundTab, _btTab ? "" : selected);
        AutomationProperties.SetItemStatus(BluetoothTab, _btTab ? selected : "");
        SoundPane.Visibility = _btTab ? Visibility.Collapsed : Visibility.Visible;
        BtPane.Visibility = _btTab ? Visibility.Visible : Visibility.Collapsed;
        Artwork.Cool = _btTab;
        Artwork.InvalidateVisual();
        if (_btTab) PaintBluetooth(); else PaintAudio();
    }

    private Task RefreshVisible() => _btTab && !_compact ? ReadBluetooth() : ReadAudio();
    private async void RefreshClick(object sender, RoutedEventArgs e)
    {
        ClearNotice();
        if (_btTab && _search)
        {
            StopSearch();
            await StartSearch();
            return;
        }
        await RefreshVisible();
    }

    private async Task ReadAudio()
    {
        if (_closing || _choosing) return;
        if (_readingAudio) { _audioDirty = true; return; }
        _readingAudio = true;
        int revision = _revision;
        try
        {
            var snapshot = await Task.Run(AudioService.Read);
            if (revision == _revision && !_closing)
            {
                _audio = snapshot;
                _audioFailed = false;
                PaintAudio();
            }
        }
        catch (Exception ex)
        {
            if (!_btTab && !_closing)
            {
                _audio = null;
                _audioFailed = true;
                PaintAudio();
                Report("Не удалось прочитать устройства звука.", "Couldn’t load audio devices.", ex);
            }
        }
        finally { _readingAudio = false; }
        if (_audioDirty) { _audioDirty = false; await ReadAudio(); }
    }

    private void PaintAudio()
    {
        var current = Current;
        var name = current == null ? (_audio == null && !_audioFailed ? L.T("Загрузка…", "Loading…") : L.T("Нет выхода", "No output"), "") : AudioNames(current);
        var (headline, subtitle) = HeaderName(name);
        MiniName.Text = headline;
        MiniName.ToolTip = current?.DisplayName;
        if (_btTab) return;
        HeroIcon.Symbol = current?.Kind switch { "headphones" => "headphones", _ => "volume" };
        HeroCaption.Text = L.T("Вывод звука", "Audio output");
        HeroName.Text = headline;
        HeroName.ToolTip = current?.DisplayName;
        HeroSub.Text = subtitle;
        HeroSub.ToolTip = subtitle;
        HeroSub.Visibility = subtitle.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        VolumeSlider.IsEnabled = MuteButton.IsEnabled = current != null && !_choosing;
        if (!_volumeDelay.IsEnabled && !VolumeSlider.IsMouseCaptureWithin)
        {
            _syncVolume = true;
            VolumeSlider.Value = _audio?.Volume ?? 0;
            _syncVolume = false;
            VolumeLabel.Text = current == null ? "—" : $"{_audio!.Volume}%";
        }
        bool muted = _audio?.Muted == true;
        VolumeMark.Symbol = muted ? "mute" : "volume";
        string muteLabel = muted ? L.T("Включить звук", "Unmute") : L.T("Выключить звук", "Mute");
        MuteButton.ToolTip = muteLabel;
        AutomationProperties.SetName(MuteButton, muteLabel);
        var outputs = _audio?.Outputs ?? [];
        string key = string.Join("\n", outputs.Select(x => $"{x.Id}|{x.Name}|{x.Kind}|{x.IsDefault}")) + $"#{_audio == null}#{_audioFailed}";
        if (key == _audioKey) return;
        _audioKey = key;
        Refill(AudioRows, () =>
        {
            foreach (var output in outputs.OrderByDescending(x => x.IsDefault).ThenBy(x => x.Name))
            {
                var (title, detail) = AudioNames(output);
                var row = Row(title, detail, output.Kind, output.IsDefault ? "selected" : "switch", output.Id);
                row.ToolTip = output.IsDefault
                    ? output.DisplayName + " · " + L.T("Выбрано", "Selected")
                    : L.T($"Переключить на {output.DisplayName}", $"Switch to {output.DisplayName}");
                row.Click += async (_, _) => await ChooseOutput(output);
                AudioRows.Children.Add(row);
            }
            if (outputs.Count == 0) Empty(AudioRows, _audioFailed ? L.T("Обновите список устройств.", "Refresh the device list.") :
                _audio == null ? L.T("Чтение устройств…", "Loading devices…") : L.T("Подключите наушники или колонки.", "Connect headphones or speakers."));
        });
    }

    private static (string,string) HeaderName((string Title, string Detail) name)
    {
        int split = name.Title.IndexOf(" - ", StringComparison.Ordinal);
        if (split <= 0 || name.Title.Length < 20) return name;
        var details = new[] { name.Detail, name.Title[(split + 3)..] }.Where(x => x.Length > 0);
        return (name.Title[..split], string.Join(" · ", details));
    }

    private static (string,string) AudioNames(AudioOutput output)
    {
        int start = output.Name.IndexOf(" (", StringComparison.Ordinal);
        if (start > 0 && output.Name.EndsWith(')'))
        {
            string label = output.Name[..start], device = output.Name[(start + 2)..^1];
            if (output.Kind == "headphones" && !device.Contains("Audio", StringComparison.OrdinalIgnoreCase)) return (device, label);
            return (label, device);
        }
        return (output.DisplayName, output.Kind switch {
            "headphones" => L.T("Наушники", "Headphones"), "speaker" => L.T("Акустика", "Speakers"),
            "monitor" => L.T("Монитор", "Monitor"), _ => ""
        });
    }

    private async Task ChooseOutput(AudioOutput output)
    {
        if (_choosing || output.IsDefault) return;
        FlushVolume();
        _choosing = true;
        _revision++;
        AudioRows.IsEnabled = VolumeSlider.IsEnabled = MuteButton.IsEnabled = false;
        ClearNotice();
        try { await Task.Run(() => AudioService.Select(output.Id)); }
        catch (Exception ex) { if (!_btTab) Report("Не удалось переключить выход.", "Couldn’t switch audio output.", ex); }
        finally { _choosing = false; AudioRows.IsEnabled = true; }
        await ReadAudio();
    }

    private void VolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncVolume || _choosing || Current is not { } current) return;
        _revision++;
        _volumeId = current.Id;
        _targetVolume = (int)Math.Round(e.NewValue);
        VolumeLabel.Text = $"{_targetVolume}%";
        _volumeDelay.Stop();
        _volumeDelay.Start();
    }

    private void FlushVolume()
    {
        _volumeDelay.Stop();
        if (_volumeId is not string id) return;
        _volumeId = null;
        _revision++;
        try
        {
            AudioService.SetVolume(id, _targetVolume);
            if (_audio != null && Current?.Id == id) _audio = _audio with { Volume = _targetVolume };
        }
        catch (Exception ex) { Report("Не удалось изменить громкость.", "Couldn’t change the volume.", ex); _ = ReadAudio(); }
    }

    private async void MuteClick(object sender, RoutedEventArgs e)
    {
        if (Current is not { } current || _audio == null) return;
        FlushVolume();
        _revision++;
        try
        {
            AudioService.SetMute(current.Id, !_audio.Muted);
            _audio = _audio with { Muted = !_audio.Muted };
            PaintAudio();
        }
        catch (Exception ex) { Report("Не удалось изменить режим звука.", "Couldn’t change the mute setting.", ex); }
        await ReadAudio();
    }
}
