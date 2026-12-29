namespace Setae.App.Monitoring;

public sealed class LevelSmoother
{
    private const float RisePerSecond = 300f;
    private const float FallPerSecond = 100f;

    private float Current { get; set; }

    public float Update(float target, TimeSpan elapsed)
    {
        MonitoringInputValidator.ValidateLevel(target, nameof(target));
        MonitoringInputValidator.ValidateElapsed(elapsed, nameof(elapsed));

        if (elapsed == TimeSpan.Zero || target == Current)
        {
            return Current;
        }

        var rate = target > Current ? RisePerSecond : FallPerSecond;
        var distance = rate * (float)elapsed.TotalSeconds;

        Current = target > Current
            ? MathF.Min(target, Current + distance)
            : MathF.Max(target, Current - distance);

        return Current;
    }
}
