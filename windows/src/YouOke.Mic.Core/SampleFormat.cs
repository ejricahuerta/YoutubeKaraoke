using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace YouOke.Mic.Core;

public enum SampleEncoding { Int16, Int24, Int32, Float32 }

/// <summary>
/// Turns a device's interleaved bytes into the one voice this app works with, and back into
/// however many channels the speakers have. Nothing here allocates: it runs on the audio threads.
/// </summary>
public readonly record struct SampleFormat(int SampleRate, int Channels, SampleEncoding Encoding)
{
    private const float Int16Scale = 32768f;
    private const float Int24Scale = 8388608f;
    private const float Int32Scale = 2147483648f;

    public int BytesPerSample => Encoding switch { SampleEncoding.Int16 => 2, SampleEncoding.Int24 => 3, _ => 4 };

    public int BytesPerFrame => BytesPerSample * Channels;

    /// <summary>All channels mixed to one: a mic may arrive on either side, or both.</summary>
    public void ReadMono(ReadOnlySpan<byte> source, Span<float> mono)
    {
        var size = BytesPerSample;
        for (var frame = 0; frame < mono.Length; frame++)
        {
            var sum = 0f;
            for (var channel = 0; channel < Channels; channel++)
            {
                sum += ReadSample(source);
                source = source[size..];
            }
            mono[frame] = sum / Channels;
        }
    }

    /// <summary>Left and right to the first two channels, silence to any others; a mono speaker gets both mixed.</summary>
    public void WriteStereo(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<byte> target)
    {
        var size = BytesPerSample;
        for (var frame = 0; frame < left.Length; frame++)
            for (var channel = 0; channel < Channels; channel++)
            {
                var sample = Channels == 1 ? (left[frame] + right[frame]) / 2 : channel switch { 0 => left[frame], 1 => right[frame], _ => 0f };
                WriteSample(target, Math.Clamp(sample, -1f, 1f));
                target = target[size..];
            }
    }

    private float ReadSample(ReadOnlySpan<byte> at) => Encoding switch
    {
        SampleEncoding.Int16 => BinaryPrimitives.ReadInt16LittleEndian(at) / Int16Scale,
        SampleEncoding.Int24 => ((at[0] << 8 | at[1] << 16 | at[2] << 24) >> 8) / Int24Scale,
        SampleEncoding.Int32 => BinaryPrimitives.ReadInt32LittleEndian(at) / Int32Scale,
        _ => MemoryMarshal.Read<float>(at),
    };

    private void WriteSample(Span<byte> at, float sample)
    {
        switch (Encoding)
        {
            case SampleEncoding.Int16:
                BinaryPrimitives.WriteInt16LittleEndian(at, (short)Math.Min(sample * Int16Scale, short.MaxValue));
                break;
            case SampleEncoding.Int24:
                var value = (int)Math.Min(sample * Int24Scale, Int24Scale - 1);
                at[0] = (byte)value;
                at[1] = (byte)(value >> 8);
                at[2] = (byte)(value >> 16);
                break;
            case SampleEncoding.Int32:
                BinaryPrimitives.WriteInt32LittleEndian(at, (int)Math.Min((double)sample * Int32Scale, int.MaxValue));
                break;
            default:
                MemoryMarshal.Write(at, sample);
                break;
        }
    }
}
