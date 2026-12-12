#pragma warning disable CS8618, CS8602, CS8603, CS8604
using Concentus;
using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Interstellar.Voice;

internal interface IMicrophoneContext
{

    void SendAudio(float[] samples, int samplesLength, double samplesMilliseconds, float coeff);
}

public interface IMicrophone
{
    internal void Initialize(IMicrophoneContext microphoneContext);

    void SetVolume(float volume);
    float Level { get; }
    internal void Close();
}

public class ManualMicrophone : IMicrophone
{
    IMicrophoneContext? context = null;
    private bool _initialized;
    private bool _warnedNull;

    void IMicrophone.Initialize(IMicrophoneContext microphoneContext)
    {
        context = microphoneContext;
        _initialized = true;
    }
    void IMicrophone.Close() => context = null;

    private float volume = 1.0f;
    void IMicrophone.SetVolume(float volume) => this.volume = Math.Clamp(volume, 0.0f, 3.0f);

    private const int AudioLength = (int)(AudioConstants.ClockRate * 0.020f);
    private readonly float[] _frame = new float[AudioLength];
    private int _frameFill;
    public float Level => level * volume;
    private float level = 0f;

    public void PushAudioData(float[] audioData)
        => PushAudioData(audioData, 0, audioData?.Length ?? 0);

    public void PushAudioData(float[] audioData, int count)
        => PushAudioData(audioData, 0, count);

    public void PushAudioData(float[] audioData, int offset, int count)
    {
        if (audioData == null || count <= 0 || offset < 0 || offset + count > audioData.Length)
            return;

        float max = 0f;
        int end = offset + count;
        for (int i = offset; i < end; i++)
        {
            float abs = Math.Abs(audioData[i]);
            if (abs > max) max = abs;
        }

        level -= (float)count / (float)AudioConstants.ClockRate * 0.75f;
        if (level < 0f) level = 0f;
        if (max > level) level = max;

        if (!_initialized)
        {
            if (!_warnedNull)
            {
                _warnedNull = true;
                InterstellarPlugin.Logger.LogWarning("[Mic] not initialized");
            }
            _frameFill = 0;
            return;
        }

        int read = 0;
        while (read < count)
        {
            int space = AudioLength - _frameFill;
            int n = Math.Min(space, count - read);
            Array.Copy(audioData, offset + read, _frame, _frameFill, n);
            _frameFill += n;
            read += n;
            if (_frameFill == AudioLength)
            {
                context?.SendAudio(_frame, AudioLength, 20.0, volume);
                _frameFill = 0;
            }
        }
    }
}

public class WindowsMicrophone : IMicrophone
{
    IMicrophoneContext? context = null;
    void IMicrophone.Initialize(IMicrophoneContext microphoneContext)
    {
        context = microphoneContext;

        waveIn = new WaveInEvent() { BufferMilliseconds = 20, NumberOfBuffers = 3 };
        waveIn.DeviceNumber = deviceNum;
        waveIn.WaveFormat = new WaveFormat(48000, 16, 1);
        waveIn.DataAvailable += SendAudio;
        waveIn.StartRecording();
    }

    private float volume = 1.0f;
    void IMicrophone.SetVolume(float volume) => this.volume = Math.Clamp(volume, 0.0f, 3.0f);

    void IMicrophone.Close()
    {
        context = null;
        waveIn.StopRecording();
    }

    WaveInEvent waveIn;
    float[] sampleBuffer = null!;
    int deviceNum;
    public float Level => level * volume;
    private float level = 0f;

    public WindowsMicrophone(string deviceName)
    {
        var count = WaveInEvent.DeviceCount;
        for (int i = 0; i < count; i++)
        {
            if (WaveInEvent.GetCapabilities(i).ProductName == deviceName)
            {
                this.deviceNum = i;
                return;
            }
        }
        this.deviceNum = 0;
    }

    void SendAudio(object? sender, WaveInEventArgs e)
    {
        var samples = e.BytesRecorded / 2;
        if (sampleBuffer == null || sampleBuffer.Length != samples) sampleBuffer = new float[samples];

        float max = 0f;
        for (int i = 0; i < samples; i++)
        {
            sampleBuffer[i] = BitConverter.ToInt16(e.Buffer, i * 2) / 32768f;
            float abs = Math.Abs(sampleBuffer[i]);
            if (abs > max) max = abs;
        }

        level -= (float)samples / (float)AudioConstants.ClockRate * 0.75f;
        if (level < 0f) level = 0f;
        if (max > level) level = max;

        context?.SendAudio(sampleBuffer, samples, waveIn.BufferMilliseconds, volume);
    }
}
