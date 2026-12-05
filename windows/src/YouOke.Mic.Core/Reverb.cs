using System.Numerics;

namespace YouOke.Mic.Core;

/// <summary>
/// A room: every sample of the voice rings for seconds, differently in each ear (a convolution
/// with two impulses, done in blocks in the frequency domain, where it is cheap).
///
/// Working in blocks holds the ring back by one block. The room's first block is left out to make
/// up for it, so the rest of the ring is exactly on time; what is lost is 5 ms of noise under the
/// voice itself.
/// </summary>
internal sealed class Reverb
{
    private const int Block = 256;
    private const int Size = 2 * Block;
    /// <summary>A real signal's spectrum mirrors itself, so just over half of it says everything.</summary>
    private const int Bins = Block + 1;

    // How Web Audio's ConvolverNode evens out rooms of different loudness ("normalize").
    private const double NormalizeLevel = 0.00125;
    private const double NormalizeRate = 44_100;
    private const double NormalizeMinPower = 0.000125;

    /// <summary>A room's impulses as spectra, one per block of it, one after the other.</summary>
    private sealed record Room(int Blocks, float[] LeftRe, float[] LeftIm, float[] RightRe, float[] RightIm);

    private readonly int sampleRate;
    private readonly int maxBlocks;
    private readonly Fft fft = new(Size);
    /// <summary>The voice's latest blocks as spectra, the newest at <see cref="newest"/>.</summary>
    private readonly float[] voiceRe;
    private readonly float[] voiceIm;
    private readonly float[] recent = new float[Size];
    private readonly float[] workRe = new float[Size];
    private readonly float[] workIm = new float[Size];
    private readonly float[] leftRe = new float[Bins], leftIm = new float[Bins], rightRe = new float[Bins], rightIm = new float[Bins];
    private readonly float[] readyLeft = new float[Block], readyRight = new float[Block];
    private Room? room;
    private int newest;
    private int at;

    public Reverb(int sampleRate, double maxSeconds)
    {
        this.sampleRate = sampleRate;
        maxBlocks = (int)Math.Ceiling(sampleRate * maxSeconds / Block);
        voiceRe = new float[maxBlocks * Bins];
        voiceIm = new float[maxBlocks * Bins];
    }

    /// <summary>Changes the room, from any thread but the audio's. The voice already ringing goes on in the new one.</summary>
    public void SetRoom(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        var scale = NormalizingScale(left, right);
        var blocks = Math.Clamp((int)Math.Ceiling((double)left.Length / Block) - 1, 1, maxBlocks);
        var transform = new Fft(Size);
        var (lRe, lIm) = Spectra(transform, left, blocks, scale);
        var (rRe, rIm) = Spectra(transform, right, blocks, scale);
        Volatile.Write(ref room, new Room(blocks, lRe, lIm, rRe, rIm));
    }

    /// <summary>The ring of one sample of the voice, left and right. The audio thread only.</summary>
    public (float Left, float Right) Next(float voice)
    {
        var ring = (readyLeft[at], readyRight[at]);
        recent[Block + at] = voice;
        if (++at == Block)
        {
            at = 0;
            NextBlock();
        }
        return ring;
    }

    private void NextBlock()
    {
        recent.CopyTo(workRe, 0);
        Array.Clear(workIm);
        fft.Transform(workRe, workIm);
        newest = (newest + 1) % maxBlocks;
        workRe.AsSpan(0, Bins).CopyTo(voiceRe.AsSpan(newest * Bins));
        workIm.AsSpan(0, Bins).CopyTo(voiceIm.AsSpan(newest * Bins));
        recent.AsSpan(Block).CopyTo(recent);

        if (Volatile.Read(ref room) is not { } current) return;
        Array.Clear(leftRe);
        Array.Clear(leftIm);
        Array.Clear(rightRe);
        Array.Clear(rightIm);
        for (var i = 0; i < current.Blocks; i++)
        {
            var heard = (newest - i + maxBlocks) % maxBlocks * Bins;
            var re = voiceRe.AsSpan(heard, Bins);
            var im = voiceIm.AsSpan(heard, Bins);
            AddProduct(re, im, current.LeftRe.AsSpan(i * Bins, Bins), current.LeftIm.AsSpan(i * Bins, Bins), leftRe, leftIm);
            AddProduct(re, im, current.RightRe.AsSpan(i * Bins, Bins), current.RightIm.AsSpan(i * Bins, Bins), rightRe, rightIm);
        }

        // Both ears in one transform: left comes back as its real part, right as its imaginary one.
        for (var k = 0; k < Bins; k++)
        {
            workRe[k] = leftRe[k] - rightIm[k];
            workIm[k] = leftIm[k] + rightRe[k];
            if (k is 0 or Block) continue;
            workRe[Size - k] = leftRe[k] + rightIm[k];
            workIm[Size - k] = rightRe[k] - leftIm[k];
        }
        fft.Transform(workIm, workRe);
        for (var i = 0; i < Block; i++)
        {
            readyLeft[i] = workRe[Block + i] / Size;
            readyRight[i] = workIm[Block + i] / Size;
        }
    }

    /// <summary>sum += a × b, for complex numbers.</summary>
    private static void AddProduct(ReadOnlySpan<float> aRe, ReadOnlySpan<float> aIm, ReadOnlySpan<float> bRe, ReadOnlySpan<float> bIm, Span<float> sumRe, Span<float> sumIm)
    {
        var i = 0;
        for (; i <= Bins - Vector<float>.Count; i += Vector<float>.Count)
        {
            var (ar, ai, br, bi) = (new Vector<float>(aRe[i..]), new Vector<float>(aIm[i..]), new Vector<float>(bRe[i..]), new Vector<float>(bIm[i..]));
            (new Vector<float>(sumRe[i..]) + ar * br - ai * bi).CopyTo(sumRe[i..]);
            (new Vector<float>(sumIm[i..]) + ar * bi + ai * br).CopyTo(sumIm[i..]);
        }
        for (; i < Bins; i++)
        {
            sumRe[i] += aRe[i] * bRe[i] - aIm[i] * bIm[i];
            sumIm[i] += aRe[i] * bIm[i] + aIm[i] * bRe[i];
        }
    }

    private static (float[] Re, float[] Im) Spectra(Fft transform, ReadOnlySpan<float> impulse, int blocks, float scale)
    {
        var (allRe, allIm) = (new float[blocks * Bins], new float[blocks * Bins]);
        var (re, im) = (new float[Size], new float[Size]);
        for (var block = 0; block < blocks; block++)
        {
            Array.Clear(re);
            Array.Clear(im);
            var from = Math.Min(impulse.Length, (block + 1) * Block);
            var part = impulse[from..Math.Min(impulse.Length, from + Block)];
            for (var i = 0; i < part.Length; i++) re[i] = part[i] * scale;
            transform.Transform(re, im);
            re.AsSpan(0, Bins).CopyTo(allRe.AsSpan(block * Bins));
            im.AsSpan(0, Bins).CopyTo(allIm.AsSpan(block * Bins));
        }
        return (allRe, allIm);
    }

    private float NormalizingScale(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        var sum = 0.0;
        foreach (var s in left) sum += (double)s * s;
        foreach (var s in right) sum += (double)s * s;
        var power = Math.Max(Math.Sqrt(sum / (left.Length + right.Length)), NormalizeMinPower);
        return (float)(NormalizeLevel / power * NormalizeRate / sampleRate);
    }
}
