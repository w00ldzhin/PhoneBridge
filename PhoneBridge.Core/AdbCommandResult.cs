namespace PhoneBridge.Core;

/// <summary>
/// Результат выполнения команды adb: код выхода и текстовые потоки.
/// </summary>
public sealed record AdbCommandResult(int ExitCode, string StdOut, string StdErr)
{
    public bool IsSuccess => ExitCode == 0;
}
