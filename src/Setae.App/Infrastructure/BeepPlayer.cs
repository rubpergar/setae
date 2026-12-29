using System.IO;
using System.Media;

namespace Setae.App.Infrastructure;

/// <summary>
/// Plays a two-note chime generated in code without depending on a specific output device.
/// </summary>
internal sealed class BeepPlayer : IDisposable
{
    private readonly SoundPlayer _player;
    private readonly MemoryStream _stream;
    private bool _disposed;

    public BeepPlayer()
    {
        _stream = new MemoryStream(ChimeWav.CreateWavData());
        _player = new SoundPlayer(_stream);
    }

    /// <summary>
    /// Plays the chime asynchronously without throwing when no output device is available.
    /// </summary>
    public void Play()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _player.Play();
        }
        catch
        {
            // Monitoring must continue when no output device is available.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            _player.Dispose();
        }
        catch
        {
            // Ignore errors during application shutdown.
        }

        _stream.Dispose();
    }
}
