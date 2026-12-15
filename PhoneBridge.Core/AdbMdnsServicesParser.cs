namespace PhoneBridge.Core;

public static class AdbMdnsServicesParser
{
    private const string ConnectServiceType = "_adb-tls-connect._tcp";

    public static bool TryParseConnectPort(string mdnsServicesOutput, string ipAddress, out int port)
    {
        port = 0;
        if (string.IsNullOrWhiteSpace(mdnsServicesOutput) || string.IsNullOrWhiteSpace(ipAddress))
        {
            return false;
        }

        foreach (var line in mdnsServicesOutput.Split('\n'))
        {
            var parts = line.Trim().Split('\t');
            if (parts.Length != 3 ||
                !parts[1].Equals(ConnectServiceType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var separator = parts[2].LastIndexOf(':');
            if (separator <= 0 || separator == parts[2].Length - 1)
            {
                continue;
            }

            var host = parts[2][..separator];
            if (!host.Equals(ipAddress, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (int.TryParse(parts[2][(separator + 1)..], out var parsed))
            {
                port = parsed;
                return true;
            }
        }

        return false;
    }
}
