using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Wave;

public partial class Widget
{
    private bool _btFailed;

    private async Task ReadBluetooth()
    {
        if (_closing || _readingBt) return;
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
        var paired = _bluetooth?.Devices ?? [];
        HeroIcon.Symbol = "bluetooth";
        HeroCaption.Text = "Bluetooth";
        HeroName.Text = radio switch {
            BluetoothRadioStatus.On => L.T("Включён", "On"),
            BluetoothRadioStatus.Off => L.T("Выключен", "Off"),
            BluetoothRadioStatus.Unavailable => L.T("Нет адаптера", "No adapter"),
            BluetoothRadioStatus.Unknown => L.T("Устройства", "Devices"),
            _ => _btFailed ? L.T("Недоступен", "Unavailable") : L.T("Загрузка…", "Loading…")
        };
        HeroName.ToolTip = null;
        HeroSub.ToolTip = null;
        int connected = paired.Count(x => x.IsConnected);
        HeroSub.Text = radio switch {
            BluetoothRadioStatus.Off => L.T("Включите в параметрах Windows", "Turn on in Windows Settings"),
            BluetoothRadioStatus.Unavailable => L.T("Подключите Bluetooth-адаптер", "Plug in a Bluetooth adapter"),
            null => "",
            _ when connected == 0 => L.T("Нет подключённых устройств", "No devices connected"),
            _ => L.T($"Подключено устройств: {connected}", connected == 1 ? "1 device connected" : $"{connected} devices connected")
        };
        HeroSub.Visibility = HeroSub.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        BtListTitle.Text = _search ? (_scan == null ? L.T("Найденные устройства", "Nearby devices") : L.T("Идёт поиск…", "Scanning…")) : L.T("Мои устройства", "My devices");
        RefreshBt.Visibility = _scan != null ? Visibility.Collapsed : Visibility.Visible;
        RefreshBt.IsEnabled = !_btAction;
        string refreshLabel = _search ? L.T("Повторить поиск", "Scan again") : L.T("Обновить список", "Refresh devices");
        RefreshBt.ToolTip = refreshLabel;
        AutomationProperties.SetName(RefreshBt, refreshLabel);
        FindIcon.Symbol = _search ? "up" : off ? "bluetooth" : "plus";
        FindLabel.Text = _search ? L.T("К моим устройствам", "Back to my devices") : off ? L.T("Параметры Bluetooth", "Bluetooth settings") : L.T("Новое устройство", "Add a device");
        AutomationProperties.SetName(FindButton, FindLabel.Text);
        FindButton.IsEnabled = !_btAction;
        BtRows.IsEnabled = !_btAction;
        var devices = _search ? _discovered : paired;
        string key = string.Join("\n", devices.Select(x => $"{x.Id}|{x.Name}|{x.Kind}|{x.IsConnected}|{x.IsPaired}")) + $"#{_search}#{_scan != null}#{radio}#{_btFailed}#{L.IsEnglish}";
        if (_btKey == key) return;
        _btKey = key;
        Refill(BtRows, () =>
        {
            foreach (var device in devices.OrderByDescending(x => x.IsConnected).ThenBy(x => x.DisplayName))
            {
                string detail = device.IsConnected ? L.T("Подключено", "Connected") : device.IsPaired ? L.T("Сопряжено", "Paired") : L.T("Доступно для сопряжения", "Ready to pair");
                string name = device.DisplayName;
                var row = Row(name, detail, device.Kind, device.IsConnected ? "connected" : "connect", device.Id);
                row.ToolTip = device.IsConnected ? $"{name} · {detail}" : device.IsPaired
                    ? L.T($"Подключить {name}", $"Connect to {name}") : L.T($"Создать пару с {name}", $"Pair with {name}");
                row.Click += async (_, _) => await ConnectDevice(device);
                BtRows.Children.Add(row);
            }
            if (devices.Count == 0) Empty(BtRows, _search
                ? (_scan == null ? L.T("Устройств поблизости не найдено. Включите режим сопряжения и повторите поиск.", "No devices found nearby. Turn on pairing mode and scan again.")
                    : L.T("Включите режим сопряжения на аксессуаре.", "Put your accessory in pairing mode."))
                : (_btFailed ? L.T("Обновите список устройств.", "Refresh the device list.") : _bluetooth == null
                    ? L.T("Чтение устройств…", "Loading devices…") : L.T("Сохранённых устройств пока нет.", "No paired devices yet.")));
        });
    }

    private async void SearchClick(object sender, RoutedEventArgs e)
    {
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
        scan?.Cancel();
        _discovered = [];
    }

    private async Task ConnectDevice(BluetoothAccessory device)
    {
        if (_btAction) return;
        if (device.IsConnected)
        {
            Tell(() => L.T($"Устройство «{device.DisplayName}» уже подключено.", $"{device.DisplayName} is already connected."));
            return;
        }
        _btAction = true;
        _scan?.Cancel();
        PaintBluetooth();
        Tell(() => device.IsPaired
            ? L.T($"Подключение к {device.DisplayName}…", $"Connecting to {device.DisplayName}…")
            : L.T($"Сопряжение с {device.DisplayName}…", $"Pairing with {device.DisplayName}…"));
        try
        {
            var result = await BluetoothService.ActivateAsync(device);
            if (_closing) return;
            if (_btTab) Tell(() => result.Message, result.OpenSettings);
            await ReadBluetooth();
            if (_search && _bluetooth?.Devices.Any(x => x.Id == device.Id || (device.ContainerId.HasValue && x.ContainerId == device.ContainerId)) == true) StopSearch();
        }
        catch (Exception ex) { if (_btTab && !_closing) Report("Не удалось подключить устройство.", "Couldn’t connect to the device.", ex); }
        finally { _btAction = false; if (_btTab && !_closing) PaintBluetooth(); }
    }

    private static Button Row(string title, string detail, string kind, string state, string id)
    {
        bool selected = state == "selected", bt = state is "connect" or "connected";
        var row = new Button { Height = 45, Tag = id, Padding = new Thickness(5, 0, 7, 0) };
        AutomationProperties.SetName(row, string.Join(", ", new[] { title, detail, selected ? L.T("Выбрано", "Selected") : "" }.Where(x => x.Length != 0)));
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(23) });
        var icon = new Mark { Width = 18, Height = 18, Symbol = kind };
        icon.SetResourceReference(Mark.InkProperty, bt || selected ? "Accent" : "MutedInk");
        var badge = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(10), Child = icon };
        badge.SetResourceReference(Border.BackgroundProperty, bt || selected ? "AccentSoft" : "ControlSurface");
        grid.Children.Add(badge);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10,0,6,0) };
        Grid.SetColumn(labels,1);
        labels.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (detail.Length > 0)
        {
            var subtitle = new TextBlock { Text = detail, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            subtitle.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
            labels.Children.Add(subtitle);
        }
        grid.Children.Add(labels);
        FrameworkElement hint;
        if (selected)
        {
            hint = new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(9), Child = new Mark { Width = 11, Height = 11, Symbol = "check", Ink = Brushes.White } };
            hint.SetResourceReference(Border.BackgroundProperty, "Accent");
        }
        else if (state == "connected")
            hint = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = Brushes.SeaGreen };
        else
        {
            hint = new Mark { Symbol = "right", Width = 12, Height = 12, Visibility = bt ? Visibility.Visible : Visibility.Hidden };
            hint.SetResourceReference(Mark.InkProperty, "MutedInk");
        }
        Grid.SetColumn(hint,2);
        grid.Children.Add(hint);
        row.Content = grid;
        return row;
    }

    private static void Empty(StackPanel host, string message)
    {
        var label = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(5,5,8,7) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        host.Children.Add(label);
    }

    private static void Refill(StackPanel host, Action populate)
    {
        var focused = host.Children.OfType<Button>().FirstOrDefault(b => b.IsKeyboardFocusWithin)?.Tag;
        host.Children.Clear();
        populate();
        if (focused != null) host.Children.OfType<Button>().FirstOrDefault(b => Equals(b.Tag, focused))?.Focus();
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
