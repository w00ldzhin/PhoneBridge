namespace PhoneBridge.Core;

public sealed class AdbMdnsBrowser : IMdnsServiceBrowser
{
    private readonly IProcessRunner _runner;
    private readonly List<string> _serviceTypes = [];
    private readonly HashSet<string> _seen = [];
    private readonly object _sync = new();
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public event EventHandler<MdnsServiceResponse>? ServiceDiscovered;

    public AdbMdnsBrowser(IProcessRunner runner)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    public void StartBrowsing(string serviceType)
    {
        lock (_sync)
        {
            if (!_serviceTypes.Contains(serviceType))
            {
                _serviceTypes.Add(serviceType);
            }
        }

        _cts ??= new CancellationTokenSource();
        _loop ??= Task.Run(() => PollAsync(_cts.Token));
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var result = await _runner
                    .RunAsync(["mdns", "services"], cancellationToken)
                    .ConfigureAwait(false);
                if (result.IsSuccess)
                {
                    foreach (var response in AdbMdnsServicesParser.Parse(result.StdOut))
                    {
                        RaiseIfNew(response);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // adb can be temporarily busy; keep polling until disposed.
            }

            try
            {
                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void RaiseIfNew(MdnsServiceResponse response)
    {
        lock (_sync)
        {
            if (!_serviceTypes.Contains(response.ServiceType))
            {
                return;
            }

            if (!_seen.Add($"{response.ServiceType}|{response.ServiceName}|{response.Address}|{response.Port}"))
            {
                return;
            }
        }

        ServiceDiscovered?.Invoke(this, response);
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }
}
