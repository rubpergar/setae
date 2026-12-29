using Setae.App.Audio;

namespace Setae.App.Monitoring;

public enum AlertState
{
    Normal,
    Pending,
    Alerted,
    Cooldown
}

/// <summary>
/// Detects sustained levels above the threshold without repeating an event until rearmed.
/// </summary>
public sealed class AlertDetector
{
    public const float RearmMargin = 3f;

    private float _threshold;
    private TimeSpan _minimumAlertDuration;
    private TimeSpan _cooldown;
    private float _rearmThreshold;

    private TimeSpan _pendingDuration;
    private TimeSpan _cooldownRemaining;
    private bool _requiresRearm;

    public AlertDetector(MonitoringPreferences preferences)
    {
        MonitoringPreferencesValidator.EnsureValid(preferences);

        _threshold = preferences.Threshold;
        _minimumAlertDuration = preferences.MinimumAlertDuration;
        _cooldown = preferences.Cooldown;
        _rearmThreshold = MathF.Max(AudioLevel.MinimumRelativeLevel, _threshold - RearmMargin);
    }

    public AlertState State { get; private set; } = AlertState.Normal;

    public void UpdatePreferences(MonitoringPreferences preferences)
    {
        MonitoringPreferencesValidator.EnsureValid(preferences);

        _threshold = preferences.Threshold;
        _minimumAlertDuration = preferences.MinimumAlertDuration;
        _cooldown = preferences.Cooldown;
        _rearmThreshold = MathF.Max(AudioLevel.MinimumRelativeLevel, _threshold - RearmMargin);

        if (_cooldownRemaining > _cooldown)
        {
            _cooldownRemaining = _cooldown;
        }
    }

    /// <summary>
    /// Processes one smoothed level and returns true exactly when it triggers an event.
    /// </summary>
    public bool Process(float relativeLevel, TimeSpan elapsed)
    {
        MonitoringInputValidator.ValidateLevel(relativeLevel, nameof(relativeLevel));
        MonitoringInputValidator.ValidateElapsed(elapsed, nameof(elapsed));

        if (_requiresRearm && relativeLevel <= _rearmThreshold)
        {
            _requiresRearm = false;
        }

        var cooldownExpired = false;

        if (State == AlertState.Cooldown)
        {
            _cooldownRemaining = _cooldownRemaining > elapsed
                ? _cooldownRemaining - elapsed
                : TimeSpan.Zero;

            cooldownExpired = _cooldownRemaining == TimeSpan.Zero;

            if (!cooldownExpired)
            {
                return false;
            }
        }

        if (_requiresRearm)
        {
            State = AlertState.Alerted;
            return false;
        }

        State = AlertState.Normal;

        if (relativeLevel < _threshold)
        {
            _pendingDuration = TimeSpan.Zero;
            return false;
        }

        if (!cooldownExpired)
        {
            _pendingDuration += elapsed;
        }

        if (_pendingDuration < _minimumAlertDuration)
        {
            State = AlertState.Pending;
            return false;
        }

        _pendingDuration = TimeSpan.Zero;
        _requiresRearm = true;
        _cooldownRemaining = _cooldown;
        State = _cooldown > TimeSpan.Zero ? AlertState.Cooldown : AlertState.Alerted;

        return true;
    }
}
