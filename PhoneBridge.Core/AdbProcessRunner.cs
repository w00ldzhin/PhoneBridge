using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace PhoneBridge.Core;

/// <summary>
/// Безопасно запускает adb.exe и читает stdout/stderr параллельно.
/// </summary>
public sealed class AdbProcessRunner : IProcessRunner
{
    private readonly string _adbPath;

    public AdbProcessRunner(string adbPath = "adb")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adbPath);
        _adbPath = adbPath;
    }

    public async Task<AdbCommandResult> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        cancellationToken.ThrowIfCancellationRequested();

        var startInfo = new ProcessStartInfo(_adbPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new PhoneBridgeException(
                $"Не удалось запустить '{_adbPath}'. Проверьте путь к adb.exe и Platform Tools.",
                ex);
        }

        var stdOutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stdErrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

            var stdOut = await stdOutTask.ConfigureAwait(false);
            var stdErr = await stdErrTask.ConfigureAwait(false);

            return new AdbCommandResult(process.ExitCode, stdOut, stdErr);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Процесс уже завершился между проверкой и Kill.
        }
        catch (Win32Exception)
        {
            // Нет прав или процесс уже завершён — отмена важнее.
        }
    }
}
