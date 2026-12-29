using System.Buffers.Binary;
using NAudio.Wave;

namespace Setae.App.Audio;

internal sealed class SampleLevelConverter
{
    private static readonly Guid PcmSubFormat = new("00000001-0000-0010-8000-00AA00389B71");
    private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00AA00389B71");

    private readonly int _bytesPerSample;
    private readonly bool _isFloat32;
    private readonly double _bytesPerSecond;

    public SampleLevelConverter(WaveFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);

        var isFloat32 = IsFloat32(format);
        var isPcm16 = IsPcm16(format);

        if ((!isFloat32 && !isPcm16) || format.AverageBytesPerSecond <= 0 || format.BlockAlign <= 0)
        {
            throw new NotSupportedException(
                $"The capture format is not supported: {format.Encoding}, {format.BitsPerSample} bits.");
        }

        _bytesPerSample = format.BitsPerSample / 8;
        _isFloat32 = isFloat32;
        _bytesPerSecond = format.AverageBytesPerSecond;
    }

    public static bool IsSupported(WaveFormat format)
    {
        return IsFloat32(format) || IsPcm16(format);
    }

    private static bool IsFloat32(WaveFormat format)
    {
        return (format.Encoding == WaveFormatEncoding.IeeeFloat
                || format is WaveFormatExtensible floatExtensible
                && floatExtensible.SubFormat == IeeeFloatSubFormat)
            && format.BitsPerSample == 32;
    }

    private static bool IsPcm16(WaveFormat format)
    {
        return (format.Encoding == WaveFormatEncoding.Pcm
                || format is WaveFormatExtensible pcmExtensible
                && pcmExtensible.SubFormat == PcmSubFormat)
            && format.BitsPerSample == 16;
    }

    /// <summary>
    /// Calculates the buffer's relative level (0..100) using RMS across all samples and channels.
    /// The samples are not retained or copied after calculation.
    /// </summary>
    public float ToRelativeLevel(ReadOnlySpan<byte> audioBytes)
    {
        var sampleCount = audioBytes.Length / _bytesPerSample;

        if (sampleCount == 0)
        {
            return 0f;
        }

        var sumOfSquares = 0d;

        if (_isFloat32)
        {
            for (var index = 0; index < sampleCount; index++)
            {
                var bits = BinaryPrimitives.ReadInt32LittleEndian(audioBytes[(index * 4)..]);
                var sample = BitConverter.Int32BitsToSingle(bits);
                var normalized = float.IsFinite(sample) ? Math.Clamp(sample, -1f, 1f) : 0f;
                sumOfSquares += normalized * normalized;
            }
        }
        else
        {
            for (var index = 0; index < sampleCount; index++)
            {
                var sample = BinaryPrimitives.ReadInt16LittleEndian(audioBytes[(index * 2)..]) / 32768f;
                sumOfSquares += sample * sample;
            }
        }

        var rms = (float)Math.Sqrt(sumOfSquares / sampleCount);
        return AudioLevel.DbfsToRelative(AudioLevel.RmsToDbfs(rms));
    }

    public TimeSpan GetDuration(int byteCount)
    {
        return TimeSpan.FromSeconds(byteCount / _bytesPerSecond);
    }
}
