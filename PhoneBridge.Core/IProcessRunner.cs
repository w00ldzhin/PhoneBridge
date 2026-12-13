namespace PhoneBridge.Core;

public interface IProcessRunner
{
    Task<AdbCommandResult> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default);

    Task<byte[]> RunBinaryAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default);
}
