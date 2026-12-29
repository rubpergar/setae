using System.Globalization;
using Setae.App.Monitoring;

namespace Setae.App.Tests;

public class MonitoringPreferencesFormatTests
{
    [Fact]
    public void FormattingAndParsing_UseInvariantCulture()
    {
        using var culture = new CultureScope(new CultureInfo("fr-FR"));

        Assert.Equal("73", MonitoringPreferencesFormat.FormatThreshold(73f));
        Assert.Equal("350", MonitoringPreferencesFormat.FormatMinimumDuration(TimeSpan.FromMilliseconds(350)));
        Assert.Equal("1.5", MonitoringPreferencesFormat.FormatCooldown(TimeSpan.FromSeconds(1.5)));

        Assert.True(MonitoringPreferencesFormat.TryParseMinimumDuration("250", out var duration));
        Assert.Equal(TimeSpan.FromMilliseconds(250), duration);
        Assert.True(MonitoringPreferencesFormat.TryParseCooldown("1.5", out var cooldown));
        Assert.Equal(TimeSpan.FromSeconds(1.5), cooldown);
    }

    [Fact]
    public void FormatThreshold_RoundsToWholeNumber()
    {
        Assert.Equal("0", MonitoringPreferencesFormat.FormatThreshold(0f));
        Assert.Equal("73", MonitoringPreferencesFormat.FormatThreshold(72.6f));
        Assert.Equal("100", MonitoringPreferencesFormat.FormatThreshold(100f));
    }

    [Fact]
    public void FormatMinimumDuration_RoundsMilliseconds()
    {
        Assert.Equal("350", MonitoringPreferencesFormat.FormatMinimumDuration(TimeSpan.FromMilliseconds(350.4)));
        Assert.Equal("351", MonitoringPreferencesFormat.FormatMinimumDuration(TimeSpan.FromMilliseconds(350.6)));
    }

    [Theory]
    [InlineData(72.5f, 73f)]
    [InlineData(72.4f, 72f)]
    [InlineData(-5f, 0f)]
    [InlineData(0f, 0f)]
    [InlineData(100f, 100f)]
    [InlineData(105f, 100f)]
    public void NormalizeThreshold_RoundsAndClamps(float threshold, float expected)
    {
        Assert.Equal(expected, MonitoringPreferencesFormat.NormalizeThreshold(threshold));
    }

    [Theory]
    [InlineData("100", 100)]
    [InlineData("250", 250)]
    [InlineData("3000", 3000)]
    public void TryParseMinimumDuration_AcceptsValidIntegers(string text, int expectedMilliseconds)
    {
        Assert.True(MonitoringPreferencesFormat.TryParseMinimumDuration(text, out var duration));
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), duration);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("99")]
    [InlineData("3001")]
    [InlineData("100.5")]
    [InlineData("1e3")]
    public void TryParseMinimumDuration_RejectsInvalidText(string? text)
    {
        Assert.False(MonitoringPreferencesFormat.TryParseMinimumDuration(text, out var duration));
        Assert.Equal(TimeSpan.Zero, duration);
    }

    [Theory]
    [InlineData("0", 0d)]
    [InlineData("0.25", 0.25d)]
    [InlineData("1.5", 1.5d)]
    [InlineData("30", 30d)]
    public void TryParseCooldown_AcceptsValidNumbers(string text, double expectedSeconds)
    {
        Assert.True(MonitoringPreferencesFormat.TryParseCooldown(text, out var cooldown));
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), cooldown);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-0.01")]
    [InlineData("30.01")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e309")]
    public void TryParseCooldown_RejectsInvalidText(string? text)
    {
        Assert.False(MonitoringPreferencesFormat.TryParseCooldown(text, out var cooldown));
        Assert.Equal(TimeSpan.Zero, cooldown);
    }

    [Fact]
    public void ErrorMessages_UseValidatorLimits()
    {
        var minimumMilliseconds = (int)Math.Round(MonitoringPreferencesValidator.MinimumAlertDuration.TotalMilliseconds);
        var maximumMilliseconds = (int)Math.Round(MonitoringPreferencesValidator.MaximumAlertDuration.TotalMilliseconds);
        var minimumCooldown = FormattableString.Invariant($"{MonitoringPreferencesValidator.MinimumCooldown.TotalSeconds:0.##}");
        var maximumCooldown = FormattableString.Invariant($"{MonitoringPreferencesValidator.MaximumCooldown.TotalSeconds:0.##}");

        Assert.Equal(
            $"The minimum duration must be an integer between {minimumMilliseconds} and {maximumMilliseconds} ms.",
            MonitoringPreferencesFormat.MinimumDurationErrorMessage);
        Assert.Equal(
            $"Cooldown must be a number between {minimumCooldown} and {maximumCooldown} seconds.",
            MonitoringPreferencesFormat.CooldownErrorMessage);
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _originalCulture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _originalUiCulture = CultureInfo.CurrentUICulture;

        public CultureScope(CultureInfo culture)
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _originalCulture;
            CultureInfo.CurrentUICulture = _originalUiCulture;
        }
    }
}
