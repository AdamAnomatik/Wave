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
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(12) };
    private readonly DispatcherTimer _volumeDelay = new() { Interval = TimeSpan.FromMilliseconds(45) };
    private readonly DispatcherTimer _appearanceSave = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly CancellationTokenSource _life = new();
    private readonly SemaphoreSlim _volumeWriteGate = new(1, 1);

    private AudioService.AudioMonitor? _audioMonitor;
    private WavePanel? _panel;
    private Forms.NotifyIcon? _tray;
    private AudioSnapshot? _audio;
    private BluetoothSnapshot? _bluetooth;
    private CancellationTokenSource? _scan;
    private IReadOnlyList<BluetoothAccessory> _discovered = [];
    private IReadOnlyDictionary<Guid, int>? _cachedBatteries;

    private AudioOutput? Current => _audio?.Outputs.FirstOrDefault(x => x.IsDefault);
    private bool _btTab, _compact, _readingAudio, _readingBt, _syncVolume, _choosing, _search, _btAction, _closing, _demoMode;
    private bool _audioDirty, _audioFailed;
    private int _revision;
    private string? _volumeId;
    private int _targetVolume;
    private string? _audioKey, _btKey;
    private Point _miniDown;

    internal bool IsClosing => _closing;

    public Widget()
    {
        L.Use(_prefs.Language);
        InitializeComponent();
        ApplyTheme(_prefs.ColorHex, _prefs.IsDarkTheme);
        Opacity = 1 - _prefs.Transparency / 100d;

        Dial.ValueChangedByUser += OnDialChanged;
        _appearanceSave.Tick += (_, _) => { _appearanceSave.Stop(); Save(); };
        _poll.Tick += async (_, _) => await SafeRun(RefreshVisible);
        _volumeDelay.Tick += (_, _) => _ = FlushVolumeAsync();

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
            if (_demoMode) return;
            ConstrainHeight();
            CreateTray();
            StartAudioMonitor();
            await SafeRun(RefreshVisible);
            if (IsVisible && !_closing) _poll.Start();
        };
        SizeChanged += (_, _) =>
        {
            if (!_demoMode && IsLoaded && IsVisible)
                Dispatcher.BeginInvoke(() => Placement.Fit(this), DispatcherPriority.Loaded);
        };
        IsVisibleChanged += (_, _) =>
        {
            if (_demoMode) return;
            if (IsVisible && IsLoaded) _poll.Start();
            else { _poll.Stop(); StopSearch(); }
        };
        Closing += (_, _) =>
        {
            _closing = true;
            _appearanceSave.Stop();
            FlushVolumeSyncForExit();
            if (!_demoMode) Save();
            _poll.Stop();
            _audioMonitor?.Dispose();
            _audioMonitor = null;
            _life.Cancel();
            StopSearch();
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.ContextMenuStrip?.Dispose();
                _tray.Icon?.Dispose();
                _tray.Dispose();
                _tray = null;
            }
            _life.Dispose();
            _volumeWriteGate.Dispose();
        };
    }

    /// <summary>
    /// Populates the live WPF visual tree with deterministic demo snapshots for automated smoke tests and screenshots.
    /// </summary>
    internal void LoadDemoState(
        AudioSnapshot audio,
        BluetoothSnapshot bluetooth,
        bool btTab,
        bool compact,
        bool isDark,
        string accentHex,
        string language)
    {
        _demoMode = true;
        _poll.Stop();
        _prefs.ThemeMode = isDark ? Preferences.ThemeDark : Preferences.ThemeLight;
        _prefs.ColorHex = accentHex;
        _prefs.Language = L.Normalize(language);
        L.Use(_prefs.Language);
        ApplyTheme(_prefs.ColorHex, isDark);
        Opacity = 1;
        _audio = audio;
        _bluetooth = bluetooth;
        _audioFailed = false;
        _btFailed = false;
        _btTab = btTab;
        _audioKey = _btKey = null;
        SetCompact(compact);
        UpdateModes();
        PaintAudio();
        if (btTab) PaintBluetooth();
    }

    private void StartAudioMonitor()
    {
        if (_audioMonitor != null) return;
        _audioMonitor = AudioService.TryCreateMonitor(
            onAudioChanged: () =>
            {
                if (_closing) return;
                Dispatcher.BeginInvoke(async () =>
                {
                    if (!_closing && !_choosing)
                        await SafeRun(ReadAudio);
                });
            },
            onVolumeChanged: (vol, muted) =>
            {
                if (_closing) return;
                Dispatcher.BeginInvoke(() =>
                {
                    if (_closing || _volumeDelay.IsEnabled || VolumeSlider.IsMouseCaptureWithin || _audio == null)
                        return;
                    if (_audio.Volume == vol && _audio.Muted == muted)
                        return;
                    _audio = _audio with { Volume = vol, Muted = muted };
                    PaintAudio();
                });
            });
    }

    private static async Task SafeRun(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Trace.WriteLine($"Wave async error: {ex}"); }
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
        _tray = new Forms.NotifyIcon
        {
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
        if (_btTab) PaintAudio();
        UpdateModes();
    }

    public void Reveal()
    {
        if (_closing) return;
        Show();
        WindowState = WindowState.Normal;
        SetCompact(false);
        Placement.Fit(this);
        Activate();
        _ = SafeRun(RefreshVisible);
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
        if (!_demoMode) Save();
        if (!_demoMode) _ = SafeRun(RefreshVisible);
    }

    private void SetCompact(bool compact)
    {
        _compact = compact;
        if (compact) StopSearch();
        Full.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        FullScroll.Visibility = Full.Visibility;
        Mini.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        Width = compact ? 274 : 364;
        Shell.CornerRadius = new CornerRadius(compact ? 17 : 22);
    }

    private void Save()
    {
        if (_demoMode) return;
        _prefs.Compact = _compact;
        _prefs.Pinned = Topmost;
        Placement.Capture(this, _prefs);
        _prefs.Save();
    }

    private void OpenMenu(object sender, RoutedEventArgs e)
    {
        bool autoStart = StartupService.IsEnabled();
        var menu = new ContextMenu
        {
            PlacementTarget = (Button)sender,
            Placement = PlacementMode.Bottom,
            FontFamily = FontFamily
        };
        menu.Items.Add(Menu(L.T("Поверх окон", "Always on top"), () => { Topmost = !Topmost; Save(); }, Topmost));
        menu.Items.Add(Menu(L.T("Запускать с Windows", "Launch with Windows"), () => StartupService.SetEnabled(!autoStart), autoStart));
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
            var panel = new WavePanel(
                _prefs.ColorHex,
                _prefs.Transparency,
                _prefs.IsDarkTheme,
                ChangeAppearance,
                _prefs.Language,
                ChangeLanguage)
            {
                Owner = this,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual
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

    private void ChangeAppearance(string color, int transparency, bool isDark)
    {
        bool themeChanged = _prefs.ColorHex != color || _prefs.IsDarkTheme != isDark;
        if (themeChanged)
        {
            _prefs.ColorHex = color;
            _prefs.ThemeMode = isDark ? Preferences.ThemeDark : Preferences.ThemeLight;
            ApplyTheme(color, isDark);
            _audioKey = _btKey = null;
            UpdateModes();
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
        if (!_demoMode) await SafeRun(ReadAudio);
    }

    private async void ShowBt(object sender, RoutedEventArgs e)
    {
        if (_btTab) return;
        _btTab = true;
        ClearNotice();
        UpdateModes();
        if (!_demoMode) await SafeRun(ReadBluetooth);
    }

    private void UpdateModes()
    {
        SoundTab.SetResourceReference(BackgroundProperty, _btTab ? "ControlSurface" : "TabActiveSurface");
        if (_btTab) SoundTab.Background = Brushes.Transparent;
        BluetoothTab.SetResourceReference(BackgroundProperty, _btTab ? "TabActiveSurface" : "ControlSurface");
        if (!_btTab) BluetoothTab.Background = Brushes.Transparent;

        SoundTabLabel.SetResourceReference(TextBlock.ForegroundProperty, _btTab ? "MutedInk" : "Ink");
        BtTabLabel.SetResourceReference(TextBlock.ForegroundProperty, _btTab ? "Ink" : "MutedInk");

        string selected = L.T("Выбрано", "Selected");
        AutomationProperties.SetItemStatus(SoundTab, _btTab ? "" : selected);
        AutomationProperties.SetItemStatus(BluetoothTab, _btTab ? selected : "");
        SoundPane.Visibility = _btTab ? Visibility.Collapsed : Visibility.Visible;
        BtPane.Visibility = _btTab ? Visibility.Visible : Visibility.Collapsed;
        if (_btTab) PaintBluetooth(); else PaintAudio();
    }

    private Task RefreshVisible() => _btTab && !_compact ? ReadBluetooth() : ReadAudio();

    private async void RefreshClick(object sender, RoutedEventArgs e)
    {
        ClearNotice();
        if (_demoMode) return;
        if (_btTab && _search)
        {
            StopSearch();
            await StartSearch();
            return;
        }
        await SafeRun(RefreshVisible);
    }

    private async Task ReadAudio()
    {
        if (_closing || _choosing || _demoMode) return;
        if (_readingAudio) { _audioDirty = true; return; }
        _readingAudio = true;
        int revision = _revision;
        try
        {
            var batteries = await BluetoothService.ReadBatteryLevelsAsync(_life.Token);
            _cachedBatteries = batteries;
            var snapshot = await Task.Run(() => AudioService.Read(batteries), _life.Token);
            if (revision == _revision && !_closing)
            {
                _audio = snapshot;
                _audioFailed = false;
                PaintAudio();
            }
        }
        catch (OperationCanceledException) when (_closing) { }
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
        if (_audioDirty && !_closing) { _audioDirty = false; await ReadAudio(); }
    }

    private void PaintAudio()
    {
        var current = Current;
        var name = current == null
            ? (_audio == null && !_audioFailed ? L.T("Загрузка…", "Loading…") : L.T("Нет выхода", "No output"), "")
            : AudioNames(current);
        var (headline, subtitle) = HeaderName(name);
        if (current?.BatteryPercent is int curBattery)
            subtitle = string.IsNullOrEmpty(subtitle) ? $"{curBattery}%" : $"{subtitle} · {curBattery}%";

        int vol = _audio?.Volume ?? 0;
        bool muted = _audio?.Muted == true;
        int effVol = muted ? 0 : vol;

        // Mini-mode bar sync
        MiniName.Text = headline;
        MiniName.ToolTip = current?.DisplayName;
        MiniMeta.Text = current == null ? "OUT · —" : (muted ? "OUT · MUTE" : $"OUT · {vol}%");
        MiniMuteMark.Symbol = muted ? "mute" : (current?.Kind ?? "volume");
        MiniMuteMark.SetResourceReference(Mark.InkProperty, muted ? "Danger" : "Accent");
        MiniMuteButton.SetResourceReference(BackgroundProperty, muted ? "DangerSoft" : "AccentSoft");
        MiniMuteButton.IsEnabled = current != null && !_choosing;
        MiniLevelFill.Width = Math.Round(36.0 * effVol / 100.0);

        if (_btTab) return;

        // Full Rotary Deck sync
        HeroCaption.Text = L.T("АКТИВНЫЙ ВЫХОД", "ACTIVE OUTPUT");
        HeroName.Text = headline;
        HeroName.ToolTip = current?.DisplayName;
        HeroSub.Text = subtitle;
        HeroSub.ToolTip = subtitle;
        HeroSub.Visibility = subtitle.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        bool canControl = current != null && !_choosing;
        VolumeSlider.IsEnabled = MuteButton.IsEnabled = Dial.IsEnabled = VolDownBtn.IsEnabled = VolUpBtn.IsEnabled = canControl;

        if (!_volumeDelay.IsEnabled && !VolumeSlider.IsMouseCaptureWithin)
        {
            _syncVolume = true;
            VolumeSlider.Value = vol;
            _syncVolume = false;
            UpdateDialVisual(vol, muted, current != null);
        }

        string muteLabel = muted ? L.T("Включить звук", "Unmute") : L.T("Выключить звук", "Mute");
        MuteButton.ToolTip = muteLabel;
        MiniMuteButton.ToolTip = muteLabel;
        AutomationProperties.SetName(MuteButton, muteLabel);
        AutomationProperties.SetName(MiniMuteButton, muteLabel);

        var outputs = _audio?.Outputs ?? [];
        OutputCountText.Text = outputs.Count > 0 ? $"· {outputs.Count}" : "";

        string key = string.Join("\n", outputs.Select(x => $"{x.Id}|{x.Name}|{x.Kind}|{x.IsDefault}|{x.BatteryPercent}"))
            + $"#{_audio == null}#{_audioFailed}#{L.IsEnglish}#{_prefs.IsDarkTheme}#{_prefs.ColorHex}";
        if (key == _audioKey) return;
        _audioKey = key;

        Refill(AudioRows, () =>
        {
            foreach (var output in outputs.OrderByDescending(x => x.IsDefault).ThenBy(x => x.Name))
            {
                var (title, detail) = AudioNames(output);
                var row = Row(title, detail, output.Kind, output.IsDefault ? "selected" : "switch", output.Id, output.BatteryPercent);
                row.ToolTip = output.IsDefault
                    ? output.DisplayName + " · " + L.T("Выбрано", "Selected")
                    : L.T($"Переключить на {output.DisplayName}", $"Switch to {output.DisplayName}");
                row.Click += async (_, _) => await SafeRun(() => ChooseOutput(output));
                AudioRows.Children.Add(row);
            }
            if (outputs.Count == 0)
            {
                Empty(AudioRows, _audioFailed
                    ? L.T("Обновите список устройств.", "Refresh the device list.")
                    : _audio == null
                        ? L.T("Чтение устройств…", "Loading devices…")
                        : L.T("Подключите наушники или колонки.", "Connect headphones or speakers."));
            }
        });
    }

    private void UpdateDialVisual(int volume, bool muted, bool hasDevice)
    {
        Dial.Value = hasDevice ? volume : 0;
        Dial.IsMuted = muted || !hasDevice;
        DialValueText.Text = !hasDevice ? "—" : (muted ? "MUTE" : volume.ToString());
        DialValueText.FontSize = muted ? 17 : 23;
        DialValueText.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Danger" : "Ink");
        DialUnitText.Text = !hasDevice
            ? "NO OUT"
            : (muted ? L.T("НАЖМИТЕ", "TAP UNMUTE") : "% VOL");
        DialUnitText.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Danger" : "MutedInk");
    }

    internal static (string Title, string Detail) HeaderName((string Title, string Detail) name)
    {
        int split = name.Title.IndexOf(" - ", StringComparison.Ordinal);
        if (split <= 0 || name.Title.Length < 20) return name;
        var details = new[] { name.Detail, name.Title[(split + 3)..] }.Where(x => x.Length > 0);
        return (name.Title[..split], string.Join(" · ", details));
    }

    internal static (string Title, string Detail) AudioNames(AudioOutput output)
    {
        int start = output.Name.IndexOf(" (", StringComparison.Ordinal);
        if (start > 0 && output.Name.EndsWith(')'))
        {
            string label = output.Name[..start], device = output.Name[(start + 2)..^1];
            if (output.Kind == "headphones" && !device.Contains("Audio", StringComparison.OrdinalIgnoreCase))
                return (device, label);
            return (label, device);
        }
        return (output.DisplayName, output.Kind switch
        {
            "headphones" => L.T("Наушники", "Headphones"),
            "speaker" => L.T("Акустика", "Speakers"),
            "monitor" => L.T("Монитор", "Monitor"),
            _ => ""
        });
    }

    private async Task ChooseOutput(AudioOutput output)
    {
        if (_choosing || output.IsDefault) return;
        if (_demoMode)
        {
            if (_audio != null)
            {
                var updated = _audio.Outputs.Select(o => o with { IsDefault = o.Id == output.Id }).ToArray();
                _audio = _audio with { Outputs = updated };
                _audioKey = null;
                PaintAudio();
            }
            return;
        }
        await FlushVolumeAsync();
        _choosing = true;
        _revision++;
        AudioRows.IsEnabled = VolumeSlider.IsEnabled = MuteButton.IsEnabled = Dial.IsEnabled = VolDownBtn.IsEnabled = VolUpBtn.IsEnabled = false;
        ClearNotice();
        try
        {
            await Task.Run(() => AudioService.Select(output.Id), _life.Token);
            _audioMonitor?.RebindDefaultVolume();
        }
        catch (OperationCanceledException) when (_closing) { return; }
        catch (Exception ex)
        {
            if (!_btTab && !_closing) Report("Не удалось переключить выход.", "Couldn’t switch audio output.", ex);
        }
        finally
        {
            _choosing = false;
            AudioRows.IsEnabled = true;
        }
        await ReadAudio();
    }

    private void OnDialChanged(int nextValue) => QueueVolumeChange(nextValue);

    private void StepVolumeDown(object sender, RoutedEventArgs e)
    {
        if (_audio == null || Current == null) return;
        QueueVolumeChange(Math.Clamp(_audio.Volume - 10, 0, 100));
    }

    private void StepVolumeUp(object sender, RoutedEventArgs e)
    {
        if (_audio == null || Current == null) return;
        QueueVolumeChange(Math.Clamp(_audio.Volume + 10, 0, 100));
    }

    private void VolumeWheel(object sender, MouseWheelEventArgs e)
    {
        if (_audio == null || Current == null || _choosing) return;
        int delta = e.Delta > 0 ? 5 : -5;
        QueueVolumeChange(Math.Clamp(_audio.Volume + delta, 0, 100));
        e.Handled = true;
    }

    private void VolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncVolume || _choosing || Current is null) return;
        QueueVolumeChange((int)Math.Round(e.NewValue));
    }

    private void QueueVolumeChange(int value)
    {
        if (Current is not { } current || _audio == null) return;
        int clamped = Math.Clamp(value, 0, 100);
        bool shouldUnmute = _audio.Muted && clamped > 0;

        _revision++;
        _volumeId = current.Id;
        _targetVolume = clamped;
        _audio = _audio with { Volume = clamped, Muted = shouldUnmute ? false : _audio.Muted };

        _syncVolume = true;
        VolumeSlider.Value = clamped;
        _syncVolume = false;
        UpdateDialVisual(clamped, _audio.Muted, true);
        MiniMeta.Text = _audio.Muted ? "OUT · MUTE" : $"OUT · {clamped}%";
        MiniLevelFill.Width = Math.Round(36.0 * (_audio.Muted ? 0 : clamped) / 100.0);

        if (_demoMode) return;
        if (shouldUnmute)
            _ = SetMuteBackgroundAsync(current.Id, false);

        _volumeDelay.Stop();
        _volumeDelay.Start();
    }

    private async Task FlushVolumeAsync()
    {
        _volumeDelay.Stop();
        if (_demoMode || _closing || _volumeId is not string id) return;
        int target = _targetVolume;
        _volumeId = null;
        _revision++;

        try
        {
            await _volumeWriteGate.WaitAsync(_life.Token);
            try
            {
                await Task.Run(() => AudioService.SetVolume(id, target), _life.Token);
            }
            finally
            {
                if (!_closing) _volumeWriteGate.Release();
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            if (!_closing)
            {
                Report("Не удалось изменить громкость.", "Couldn’t change the volume.", ex);
                _ = SafeRun(ReadAudio);
            }
        }
    }

    private void FlushVolumeSyncForExit()
    {
        _volumeDelay.Stop();
        if (_demoMode || _volumeId is not string id) return;
        int target = _targetVolume;
        _volumeId = null;
        try { AudioService.SetVolume(id, target); } catch { }
    }

    private async Task SetMuteBackgroundAsync(string id, bool muted)
    {
        try
        {
            await _volumeWriteGate.WaitAsync(_life.Token);
            try
            {
                await Task.Run(() => AudioService.SetMute(id, muted), _life.Token);
            }
            finally
            {
                if (!_closing) _volumeWriteGate.Release();
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            if (!_closing) Report("Не удалось изменить режим звука.", "Couldn’t change the mute setting.", ex);
        }
    }

    private async void MuteClick(object sender, RoutedEventArgs e)
    {
        if (Current is not { } current || _audio == null) return;
        bool nextMuted = !_audio.Muted;
        _audio = _audio with { Muted = nextMuted };
        PaintAudio();

        if (_demoMode) return;
        await FlushVolumeAsync();
        _revision++;
        await SetMuteBackgroundAsync(current.Id, nextMuted);
        await SafeRun(ReadAudio);
    }
}
