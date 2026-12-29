using System.Globalization;

namespace Setae.App.Monitoring;

internal static class MonitoringPreferencesFormat
{
    private static readonly int MinimumDurationMilliseconds =
        (int)Math.Round(MonitoringPreferencesValidator.MinimumAlertDuration.TotalMilliseconds);

    private static readonly int MaximumDurationMilliseconds =
        (int)Math.Round(MonitoringPreferencesValidator.MaximumAlertDuration.TotalMilliseconds);

    public static string MinimumDurationErrorMessage => FormattableString.Invariant(
        $"The minimum duration must be an integer between {MinimumDurationMilliseconds} and {MaximumDurationMilliseconds} ms.");

    public static string CooldownErrorMessage => FormattableString.Invariant(
        $"Cooldown must be a number between {FormatSeconds(MonitoringPreferencesValidator.MinimumCooldown)} and {FormatSeconds(MonitoringPreferencesValidator.MaximumCooldown)} seconds.");

    public static string FormatThreshold(float threshold)
    {
        return threshold.ToString("0", CultureInfo.InvariantCulture);
    }

    public static float NormalizeThreshold(float threshold)
    {
        var clamped = Math.Clamp(
            threshold,
            MonitoringPreferencesValidator.MinimumThreshold,
            MonitoringPreferencesValidator.MaximumThreshold);
        return (float)Math.Round(clamped, MidpointRounding.AwayFromZero);
    }

    public static string FormatMinimumDuration(TimeSpan duration)
    {
        return ((int)Math.Round(duration.TotalMilliseconds)).ToString(CultureInfo.InvariantCulture);
    }

    public static string FormatCooldown(TimeSpan cooldown)
    {
        return cooldown.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static bool TryParseMinimumDuration(string? text, out TimeSpan duration)
    {
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var milliseconds)
            && milliseconds >= MinimumDurationMilliseconds
            && milliseconds <= MaximumDurationMilliseconds)
        {
            duration = TimeSpan.FromMilliseconds(milliseconds);
            return true;
        }

        duration = default;
        return false;
    }

    public static bool TryParseCooldown(string? text, out TimeSpan cooldown)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            && double.IsFinite(seconds)
            && seconds >= MonitoringPreferencesValidator.MinimumCooldown.TotalSeconds
            && seconds <= MonitoringPreferencesValidator.MaximumCooldown.TotalSeconds)
        {
            cooldown = TimeSpan.FromSeconds(seconds);
            return true;
        }

        cooldown = default;
        return false;
    }

    private static string FormatSeconds(TimeSpan duration)
    {
        return duration.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
