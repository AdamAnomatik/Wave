using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Wave;

public partial class Widget
{
    private bool _btFailed;
    private bool _syncBtToggle;

    private async Task ReadBluetooth()
    {
        if (_closing || _readingBt || _demoMode) return;
        _readingBt = true;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            _bluetooth = await BluetoothService.ReadAsync(limit.Token);
            _btFailed = false;
        }
        catch (OperationCanceledException) when (_closing) { return; }
        catch (Exception ex)
        {
            _btFailed = true;
            _bluetooth = null;
            if (_btTab) Report("Не удалось получить состояние Bluetooth.", "Couldn’t check Bluetooth status.", ex);
        }
        finally { _readingBt = false; }
        if (_btTab && !_closing) PaintBluetooth();
    }

    private void PaintBluetooth()
    {
        if (!_btTab) return;
        var radio = _bluetooth?.Radio;
        bool off = radio is BluetoothRadioStatus.Off or BluetoothRadioStatus.Unavailable;
        bool radioOn = radio == BluetoothRadioStatus.On;
        var paired = _bluetooth?.Devices ?? [];
        int connected = paired.Count(x => x.IsConnected);

        BtHeroIcon.SetResourceReference(Mark.InkProperty, radioOn ? "Accent" : "MutedInk");
        BtHeroBadge.SetResourceReference(Border.BackgroundProperty, radioOn ? "AccentSoft" : "ControlSurface");

        BtHeroTitle.Text = radio switch
        {
            BluetoothRadioStatus.On => L.T("Bluetooth активен", "Bluetooth is on"),
            BluetoothRadioStatus.Off => L.T("Bluetooth выключен", "Bluetooth is off"),
            BluetoothRadioStatus.Unavailable => L.T("Нет адаптера", "No adapter"),
            BluetoothRadioStatus.Unknown => L.T("Устройства Bluetooth", "Bluetooth devices"),
            _ => _btFailed ? L.T("Недоступен", "Unavailable") : L.T("Загрузка…", "Loading…")
        };

        BtHeroSub.Text = radio switch
        {
            BluetoothRadioStatus.Off => L.T("АДАПТЕР ОТКЛЮЧЁН", "ADAPTER DISABLED"),
            BluetoothRadioStatus.Unavailable => L.T("ПОДКЛЮЧИТЕ АДАПТЕР", "PLUG IN ADAPTER"),
            null => "",
            _ when connected == 0 => L.T("НЕТ ПОДКЛЮЧЕНИЙ", "NO ACTIVE DEVICES"),
            _ => L.T($"ПОДКЛЮЧЕНО: {connected}", connected == 1 ? "1 CONNECTED" : $"{connected} CONNECTED")
        };

        _syncBtToggle = true;
        BtRadioToggle.IsChecked = radioOn;
        BtRadioToggle.IsEnabled = !_btAction && radio is BluetoothRadioStatus.On or BluetoothRadioStatus.Off;
        BtRadioToggle.Visibility = radio == BluetoothRadioStatus.Unavailable ? Visibility.Collapsed : Visibility.Visible;
        _syncBtToggle = false;

        BtListTitle.Text = _search
            ? (_scan == null ? L.T("НАЙДЕННЫЕ УСТРОЙСТВА", "NEARBY DEVICES") : L.T("ИДЁТ ПОИСК…", "SCANNING…"))
            : L.T("МОИ УСТРОЙСТВА", "MY DEVICES");

        RefreshBt.Visibility = _scan != null ? Visibility.Collapsed : Visibility.Visible;
        RefreshBt.IsEnabled = !_btAction;
        string refreshLabel = _search ? L.T("Повторить поиск", "Scan again") : L.T("Обновить список", "Refresh devices");
        RefreshBt.ToolTip = refreshLabel;
        AutomationProperties.SetName(RefreshBt, refreshLabel);

        FindIcon.Symbol = _search ? "up" : off ? "bluetooth" : "plus";
        FindLabel.Text = _search
            ? L.T("К моим устройствам", "Back to my devices")
            : off
                ? L.T("Параметры Bluetooth", "Bluetooth settings")
                : L.T("Найти новое устройство", "Add a device");
        AutomationProperties.SetName(FindButton, FindLabel.Text);
        FindButton.IsEnabled = !_btAction;
        BtRows.IsEnabled = !_btAction;

        var devices = _search ? _discovered : paired;
        string key = string.Join("\n", devices.Select(x => $"{x.Id}|{x.Name}|{x.Kind}|{x.IsConnected}|{x.IsPaired}|{x.BatteryPercent}"))
            + $"#{_search}#{_scan != null}#{radio}#{_btFailed}#{L.IsEnglish}#{_prefs.IsDarkTheme}#{_prefs.ColorHex}";
        if (_btKey == key) return;
        _btKey = key;

        Refill(BtRows, () =>
        {
            foreach (var device in devices.OrderByDescending(x => x.IsConnected).ThenBy(x => x.DisplayName))
            {
                string detail = device.IsConnected
                    ? L.T("Подключено", "Connected")
                    : device.IsPaired
                        ? L.T("Сопряжено · нажмите для подключения", "Paired · click to connect")
                        : L.T("Доступно для сопряжения", "Ready to pair");
                string name = device.DisplayName;
                var row = Row(name, detail, device.Kind, device.IsConnected ? "connected" : "connect", device.Id, device.IsConnected ? device.BatteryPercent : null);
                row.ToolTip = device.IsConnected
                    ? $"{name} · {detail}"
                    : device.IsPaired
                        ? L.T($"Подключить {name}", $"Connect to {name}")
                        : L.T($"Создать пару с {name}", $"Pair with {name}");
                row.Click += async (_, _) => await SafeRun(() => ConnectDevice(device));
                BtRows.Children.Add(row);
            }
            if (devices.Count == 0)
            {
                Empty(BtRows, _search
                    ? (_scan == null
                        ? L.T("Устройств поблизости не найдено. Включите режим сопряжения и повторите поиск.", "No devices found nearby. Turn on pairing mode and scan again.")
                        : L.T("Включите режим сопряжения на аксессуаре.", "Put your accessory in pairing mode."))
                    : (_btFailed
                        ? L.T("Обновите список устройств.", "Refresh the device list.")
                        : _bluetooth == null
                            ? L.T("Чтение устройств…", "Loading devices…")
                            : L.T("Сохранённых устройств пока нет.", "No paired devices yet.")));
            }
        });
    }

    private async void BtRadioToggleClick(object sender, RoutedEventArgs e)
    {
        if (_syncBtToggle || _btAction) return;
        bool wantOn = BtRadioToggle.IsChecked == true;
        if (_demoMode)
        {
            if (_bluetooth != null)
            {
                _bluetooth = _bluetooth with { Radio = wantOn ? BluetoothRadioStatus.On : BluetoothRadioStatus.Off };
                _btKey = null;
                PaintBluetooth();
            }
            return;
        }
        _btAction = true;
        StopSearch();
        PaintBluetooth();
        Tell(() => wantOn ? L.T("Включение Bluetooth…", "Turning Bluetooth on…") : L.T("Выключение Bluetooth…", "Turning Bluetooth off…"));
        try
        {
            var result = await BluetoothService.SetRadioAsync(wantOn, _life.Token);
            if (_closing) return;
            if (_btTab) Tell(() => result.Message, result.OpenSettings);
            await Task.Delay(350, _life.Token);
            await ReadBluetooth();
        }
        catch (OperationCanceledException) when (_closing) { }
        catch (Exception ex)
        {
            if (_btTab && !_closing) Report("Не удалось переключить Bluetooth.", "Couldn’t switch Bluetooth.", ex);
        }
        finally
        {
            _btAction = false;
            if (_btTab && !_closing) PaintBluetooth();
        }
    }

    private async void SearchClick(object sender, RoutedEventArgs e)
    {
        if (_demoMode) return;
        if (_search) { StopSearch(); ClearNotice(); PaintBluetooth(); return; }
        if (_bluetooth?.Radio is BluetoothRadioStatus.Off or BluetoothRadioStatus.Unavailable) { LaunchSystem(true); return; }
        await StartSearch();
    }

    private async Task StartSearch()
    {
        ClearNotice();
        _search = true;
        _discovered = [];
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
        _scan = cancellation;
        PaintBluetooth();
        var updates = new Progress<IReadOnlyList<BluetoothAccessory>>(devices =>
        {
            if (_scan != cancellation || cancellation.IsCancellationRequested) return;
            _discovered = devices;
            PaintBluetooth();
        });
        try
        {
            var found = await BluetoothService.DiscoverAsync(updates, cancellation.Token);
            if (_scan == cancellation) _discovered = found;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (_scan == cancellation) Report("Не удалось завершить поиск Bluetooth.", "Couldn’t finish scanning for devices.", ex);
        }
        finally
        {
            if (_scan == cancellation) _scan = null;
            cancellation.Dispose();
            if (_btTab && !_closing) PaintBluetooth();
        }
    }

    private void StopSearch()
    {
        _search = false;
        var scan = _scan;
        _scan = null;
        try { scan?.Cancel(); } catch (ObjectDisposedException) { }
        _discovered = [];
    }

    private async Task ConnectDevice(BluetoothAccessory device)
    {
        if (_btAction) return;
        if (_demoMode)
        {
            if (_bluetooth != null)
            {
                var updated = _bluetooth.Devices.Select(d => d.Id == device.Id ? d with { IsConnected = !d.IsConnected } : d).ToArray();
                _bluetooth = _bluetooth with { Devices = updated };
                _btKey = null;
                PaintBluetooth();
            }
            return;
        }
        if (device.IsConnected)
        {
            Tell(() => L.T($"Устройство «{device.DisplayName}» уже подключено.", $"{device.DisplayName} is already connected."));
            return;
        }
        _btAction = true;
        StopSearch();
        PaintBluetooth();
        Tell(() => device.IsPaired
            ? L.T($"Подключение к {device.DisplayName}…", $"Connecting to {device.DisplayName}…")
            : L.T($"Сопряжение с {device.DisplayName}…", $"Pairing with {device.DisplayName}…"));
        try
        {
            var result = await BluetoothService.ActivateAsync(device, _life.Token);
            if (_closing) return;
            if (_btTab) Tell(() => result.Message, result.OpenSettings);
            await ReadBluetooth();
            if (_search && _bluetooth?.Devices.Any(x => x.Id == device.Id || (device.ContainerId.HasValue && x.ContainerId == device.ContainerId)) == true)
                StopSearch();
        }
        catch (OperationCanceledException) when (_closing) { }
        catch (Exception ex)
        {
            if (_btTab && !_closing) Report("Не удалось подключить устройство.", "Couldn’t connect to the device.", ex);
        }
        finally
        {
            _btAction = false;
            if (_btTab && !_closing) PaintBluetooth();
        }
    }

    private static Button Row(string title, string detail, string kind, string state, string id, int? batteryPercent)
    {
        bool selected = state == "selected";
        bool connected = state == "connected";
        bool active = selected || connected;

        var row = new Button
        {
            Height = 46,
            Tag = id,
            Padding = new Thickness(8, 0, 10, 0),
            Margin = new Thickness(0, 0, 0, 5),
            BorderThickness = new Thickness(1)
        };
        if (active)
        {
            row.SetResourceReference(BackgroundProperty, "CardSurface");
            row.SetResourceReference(BorderBrushProperty, selected ? "AccentBorder" : "BorderSubtle");
        }
        else
        {
            row.Background = Brushes.Transparent;
            row.SetResourceReference(BorderBrushProperty, "BorderSubtle");
        }

        string statusText = selected ? L.T("Выбрано", "Selected") : connected ? L.T("Подключено", "Connected") : "";
        AutomationProperties.SetName(row, string.Join(", ", new[] { title, detail, batteryPercent.HasValue ? $"{batteryPercent}%" : "", statusText }.Where(x => x.Length != 0)));

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });

        var icon = new Mark { Width = 15, Height = 15, Symbol = kind };
        icon.SetResourceReference(Mark.InkProperty, active ? "Accent" : "MutedInk");
        var badge = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(9), Child = icon };
        badge.SetResourceReference(Border.BackgroundProperty, active ? "AccentSoft" : "ControlSurface");
        grid.Children.Add(badge);

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) };
        Grid.SetColumn(labels, 1);
        labels.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (detail.Length > 0)
        {
            var subtitle = new TextBlock { Text = detail, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis };
            subtitle.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
            labels.Children.Add(subtitle);
        }
        grid.Children.Add(labels);

        if (batteryPercent.HasValue)
        {
            var batText = new TextBlock
            {
                Text = $"{batteryPercent.Value}%",
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold
            };
            batText.SetResourceReference(TextBlock.ForegroundProperty, connected ? "Success" : "MutedInk");
            var batPill = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = batText
            };
            batPill.SetResourceReference(Border.BackgroundProperty, connected ? "SuccessSoft" : "ControlSurface");
            Grid.SetColumn(batPill, 2);
            grid.Children.Add(batPill);
        }

        // Hardware LED indicator dot
        var led = new Border
        {
            Width = 8,
            Height = 8,
            CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (selected)
        {
            led.SetResourceReference(Border.BackgroundProperty, "AccentFill");
            if (Application.Current?.Resources["AccentFill"] is SolidColorBrush ab)
                led.Effect = new DropShadowEffect { Color = ab.Color, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.85 };
        }
        else if (connected)
        {
            led.SetResourceReference(Border.BackgroundProperty, "Success");
            if (Application.Current?.Resources["Success"] is SolidColorBrush sb)
                led.Effect = new DropShadowEffect { Color = sb.Color, BlurRadius = 7, ShadowDepth = 0, Opacity = 0.8 };
        }
        else
        {
            led.SetResourceReference(Border.BackgroundProperty, "TrackSurface");
        }
        Grid.SetColumn(led, 3);
        grid.Children.Add(led);

        row.Content = grid;
        return row;
    }

    private static void Empty(StackPanel host, string message)
    {
        var label = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(4, 6, 6, 8) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        host.Children.Add(label);
    }

    private static void Refill(StackPanel host, Action populate)
    {
        var focused = host.Children.OfType<Button>().FirstOrDefault(b => b.IsKeyboardFocusWithin)?.Tag;
        host.Children.Clear();
        populate();
        if (focused != null)
            host.Children.OfType<Button>().FirstOrDefault(b => Equals(b.Tag, focused))?.Focus();
    }

    private Func<string>? _noticeMessage;
    private Exception? _noticeError;

    private void ClearNotice()
    {
        _noticeMessage = null;
        _noticeError = null;
        Notice.Visibility = Visibility.Collapsed;
    }

    private void RefreshNoticeLanguage()
    {
        if (_noticeMessage is null) return;
        NoticeText.Text = _noticeMessage();
        NoticeText.ToolTip = _noticeError?.Message;
    }

    private void Tell(Func<string> message, bool settings = false, Exception? error = null)
    {
        _noticeMessage = message;
        _noticeError = error;
        RefreshNoticeLanguage();
        Notice.Visibility = Visibility.Visible;
        SettingsLink.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Report(string russian, string english, Exception ex) => Tell(() => L.T(russian, english), true, ex);
    private void OpenSystem(object sender, RoutedEventArgs e) => LaunchSystem(_btTab);

    private void LaunchSystem(bool bluetooth)
    {
        try
        {
            if (bluetooth) BluetoothService.OpenSettings();
            else Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) { Tell(() => L.T("Не удалось открыть параметры Windows.", "Couldn’t open Windows Settings."), error: ex); }
    }
}
