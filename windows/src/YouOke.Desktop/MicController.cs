using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using YouOke.Mic.Core;
using YouOke.Mic.Wasapi;

namespace YouOke.Desktop;

/// <param name="Id">Null for whatever is Windows' default.</param>
public sealed record DeviceChoice(string? Id, string Name);

/// <summary>
/// The microphone as the app's window sees it: its settings, whether it is on, and the engine
/// behind it. Use on the window's thread. A device that goes away is tried again until it is back.
/// </summary>
public sealed class MicController : INotifyPropertyChanged, IDisposable
{
    private static readonly TimeSpan DeviceCheckEvery = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SaveAfter = TimeSpan.FromSeconds(0.5);
    /// <summary>Half of full scale: easy for the mic to hear, and no louder than singing.</summary>
    private const float BeepLevel = 0.5f;

    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer deviceTimer;
    private readonly DispatcherTimer saveTimer;
    private readonly SemaphoreSlim oneAtATime = new(1);
    private VoiceEngine? engine;
    private volatile VoiceEffects? effects;
    private (string? Input, string? Output) openedIds;
    private IReadOnlyList<AudioDevice> inputs = [];
    private IReadOnlyList<AudioDevice> outputs = [];
    private bool isApplying, hasMoreToApply, isCheckingDevices;

    public MicController(MicSettings settings)
    {
        Settings = settings;
        deviceTimer = new DispatcherTimer(DeviceCheckEvery, DispatcherPriority.Background, async (_, _) => await CheckDevices(), dispatcher);
        saveTimer = new DispatcherTimer(SaveAfter, DispatcherPriority.Background, (_, _) => SaveNow(), dispatcher);
        saveTimer.Stop();
        _ = CheckDevices();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public MicSettings Settings { get; private set; }

    /// <summary>Whether the person wants it on; <see cref="Status"/> says whether it is.</summary>
    public bool IsOn
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Changed();
            _ = Restart();
        }
    }

    public MicStatus Status
    {
        get;
        private set
        {
            field = value;
            Changed();
            Changed(nameof(StatusText));
            Changed(nameof(ProblemText));
            Changed(nameof(CanMeasure));
        }
    }

    public string StatusText => MicText.Short(Status);
    public string ProblemText => MicText.Problem(Status);

    public IReadOnlyList<DeviceChoice> InputChoices { get; private set; } = [];
    public IReadOnlyList<DeviceChoice> OutputChoices { get; private set; } = [];

    public DeviceChoice? Input
    {
        get => InputChoices.FirstOrDefault(c => c.Id == Settings.InputId);
        set { if (value is not null) Change(Settings with { InputId = value.Id }); }
    }

    public DeviceChoice? Output
    {
        get => OutputChoices.FirstOrDefault(c => c.Id == Settings.OutputId);
        set { if (value is not null) Change(Settings with { OutputId = value.Id }); }
    }

    public int MicVolume { get => Settings.MicVolume; set => Change(Settings with { MicVolume = value }); }
    public int EchoLevel { get => Settings.EchoLevel; set => Change(Settings with { EchoLevel = value }); }
    public int EchoDelayMs { get => Settings.EchoDelayMs; set => Change(Settings with { EchoDelayMs = value }); }
    public int EchoRepeats { get => Settings.EchoRepeats; set => Change(Settings with { EchoRepeats = value }); }
    public int ReverbLevel { get => Settings.ReverbLevel; set => Change(Settings with { ReverbLevel = value }); }
    public int RoomSize { get => Settings.RoomSize; set => Change(Settings with { RoomSize = value }); }

    public bool IsMeasuring { get; private set { field = value; Changed(); Changed(nameof(CanMeasure)); } }
    public bool CanMeasure => Status == MicStatus.On && !IsMeasuring;
    /// <summary>What the last measurement found on these devices; "" before one.</summary>
    public string DelayText { get; private set { field = value; Changed(); } } = "";

    /// <summary>The voice's level now, 0-1; 0 when the mic is not on.</summary>
    public double ReadLevel() => Status == MicStatus.On && !IsMeasuring ? effects?.ReadLevel() ?? 0 : 0;

    public void ResetSound() => Change(Settings.WithDefaultSound());

    public async Task MeasureDelay()
    {
        if (engine is not { } running || !CanMeasure) return;
        IsMeasuring = true;
        DelayText = "Listening for the beeps…";
        try
        {
            var text = MicText.Delay(DelaySummary.Of(await Task.Run(() => running.MeasureDelayAsync(BeepLevel))));
            // The devices may have been changed meanwhile: then this is about the old ones.
            DelayText = engine == running ? text : "";
        }
        catch (Exception) { DelayText = "The sound stopped while measuring. Try again."; }
        finally { IsMeasuring = false; }
    }

    public void Dispose()
    {
        deviceTimer.Stop();
        SaveNow();
        engine?.Dispose();
        engine = null;
    }

    private void Change(MicSettings next)
    {
        if (next == Settings) return;
        var hasNewDevice = (next.InputId, next.OutputId) != (Settings.InputId, Settings.OutputId);
        Settings = next;
        Changed(""); // all of them
        saveTimer.Stop();
        saveTimer.Start();
        if (hasNewDevice) _ = Restart();
        else _ = ApplySound();
    }

    private void SaveNow()
    {
        saveTimer.Stop();
        SettingsFile.Save(Settings);
    }

    /// <summary>Off this thread, since a new room size takes a moment; while one is worked out, only the latest of the next waits.</summary>
    private async Task ApplySound()
    {
        hasMoreToApply = true;
        if (isApplying) return;
        isApplying = true;
        while (hasMoreToApply)
        {
            hasMoreToApply = false;
            var settings = Settings;
            await Task.Run(() => effects?.Apply(settings));
        }
        isApplying = false;
    }

    /// <summary>Closes the devices, and opens the ones now wanted if the mic is on.</summary>
    private async Task Restart()
    {
        await oneAtATime.WaitAsync();
        try
        {
            if (engine is { } old)
            {
                engine = null;
                await Task.Run(old.Dispose);
            }
            if (!IsOn)
            {
                Status = MicStatus.Off;
                return;
            }
            // While a missing device is tried again, go on saying that it is missing.
            if (Status == MicStatus.Off || Status == MicStatus.On) Status = MicStatus.Starting;
            DelayText = "";
            var settings = Settings;
            openedIds = (settings.InputId ?? DefaultOf(inputs), settings.OutputId ?? DefaultOf(outputs));
            var opened = await Task.Run(() => VoiceEngine.StartAsync(new EngineOptions(openedIds.Input, openedIds.Output), rate =>
            {
                var made = new VoiceEffects(rate);
                made.Apply(settings);
                return effects = made;
            }));
            opened.Failed += error => dispatcher.BeginInvoke(() => OnFailed(opened, error));
            engine = opened;
            Status = MicStatus.On;
            _ = ApplySound(); // whatever changed while it opened
        }
        catch (Exception error) { Status = MicText.StatusOf(error.HResult); }
        finally { oneAtATime.Release(); }
    }

    /// <summary>The next device check tries again.</summary>
    private void OnFailed(VoiceEngine failed, Exception error)
    {
        if (engine == failed) Status = MicText.StatusOf(error.HResult);
    }

    private async Task CheckDevices()
    {
        if (isCheckingDevices) return;
        isCheckingDevices = true;
        try
        {
            var (newInputs, newOutputs) = await Task.Run(() => (AudioDevices.Inputs(), AudioDevices.Outputs()));
            if (!newInputs.SequenceEqual(inputs) || !newOutputs.SequenceEqual(outputs) || InputChoices.Count == 0)
            {
                (inputs, outputs) = (newInputs, newOutputs);
                InputChoices = ChoicesFrom(inputs, Settings.InputId);
                OutputChoices = ChoicesFrom(outputs, Settings.OutputId);
                Changed("");
            }
            if (!IsOn || oneAtATime.CurrentCount == 0 || IsMeasuring) return;
            var isBroken = Status != MicStatus.On;
            // Windows' default is followed when it changes, as the video's sound does.
            var hasMoved = openedIds != (Settings.InputId ?? DefaultOf(inputs), Settings.OutputId ?? DefaultOf(outputs));
            if (isBroken || hasMoved) await Restart();
        }
        catch (Exception) { } // Windows' audio service is restarting, say: the next check finds it
        finally { isCheckingDevices = false; }
    }

    private static string? DefaultOf(IReadOnlyList<AudioDevice> devices) => devices.FirstOrDefault(d => d.IsDefault)?.Id;

    private static List<DeviceChoice> ChoicesFrom(IReadOnlyList<AudioDevice> devices, string? chosenId)
    {
        var byDefault = devices.FirstOrDefault(d => d.IsDefault);
        List<DeviceChoice> choices = [new(null, byDefault is null ? "Windows default" : $"Windows default: {byDefault.Name}")];
        choices.AddRange(devices.Select(d => new DeviceChoice(d.Id, d.Name)));
        if (chosenId is not null && devices.All(d => d.Id != chosenId)) choices.Add(new DeviceChoice(chosenId, "Your last choice (not connected)"));
        return choices;
    }

    private void Changed([CallerMemberName] string property = "") => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
