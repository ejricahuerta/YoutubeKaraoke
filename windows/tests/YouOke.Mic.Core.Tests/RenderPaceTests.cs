namespace YouOke.Mic.Core.Tests;

public class RenderPaceTests
{
    [Fact]
    public void Quick_speakers_get_two_short_blocks_at_once() =>
        Assert.Equal(new RenderPace(2, 0), RenderPace.For(2));

    [Fact]
    public void A_TV_gets_one_long_block_at_the_last_safe_moment() =>
        Assert.Equal(new RenderPace(1, 6), RenderPace.For(10));
}
