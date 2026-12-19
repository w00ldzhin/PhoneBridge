using System.Globalization;
using System.IO;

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

    public async Task<string> GetCurrentAppAsync(
        string? serial,
        CancellationToken cancellationToken = default)
    {
        var targetSerial = await ResolveSerialAsync(serial, cancellationToken).ConfigureAwait(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(AdbTimeouts.Default);

        var activity = await _runner.RunAsync(
            ["-s", targetSerial, "shell", "dumpsys", "activity", "activities"],
            timeout.Token).ConfigureAwait(false);
        if (activity.IsSuccess && AdbFocusParser.TryParse(activity.StdOut, out var focus))
        {
            return focus;
        }

        var window = await _runner.RunAsync(
            ["-s", targetSerial, "shell", "dumpsys", "window"],
            timeout.Token).ConfigureAwait(false);
        if (window.IsSuccess && AdbFocusParser.TryParse(window.StdOut, out focus))
        {
            return focus;
        }

        return "unknown";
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

    public async Task SendTextUnicodeAsync(
        string? serial,
        string text,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Use input text with Unicode string - no escaping needed for input text with Unicode
        var targetSerial = await ResolveSerialAsync(serial, cancellationToken).ConfigureAwait(false);
        var result = await _runner.RunAsync(
            ["-s", targetSerial, "shell", "input", "text", text],
            cancellationToken).ConfigureAwait(false);
        
        EnsureSuccess(result, "input text unicode");
    }

    public async Task<DeviceInfo> GetDeviceInfoAsync(
        string? serial,
        CancellationToken cancellationToken = default)
    {
        var targetSerial = await ResolveSerialAsync(serial, cancellationToken).ConfigureAwait(false);
        
        var props = new Dictionary<string, string>();
        var propNames = new[] { "ro.product.model", "ro.product.brand", "ro.product.manufacturer", 
            "ro.build.version.release", "ro.build.version.sdk", "ro.product.device" };
        
        foreach (var prop in propNames)
        {
            try
            {
                var result = await _runner.RunAsync(
                    ["-s", targetSerial, "shell", "getprop", prop],
                    cancellationToken).ConfigureAwait(false);
                if (result.IsSuccess)
                {
                    props[prop] = result.StdOut.Trim();
                }
            }
            catch { }
        }

        // Get screen resolution
        string resolution = "Unknown";
        try
        {
            var wmResult = await _runner.RunAsync(
                ["-s", targetSerial, "shell", "wm", "size"],
                cancellationToken).ConfigureAwait(false);
            if (wmResult.IsSuccess)
            {
                resolution = wmResult.StdOut.Replace("Physical size:", "").Trim();
            }
        }
        catch { }

        // Get battery level
        string battery = "Unknown";
        try
        {
            var batResult = await _runner.RunAsync(
                ["-s", targetSerial, "shell", "dumpsys", "battery"],
                cancellationToken).ConfigureAwait(false);
            if (batResult.IsSuccess)
            {
                var match = System.Text.RegularExpressions.Regex.Match(batResult.StdOut, @"level:\s*(\d+)");
                if (match.Success)
                {
                    battery = $"{match.Groups[1].Value}%";
                }
            }
        }
        catch { }

        // Get IP address
        string ip = "Unknown";
        try
        {
            var ipResult = await _runner.RunAsync(
                ["-s", targetSerial, "shell", "ip", "route"],
                cancellationToken).ConfigureAwait(false);
            if (ipResult.IsSuccess)
            {
                var match = System.Text.RegularExpressions.Regex.Match(ipResult.StdOut, @"src\s+(\d+\.\d+\.\d+\.\d+)");
                if (match.Success)
                {
                    ip = match.Groups[1].Value;
                }
            }
        }
        catch { }

        return new DeviceInfo(
            Serial: targetSerial,
            Model: props.GetValueOrDefault("ro.product.model", "Unknown"),
            Brand: props.GetValueOrDefault("ro.product.brand", "Unknown"),
            Manufacturer: props.GetValueOrDefault("ro.product.manufacturer", "Unknown"),
            AndroidVersion: props.GetValueOrDefault("ro.build.version.release", "Unknown"),
            SdkVersion: props.GetValueOrDefault("ro.build.version.sdk", "Unknown"),
            ScreenResolution: resolution,
            BatteryLevel: battery,
            IpAddress: ip);
    }

    public async Task<IReadOnlyList<WifiDevice>> ScanWifiDevicesAsync(
        CancellationToken cancellationToken = default)
    {
        var devices = new List<WifiDevice>();
        
        // Get local IP to determine subnet
        var localIp = GetLocalIpAddress();
        if (string.IsNullOrEmpty(localIp))
        {
            return devices;
        }

        var parts = localIp.Split('.');
        if (parts.Length != 4)
        {
            return devices;
        }

        var baseIp = $"{parts[0]}.{parts[1]}.{parts[2]}";
        var runner = _runner;

        // Scan common hotspot IPs first
        var priorityIps = new[]
        {
            "192.168.43.1",    // Android default hotspot
            "192.168.1.1",
            "192.168.0.1",
            "10.0.0.1",
            "172.20.10.1"      // iOS hotspot
        };

        foreach (var ip in priorityIps)
        {
            if (cancellationToken.IsCancellationRequested) break;
            
            try
            {
                var result = await runner.RunAsync(["connect", $"{ip}:5555"], cancellationToken).ConfigureAwait(false);
                if (result.IsSuccess && result.StdOut.Contains("connected", StringComparison.OrdinalIgnoreCase))
                {
                    // Get device info
                    var deviceInfo = await GetDeviceInfoAsync(ip, cancellationToken).ConfigureAwait(false);
                    devices.Add(new WifiDevice(ip, 5555, deviceInfo.Model, deviceInfo.Serial, true));
                    
                    // Disconnect to continue scanning
                    await runner.RunAsync(["disconnect", ip], CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch { }
        }

        // Scan subnet
        var tasks = new List<Task>();
        using var semaphore = new SemaphoreSlim(20); // Limit concurrent connections

        for (int i = 1; i < 255; i++)
        {
            if (cancellationToken.IsCancellationRequested) break;
            
            var testIp = $"{baseIp}.{i}";
            if (testIp == localIp) continue;

            tasks.Add(Task.Run(async () =>
            {
                await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    var result = await runner.RunAsync(["connect", $"{testIp}:5555"], cancellationToken).ConfigureAwait(false);
                    if (result.IsSuccess && result.StdOut.Contains("connected", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            var deviceInfo = await GetDeviceInfoAsync(testIp, cancellationToken).ConfigureAwait(false);
                            lock (devices)
                            {
                                devices.Add(new WifiDevice(testIp, 5555, deviceInfo.Model, deviceInfo.Serial, true));
                            }
                        }
                        catch
                        {
                            lock (devices)
                            {
                                devices.Add(new WifiDevice(testIp, 5555, null, null, true));
                            }
                        }
                        finally
                        {
                            await runner.RunAsync(["disconnect", testIp], CancellationToken.None).ConfigureAwait(false);
                        }
                    }
                }
                catch { }
                finally
                {
                    semaphore.Release();
                }
            }));
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return devices;
    }

    private static string? GetLocalIpAddress()
    {
        try
        {
            var host = System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName());
            foreach (var ip in host.AddressList)
            {
                if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    return ip.ToString();
                }
            }
        }
        catch { }
        return null;
    }

    public async Task<string> SendRawAdbCommandAsync(
        string command,
        string[] args,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(args);

        var arguments = new List<string> { command };
        arguments.AddRange(args);

        var result = await _runner.RunAsync(arguments, cancellationToken).ConfigureAwait(false);
        
        if (!result.IsSuccess)
        {
            throw new PhoneBridgeException($"adb {command} failed: {result.StdErr.Trim()}");
        }

        return result.StdOut;
    }

    public async Task<string> OpenAppAsync(
        string? serial,
        string app,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);

        var targetSerial = await ResolveSerialAsync(serial, cancellationToken).ConfigureAwait(false);
        var packageName = app;

        if (!packageName.Contains('.', StringComparison.Ordinal))
        {
            var list = await _runner.RunAsync(
                ["-s", targetSerial, "shell", "pm", "list", "packages"],
                cancellationToken).ConfigureAwait(false);
            EnsureSuccess(list, "pm list packages");

            var candidates = AdbPackageManagerParser.MatchPackages(list.StdOut, packageName);
            if (candidates.Count == 0)
            {
                throw new PhoneBridgeException($"No installed package matches '{packageName}'.");
            }

            if (candidates.Count > 1)
            {
                throw new PhoneBridgeException(
                    $"Multiple packages match '{packageName}': {string.Join(", ", candidates)}. " +
                    "Specify the full package ID.");
            }

            packageName = candidates[0];
        }

        if (!AdbPackageManagerParser.IsPackageName(packageName))
        {
            throw new PhoneBridgeException($"Invalid package ID '{packageName}'.");
        }

        var result = await _runner.RunAsync(
            ["-s", targetSerial, "shell", "monkey", "-p", packageName,
             "-c", "android.intent.category.LAUNCHER", "1"],
            cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "monkey");

        return packageName;
    }

    public async Task<(int Width, int Height)> GetScreenSizeAsync(
        string? serial,
        CancellationToken cancellationToken = default)
    {
        var targetSerial = await ResolveSerialAsync(serial, cancellationToken).ConfigureAwait(false);
        var result = await _runner.RunAsync(
            ["-s", targetSerial, "shell", "wm", "size"],
            cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "wm size");

        if (!AdbScreenSizeParser.TryParse(result.StdOut, out var width, out var height) ||
            width <= 0 || height <= 0)
        {
            throw new PhoneBridgeException(
                $"Could not parse screen size from 'wm size' output: {result.StdOut.Trim()}");
        }

        return (width, height);
    }

    public async Task InstallAppAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!File.Exists(path))
        {
            throw new PhoneBridgeException($"APK not found: {path}");
        }

        var result = await _runner
            .RunAsync(["install", "-r", path], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(result, "install");
    }

    public async Task PushFileAsync(
        string localPath,
        string remotePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(localPath);
        ArgumentNullException.ThrowIfNull(remotePath);
        if (!File.Exists(localPath))
        {
            throw new PhoneBridgeException($"Local file not found: {localPath}");
        }

        var result = await _runner
            .RunAsync(["push", localPath, remotePath], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(result, "push");
    }

    public async Task PullFileAsync(
        string remotePath,
        string localPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(remotePath);
        ArgumentNullException.ThrowIfNull(localPath);

        var result = await _runner
            .RunAsync(["pull", remotePath, localPath], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(result, "pull");
    }

    public async Task<IReadOnlyList<string>> ListAppsAsync(CancellationToken cancellationToken = default)
    {
        var result = await _runner
            .RunAsync(["shell", "pm", "list", "packages"], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(result, "pm list packages");

        var apps = new List<string>();
        foreach (var line in result.StdOut.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("package:", StringComparison.Ordinal))
            {
                apps.Add(trimmed["package:".Length..]);
            }
        }

        return apps;
    }

    public async Task ForceStopAppAsync(string package, CancellationToken cancellationToken = default)
    {
        ValidateShellArgument(package);
        var result = await _runner
            .RunAsync(["shell", "am", "force-stop", package], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(result, "am force-stop");
    }

    public async Task ClearAppDataAsync(string package, CancellationToken cancellationToken = default)
    {
        ValidateShellArgument(package);
        var result = await _runner
            .RunAsync(["shell", "pm", "clear", package], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(result, "pm clear");
    }

    public async Task GrantPermissionAsync(string package, string permission, CancellationToken cancellationToken = default)
    {
        ValidateShellArgument(package);
        ValidateShellArgument(permission);
        var result = await _runner
            .RunAsync(["shell", "pm", "grant", package, permission], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(result, "pm grant");
    }

    public async Task UninstallAppAsync(string package, CancellationToken cancellationToken = default)
    {
        ValidateShellArgument(package);
        var result = await _runner
            .RunAsync(["shell", "pm", "uninstall", package], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(result, "pm uninstall");
    }

    // adb re-interprets shell arguments on the device, so anything passed after
    // "shell" must not contain shell metacharacters.
    private static void ValidateShellArgument(string value)
    {
        if (value.Length == 0 ||
            !value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_'))
        {
            throw new PhoneBridgeException($"Invalid argument for adb shell: '{value}'.");
        }
    }

    public async Task<string> LogcatAsync(
        int lines,
        CancellationToken cancellationToken = default)
    {
        if (lines is < 1 or > 5000)
        {
            throw new PhoneBridgeException("lines must be between 1 and 5000.");
        }

        var result = await _runner
            .RunAsync(["logcat", "-d", "-t", lines.ToString(CultureInfo.InvariantCulture)], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(result, "logcat");
        return result.StdOut;
    }

    public async Task<string> RecordScreenAsync(
        int seconds,
        CancellationToken cancellationToken = default)
    {
        if (seconds is < 1 or > 180)
        {
            throw new PhoneBridgeException("seconds must be between 1 and 180.");
        }

        var devicePath = $"/sdcard/phonebridge_record_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.mp4";
        var record = await _runner
            .RunAsync(["shell", "screenrecord", "--time-limit", seconds.ToString(CultureInfo.InvariantCulture), devicePath], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(record, "screenrecord");

        var localPath = Path.Combine(Path.GetTempPath(), Path.GetFileName(devicePath));
        var pull = await _runner
            .RunAsync(["pull", devicePath, localPath], cancellationToken)
            .ConfigureAwait(false);
        EnsureSuccess(pull, "pull");

        await _runner
            .RunAsync(["shell", "rm", "-f", devicePath], CancellationToken.None)
            .ConfigureAwait(false);
        return localPath;
    }
}
