namespace PhoneBridge.Core;

/// <summary>
/// Запуск внешних процессов с аргументами. Реализация не использует shell.
/// </summary>
public interface IProcessRunner
{
    Task<AdbCommandResult> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default);
}
