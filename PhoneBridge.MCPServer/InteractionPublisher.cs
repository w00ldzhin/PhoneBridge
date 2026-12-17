using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PhoneBridge.MCPServer;

/// <summary>
/// Broadcasts interaction events (tap markers) over UDP on localhost. Any
/// number of server instances can publish; the desktop listens on one port.
/// Events with no listener are simply dropped.
/// </summary>
public sealed class InteractionPublisher : IDisposable
{
    private const int Port = 47831;

    private readonly UdpClient _udp = new();
    private readonly IPEndPoint _target = new(System.Net.IPAddress.Loopback, Port);

    public void Publish(string json)
    {
        try
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            _udp.Send(bytes, bytes.Length, _target);
        }
        catch (SocketException)
        {
            // Nothing listening or socket closed; markers are ephemeral.
        }
    }

    public void Dispose() => _udp.Dispose();
}
