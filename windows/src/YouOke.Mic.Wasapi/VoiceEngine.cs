using System.Diagnostics;
using System.Runtime.ExceptionServices;
using YouOke.Mic.Core;

namespace YouOke.Mic.Wasapi;

/// <param name="InputId">Null for Windows' default.</param>
/// <param name="OutputId">Null for Windows' default.</param>
/// <param name="MinOutputPeriodMs">Makes quick speakers act like slow ones (a TV's 10 ms), to measure what that costs.</param>
/// <param name="IsHandedOverLate">See <see cref="RenderPace"/>; off only to measure what it saves.</param>
public sealed record EngineOptions(
    string? InputId, string? OutputId, bool IsInputExclusive = false, bool IsOutputExclusive = false,
    double MinOutputPeriodMs = 0, bool IsHandedOverLate = true);

/// <summary>How a device was opened.</summary>
/// <param name="ContainerId">See <see cref="AudioDevice.ContainerId"/>.</param>
public sealed record StreamInfo(SampleFormat Format, double PeriodMs, bool IsExclusive, bool IsRaw, Guid ContainerId);

/// <param name="LateBlocks">How often the speakers ran out of sound to play.</param>
/// <param name="MicRunOuts">How often the voice was not there in time.</param>
/// <param name="BufferedMs">What this app and Windows hold of the voice; the devices' own delay is not in it.</param>
/// <param name="WorstBlockMs">The longest one block took to work out.</param>
public sealed record EngineStats(int LateBlocks, int MicRunOuts, double BufferedMs, double WorstBlockMs);

/// <summary>
/// The mic to the speakers through WASAPI, each on its own high-priority thread, with a
/// <see cref="ClockBridge"/> between their clocks. The voice only ever lives in these buffers:
/// it is not stored or sent anywhere.
/// </summary>
public sealed class VoiceEngine : IDisposable
{
    /// <summary>A device that has asked for nothing this long has gone.</summary>
    private static readonly TimeSpan SilentDeviceTimeout = TimeSpan.FromSeconds(2);
    /// <summary>Waiting voice to start with, against the threads' timing. The bridge keeps more if it turns out to need it.</summary>
    private const double MarginMs = 0.5;
    /// <summary>Enough blocks to have run every part of the path once.</summary>
    private const int WarmUpBlocks = 20;
    private const double MsPerSecond = 1000;

    private readonly EngineOptions options;
    private readonly Func<int, IVoiceProcessor> createProcessor;
    private readonly Thread captureThread;
    private readonly Thread renderThread;
    private readonly TaskCompletionSource<StreamInfo> inputOpened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<StreamInfo> outputOpened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool isStopping;
    private ClockBridge? bridge;
    private WasapiStream? inputStream;
    private WasapiStream? outputStream;
    private Measurement? measurement;
    private int lateBlocks;
    private double queuedMs;
    private double worstBlockMs;
    private int hasFailed;

    private VoiceEngine(EngineOptions options, Func<int, IVoiceProcessor> createProcessor)
    {
        this.options = options;
        this.createProcessor = createProcessor;
        captureThread = new Thread(() => Run(Capture)) { IsBackground = true, Name = "Mic", Priority = ThreadPriority.Highest };
        renderThread = new Thread(() => Run(Render)) { IsBackground = true, Name = "Speakers", Priority = ThreadPriority.Highest };
    }

    /// <summary>The sound stopped by itself: a device was unplugged, or taken by another app. Raised on an audio thread, once.</summary>
    public event Action<Exception>? Failed;

    public StreamInfo Input { get; private set; } = null!;
    public StreamInfo Output { get; private set; } = null!;

    public EngineStats Stats
    {
        get
        {
            var held = bridge?.HeldMs ?? 0;
            return new EngineStats(Volatile.Read(ref lateBlocks), bridge?.Underruns ?? 0, Input.PeriodMs + held + Volatile.Read(ref queuedMs), Volatile.Read(ref worstBlockMs));
        }
    }

    /// <summary>Opens both devices and starts. Throws, with an HResult from <see cref="AudioError"/>, when one cannot be opened.</summary>
    /// <param name="createProcessor">Makes the voice's path for a sample rate. Called twice: the first one only warms up.</param>
    public static async Task<VoiceEngine> StartAsync(EngineOptions options, Func<int, IVoiceProcessor> createProcessor)
    {
        var engine = new VoiceEngine(options, createProcessor);
        try
        {
            engine.captureThread.Start();
            engine.Input = await engine.inputOpened.Task;
            engine.renderThread.Start();
            engine.Output = await engine.outputOpened.Task;
            return engine;
        }
        catch
        {
            engine.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Plays a few beeps and times how late each comes back through the mic, in ms. The voice is
    /// muted meanwhile. <paramref name="level"/> is 0-1.
    /// </summary>
    public async Task<IReadOnlyList<double>> MeasureDelayAsync(float level, CancellationToken cancel = default)
    {
        var run = new Measurement(new BeepTrack(Output.Format.SampleRate, level));
        if (Interlocked.CompareExchange(ref measurement, run, null) is not null) throw new InvalidOperationException("Already measuring.");
        try
        {
            await run.Done.Task.WaitAsync(cancel);
            return DelayMeasurement.BeepDelaysMs(run.Sent, run.Heard, Output.Format.SampleRate);
        }
        finally { Volatile.Write(ref measurement, null); }
    }

    public void Dispose()
    {
        isStopping = true;
        Volatile.Read(ref inputStream)?.Wake();
        Volatile.Read(ref outputStream)?.Wake();
        if (captureThread.IsAlive) captureThread.Join();
        if (renderThread.IsAlive) renderThread.Join();
    }

    private void Run(Action loop)
    {
        uint taskIndex = 0;
        var priority = Native.AvSetMmThreadCharacteristics("Pro Audio", ref taskIndex);
        try { loop(); }
        catch (Exception error)
        {
            measurement?.Done.TrySetException(error);
            var isOpening = inputOpened.TrySetException(error) | outputOpened.TrySetException(error);
            if (!isOpening && !isStopping && Interlocked.Exchange(ref hasFailed, 1) == 0)
            {
                isStopping = true;
                Failed?.Invoke(error);
            }
        }
        finally { if (priority != 0) Native.AvRevertMmThreadCharacteristics(priority); }
    }

    private static void ThrowDeviceGone() =>
        ExceptionDispatchInfo.Throw(new System.Runtime.InteropServices.COMException("The device stopped.", AudioError.DeviceInvalidated));

    private unsafe void Capture()
    {
        using var stream = WasapiStream.Open(DataFlow.Capture, options.InputId, options.IsInputExclusive);
        Volatile.Write(ref inputStream, stream);
        var client = stream.Service<IAudioCaptureClient>();
        var format = stream.Format;
        var mono = new float[stream.BufferFrames];
        inputOpened.SetResult(InfoOf(stream));
        Hresult.Check(stream.Client.Start());
        while (!isStopping)
        {
            if (!stream.Wait(SilentDeviceTimeout)) ThrowDeviceGone();
            while (!isStopping)
            {
                Hresult.Check(client.GetBuffer(out var data, out var frames, out var flags, out _, out _));
                if (frames == 0) break;
                var voice = mono.AsSpan(0, (int)frames);
                if (flags.HasFlag(CaptureFlags.Silent)) voice.Clear();
                else format.ReadMono(new ReadOnlySpan<byte>(data, voice.Length * format.BytesPerFrame), voice);
                Volatile.Read(ref bridge)?.Write(voice);
                Hresult.Check(client.ReleaseBuffer(frames));
                if (stream.IsExclusive) break; // one whole buffer per event
            }
        }
    }

    private unsafe void Render()
    {
        using var stream = WasapiStream.Open(DataFlow.Render, options.OutputId, options.IsOutputExclusive, options.MinOutputPeriodMs);
        Volatile.Write(ref outputStream, stream);
        var client = stream.Service<IAudioRenderClient>();
        var format = stream.Format;
        var input = Input;
        var packet = (int)Math.Round(input.PeriodMs * input.Format.SampleRate / MsPerSecond);
        // One box's mic and speakers tick together. With two clocks, packets slide past the speakers'
        // own beat, so now and then one comes a whole packet later than the last: have it in hand.
        var hasOneClock = input.ContainerId != Guid.Empty && input.ContainerId == stream.ContainerId;
        var margin = MarginMs + (hasOneClock ? 0 : input.PeriodMs);
        var processor = WarmUp(input.Format.SampleRate, packet, format, stream.BufferFrames);
        var ownBridge = new ClockBridge(input.Format.SampleRate, format.SampleRate, packet, margin);
        var voice = new float[stream.BufferFrames];
        var left = new float[stream.BufferFrames];
        var right = new float[stream.BufferFrames];
        // Exclusive mode swaps whole buffers; shared mode takes what it is given, so keep only what is needed ready.
        var periodMs = stream.Period * MsPerSecond / format.SampleRate;
        var pace = stream.IsExclusive ? new RenderPace(1, 0) : RenderPace.For(periodMs, options.IsHandedOverLate);
        var target = stream.IsExclusive ? stream.BufferFrames : Math.Min(stream.BufferFrames, stream.Period * pace.QueuedPeriods);
        var clock = stream.Service<IAudioClock>();
        Hresult.Check(clock.GetFrequency(out var clockRate));
        Hresult.Check(clock.GetPosition(out _, out _));
        using var timer = new PreciseTimer();

        Hresult.Check(client.GetBuffer((uint)target, out var silence));
        new Span<byte>(silence, target * format.BytesPerFrame).Clear();
        Hresult.Check(client.ReleaseBuffer((uint)target, 0));
        Volatile.Write(ref bridge, ownBridge);
        outputOpened.SetResult(InfoOf(stream));
        Hresult.Check(stream.Client.Start());
        Volatile.Write(ref queuedMs, (stream.IsExclusive ? 2 * stream.BufferFrames : target) * MsPerSecond / format.SampleRate - pace.HoldMs);

        var written = (long)target;
        while (!isStopping)
        {
            if (!stream.Wait(SilentDeviceTimeout)) ThrowDeviceGone();
            if (isStopping) break;
            timer.Wait(pace.HoldMs);
            var waiting = 0u;
            if (!stream.IsExclusive) Hresult.Check(stream.Client.GetCurrentPadding(out waiting));
            var frames = target - (int)waiting;
            if (frames <= 0) continue;
            // The device has played all it was ever given: it is out of sound until this block reaches it.
            if (written > target && clock.GetPosition(out var played, out _) >= 0 && (long)(played * (ulong)format.SampleRate / clockRate) >= written) Volatile.Write(ref lateBlocks, lateBlocks + 1);

            var started = Stopwatch.GetTimestamp();
            var block = voice.AsSpan(0, frames);
            var l = left.AsSpan(0, frames);
            var r = right.AsSpan(0, frames);
            ownBridge.Read(block);
            var run = Volatile.Read(ref measurement);
            if (run is null) processor.Process(block, l, r);
            else run.Process(block, l, r);
            Hresult.Check(client.GetBuffer((uint)frames, out var data));
            format.WriteStereo(l, r, new Span<byte>(data, frames * format.BytesPerFrame));
            Hresult.Check(client.ReleaseBuffer((uint)frames, 0));
            written += frames;
            var took = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (took > worstBlockMs) Volatile.Write(ref worstBlockMs, took);
        }
    }

    /// <summary>.NET compiles code the first time it runs, which takes longer than a block lasts: run it all once before the sound starts.</summary>
    private IVoiceProcessor WarmUp(int inputRate, int packet, SampleFormat format, int frames)
    {
        var trial = createProcessor(format.SampleRate);
        var trialBridge = new ClockBridge(inputRate, format.SampleRate, packet, MarginMs);
        var (voice, left, right) = (new float[frames], new float[frames], new float[frames]);
        var bytes = new byte[frames * format.BytesPerFrame];
        for (var i = 0; i < WarmUpBlocks; i++)
        {
            trialBridge.Write(voice);
            trialBridge.Read(voice);
            trial.Process(voice, left, right);
            format.WriteStereo(left, right, bytes);
        }
        return createProcessor(format.SampleRate);
    }

    private static StreamInfo InfoOf(WasapiStream stream) =>
        new(stream.Format, stream.Period * MsPerSecond / stream.Format.SampleRate, stream.IsExclusive, stream.IsRaw, stream.ContainerId);

    /// <summary>The beeps on their way out and the mic, recorded side by side so the two line up to the sample.</summary>
    private sealed class Measurement(BeepTrack beeps)
    {
        private int at;

        public float[] Sent { get; } = new float[beeps.Length];
        public float[] Heard { get; } = new float[beeps.Length];
        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Process(ReadOnlySpan<float> voice, Span<float> left, Span<float> right)
        {
            left.Clear();
            var count = Math.Min(voice.Length, beeps.Length - at);
            if (count > 0)
            {
                beeps.Fill(left[..count], at);
                left[..count].CopyTo(Sent.AsSpan(at));
                voice[..count].CopyTo(Heard.AsSpan(at));
                at += count;
                if (at == beeps.Length) Done.TrySetResult();
            }
            left.CopyTo(right);
        }
    }
}
