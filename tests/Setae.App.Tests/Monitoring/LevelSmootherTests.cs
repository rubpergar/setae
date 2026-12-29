using Setae.App.Monitoring;

namespace Setae.App.Tests;

public class LevelSmootherTests
{
    [Fact]
    public void Update_RisesAtDefaultRateAndClampsToTarget()
    {
        var smoother = new LevelSmoother();

        Assert.Equal(75f, smoother.Update(100f, TimeSpan.FromMilliseconds(250)));
        Assert.Equal(100f, smoother.Update(100f, TimeSpan.FromMilliseconds(500)));
    }

    [Fact]
    public void Update_FallsAtDefaultRateAndClampsToTarget()
    {
        var smoother = new LevelSmoother();

        Assert.Equal(100f, smoother.Update(100f, TimeSpan.FromSeconds(1)));
        Assert.Equal(75f, smoother.Update(0f, TimeSpan.FromMilliseconds(250)));
        Assert.Equal(0f, smoother.Update(0f, TimeSpan.FromSeconds(1)));
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(101f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Update_RejectsInvalidTargetLevel(float target)
    {
        var smoother = new LevelSmoother();

        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => smoother.Update(target, TimeSpan.Zero));

        Assert.Equal("target", exception.ParamName);
        Assert.Contains("The relative level must be between 0 and 100.", exception.Message);
    }

    [Fact]
    public void Update_RejectsNegativeElapsedTime()
    {
        var smoother = new LevelSmoother();

        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => smoother.Update(50f, TimeSpan.FromMilliseconds(-1)));

        Assert.Equal("elapsed", exception.ParamName);
    }
}
