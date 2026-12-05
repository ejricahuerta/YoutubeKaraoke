using System.Globalization;
using YouOke.Mic.Core;
using YouOke.Mic.Wasapi;

// Lists the audio devices, or measures how long sound takes from one's speakers to another's mic.
// The mic itself is never played: only beeps are.
const string Usage = """
    youoke-mic-probe list
    youoke-mic-probe measure [--in NAME] [--out NAME] [--in-exclusive] [--out-exclusive] [--out-period MS] [--early] [--level 0-1] [--runs N] [--seconds N]
    youoke-mic-probe soak    [same options]   runs silently and counts clicks

    NAME is part of a device's name; the default device when left out.
    """;

string? Option(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
double Number(string name, double fallback) => Option(name) is { } text ? double.Parse(text, CultureInfo.InvariantCulture) : fallback;

AudioDevice Pick(IReadOnlyList<AudioDevice> devices, string? name) =>
    (name is null ? devices.FirstOrDefault(d => d.IsDefault) : devices.FirstOrDefault(d => d.Name.Contains(name, StringComparison.OrdinalIgnoreCase)))
    ?? throw new ArgumentException($"No device called \"{name}\". Try: youoke-mic-probe list");

switch (args.FirstOrDefault())
{
    case "list":
        foreach (var device in AudioDevices.Inputs()) Console.Write($"in  {(device.IsDefault ? "*" : " ")} {device.Name}\n{StreamReport.Describe(device, isInput: true)}");
        foreach (var device in AudioDevices.Outputs()) Console.Write($"out {(device.IsDefault ? "*" : " ")} {device.Name}\n{StreamReport.Describe(device, isInput: false)}");
        return 0;
    case "measure" or "soak":
        var input = Pick(AudioDevices.Inputs(), Option("--in"));
        var output = Pick(AudioDevices.Outputs(), Option("--out"));
        var options = new EngineOptions(input.Id, output.Id, args.Contains("--in-exclusive"), args.Contains("--out-exclusive"), Number("--out-period", 0), !args.Contains("--early"));
        Console.WriteLine($"{input.Name} -> {output.Name}");
        using (var engine = await VoiceEngine.StartAsync(options, _ => new Silence()))
        {
            engine.Failed += error => Console.WriteLine($"Stopped: {error.Message}");
            Console.WriteLine($"  in  {Describe(engine.Input)}\n  out {Describe(engine.Output)}");
            await Task.Delay(TimeSpan.FromSeconds(Number("--seconds", 3)));
            if (args[0] == "measure")
                for (var run = 0; run < Number("--runs", 1); run++)
                {
                    var delays = await engine.MeasureDelayAsync((float)Number("--level", 0.1));
                    var summary = DelaySummary.Of(delays);
                    Console.WriteLine(summary is null ? "  no beep heard" : $"  {summary.MedianMs:0.0} ms ({summary.MinMs:0.0}-{summary.MaxMs:0.0} ms, {summary.Count} of {BeepTrack.BeepCount} beeps)");
                }
            var stats = engine.Stats;
            Console.WriteLine($"  buffered {stats.BufferedMs:0.0} ms, {stats.LateBlocks} late blocks, {stats.MicRunOuts} mic run-outs, slowest block {stats.WorstBlockMs:0.00} ms");
        }
        return 0;
    default:
        Console.WriteLine(Usage);
        return 1;
}

static string Describe(StreamInfo s) =>
    $"{(s.IsExclusive ? "exclusive" : "shared")}{(s.IsRaw ? " raw" : "")}, {s.PeriodMs:0.00} ms period, {s.Format.SampleRate} Hz {s.Format.Channels} ch {s.Format.Encoding}";

/// <summary>Plays nothing, so an open mic cannot squeal.</summary>
internal sealed class Silence : IVoiceProcessor
{
    public void Process(ReadOnlySpan<float> voice, Span<float> left, Span<float> right)
    {
        left.Clear();
        right.Clear();
    }
}
