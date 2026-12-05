namespace YouOke.Mic.Core.Tests;

public class SiteTests
{
    private static readonly Site Live = Site.FromArguments([]);

    [Theory]
    [InlineData("https://youtube-karaoke-nu.vercel.app/s/ABC234", LinkTarget.Here)]
    [InlineData("https://YouTube-Karaoke-nu.vercel.app/privacy", LinkTarget.Here)]
    [InlineData("http://youtube-karaoke-nu.vercel.app/", LinkTarget.Browser)]
    [InlineData("https://youtube-karaoke-nu.vercel.app.example.com/", LinkTarget.Browser)]
    [InlineData("https://www.youtube.com/watch?v=x", LinkTarget.Browser)]
    [InlineData("file:///C:/Windows/System32/calc.exe", LinkTarget.Nowhere)]
    [InlineData("ms-settings:privacy", LinkTarget.Nowhere)]
    [InlineData("javascript:alert(1)", LinkTarget.Nowhere)]
    [InlineData("", LinkTarget.Nowhere)]
    public void Keeps_its_own_pages_and_hands_other_web_pages_to_the_browser(string address, LinkTarget target) => Assert.Equal(target, Live.TargetOf(address));

    [Fact]
    public void Can_show_a_developers_own_copy()
    {
        var site = Site.FromArguments(["--site", "http://localhost:3000"]);
        Assert.Equal(new Uri("http://localhost:3000/"), site.Home);
        Assert.Equal(LinkTarget.Here, site.TargetOf("http://localhost:3000/s/ABC234"));
        Assert.Equal(LinkTarget.Browser, site.TargetOf("http://localhost:3001/"));
    }

    [Theory]
    [InlineData("--site")]
    [InlineData("--site", "nonsense")]
    [InlineData("--site", "file:///C:/page.html")]
    public void Ignores_an_address_it_cannot_show(params string[] arguments) => Assert.Equal(new Uri(Site.DefaultAddress), Site.FromArguments(arguments).Home);
}
