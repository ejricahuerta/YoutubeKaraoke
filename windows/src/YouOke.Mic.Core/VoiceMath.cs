namespace YouOke.Mic.Core;

/// <summary>
/// The sums behind the echo, the reverb and the level meter: those of lib/domain/microphone.ts,
/// with the same numbers, so a setting sounds the same here as in the browser.
/// </summary>
public static class VoiceMath
{
    /// <summary>Below 1, so every repeat is quieter than the one before and the echo dies away.</summary>
    private const double EchoFeedbackMax = 0.7;
    private const double ReverbDecayMinSeconds = 0.4;
    public const double ReverbDecayMaxSeconds = 4;
    /// <summary>How sharply the reverb's tail fades: higher is a drier room.</summary>
    private const double ReverbFadePower = 3;
    /// <summary>The mic volume slider goes up to twice the mic's own level, for quiet mics.</summary>
    public const double MicGainMax = 2;
    /// <summary>Anything quieter than this reads as nothing on the level meter.</summary>
    private const double MeterFloorDb = -60;

    /// <summary>A 0-100 slider as a gain, on a curve that sounds even to the ear.</summary>
    public static double PercentToGain(int value, double max = 1) => max * Math.Pow((double)value / MicSettings.PercentMax, 2);

    /// <summary>How much of each echo goes round again.</summary>
    public static double EchoFeedbackGain(int repeats) => (double)repeats / MicSettings.PercentMax * EchoFeedbackMax;

    public static double ReverbDecaySeconds(int roomSize) =>
        ReverbDecayMinSeconds + (ReverbDecayMaxSeconds - ReverbDecayMinSeconds) * roomSize / MicSettings.PercentMax;

    /// <summary>One channel of a room's echo: noise that fades out over <paramref name="seconds"/>.</summary>
    /// <param name="random">Gives 0 to 1.</param>
    public static float[] ReverbImpulse(int sampleRate, double seconds, Func<double> random)
    {
        var samples = new float[Math.Max(1, (int)Math.Round(sampleRate * seconds))];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = (float)((random() * 2 - 1) * Math.Pow(1 - (double)i / samples.Length, ReverbFadePower));
        return samples;
    }

    /// <summary>How loud a block of samples (-1 to 1) is, as 0-1 for the level meter.</summary>
    public static double MeterLevel(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty) return 0;
        var sum = 0.0;
        foreach (var sample in samples) sum += (double)sample * sample;
        var rms = Math.Sqrt(sum / samples.Length);
        return rms == 0 ? 0 : Math.Clamp((20 * Math.Log10(rms) - MeterFloorDb) / -MeterFloorDb, 0, 1);
    }
}
