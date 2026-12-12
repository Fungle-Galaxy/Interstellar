using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace Interstellar.Android;

public class AndroidSpeaker : IDisposable
{
    private const int SampleRate = 48000;
    private const int Channels = 2;

    private readonly ManualSpeaker _manualSpeaker;

    private AudioSource? _audioSource;
    private AudioClip? _clip;
    private AudioClip? _silentClip;
    private GameObject? _gameObject;

    private AndroidAudioFilter? _filter;
    private bool _usingFilter;
    private float _filterStart;
    private int _lastFilterCallbacks;

    private float[] _callbackScratch = Array.Empty<float>();

    private Action<Il2CppStructArray<float>>? _pcmManaged;
    private AudioClip.PCMReaderCallback? _pcmCb;
    private bool _started, _disposed;

    public ManualSpeaker Speaker => _manualSpeaker;

    public AndroidSpeaker()
    {
        _manualSpeaker = new ManualSpeaker(null);
    }

    public void Setup()
    {
        _gameObject = new GameObject("VC_AndroidSpeaker");
        UnityEngine.Object.DontDestroyOnLoad(_gameObject);

        _audioSource = _gameObject.AddComponent<AudioSource>();
        _audioSource.loop = true;
        _audioSource.volume = 1f;
        _audioSource.spatialBlend = 0f;
    }

    public void StartPlayback()
    {
        if (_started) return;

        if (VoiceConfig.AndroidFilterPlayback && TryStartFilterPlayback())
        {
            _started = true;
            return;
        }
        StartUnityPlayback();
    }

    private bool TryStartFilterPlayback()
    {
        try
        {
            AndroidAudioFilter.Source = _manualSpeaker;
            AndroidAudioFilter.ResetCallbacks();

            _silentClip = AudioClip.Create("VC_Silent", SampleRate / 10, Channels, SampleRate, false);
            _filter = _gameObject!.AddComponent<AndroidAudioFilter>();
            if (_filter == null)
            {
                CleanupFilter();
                return false;
            }

            _audioSource!.clip = _silentClip;
            _audioSource!.loop = true;
            _audioSource!.Play();
            _usingFilter = true;
            _filterStart = Time.unscaledTime;
            _lastFilterCallbacks = 0;
            return true;
        }
        catch (Exception)
        {
            InterstellarPlugin.Logger.LogDebug("[Spk] filter unavailable");
            CleanupFilter();
            return false;
        }
    }

    private void CleanupFilter()
    {
        AndroidAudioFilter.Source = null;
        _usingFilter = false;
        if (_audioSource != null)
        {
            _audioSource.Stop();
            _audioSource.clip = null;
        }
        if (_silentClip != null)
        {
            UnityEngine.Object.Destroy(_silentClip);
            _silentClip = null;
        }
        if (_filter != null)
        {
            UnityEngine.Object.Destroy(_filter);
            _filter = null;
        }
    }

    private void StartUnityPlayback()
    {
        CleanupFilter();
        _pcmManaged ??= new Action<Il2CppStructArray<float>>(OnPcmRead);
        _pcmCb ??= DelegateSupport.ConvertDelegate<AudioClip.PCMReaderCallback>(_pcmManaged);
        if (_pcmCb == null)
            throw new InvalidOperationException("Failed to create IL2CPP PCM reader callback.");

        _clip ??= AudioClip.Create("VC_Out", SampleRate / 10, Channels, SampleRate, true, _pcmCb);
        _audioSource!.clip = _clip;
        _audioSource!.Play();
        _started = true;
    }

    public void Warmup()
    {
        if (!_started && !_disposed && _gameObject != null)
        {
            StartPlayback();
        }
    }

    public void Update()
    {
        if (!_started || _disposed) return;

        if (_usingFilter)
        {
            int callbacks = AndroidAudioFilter.CallbackCount;
            if (Time.unscaledTime - _filterStart > 1.0f && callbacks == _lastFilterCallbacks)
            {
                InterstellarPlugin.Logger.LogWarning("[Spk] filter silent");
                CleanupFilter();
                StartUnityPlayback();
                return;
            }
            _lastFilterCallbacks = callbacks;
        }
    }

    private void OnPcmRead(Il2CppStructArray<float> data)
    {
        if (_callbackScratch.Length != data.Length)
        {
            _callbackScratch = new float[data.Length];
        }

        try
        {
            _manualSpeaker.Read(_callbackScratch);
        }
        catch
        {
            Array.Clear(_callbackScratch, 0, _callbackScratch.Length);
        }

        const float androidSpeakerGain = 2f;
        for (int i = 0; i < data.Length; i++)
        {
            float sample = _callbackScratch[i] * androidSpeakerGain;
            data[i] = float.IsFinite(sample)
                ? AudioPreprocessor.SoftClip(sample)
                : 0f;
        }
    }

    public void Stop()
    {
        CleanupFilter();
        if (_audioSource != null) { _audioSource.Stop(); _audioSource.clip = null; }
        if (_clip != null) { UnityEngine.Object.Destroy(_clip); _clip = null; }
        if (_gameObject != null) { UnityEngine.Object.Destroy(_gameObject); _gameObject = null; }
        _audioSource = null;
        _started = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}
