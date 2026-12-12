using System;
using System.Threading;

namespace Interstellar.Android;

internal sealed class AndroidDeviceMicrophone : IDisposable
{
    private const int AudioSourceVoiceCommunication = 7;
    private const int ChannelInMono = 16;
    private const int EncodingPcmFloat = 4;
    private const int StateInitialized = 1;
    private const int ReadBlocking = 0;

    private AndroidJniRef? _record;
    private AndroidJniRef? _aec;
    private AndroidJniRef? _ns;
    private AndroidJniRef? _agc;
    private Thread? _thread;
    private ManualMicrophone? _sink;
    private float[] _frame = Array.Empty<float>();
    private volatile bool _running;
    private int _emptyReads;

    public bool IsRunning => _running;
    public bool AecActive { get; private set; }
    public bool NsActive { get; private set; }
    public bool AgcActive { get; private set; }

    public bool TryStart(ManualMicrophone sink, int sampleRate, int frameSamples)
    {
        if (sink == null || sampleRate <= 0 || frameSamples <= 0) return false;
        if (!AndroidJniRef.Available) return false;

        try
        {
            var recordClass = AndroidJniRef.NewClass("android.media.AudioRecord");
            if (recordClass == null) return false;

            int minBuffer = recordClass.CallStatic<int>(
                "getMinBufferSize", sampleRate, ChannelInMono, EncodingPcmFloat);
            recordClass.Dispose();
            if (minBuffer <= 0)
            {
                LogWarning($"buffer size {minBuffer}");
                return false;
            }

            int bufferBytes = Math.Max(minBuffer * 4, sampleRate * 4 / 10);
            _record = AndroidJniRef.NewObject(
                "android.media.AudioRecord",
                AudioSourceVoiceCommunication,
                sampleRate,
                ChannelInMono,
                EncodingPcmFloat,
                bufferBytes);
            if (_record == null) return false;

            if (_record.Call<int>("getState") != StateInitialized)
            {
                LogWarning("record state");
                Dispose();
                return false;
            }

            int actualRate = _record.Call<int>("getSampleRate");
            if (actualRate != sampleRate)
            {
                LogWarning($"rate {actualRate}");
                Dispose();
                return false;
            }

            _frame = new float[frameSamples];
            _sink = sink;

            int session = _record.Call<int>("getAudioSessionId");
            if (VoiceConfig.EchoCancellation)
                _aec = CreateEffect("android.media.audiofx.AcousticEchoCanceler", session, "AEC");
            if (VoiceConfig.NoiseSuppression)
                _ns = CreateEffect("android.media.audiofx.NoiseSuppressor", session, "NS");
            if (VoiceConfig.AndroidDeviceAgc)
                _agc = CreateEffect("android.media.audiofx.AutomaticGainControl", session, "AGC");

            AecActive = _aec != null;
            NsActive = _ns != null;
            AgcActive = _agc != null;

            if (!AecActive && !NsActive && !AgcActive)
            {
                LogWarning("no device effects");
                Dispose();
                return false;
            }

            _record.CallVoid("startRecording");
            _running = true;
            _thread = new Thread(ReadLoop)
            {
                IsBackground = true,
                Name = "VC Android Device Mic",
                Priority = ThreadPriority.AboveNormal,
            };
            _thread.Start();

            LogInfo($"device 48k buf={bufferBytes} aec={AecActive} ns={NsActive} agc={AgcActive}");
            return true;
        }
        catch (Exception ex)
        {
            LogWarning("start: " + ex.Message);
            Dispose();
            return false;
        }
    }

    private void ReadLoop()
    {
        try
        {
            var process = AndroidJniRef.NewClass("android.os.Process");
            process?.CallStaticVoid("setThreadPriority", -16);
            process?.Dispose();
        }
        catch { }

        var record = _record;
        if (record == null) { _running = false; return; }

        while (_running)
        {
            int read;
            try
            {
                read = record.Call<int>("read", _frame, 0, _frame.Length, ReadBlocking);
            }
            catch (Exception ex)
            {
                if (_running) LogWarning("read: " + ex.Message);
                break;
            }

            if (read > 0)
            {
                _emptyReads = 0;
                try
                {
                    _sink?.PushAudioData(_frame, 0, read);
                }
                catch (Exception ex)
                {
                    LogWarning("sink: " + ex.Message);
                    break;
                }
            }
            else if (read < 0)
            {
                if (_running) LogWarning($"read {read}");
                break;
            }
            else
            {
                if (++_emptyReads > 200)
                {
                    LogWarning("no samples");
                    break;
                }
                Thread.Sleep(5);
            }
        }

        _running = false;
    }

    private AndroidJniRef? CreateEffect(string className, int session, string label)
    {
        try
        {
            var effectClass = AndroidJniRef.NewClass(className);
            if (effectClass == null) return null;
            if (!effectClass.CallStatic<bool>("isAvailable"))
            {
                effectClass.Dispose();
                return null;
            }

            effectClass.Dispose();
            var effect = AndroidJniRef.NewObject(className, session);
            if (effect == null) return null;

            int result = effect.Call<int>("setEnabled", true);
            if (result != 0)
            {
                LogWarning($"{label} enable {result}");
                effect.Dispose();
                return null;
            }

            return effect;
        }
        catch (Exception ex)
        {
            LogDebug($"{label}: {ex.Message}");
            return null;
        }
    }

    private static void DisposeEffect(AndroidJniRef? effect)
    {
        if (effect == null) return;
        try { effect.CallVoid("release"); } catch { }
        effect.Dispose();
    }

    public void Dispose()
    {
        _running = false;

        try { _record?.CallVoid("stop"); } catch { }

        var thread = _thread;
        _thread = null;
        if (thread != null)
        {
            try { thread.Join(500); } catch { }
        }

        DisposeEffect(_aec); _aec = null;
        DisposeEffect(_ns); _ns = null;
        DisposeEffect(_agc); _agc = null;

        try { _record?.CallVoid("release"); } catch { }
        _record?.Dispose();
        _record = null;
        _sink = null;
        AecActive = false;
        NsActive = false;
        AgcActive = false;
    }

    private static void LogInfo(string message)
        => InterstellarPlugin.Logger?.LogInfo("[Mic] " + message);

    private static void LogWarning(string message)
        => InterstellarPlugin.Logger?.LogWarning("[Mic] " + message);

    private static void LogDebug(string message)
        => InterstellarPlugin.Logger?.LogDebug("[Mic] " + message);
}
