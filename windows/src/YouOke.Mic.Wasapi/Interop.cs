using System.Runtime.InteropServices;

namespace YouOke.Mic.Wasapi;

// The few Windows Core Audio interfaces this app uses, in the order their headers declare the
// methods (mmdeviceapi.h, audioclient.h). Every call returns its HRESULT; see Hresult.Check.

internal enum DataFlow { Render = 0, Capture = 1 }

internal enum DeviceRole { Console = 0 }

internal enum ShareMode { Shared = 0, Exclusive = 1 }

[Flags]
internal enum StreamFlags : uint
{
    None = 0,
    EventCallback = 0x0004_0000,
}

[Flags]
internal enum CaptureFlags : uint
{
    None = 0,
    Discontinuity = 1,
    Silent = 2,
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct WaveFormat
{
    public const ushort TagPcm = 1;
    public const ushort TagFloat = 3;
    public const ushort TagExtensible = 0xFFFE;
    /// <summary>The bytes after a WaveFormat that make it extensible.</summary>
    public const ushort ExtensibleExtraBytes = 22;

    public ushort FormatTag;
    public ushort Channels;
    public uint SampleRate;
    public uint AverageBytesPerSecond;
    public ushort BlockAlign;
    public ushort BitsPerSample;
    public ushort ExtraSize;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct WaveFormatExtensible
{
    public static readonly Guid SubtypePcm = new("00000001-0000-0010-8000-00aa00389b71");
    public static readonly Guid SubtypeFloat = new("00000003-0000-0010-8000-00aa00389b71");

    public WaveFormat Format;
    public ushort ValidBitsPerSample;
    public uint ChannelMask;
    public Guid Subtype;
}

[StructLayout(LayoutKind.Sequential)]
internal struct AudioClientProperties
{
    public const int CategoryOther = 0;
    public const int OptionsNone = 0;
    /// <summary>Skips the device's own sound effects, which hold the sound back to work on it.</summary>
    public const int OptionsRaw = 1;

    public uint Size;
    public int IsOffload;
    public int Category;
    public int Options;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey
{
    public static readonly PropertyKey FriendlyName = new() { FormatId = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
    /// <summary>The same for every endpoint of one physical device, so it tells a shared clock.</summary>
    public static readonly PropertyKey ContainerId = new() { FormatId = new("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), Id = 2 };

    public Guid FormatId;
    public uint Id;
}

/// <summary>A PROPVARIANT, for the two kinds read here: a string (VT_LPWSTR) and a GUID (VT_CLSID).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PropVariant
{
    public const ushort TypeString = 31;
    public const ushort TypeGuid = 72;

    public ushort Type;
    public ushort Reserved1, Reserved2, Reserved3;
    public nint Pointer;
    public nint Padding;
}

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumeratorClass;

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    [PreserveSig] int EnumAudioEndpoints(DataFlow flow, uint stateMask, out IMMDeviceCollection devices);
    [PreserveSig] int GetDefaultAudioEndpoint(DataFlow flow, DeviceRole role, out IMMDevice device);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection
{
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int Item(uint index, out IMMDevice device);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [PreserveSig] int Activate(in Guid iid, uint context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore store);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetState(out uint state);
}

[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int GetAt(uint index, out PropertyKey key);
    [PreserveSig] int GetValue(in PropertyKey key, out PropVariant value);
}

/// <summary>IAudioClient, IAudioClient2 and IAudioClient3 in one: each adds its methods after the last.</summary>
[ComImport, Guid("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal unsafe interface IAudioClient3
{
    [PreserveSig] int Initialize(ShareMode mode, StreamFlags flags, long bufferDuration, long periodicity, void* format, Guid* session);
    [PreserveSig] int GetBufferSize(out uint frames);
    [PreserveSig] int GetStreamLatency(out long latency);
    [PreserveSig] int GetCurrentPadding(out uint frames);
    [PreserveSig] int IsFormatSupported(ShareMode mode, void* format, void** closest);
    [PreserveSig] int GetMixFormat(out nint format);
    [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
    [PreserveSig] int Start();
    [PreserveSig] int Stop();
    [PreserveSig] int Reset();
    [PreserveSig] int SetEventHandle(nint handle);
    [PreserveSig] int GetService(in Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);

    [PreserveSig] int IsOffloadCapable(int category, out int isCapable);
    [PreserveSig] int SetClientProperties(in AudioClientProperties properties);
    [PreserveSig] int GetBufferSizeLimits(void* format, int isEventDriven, out long minimum, out long maximum);

    [PreserveSig] int GetSharedModeEnginePeriod(void* format, out uint defaultFrames, out uint fundamentalFrames, out uint minimumFrames, out uint maximumFrames);
    [PreserveSig] int GetCurrentSharedModeEnginePeriod(out nint format, out uint currentFrames);
    [PreserveSig] int InitializeSharedAudioStream(StreamFlags flags, uint periodFrames, void* format, Guid* session);
}

[ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal unsafe interface IAudioCaptureClient
{
    [PreserveSig] int GetBuffer(out byte* data, out uint frames, out CaptureFlags flags, out ulong devicePosition, out ulong performanceCounter);
    [PreserveSig] int ReleaseBuffer(uint frames);
    [PreserveSig] int GetNextPacketSize(out uint frames);
}

[ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal unsafe interface IAudioRenderClient
{
    [PreserveSig] int GetBuffer(uint frames, out byte* data);
    [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
}

[ComImport, Guid("CD63314F-3FBA-4a1b-812C-EF96358728E7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClock
{
    [PreserveSig] int GetFrequency(out ulong frequency);
    [PreserveSig] int GetPosition(out ulong position, out ulong performanceCounter);
}

/// <summary>A device's volume in Windows. Only read here: the volume stays the person's own.</summary>
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolume
{
    [PreserveSig] int RegisterControlChangeNotify(nint callback);
    [PreserveSig] int UnregisterControlChangeNotify(nint callback);
    [PreserveSig] int GetChannelCount(out uint count);
    [PreserveSig] int SetMasterVolumeLevel(float decibels, nint context);
    [PreserveSig] int SetMasterVolumeLevelScalar(float level, nint context);
    [PreserveSig] int GetMasterVolumeLevel(out float decibels);
    [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    [PreserveSig] int SetChannelVolumeLevel(uint channel, float decibels, nint context);
    [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, nint context);
    [PreserveSig] int GetChannelVolumeLevel(uint channel, out float decibels);
    [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
    [PreserveSig] int SetMute(int isMuted, nint context);
    [PreserveSig] int GetMute(out int isMuted);
}

internal static partial class Native
{
    [LibraryImport("ole32.dll")]
    public static partial int PropVariantClear(ref PropVariant value);

    public const uint TimerHighResolution = 2;
    public const uint TimerAllAccess = 0x1F0003;

    [LibraryImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", SetLastError = true)]
    public static partial nint CreateWaitableTimerEx(nint attributes, nint name, uint flags, uint access);

    /// <param name="dueTime">In 100 ns; negative for "from now".</param>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWaitableTimer(nint timer, in long dueTime, int period, nint routine, nint argument, [MarshalAs(UnmanagedType.Bool)] bool resume);

    /// <summary>Asks Windows to schedule this thread as it does its own audio threads.</summary>
    [LibraryImport("avrt.dll", EntryPoint = "AvSetMmThreadCharacteristicsW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    public static partial nint AvSetMmThreadCharacteristics(string task, ref uint taskIndex);

    [LibraryImport("avrt.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AvRevertMmThreadCharacteristics(nint handle);
}
