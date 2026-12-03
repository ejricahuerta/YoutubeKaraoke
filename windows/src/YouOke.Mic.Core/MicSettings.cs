using System.Text.Json;
using System.Text.Json.Nodes;

namespace YouOke.Mic.Core;

/// <summary>
/// The singer's choices, kept between runs. The sound's names, ranges and defaults are those of
/// MicSettings in lib/domain/microphone.ts, so both apps sound the same. On or off is not here:
/// the mic is off whenever the app starts, so it never squeals unasked.
/// </summary>
public sealed record MicSettings
{
    public const int PercentMax = 100;
    public const int EchoDelayMinMs = 60;
    public const int EchoDelayMaxMs = 600;

    /// <summary>Null for Windows' default microphone.</summary>
    public string? InputId { get; init; }
    /// <summary>Null for Windows' default speakers, where the video plays too.</summary>
    public string? OutputId { get; init; }
    /// <summary>0-100, as are all the levels.</summary>
    public int MicVolume { get; init; } = 80;
    public int EchoLevel { get; init; } = 30;
    /// <summary>Time between echoes.</summary>
    public int EchoDelayMs { get; init; } = 180;
    /// <summary>How long the echo keeps repeating.</summary>
    public int EchoRepeats { get; init; } = 30;
    public int ReverbLevel { get; init; } = 25;
    /// <summary>0 is a small room, 100 a big hall.</summary>
    public int RoomSize { get; init; } = 40;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string Serialize() => JsonSerializer.Serialize(this, Json);

    /// <summary>The saved JSON as settings; anything missing or wrong takes its default.</summary>
    public static MicSettings Parse(string? json)
    {
        var d = new MicSettings();
        JsonObject? saved = null;
        try { saved = JsonNode.Parse(json ?? "null") as JsonObject; }
        catch (JsonException) { } // bad data: the defaults
        if (saved is null) return d;

        int Number(string name, int min, int max, int fallback) =>
            saved[name] is JsonValue value && value.TryGetValue<double>(out var number) ? (int)Math.Round(Math.Clamp(number, min, max)) : fallback;
        int Percent(string name, int fallback) => Number(name, 0, PercentMax, fallback);
        string? Text(string name) => saved[name] is JsonValue value && value.TryGetValue<string>(out var text) && text != "" ? text : null;

        return new MicSettings
        {
            InputId = Text("inputId"),
            OutputId = Text("outputId"),
            MicVolume = Percent("micVolume", d.MicVolume),
            EchoLevel = Percent("echoLevel", d.EchoLevel),
            EchoDelayMs = Number("echoDelayMs", EchoDelayMinMs, EchoDelayMaxMs, d.EchoDelayMs),
            EchoRepeats = Percent("echoRepeats", d.EchoRepeats),
            ReverbLevel = Percent("reverbLevel", d.ReverbLevel),
            RoomSize = Percent("roomSize", d.RoomSize),
        };
    }

    public MicSettings WithDefaultSound() => new() { InputId = InputId, OutputId = OutputId };
}
