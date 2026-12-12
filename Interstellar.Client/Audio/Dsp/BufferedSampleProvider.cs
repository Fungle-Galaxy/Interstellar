#pragma warning disable CS8618, CS8602, CS8603, CS8604
using NAudio.Utils;
using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Interstellar.Audio.Dsp;

internal class BufferedSampleProvider : ISampleProvider
{
    private CircularFloatBuffer circularBuffer;

    private readonly WaveFormat waveFormat;

    public bool ReadFully { get; set; }
    public int BufferLength { get; set; }

    public bool HoldOnUnderrun { get; set; }
    private int _holdTarget;
    private int _holdTargetMin;
    private int _holdTargetMax = int.MaxValue;
    private int _lastUnderrunTick = Environment.TickCount;
    private int _prevUnderrunTick = Environment.TickCount;
    private int _lastGrowTick = int.MinValue / 2;

    public int HoldTargetSamples
    {
        get => _holdTarget;
        set => _holdTarget = value;
    }
    public int HoldTargetMinSamples
    {
        get => _holdTargetMin;
        set => _holdTargetMin = value;
    }
    public int HoldTargetMaxSamples
    {
        get => _holdTargetMax;
        set => _holdTargetMax = value;
    }
    public int HoldTargetCurrent => _holdTarget;
    public int HoldTargetMs => (int)(1000L * _holdTarget / Math.Max(1, waveFormat.SampleRate));

    public void ApplyHoldTarget(int cushion)
    {
        HoldTargetSamples = cushion;
        HoldTargetMinSamples = cushion;
        HoldTargetMaxSamples = cushion * 2;
    }

    private const int StableHoldMs = 15000;
    private const int GrowClusterMs = 4000;
    private const int GrowMinIntervalMs = 1000;

    public int HoldExitIdleMs { get; set; } = 150;
    private volatile bool _hold = true;
    private int _lastWriteTick;

    public bool IsHolding => _hold;
    public int UnderrunCount;
    public int BufferedSamples => circularBuffer?.Count ?? 0;

    public TimeSpan BufferDuration
    {
        get
        {
            return TimeSpan.FromSeconds((double)BufferLength / (double)WaveFormat.AverageBytesPerSecond);
        }
        set
        {
            BufferLength = (int)(value.TotalSeconds * (double)WaveFormat.AverageBytesPerSecond);
        }
    }

    public bool DiscardOnBufferOverflow { get; set; }
    public int BufferedBytes
    {
        get
        {
            if (circularBuffer != null)
            {
                return circularBuffer.Count;
            }

            return 0;
        }
    }
    public TimeSpan BufferedDuration => TimeSpan.FromSeconds((double)BufferedBytes / (double)WaveFormat.AverageBytesPerSecond);
    public WaveFormat WaveFormat => waveFormat;
    public BufferedSampleProvider(WaveFormat waveFormat, int? bufferLength = null)
    {
        this.waveFormat = waveFormat;
        BufferLength = bufferLength ?? waveFormat.AverageBytesPerSecond * 5;
        ReadFully = true;
    }
    public void AddSamples(float[] buffer, int offset, int count)
    {
        _lastWriteTick = Environment.TickCount;
        if (circularBuffer == null)
        {
            circularBuffer = new CircularFloatBuffer(BufferLength);
        }
        if (circularBuffer.Write(buffer, offset, count) < count && !DiscardOnBufferOverflow)
        {
            throw new InvalidOperationException("Buffer full");
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int now = Environment.TickCount;
        AdaptiveHold(now);

        if (HoldOnUnderrun && _hold)
        {
            int need = _holdTarget;
            if (need < count) need = count;
            int have = circularBuffer?.Count ?? 0;
            bool stalled = have > 0 &&
                unchecked(now - _lastWriteTick) > HoldExitIdleMs;
            if (have < need && !stalled)
            {
                SampleFill.Clear(buffer, offset, count);
                return count;
            }
            _hold = false;
        }

        int num = 0;
        if (circularBuffer != null)
        {
            num = circularBuffer.Read(buffer, offset, count);
        }

        if (num < count)
        {
            if (HoldOnUnderrun) { _hold = true; UnderrunCount++; GrowHold(now); }

            if (ReadFully)
            {
                SampleFill.Clear(buffer, offset + num, count - num);
                num = count;
            }
        }

        return num;
    }

    private void GrowHold(int now)
    {
        bool jitter = unchecked(now - _prevUnderrunTick) <= GrowClusterMs;
        _prevUnderrunTick = now;
        if (!jitter) return;

        _lastUnderrunTick = now;
        if (_holdTarget <= 0 || _holdTarget >= _holdTargetMax) return;
        if (unchecked(now - _lastGrowTick) < GrowMinIntervalMs) return;
        _lastGrowTick = now;
        _holdTarget = Math.Min(_holdTargetMax, _holdTarget + StepSamples() * 2);
    }

    private void AdaptiveHold(int now)
    {
        if (!HoldOnUnderrun || _holdTarget <= _holdTargetMin) return;
        if (unchecked(now - _lastUnderrunTick) < StableHoldMs) return;
        _holdTarget = Math.Max(_holdTargetMin, _holdTarget - StepSamples());
        _lastUnderrunTick = now;
    }

    private int StepSamples()
    {
        int sr = Math.Max(1, waveFormat.SampleRate);
        return Math.Max(240, sr / 50);
    }

    public void ClearBuffer()
    {
        if (circularBuffer != null)
        {
            circularBuffer.Reset();
        }
        _hold = true;
        UnderrunCount = 0;
        _lastUnderrunTick = Environment.TickCount;
    }
}
