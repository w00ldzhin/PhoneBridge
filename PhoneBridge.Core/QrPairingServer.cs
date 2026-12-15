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
    private MdnsServiceResponse? _connectEndpoint;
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

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        _browser.ServiceDiscovered += OnServiceDiscovered;
        _browser.StartBrowsing(PairingServiceType);
        _browser.StartBrowsing(ConnectServiceType);

        OnStatusChanged?.Invoke("Listening for Android wireless debugging services via mDNS...");
    }

    private void OnServiceDiscovered(object? sender, MdnsServiceResponse response)
    {
        if (!IsRunning)
        {
            return;
        }

        if (response.ServiceType.Equals(ConnectServiceType, StringComparison.OrdinalIgnoreCase))
        {
            _connectEndpoint = response;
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

            var connect = await WaitForConnectEndpointAsync(pairing.Address).ConfigureAwait(false);
            var connectAddress = connect.Address.ToString();

            var connectOutput = await _controller.SendRawAdbCommandAsync(
                "connect",
                [$"{connectAddress}:{connect.Port}"],
                GetToken()).ConfigureAwait(false);

            if (!connectOutput.Contains("connected", StringComparison.OrdinalIgnoreCase))
            {
                OnStatusChanged?.Invoke("Connection failed after pairing.");
                _pairingTcs.TrySetResult(false);
                return;
            }

            OnStatusChanged?.Invoke($"Paired and connected to {connectAddress}:{connect.Port}.");
            OnPaired?.Invoke();
            _pairingTcs.TrySetResult(true);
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

    private async Task<MdnsServiceResponse> WaitForConnectEndpointAsync(
        System.Net.IPAddress address)
    {
        var existing = Volatile.Read(ref _connectEndpoint);
        if (existing is not null && existing.Address.Equals(address))
        {
            return existing;
        }

        var tcs = new TaskCompletionSource<MdnsServiceResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var token = GetToken();

        while (!token.IsCancellationRequested)
        {
            existing = Volatile.Read(ref _connectEndpoint);
            if (existing is not null && existing.Address.Equals(address))
            {
                return existing;
            }

            await Task.Delay(200, token).ConfigureAwait(false);
        }

        throw new OperationCanceledException(token);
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
