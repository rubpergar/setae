using Setae.App.Audio;

namespace Setae.App.Monitoring;

public sealed record MonitoringPreferences
{
    public const float DefaultThreshold = 50f;
    public static readonly TimeSpan DefaultMinimumAlertDuration = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan DefaultCooldown = TimeSpan.FromSeconds(2);

    public string? MicrophoneId { get; init; }
    public float Threshold { get; init; } = DefaultThreshold;
    public TimeSpan MinimumAlertDuration { get; init; } = DefaultMinimumAlertDuration;
    public TimeSpan Cooldown { get; init; } = DefaultCooldown;
    public bool BeepEnabled { get; init; } = true;

    public static MonitoringPreferences Defaults => new();
}

public static class MonitoringPreferencesValidator
{
    public const float MinimumThreshold = AudioLevel.MinimumRelativeLevel;
    public const float MaximumThreshold = AudioLevel.MaximumRelativeLevel;
    public static readonly TimeSpan MinimumAlertDuration = TimeSpan.FromMilliseconds(100);
    public static readonly TimeSpan MaximumAlertDuration = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan MinimumCooldown = TimeSpan.Zero;
    public static readonly TimeSpan MaximumCooldown = TimeSpan.FromSeconds(30);

    public static bool IsValid(MonitoringPreferences? preferences)
    {
        return TryValidate(preferences, out _);
    }

    public static void EnsureValid(MonitoringPreferences? preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        if (!TryValidate(preferences, out var error))
        {
            throw new ArgumentOutOfRangeException(nameof(preferences), error);
        }
    }

    private static bool TryValidate(MonitoringPreferences? preferences, out string? error)
    {
        if (preferences is null)
        {
            error = null;
            return false;
        }

        if (preferences.MicrophoneId is not null && string.IsNullOrWhiteSpace(preferences.MicrophoneId))
        {
            error = "The microphone identifier cannot be empty.";
            return false;
        }

        if (!float.IsFinite(preferences.Threshold)
            || preferences.Threshold < MinimumThreshold
            || preferences.Threshold > MaximumThreshold)
        {
            error = FormattableString.Invariant(
                $"The threshold must be between {MinimumThreshold:0} and {MaximumThreshold:0}.");
            return false;
        }

        if (preferences.MinimumAlertDuration < MinimumAlertDuration
            || preferences.MinimumAlertDuration > MaximumAlertDuration)
        {
            error = $"The minimum duration must be between {FormatDuration(MinimumAlertDuration)} and {FormatDuration(MaximumAlertDuration)}.";
            return false;
        }

        if (preferences.Cooldown < MinimumCooldown || preferences.Cooldown > MaximumCooldown)
        {
            error = $"Cooldown must be between {FormatSeconds(MinimumCooldown)} and {FormatSeconds(MaximumCooldown)} s.";
            return false;
        }

        error = null;
        return true;
    }

    private static string FormatDuration(TimeSpan duration)
    {
        return duration.Ticks % TimeSpan.TicksPerSecond == 0 && duration >= TimeSpan.FromSeconds(1)
            ? FormattableString.Invariant($"{duration.TotalSeconds:0.##} s")
            : FormattableString.Invariant($"{duration.TotalMilliseconds:0.##} ms");
    }

    private static string FormatSeconds(TimeSpan duration)
    {
        return FormattableString.Invariant($"{duration.TotalSeconds:0.##}");
    }
}
