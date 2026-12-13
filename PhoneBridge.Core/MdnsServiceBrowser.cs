using Makaretu.Dns;

namespace PhoneBridge.Core;

public sealed class MdnsServiceBrowser : IMdnsServiceBrowser
{
    private readonly MulticastService _mdns;
    private readonly ServiceDiscovery _discovery;

    public event EventHandler<MdnsServiceResponse>? ServiceDiscovered;

    public MdnsServiceBrowser()
    {
        _mdns = new MulticastService();
        _discovery = new ServiceDiscovery(_mdns);
        _discovery.ServiceInstanceDiscovered += OnServiceInstanceDiscovered;
        _mdns.Start();
    }

    public void StartBrowsing(string serviceType)
    {
        _discovery.QueryServiceInstances(serviceType);
    }

    private void OnServiceInstanceDiscovered(object? sender, ServiceInstanceDiscoveryEventArgs e)
    {
        var instanceName = e.ServiceInstanceName.ToString();
        if (MdnsPairingParser.TryParse(instanceName, e.Message, GetRemoteAddress(e), out var response)
            && response is not null)
        {
            ServiceDiscovered?.Invoke(this, response);
        }
    }

    private static System.Net.IPAddress? GetRemoteAddress(ServiceInstanceDiscoveryEventArgs e)
    {
        return e.RemoteEndPoint?.Address;
    }

    public void Dispose()
    {
        _discovery.Dispose();
        _mdns.Dispose();
    }
}
