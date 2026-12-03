using System.Runtime.InteropServices;
using System.Text;

namespace YouOke.Mic.Wasapi;

/// <summary>What a device's driver allows, for the probe: the figures that bound the delay.</summary>
public static unsafe class StreamReport
{
    private const double TicksPerMs = 10_000;

    public static string Describe(AudioDevice device, bool isInput)
    {
        var text = new StringBuilder();
        var endpoint = AudioDevices.Open(isInput ? DataFlow.Capture : DataFlow.Render, device.Id);
        Hresult.Check(endpoint.Activate(typeof(IAudioEndpointVolume).GUID, 23, 0, out var control));
        var volume = (IAudioEndpointVolume)control;
        Hresult.Check(volume.GetMasterVolumeLevelScalar(out var level));
        Hresult.Check(volume.GetMute(out var isMuted));
        text.AppendLine($"      volume {level:P0}{(isMuted != 0 ? ", muted" : "")}");
        foreach (var isRaw in new[] { false, true })
        {
            Hresult.Check(endpoint.Activate(typeof(IAudioClient3).GUID, 23, 0, out var instance));
            var client = (IAudioClient3)instance;
            var hr = client.SetClientProperties(new AudioClientProperties { Size = (uint)sizeof(AudioClientProperties), Options = isRaw ? 1 : 0 });
            if (hr < 0) { text.AppendLine($"      raw={isRaw}: not available (0x{hr:X8})"); continue; }
            Hresult.Check(client.GetMixFormat(out var format));
            var f = Marshal.PtrToStructure<WaveFormat>(format);
            hr = client.GetSharedModeEnginePeriod((void*)format, out var def, out var fundamental, out var min, out var max);
            text.AppendLine(hr < 0
                ? $"      raw={isRaw}: {f.SampleRate} Hz {f.Channels} ch {f.BitsPerSample} bit, engine period 0x{hr:X8}"
                : $"      raw={isRaw}: {f.SampleRate} Hz {f.Channels} ch {f.BitsPerSample} bit, shared period default {def * 1000.0 / f.SampleRate:0.00} ms, min {min * 1000.0 / f.SampleRate:0.00} ms, step {fundamental}, max {max * 1000.0 / f.SampleRate:0.00} ms");
            if (!isRaw)
            {
                client.GetDevicePeriod(out var d, out var m);
                text.AppendLine($"      exclusive: default {d / TicksPerMs:0.00} ms, min {m / TicksPerMs:0.00} ms");
            }
            Marshal.FreeCoTaskMem(format);
        }
        return text.ToString();
    }
}
