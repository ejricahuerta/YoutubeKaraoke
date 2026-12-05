namespace YouOke.Mic.Core;

/// <summary>
/// Reads a signal at any speed, whole samples or not: a windowed-sinc filter, short enough to
/// add a fraction of a millisecond. The speed can change a little between calls without a click.
/// </summary>
public sealed class Resampler
{
    private const int Taps = 16;
    /// <summary>How far behind its input the output is.</summary>
    public const int DelayFrames = Taps / 2;
    /// <summary>How many positions between two samples the filter is worked out for; in between, it is blended.</summary>
    private const int Phases = 256;
    /// <summary>The filter passes this share of the lower side's band, to leave room for it to roll off.</summary>
    private const double Passband = 0.92;
    /// <summary>The Kaiser window's shape: higher rejects more and rolls off slower.</summary>
    private const double KaiserBeta = 7;

    private readonly float[] filters = new float[(Phases + 1) * Taps];
    private float[] history = new float[Taps + 4096];
    /// <summary>Where the next output sample falls, in history's samples.</summary>
    private double position;

    /// <param name="step">Input samples per output sample.</param>
    public Resampler(double step)
    {
        var cutoff = Passband * Math.Min(1, 1 / step);
        for (var phase = 0; phase <= Phases; phase++)
        {
            var filter = filters.AsSpan(phase * Taps, Taps);
            var sum = 0.0;
            for (var i = 0; i < Taps; i++)
            {
                var x = i - (DelayFrames - 1) - (double)phase / Phases;
                var value = cutoff * Sinc(cutoff * x) * Kaiser(x / DelayFrames);
                filter[i] = (float)value;
                sum += value;
            }
            // Every position lets the same level through, so a steady voice stays steady.
            for (var i = 0; i < Taps; i++) filter[i] = (float)(filter[i] / sum);
        }
    }

    /// <summary>How many new input samples <see cref="Process"/> needs for this many output samples.</summary>
    public int InputNeeded(int outputCount, double step) => (int)(position + outputCount * step);

    /// <param name="input">Exactly <see cref="InputNeeded"/> samples.</param>
    public void Process(ReadOnlySpan<float> input, Span<float> output, double step)
    {
        if (Taps + input.Length > history.Length) Array.Resize(ref history, (Taps + input.Length) * 2);
        input.CopyTo(history.AsSpan(Taps));
        for (var n = 0; n < output.Length; n++)
        {
            var at = position + n * step;
            var whole = (int)at;
            var phase = (at - whole) * Phases;
            var phaseBelow = (int)phase;
            var blend = (float)(phase - phaseBelow);
            var below = filters.AsSpan(phaseBelow * Taps, Taps);
            var above = filters.AsSpan((phaseBelow + 1) * Taps, Taps);
            var window = history.AsSpan(whole, Taps);
            var sum = 0f;
            for (var i = 0; i < Taps; i++) sum += window[i] * (below[i] + blend * (above[i] - below[i]));
            output[n] = sum;
        }
        position += output.Length * step - input.Length;
        history.AsSpan(input.Length, Taps).CopyTo(history);
    }

    private static double Sinc(double x) => x == 0 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);

    private static double Kaiser(double x) => Math.Abs(x) >= 1 ? 0 : BesselI0(KaiserBeta * Math.Sqrt(1 - x * x)) / BesselI0(KaiserBeta);

    private static double BesselI0(double x)
    {
        double sum = 1, term = 1;
        for (var k = 1; term > sum * 1e-12; k++)
        {
            term *= x / (2 * k) * (x / (2 * k));
            sum += term;
        }
        return sum;
    }
}
