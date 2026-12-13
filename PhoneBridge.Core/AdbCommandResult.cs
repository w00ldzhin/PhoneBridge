namespace PhoneBridge.Core;

public sealed record AdbCommandResult(int ExitCode, string StdOut, string StdErr)
{
    public bool IsSuccess => ExitCode == 0;
}
