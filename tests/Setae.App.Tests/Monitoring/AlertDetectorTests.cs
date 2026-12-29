using Setae.App.Monitoring;

namespace Setae.App.Tests;

public class AlertDetectorTests
{
    private static MonitoringPreferences Preferences(
        TimeSpan? minimumDuration = null,
        TimeSpan? cooldown = null,
        float threshold = 70f)
    {
        return MonitoringPreferences.Defaults with
        {
            Threshold = threshold,
            MinimumAlertDuration = minimumDuration ?? TimeSpan.FromMilliseconds(500),
            Cooldown = cooldown ?? TimeSpan.FromSeconds(3)
        };
    }

    [Fact]
    public void BriefPeak_DoesNotTriggerAnAlert()
    {
        var detector = new AlertDetector(Preferences());

        Assert.False(detector.Process(75f, TimeSpan.FromMilliseconds(250)));
        Assert.False(detector.Process(65f, TimeSpan.FromMilliseconds(100)));
        Assert.Equal(AlertState.Normal, detector.State);
    }

    [Fact]
    public void ShortPeakThenDrop_DoesNotAccumulatePendingDuration()
    {
        var detector = new AlertDetector(Preferences());

        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
        Assert.Equal(AlertState.Pending, detector.State);
        Assert.False(detector.Process(65f, TimeSpan.FromMilliseconds(100)));
        Assert.Equal(AlertState.Normal, detector.State);

        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
        Assert.Equal(AlertState.Pending, detector.State);
        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(249)));
        Assert.True(detector.Process(80f, TimeSpan.FromMilliseconds(1)));
    }

    [Fact]
    public void SustainedExcess_TriggersOnceAfterMinimumDuration()
    {
        var detector = new AlertDetector(Preferences());

        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
        Assert.Equal(AlertState.Pending, detector.State);
        Assert.True(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
        Assert.Equal(AlertState.Cooldown, detector.State);
        Assert.False(detector.Process(80f, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void LevelExactlyAtThreshold_CountsAsExcess()
    {
        var detector = new AlertDetector(Preferences(
            minimumDuration: TimeSpan.FromMilliseconds(100),
            cooldown: TimeSpan.Zero));

        Assert.True(detector.Process(70f, TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public void Cooldown_PreventsASecondAlertUntilItExpires()
    {
        var detector = new AlertDetector(Preferences(cooldown: TimeSpan.FromSeconds(2)));

        Assert.True(Trigger(detector));
        Assert.Equal(AlertState.Cooldown, detector.State);

        Assert.False(detector.Process(65f, TimeSpan.FromMilliseconds(500)));
        Assert.Equal(AlertState.Cooldown, detector.State);
        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(1400)));
        Assert.Equal(AlertState.Cooldown, detector.State);

        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(100)));
        Assert.Equal(AlertState.Pending, detector.State);
        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(400)));
        Assert.True(detector.Process(80f, TimeSpan.FromMilliseconds(100)));
        Assert.Equal(AlertState.Cooldown, detector.State);
    }

    [Fact]
    public void Hysteresis_RequiresLevelBelowRearmMarginBeforeRearming()
    {
        var detector = new AlertDetector(Preferences(cooldown: TimeSpan.Zero));
        var rearmThreshold = 70f - AlertDetector.RearmMargin;

        Assert.True(Trigger(detector));

        Assert.False(detector.Process(rearmThreshold + 0.5f, TimeSpan.FromSeconds(1)));
        Assert.Equal(AlertState.Alerted, detector.State);
        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(500)));
        Assert.Equal(AlertState.Alerted, detector.State);

        Assert.False(detector.Process(rearmThreshold, TimeSpan.FromSeconds(1)));
        Assert.Equal(AlertState.Normal, detector.State);
        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
        Assert.True(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
    }

    [Fact]
    public void RearmingDuringCooldown_AllowsANewSustainedAlertAfterCooldown()
    {
        var detector = new AlertDetector(Preferences(cooldown: TimeSpan.FromSeconds(2)));

        Assert.True(Trigger(detector));

        Assert.False(detector.Process(65f, TimeSpan.FromSeconds(1)));
        Assert.Equal(AlertState.Cooldown, detector.State);
        Assert.False(detector.Process(65f, TimeSpan.FromSeconds(1)));
        Assert.Equal(AlertState.Normal, detector.State);
        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
        Assert.True(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
    }

    [Fact]
    public void UpdatePreferences_PreservesPendingDuration()
    {
        var detector = new AlertDetector(Preferences());

        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
        Assert.Equal(AlertState.Pending, detector.State);

        detector.UpdatePreferences(Preferences(threshold: 75f));

        Assert.Equal(AlertState.Pending, detector.State);
        Assert.True(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
    }

    [Fact]
    public void UpdatePreferences_DuringCooldown_PreservesCooldownAndRearmState()
    {
        var detector = new AlertDetector(Preferences(cooldown: TimeSpan.FromSeconds(2)));

        Assert.True(Trigger(detector));
        Assert.False(detector.Process(80f, TimeSpan.FromSeconds(1)));
        Assert.Equal(AlertState.Cooldown, detector.State);

        detector.UpdatePreferences(
            Preferences(cooldown: TimeSpan.FromSeconds(2), threshold: 75f) with { BeepEnabled = false });

        Assert.Equal(AlertState.Cooldown, detector.State);
        Assert.False(detector.Process(80f, TimeSpan.FromSeconds(1)));
        Assert.Equal(AlertState.Alerted, detector.State);

        Assert.False(detector.Process(70f, TimeSpan.FromMilliseconds(500)));
        Assert.Equal(AlertState.Normal, detector.State);
        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
        Assert.True(detector.Process(80f, TimeSpan.FromMilliseconds(250)));
    }

    [Fact]
    public void UpdatePreferences_TrimsCooldownRemainingToNewCooldown()
    {
        var detector = new AlertDetector(Preferences(cooldown: TimeSpan.FromSeconds(3)));

        Assert.True(Trigger(detector));
        detector.UpdatePreferences(Preferences(cooldown: TimeSpan.FromSeconds(1)));

        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(500)));
        Assert.Equal(AlertState.Cooldown, detector.State);
        Assert.False(detector.Process(80f, TimeSpan.FromMilliseconds(500)));
        Assert.Equal(AlertState.Alerted, detector.State);
    }

    [Fact]
    public void UpdatePreferences_RejectsInvalidPreferences()
    {
        var detector = new AlertDetector(Preferences());

        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => detector.UpdatePreferences(Preferences() with { Threshold = 101f }));

        Assert.Equal("preferences", exception.ParamName);
    }

    [Fact]
    public void Process_RejectsInvalidInput()
    {
        var detector = new AlertDetector(Preferences());

        var levelException = Assert.Throws<ArgumentOutOfRangeException>(
            () => detector.Process(float.NaN, TimeSpan.Zero));
        Assert.Equal("relativeLevel", levelException.ParamName);
        Assert.Contains("The relative level must be between 0 and 100.", levelException.Message);

        Assert.Throws<ArgumentOutOfRangeException>(() => detector.Process(-1f, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => detector.Process(101f, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => detector.Process(80f, TimeSpan.FromMilliseconds(-1)));
    }

    private static bool Trigger(AlertDetector detector)
    {
        return detector.Process(80f, TimeSpan.FromMilliseconds(500));
    }
}
