namespace PhoneBridge.Core;

public interface IQrPairingSession : IDisposable
{
    event Action<string>? OnStatusChanged;
    event Action? OnPaired;

    bool IsRunning { get; }
    Task<bool> PairingCompletion { get; }

    byte[] GetQrCodePngBytes();
    Task StartAsync(CancellationToken cancellationToken = default);
    Task<bool> PairWithCodeAsync(
        string ipAddress,
        int port,
        string pairingCode,
        CancellationToken cancellationToken = default);
}
