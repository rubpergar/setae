using System.Buffers.Binary;
using System.Text;
using NAudio.Wave;
using Setae.App.Infrastructure;

namespace Setae.App.Tests;

public class BeepPlayerTests
{
    [Fact]
    public void CreateWavData_ProducesValidWavHeader()
    {
        var data = ChimeWav.CreateWavData();

        Assert.Equal("RIFF", ReadAscii(data, 0, 4));
        Assert.Equal(data.Length - 8, ReadInt32(data, 4));
        Assert.Equal("WAVE", ReadAscii(data, 8, 4));
        Assert.Equal("fmt ", ReadAscii(data, 12, 4));
        Assert.Equal(16, ReadInt32(data, 16));
        Assert.Equal(1, ReadInt16(data, 20));
        Assert.Equal(1, ReadInt16(data, 22));
        Assert.Equal(44_100, ReadInt32(data, 24));
        Assert.Equal(44_100 * 2, ReadInt32(data, 28));
        Assert.Equal(2, ReadInt16(data, 32));
        Assert.Equal(16, ReadInt16(data, 34));
        Assert.Equal("data", ReadAscii(data, 36, 4));
        Assert.Equal(data.Length - 44, ReadInt32(data, 40));
    }

    [Fact]
    public void CreateWavData_ReportsExpectedFormatAndDuration()
    {
        using var stream = new MemoryStream(ChimeWav.CreateWavData());
        using var reader = new WaveFileReader(stream);

        Assert.Equal(44_100, reader.WaveFormat.SampleRate);
        Assert.Equal(16, reader.WaveFormat.BitsPerSample);
        Assert.Equal(1, reader.WaveFormat.Channels);
        Assert.Equal(2, reader.WaveFormat.BlockAlign);
        Assert.InRange(reader.TotalTime.TotalMilliseconds, 349d, 351d);
    }

    [Fact]
    public void CreateWavData_ContainsSignalInBothNotes()
    {
        using var stream = new MemoryStream(ChimeWav.CreateWavData());
        using var reader = new WaveFileReader(stream);
        var samples = ReadAllSamples(reader);
        var sampleRate = reader.WaveFormat.SampleRate;

        var firstNoteEnergy = MeanSquare(samples, 0.010, 0.090, sampleRate);
        var secondNoteEnergy = MeanSquare(samples, 0.200, 0.300, sampleRate);

        Assert.True(firstNoteEnergy > 10_000d, $"First note energy was {firstNoteEnergy}.");
        Assert.True(secondNoteEnergy > 10_000d, $"Second note energy was {secondNoteEnergy}.");
    }

    [Fact]
    public void Dispose_IsIdempotentAndPlayAfterDisposeDoesNotThrow()
    {
        var player = new BeepPlayer();

        player.Dispose();
        player.Dispose();
        player.Play();
    }

    private static short[] ReadAllSamples(WaveFileReader reader)
    {
        var buffer = new byte[4096];
        using var collected = new MemoryStream();
        int read;

        while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            collected.Write(buffer, 0, read);
        }

        var bytes = collected.ToArray();
        var samples = new short[bytes.Length / 2];

        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(index * 2));
        }

        return samples;
    }

    private static double MeanSquare(short[] samples, double startSeconds, double endSeconds, int sampleRate)
    {
        var start = (int)Math.Round(startSeconds * sampleRate);
        var end = (int)Math.Round(endSeconds * sampleRate);

        Assert.InRange(start, 0, samples.Length);
        Assert.InRange(end, start, samples.Length);

        var sum = 0d;

        for (var index = start; index < end; index++)
        {
            sum += (double)samples[index] * samples[index];
        }

        return sum / (end - start);
    }

    private static short ReadInt16(byte[] data, int offset)
    {
        return BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(offset));
    }

    private static int ReadInt32(byte[] data, int offset)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
    }

    private static string ReadAscii(byte[] data, int offset, int length)
    {
        return Encoding.ASCII.GetString(data, offset, length);
    }
}
