namespace YouOke.Mic.Core.Tests;

public class MicTextTests
{
    [Theory]
    [InlineData(AudioError.AccessDenied, MicStatus.Denied)]
    [InlineData(AudioError.NotFound, MicStatus.NoDevice)]
    [InlineData(AudioError.DeviceInvalidated, MicStatus.NoDevice)]
    [InlineData(AudioError.DeviceInUse, MicStatus.Busy)]
    [InlineData(unchecked((int)0x80004005), MicStatus.Unavailable)]
    public void Tells_a_refusal_from_a_missing_or_busy_device(int error, MicStatus status) => Assert.Equal(status, MicText.StatusOf(error));

    [Fact]
    public void Explains_every_problem_and_nothing_else()
    {
        foreach (var status in new[] { MicStatus.Denied, MicStatus.NoDevice, MicStatus.Busy, MicStatus.Unavailable }) Assert.NotEqual("", MicText.Problem(status));
        foreach (var status in new[] { MicStatus.Off, MicStatus.Starting, MicStatus.On }) Assert.Equal("", MicText.Problem(status));
    }

    [Fact]
    public void Says_the_delay_and_what_to_make_of_it()
    {
        Assert.Equal("42 ms (38–47 ms, 6 beeps). Singers won’t notice.", MicText.Delay(new DelaySummary(6, 42.4, 38.2, 46.9)));
        Assert.Contains("may notice", MicText.Delay(new DelaySummary(6, 85, 80, 95)));
        Assert.Contains("Too late", MicText.Delay(new DelaySummary(6, 160, 140, 210)));
        Assert.Contains("didn’t hear the beeps", MicText.Delay(null));
    }
}
