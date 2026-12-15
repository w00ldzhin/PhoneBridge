using System.Net;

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
            if (separator <= 0 ||
                !parts[2][..separator].Equals(ipAddress, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (TryParseEndpoint(parts[2], out _, out port))
            {
                return true;
            }
        }

        return false;
    }

    public static IReadOnlyList<MdnsServiceResponse> Parse(string adbMdnsServicesOutput)
    {
        var responses = new List<MdnsServiceResponse>();
        if (string.IsNullOrWhiteSpace(adbMdnsServicesOutput))
        {
            return responses;
        }

        foreach (var line in adbMdnsServicesOutput.Split('\n'))
        {
            var parts = line.Trim().Split('\t');
            if (parts.Length != 3)
            {
                continue;
            }

            if (TryParseEndpoint(parts[2], out var address, out var port))
            {
                responses.Add(new MdnsServiceResponse(parts[1], parts[0], address, port));
            }
        }

        return responses;
    }

    private static bool TryParseEndpoint(string endpoint, out IPAddress address, out int port)
    {
        address = IPAddress.Loopback;
        port = 0;

        var separator = endpoint.LastIndexOf(':');
        if (separator <= 0 || separator == endpoint.Length - 1)
        {
            return false;
        }

        if (!IPAddress.TryParse(endpoint[..separator], out var parsedAddress) ||
            !int.TryParse(endpoint[(separator + 1)..], out port))
        {
            return false;
        }

        address = parsedAddress;
        return true;
    }
}
