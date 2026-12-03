namespace YouOke.Mic.Core;

public enum MicStatus { Off, Starting, On, Denied, NoDevice, Busy, Unavailable }

/// <summary>What the app says about the microphone, in the words of lib/domain/microphone.ts where they fit.</summary>
public static class MicText
{
    /// <summary>Singers start to hear their own voice as late from about here.</summary>
    private const double NoticeableMs = 50;
    /// <summary>Past this, singers hear their voice come back as a separate echo and lose time.</summary>
    private const double TooLateMs = 100;

    public static MicStatus StatusOf(int error) => error switch
    {
        AudioError.AccessDenied => MicStatus.Denied,
        AudioError.NotFound or AudioError.DeviceInvalidated => MicStatus.NoDevice,
        AudioError.DeviceInUse or AudioError.EndpointCreateFailed => MicStatus.Busy,
        _ => MicStatus.Unavailable,
    };

    /// <summary>What to do about a status; "" when there is nothing to say.</summary>
    public static string Problem(MicStatus status) => status switch
    {
        MicStatus.Denied => "Windows blocked the microphone. Turn it on for desktop apps in Settings > Privacy & security > Microphone.",
        MicStatus.NoDevice => "The microphone or the speakers are not there. Plug them in, or pick others. It comes back on by itself.",
        MicStatus.Busy => "Another app has the microphone or the speakers to itself. Close it, and it comes back on by itself.",
        MicStatus.Unavailable => "These devices can’t be used here. Pick others.",
        _ => "",
    };

    public static string Short(MicStatus status) => status switch
    {
        MicStatus.Off => "Off",
        MicStatus.Starting => "Starting…",
        MicStatus.On => "On",
        _ => "Not working",
    };

    /// <summary>What the delay measurement found.</summary>
    public static string Delay(DelaySummary? summary)
    {
        if (summary is null) return "The mic didn’t hear the beeps. Turn the speakers up and hold the mic near them.";
        var verdict = summary.MedianMs <= NoticeableMs ? "Singers won’t notice." : summary.MedianMs <= TooLateMs ? "Singers may notice." : "Too late to sing along comfortably.";
        return $"{summary.MedianMs:0} ms ({summary.MinMs:0}–{summary.MaxMs:0} ms, {summary.Count} beeps). {verdict}";
    }
}
