namespace YouOke.Mic.Core.Tests;

public class ClockBridgeTests
{
    private const int Rate = 48_000;
    private const int Period = 96; // 2 ms

    /// <summary>Runs a mic and speakers with their own clocks side by side, and returns what the speakers got.</summary>
    private static (float[] Output, ClockBridge Bridge) Run(
        Func<double, float> voice, double seconds, double inputRate = Rate, double outputRate = Rate,
        int nominalInput = Rate, int nominalOutput = Rate, int capturePeriod = Period, int renderPeriod = Period,
        double stallAt = double.NaN, double stallSeconds = 0)
    {
        var bridge = new ClockBridge(nominalInput, nominalOutput, capturePeriod, marginMs: 0.5);
        var output = new float[(int)(seconds * outputRate) / renderPeriod * renderPeriod];
        var input = new float[capturePeriod];
        long captured = 0;
        for (var at = 0; at < output.Length; at += renderPeriod)
        {
            var now = at / outputRate;
            var isStalled = now >= stallAt && now < stallAt + stallSeconds;
            while (!isStalled && (captured + capturePeriod) / inputRate <= now)
            {
                for (var i = 0; i < input.Length; i++) input[i] = voice((captured + i) / inputRate);
                bridge.Write(input);
                captured += capturePeriod;
            }
            bridge.Read(output.AsSpan(at, renderPeriod));
        }
        return (output, bridge);
    }

    private static float Tone(double t) => (float)(0.5 * Math.Sin(2 * Math.PI * 440 * t));

    /// <summary>The largest step between neighbours beyond what a 440 Hz tone makes: a click.</summary>
    private static double WorstStep(ReadOnlySpan<float> samples)
    {
        var worst = 0.0;
        for (var i = 1; i < samples.Length; i++) worst = Math.Max(worst, Math.Abs(samples[i] - samples[i - 1]));
        return worst;
    }

    private static readonly double ToneStep = 0.5 * 2 * Math.PI * 440 / Rate;

    [Fact]
    public void Passes_the_voice_through_unchanged_when_both_sides_agree()
    {
        var (output, bridge) = Run(Tone, seconds: 2);
        var settled = output.AsSpan(Rate);
        Assert.Equal(0, bridge.Underruns);
        Assert.InRange(WorstStep(settled), 0, ToneStep * 1.05);
        Assert.Equal(0.5, settled.ToArray().Max(), 0.01);
    }

    [Fact]
    public void Holds_back_no_more_than_a_packet_and_the_margin()
    {
        // A click that is easy to find: how late does it come out?
        var (output, _) = Run(t => Math.Abs(t - 1.5) < 0.5 / Rate ? 1f : 0f, seconds: 2);
        var loudest = Array.IndexOf(output, output.Max());
        var delayMs = (loudest - 1.5 * Rate) * 1000 / Rate;
        Assert.InRange(delayMs, 0, 2 /* packet */ + 2 /* packet boundary */ + 0.5 /* margin */ + 0.5 /* resampler */);
    }

    [Theory]
    [InlineData(1.0003)]
    [InlineData(0.9997)]
    public void Keeps_up_with_a_mic_whose_clock_runs_fast_or_slow(double drift)
    {
        var (output, bridge) = Run(Tone, seconds: 120, inputRate: Rate * drift);
        // It may need a moment to learn the margin these clocks need, but not for long.
        var settled = output.AsSpan(Rate * 60);
        Assert.InRange(WorstStep(settled), 0, ToneStep * 1.05);
        Assert.InRange(bridge.HeldMs, 0, 6);
    }

    [Theory]
    [InlineData(44_100, 48_000)]
    [InlineData(48_000, 44_100)]
    [InlineData(16_000, 48_000)]
    public void Converts_between_sample_rates(int input, int output)
    {
        var (samples, bridge) = Run(Tone, seconds: 4, inputRate: input, outputRate: output, nominalInput: input, nominalOutput: output, capturePeriod: input / 500, renderPeriod: output / 500);
        var settled = samples.AsSpan(output * 2);
        Assert.Equal(0, bridge.Underruns);
        Assert.Equal(0.5, settled.ToArray().Max(), 0.01);
        var rising = 0;
        for (var i = 1; i < settled.Length; i++) if (settled[i - 1] < 0 && settled[i] >= 0) rising++;
        Assert.Equal(440.0 * settled.Length / output, rising, 2.0);
    }

    [Fact]
    public void Is_silent_until_the_mic_has_sent_enough()
    {
        var bridge = new ClockBridge(Rate, Rate, Period, marginMs: 0.5);
        var output = new float[Period];
        Array.Fill(output, 1f);
        bridge.Read(output);
        Assert.All(output, s => Assert.Equal(0, s));
        Assert.Equal(0, bridge.Underruns);
    }

    [Fact]
    public void Goes_back_to_a_short_delay_after_the_mic_stalls()
    {
        var (_, bridge) = Run(Tone, seconds: 10, stallAt: 3, stallSeconds: 0.1);
        Assert.True(bridge.Underruns > 0);
        Assert.InRange(bridge.HeldMs, 0, 4);
    }

    [Fact]
    public void Never_grows_the_delay_without_limit_when_the_speakers_stop_reading()
    {
        var bridge = new ClockBridge(Rate, Rate, Period, marginMs: 0.5);
        var block = new float[Period];
        for (var i = 0; i < 5000; i++) bridge.Write(block); // 10 s with nobody reading
        for (var i = 0; i < 1000; i++)
        {
            bridge.Write(block);
            bridge.Read(block);
        }
        Assert.InRange(bridge.HeldMs, 0, 4);
    }

    [Fact]
    public void Does_not_allocate_once_running()
    {
        var bridge = new ClockBridge(Rate, 44_100, Period, marginMs: 0.5);
        var input = new float[Period];
        var output = new float[88];
        for (var i = 0; i < 100; i++) { bridge.Write(input); bridge.Read(output); }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) { bridge.Write(input); bridge.Read(output); }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
