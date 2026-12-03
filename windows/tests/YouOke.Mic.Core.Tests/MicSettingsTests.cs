namespace YouOke.Mic.Core.Tests;

public class MicSettingsTests
{
    [Fact]
    public void Starts_with_the_same_sound_as_the_browser()
    {
        // DEFAULT_MIC_SETTINGS in lib/domain/microphone.ts.
        var d = new MicSettings();
        Assert.Equal((80, 30, 180, 30, 25, 40), (d.MicVolume, d.EchoLevel, d.EchoDelayMs, d.EchoRepeats, d.ReverbLevel, d.RoomSize));
        Assert.Null(d.InputId);
        Assert.Null(d.OutputId);
        Assert.Equal(d, MicSettings.Parse(null));
    }

    [Fact]
    public void Reads_back_what_was_saved()
    {
        var saved = new MicSettings { InputId = "usb-mic", OutputId = "tv", EchoLevel = 55, RoomSize = 90 };
        Assert.Equal(saved, MicSettings.Parse(saved.Serialize()));
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{ "inputId": 7, "micVolume": "loud" }""")]
    public void Falls_back_to_the_defaults_for_bad_data(string json) => Assert.Equal(new MicSettings(), MicSettings.Parse(json));

    [Fact]
    public void Keeps_what_is_good_beside_something_bad() =>
        Assert.Equal(new MicSettings { RoomSize = 70 }, MicSettings.Parse("""{ "micVolume": "loud", "roomSize": 70 }"""));

    [Fact]
    public void Keeps_levels_inside_0_to_100_and_the_echo_delay_inside_its_range()
    {
        var parsed = MicSettings.Parse("""{ "micVolume": 250, "echoLevel": -5, "reverbLevel": 33.6, "echoDelayMs": 5, "echoRepeats": 1000 }""");
        Assert.Equal((100, 0, 34, MicSettings.EchoDelayMinMs, 100), (parsed.MicVolume, parsed.EchoLevel, parsed.ReverbLevel, parsed.EchoDelayMs, parsed.EchoRepeats));
        Assert.Equal(MicSettings.EchoDelayMaxMs, MicSettings.Parse("""{ "echoDelayMs": 99999 }""").EchoDelayMs);
    }

    [Fact]
    public void Back_to_the_default_sound_keeps_the_devices()
    {
        var changed = new MicSettings { InputId = "usb-mic", OutputId = "tv", MicVolume = 10, EchoLevel = 90 };
        Assert.Equal(new MicSettings { InputId = "usb-mic", OutputId = "tv" }, changed.WithDefaultSound());
    }
}
