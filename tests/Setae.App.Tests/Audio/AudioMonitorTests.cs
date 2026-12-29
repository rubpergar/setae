using System.Runtime.InteropServices;
using Setae.App.Audio;
using Setae.App.Monitoring;

namespace Setae.App.Tests;

public class AudioMonitorTests
{
    [Fact]
    public void Snapshot_IsStoppedInitially()
    {
        using var harness = new MonitorHarness();

        var snapshot = harness.Monitor.Snapshot;

        Assert.False(snapshot.IsRunning);
        Assert.Equal(0f, snapshot.Level);
        Assert.Equal(AlertState.Normal, snapshot.AlertState);
        Assert.Null(snapshot.ErrorMessage);
    }

    [Fact]
    public void StartAsync_ValidatesBeforeEnqueueAndDoesNotCallFactory()
    {
        using var harness = new MonitorHarness();

        Assert.Throws<ArgumentNullException>(() =>
        {
            _ = harness.Monitor.StartAsync(null!);
        });
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            _ = harness.Monitor.StartAsync(new MonitoringPreferences { MicrophoneId = "mic-1", Threshold = 101f });
        });

        var missingMicrophone = Assert.Throws<ArgumentException>(() =>
        {
            _ = harness.Monitor.StartAsync(MonitoringPreferences.Defaults);
        });
        Assert.Equal("preferences", missingMicrophone.ParamName);
        Assert.Contains("Select a microphone before starting.", missingMicrophone.Message);

        var blankMicrophone = Assert.Throws<ArgumentException>(() =>
        {
            _ = harness.Monitor.StartAsync(new MonitoringPreferences { MicrophoneId = "   " });
        });
        Assert.Equal("preferences", blankMicrophone.ParamName);
        Assert.Contains("Select a microphone before starting.", blankMicrophone.Message);

        Assert.Throws<ArgumentNullException>(() =>
        {
            _ = harness.Monitor.RestartAsync(null!);
        });

        Assert.Empty(harness.GetRequestedDeviceIds());
        Assert.Empty(harness.GetSessions());
    }

    [Fact]
    public async Task StartAsync_UsesMicrophoneIdAndPublishesRunningSnapshot()
    {
        using var harness = new MonitorHarness();
        var preferences = new MonitoringPreferences { MicrophoneId = "mic-42" };

        await harness.Monitor.StartAsync(preferences);

        var session = Assert.Single(harness.GetSessions());
        Assert.Equal("mic-42", Assert.Single(harness.GetRequestedDeviceIds()));
        Assert.Same(preferences, Assert.Single(harness.GetReceivedPreferences()));
        Assert.Equal(1, session.StartCount);

        var snapshot = harness.Monitor.Snapshot;
        Assert.True(snapshot.IsRunning);
        Assert.Equal(0f, snapshot.Level);
        Assert.Equal(AlertState.Normal, snapshot.AlertState);
        Assert.Null(snapshot.ErrorMessage);
    }

    [Fact]
    public async Task Callbacks_UpdateSnapshotAndRaiseAlertEvent()
    {
        using var harness = new MonitorHarness();
        var alertCount = 0;
        harness.Monitor.AlertTriggered += (sender, args) =>
        {
            Assert.Same(harness.Monitor, sender);
            Assert.Same(EventArgs.Empty, args);
            alertCount++;
        };

        await harness.Monitor.StartAsync(new MonitoringPreferences { MicrophoneId = "mic-1" });
        var session = Assert.Single(harness.GetSessions());

        session.RaiseLevel(42f, AlertState.Pending);

        var snapshot = harness.Monitor.Snapshot;
        Assert.True(snapshot.IsRunning);
        Assert.Equal(42f, snapshot.Level);
        Assert.Equal(AlertState.Pending, snapshot.AlertState);

        session.RaiseAlert();
        Assert.Equal(1, alertCount);
    }

    [Fact]
    public async Task StopAsync_StopsAndDisposesSessionAndIgnoresItsCallbacks()
    {
        using var harness = new MonitorHarness();
        var alertCount = 0;
        harness.Monitor.AlertTriggered += (_, _) => alertCount++;
        await harness.Monitor.StartAsync(new MonitoringPreferences { MicrophoneId = "mic-1" });
        var session = Assert.Single(harness.GetSessions());

        await harness.Monitor.StopAsync();

        Assert.False(harness.Monitor.Snapshot.IsRunning);
        Assert.Equal(1, session.DisposeCount);

        session.RaiseLevel(80f, AlertState.Alerted);
        session.RaiseAlert();
        session.RaiseStopped(new InvalidOperationException("stale"));

        var snapshot = harness.Monitor.Snapshot;
        Assert.False(snapshot.IsRunning);
        Assert.Equal(0f, snapshot.Level);
        Assert.Equal(AlertState.Normal, snapshot.AlertState);
        Assert.Null(snapshot.ErrorMessage);
        Assert.Equal(0, alertCount);
    }

    [Fact]
    public async Task Dispose_IsIdempotentAndReleasesSession()
    {
        using var harness = new MonitorHarness();
        await harness.Monitor.StartAsync(new MonitoringPreferences { MicrophoneId = "mic-1" });
        var session = Assert.Single(harness.GetSessions());

        harness.Monitor.Dispose();
        harness.Monitor.Dispose();

        Assert.False(harness.Monitor.Snapshot.IsRunning);
        Assert.Equal(1, session.DisposeCount);

        await harness.Monitor.StartAsync(new MonitoringPreferences { MicrophoneId = "mic-2" });

        Assert.Single(harness.GetRequestedDeviceIds());
        Assert.Single(harness.GetSessions());
        Assert.False(harness.Monitor.Snapshot.IsRunning);
    }

    [Fact]
    public async Task StartAsync_FactoryFailurePublishesStoppedWithError()
    {
        using var harness = new MonitorHarness
        {
            FactoryException = new InvalidOperationException("device missing")
        };

        await harness.Monitor.StartAsync(new MonitoringPreferences { MicrophoneId = "mic-1" });

        var snapshot = harness.Monitor.Snapshot;
        Assert.False(snapshot.IsRunning);
        Assert.Equal(
            "Capture could not start or continue: device missing Check that the microphone is connected and try again.",
            snapshot.ErrorMessage);
        Assert.Empty(harness.GetSessions());
    }

    [Fact]
    public async Task StartAsync_StartFailureDisposesSessionAndPublishesStoppedWithError()
    {
        using var harness = new MonitorHarness
        {
            StartException = new IOException("capture broke")
        };

        await harness.Monitor.StartAsync(new MonitoringPreferences { MicrophoneId = "mic-1" });

        var session = Assert.Single(harness.GetSessions());
        Assert.Equal(1, session.DisposeCount);
        Assert.False(harness.Monitor.Snapshot.IsRunning);
        Assert.Equal(
            "Capture could not start or continue: capture broke Check that the microphone is connected and try again.",
            harness.Monitor.Snapshot.ErrorMessage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartAsync_AccessDeniedMapsToPermissionMessage(bool useUnauthorizedAccessException)
    {
        Exception exception = useUnauthorizedAccessException
            ? new UnauthorizedAccessException("denied")
            : new COMException("denied", unchecked((int)0x80070005));
        using var harness = new MonitorHarness { StartException = exception };

        await harness.Monitor.StartAsync(new MonitoringPreferences { MicrophoneId = "mic-1" });

        Assert.Equal(
            "Microphone access is blocked. Check Settings > Privacy & security > Microphone.",
            harness.Monitor.Snapshot.ErrorMessage);
    }

    [Fact]
    public async Task UpdatePreferences_ForwardsToActiveSessionAndValidates()
    {
        using var harness = new MonitorHarness();
        var initial = new MonitoringPreferences { MicrophoneId = "mic-1" };
        await harness.Monitor.StartAsync(initial);
        var session = Assert.Single(harness.GetSessions());

        var updated = initial with { Threshold = 70f, BeepEnabled = false };
        harness.Monitor.UpdatePreferences(updated);

        Assert.Equal(updated, Assert.Single(session.GetUpdates()));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            harness.Monitor.UpdatePreferences(initial with { Threshold = 120f }));
        Assert.Throws<ArgumentNullException>(() => harness.Monitor.UpdatePreferences(null!));
        Assert.Single(session.GetUpdates());
    }

    [Fact]
    public async Task StartAsync_WhenStoppedDuringStart_LeavesSnapshotStoppedAndDisposesSession()
    {
        using var harness = new MonitorHarness
        {
            ConfigureSession = session => session.OnStart = () => session.RaiseStopped(null)
        };

        await harness.Monitor.StartAsync(new MonitoringPreferences { MicrophoneId = "mic-1" });

        var session = Assert.Single(harness.GetSessions());
        var snapshot = harness.Monitor.Snapshot;
        Assert.False(snapshot.IsRunning);
        Assert.Equal("Capture stopped. Check that the microphone is still connected.", snapshot.ErrorMessage);
        Assert.Equal(1, session.DisposeCount);
    }

    [Fact]
    public async Task RestartAsync_DisposesPreviousSessionAndIgnoresItsCallbacks()
    {
        using var harness = new MonitorHarness();
        var alertCount = 0;
        harness.Monitor.AlertTriggered += (_, _) => alertCount++;
        var firstPreferences = new MonitoringPreferences { MicrophoneId = "mic-1" };
        var secondPreferences = new MonitoringPreferences { MicrophoneId = "mic-2" };

        await harness.Monitor.StartAsync(firstPreferences);
        var firstSession = Assert.Single(harness.GetSessions());

        await harness.Monitor.RestartAsync(secondPreferences);

        var sessions = harness.GetSessions();
        Assert.Equal(2, sessions.Length);
        var currentSession = sessions[1];
        Assert.Equal(1, firstSession.DisposeCount);
        Assert.Equal(new[] { "mic-1", "mic-2" }, harness.GetRequestedDeviceIds());
        Assert.True(harness.Monitor.Snapshot.IsRunning);

        firstSession.RaiseLevel(95f, AlertState.Alerted);
        firstSession.RaiseAlert();
        firstSession.RaiseStopped(new InvalidOperationException("stale"));

        var snapshot = harness.Monitor.Snapshot;
        Assert.True(snapshot.IsRunning);
        Assert.Equal(0f, snapshot.Level);
        Assert.Equal(AlertState.Normal, snapshot.AlertState);
        Assert.Null(snapshot.ErrorMessage);
        Assert.Equal(0, alertCount);

        currentSession.RaiseAlert();
        Assert.Equal(1, alertCount);
    }

    [Fact]
    public async Task StartThenStop_WithoutAwaitingPreservesOrderAndEndsStopped()
    {
        using var harness = new MonitorHarness();
        var preferences = new MonitoringPreferences { MicrophoneId = "mic-1" };

        var startTask = harness.Monitor.StartAsync(preferences);
        var stopTask = harness.Monitor.StopAsync();

        await Task.WhenAll(startTask, stopTask);

        var session = Assert.Single(harness.GetSessions());
        Assert.Equal(1, session.StartCount);
        Assert.Equal(1, session.DisposeCount);
        Assert.False(harness.Monitor.Snapshot.IsRunning);
    }

    private sealed class MonitorHarness : IDisposable
    {
        private readonly object _stateGate = new();
        private readonly List<string> _requestedDeviceIds = [];
        private readonly List<MonitoringPreferences> _receivedPreferences = [];
        private readonly List<FakeCaptureSession> _sessions = [];

        public MonitorHarness()
        {
            Monitor = new AudioMonitor(CreateSession);
        }

        public AudioMonitor Monitor { get; }

        public Exception? FactoryException { get; set; }

        public Exception? StartException { get; set; }

        public Action<FakeCaptureSession>? ConfigureSession { get; set; }

        public string[] GetRequestedDeviceIds()
        {
            lock (_stateGate)
            {
                return _requestedDeviceIds.ToArray();
            }
        }

        public MonitoringPreferences[] GetReceivedPreferences()
        {
            lock (_stateGate)
            {
                return _receivedPreferences.ToArray();
            }
        }

        public FakeCaptureSession[] GetSessions()
        {
            lock (_stateGate)
            {
                return _sessions.ToArray();
            }
        }

        public void Dispose()
        {
            Monitor.Dispose();
        }

        private ICaptureSession CreateSession(
            string deviceId,
            MonitoringPreferences preferences,
            Action<float, AlertState> onLevel,
            Action onAlert,
            Action<Exception?> onStopped)
        {
            lock (_stateGate)
            {
                _requestedDeviceIds.Add(deviceId);
                _receivedPreferences.Add(preferences);
            }

            if (FactoryException is not null)
            {
                throw FactoryException;
            }

            var session = new FakeCaptureSession(onLevel, onAlert, onStopped)
            {
                StartException = StartException
            };
            ConfigureSession?.Invoke(session);

            lock (_stateGate)
            {
                _sessions.Add(session);
            }

            return session;
        }
    }

    private sealed class FakeCaptureSession : ICaptureSession
    {
        private readonly object _gate = new();
        private readonly List<MonitoringPreferences> _updates = [];
        private readonly Action<float, AlertState> _onLevel;
        private readonly Action _onAlert;
        private readonly Action<Exception?> _onStopped;

        public FakeCaptureSession(
            Action<float, AlertState> onLevel,
            Action onAlert,
            Action<Exception?> onStopped)
        {
            _onLevel = onLevel;
            _onAlert = onAlert;
            _onStopped = onStopped;
        }

        public int StartCount { get; private set; }

        public int DisposeCount { get; private set; }

        public Exception? StartException { get; init; }

        public Action? OnStart { get; set; }

        public void Start()
        {
            StartCount++;
            OnStart?.Invoke();

            if (StartException is not null)
            {
                throw StartException;
            }
        }

        public void UpdatePreferences(MonitoringPreferences preferences)
        {
            lock (_gate)
            {
                _updates.Add(preferences);
            }
        }

        public MonitoringPreferences[] GetUpdates()
        {
            lock (_gate)
            {
                return _updates.ToArray();
            }
        }

        public void RaiseLevel(float level, AlertState state)
        {
            _onLevel(level, state);
        }

        public void RaiseAlert()
        {
            _onAlert();
        }

        public void RaiseStopped(Exception? exception)
        {
            _onStopped(exception);
        }

        public void Dispose()
        {
            DisposeCount++;
        }
    }
}
