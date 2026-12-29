using NAudio.CoreAudioApi;
using NAudio.Wave;
using Setae.App.Monitoring;

namespace Setae.App.Audio;

internal sealed class WasapiCaptureSession : ICaptureSession
{
    private readonly MMDevice _device;
    private readonly WasapiCapture _capture;
    private readonly object _gate = new();
    private readonly Action<float, AlertState> _levelHandler;
    private readonly Action _alertHandler;
    private readonly Action<Exception?> _stoppedHandler;
    private readonly SampleLevelConverter _levelConverter;

    private LevelSmoother _smoother;
    private AlertDetector _detector;
    private int _disposed;

    public WasapiCaptureSession(
        MMDevice device,
        MonitoringPreferences preferences,
        Action<float, AlertState> levelHandler,
        Action alertHandler,
        Action<Exception?> stoppedHandler)
    {
        _device = device;

        try
        {
            MonitoringPreferencesValidator.EnsureValid(preferences);

            _capture = new WasapiCapture(device, useEventSync: true)
            {
                ShareMode = AudioClientShareMode.Shared
            };
        }
        catch
        {
            DisposeDeviceQuietly(_device);
            throw;
        }

        try
        {
            _levelConverter = new SampleLevelConverter(_capture.WaveFormat);
            _levelHandler = levelHandler;
            _alertHandler = alertHandler;
            _stoppedHandler = stoppedHandler;
            _smoother = new LevelSmoother();
            _detector = new AlertDetector(preferences);

            _capture.DataAvailable += CaptureOnDataAvailable;
            _capture.RecordingStopped += CaptureOnRecordingStopped;
        }
        catch
        {
            DisposeCaptureAndDeviceQuietly();
            throw;
        }
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        _capture.StartRecording();
    }

    public void UpdatePreferences(MonitoringPreferences preferences)
    {
        MonitoringPreferencesValidator.EnsureValid(preferences);

        lock (_gate)
        {
            _detector.UpdatePreferences(preferences);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _capture.DataAvailable -= CaptureOnDataAvailable;
        _capture.RecordingStopped -= CaptureOnRecordingStopped;

        try
        {
            _capture.StopRecording();
        }
        catch
        {
            // Capture may have stopped because the device disappeared.
        }

        DisposeCaptureAndDeviceQuietly();
    }

    private void CaptureOnDataAvailable(object? sender, WaveInEventArgs args)
    {
        if (Volatile.Read(ref _disposed) != 0 || args.BytesRecorded <= 0)
        {
            return;
        }

        var relativeLevel = _levelConverter.ToRelativeLevel(args.Buffer.AsSpan(0, args.BytesRecorded));
        var elapsed = _levelConverter.GetDuration(args.BytesRecorded);
        float smoothedLevel;
        AlertState state;
        bool triggered;

        lock (_gate)
        {
            smoothedLevel = _smoother.Update(relativeLevel, elapsed);
            triggered = _detector.Process(smoothedLevel, elapsed);
            state = _detector.State;
        }

        _levelHandler(smoothedLevel, state);

        if (triggered)
        {
            _alertHandler();
        }
    }

    private void CaptureOnRecordingStopped(object? sender, StoppedEventArgs args)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _stoppedHandler(args.Exception);
    }

    private void DisposeCaptureAndDeviceQuietly()
    {
        try
        {
            _capture.Dispose();
        }
        catch
        {
            // Continue releasing the device.
        }

        DisposeDeviceQuietly(_device);
    }

    private static void DisposeDeviceQuietly(MMDevice device)
    {
        try
        {
            device.Dispose();
        }
        catch
        {
            // No other resources remain to release.
        }
    }
}
