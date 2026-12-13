namespace PhoneBridge.Core;

/// <summary>
/// Разбирает текстовый вывод команды adb devices.
/// </summary>
public static class AdbDevicesParser
{
    public static IReadOnlyList<AndroidDevice> Parse(string output)
    {
        var devices = new List<AndroidDevice>();
        var seenSerials = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 ||
                line.StartsWith("List of devices", StringComparison.Ordinal) ||
                line.StartsWith('*'))
            {
                continue;
            }

            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                continue;
            }

            var serial = parts[0];
            if (!seenSerials.Add(serial))
            {
                continue;
            }

            var state = MapState(parts[1]);
            devices.Add(new AndroidDevice(serial, state));
        }

        return devices;
    }

    private static DeviceState MapState(string stateText) => stateText switch
    {
        "device" => DeviceState.Device,
        "offline" => DeviceState.Offline,
        "unauthorized" => DeviceState.Unauthorized,
        _ => DeviceState.Unknown
    };
}
