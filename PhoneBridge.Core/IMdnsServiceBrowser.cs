namespace PhoneBridge.Core;

public interface IMdnsServiceBrowser : IDisposable
{
    event EventHandler<MdnsServiceResponse>? ServiceDiscovered;

    void StartBrowsing(string serviceType);
}
