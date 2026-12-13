namespace PhoneBridge.Core;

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
            
            // Parse model and product from -l format
            string? model = null;
            string? product = null;
            for (int i = 2; i < parts.Length; i++)
            {
                if (parts[i].StartsWith("model:", StringComparison.Ordinal))
                {
                    model = parts[i].Substring(6);
                }
                else if (parts[i].StartsWith("product:", StringComparison.Ordinal))
                {
                    product = parts[i].Substring(8);
                }
            }

            devices.Add(new AndroidDevice(serial, state, model, product));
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