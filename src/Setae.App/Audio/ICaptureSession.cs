using Setae.App.Monitoring;

namespace Setae.App.Audio;

internal interface ICaptureSession : IDisposable
{
    void Start();
    void UpdatePreferences(MonitoringPreferences preferences);
}

internal delegate ICaptureSession CaptureSessionFactory(
    string deviceId,
    MonitoringPreferences preferences,
    Action<float, AlertState> onLevel,
    Action onAlert,
    Action<Exception?> onStopped);
