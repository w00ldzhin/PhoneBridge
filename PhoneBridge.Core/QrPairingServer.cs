using System.Drawing;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ZXing;
using ZXing.QrCode;

namespace PhoneBridge.Core;

public sealed class QrPairingServer : IDisposable
{
    private readonly HttpListener _httpListener;
    private readonly CancellationTokenSource _cts = new();
    private readonly IDeviceController _controller;
    private readonly string _pairingToken;
    private readonly int _httpPort;
    private readonly int _wsPort;
    private Task? _httpTask;
    private Task? _wsTask;
    private WebSocket? _clientWebSocket;

    public string QrCodeDataUrl { get; private set; } = string.Empty;
    public bool IsRunning => _httpListener.IsListening;

    public event Action<string>? OnStatusChanged;
    public event Action? OnPaired;

    public QrPairingServer(IDeviceController controller, int httpPort = 8080, int wsPort = 8081)
    {
        _controller = controller;
        _httpPort = httpPort;
        _wsPort = wsPort;
        _pairingToken = Guid.NewGuid().ToString("N")[..16];

        _httpListener = new HttpListener();
        _httpListener.Prefixes.Add($"http://+:{_httpPort}/");
        
        GenerateQrCode();
    }

    private void GenerateQrCode()
    {
        var localIp = GetLocalIpAddress();
        
        // URL format for phone camera to scan and open in browser
        var pairUrl = $"http://{localIp}:{_httpPort}/pair?token={_pairingToken}";
        
        System.Diagnostics.Debug.WriteLine($"[QrPairingServer] Generated QR URL: {pairUrl}");
        System.Diagnostics.Debug.WriteLine($"[QrPairingServer] Local IP: {localIp}");
        
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new QrCodeEncodingOptions
            {
                Width = 400,
                Height = 400,
                Margin = 4,
                ErrorCorrection = ZXing.QrCode.Internal.ErrorCorrectionLevel.H
            }
        };

        var pixelData = writer.Write(pairUrl);
        _qrPixelData = pixelData;
        
        using var ms = new MemoryStream();
        using (var bmp = new System.Drawing.Bitmap(pixelData.Width, pixelData.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        {
            var bitmapData = bmp.LockBits(new System.Drawing.Rectangle(0, 0, pixelData.Width, pixelData.Height), 
                System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            System.Runtime.InteropServices.Marshal.Copy(pixelData.Pixels, 0, bitmapData.Scan0, pixelData.Pixels.Length);
            bmp.UnlockBits(bitmapData);
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        }
        var base64 = Convert.ToBase64String(ms.ToArray());
        QrCodeDataUrl = $"data:image/png;base64,{base64}";
        
        // Also store PNG bytes for WPF
        _qrPngBytes = ms.ToArray();
    }

    private ZXing.Rendering.PixelData? _qrPixelData;
    private byte[]? _qrPngBytes;

    public byte[]? GetQrCodePngBytes() => _qrPngBytes;

    private string GetLocalIpAddress()
    {
        try
        {
            var host = Dns.GetHostEntry(Dns.GetHostName());
            foreach (var ip in host.AddressList)
            {
                if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    return ip.ToString();
                }
            }
        }
        catch { }
        return "127.0.0.1";
    }

    public async Task<bool> PairWithCodeAsync(
        string ipAddress,
        int port,
        string pairingCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ipAddress);
        ArgumentNullException.ThrowIfNull(pairingCode);
        
        if (pairingCode.Length != 6 || !pairingCode.All(char.IsDigit))
        {
            throw new PhoneBridgeException("Pairing code must be a 6-digit number.");
        }

        var runner = new AdbProcessRunner();
        var result = await runner.RunAsync(
            ["pair", $"{ipAddress}:{port}", pairingCode],
            cancellationToken).ConfigureAwait(false);

        if (result.IsSuccess && result.StdOut.Contains("paired", StringComparison.OrdinalIgnoreCase))
        {
            // After pairing, try to connect
            var connectResult = await runner.RunAsync(
                ["connect", $"{ipAddress}:{port}"],
                cancellationToken).ConfigureAwait(false);
            
            return connectResult.IsSuccess && connectResult.StdOut.Contains("connected", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    public async Task StartAsync()
    {
        try
        {
            _httpListener.Start();
            _httpTask = Task.Run(HttpLoopAsync);
            _wsTask = Task.Run(WsLoopAsync);
            OnStatusChanged?.Invoke($"QR Pairing server started on http://*:{_httpPort}");
        }
        catch (Exception ex)
        {
            OnStatusChanged?.Invoke($"Failed to start server: {ex.Message}");
            throw;
        }
    }

    private async Task HttpLoopAsync()
    {
        while (!_cts.Token.IsCancellationRequested)
        {
            try
            {
                var context = await _httpListener.GetContextAsync().ConfigureAwait(false);
                _ = Task.Run(() => HandleHttpRequestAsync(context)).ConfigureAwait(false);
            }
            catch (HttpListenerException) when (_cts.Token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                OnStatusChanged?.Invoke($"HTTP error: {ex.Message}");
            }
        }
    }

    private async Task HandleHttpRequestAsync(HttpListenerContext context)
    {
        var request = context.Request;
        var response = context.Response;

        try
        {
            if (request.Url?.AbsolutePath == "/pair")
            {
                var token = request.QueryString["token"];
                if (token == _pairingToken)
                {
                    await ServePairPageAsync(response).ConfigureAwait(false);
                }
                else
                {
                    response.StatusCode = 403;
                }
            }
            else if (request.Url?.AbsolutePath == "/qr.png")
            {
                await ServeQrImageAsync(response).ConfigureAwait(false);
            }
            else
            {
                response.StatusCode = 404;
            }
        }
        catch (Exception ex)
        {
            OnStatusChanged?.Invoke($"HTTP request error: {ex.Message}");
        }
        finally
        {
            response.Close();
        }
    }

    private async Task ServePairPageAsync(HttpListenerResponse response)
    {
        var html = $$"""
<!DOCTYPE html>
<html>
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <title>PhoneBridge Pairing</title>
    <style>
        body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; 
               display: flex; flex-direction: column; align-items: center; justify-content: center;
               min-height: 100vh; margin: 0; background: #f5f5f5; padding: 20px; }
        .container { background: white; padding: 30px; border-radius: 12px; 
                     box-shadow: 0 4px 20px rgba(0,0,0,0.1); text-align: center; max-width: 400px; }
        h1 { color: #333; margin-bottom: 10px; font-size: 24px; }
        .subtitle { color: #666; margin-bottom: 30px; font-size: 16px; }
        #qrcode { margin: 20px 0; }
        #qrcode img { max-width: 100%; height: auto; border: 1px solid #eee; border-radius: 8px; }
        .status { margin-top: 20px; padding: 15px; border-radius: 8px; font-weight: 500; }
        .status.connecting { background: #e3f2fd; color: #1976d2; }
        .status.connected { background: #e8f5e9; color: #388e3c; }
        .status.error { background: #ffebee; color: #d32f2f; }
        .token { font-family: monospace; background: #f5f5f5; padding: 10px; border-radius: 4px; margin: 15px 0; word-break: break-all; }
    </style>
</head>
<body>
    <div class="container">
        <h1>PhoneBridge Pairing</h1>
        <p class="subtitle">Scan this QR code with your phone camera to connect</p>
        <div id="qrcode"><img src="/qr.png" alt="Pairing QR Code"></div>
        <div class="token">Token: <span id="token">{{_pairingToken}}</span></div>
        <div id="status" class="status connecting">Waiting for phone to connect...</div>
    </div>
    <script>
        const ws = new WebSocket('ws://{{GetLocalIpAddress()}}:{{_wsPort}}/ws');
        const statusEl = document.getElementById('status');
        
        ws.onopen = () => {
            statusEl.textContent = 'Connected! Waiting for pairing...';
            statusEl.className = 'status connecting';
        };
        
        ws.onmessage = (event) => {
            const msg = JSON.parse(event.data);
            if (msg.type === 'paired') {
                statusEl.textContent = 'Paired successfully! You can close this page.';
                statusEl.className = 'status connected';
            } else if (msg.type === 'error') {
                statusEl.textContent = 'Error: ' + msg.message;
                statusEl.className = 'status error';
            }
        };
        
        ws.onclose = () => {
            statusEl.textContent = 'Connection lost. Refresh to retry.';
            statusEl.className = 'status error';
        };
        
        ws.onerror = () => {
            statusEl.textContent = 'Connection error. Check network.';
            statusEl.className = 'status error';
        };
    </script>
</body>
</html>
""";

        var bytes = Encoding.UTF8.GetBytes(html);
        response.ContentType = "text/html; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
    }

    private async Task ServeQrImageAsync(HttpListenerResponse response)
    {
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new QrCodeEncodingOptions
            {
                Width = 300,
                Height = 300,
                Margin = 2,
                ErrorCorrection = ZXing.QrCode.Internal.ErrorCorrectionLevel.M
            }
        };

        var pairUrl = $"http://{GetLocalIpAddress()}:{_httpPort}/pair?token={_pairingToken}";
        var pixelData = writer.Write(pairUrl);
        
        using var bmp1 = new System.Drawing.Bitmap(pixelData.Width, pixelData.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        var bitmapData = bmp1.LockBits(new System.Drawing.Rectangle(0, 0, pixelData.Width, pixelData.Height),
            System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        System.Runtime.InteropServices.Marshal.Copy(pixelData.Pixels, 0, bitmapData.Scan0, pixelData.Pixels.Length);
        bmp1.UnlockBits(bitmapData);

        using var ms = new MemoryStream();
        using (var bmp2 = new System.Drawing.Bitmap(pixelData.Width, pixelData.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        {
            var bmpData = bmp2.LockBits(new System.Drawing.Rectangle(0, 0, pixelData.Width, pixelData.Height),
                System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            System.Runtime.InteropServices.Marshal.Copy(pixelData.Pixels, 0, bmpData.Scan0, pixelData.Pixels.Length);
            bmp2.UnlockBits(bmpData);
            bmp2.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        }
        
        var bytes = ms.ToArray();
        response.ContentType = "image/png";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
    }

    private async Task WsLoopAsync()
    {
        var wsListener = new HttpListener();
        wsListener.Prefixes.Add($"http://+:{_wsPort}/");
        
        try
        {
            wsListener.Start();
            while (!_cts.Token.IsCancellationRequested)
            {
                try
                {
                    var context = await wsListener.GetContextAsync().ConfigureAwait(false);
                    if (context.Request.IsWebSocketRequest)
                    {
                        _ = Task.Run(() => HandleWebSocketAsync(context)).ConfigureAwait(false);
                    }
                    else
                    {
                        context.Response.StatusCode = 400;
                        context.Response.Close();
                    }
                }
                catch (HttpListenerException) when (_cts.Token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    OnStatusChanged?.Invoke($"WS error: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            OnStatusChanged?.Invoke($"WS server error: {ex.Message}");
        }
        finally
        {
            wsListener.Close();
        }
    }

    private async Task HandleWebSocketAsync(HttpListenerContext context)
    {
        var wsContext = await context.AcceptWebSocketAsync(subProtocol: null).ConfigureAwait(false);
        var webSocket = wsContext.WebSocket;
        _clientWebSocket = webSocket;

        OnStatusChanged?.Invoke("Phone connected via WebSocket");

        var buffer = new byte[4096];
        try
        {
            while (webSocket.State == WebSocketState.Open && !_cts.Token.IsCancellationRequested)
            {
                var result = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), _cts.Token).ConfigureAwait(false);
                
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None).ConfigureAwait(false);
                    break;
                }

                if (result.MessageType == WebSocketMessageType.Text)
                {
                    var message = Encoding.UTF8.GetString(buffer, 0, result.Count);
                    await HandleWebSocketMessageAsync(message).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex)
        {
            OnStatusChanged?.Invoke($"WS message error: {ex.Message}");
        }
        finally
        {
            _clientWebSocket = null;
            OnStatusChanged?.Invoke("Phone disconnected");
        }
    }

    private async Task HandleWebSocketMessageAsync(string message)
    {
        try
        {
            var json = JsonDocument.Parse(message);
            var type = json.RootElement.GetProperty("type").GetString();

            switch (type)
            {
                case "pair":
                    var token = json.RootElement.GetProperty("token").GetString();
                    if (token == _pairingToken)
                    {
                        await SendWsMessageAsync(new { type = "paired", message = "Paired successfully" });
                        OnPaired?.Invoke();
                    }
                    else
                    {
                        await SendWsMessageAsync(new { type = "error", message = "Invalid token" });
                    }
                    break;

                case "adb_command":
                    var command = json.RootElement.GetProperty("command").GetString();
                    var args = json.RootElement.TryGetProperty("args", out var argsEl) 
                        ? argsEl.EnumerateArray().Select(a => a.GetString()!).ToArray() 
                        : Array.Empty<string>();
                    
                    try
                    {
                        var result = await _controller.SendRawAdbCommandAsync(command, args);
                        await SendWsMessageAsync(new { type = "adb_result", success = true, output = result });
                    }
                    catch (Exception ex)
                    {
                        await SendWsMessageAsync(new { type = "adb_result", success = false, error = ex.Message });
                    }
                    break;

                default:
                    await SendWsMessageAsync(new { type = "error", message = "Unknown command type" });
                    break;
            }
        }
        catch (Exception ex)
        {
            await SendWsMessageAsync(new { type = "error", message = ex.Message });
        }
    }

    private async Task SendWsMessageAsync(object message)
    {
        if (_clientWebSocket?.State == WebSocketState.Open)
        {
            var json = JsonSerializer.Serialize(message);
            var bytes = Encoding.UTF8.GetBytes(json);
            await _clientWebSocket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _httpListener.Stop();
        _clientWebSocket?.Dispose();
        _httpTask?.Wait(1000);
        _wsTask?.Wait(1000);
    }
}