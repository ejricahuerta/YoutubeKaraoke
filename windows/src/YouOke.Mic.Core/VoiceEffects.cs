namespace YouOke.Mic.Core;

/// <summary>
/// The voice's path, the same as the browser's in lib/client/microphone-graph.ts:
/// <code>
///   mic → rumble cut → mic volume ─┬─────────────────────────────→ out (left and right)
///                                  ├→ delay ⇄ repeats → echo level ─┘
///                                  ├→ reverb → reverb level ────────┘
///                                  └→ level meter
/// </code>
/// The direct voice passes with no delay. Settings come from any thread and glide in.
/// </summary>
public sealed class VoiceEffects : IVoiceProcessor
{
    /// <summary>How quickly a slider change reaches the sound, without a click.</summary>
    private const double RampSeconds = 0.03;
    /// <summary>Cuts rumble and handling noise below this.</summary>
    private const double HighpassHz = 80;
    /// <summary>Web Audio's default, in decibels.</summary>
    private const double HighpassQDb = 1;
    private const int MeterSamples = 1024;
    /// <summary>Sound this faint is nothing, and processors are slow at numbers much smaller.</summary>
    private const float Nothing = 1e-12f;

    private sealed record Targets(float MicGain, float EchoLevel, float Repeats, float DelaySamples, float ReverbLevel);

    private readonly int sampleRate;
    private readonly Random random;
    private readonly Reverb reverb;
    private readonly float[] echo;
    private readonly float[] meter = new float[MeterSamples];
    private readonly float ramp;
    private readonly float b0, b1, b2, a1, a2;
    private float x1, x2, y1, y2;
    private float micGain, echoLevel, repeats, delaySamples, reverbLevel;
    private int echoAt, meterAt;
    private int? roomSize;
    private Targets targets = new(0, 0, 0, 0, 0);

    public VoiceEffects(int sampleRate, Random? random = null)
    {
        this.sampleRate = sampleRate;
        this.random = random ?? new Random();
        reverb = new Reverb(sampleRate, VoiceMath.ReverbDecayMaxSeconds);
        echo = new float[sampleRate * MicSettings.EchoDelayMaxMs / 1000 + 2];
        ramp = (float)(1 - Math.Exp(-1 / (RampSeconds * sampleRate)));

        // The highpass of Web Audio's BiquadFilterNode.
        var w = 2 * Math.PI * HighpassHz / sampleRate;
        var alpha = Math.Sin(w) / 2 * Math.Pow(10, -HighpassQDb / 20);
        var a0 = 1 + alpha;
        b0 = b2 = (float)((1 + Math.Cos(w)) / 2 / a0);
        b1 = -2 * b0;
        a1 = (float)(-2 * Math.Cos(w) / a0);
        a2 = (float)((1 - alpha) / a0);
    }

    /// <summary>Uses these settings from now on. Any thread but the audio's; one at a time.</summary>
    public void Apply(MicSettings settings)
    {
        if (settings.RoomSize != roomSize)
        {
            roomSize = settings.RoomSize;
            var seconds = VoiceMath.ReverbDecaySeconds(settings.RoomSize);
            reverb.SetRoom(VoiceMath.ReverbImpulse(sampleRate, seconds, random.NextDouble), VoiceMath.ReverbImpulse(sampleRate, seconds, random.NextDouble));
        }
        Volatile.Write(ref targets, new Targets(
            (float)VoiceMath.PercentToGain(settings.MicVolume, VoiceMath.MicGainMax),
            (float)VoiceMath.PercentToGain(settings.EchoLevel),
            (float)VoiceMath.EchoFeedbackGain(settings.EchoRepeats),
            settings.EchoDelayMs * sampleRate / 1000f,
            (float)VoiceMath.PercentToGain(settings.ReverbLevel)));
    }

    /// <summary>The voice's level now, 0-1. Any thread.</summary>
    public double ReadLevel() => VoiceMath.MeterLevel(meter);

    public void Process(ReadOnlySpan<float> voice, Span<float> left, Span<float> right)
    {
        var target = Volatile.Read(ref targets);
        if (delaySamples == 0) delaySamples = target.DelaySamples; // the first time: nothing to glide from
        for (var i = 0; i < voice.Length; i++)
        {
            micGain = Glide(micGain, target.MicGain);
            echoLevel = Glide(echoLevel, target.EchoLevel);
            repeats = Glide(repeats, target.Repeats);
            delaySamples = Glide(delaySamples, target.DelaySamples);
            reverbLevel = Glide(reverbLevel, target.ReverbLevel);

            var x = voice[i];
            var y = Audible(b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2);
            (x2, x1, y2, y1) = (x1, x, y1, y);
            var sung = y * micGain;

            meter[meterAt] = sung;
            meterAt = (meterAt + 1) % MeterSamples;

            // Between two samples while the delay glides.
            var whole = (int)delaySamples;
            var part = delaySamples - whole;
            var echoed = EchoFrom(whole) * (1 - part) + EchoFrom(whole + 1) * part;
            echo[echoAt] = Audible(sung + echoed * repeats);
            echoAt = (echoAt + 1) % echo.Length;

            var (ringLeft, ringRight) = reverb.Next(sung);
            var direct = sung + echoed * echoLevel;
            left[i] = direct + ringLeft * reverbLevel;
            right[i] = direct + ringRight * reverbLevel;
        }
    }

    private float Glide(float from, float to) => Audible(from + (to - from) * ramp);

    private float EchoFrom(int samplesAgo)
    {
        var at = echoAt - samplesAgo;
        return echo[at < 0 ? at + echo.Length : at];
    }

    private static float Audible(float value) => Math.Abs(value) < Nothing ? 0 : value;
}
