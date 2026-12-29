using Setae.App.Monitoring;

namespace Setae.App.Audio;

public sealed class AudioMonitor : IDisposable
{
    private readonly CaptureSessionFactory _sessionFactory;
    private readonly object _gate = new();
    private readonly object _queueGate = new();
    private SessionToken? _session;
    private MonitorSnapshot _snapshot = MonitorSnapshot.Stopped();
    private int _disposed;
    private Task _operationTail = Task.CompletedTask;
    private Task _cleanupTail = Task.CompletedTask;

    public AudioMonitor(AudioDeviceService deviceService)
        : this(CreateFactory(deviceService))
    {
    }

    internal AudioMonitor(CaptureSessionFactory sessionFactory)
    {
        ArgumentNullException.ThrowIfNull(sessionFactory);
        _sessionFactory = sessionFactory;
    }

    public event EventHandler? AlertTriggered;

    public MonitorSnapshot Snapshot => Volatile.Read(ref _snapshot);

    public Task StartAsync(MonitoringPreferences preferences)
    {
        ValidateStartPreferences(preferences);
        return EnqueueOperation(() => StartCore(preferences, restart: false));
    }

    public Task RestartAsync(MonitoringPreferences preferences)
    {
        ValidateStartPreferences(preferences);
        return EnqueueOperation(() => StartCore(preferences, restart: true));
    }

    public Task StopAsync()
    {
        return EnqueueOperation(StopCore);
    }

    public void UpdatePreferences(MonitoringPreferences preferences)
    {
        MonitoringPreferencesValidator.EnsureValid(preferences);

        lock (_gate)
        {
            _session?.Session?.UpdatePreferences(preferences);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        var stopTask = EnqueueOperation(StopCore);
        stopTask.GetAwaiter().GetResult();
    }

    private static CaptureSessionFactory CreateFactory(AudioDeviceService deviceService)
    {
        ArgumentNullException.ThrowIfNull(deviceService);

        return (deviceId, preferences, onLevel, onAlert, onStopped) =>
        {
            var device = deviceService.OpenCaptureDevice(deviceId);
            return new WasapiCaptureSession(device, preferences, onLevel, onAlert, onStopped);
        };
    }

    private static void ValidateStartPreferences(MonitoringPreferences preferences)
    {
        if (preferences is null)
        {
            throw new ArgumentNullException(nameof(preferences));
        }

        if (string.IsNullOrWhiteSpace(preferences.MicrophoneId))
        {
            throw new ArgumentException("Select a microphone before starting.", nameof(preferences));
        }

        MonitoringPreferencesValidator.EnsureValid(preferences);
    }

    private Task EnqueueOperation(Action operation)
    {
        lock (_queueGate)
        {
            var next = _operationTail.ContinueWith(
                _ => operation(),
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
            _operationTail = next;
            return next;
        }
    }

    private void StartCore(MonitoringPreferences preferences, bool restart)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        lock (_gate)
        {
            if (!restart && _session is not null)
            {
                return;
            }
        }

        StopCore();

        var token = new SessionToken();

        try
        {
            var session = _sessionFactory(
                preferences.MicrophoneId!,
                preferences,
                (level, state) => OnLevel(token, level, state),
                () => OnAlert(token),
                exception => OnStopped(token, exception));
            token.Attach(session);

            lock (_gate)
            {
                _session = token;
            }

            session.Start();

            lock (_gate)
            {
                if (ReferenceEquals(_session, token))
                {
                    PublishSnapshot(new MonitorSnapshot(true, 0f, AlertState.Normal, null));
                }
            }
        }
        catch (Exception exception)
        {
            lock (_gate)
            {
                if (ReferenceEquals(_session, token))
                {
                    _session = null;
                }
            }

            token.DisposeSession();
            DrainCleanup();
            PublishSnapshot(MonitorSnapshot.Stopped(DescribeCaptureError(exception)));
        }

        DrainCleanup();
    }

    private void StopCore()
    {
        SessionToken? token;

        lock (_gate)
        {
            token = _session;
            _session = null;
            PublishSnapshot(MonitorSnapshot.Stopped());
        }

        token?.DisposeSession();
        DrainCleanup();
    }

    private void OnLevel(SessionToken token, float level, AlertState state)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_session, token))
            {
                PublishSnapshot(new MonitorSnapshot(true, level, state, null));
            }
        }
    }

    private void OnAlert(SessionToken token)
    {
        EventHandler? alertHandler;

        lock (_gate)
        {
            if (!ReferenceEquals(_session, token))
            {
                return;
            }

            alertHandler = AlertTriggered;
        }

        alertHandler?.Invoke(this, EventArgs.Empty);
    }

    private void OnStopped(SessionToken token, Exception? exception)
    {
        lock (_queueGate)
        {
            lock (_gate)
            {
                if (!ReferenceEquals(_session, token))
                {
                    return;
                }

                _session = null;
                var errorMessage = exception is null
                    ? "Capture stopped. Check that the microphone is still connected."
                    : DescribeCaptureError(exception);
                PublishSnapshot(MonitorSnapshot.Stopped(errorMessage));
                ScheduleCleanupLocked(token);
            }
        }
    }

    private void ScheduleCleanupLocked(SessionToken token)
    {
        _cleanupTail = _cleanupTail.ContinueWith(
            _ => token.DisposeSession(),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    private void DrainCleanup()
    {
        Task cleanup;

        lock (_queueGate)
        {
            cleanup = _cleanupTail;
        }

        cleanup.GetAwaiter().GetResult();
    }

    private void PublishSnapshot(MonitorSnapshot snapshot)
    {
        Volatile.Write(ref _snapshot, snapshot);
    }

    private static string DescribeCaptureError(Exception exception)
    {
        if (exception is UnauthorizedAccessException || exception.HResult == unchecked((int)0x80070005))
        {
            return "Microphone access is blocked. Check Settings > Privacy & security > Microphone.";
        }

        return $"Capture could not start or continue: {exception.Message} Check that the microphone is connected and try again.";
    }

    private sealed class SessionToken
    {
        private int _disposed;
        private ICaptureSession? _session;

        public ICaptureSession? Session => Volatile.Read(ref _session);

        public void Attach(ICaptureSession session)
        {
            Volatile.Write(ref _session, session);
        }

        public void DisposeSession()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            var session = Volatile.Read(ref _session);

            if (session is null)
            {
                return;
            }

            try
            {
                session.Dispose();
            }
            catch
            {
                // Cleanup must continue even if a capture session fails to release its resources.
            }
        }
    }
}
