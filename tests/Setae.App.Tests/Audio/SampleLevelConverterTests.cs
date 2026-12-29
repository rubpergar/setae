using NAudio.Wave;
using Setae.App.Audio;

namespace Setae.App.Tests;

public class SampleLevelConverterTests
{
    [Fact]
    public void ToRelativeLevel_EmptyBufferReturnsSilence()
    {
        var converter = new SampleLevelConverter(new WaveFormat(48_000, 16, 1));

        Assert.Equal(0f, converter.ToRelativeLevel([]));
    }

    [Fact]
    public void ToRelativeLevel_PartialSampleReturnsSilence()
    {
        var converter = new SampleLevelConverter(new WaveFormat(48_000, 16, 1));

        var level = converter.ToRelativeLevel([0x00]);

        Assert.False(float.IsNaN(level));
        Assert.Equal(0f, level);
    }

    [Fact]
    public void ToRelativeLevel_ConvertsPcm16Samples()
    {
        var converter = new SampleLevelConverter(new WaveFormat(48_000, 16, 1));
        var bytes = new byte[]
        {
            0x00, 0x40,
            0x00, 0xC0
        };

        var level = converter.ToRelativeLevel(bytes);

        Assert.InRange(level, 89f, 91f);
    }

    [Fact]
    public void ToRelativeLevel_IgnoresTrailingBytesThatDoNotFormASample()
    {
        var converter = new SampleLevelConverter(new WaveFormat(48_000, 16, 1));
        var bytes = new byte[]
        {
            0x00, 0x40,
            0x00, 0xC0,
            0xFF
        };

        var level = converter.ToRelativeLevel(bytes);

        Assert.InRange(level, 89f, 91f);
    }

    [Fact]
    public void ToRelativeLevel_UsesAllChannelsInTheBuffer()
    {
        var converter = new SampleLevelConverter(new WaveFormat(48_000, 16, 2));
        var bytes = new byte[]
        {
            0x00, 0x40, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00
        };

        var level = converter.ToRelativeLevel(bytes);

        Assert.InRange(level, 79f, 81f);
    }

    [Fact]
    public void ToRelativeLevel_ConvertsFloatAndIgnoresNonFiniteSamples()
    {
        var converter = new SampleLevelConverter(WaveFormat.CreateIeeeFloatWaveFormat(48_000, 1));
        var bytes = new byte[sizeof(float) * 2];
        Buffer.BlockCopy(new[] { 0.5f, float.NaN }, 0, bytes, 0, bytes.Length);

        var level = converter.ToRelativeLevel(bytes);

        Assert.InRange(level, 84f, 86f);
    }

    [Fact]
    public void ToRelativeLevel_ClampsFloatSamplesOutsideTheUnitRange()
    {
        var converter = new SampleLevelConverter(WaveFormat.CreateIeeeFloatWaveFormat(48_000, 1));
        var bytes = new byte[sizeof(float) * 4];
        Buffer.BlockCopy(new[] { 2f, 0f, 0f, 0f }, 0, bytes, 0, bytes.Length);

        var level = converter.ToRelativeLevel(bytes);

        Assert.InRange(level, 89f, 91f);
    }

    [Fact]
    public void Constructor_RejectsUnsupportedFormat()
    {
        var format = new WaveFormat(48_000, 24, 1);

        Assert.False(SampleLevelConverter.IsSupported(format));

        var exception = Assert.Throws<NotSupportedException>(() => new SampleLevelConverter(format));
        Assert.Contains("24 bits", exception.Message);
    }

    [Fact]
    public void IsSupported_RecognizesExtensiblePcm16AndFloat32()
    {
        Assert.True(SampleLevelConverter.IsSupported(new WaveFormatExtensible(48_000, 16, 1)));
        Assert.True(SampleLevelConverter.IsSupported(new WaveFormatExtensible(48_000, 32, 1)));
    }

    [Fact]
    public void IsSupported_RejectsUnsupportedBitDepthsAndExtensibleFormats()
    {
        Assert.False(SampleLevelConverter.IsSupported(new WaveFormat(48_000, 8, 1)));
        Assert.False(SampleLevelConverter.IsSupported(new WaveFormatExtensible(48_000, 24, 1)));
        Assert.Throws<NotSupportedException>(() => new SampleLevelConverter(new WaveFormatExtensible(48_000, 24, 1)));
    }

    [Fact]
    public void GetDuration_ConvertsByteCountUsingAverageBytesPerSecond()
    {
        var converter = new SampleLevelConverter(new WaveFormat(48_000, 16, 1));

        var duration = converter.GetDuration(9_600);

        Assert.InRange(duration.TotalMilliseconds, 99.0, 101.0);
    }
}
