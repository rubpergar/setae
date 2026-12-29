using Setae.App.Monitoring;

namespace Setae.App.Tests;

public class MonitoringPreferencesTests
{
    [Fact]
    public void Defaults_MatchTheSpecification()
    {
        var defaults = MonitoringPreferences.Defaults;

        Assert.Equal(50f, defaults.Threshold);
        Assert.Equal(TimeSpan.FromMilliseconds(250), defaults.MinimumAlertDuration);
        Assert.Equal(TimeSpan.FromSeconds(2), defaults.Cooldown);
        Assert.True(defaults.BeepEnabled);
    }

    [Fact]
    public void IsValid_RejectsNull()
    {
        Assert.False(MonitoringPreferencesValidator.IsValid(null));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(100f)]
    public void IsValid_AcceptsThresholdBoundaries(float threshold)
    {
        var preferences = MonitoringPreferences.Defaults with { Threshold = threshold };

        Assert.True(MonitoringPreferencesValidator.IsValid(preferences));
    }

    [Fact]
    public void IsValid_AcceptsDurationAndCooldownBoundaries()
    {
        Assert.True(MonitoringPreferencesValidator.IsValid(MonitoringPreferences.Defaults with
        {
            MinimumAlertDuration = MonitoringPreferencesValidator.MinimumAlertDuration,
            Cooldown = MonitoringPreferencesValidator.MinimumCooldown
        }));
        Assert.True(MonitoringPreferencesValidator.IsValid(MonitoringPreferences.Defaults with
        {
            MinimumAlertDuration = MonitoringPreferencesValidator.MaximumAlertDuration,
            Cooldown = MonitoringPreferencesValidator.MaximumCooldown
        }));
    }

    [Fact]
    public void IsValid_RejectsValuesOutsideConfiguredRanges()
    {
        Assert.False(MonitoringPreferencesValidator.IsValid(
            MonitoringPreferences.Defaults with { Threshold = -1f }));
        Assert.False(MonitoringPreferencesValidator.IsValid(
            MonitoringPreferences.Defaults with { Threshold = 101f }));
        Assert.False(MonitoringPreferencesValidator.IsValid(
            MonitoringPreferences.Defaults with { Threshold = float.NaN }));
        Assert.False(MonitoringPreferencesValidator.IsValid(
            MonitoringPreferences.Defaults with { Threshold = float.PositiveInfinity }));
        Assert.False(MonitoringPreferencesValidator.IsValid(
            MonitoringPreferences.Defaults with { MinimumAlertDuration = TimeSpan.FromMilliseconds(99) }));
        Assert.False(MonitoringPreferencesValidator.IsValid(
            MonitoringPreferences.Defaults with { MinimumAlertDuration = TimeSpan.FromMilliseconds(3001) }));
        Assert.False(MonitoringPreferencesValidator.IsValid(
            MonitoringPreferences.Defaults with { Cooldown = TimeSpan.FromSeconds(-1) }));
        Assert.False(MonitoringPreferencesValidator.IsValid(
            MonitoringPreferences.Defaults with { Cooldown = TimeSpan.FromSeconds(31) }));
        Assert.False(MonitoringPreferencesValidator.IsValid(
            MonitoringPreferences.Defaults with { MicrophoneId = " " }));
        Assert.False(MonitoringPreferencesValidator.IsValid(
            MonitoringPreferences.Defaults with { MicrophoneId = string.Empty }));
    }

    [Fact]
    public void EnsureValid_AcceptsBoundaryValues()
    {
        MonitoringPreferences[] validPreferences =
        [
            MonitoringPreferences.Defaults with
            {
                MicrophoneId = null,
                Threshold = MonitoringPreferencesValidator.MinimumThreshold,
                MinimumAlertDuration = MonitoringPreferencesValidator.MinimumAlertDuration,
                Cooldown = MonitoringPreferencesValidator.MinimumCooldown
            },
            MonitoringPreferences.Defaults with
            {
                MicrophoneId = "device-id",
                Threshold = MonitoringPreferencesValidator.MaximumThreshold,
                MinimumAlertDuration = MonitoringPreferencesValidator.MaximumAlertDuration,
                Cooldown = MonitoringPreferencesValidator.MaximumCooldown
            }
        ];

        foreach (var preferences in validPreferences)
        {
            MonitoringPreferencesValidator.EnsureValid(preferences);
        }
    }

    [Fact]
    public void EnsureValid_ThrowsForNull()
    {
        Assert.Throws<ArgumentNullException>(() => MonitoringPreferencesValidator.EnsureValid(null));
    }

    [Fact]
    public void EnsureValid_ThrowsForInvalidValues()
    {
        var cases = new[]
        {
            (Preferences: MonitoringPreferences.Defaults with { MicrophoneId = " " },
                Message: "The microphone identifier cannot be empty."),
            (Preferences: MonitoringPreferences.Defaults with { MicrophoneId = string.Empty },
                Message: "The microphone identifier cannot be empty."),
            (Preferences: MonitoringPreferences.Defaults with { Threshold = -1f },
                Message: "The threshold must be between 0 and 100."),
            (Preferences: MonitoringPreferences.Defaults with { Threshold = 101f },
                Message: "The threshold must be between 0 and 100."),
            (Preferences: MonitoringPreferences.Defaults with { Threshold = float.NaN },
                Message: "The threshold must be between 0 and 100."),
            (Preferences: MonitoringPreferences.Defaults with { MinimumAlertDuration = TimeSpan.FromMilliseconds(99) },
                Message: "The minimum duration must be between 100 ms and 3 s."),
            (Preferences: MonitoringPreferences.Defaults with { MinimumAlertDuration = TimeSpan.FromMilliseconds(3001) },
                Message: "The minimum duration must be between 100 ms and 3 s."),
            (Preferences: MonitoringPreferences.Defaults with { Cooldown = TimeSpan.FromSeconds(-1) },
                Message: "Cooldown must be between 0 and 30 s."),
            (Preferences: MonitoringPreferences.Defaults with { Cooldown = TimeSpan.FromSeconds(31) },
                Message: "Cooldown must be between 0 and 30 s.")
        };

        foreach (var (preferences, message) in cases)
        {
            var exception = Assert.Throws<ArgumentOutOfRangeException>(
                () => MonitoringPreferencesValidator.EnsureValid(preferences));
            Assert.Equal("preferences", exception.ParamName);
            Assert.Contains(message, exception.Message);
        }
    }
}
