namespace YouOke.Mic.Core;

/// <summary>The Windows error codes (HRESULTs) this app tells apart: audioclient.h and winerror.h.</summary>
public static class AudioError
{
    public const int AccessDenied = unchecked((int)0x80070005);
    public const int NotFound = unchecked((int)0x80070490);
    public const int DeviceInvalidated = unchecked((int)0x88890004);
    public const int UnsupportedFormat = unchecked((int)0x88890008);
    public const int DeviceInUse = unchecked((int)0x8889000A);
    public const int EndpointCreateFailed = unchecked((int)0x8889000F);
    public const int BufferSizeNotAligned = unchecked((int)0x88890019);
    public const int EnginePeriodLocked = unchecked((int)0x88890028);
}
