namespace YouOke.Mic.Core;

public enum LinkTarget { Here, Browser, Nowhere }

/// <summary>The YouOke site the app shows, and where a link in it opens.</summary>
public sealed class Site(Uri home)
{
    /// <summary>Where the site is deployed: the repository's homepage on GitHub.</summary>
    public const string DefaultAddress = "https://youtube-karaoke-nu.vercel.app/";
    /// <summary>Shows another copy of the site, such as a developer's own: --site http://localhost:3000</summary>
    private const string SiteOption = "--site";

    public Uri Home { get; } = home;

    public static Site FromArguments(IReadOnlyList<string> arguments)
    {
        for (var i = 0; i + 1 < arguments.Count; i++)
            if (arguments[i] == SiteOption && Uri.TryCreate(arguments[i + 1], UriKind.Absolute, out var address) && IsWeb(address))
                return new Site(address);
        return new Site(new Uri(DefaultAddress));
    }

    /// <summary>The site's own pages stay in the app; other web pages open in the person's browser; anything else is not opened.</summary>
    public LinkTarget TargetOf(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var link) || !IsWeb(link)) return LinkTarget.Nowhere;
        return Owns(link) ? LinkTarget.Here : LinkTarget.Browser;
    }

    private bool Owns(Uri link) => Uri.Compare(link, Home, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

    private static bool IsWeb(Uri address) => address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp;
}
