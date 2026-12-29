namespace Setae.App.Audio;

internal static class AudioDeviceSelection
{
    public static string? SelectDeviceId(
        IReadOnlyList<AudioDeviceInfo> devices,
        string? preferredDeviceId,
        string? defaultDeviceId)
    {
        ArgumentNullException.ThrowIfNull(devices);

        if (preferredDeviceId is not null)
        {
            foreach (var device in devices)
            {
                if (device.Id == preferredDeviceId)
                {
                    return preferredDeviceId;
                }
            }

            return null;
        }

        if (defaultDeviceId is null)
        {
            return null;
        }

        foreach (var device in devices)
        {
            if (device.Id == defaultDeviceId)
            {
                return device.Id;
            }
        }

        return null;
    }
}
