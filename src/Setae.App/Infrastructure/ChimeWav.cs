using System.Buffers.Binary;

namespace Setae.App.Infrastructure;

internal static class ChimeWav
{
    private const int SampleRate = 44_100;
    private const double TauSeconds = 0.08;
    private const double PeakAmplitude = 0.35;
    private const int HeaderSize = 44;

    private static readonly short PeakSample = (short)(PeakAmplitude * short.MaxValue);

    private static readonly Note[] Notes =
    {
        new(660, 0.000, 0.110),
        new(990, 0.100, 0.250)
    };

    private static readonly byte[] CachedWavData = BuildWavData();

    /// <summary>
    /// Generates a 44,100 Hz mono PCM16 WAV containing the two chime notes.
    /// </summary>
    public static byte[] CreateWavData()
    {
        return CachedWavData;
    }

    private static byte[] BuildWavData()
    {
        var totalSamples = 0;

        foreach (var note in Notes)
        {
            totalSamples = Math.Max(totalSamples, note.StartSample + note.DurationSamples);
        }

        var samples = new short[totalSamples];

        foreach (var note in Notes)
        {
            var releaseSamples = (int)(note.DurationSamples * 0.15);

            for (var index = 0; index < note.DurationSamples; index++)
            {
                var sampleIndex = note.StartSample + index;
                var time = index / (double)SampleRate;
                var value = PeakSample
                    * Math.Sin(2d * Math.PI * note.Frequency * time)
                    * Math.Exp(-time / TauSeconds);

                if (note.DurationSamples - index <= releaseSamples)
                {
                    var releaseProgress = 1d - (note.DurationSamples - index) / (double)releaseSamples;
                    value *= 0.5d * (1d + Math.Cos(Math.PI * releaseProgress));
                }

                samples[sampleIndex] = (short)Math.Clamp(
                    samples[sampleIndex] + value,
                    short.MinValue,
                    short.MaxValue);
            }
        }

        var dataSize = totalSamples * 2;
        var wav = new byte[HeaderSize + dataSize];

        "RIFF"u8.CopyTo(wav.AsSpan(0));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4), 36 + dataSize);
        "WAVE"u8.CopyTo(wav.AsSpan(8));
        "fmt "u8.CopyTo(wav.AsSpan(12));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24), SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28), SampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(34), 16);
        "data"u8.CopyTo(wav.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40), dataSize);

        for (var index = 0; index < totalSamples; index++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(HeaderSize + index * 2), samples[index]);
        }

        return wav;
    }

    private readonly record struct Note(double Frequency, double StartSeconds, double DurationSeconds)
    {
        public int StartSample => (int)Math.Round(StartSeconds * SampleRate);

        public int DurationSamples => (int)Math.Round(DurationSeconds * SampleRate);
    }
}
