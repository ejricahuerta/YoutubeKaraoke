namespace YouOke.Mic.Core.Tests;

/// <summary>Starts from the cases in tests/domain/microphone.test.ts, so both apps' figures mean the same.</summary>
public class DelayMeasurementTests
{
    private const int Rate = 48_000;

    private static int Samples(double ms) => (int)Math.Round(ms * Rate / 1000);

    /// <summary>A quiet recording with a short loud burst at each of <paramref name="atMs"/>.</summary>
    private static float[] WithClicks(double lengthMs, double[] atMs, double level = 0.8, double noise = 0.001)
    {
        var samples = new float[Samples(lengthMs)];
        long seed = 1;
        for (var i = 0; i < samples.Length; i++)
        {
            seed = seed * 16807 % 2147483647;
            samples[i] = (float)((seed / 2147483647.0 - 0.5) * 2 * noise);
        }
        foreach (var at in atMs)
            for (var i = 0; i < Samples(10); i++) samples[Samples(at) + i] = (float)(level * Math.Sin(2 * Math.PI * 1500 * i / Rate));
        return samples;
    }

    [Fact]
    public void Finds_where_each_burst_starts_once_per_burst()
    {
        var onsets = DelayMeasurement.FindOnsets(WithClicks(3000, [500, 1500, 2500]), Rate);
        Assert.Equal([500, 1500, 2500], onsets.Select(i => (int)Math.Round(i * 1000.0 / Rate)));
    }

    [Fact]
    public void Finds_nothing_in_silence() =>
        Assert.Empty(DelayMeasurement.FindOnsets(new float[Samples(1000)], Rate));

    [Fact]
    public void Measures_how_long_after_each_beep_the_mic_heard_it()
    {
        var sent = WithClicks(4000, [500, 1500, 2500]);
        var heard = WithClicks(4000, [620, 1622, 2619], level: 0.05);
        Assert.Equal([120, 122, 119], DelayMeasurement.BeepDelaysMs(sent, heard, Rate).Select(d => (int)Math.Round(d)));
    }

    [Fact]
    public void Skips_a_beep_the_mic_did_not_hear_rather_than_pairing_it_with_the_next()
    {
        var sent = WithClicks(4000, [500, 1500, 2500]);
        var heard = WithClicks(4000, [620, 2621], level: 0.05);
        Assert.Equal([120, 121], DelayMeasurement.BeepDelaysMs(sent, heard, Rate).Select(d => (int)Math.Round(d)));
    }

    [Fact]
    public void Tells_apart_delays_of_a_few_milliseconds()
    {
        var sent = WithClicks(2000, [500]);
        var heard = WithClicks(2000, [507.5], level: 0.1);
        Assert.Equal(7.5, Assert.Single(DelayMeasurement.BeepDelaysMs(sent, heard, Rate)), 0.2);
    }

    [Fact]
    public void Finds_quiet_beeps_under_rumble_louder_than_they_are()
    {
        var sent = WithClicks(4000, [500, 1500, 2500]);
        var heard = WithClicks(4000, [530, 1530, 2530], level: 0.01);
        for (var i = 0; i < heard.Length; i++) heard[i] += 0.02f * (float)Math.Sin(2 * Math.PI * 70 * i / Rate);
        Assert.All(DelayMeasurement.BeepDelaysMs(sent, heard, Rate), d => Assert.Equal(30, d, 1.0));
        Assert.Equal(3, DelayMeasurement.BeepDelaysMs(sent, heard, Rate).Count);
    }

    [Fact]
    public void Is_not_thrown_by_louder_sounds_in_the_room()
    {
        var sent = WithClicks(5000, [500, 1300, 2100, 2900, 3700]);
        var heard = WithClicks(5000, [530, 1330, 2130, 2930, 3730], level: 0.05);
        // Someone talking or knocking: louder than the beeps, also just before one, at no steady beat.
        foreach (var at in new[] { 515, 1150, 1480, 2400, 2990, 3600 })
            for (var i = 0; i < Samples(40); i++) heard[Samples(at) + i] += (float)(0.3 * Math.Sin(2 * Math.PI * 1450 * i / Rate));
        var summary = DelaySummary.Of(DelayMeasurement.BeepDelaysMs(sent, heard, Rate));
        Assert.NotNull(summary);
        Assert.Equal(30, summary.MedianMs, 1.0);
    }

    [Fact]
    public void Hears_no_beeps_in_noise_alone()
    {
        var sent = WithClicks(5000, [500, 1300, 2100, 2900, 3700]);
        Assert.Null(DelaySummary.Of(DelayMeasurement.BeepDelaysMs(sent, WithClicks(5000, [], noise: 0.1), Rate)));
        Assert.Null(DelaySummary.Of(DelayMeasurement.BeepDelaysMs(sent, new float[sent.Length], Rate)));
    }

    [Fact]
    public void Hears_no_beeps_in_people_talking()
    {
        var beeps = new BeepTrack(Rate, level: 0.5f);
        var sent = new float[beeps.Length];
        beeps.Fill(sent, 0);
        var mistaken = 0;
        for (var seed = 0; seed < 50; seed++)
        {
            // Bursts of sound at about the beeps' pitch, as loud and as long as they come.
            var random = new Random(seed);
            var heard = new float[sent.Length];
            for (var at = 0; at < heard.Length;)
            {
                var length = random.Next(Samples(20), Samples(200));
                var level = 0.02 * random.NextDouble() * random.NextDouble();
                var hz = 1500 + random.Next(-150, 150);
                for (var i = 0; i < length && at + i < heard.Length; i++)
                    heard[at + i] = (float)(level * Math.Sin(Math.PI * i / length) * Math.Sin(2 * Math.PI * hz * i / Rate) + 0.0003 * (random.NextDouble() - 0.5));
                at += length;
            }
            if (DelaySummary.Of(DelayMeasurement.BeepDelaysMs(sent, heard, Rate)) is not null) mistaken++;
        }
        Assert.InRange(mistaken, 0, 1);
    }

    [Fact]
    public void Does_not_take_a_noisy_room_for_a_beep()
    {
        // What a mic that cannot hear the speakers gives: "beeps" at any old time.
        Assert.Null(DelaySummary.Of([8.8, 264.4, 143.6, 90, 201, 37]));
        Assert.Null(DelaySummary.Of([296]));
        Assert.Null(DelaySummary.Of([21.8, 296.0]));
    }

    [Fact]
    public void Leaves_out_a_stray_sound_among_beeps_that_agree() =>
        Assert.Equal(new DelaySummary(5, 12, 11, 13), DelaySummary.Of([12, 11, 13, 12, 12, 180]));

    [Fact]
    public void Summarizes_as_the_median_the_spread_and_the_count()
    {
        Assert.Equal(new DelaySummary(5, 12, 11, 14), DelaySummary.Of([13, 11, 12, 14, 11.5]));
        Assert.Equal(new DelaySummary(4, 101.5, 100, 103), DelaySummary.Of([100, 101, 102, 103]));
        Assert.Null(DelaySummary.Of([]));
    }

    [Fact]
    public void Beeps_are_spaced_out_and_leave_time_for_the_last_to_come_back()
    {
        var beeps = new BeepTrack(Rate, level: 0.5f);
        var sent = new float[beeps.Length];
        beeps.Fill(sent, 0);
        var onsets = DelayMeasurement.FindOnsets(sent, Rate);
        Assert.Equal(BeepTrack.BeepCount, onsets.Count);
        Assert.True(sent.Length - onsets[^1] >= DelayMeasurement.MaxDelayMs * Rate / 1000);
        Assert.Equal(0.5f, sent.Max(), 0.02f);
    }

    [Fact]
    public void Beeps_come_out_the_same_whatever_the_block_size()
    {
        var beeps = new BeepTrack(Rate, level: 0.5f);
        var whole = new float[beeps.Length];
        beeps.Fill(whole, 0);
        var inBlocks = new float[beeps.Length];
        for (var at = 0; at < inBlocks.Length; at += 97) beeps.Fill(inBlocks.AsSpan(at, Math.Min(97, inBlocks.Length - at)), at);
        Assert.Equal(whole, inBlocks);
    }
}
