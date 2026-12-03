namespace YouOke.Mic.Core;

/// <summary>Samples on their way from one thread to one other, without a lock either could wait on.</summary>
public sealed class SampleRing
{
    private readonly float[] samples;
    private readonly int mask;
    private long written;
    private long read;

    public SampleRing(int minimumCapacity)
    {
        samples = new float[(int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)minimumCapacity)];
        mask = samples.Length - 1;
    }

    /// <summary>How many samples are waiting.</summary>
    public int Count => (int)(Volatile.Read(ref written) - Volatile.Read(ref read));

    /// <summary>The writing thread only. Drops what does not fit: the reader has stopped, and will skip ahead when it is back.</summary>
    public void Write(ReadOnlySpan<float> source)
    {
        var from = written;
        var room = samples.Length - (int)(from - Volatile.Read(ref read));
        if (source.Length > room) source = source[..room];
        var start = (int)(from & mask);
        var first = Math.Min(source.Length, samples.Length - start);
        source[..first].CopyTo(samples.AsSpan(start));
        source[first..].CopyTo(samples);
        Volatile.Write(ref written, from + source.Length);
    }

    /// <summary>The reading thread only. Returns how many there were to read.</summary>
    public int Read(Span<float> target)
    {
        var from = read;
        var count = Math.Min(target.Length, (int)(Volatile.Read(ref written) - from));
        var start = (int)(from & mask);
        var first = Math.Min(count, samples.Length - start);
        samples.AsSpan(start, first).CopyTo(target);
        samples.AsSpan(0, count - first).CopyTo(target[first..]);
        Volatile.Write(ref read, from + count);
        return count;
    }

    /// <summary>The reading thread only.</summary>
    public void Skip(int count) => Volatile.Write(ref read, read + Math.Min(count, Count));
}
