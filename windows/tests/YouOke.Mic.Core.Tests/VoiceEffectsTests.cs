namespace YouOke.Mic.Core.Tests;

public class VoiceEffectsTests
{
    private const int Rate = 48_000;
    /// <summary>The volume slider's gain at 71 is 2 × 0.71².</summary>
    private const double Gain71 = 1.0082;

    private static readonly MicSettings Dry = new() { MicVolume = 71, EchoLevel = 0, ReverbLevel = 0 };

    /// <summary>Settings already settled in, as after a second of singing.</summary>
    private static VoiceEffects Settled(MicSettings settings)
    {
        var effects = new VoiceEffects(Rate, new Random(1));
        effects.Apply(settings);
        effects.Process(new float[Rate], new float[Rate], new float[Rate]);
        return effects;
    }

    private static (float[] Left, float[] Right) Run(VoiceEffects effects, float[] voice, int block = 96)
    {
        var left = new float[voice.Length];
        var right = new float[voice.Length];
        for (var at = 0; at < voice.Length; at += block)
        {
            var n = Math.Min(block, voice.Length - at);
            effects.Process(voice.AsSpan(at, n), left.AsSpan(at, n), right.AsSpan(at, n));
        }
        return (left, right);
    }

    private static float[] Tone(double hz, double seconds, double level = 0.1)
    {
        var samples = new float[(int)(seconds * Rate)];
        for (var i = 0; i < samples.Length; i++) samples[i] = (float)(level * Math.Sin(2 * Math.PI * hz * i / Rate));
        return samples;
    }

    private static float[] Click(double seconds)
    {
        var samples = new float[(int)(seconds * Rate)];
        samples[0] = 1;
        return samples;
    }

    private static double Rms(ReadOnlySpan<float> samples)
    {
        var sum = 0.0;
        foreach (var s in samples) sum += (double)s * s;
        return Math.Sqrt(sum / samples.Length);
    }

    [Fact]
    public void The_voice_itself_goes_straight_through_with_no_delay()
    {
        var (left, right) = Run(Settled(Dry), Click(0.1));
        Assert.Equal(0, Array.IndexOf(left, left.Max()));
        Assert.Equal(Gain71, left[0], 0.02);
        Assert.Equal(left, right);
    }

    [Fact]
    public void Keeps_the_voice_and_cuts_the_rumble()
    {
        var voice = Run(Settled(Dry), Tone(440, 1)).Left;
        Assert.Equal(0.1 * Gain71 / Math.Sqrt(2), Rms(voice.AsSpan(Rate / 2)), 0.002);
        var rumble = Run(Settled(Dry), Tone(25, 1)).Left;
        Assert.InRange(Rms(rumble.AsSpan(Rate / 2)), 0, 0.1 * 0.15);
    }

    [Fact]
    public void Echoes_come_back_after_the_delay_each_quieter_than_the_last()
    {
        var settings = Dry with { EchoLevel = 50, EchoDelayMs = 200, EchoRepeats = 100 };
        var (left, _) = Run(Settled(settings), Click(0.7));
        Assert.Equal(Gain71 * 0.25, left[Rate / 5], 0.01);
        Assert.Equal(Gain71 * 0.25 * 0.7, left[2 * Rate / 5], 0.01);
        Assert.Equal(Gain71 * 0.25 * 0.49, left[3 * Rate / 5], 0.01);
        Assert.InRange(Rms(left.AsSpan(Rate / 10, Rate / 20)), 0, 0.002);
    }

    [Fact]
    public void Reverb_rings_for_the_rooms_length_differently_in_each_ear()
    {
        var settings = Dry with { ReverbLevel = 100, RoomSize = 0 }; // 0.4 s
        var (left, right) = Run(Settled(settings), Click(1));
        Assert.True(Rms(left.AsSpan(Rate / 20, Rate / 20)) > 10 * Rms(left.AsSpan((int)(0.35 * Rate), Rate / 20)));
        Assert.InRange(Rms(left.AsSpan(Rate / 2)), 0, 1e-6);
        Assert.NotEqual(left[5000], right[5000]);
    }

    [Fact]
    public void Reverb_is_as_loud_as_the_browsers()
    {
        // Web Audio scales a room so that, over its length, its RMS is 0.00125 at 44.1 kHz.
        var settings = Dry with { ReverbLevel = 100, RoomSize = 0 };
        var (left, _) = Run(Settled(settings), Click(0.4));
        Assert.Equal(Gain71 * 0.00125 * 44100 / 48000, Rms(left.AsSpan(256)), 0.0001); // past the voice itself
    }

    [Fact]
    public void Sounds_the_same_whatever_the_block_size()
    {
        var settings = new MicSettings();
        var voice = Tone(330, 1.5);
        var small = Run(Settled(settings), voice, block: 37).Left;
        var big = Run(Settled(settings), voice, block: 480).Left;
        for (var i = 0; i < voice.Length; i++) Assert.Equal(small[i], big[i], 1e-6f);
    }

    [Fact]
    public void Comes_in_gently_and_changes_without_a_click()
    {
        var effects = new VoiceEffects(Rate, new Random(1));
        effects.Apply(Dry);
        Assert.InRange(Run(effects, Tone(440, 0.001, 0.5)).Left.Max(Math.Abs), 0, 0.03);

        var settled = Settled(Dry);
        Run(settled, Tone(440, 1));
        settled.Apply(Dry with { MicVolume = 0 });
        var fading = Run(settled, Tone(440, 1)).Left;
        for (var i = 1; i < fading.Length; i++) Assert.InRange(Math.Abs(fading[i] - fading[i - 1]), 0, 0.01);
        Assert.InRange(Rms(fading.AsSpan(Rate / 2)), 0, 1e-5);
    }

    [Fact]
    public void Changing_the_room_while_singing_makes_no_sound_much_louder_than_the_singing()
    {
        var settings = new MicSettings { ReverbLevel = 100 };
        var effects = Settled(settings);
        var before = Run(effects, Tone(440, 1)).Left.Max(Math.Abs);
        for (var size = 0; size <= 100; size += 20)
        {
            effects.Apply(settings with { RoomSize = size });
            Assert.InRange(Run(effects, Tone(440, 0.2)).Left.Max(Math.Abs), 0, before * 1.5f);
        }
    }

    [Fact]
    public void The_meter_follows_the_voice_after_the_volume_slider()
    {
        var effects = Settled(Dry);
        Assert.Equal(0, effects.ReadLevel());
        Run(effects, Tone(440, 0.5));
        Assert.InRange(effects.ReadLevel(), 0.5, 0.7); // 0.07 RMS is -23 dB: 0.62
    }

    [Fact]
    public void Works_without_allocating_and_well_within_a_blocks_time()
    {
        var effects = Settled(new MicSettings { RoomSize = 100, ReverbLevel = 100 });
        var voice = Tone(440, 0.002);
        var left = new float[voice.Length];
        var right = new float[voice.Length];
        for (var i = 0; i < 100; i++) effects.Process(voice, left, right);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var i = 0; i < 1000; i++) effects.Process(voice, left, right); // 2 s of sound
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        Assert.InRange(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds, 0, 1);
    }
}
