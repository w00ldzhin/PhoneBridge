using System.Net;
using Makaretu.Dns;

namespace PhoneBridge.Core;

public static class MdnsPairingParser
{
    private const string PairingServiceType = "_adb-tls-pairing._tcp";
    private const string ConnectServiceType = "_adb-tls-connect._tcp";

    public static bool TryParse(
        string serviceInstanceName,
        Message message,
        IPAddress? remoteAddress,
        out MdnsServiceResponse? response)
    {
        response = null;
        if (string.IsNullOrWhiteSpace(serviceInstanceName))
        {
            return false;
        }

        if (!TryExtractServiceNameAndType(
                serviceInstanceName,
                out var serviceName,
                out var serviceType))
        {
            return false;
        }

        var records = message.Answers.Concat(message.AdditionalRecords).ToArray();
        var srv = records
            .OfType<SRVRecord>()
            .FirstOrDefault(record =>
                record.Name.ToString().TrimEnd('.')
                    .Equals(serviceInstanceName.TrimEnd('.'), StringComparison.OrdinalIgnoreCase));
        if (srv is null || srv.Port <= 0)
        {
            return false;
        }

        var address = records
            .OfType<ARecord>()
            .Select(record => record.Address)
            .Where(a => a is not null)
            .Select(a => a!)
            .FirstOrDefault()
            ?? records
                .OfType<AAAARecord>()
                .Select(record => record.Address)
                .Where(a => a is not null)
                .Select(a => a!)
                .FirstOrDefault()
            ?? remoteAddress;

        if (address is null)
        {
            return false;
        }

        response = new MdnsServiceResponse(serviceType, serviceName, address, srv.Port);
        return true;
    }

    private static bool TryExtractServiceNameAndType(
        string serviceInstanceName,
        out string serviceName,
        out string serviceType)
    {
        serviceName = string.Empty;
        serviceType = string.Empty;

        var normalized = serviceInstanceName.TrimEnd('.');
        if (normalized.EndsWith(PairingServiceType + ".local", StringComparison.OrdinalIgnoreCase))
        {
            serviceType = PairingServiceType;
        }
        else if (normalized.EndsWith(ConnectServiceType + ".local", StringComparison.OrdinalIgnoreCase))
        {
            serviceType = ConnectServiceType;
        }
        else
        {
            return false;
        }

        var separator = normalized.IndexOf('.' + serviceType, StringComparison.OrdinalIgnoreCase);
        if (separator <= 0)
        {
            return false;
        }

        serviceName = normalized[..separator];
        return serviceName.Length > 0;
    }
}
