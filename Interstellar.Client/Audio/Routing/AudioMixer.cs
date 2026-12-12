using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Interstellar.Audio.Routing;

internal class AudioMixer : ISampleProvider
{
    private record Input(ISampleProvider Provider, int GroupId);
    private readonly List<Input> inputs = new();
    private readonly object _inputsLock = new();
    private volatile Input[] _snapshot = Array.Empty<Input>();
    private WaveFormat waveFormat;
    private float[] temp = null!;
    public AudioMixer(int channels)
    {
        waveFormat = WaveFormat.CreateIeeeFloatWaveFormat(AudioConstants.ClockRate, channels);
    }

    WaveFormat ISampleProvider.WaveFormat => waveFormat;

    int ISampleProvider.Read(float[] buffer, int offset, int count)
    {
        if (temp == null || temp.Length < count) temp = new float[count];
        var snapshot = _snapshot;
        // The buffer WasapiOut eventually pulls into is a byte[] reinterpreted as
        // float[] (NAudio's SampleToWaveProvider), so Array.Clear would only zero
        // count BYTES = a quarter of the frame. The untouched three quarters keep
        // the previous callback's mix, which is then added to again: a delayed copy
        // of every frame (echo/ringing) that also keeps getting louder.
        SampleFill.Clear(buffer, offset, count);
        if (snapshot.Length == 0)
            return count;

        foreach (var input in snapshot)
        {
            int read = input.Provider.Read(temp, 0, count);
            for (int i = 0; i < read; i++) buffer[offset + i] += temp[i];
        }
        return count;
    }

    public void AddInput(ISampleProvider input, int groupId)
    {
        var entry = input.WaveFormat.Channels == 1 && waveFormat.Channels == 2
            ? new Input(new MonoToStereoSampleProvider(input), groupId)
            : new Input(input, groupId);
        lock (_inputsLock)
        {
            inputs.Add(entry);
            _snapshot = inputs.ToArray();
        }
    }

    public void RemoveInput(int groupId)
    {
        lock (_inputsLock)
        {
            inputs.RemoveAll(i => i.GroupId == groupId);
            _snapshot = inputs.ToArray();
        }
    }
}
