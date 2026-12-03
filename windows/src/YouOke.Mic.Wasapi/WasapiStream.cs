using System.Runtime.InteropServices;
using YouOke.Mic.Core;

namespace YouOke.Mic.Wasapi;

/// <summary>
/// One opened device, at the shortest period it allows. Shared mode (IAudioClient3) leaves the
/// device to other apps as well; exclusive mode takes it for this app alone.
/// Open, use and dispose on one MTA thread.
/// </summary>
internal sealed unsafe class WasapiStream : IDisposable
{
    private const uint ContextAll = 23; // CLSCTX_ALL
    private const double MsPerSecond = 1000;
    private const double TicksPerSecond = 10_000_000;
    /// <summary>Tried in this order in exclusive mode, where Windows converts nothing.</summary>
    private static readonly int[] ExclusiveRates = [48_000, 44_100];
    private static readonly SampleEncoding[] ExclusiveEncodings = [SampleEncoding.Int32, SampleEncoding.Int24, SampleEncoding.Int16];
    private const uint SpeakersMono = 0x4, SpeakersStereo = 0x3;

    private readonly AutoResetEvent ready = new(false);

    private WasapiStream(IAudioClient3 client, SampleFormat format, int period, bool isExclusive, bool isRaw, Guid containerId)
    {
        ContainerId = containerId;
        Client = client;
        Format = format;
        Period = period;
        IsExclusive = isExclusive;
        IsRaw = isRaw;
        Hresult.Check(client.GetBufferSize(out var frames));
        BufferFrames = (int)frames;
        Hresult.Check(client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle()));
    }

    public IAudioClient3 Client { get; }
    public SampleFormat Format { get; }
    /// <summary>In frames: how much the device takes or gives at a time.</summary>
    public int Period { get; }
    public int BufferFrames { get; }
    public bool IsExclusive { get; }
    public bool IsRaw { get; }
    /// <summary>See <see cref="AudioDevice.ContainerId"/>.</summary>
    public Guid ContainerId { get; }

    /// <param name="minPeriodMs">In shared mode, a period no shorter than this, to act like a slower device.</param>
    public static WasapiStream Open(DataFlow flow, string? deviceId, bool isExclusive, double minPeriodMs = 0)
    {
        var device = AudioDevices.Open(flow, deviceId);
        return isExclusive ? OpenExclusive(device) : OpenShared(device, minPeriodMs);
    }

    /// <summary>Waits for the device's next period. False when it has gone quiet, as when it is unplugged.</summary>
    public bool Wait(TimeSpan timeout) => ready.WaitOne(timeout);

    /// <summary>Wakes <see cref="Wait"/> early, to stop. Any thread.</summary>
    public void Wake() => ready.Set();

    public T Service<T>() where T : class
    {
        Hresult.Check(Client.GetService(typeof(T).GUID, out var service));
        return (T)service;
    }

    public void Dispose()
    {
        _ = Client.Stop(); // it may already be gone
        Marshal.FinalReleaseComObject(Client);
        ready.Dispose();
    }

    private static (IAudioClient3 Client, bool IsRaw) Activate(IMMDevice device)
    {
        Hresult.Check(device.Activate(typeof(IAudioClient3).GUID, ContextAll, 0, out var instance));
        var client = (IAudioClient3)instance;
        // Without the device's own effects when it can; a device that cannot works all the same.
        var isRaw = client.SetClientProperties(new AudioClientProperties
        {
            Size = (uint)sizeof(AudioClientProperties),
            Category = AudioClientProperties.CategoryOther,
            Options = AudioClientProperties.OptionsRaw,
        }) >= 0;
        return (client, isRaw);
    }

    private static WasapiStream OpenShared(IMMDevice device, double minPeriodMs)
    {
        var (client, isRaw) = Activate(device);
        Hresult.Check(client.GetMixFormat(out var mix));
        try
        {
            Hresult.Check(client.GetSharedModeEnginePeriod((void*)mix, out _, out var step, out var shortest, out var longest));
            var wanted = (uint)Math.Ceiling(minPeriodMs * ((WaveFormat*)mix)->SampleRate / MsPerSecond / step) * step;
            shortest = Math.Clamp(wanted, shortest, longest);
            var result = client.InitializeSharedAudioStream(StreamFlags.EventCallback, shortest, (void*)mix, null);
            if (result == AudioError.EnginePeriodLocked)
            {
                // Another app already runs the device at its own period: use that one.
                (client, isRaw) = Activate(device);
                Hresult.Check(client.GetCurrentSharedModeEnginePeriod(out var current, out shortest));
                Marshal.FreeCoTaskMem(current);
                result = client.InitializeSharedAudioStream(StreamFlags.EventCallback, shortest, (void*)mix, null);
            }
            Hresult.Check(result);
            return new WasapiStream(client, Read((WaveFormatExtensible*)mix), (int)shortest, isExclusive: false, isRaw, AudioDevices.ContainerOf(device));
        }
        finally { Marshal.FreeCoTaskMem(mix); }
    }

    private static WasapiStream OpenExclusive(IMMDevice device)
    {
        var (client, isRaw) = Activate(device);
        Hresult.Check(client.GetMixFormat(out var mix));
        var mixChannels = ((WaveFormat*)mix)->Channels;
        Marshal.FreeCoTaskMem(mix);

        Hresult.Check(client.GetDevicePeriod(out _, out var duration));
        foreach (var channels in new[] { mixChannels, 2, 1 })
            foreach (var rate in ExclusiveRates)
                foreach (var encoding in ExclusiveEncodings)
                {
                    var format = new SampleFormat(rate, channels, encoding);
                    var wave = Write(format);
                    if (client.IsFormatSupported(ShareMode.Exclusive, &wave, null) != 0) continue;

                    var result = client.Initialize(ShareMode.Exclusive, StreamFlags.EventCallback, duration, duration, &wave, null);
                    if (result == AudioError.BufferSizeNotAligned)
                    {
                        // The driver wants a whole number of its own blocks, and says how many frames that is.
                        Hresult.Check(client.GetBufferSize(out var aligned));
                        (client, isRaw) = Activate(device);
                        duration = (long)Math.Round(TicksPerSecond * aligned / rate);
                        result = client.Initialize(ShareMode.Exclusive, StreamFlags.EventCallback, duration, duration, &wave, null);
                    }
                    Hresult.Check(result);
                    Hresult.Check(client.GetBufferSize(out var frames));
                    return new WasapiStream(client, format, (int)frames, isExclusive: true, isRaw, AudioDevices.ContainerOf(device));
                }
        throw new COMException("The device has no format this app knows.", AudioError.UnsupportedFormat);
    }

    private static SampleFormat Read(WaveFormatExtensible* wave)
    {
        var f = wave->Format;
        var isFloat = f.FormatTag == WaveFormat.TagFloat || (f.FormatTag == WaveFormat.TagExtensible && wave->Subtype == WaveFormatExtensible.SubtypeFloat);
        var encoding = (isFloat, f.BitsPerSample) switch
        {
            (true, 32) => SampleEncoding.Float32,
            (false, 16) => SampleEncoding.Int16,
            (false, 24) => SampleEncoding.Int24,
            (false, 32) => SampleEncoding.Int32,
            _ => throw new COMException("The device has no format this app knows.", AudioError.UnsupportedFormat),
        };
        return new SampleFormat((int)f.SampleRate, f.Channels, encoding);
    }

    private static WaveFormatExtensible Write(SampleFormat format)
    {
        var bits = (ushort)(format.BytesPerSample * 8);
        return new WaveFormatExtensible
        {
            Format = new WaveFormat
            {
                FormatTag = WaveFormat.TagExtensible,
                Channels = (ushort)format.Channels,
                SampleRate = (uint)format.SampleRate,
                AverageBytesPerSecond = (uint)(format.SampleRate * format.BytesPerFrame),
                BlockAlign = (ushort)format.BytesPerFrame,
                BitsPerSample = bits,
                ExtraSize = WaveFormat.ExtensibleExtraBytes,
            },
            ValidBitsPerSample = bits,
            ChannelMask = format.Channels switch { 1 => SpeakersMono, 2 => SpeakersStereo, _ => 0 },
            Subtype = WaveFormatExtensible.SubtypePcm,
        };
    }
}
