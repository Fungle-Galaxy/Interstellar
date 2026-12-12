using System;
using NAudio.Wave;
using UnityEngine;

namespace Interstellar.Game;

internal static class VoiceDeviceTest
{
    private const int SpeakerTestMs = 1400;
    private const int SampleRate = 48000;

    private static IMicrophone? _mic;
    private static WindowsSpeaker? _speaker;
    private static int _speakerStopTick;

    public static bool MicRunning => _mic != null;
    public static bool SpeakerPlaying => _speaker != null;

    public static float MicLevel
    {
        get
        {
            try
            {
                if (_mic != null) return Mathf.Clamp01(_mic.Level);
                var room = VoiceRoom.Current;
                if (room != null && room.UsingMicrophone)
                    return Mathf.Clamp01(room.LocalMicLevel);
            }
            catch { }
            return 0f;
        }
    }

    public static bool RoomOwnsMicrophone
        => VoiceRoom.Current != null && VoiceRoom.Current.UsingMicrophone;

    public static void ToggleMicTest()
    {
        if (_mic != null) { StopMicTest(); return; }

        try
        {
            var mic = new WindowsMicrophone(VoiceConfig.MicrophoneDevice);
            ((IMicrophone)mic).SetVolume(1f);
            ((IMicrophone)mic).Initialize(new MicContext());
            _mic = mic;
        }
        catch (Exception ex)
        {
            _mic = null;
            InterstellarPlugin.Logger.LogError("[Test] mic: " + ex.Message);
        }
    }

    public static void StopMicTest()
    {
        var mic = _mic;
        if (mic == null) return;
        _mic = null;
        try { ((IMicrophone)mic).Close(); }
        catch (Exception ex) { InterstellarPlugin.Logger.LogWarning("[Test] mic close: " + ex.Message); }
    }

    public static void PlaySpeakerTone()
    {
        StopSpeakerTest();
        try
        {
            var tone = new ToneProvider(CreateChime());
            var speaker = new WindowsSpeaker(VoiceConfig.SpeakerDevice);
            ((ISpeaker)speaker).Initialize(new ToneContext(tone));
            _speaker = speaker;
            _speakerStopTick = Environment.TickCount + SpeakerTestMs;
        }
        catch (Exception ex)
        {
            _speaker = null;
            InterstellarPlugin.Logger.LogError("[Test] speaker: " + ex.Message);
        }
    }

    public static void StopSpeakerTest()
    {
        var speaker = _speaker;
        if (speaker == null) return;
        _speaker = null;
        try { ((ISpeaker)speaker).Close(); }
        catch (Exception ex) { InterstellarPlugin.Logger.LogWarning("[Test] spk close: " + ex.Message); }
    }

    public static void Tick()
    {
        if (_speaker != null && unchecked(Environment.TickCount - _speakerStopTick) >= 0)
            StopSpeakerTest();
    }

    public static void StopAll()
    {
        StopMicTest();
        StopSpeakerTest();
    }

    private sealed class MicContext : IMicrophoneContext
    {
        public void SendAudio(float[] samples, int samplesLength, double samplesMilliseconds, float coeff) { }
    }

    private sealed class ToneContext : ISpeakerContext
    {
        private readonly ISampleProvider _provider;
        public ToneContext(ISampleProvider provider) => _provider = provider;
        public ISampleProvider? GetEndpoint() => _provider;
    }

    private sealed class ToneProvider : ISampleProvider
    {
        private readonly float[] _data;
        private int _pos;

        public WaveFormat WaveFormat { get; }

        public ToneProvider(float[] data)
        {
            _data = data;
            WaveFormat = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 1);
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int n = Math.Min(count, _data.Length - _pos);
            if (n > 0)
            {
                SampleFill.Copy(_data, _pos, buffer, offset, n);
                _pos += n;
            }
            if (n < count) SampleFill.Clear(buffer, offset + n, count - n);
            return count;
        }
    }

    private static float[] CreateChime()
    {
        const double duration = 1.2;
        int n = (int)(SampleRate * duration);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)SampleRate;
            double p = i / (double)Math.Max(1, n - 1);
            double env = Math.Sin(Math.PI * p);
            env *= env;
            double s = Math.Sin(2d * Math.PI * 523.25d * t) * 0.72d
                     + Math.Sin(2d * Math.PI * 659.25d * t) * 0.28d;
            data[i] = Math.Clamp((float)(s * env * 0.35d), -0.9f, 0.9f);
        }
        return data;
    }
}
