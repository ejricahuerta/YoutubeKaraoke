namespace YouOke.Mic.Core.Tests;

public class SampleFormatTests
{
    [Theory]
    [InlineData(SampleEncoding.Int16, 1e-4)]
    [InlineData(SampleEncoding.Int24, 1e-6)]
    [InlineData(SampleEncoding.Int32, 1e-6)]
    [InlineData(SampleEncoding.Float32, 1e-6)]
    public void Reads_back_what_it_wrote(SampleEncoding encoding, double tolerance)
    {
        float[] voice = [0f, 0.5f, -0.5f, 0.999f, -1f, 0.001f, -0.001f];
        var format = new SampleFormat(48_000, 2, encoding);
        var bytes = new byte[voice.Length * format.BytesPerFrame];
        format.WriteStereo(voice, voice, bytes);
        var back = new float[voice.Length];
        format.ReadMono(bytes, back);
        for (var i = 0; i < voice.Length; i++) Assert.Equal(voice[i], back[i], tolerance);
    }

    [Theory]
    [InlineData(SampleEncoding.Int16)]
    [InlineData(SampleEncoding.Int24)]
    [InlineData(SampleEncoding.Int32)]
    [InlineData(SampleEncoding.Float32)]
    public void Too_loud_stays_at_full_scale_instead_of_wrapping_round(SampleEncoding encoding)
    {
        var format = new SampleFormat(48_000, 1, encoding);
        var bytes = new byte[2 * format.BytesPerFrame];
        format.WriteStereo([3f, -3f], [3f, -3f], bytes);
        var back = new float[2];
        format.ReadMono(bytes, back);
        Assert.Equal(1f, back[0], 1e-4);
        Assert.Equal(-1f, back[1], 1e-4);
    }

    [Fact]
    public void Sends_left_and_right_to_the_front_speakers_only()
    {
        var format = new SampleFormat(48_000, 4, SampleEncoding.Float32);
        var bytes = new byte[format.BytesPerFrame];
        format.WriteStereo([0.25f], [0.75f], bytes);
        Assert.Equal([0.25f, 0.75f, 0f, 0f], Enumerable.Range(0, 4).Select(i => BitConverter.ToSingle(bytes, i * 4)));
    }
}
