using System.Runtime.InteropServices;

namespace YouOke.Mic.Wasapi;

/// <param name="ContainerId">The physical device this belongs to; a USB box's input and output share it.</param>
public sealed record AudioDevice(string Id, string Name, bool IsDefault, Guid ContainerId);

/// <summary>The microphones and speakers Windows has right now. Call from an MTA thread.</summary>
public static class AudioDevices
{
    private const uint StateActive = 1;
    private const uint StoreRead = 0;

    public static IReadOnlyList<AudioDevice> Inputs() => List(DataFlow.Capture);

    public static IReadOnlyList<AudioDevice> Outputs() => List(DataFlow.Render);

    private static List<AudioDevice> List(DataFlow flow)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
        // Fails when there is no device at all, which only means nothing is the default.
        string? defaultId = null;
        if (enumerator.GetDefaultAudioEndpoint(flow, DeviceRole.Console, out var byDefault) >= 0) defaultId = IdOf(byDefault);

        Hresult.Check(enumerator.EnumAudioEndpoints(flow, StateActive, out var collection));
        Hresult.Check(collection.GetCount(out var count));
        var devices = new List<AudioDevice>();
        for (uint i = 0; i < count; i++)
        {
            Hresult.Check(collection.Item(i, out var device));
            var id = IdOf(device);
            Hresult.Check(device.OpenPropertyStore(StoreRead, out var store));
            devices.Add(new AudioDevice(id, ReadString(store, PropertyKey.FriendlyName) ?? "Unnamed device", id == defaultId, ContainerOf(device)));
        }
        return devices;
    }

    /// <summary>The device with this id, or Windows' default when it is null.</summary>
    internal static IMMDevice Open(DataFlow flow, string? id)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
        IMMDevice device;
        Hresult.Check(id is null ? enumerator.GetDefaultAudioEndpoint(flow, DeviceRole.Console, out device) : enumerator.GetDevice(id, out device));
        return device;
    }

    internal static Guid ContainerOf(IMMDevice device) =>
        device.OpenPropertyStore(StoreRead, out var store) >= 0 ? ReadGuid(store, PropertyKey.ContainerId) : Guid.Empty;

    private static string IdOf(IMMDevice device)
    {
        Hresult.Check(device.GetId(out var id));
        return id;
    }

    private static string? ReadString(IPropertyStore store, PropertyKey key)
    {
        if (store.GetValue(key, out var value) < 0) return null;
        try { return value.Type == PropVariant.TypeString ? Marshal.PtrToStringUni(value.Pointer) : null; }
        finally { Native.PropVariantClear(ref value); }
    }

    private static Guid ReadGuid(IPropertyStore store, PropertyKey key)
    {
        if (store.GetValue(key, out var value) < 0) return Guid.Empty;
        try { return value.Type == PropVariant.TypeGuid ? Marshal.PtrToStructure<Guid>(value.Pointer) : Guid.Empty; }
        finally { Native.PropVariantClear(ref value); }
    }
}
