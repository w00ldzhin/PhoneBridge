namespace PhoneBridge.Core;

public sealed class QrPairingServer : IQrPairingSession
{
    private const string PairingServiceType = "_adb-tls-pairing._tcp";
    private const string ConnectServiceType = "_adb-tls-connect._tcp";

    private readonly IDeviceController _controller;
    private readonly IMdnsServiceBrowser _browser;
    private readonly QrPairingCredentials _credentials;
    private readonly object _sync = new();
    private readonly TaskCompletionSource<bool> _pairingTcs =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private CancellationTokenSource? _cts;
    private MdnsServiceResponse? _pairingEndpoint;
    private bool _pairingStarted;

    public event Action<string>? OnStatusChanged;
    public event Action? OnPaired;

    public bool IsRunning { get; private set; }
    public Task<bool> PairingCompletion => _pairingTcs.Task;

    public QrPairingServer(IDeviceController controller)
        : this(
            controller,
            QrPairingCredentials.CreateRandom(),
            new AdbMdnsBrowser(new AdbProcessRunner(
                Environment.GetEnvironmentVariable("PHONEBRIDGE_ADB_PATH") ?? "adb")))
    {
    }

    public QrPairingServer(
        IDeviceController controller,
        QrPairingCredentials credentials,
        IMdnsServiceBrowser? browser)
    {
        _controller = controller;
        _credentials = credentials;
        _browser = browser ?? new MdnsServiceBrowser();
    }

    public byte[] GetQrCodePngBytes() => QrPairingQrCode.CreatePng(_credentials.ToQrPayload());

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsRunning)
        {
            return Task.CompletedTask;
        }

        IsRunning = true;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        _browser.ServiceDiscovered += OnServiceDiscovered;
        _browser.StartBrowsing(PairingServiceType);
        _browser.StartBrowsing(ConnectServiceType);

        OnStatusChanged?.Invoke("Listening for Android wireless debugging services via mDNS...");
        return Task.CompletedTask;
    }

    private void OnServiceDiscovered(object? sender, MdnsServiceResponse response)
    {
        if (!IsRunning)
        {
            return;
        }

        if (_pairingStarted)
        {
            return;
        }

        if (response.ServiceType.Equals(PairingServiceType, StringComparison.OrdinalIgnoreCase)
            && response.ServiceName.Equals(_credentials.ServiceName, StringComparison.Ordinal))
        {
            lock (_sync)
            {
                if (_pairingStarted)
                {
                    return;
                }

                _pairingStarted = true;
            }

            _pairingEndpoint = response;
            _ = PairWithEndpointAsync(response);
        }
    }

    private async Task PairWithEndpointAsync(MdnsServiceResponse pairing)
    {
        try
        {
            var address = pairing.Address.ToString();
            OnStatusChanged?.Invoke($"Pairing with {address}:{pairing.Port}...");

            var pairOutput = await _controller.SendRawAdbCommandAsync(
                "pair",
                [$"{address}:{pairing.Port}", _credentials.Password],
                GetToken()).ConfigureAwait(false);

            if (!pairOutput.Contains("Successfully paired", StringComparison.OrdinalIgnoreCase))
            {
                OnStatusChanged?.Invoke("Pairing failed. Open QR pairing again on the phone.");
                ResetPairing();
                return;
            }

            OnStatusChanged?.Invoke("Paired. Waiting for connection endpoint...");

            if (await ConnectAfterPairingAsync(address, GetToken()).ConfigureAwait(false))
            {
                OnStatusChanged?.Invoke($"Paired and connected to {address}.");
                OnPaired?.Invoke();
                _pairingTcs.TrySetResult(true);
            }
            else
            {
                OnStatusChanged?.Invoke("Connection failed after pairing.");
                _pairingTcs.TrySetResult(false);
            }
        }
        catch (OperationCanceledException)
        {
            _pairingTcs.TrySetCanceled();
        }
        catch (Exception ex)
        {
            OnStatusChanged?.Invoke($"Pairing error: {ex.Message}");
            ResetPairing();
        }
    }

    // The phone re-advertises a fresh _adb-tls-connect port right after pairing,
    // so the port is resolved from live mdns state with retries instead of from
    // a browser event that may carry the stale pre-pairing port.
    private async Task<bool> ConnectAfterPairingAsync(
        string address,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 6; attempt++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            var mdnsOutput = await _controller.SendRawAdbCommandAsync(
                "mdns",
                ["services"],
                cancellationToken).ConfigureAwait(false);
            if (AdbMdnsServicesParser.TryParseConnectPort(mdnsOutput, address, out var port))
            {
                var connectOutput = await _controller.SendRawAdbCommandAsync(
                    "connect",
                    [$"{address}:{port}"],
                    cancellationToken).ConfigureAwait(false);
                if (connectOutput.Contains("connected", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            await Task.Delay(700, cancellationToken).ConfigureAwait(false);
        }

        return false;
    }

    public async Task<bool> PairWithCodeAsync(
        string ipAddress,
        int port,
        string pairingCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ipAddress);
        ArgumentNullException.ThrowIfNull(pairingCode);

        if (pairingCode.Length != 6 || !pairingCode.All(char.IsDigit))
        {
            throw new PhoneBridgeException("Pairing code must be a 6-digit number.");
        }

        var pairOutput = await _controller.SendRawAdbCommandAsync(
            "pair",
            [$"{ipAddress}:{port}", pairingCode],
            cancellationToken).ConfigureAwait(false);

        if (!pairOutput.Contains("Successfully paired", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // The pairing port only accepts the pairing handshake; adb must connect
        // to the separately advertised _adb-tls-connect port.
        var connectPort = 5555;
        var mdnsOutput = await _controller.SendRawAdbCommandAsync(
            "mdns",
            ["services"],
            cancellationToken).ConfigureAwait(false);
        if (AdbMdnsServicesParser.TryParseConnectPort(mdnsOutput, ipAddress, out var discoveredPort))
        {
            connectPort = discoveredPort;
        }

        var connectOutput = await _controller.SendRawAdbCommandAsync(
            "connect",
            [$"{ipAddress}:{connectPort}"],
            cancellationToken).ConfigureAwait(false);

        return connectOutput.Contains("connected", StringComparison.OrdinalIgnoreCase);
    }

    private void ResetPairing()
    {
        lock (_sync)
        {
            _pairingStarted = false;
        }
    }

    private CancellationToken GetToken() => _cts?.Token ?? CancellationToken.None;

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _browser.ServiceDiscovered -= OnServiceDiscovered;
        _cts?.Cancel();
        _browser.Dispose();
        _cts?.Dispose();
    }
}
