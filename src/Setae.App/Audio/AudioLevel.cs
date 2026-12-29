namespace Setae.App.Audio;

public static class AudioLevel
{
    public const float MinimumDbfs = -60f;
    public const float MaximumDbfs = 0f;
    public const float MinimumRelativeLevel = 0f;
    public const float MaximumRelativeLevel = 100f;

    // Floors the RMS so log10 stays finite for silent buffers.
    private const float RmsEpsilon = 1e-12f;

    public static float RmsToDbfs(float rms)
    {
        return 20f * MathF.Log10(MathF.Max(rms, RmsEpsilon));
    }

    public static float DbfsToRelative(float dbfs)
    {
        var relative = ((dbfs - MinimumDbfs) / (MaximumDbfs - MinimumDbfs)) * MaximumRelativeLevel;
        return Math.Clamp(relative, MinimumRelativeLevel, MaximumRelativeLevel);
    }
}
