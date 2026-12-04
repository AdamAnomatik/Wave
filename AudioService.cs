using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Wave;

internal sealed record AudioOutput(string Id, string Name, string Kind, bool IsDefault)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? L.T("Устройство вывода", "Output device") : Name;
}
internal sealed record AudioSnapshot(IReadOnlyList<AudioOutput> Outputs, int Volume, bool Muted);

internal static class AudioService
{
    private const int Render = 0, AllFlows = 2;
    private const int ConsoleRole = 0, MultimediaRole = 1;
    private const uint Active = 1, NotPresent = 4, Unplugged = 8;
    private const int NotFound = unchecked((int)0x80070490);
    private const int DeviceInvalidated = unchecked((int)0x88890004);
    private static readonly PropertyKey FriendlyName = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
    private static readonly PropertyKey FormFactor = new("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E", 0);
    private static readonly PropertyKey ContainerId = new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C", 2);

    public static AudioSnapshot Read()
    {
        using var enumerator = CreateEnumerator();
        string? defaultId = DefaultId(enumerator.Value, MultimediaRole);
        using var devices = Own(enumerator.Value.EnumAudioEndpoints(Render, Active));
        var outputs = new List<AudioOutput>();
        int volume = 0;
        bool muted = false;
        uint count = devices.Value.GetCount();
        for (uint index = 0; index < count; index++)
        {
            try
            {
                using var device = Own(devices.Value.Item(index));
                string id = device.Value.GetId();
                using var properties = Own(device.Value.OpenPropertyStore(0));
                var name = ReadProperty(properties.Value, FriendlyName) as string;
                var kind = ReadProperty(properties.Value, FormFactor) switch
                {
                    1 => "speaker", 3 or 5 => "headphones", 9 => "monitor", _ => "other"
                };
                bool selected = SameId(id, defaultId);
                if (selected)
                {
                    using var control = Activate<IEndpointVolume>(device.Value);
                    volume = Math.Clamp((int)Math.Round(control.Value.GetMasterVolumeLevelScalar() * 100), 0, 100);
                    muted = control.Value.GetMute();
                }
                outputs.Add(new(id, name ?? "", kind, selected));
            }
            catch (Exception ex) when (ex.HResult is NotFound or DeviceInvalidated)
            {
                // Endpoints can disappear between enumeration and property access.
                // The next snapshot will discover the new default.
            }
        }
        return new(outputs, volume, muted);
    }

    public static void Select(string id)
    {
        using var enumerator = CreateEnumerator();
        using var device = Own(enumerator.Value.GetDevice(id));
        if (device.Value.GetState() != Active)
            throw new InvalidOperationException(L.T("Устройство вывода уже отключено.", "The output device is no longer connected."));

        string? oldConsole = DefaultId(enumerator.Value, ConsoleRole);
        string? oldMedia = DefaultId(enumerator.Value, MultimediaRole);
        using var policy = Own((IPolicyConfig)(object)new PolicyClient());
        bool consoleChanged = !SameId(id, oldConsole);
        if (consoleChanged)
            policy.Value.SetDefaultEndpoint(id, ConsoleRole);
        try
        {
            if (!SameId(id, oldMedia))
                policy.Value.SetDefaultEndpoint(id, MultimediaRole);
        }
        catch
        {
            if (consoleChanged && oldConsole != null)
                policy.Value.SetDefaultEndpoint(oldConsole, ConsoleRole);
            throw;
        }
    }

    public static void SetVolume(string id, int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 100);
        using var enumerator = CreateEnumerator();
        using var device = Own(enumerator.Value.GetDevice(id));
        using var volume = Activate<IEndpointVolume>(device.Value);
        volume.Value.SetMasterVolumeLevelScalar(value / 100f, IntPtr.Zero);
    }

    public static void SetMute(string id, bool value)
    {
        using var enumerator = CreateEnumerator();
        using var device = Own(enumerator.Value.GetDevice(id));
        using var volume = Activate<IEndpointVolume>(device.Value);
        volume.Value.SetMute(value, IntPtr.Zero);
    }

    // The driver acknowledges the request before the wireless connection is established.
    // Callers must observe actual device state before showing a connected indicator.
    public static bool ReconnectBluetooth(Guid containerId)
    {
        if (containerId == Guid.Empty || containerId == new Guid("00000000-0000-0000-FFFF-FFFFFFFFFFFF"))
            return false;
        using var enumerator = CreateEnumerator();
        // Driver updates leave older endpoint records with the same container ID.
        // Prefer live topology, then try dormant profiles if Windows has only those.
        return TryReconnect(enumerator.Value, containerId, Active | Unplugged)
            || TryReconnect(enumerator.Value, containerId, NotPresent);
    }

    private static bool TryReconnect(IDeviceEnumerator enumerator, Guid containerId, uint states)
    {
        using var devices = Own(enumerator.EnumAudioEndpoints(AllFlows, states));
        uint count = devices.Value.GetCount();
        for (uint i = 0; i < count; i++)
        {
            try
            {
                using var device = Own(devices.Value.Item(i));
                using var properties = Own(device.Value.OpenPropertyStore(0));
                if (ReadProperty(properties.Value, ContainerId) is not Guid match || match != containerId)
                    continue;

                using var topology = Activate<IDeviceTopology>(device.Value);
                uint connectors = topology.Value.GetConnectorCount();
                for (uint j = 0; j < connectors; j++)
                {
                    using var connector = Own(topology.Value.GetConnector(j));
                    using var adapter = Own(enumerator.GetDevice(connector.Value.GetDeviceIdConnectedTo()));
                    using var control = Activate<IKsControl>(adapter.Value);
                    var request = new KsProperty
                    {
                        Set = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"),
                        Id = 0,    // KSPROPERTY_ONESHOT_RECONNECT
                        Flags = 1  // KSPROPERTY_TYPE_GET, filter level, no payload
                    };
                    int hr = control.Value.KsProperty(ref request, Marshal.SizeOf<KsProperty>(), IntPtr.Zero, 0, out _);
                    if (hr >= 0)
                        return true;
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or FileNotFoundException or DirectoryNotFoundException)
            {
                // One physical accessory can have multiple audio endpoints and driver
                // filters. A different endpoint may support the reconnect request.
            }
        }
        return false;
    }

    private static string? DefaultId(IDeviceEnumerator enumerator, int role)
    {
        int hr = enumerator.GetDefaultAudioEndpoint(Render, role, out IDevice? device);
        if (hr == NotFound)
            return null;
        Marshal.ThrowExceptionForHR(hr);
        using var owner = Own(device!);
        return owner.Value.GetId();
    }

    private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static object? ReadProperty(IPropertyStore store, PropertyKey key)
    {
        store.GetValue(ref key, out PropVariant result);
        try
        {
            return result.Type switch
            {
                19 => result.Number, // VT_UI4
                31 => Marshal.PtrToStringUni(result.Pointer), // VT_LPWSTR
                72 when result.Pointer != IntPtr.Zero => Marshal.PtrToStructure<Guid>(result.Pointer), // VT_CLSID
                _ => null
            };
        }
        finally
        {
            PropVariantClear(ref result);
        }
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PropertyKey(string fmtid, int pid)
    {
        private readonly Guid format = new(fmtid);
        private readonly int propertyId = pid;
    }

    // The native union includes a counted buffer (two pointer-sized members on x64).
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public int Number;
        [FieldOffset(8)] public IntPtr Pointer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KsProperty
    {
        public Guid Set;
        public uint Id;
        public uint Flags;
    }

    private static ComOwner<IDeviceEnumerator> CreateEnumerator() =>
        Own((IDeviceEnumerator)(object)new DeviceEnumerator());

    private static ComOwner<T> Activate<T>(IDevice device) where T : class
    {
        Guid iid = typeof(T).GUID;
        return Own((T)device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero));
    }

    private static ComOwner<T> Own<T>(T value) where T : class => new(value);
    private sealed class ComOwner<T>(T value) : IDisposable where T : class
    {
        public T Value { get; } = value;
        public void Dispose() => Marshal.ReleaseComObject(Value);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator { }
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] private class PolicyClient { }

    // COM signatures below follow native vtable order. Only invoked slots have parameters.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        IDeviceCollection EnumAudioEndpoints(int flow, uint mask);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice? result);
        IDevice GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceCollection
    {
        uint GetCount();
        IDevice Item(uint index);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [return: MarshalAs(UnmanagedType.IUnknown)] object Activate(ref Guid iid, uint context, IntPtr parameters);
        IPropertyStore OpenPropertyStore(uint mode);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetId();
        uint GetState();
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount();
        void GetAt();
        void GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpointVolume
    {
        void RegisterControlChangeNotify();
        void UnregisterControlChangeNotify();
        void GetChannelCount();
        void SetMasterVolumeLevel();
        void SetMasterVolumeLevelScalar(float value, IntPtr context);
        void GetMasterVolumeLevel();
        float GetMasterVolumeLevelScalar();
        void SetChannelVolumeLevel();
        void SetChannelVolumeLevelScalar();
        void GetChannelVolumeLevel();
        void GetChannelVolumeLevelScalar();
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
        [return: MarshalAs(UnmanagedType.Bool)] bool GetMute();
    }

    // Windows exposes the default-role setter through the private IPolicyConfig ABI.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceTopology
    {
        uint GetConnectorCount();
        IConnector GetConnector(uint index);
    }

    [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IConnector
    {
        void GetConnectorType();
        void GetDataFlow();
        void ConnectTo();
        void Disconnect();
        void IsConnected();
        void GetConnectedTo();
        void GetConnectorIdConnectedTo();
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetDeviceIdConnectedTo();
    }

    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IKsControl
    {
        [PreserveSig] int KsProperty(ref KsProperty property, int propertyLength, IntPtr data, int length, out int returned);
    }
}
