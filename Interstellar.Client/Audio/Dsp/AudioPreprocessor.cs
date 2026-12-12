using System;

namespace Interstellar.Audio.Dsp;

internal sealed class AudioPreprocessor
{
    private const float SampleRate = 48000f;
    private const float HighPassFreq = 90f;

    private readonly float _b0, _b1, _b2, _a1, _a2;
    private float _x1, _x2, _y1, _y2;
    private float _dc;
    private float _env;
    private float _rms;
    private float _envPeak;
    private float _noiseFloor;
    private float _gain = 1f;
    private float _agcGain = 1f;
    private float _limiterGain = 1f;
    private bool _inited;
    private float _vadHangover;
    private const float VADHangoverSeconds = 0.35f;

    private const float AgcTargetRms = 0.10f;
    private const float AgcMinGain = 0.30f;
    private const float AgcMaxGain = 8.0f;

    private volatile bool _deviceAec;
    private volatile bool _deviceNs;
    private volatile bool _deviceAgc;

    public bool IsSpeech { get; private set; }

    public AudioPreprocessor()
    {
        float w = 2f * MathF.PI * HighPassFreq / SampleRate;
        float c = MathF.Cos(w);
        float alpha = MathF.Sin(w) / (2f * 0.70710678f);
        float a0 = 1f + alpha;
        float bH = (1f + c) * 0.5f;
        _b0 = bH / a0;
        _b1 = -(1f + c) / a0;
        _b2 = bH / a0;
        _a1 = (-2f * c) / a0;
        _a2 = (1f - alpha) / a0;
    }

    public void SetDeviceDsp(bool aec, bool ns, bool agc)
    {
        _deviceAec = aec;
        _deviceNs = ns;
        _deviceAgc = agc;
    }

    public static float SoftClip(float x)
    {
        if (!float.IsFinite(x)) return 0f;
        if (x > 0.95f)
        {
            float t = x - 0.95f;
            return 0.95f + 0.049f * (t / (t + 0.05f));
        }
        if (x < -0.95f)
        {
            float t = -x - 0.95f;
            return -0.95f - 0.049f * (t / (t + 0.05f));
        }
        return x;
    }

    public static void ApplyGain(float[] samples, int count, float gain)
    {
        if (samples == null || count <= 0) return;
        if (!float.IsFinite(gain)) gain = 1f;
        for (int i = 0; i < count; i++)
            samples[i] = SoftClip(samples[i] * gain);
    }

    public void Process(float[] samples, int count, bool noiseSuppression, bool echoCancellation, float farEndLevel)
    {
        if (samples == null || count <= 0) return;

        float sum = 0f;
        for (int i = 0; i < count; i++) sum += samples[i];
        float mean = sum / count;
        _dc += (mean - _dc) * 0.01f;

        float max = 0f;
        float sumSq = 0f;
        for (int i = 0; i < count; i++)
        {
            float x = samples[i] - _dc;
            float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x;
            _y2 = _y1; _y1 = y;

            float clamped = y < -1f ? -1f : (y > 1f ? 1f : y);
            samples[i] = clamped;
            float abs = clamped < 0f ? -clamped : clamped;
            if (abs > max) max = abs;
            sumSq += clamped * clamped;
        }
        _rms = MathF.Sqrt(sumSq / count);

        float envK = max > _env ? 0.30f : 0.05f;
        _env += (max - _env) * envK;

        if (max > _envPeak) _envPeak = max;
        else _envPeak *= 0.998f;

        bool wasSpeech = IsSpeech;
        if (!_inited) { _noiseFloor = _envPeak; _inited = true; }
        if (_envPeak < _noiseFloor)
            _noiseFloor = _noiseFloor * 0.998f + _envPeak * 0.002f;
        else if (!wasSpeech)
            _noiseFloor = _noiseFloor * 0.9995f + _envPeak * 0.0005f;

        float vadThresh = MathF.Max(_noiseFloor * 2.2f, 0.0025f);
        float frameSeconds = count / SampleRate;
        if (_env > vadThresh) _vadHangover = VADHangoverSeconds;
        else _vadHangover -= frameSeconds;
        IsSpeech = _vadHangover > 0f;

        float target = 1f;

        if (noiseSuppression && !_deviceNs)
        {
            float speechThresh = MathF.Max(_noiseFloor * 3.2f, 0.004f);
            float snr = _env / MathF.Max(_noiseFloor, 1e-5f);
            if (!IsSpeech)
            {
                float gate = Math.Clamp((snr - 0.8f) / 2.5f, 0f, 1f);
                target = 0.10f + 0.90f * gate;
            }
            else if (_env < speechThresh)
            {
                float r = Math.Clamp(_env / speechThresh, 0f, 1f);
                target = 0.65f + 0.35f * r;
            }
        }

        float echoTarget = 1f;
        if (echoCancellation && !_deviceAec && farEndLevel > 0.004f)
        {
            float near = MathF.Max(_env, _rms * 1.5f);
            float ratio = near / MathF.Max(farEndLevel, 1e-4f);
            float escape = Math.Clamp(ratio - 1f, 0f, 1f);
            echoTarget = 0.06f + 0.72f * escape;
            target = MathF.Min(target, echoTarget);
        }

        float gk = target < _gain ? 0.35f : 0.08f;
        _gain += (target - _gain) * gk;

        bool echoDuck = echoTarget < 0.5f;

        if (!_deviceAgc && !echoDuck && IsSpeech && _rms > 0.0015f)
        {
            float desired = Math.Clamp(AgcTargetRms / _rms, AgcMinGain, AgcMaxGain);
            float agcK = desired < _agcGain ? 0.12f : 0.025f;
            _agcGain += (desired - _agcGain) * agcK;
            _agcGain = Math.Clamp(_agcGain, AgcMinGain, AgcMaxGain);
        }
        else if (_deviceAgc)
        {
            _agcGain = 1f;
        }

        float appliedGain = _gain * (echoDuck ? 1f : _agcGain);
        float postPeak = max * appliedGain;
        float limiterTarget = postPeak > 0.95f ? 0.95f / postPeak : 1f;
        float limiterK = limiterTarget < _limiterGain ? 0.5f : 0.01f;
        _limiterGain += (limiterTarget - _limiterGain) * limiterK;
        _limiterGain = Math.Clamp(_limiterGain, 0.10f, 1f);

        ApplyGain(samples, count, appliedGain * _limiterGain);
    }
}
