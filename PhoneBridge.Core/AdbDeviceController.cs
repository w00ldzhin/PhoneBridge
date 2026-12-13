using System.Globalization;

namespace PhoneBridge.Core;

public sealed class AdbDeviceController : IDeviceController
{
    private readonly IProcessRunner _runner;

    public AdbDeviceController(IProcessRunner runner)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    public async Task<IReadOnlyList<AndroidDevice>> GetDevicesAsync(
        CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(AdbTimeouts.Default);
        var result = await _runner.RunAsync(["devices"], timeout.Token).ConfigureAwait(false);
        EnsureSuccess(result, "devices");
        return AdbDevicesParser.Parse(result.StdOut);
    }

    public async Task TapAsync(
        string? serial,
        int x,
        int y,
        CancellationToken cancellationToken = default)
    {
        await RunShellAsync(
            serial,
            "tap",
            cancellationToken,
            "input",
            "tap",
            x.ToString(CultureInfo.InvariantCulture),
            y.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
    }

    public async Task SwipeAsync(
        string? serial,
        int x1,
        int y1,
        int x2,
        int y2,
        int durationMs = 300,
        CancellationToken cancellationToken = default)
    {
        await RunShellAsync(
            serial,
            "swipe",
            cancellationToken,
            "input",
            "swipe",
            x1.ToString(CultureInfo.InvariantCulture),
            y1.ToString(CultureInfo.InvariantCulture),
            x2.ToString(CultureInfo.InvariantCulture),
            y2.ToString(CultureInfo.InvariantCulture),
            durationMs.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
    }

    public async Task InputTextAsync(
        string? serial,
        string text,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);

        await RunShellAsync(
            serial,
            "input text",
            cancellationToken,
            "input",
            "text",
            AdbTextEscaper.Escape(text)).ConfigureAwait(false);
    }

    public async Task<byte[]> CaptureScreenAsync(
        string? serial,
        CancellationToken cancellationToken = default)
    {
        var targetSerial = await ResolveSerialAsync(serial, cancellationToken).ConfigureAwait(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(AdbTimeouts.ScreenCapture);
        var png = await _runner.RunBinaryAsync(
            ["-s", targetSerial, "exec-out", "screencap", "-p"],
            timeout.Token).ConfigureAwait(false);

        if (!png.AsSpan().StartsWith(PngSignature))
        {
            throw new PhoneBridgeException(
                $"Screen capture for '{targetSerial}' did not return a valid PNG image.");
        }

        return png;
    }

    public async Task<string> GetUiTreeAsync(
        string? serial,
        CancellationToken cancellationToken = default)
    {
        var targetSerial = await ResolveSerialAsync(serial, cancellationToken).ConfigureAwait(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(AdbTimeouts.UiTree);

        try
        {
            var dump = await _runner.RunAsync(
                ["-s", targetSerial, "shell", "uiautomator", "dump", UiDumpPath],
                timeout.Token).ConfigureAwait(false);
            EnsureSuccess(dump, "uiautomator dump");

            var read = await _runner.RunAsync(
                ["-s", targetSerial, "exec-out", "cat", UiDumpPath],
                timeout.Token).ConfigureAwait(false);
            EnsureSuccess(read, "read ui tree");

            if (!read.StdOut.TrimStart().StartsWith("<?xml", StringComparison.Ordinal))
            {
                throw new PhoneBridgeException(
                    $"uiautomator dump for '{targetSerial}' did not return XML.");
            }

            return read.StdOut;
        }
        finally
        {
            try
            {
                await _runner.RunAsync(
                    ["-s", targetSerial, "shell", "rm", "-f", UiDumpPath],
                    CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
        }
    }

    private async Task RunShellAsync(
        string? serial,
        string action,
        CancellationToken cancellationToken,
        params string[] shellArguments)
    {
        var targetSerial = await ResolveSerialAsync(serial, cancellationToken).ConfigureAwait(false);
        var arguments = new List<string>(shellArguments.Length + 3)
        {
            "-s",
            targetSerial,
            "shell"
        };
        arguments.AddRange(shellArguments);

        var result = await _runner.RunAsync(arguments, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, action);
    }

    private async Task<string> ResolveSerialAsync(string? serial, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(serial))
        {
            return serial;
        }

        var devices = await GetDevicesAsync(cancellationToken).ConfigureAwait(false);
        var usableSerials = devices
            .Where(device => device.IsUsable)
            .Select(device => device.Serial)
            .ToArray();

        return usableSerials.Length switch
        {
            1 => usableSerials[0],
            0 => throw new PhoneBridgeException(
                "No usable Android device found. Connect a device and authorize USB debugging."),
            _ => throw new PhoneBridgeException(
                $"Multiple Android devices found ({string.Join(", ", usableSerials)}). Specify serial.")
        };
    }

    private static void EnsureSuccess(AdbCommandResult result, string action)
    {
        if (!result.IsSuccess)
        {
            throw new PhoneBridgeException(
                $"adb {action} failed with exit code {result.ExitCode}: {result.StdErr.Trim()}");
        }
    }

    private static ReadOnlySpan<byte> PngSignature =>
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private const string UiDumpPath = "/sdcard/phonebridge_ui.xml";

    public async Task SendKeyEventAsync(
        string? serial,
        string keyEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keyEvent);

        await RunShellAsync(
            serial,
            "keyevent",
            cancellationToken,
            "input",
            "keyevent",
            keyEvent).ConfigureAwait(false);
    }
}
