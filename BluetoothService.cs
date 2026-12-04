using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace Wave;

internal enum BluetoothRadioStatus { On, Off, Unavailable, Unknown }

internal sealed record BluetoothAccessory(
    string Id, string Name, string Kind, bool IsPaired, bool IsConnected, Guid? ContainerId);

internal sealed record BluetoothSnapshot(BluetoothRadioStatus Radio, IReadOnlyList<BluetoothAccessory> Devices);
internal sealed record BluetoothActionResult(string Message, bool OpenSettings = false);

internal static class BluetoothService
{
    private const string Container = "System.Devices.Aep.ContainerId";
    private const string Connected = "System.Devices.Aep.IsConnected";
    private const string Category = "System.Devices.Aep.Category";
    private const string MajorClass = "System.Devices.Aep.Bluetooth.Cod.Major";
    private const string MinorClass = "System.Devices.Aep.Bluetooth.Cod.Minor";
    private const string Connectable = "System.Devices.Aep.Bluetooth.Le.IsConnectable";
    private const DeviceInformationKind Endpoint = DeviceInformationKind.AssociationEndpoint;
    private static readonly string[] Properties = [Container, Connected, Category, MajorClass, MinorClass, Connectable];

    public static async Task<BluetoothSnapshot> ReadAsync(CancellationToken ct = default)
    {
        var radio = GetRadioAsync(ct);
        var classic = FindPairedAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true), ct);
        var le = FindPairedAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), ct);
        await Task.WhenAll(radio, classic, le);
        return new(await radio, Summarize((await classic).Concat(await le).Where(device => device.Pairing.IsPaired)));
    }

    private static async Task<DeviceInformationCollection> FindPairedAsync(string selector, CancellationToken ct) =>
        await DeviceInformation.FindAllAsync(selector, Properties, Endpoint).AsTask(ct);

    private static async Task<BluetoothRadioStatus> GetRadioAsync(CancellationToken ct)
    {
        try
        {
            var radios = await Radio.GetRadiosAsync().AsTask(ct);
            var adapters = radios.Where(radio => radio.Kind == RadioKind.Bluetooth).ToList();
            if (adapters.Count == 0) return BluetoothRadioStatus.Unavailable;
            if (adapters.Any(radio => radio.State == RadioState.On)) return BluetoothRadioStatus.On;
            if (adapters.Any(radio => radio.State == RadioState.Unknown)) return BluetoothRadioStatus.Unknown;
            return BluetoothRadioStatus.Off;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException)
        {
            // Policy can hide the radios while association endpoints remain available.
            return BluetoothRadioStatus.Unknown;
        }
    }

    public static async Task<IReadOnlyList<BluetoothAccessory>> DiscoverAsync(
        IProgress<IReadOnlyList<BluetoothAccessory>>? progress = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var radio = await GetRadioAsync(ct);
        if (radio == BluetoothRadioStatus.Off)
            throw new InvalidOperationException("Включите Bluetooth в параметрах Windows.");
        if (radio == BluetoothRadioStatus.Unavailable)
            throw new InvalidOperationException("Windows не видит Bluetooth-адаптер.");

        var watchers = new[]
        {
            DeviceInformation.CreateWatcher(BluetoothDevice.GetDeviceSelectorFromPairingState(false), Properties, Endpoint),
            DeviceInformation.CreateWatcher(BluetoothLEDevice.GetDeviceSelectorFromPairingState(false), Properties, Endpoint)
        };
        var devices = new Dictionary<string, DeviceInformation>(StringComparer.OrdinalIgnoreCase);
        var gate = new object();
        IReadOnlyList<BluetoothAccessory> latest = [];
        var failure = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool finished = false;

        void Change(Action change)
        {
            lock (gate)
            {
                if (finished) return;
                try
                {
                    change();
                    var visible = Summarize(devices.Values.Where(device => !device.Pairing.IsPaired
                        && !string.IsNullOrWhiteSpace(device.Name)
                        && Property(device, Connectable) is not false));
                    if (visible.SequenceEqual(latest)) return;
                    latest = visible;
                    progress?.Report(visible);
                }
                catch (Exception ex) { failure.TrySetException(ex); }
            }
        }
        void Added(DeviceWatcher _, DeviceInformation device) =>
            Change(() => devices[device.Id] = device);
        void Updated(DeviceWatcher _, DeviceInformationUpdate update) =>
            Change(() => { if (devices.TryGetValue(update.Id, out var device)) device.Update(update); });
        void Removed(DeviceWatcher _, DeviceInformationUpdate update) =>
            Change(() => devices.Remove(update.Id));
        void Stopped(DeviceWatcher watcher, object _)
        {
            if (watcher.Status == DeviceWatcherStatus.Aborted)
                failure.TrySetException(new InvalidOperationException("Windows остановила поиск Bluetooth. Попробуйте ещё раз."));
        }

        try
        {
            foreach (var watcher in watchers)
            {
                watcher.Added += Added;
                watcher.Updated += Updated;
                watcher.Removed += Removed;
                watcher.Stopped += Stopped;
                watcher.Start();
            }
            // EnumerationCompleted may arrive before a nearby accessory starts advertising.
            var timeout = Task.Delay(TimeSpan.FromSeconds(12), ct);
            await await Task.WhenAny(timeout, failure.Task);
            lock (gate)
            {
                finished = true;
                return latest;
            }
        }
        finally
        {
            lock (gate) finished = true;
            foreach (var watcher in watchers)
            {
                watcher.Added -= Added;
                watcher.Updated -= Updated;
                watcher.Removed -= Removed;
                watcher.Stopped -= Stopped;
                if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                    watcher.Stop();
            }
        }
    }

    public static async Task<BluetoothActionResult> ActivateAsync(BluetoothAccessory device)
    {
        try
        {
            var radio = await GetRadioAsync(default);
            if (radio == BluetoothRadioStatus.Off) return new("Включите Bluetooth в Windows.", true);
            if (radio == BluetoothRadioStatus.Unavailable) return new("Bluetooth-адаптер недоступен.", true);

            var endpoint = await DeviceInformation.CreateFromIdAsync(device.Id, Properties, Endpoint);
            if (endpoint == null) return new("Устройство больше не доступно. Повторите поиск.");
            if (!endpoint.Pairing.IsPaired)
            {
                if (device.IsPaired) return new("Сопряжение удалено. Найдите устройство ещё раз.");
                if (!endpoint.Pairing.CanPair) return new("Откройте параметры Windows для сопряжения.", true);
                var result = await endpoint.Pairing.PairAsync();
                return result.Status switch
                {
                    DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired => new("Сопряжение установлено."),
                    DevicePairingResultStatus.PairingCanceled or DevicePairingResultStatus.RejectedByHandler => new("Сопряжение отменено."),
                    DevicePairingResultStatus.NotReadyToPair or DevicePairingResultStatus.ConnectionRejected =>
                        new("Включите режим сопряжения на устройстве и повторите поиск.", true),
                    DevicePairingResultStatus.AuthenticationTimeout => new("Время подтверждения истекло. Повторите сопряжение."),
                    DevicePairingResultStatus.AuthenticationFailure => new("Windows не смогла подтвердить сопряжение.", true),
                    _ => new($"Сопряжение не удалось ({result.Status}).", true)
                };
            }
            if (Property(endpoint, Connected) is true) return new("Устройство подключено.");

            if (device.ContainerId is Guid id && await Task.Run(() => AudioService.ReconnectBluetooth(id)))
            {
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    await Task.Delay(750);
                    var current = await DeviceInformation.CreateFromIdAsync(device.Id, [Connected], Endpoint);
                    if (current != null && Property(current, Connected) is true) return new("Устройство подключено.");
                }
                return new("Устройство пока не ответило. Проверьте, что оно включено.", true);
            }
            return new("Продолжите подключение в параметрах Windows.", true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or InvalidOperationException
            or ArgumentException or System.IO.IOException or System.ComponentModel.Win32Exception)
        {
            return new($"Windows не завершила подключение (0x{ex.HResult:X8}).", true);
        }
    }

    public static void OpenSettings() =>
        Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true })?.Dispose();

    private static IReadOnlyList<BluetoothAccessory> Summarize(IEnumerable<DeviceInformation> endpoints) =>
        endpoints.Select(device =>
        {
            var container = Property(device, Container);
            Guid? id = Guid.TryParse(container?.ToString(), out var parsed) && parsed != Guid.Empty ? parsed : null;
            return new BluetoothAccessory(device.Id, string.IsNullOrWhiteSpace(device.Name) ? "Устройство Bluetooth" : device.Name,
                KindOf(device), device.Pairing.IsPaired, Property(device, Connected) is true, id);
        })
        .GroupBy(device => device.ContainerId?.ToString() ?? device.Id, StringComparer.OrdinalIgnoreCase)
        .Select(group => group.OrderBy(device => device.Kind == "other").ThenByDescending(device => device.IsConnected)
            .ThenBy(device => device.Id, StringComparer.OrdinalIgnoreCase).First()
            with { IsConnected = group.Any(device => device.IsConnected) })
        .OrderByDescending(device => device.IsConnected)
        .ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(device => device.Id, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private static object? Property(DeviceInformation device, string key) =>
        device.Properties.TryGetValue(key, out var value) ? value : null;

    private static string KindOf(DeviceInformation device)
    {
        var categories = Property(device, Category) as IEnumerable<string> ?? [];
        foreach (var category in categories)
        {
            switch (category.ToLowerInvariant())
            {
                case "audio.headset": case "audio.headphone": case "audio.headphones": return "headphones";
                case "audio.speaker": case "audio.speakers": return "speaker";
                case "input.keyboard": return "keyboard";
                case "input.mouse": return "mouse";
                case "phone": case "phone.cellular": return "phone";
            }
        }
        var major = Property(device, MajorClass) as ushort?;
        var minor = Property(device, MinorClass) as ushort?;
        if (major == (ushort)BluetoothMajorClass.AudioVideo)
        {
            if (minor is 1 or 2 or 6) return "headphones";
            if (minor is 5 or 7 or 8 or 10 or 15) return "speaker";
        }
        if (major == (ushort)BluetoothMajorClass.Phone) return "phone";
        if (major == (ushort)BluetoothMajorClass.Peripheral && minor.HasValue)
        {
            if ((minor.Value & 0x10) != 0) return "keyboard";
            if ((minor.Value & 0x20) != 0) return "mouse";
        }
        return "other";
    }
}
