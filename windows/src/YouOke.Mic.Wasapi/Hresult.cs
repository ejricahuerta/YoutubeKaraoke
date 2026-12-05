using System.Runtime.InteropServices;

namespace YouOke.Mic.Wasapi;

internal static class Hresult
{
    /// <summary>Throws a COMException, or the .NET exception for the code, when a call failed.</summary>
    public static void Check(int result) => Marshal.ThrowExceptionForHR(result, -1);
}
