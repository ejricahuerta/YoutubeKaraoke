namespace YouOke.Mic.Core;

/// <summary>
/// When to hand each block of sound to Windows in shared mode. Windows collects one block per
/// period. With short periods, two blocks are kept ready. With long ones (a TV over HDMI takes
/// 10 ms at a time) there is only one, and it is handed over just before it is collected instead
/// of just after the last one: the voice in it is that much newer.
/// </summary>
/// <param name="QueuedPeriods">How many periods' sound to keep ready.</param>
/// <param name="HoldMs">How long to wait after Windows has collected a block before handing over the next.</param>
public readonly record struct RenderPace(int QueuedPeriods, double HoldMs)
{
    /// <summary>Enough for a thread that wakes late and then works the block out.</summary>
    private const double HandOverBeforeMs = 4;

    public static RenderPace For(double periodMs, bool isHandedOverLate = true) =>
        periodMs > HandOverBeforeMs ? new RenderPace(1, isHandedOverLate ? periodMs - HandOverBeforeMs : 0) : new RenderPace(2, 0);
}
