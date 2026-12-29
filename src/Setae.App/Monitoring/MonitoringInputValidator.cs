using Setae.App.Audio;

namespace Setae.App.Monitoring;

internal static class MonitoringInputValidator
{
    public static void ValidateLevel(float level, string paramName)
    {
        if (!float.IsFinite(level)
            || level < AudioLevel.MinimumRelativeLevel
            || level > AudioLevel.MaximumRelativeLevel)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                "The relative level must be between 0 and 100.");
        }
    }

    public static void ValidateElapsed(TimeSpan elapsed, string paramName)
    {
        if (elapsed < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(paramName);
        }
    }
}
