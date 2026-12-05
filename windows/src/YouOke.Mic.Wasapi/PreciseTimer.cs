using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace YouOke.Mic.Wasapi;

/// <summary>Waits to within about half a millisecond, where Thread.Sleep can be 15 ms late.</summary>
internal sealed class PreciseTimer : IDisposable
{
    private const double TicksPerMs = 10_000;

    private sealed class TimerHandle : WaitHandle
    {
        public TimerHandle(nint handle) => SafeWaitHandle = new SafeWaitHandle(handle, ownsHandle: true);
    }

    private readonly TimerHandle timer;

    public PreciseTimer()
    {
        var handle = Native.CreateWaitableTimerEx(0, 0, Native.TimerHighResolution, Native.TimerAllAccess);
        if (handle == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
        timer = new TimerHandle(handle);
    }

    public void Wait(double ms)
    {
        if (ms <= 0) return;
        if (Native.SetWaitableTimer(timer.SafeWaitHandle.DangerousGetHandle(), -(long)(ms * TicksPerMs), 0, 0, 0, false)) timer.WaitOne();
    }

    public void Dispose() => timer.Dispose();
}
