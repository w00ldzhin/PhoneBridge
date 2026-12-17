using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PhoneBridge.Desktop;

/// <summary>
/// Listens for interaction events (tap markers) published by the PhoneBridge
/// MCP server over UDP on localhost.
/// </summary>
public sealed class InteractionClient : IDisposable
{
    private const int Port = 47831;

    private readonly CancellationTokenSource _cts = new();
    private readonly UdpClient? _udp;

    public event Action<string>? LineReceived;

    public InteractionClient()
    {
        try
        {
            _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, Port));
        }
        catch (SocketException)
        {
            _udp = null;
        }
    }

    public void Start() => _ = Task.Run(RunLoop);

    private async Task RunLoop()
    {
        if (_udp is null)
        {
            return;
        }

        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var result = await _udp.ReceiveAsync(_cts.Token).ConfigureAwait(false);
                LineReceived?.Invoke(Encoding.UTF8.GetString(result.Buffer));
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                break;
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _udp?.Dispose();
        _cts.Dispose();
    }
}
