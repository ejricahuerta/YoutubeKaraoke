namespace YouOke.Mic.Core;

/// <summary>
/// Carries the voice from the mic's clock to the speakers' clock. Two devices never run at
/// quite the same speed, even when both say 48 kHz, so samples would pile up (a growing delay)
/// or run out (clicks). This plays the voice a hair faster or slower, at most
/// <see cref="MaxCorrection"/>, to keep just enough of it waiting: <see cref="ClockBridge.HeldMs"/>.
/// It also converts between sample rates.
///
/// One thread writes, one reads, neither waits or allocates.
/// </summary>
public sealed class ClockBridge
{
    /// <summary>Two parts in a thousand: about 3 cents, far below what a singer can hear.</summary>
    private const double MaxCorrection = 0.002;
    /// <summary>The share of a surplus or shortfall taken back each second.</summary>
    private const double CorrectionPerSecond = 0.5;
    /// <summary>The level is judged by its lowest point over this long, so one early or late packet does not count.</summary>
    private const double WindowSeconds = 0.25;
    /// <summary>A surplus bigger than this comes from a stall, not from drift: skip it rather than catch up for seconds.</summary>
    private const double SkipAboveMs = 4;
    /// <summary>Each time the voice runs out, keep this much more of it waiting from then on.</summary>
    private const double MarginStepMs = 0.5;
    private const double MaxMarginMs = 20;
    private const double RingSeconds = 1;
    private const double MsPerSecond = 1000;

    private readonly SampleRing ring;
    private readonly Resampler resampler;
    private readonly int inputRate;
    private readonly int packet;
    private readonly double nominalStep;
    private double margin;
    private double step;
    private bool isPrimed;
    private bool isShort;
    private int lowest = int.MaxValue;
    private double windowSeconds;
    private float[] scratch = new float[4096];

    /// <param name="capturePeriod">How many samples the mic sends at a time.</param>
    /// <param name="marginMs">How much to keep waiting at first, against the two threads' timing.</param>
    public ClockBridge(int inputRate, int outputRate, int capturePeriod, double marginMs)
    {
        this.inputRate = inputRate;
        packet = capturePeriod;
        margin = marginMs * inputRate / MsPerSecond;
        nominalStep = step = (double)inputRate / outputRate;
        OutputRate = outputRate;
        ring = new SampleRing((int)(RingSeconds * inputRate));
        resampler = new Resampler(nominalStep);
    }

    public int OutputRate { get; }

    /// <summary>How often the voice ran out: each is a click or a gap.</summary>
    public int Underruns { get; private set; }

    /// <summary>The voice waiting here when it was last judged, with the resampler's own: this side's part of the delay.</summary>
    public double HeldMs { get; private set; }

    /// <summary>The mic's thread only.</summary>
    public void Write(ReadOnlySpan<float> mono) => ring.Write(mono);

    /// <summary>The speakers' thread only. Fills all of <paramref name="output"/>, with silence where there is no voice.</summary>
    public void Read(Span<float> output)
    {
        var needed = resampler.InputNeeded(output.Length, step);
        if (needed > scratch.Length) scratch = new float[needed * 2];

        if (!isPrimed)
        {
            var enough = needed + packet + (int)margin;
            if (ring.Count < enough)
            {
                output.Clear();
                return;
            }
            ring.Skip(ring.Count - enough);
            isPrimed = true;
        }

        var input = scratch.AsSpan(0, needed);
        var got = ring.Read(input);
        if (got < needed)
        {
            input[got..].Clear();
            // One stall can leave many reads short, but says only once that the margin was too thin.
            if (!isShort)
            {
                Underruns++;
                margin = Math.Min(margin + MarginStepMs * inputRate / MsPerSecond, MaxMarginMs * inputRate / MsPerSecond);
            }
        }
        isShort = got < needed;
        resampler.Process(input, output, step);
        Steer((double)output.Length / OutputRate);
    }

    private void Steer(double seconds)
    {
        lowest = Math.Min(lowest, ring.Count);
        windowSeconds += seconds;
        if (windowSeconds < WindowSeconds) return;

        var surplus = lowest - margin;
        var surplusSeconds = surplus / inputRate;
        if (surplusSeconds * MsPerSecond > SkipAboveMs)
        {
            ring.Skip((int)surplus);
            surplusSeconds = 0;
        }
        step = nominalStep * (1 + Math.Clamp(surplusSeconds * CorrectionPerSecond, -MaxCorrection, MaxCorrection));
        HeldMs = (Math.Min(lowest, margin + Math.Max(0, surplusSeconds * inputRate)) + Resampler.DelayFrames) * MsPerSecond / inputRate;
        lowest = int.MaxValue;
        windowSeconds = 0;
    }
}
