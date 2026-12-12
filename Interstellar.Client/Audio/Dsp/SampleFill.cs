using System;

namespace Interstellar.Audio.Dsp;

internal static class SampleFill
{
    private static float[] _zero = new float[512];

    public static void Clear(float[] buffer, int offset, int count)
    {
        if (count <= 0) return;
        var zero = _zero;
        if (zero.Length < count)
        {
            zero = new float[count];
            _zero = zero;
        }
        Buffer.BlockCopy(zero, 0, buffer, offset * 4, count * 4);
    }

    public static void Copy(float[] source, int sourceOffset, float[] buffer, int offset, int count)
    {
        if (count <= 0) return;
        Buffer.BlockCopy(source, sourceOffset * 4, buffer, offset * 4, count * 4);
    }
}
