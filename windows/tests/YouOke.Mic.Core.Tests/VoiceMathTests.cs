namespace YouOke.Mic.Core.Tests;

/// <summary>The same sums as lib/domain/microphone.ts.</summary>
public class VoiceMathTests
{
    [Fact]
    public void A_slider_is_silent_at_0_full_at_100_and_gentle_in_between()
    {
        Assert.Equal(0, VoiceMath.PercentToGain(0));
        Assert.Equal(1, VoiceMath.PercentToGain(100));
        Assert.Equal(0.25, VoiceMath.PercentToGain(50));
        Assert.Equal(2, VoiceMath.PercentToGain(100, VoiceMath.MicGainMax));
    }

    [Fact]
    public void The_echo_never_feeds_back_so_much_that_it_keeps_growing()
    {
        Assert.Equal(0, VoiceMath.EchoFeedbackGain(0));
        Assert.Equal(0.7, VoiceMath.EchoFeedbackGain(100), 1e-9);
    }

    [Fact]
    public void A_bigger_room_rings_for_longer()
    {
        Assert.Equal(0.4, VoiceMath.ReverbDecaySeconds(0), 1e-9);
        Assert.Equal(1.84, VoiceMath.ReverbDecaySeconds(40), 1e-9);
        Assert.Equal(4, VoiceMath.ReverbDecaySeconds(100), 1e-9);
    }

    [Fact]
    public void A_room_is_noise_that_fades_out_over_its_length()
    {
        var impulse = VoiceMath.ReverbImpulse(1000, 2, () => 1);
        Assert.Equal(2000, impulse.Length);
        Assert.Equal(1f, impulse[0]);
        Assert.Equal(0.125f, impulse[1000], 1e-3f);
        Assert.True(impulse[1999] < 1e-6f);
        Assert.Equal(-1f, VoiceMath.ReverbImpulse(100, 1, () => 0)[0]);
    }

    [Fact]
    public void The_level_meter_reads_nothing_for_silence_and_full_for_full_scale()
    {
        Assert.Equal(0, VoiceMath.MeterLevel([]));
        Assert.Equal(0, VoiceMath.MeterLevel(new float[128]));
        Assert.Equal(1, VoiceMath.MeterLevel(Enumerable.Repeat(1f, 128).ToArray()));
        Assert.Equal(0.5, VoiceMath.MeterLevel(Enumerable.Repeat(0.0316228f, 128).ToArray()), 1e-3); // -30 dB of 60
    }
}
