using System;
using System.Threading;
using UnityEngine;

namespace Interstellar.Android;

public class AndroidAudioFilter : MonoBehaviour
{
    internal static volatile ManualSpeaker? Source;
    private static int _callbacks;

    internal static int CallbackCount => Volatile.Read(ref _callbacks);
    internal static void ResetCallbacks() => Volatile.Write(ref _callbacks, 0);

    public AndroidAudioFilter(IntPtr ptr) : base(ptr) { }

    public void OnAudioFilterRead(float[] data, int channels)
    {
        Interlocked.Increment(ref _callbacks);

        var source = Source;
        if (source == null)
        {
            Array.Clear(data, 0, data.Length);
            return;
        }

        try
        {
            source.Read(data);
        }
        catch
        {
            Array.Clear(data, 0, data.Length);
        }
    }
}
