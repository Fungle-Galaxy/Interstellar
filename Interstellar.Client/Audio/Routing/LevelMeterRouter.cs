using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Interstellar.Audio.Routing;

public class LevelMeterRouter : AbstractAudioNodeProvider<LevelMeterRouter.Property>
{
    public class Property : ISampleProvider
    {
        private ISampleProvider sourceProvider;
        public float Decay { get; set; } = 0.5f;
        public float Level { get; private set; } = 0.0f;
        public float RmsLevel { get; private set; } = 0.0f;
        WaveFormat ISampleProvider.WaveFormat => sourceProvider.WaveFormat;

        int ISampleProvider.Read(float[] buffer, int offset, int count)
        {
            int read = sourceProvider.Read(buffer, offset, count);
            Level -= Decay * ((float)count / (float)AudioConstants.ClockRate);
            if (Level < 0.0f) Level = 0.0f;
            float sumSq = 0f;
            for (int i = 0; i < read; i++)
            {
                float sample = buffer[offset + i];
                float abs = sample < 0f ? -sample : sample;
                if (Level < abs) Level = abs;
                sumSq += sample * sample;
            }
            if (Level > 1.0f) Level = 1.0f;

            float frameRms = read > 0 ? MathF.Sqrt(sumSq / read) : 0f;
            float k = frameRms > RmsLevel ? 0.25f : 0.03f;
            RmsLevel += (frameRms - RmsLevel) * k;
            return read;
        }

        internal Property(ISampleProvider source)
        {
            this.sourceProvider = source;
        }
    }

    protected internal override bool ShouldBeGivenStereoInput => false;
    protected internal override bool IsEndpoint => false;
    internal override ISampleProvider GenerateProcessor(ISampleProvider source)
    {
        return new Property(source);
    }

}
