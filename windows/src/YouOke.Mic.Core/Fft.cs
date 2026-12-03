namespace YouOke.Mic.Core;

/// <summary>A fast Fourier transform of one fixed size, in place, without allocating.</summary>
internal sealed class Fft
{
    private readonly int size;
    private readonly int[] reversed;
    private readonly float[] cos;
    private readonly float[] sin;

    /// <param name="size">A power of two.</param>
    public Fft(int size)
    {
        this.size = size;
        reversed = new int[size];
        for (int i = 1, j = 0; i < size; i++)
        {
            var bit = size >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            reversed[i] = j;
        }
        cos = new float[size / 2];
        sin = new float[size / 2];
        for (var i = 0; i < size / 2; i++)
        {
            cos[i] = (float)Math.Cos(2 * Math.PI * i / size);
            sin[i] = (float)-Math.Sin(2 * Math.PI * i / size);
        }
    }

    /// <summary>
    /// Forward. For the inverse, pass the imaginary part as <paramref name="re"/> and the real part
    /// as <paramref name="im"/>, and divide by the size.
    /// </summary>
    public void Transform(Span<float> re, Span<float> im)
    {
        for (var i = 0; i < size; i++)
        {
            var j = reversed[i];
            if (i >= j) continue;
            (re[i], re[j]) = (re[j], re[i]);
            (im[i], im[j]) = (im[j], im[i]);
        }
        for (var half = 1; half < size; half *= 2)
        {
            var stride = size / (2 * half);
            for (var start = 0; start < size; start += 2 * half)
                for (var k = 0; k < half; k++)
                {
                    var (c, s) = (cos[k * stride], sin[k * stride]);
                    var (a, b) = (start + k, start + k + half);
                    var x = re[b] * c - im[b] * s;
                    var y = re[b] * s + im[b] * c;
                    (re[b], im[b]) = (re[a] - x, im[a] - y);
                    (re[a], im[a]) = (re[a] + x, im[a] + y);
                }
        }
    }
}
