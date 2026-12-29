using Setae.App.Audio;

namespace Setae.App.Tests;

public class AudioDeviceSelectionTests
{
    private static readonly AudioDeviceInfo First = new("mic-1", "First");
    private static readonly AudioDeviceInfo Second = new("mic-2", "Second");

    [Fact]
    public void SelectDeviceId_ReturnsPreferredDeviceWhenAvailable()
    {
        var result = AudioDeviceSelection.SelectDeviceId([First, Second], "mic-2", "mic-1");

        Assert.Equal("mic-2", result);
    }

    [Fact]
    public void SelectDeviceId_ReturnsNullWhenPreferredDeviceIsMissing()
    {
        var result = AudioDeviceSelection.SelectDeviceId([First, Second], "missing", "mic-1");

        Assert.Null(result);
    }

    [Fact]
    public void SelectDeviceId_FallsBackToDefaultWhenPreferredIsNull()
    {
        var result = AudioDeviceSelection.SelectDeviceId([First, Second], null, "mic-2");

        Assert.Equal("mic-2", result);
    }

    [Fact]
    public void SelectDeviceId_ReturnsNullWhenPreferredIsNullAndDefaultIsUnavailable()
    {
        Assert.Null(AudioDeviceSelection.SelectDeviceId([First, Second], null, "missing"));
        Assert.Null(AudioDeviceSelection.SelectDeviceId([First, Second], null, null));
    }

    [Fact]
    public void SelectDeviceId_ReturnsNullForEmptyDeviceList()
    {
        Assert.Null(AudioDeviceSelection.SelectDeviceId([], "mic-1", "mic-1"));
        Assert.Null(AudioDeviceSelection.SelectDeviceId([], null, "mic-1"));
    }
}
