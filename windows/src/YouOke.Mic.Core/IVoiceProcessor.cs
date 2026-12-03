namespace YouOke.Mic.Core;

/// <summary>What happens to the voice between the mic and the speakers. Runs on the speakers' thread: no waiting, no allocating.</summary>
public interface IVoiceProcessor
{
    void Process(ReadOnlySpan<float> voice, Span<float> left, Span<float> right);
}
