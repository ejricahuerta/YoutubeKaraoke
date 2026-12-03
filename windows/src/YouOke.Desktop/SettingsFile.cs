using System.IO;
using YouOke.Mic.Core;

namespace YouOke.Desktop;

/// <summary>Where the app keeps its things on this PC. Only settings: the voice is never stored.</summary>
internal static class SettingsFile
{
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YouOke");
    private static readonly string MicPath = Path.Combine(Folder, "microphone.json");

    /// <summary>The site's cookies and storage: what makes this app the host of a session.</summary>
    public static string BrowserFolder { get; } = Path.Combine(Folder, "Browser");

    public static MicSettings Load()
    {
        try { return MicSettings.Parse(File.ReadAllText(MicPath)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new MicSettings(); }
    }

    /// <summary>A disk that will not take them costs only the settings: they are the defaults next time.</summary>
    public static void Save(MicSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            // Whole or not at all, so a crash half way does not lose them.
            var whole = MicPath + ".new";
            File.WriteAllText(whole, settings.Serialize());
            File.Move(whole, MicPath, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
