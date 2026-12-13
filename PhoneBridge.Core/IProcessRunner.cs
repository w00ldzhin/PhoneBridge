namespace PhoneBridge.Core;

public interface IProcessRunner
{
    Task<AdbCommandResult> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default);
}
