using System.Numerics;

namespace YouOke.Mic.Core;

/// <summary>
/// Times beeps from the speakers back to the mic: the whole mouth-to-speaker delay. The figure
/// means what clickDelaysMs's does in lib/domain/microphone.ts: from a beep leaving this app to
/// the start of it coming back through the mic. Finding the beeps is sturdier here, so that they
/// can be quiet and the room need not be: everything but their own pitch is filtered out, and
/// what counts is a sound that follows most of the beeps by the same time.
/// </summary>
public static class DelayMeasurement
{
    /// <summary>A beep heard later than this after it was played is a miss, not a delay.</summary>
    public const int MaxDelayMs = 500;

    /// <summary>A beep starts where it reaches this share of its loudest, as in the browser.</summary>
    private const float OnsetShareOfPeak = 0.25f;
    /// <summary>Quieter than this is silence, however quiet the rest is.</summary>
    private const float OnsetMinLevel = 0.0002f;
    /// <summary>A beep stands out from what else there is at its pitch by at least this much.</summary>
    private const float BeepAboveNoise = 8;
    /// <summary>After a beep starts, its ringing and the room's echo are not new beeps.</summary>
    private const int OnsetGapMs = 300;
    /// <summary>How far one beep may come from where most of them do.</summary>
    private const double SearchMs = 10;
    /// <summary>How much sound the filter looks at for each sample: longer hears quieter beeps, shorter times them better.</summary>
    private const double FilterSeconds = 0.004;
    private const double MsPerSecond = 1000;

    /// <summary>Where each beep starts in a track with nothing else in it, as sample indexes.</summary>
    public static List<int> FindOnsets(ReadOnlySpan<float> samples, int sampleRate)
    {
        var onsets = new List<int>();
        var threshold = Math.Max(OnsetMinLevel, Peak(samples) * OnsetShareOfPeak);
        var gap = (int)Math.Round(OnsetGapMs * sampleRate / MsPerSecond);
        for (var i = 0; i < samples.Length; i++)
        {
            if (Math.Abs(samples[i]) < threshold) continue;
            onsets.Add(i);
            i += gap;
        }
        return onsets;
    }

    /// <summary>
    /// How long after each beep it reached the mic, in ms. <paramref name="sent"/> is the beeps as
    /// they left for the speakers and <paramref name="heard"/> what the mic picked up, recorded
    /// side by side so their samples line up. A beep the mic missed is left out.
    /// </summary>
    public static List<double> BeepDelaysMs(ReadOnlySpan<float> sent, ReadOnlySpan<float> heard, int sampleRate)
    {
        // Both go through the same filter, so what it adds to the one is taken off with the other.
        var left = FindOnsets(BeepLevels(sent, sampleRate), sampleRate);
        var levels = BeepLevels(heard, sampleRate);
        var maxLag = (int)(MaxDelayMs * sampleRate / MsPerSecond);
        left.RemoveAll(at => at + maxLag > levels.Length);
        var delays = new List<double>();
        if (left.Count == 0) return delays;

        // The level at each delay, as most of the beeps have it: a sound that follows only one is not in it.
        var typical = new float[maxLag];
        var each = new float[left.Count];
        for (var lag = 0; lag < maxLag; lag++)
        {
            for (var n = 0; n < each.Length; n++) each[n] = levels[left[n] + lag];
            Array.Sort(each);
            typical[lag] = each[(each.Length - 1) / 2];
        }
        var noise = Math.Max(OnsetMinLevel, typical.Order().ElementAt(maxLag / 2) * BeepAboveNoise);
        if (Peak(typical) < noise) return delays;
        var usual = StartOf(typical);

        var around = (int)(SearchMs * sampleRate / MsPerSecond);
        var beep = (int)(BeepTrack.BeepSeconds * sampleRate);
        foreach (var at in left)
        {
            var from = Math.Max(0, usual - around);
            var window = levels.AsSpan(at + from, Math.Min(maxLag - from, 2 * around + beep));
            if (Peak(window) >= noise) delays.Add((from + StartOf(window)) * MsPerSecond / sampleRate);
        }
        return delays;
    }

    /// <summary>Back from the loudest point to where that sound began.</summary>
    private static int StartOf(ReadOnlySpan<float> levels)
    {
        var peak = Peak(levels);
        var at = levels.IndexOf(peak);
        while (at > 0 && levels[at - 1] >= peak * OnsetShareOfPeak) at--;
        return at;
    }

    private static float Peak(ReadOnlySpan<float> samples)
    {
        var peak = 0f;
        foreach (var sample in samples) peak = Math.Max(peak, Math.Abs(sample));
        return peak;
    }

    /// <summary>How much of the beeps' pitch there is just before each sample.</summary>
    private static float[] BeepLevels(ReadOnlySpan<float> samples, int sampleRate)
    {
        // Fades in and out (a Hann window), so a low rumble does not leak through its edges.
        var length = (int)(FilterSeconds * sampleRate);
        var cos = new float[length];
        var sin = new float[length];
        for (var i = 0; i < length; i++)
        {
            var weight = 2 * (1 - Math.Cos(2 * Math.PI * (i + 0.5) / length)) / length;
            var turn = 2 * Math.PI * BeepTrack.BeepHz * i / sampleRate;
            cos[i] = (float)(weight * Math.Cos(turn));
            sin[i] = (float)(weight * Math.Sin(turn));
        }
        var levels = new float[samples.Length];
        for (var at = length; at <= samples.Length; at++)
        {
            var window = samples.Slice(at - length, length);
            var x = Dot(window, cos);
            var y = Dot(window, sin);
            levels[at - 1] = MathF.Sqrt(x * x + y * y);
        }
        return levels;
    }

    private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var sums = Vector<float>.Zero;
        var i = 0;
        for (; i <= a.Length - Vector<float>.Count; i += Vector<float>.Count) sums += new Vector<float>(a[i..]) * new Vector<float>(b[i..]);
        var sum = Vector.Sum(sums);
        for (; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }
}

public sealed record DelaySummary(int Count, double MedianMs, double MinMs, double MaxMs)
{
    /// <summary>The delay barely changes from beep to beep, so a time further than this from the rest was some other sound.</summary>
    private const double AgreeWithinMs = 3;
    private const int MinAgreeing = 4;

    /// <summary>Null when the mic did not hear the beeps: none, or times that do not agree.</summary>
    public static DelaySummary? Of(IReadOnlyCollection<double> delaysMs)
    {
        if (delaysMs.Count == 0) return null;
        var middle = Median(delaysMs);
        var agreeing = delaysMs.Where(d => Math.Abs(d - middle) <= AgreeWithinMs).ToArray();
        return agreeing.Length < MinAgreeing ? null : new DelaySummary(agreeing.Length, Median(agreeing), agreeing.Min(), agreeing.Max());
    }

    private static double Median(IReadOnlyCollection<double> values)
    {
        var sorted = values.Order().ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}

/// <summary>The beeps the measurement plays: the same ones as measureDelay in lib/client/microphone-graph.ts.</summary>
public sealed class BeepTrack(int sampleRate, float level)
{
    public const int BeepCount = 6;
    private const double LeadInSeconds = 0.3;
    private const double GapSeconds = 0.8;
    public const double BeepSeconds = 0.02;
    public const double BeepHz = 1500;

    /// <summary>In samples, with time after the last beep for it to come back.</summary>
    public int Length { get; } = (int)((LeadInSeconds + BeepCount * GapSeconds + DelayMeasurement.MaxDelayMs / 1000.0) * sampleRate);

    /// <summary>Writes the part of the track that starts at sample <paramref name="from"/>.</summary>
    public void Fill(Span<float> samples, int from)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            var t = (double)(from + i) / sampleRate - LeadInSeconds;
            var n = Math.Floor(t / GapSeconds);
            var sinceBeep = t - n * GapSeconds;
            samples[i] = n is >= 0 and < BeepCount && sinceBeep < BeepSeconds ? level * (float)Math.Sin(2 * Math.PI * BeepHz * sinceBeep) : 0;
        }
    }
}
