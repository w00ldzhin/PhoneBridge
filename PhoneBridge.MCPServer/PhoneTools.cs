using System.Text.Json;
using System.Text.Json.Nodes;
using System.Diagnostics;
using PhoneBridge.Core;

namespace PhoneBridge.MCPServer;

public sealed class PhoneTools : IDisposable
{
    private static readonly string[] AllowedKeyEvents = ["HOME", "BACK", "ENTER", "APP_SWITCH"];

    private readonly IDeviceController _controller;
    private readonly Action<string> _openFile;
    private readonly Func<IQrPairingSession> _qrServerFactory;
    private IQrPairingSession? _qrServer;
    private CancellationTokenSource? _qrLifetime;
    private bool _disposed;

    public PhoneTools(
        IDeviceController controller,
        Action<string>? openFile = null,
        Func<IQrPairingSession>? qrServerFactory = null)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _openFile = openFile ?? (path => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }));
        _qrServerFactory = qrServerFactory ?? (() => new QrPairingServer(_controller));
    }

    public async Task<ToolResult> PairQrAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        StopQrServer();

        var server = _qrServerFactory();
        _qrServer = server;
        server.OnPaired += OnQrPaired;
        _qrLifetime = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        _ = ExpireQrServerAsync(server);

        try
        {
            await server.StartAsync(_qrLifetime.Token).ConfigureAwait(false);
            var filePath = Path.Combine(Path.GetTempPath(), "phonebridge_qr.png");
            await File.WriteAllBytesAsync(filePath, server.GetQrCodePngBytes(), cancellationToken).ConfigureAwait(false);
            _openFile(filePath);
            return ToolResult.Text(
                $"QR code saved to {filePath} and opened. On your phone, go to Settings в†’ Developer options в†’ Wireless debugging в†’ Pair device with QR code and scan it.");
        }
        catch
        {
            StopQrServer();
            throw;
        }
    }

    public async Task<ToolResult> PairCodeAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var ip = RequiredString(arguments, "ip");
        var port = RequiredInt(arguments, "port");
        var code = RequiredString(arguments, "code");
        _qrServer ??= _qrServerFactory();

        var paired = await _qrServer.PairWithCodeAsync(ip, port, code, cancellationToken).ConfigureAwait(false);
        if (paired)
        {
            StopQrServer();
            return ToolResult.Text($"Successfully paired and connected to {ip}:{port}.");
        }

        return ToolResult.Text($"Pairing failed for {ip}:{port}. Check the pairing code and try again.", true);
    }

    private void OnQrPaired() => StopQrServer();

    private async Task ExpireQrServerAsync(IQrPairingSession server)
    {
        var lifetime = _qrLifetime;
        if (lifetime is null)
        {
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromMinutes(3), lifetime.Token).ConfigureAwait(false);
            if (ReferenceEquals(_qrServer, server))
            {
                StopQrServer();
            }
        }
        catch (OperationCanceledException)
        {
            // StopQrServer cancelled the lifetime; the QR session is already gone.
        }
    }

    private void StopQrServer()
    {
        var server = _qrServer;
        _qrServer = null;
        if (server is not null)
        {
            server.OnPaired -= OnQrPaired;
            server.Dispose();
        }

        _qrLifetime?.Cancel();
        _qrLifetime?.Dispose();
        _qrLifetime = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopQrServer();
    }

    public async Task<ToolResult> DevicesAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var devices = await _controller.GetDevicesAsync(cancellationToken).ConfigureAwait(false);
        if (devices.Count == 0)
        {
            return ToolResult.Text("No devices connected.");
        }

        return ToolResult.Text(string.Join(
            "\n",
            devices.Select(device => $"{device.Serial} - {StateText(device.State)}")));
    }

    public async Task<ToolResult> DeviceInfoAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var info = await _controller.GetDeviceInfoAsync(serial, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text(string.Join(
            "\n",
            $"Serial: {info.Serial}",
            $"Model: {info.Model}",
            $"Brand: {info.Brand}",
            $"Manufacturer: {info.Manufacturer}",
            $"Android {info.AndroidVersion} (SDK {info.SdkVersion})",
            $"Resolution: {info.ScreenResolution}",
            $"Battery: {info.BatteryLevel}",
            $"IP: {info.IpAddress}"));
    }

    public async Task<ToolResult> TapAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var x = RequiredInt(arguments, "x");
        var y = RequiredInt(arguments, "y");

        await _controller.TapAsync(serial, x, y, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: tap {x},{y}");
    }

    public async Task<ToolResult> SwipeAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var x1 = RequiredInt(arguments, "x1");
        var y1 = RequiredInt(arguments, "y1");
        var x2 = RequiredInt(arguments, "x2");
        var y2 = RequiredInt(arguments, "y2");
        var durationMs = OptionalInt(arguments, "durationMs", 300);

        await _controller
            .SwipeAsync(serial, x1, y1, x2, y2, durationMs, cancellationToken)
            .ConfigureAwait(false);
        return ToolResult.Text($"OK: swipe {x1},{y1} -> {x2},{y2} ({durationMs} ms)");
    }

    public async Task<ToolResult> TextAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var text = RequiredString(arguments, "text");

        await _controller.InputTextAsync(serial, text, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text("OK: text");
    }

    public async Task<ToolResult> TextUnicodeAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var text = RequiredString(arguments, "text");

        // Android 'input text' throws NPE for non-ASCII characters (no keycode
        // mapping on the US layout), so fail with a clear message instead.
        if (!text.All(c => c < 128))
        {
            return ToolResult.Text(
                "Non-ASCII text is not supported: Android 'input text' cannot inject " +
                "characters outside the US keyboard layout. Use ASCII text, or type via " +
                "the on-screen keyboard manually.",
                true);
        }

        await _controller.SendTextUnicodeAsync(serial, text, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text("OK: unicode text");
    }

    public async Task<ToolResult> KeyAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var key = RequiredString(arguments, "key");
        var normalized = key.Trim().ToUpperInvariant();
        if (!AllowedKeyEvents.Contains(normalized, StringComparer.Ordinal))
        {
            throw new PhoneBridgeException(
                $"Unsupported key '{key}'. Allowed keys: {string.Join(", ", AllowedKeyEvents)}.");
        }

        await _controller.SendKeyEventAsync(serial, normalized, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: key {normalized}");
    }

    public async Task<ToolResult> TapTextAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var text = RequiredString(arguments, "text");
        var xml = await _controller.GetUiTreeAsync(serial, cancellationToken).ConfigureAwait(false);
        if (!UiTreeParser.TryFindCenter(xml, text, out var x, out var y))
        {
            return ToolResult.Text($"No element with text or description '{text}' found.", true);
        }

        await _controller.TapAsync(serial, x, y, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: tapped '{text}' at {x},{y}");
    }

    public async Task<ToolResult> WaitForTextAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var text = RequiredString(arguments, "text");
        var timeoutMs = OptionalInt(arguments, "timeoutMs", 10_000);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMs);
        try
        {
            while (true)
            {
                var xml = await _controller.GetUiTreeAsync(serial, timeout.Token).ConfigureAwait(false);
                if (UiTreeParser.TryFindCenter(xml, text, out _, out _))
                {
                    return ToolResult.Text($"OK: element '{text}' found.");
                }

                await Task.Delay(500, timeout.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ToolResult.Text($"Element '{text}' not found within {timeoutMs} ms.", true);
        }
    }

    public async Task<ToolResult> OpenAppAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var app = RequiredString(arguments, "app");
        var opened = await _controller.OpenAppAsync(serial, app, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: opened {opened}");
    }

    public async Task<ToolResult> InstallAppAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var path = RequiredString(arguments, "path");
        if (!File.Exists(path))
        {
            return ToolResult.Text($"APK not found: {path}", true);
        }

        await _controller.InstallAppAsync(path, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: installed {Path.GetFileName(path)}");
    }

    public async Task<ToolResult> LogcatAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var lines = OptionalInt(arguments, "lines", 200);
        var dump = await _controller.LogcatAsync(lines, cancellationToken).ConfigureAwait(false);
        const int maxChars = 60_000;
        if (dump.Length > maxChars)
        {
            dump = dump[^maxChars..];
        }

        return ToolResult.Text(dump);
    }

    public async Task<ToolResult> RecordScreenAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var seconds = OptionalInt(arguments, "seconds", 10);
        var path = await _controller.RecordScreenAsync(seconds, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: recording saved to {path}");
    }

    public async Task<ToolResult> PushFileAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var local = RequiredString(arguments, "localPath");
        var remote = RequiredString(arguments, "remotePath");
        if (!File.Exists(local))
        {
            return ToolResult.Text($"Local file not found: {local}", true);
        }

        if (!remote.StartsWith("/", StringComparison.Ordinal))
        {
            return ToolResult.Text("remotePath must be an absolute device path.", true);
        }

        await _controller.PushFileAsync(local, remote, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: pushed {local} to {remote}");
    }

    public async Task<ToolResult> PullFileAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var remote = RequiredString(arguments, "remotePath");
        var local = RequiredString(arguments, "localPath");
        if (!remote.StartsWith("/", StringComparison.Ordinal))
        {
            return ToolResult.Text("remotePath must be an absolute device path.", true);
        }

        await _controller.PullFileAsync(remote, local, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: pulled {remote} to {local}");
    }

    public async Task<ToolResult> AppListAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var apps = await _controller.ListAppsAsync(cancellationToken).ConfigureAwait(false);
        return apps.Count == 0
            ? ToolResult.Text("No packages found.")
            : ToolResult.Text(string.Join("\n", apps));
    }

    public async Task<ToolResult> ForceStopAppAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var package = RequiredString(arguments, "package");
        await _controller.ForceStopAppAsync(package, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: force-stopped {package}");
    }

    public async Task<ToolResult> ClearAppDataAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var package = RequiredString(arguments, "package");
        await _controller.ClearAppDataAsync(package, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: cleared data of {package}");
    }

    public async Task<ToolResult> GrantPermissionAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var package = RequiredString(arguments, "package");
        var permission = RequiredString(arguments, "permission");
        await _controller.GrantPermissionAsync(package, permission, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: granted {permission} to {package}");
    }

    public async Task<ToolResult> UninstallAppAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var package = RequiredString(arguments, "package");
        await _controller.UninstallAppAsync(package, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: uninstalled {package}");
    }

    private static readonly string[] ScrollDirections = ["up", "down", "left", "right"];

    public async Task<ToolResult> LongPressAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var x = RequiredInt(arguments, "x");
        var y = RequiredInt(arguments, "y");
        var durationMs = OptionalInt(arguments, "durationMs", 1000);

        await _controller.SwipeAsync(serial, x, y, x, y, durationMs, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: long press {x},{y} ({durationMs} ms)");
    }

    public async Task<ToolResult> DragAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var x1 = RequiredInt(arguments, "x1");
        var y1 = RequiredInt(arguments, "y1");
        var x2 = RequiredInt(arguments, "x2");
        var y2 = RequiredInt(arguments, "y2");
        var durationMs = OptionalInt(arguments, "durationMs", 800);

        await _controller
            .SwipeAsync(serial, x1, y1, x2, y2, durationMs, cancellationToken)
            .ConfigureAwait(false);
        return ToolResult.Text($"OK: drag {x1},{y1} -> {x2},{y2} ({durationMs} ms)");
    }

    public async Task<ToolResult> ScrollAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var direction = RequiredString(arguments, "direction").Trim().ToLowerInvariant();
        if (!ScrollDirections.Contains(direction, StringComparer.Ordinal))
        {
            throw new PhoneBridgeException(
                $"Unsupported direction '{direction}'. Allowed directions: {string.Join(", ", ScrollDirections)}.");
        }

        var (width, height) = await _controller.GetScreenSizeAsync(serial, cancellationToken).ConfigureAwait(false);
        var centerX = width / 2;
        var centerY = height / 2;
        var distance = Math.Min(width, height) / 3;

        var (x1, y1, x2, y2) = direction switch
        {
            "up" => (centerX, centerY + distance, centerX, centerY - distance),
            "down" => (centerX, centerY - distance, centerX, centerY + distance),
            "left" => (centerX + distance, centerY, centerX - distance, centerY),
            _ => (centerX - distance, centerY, centerX + distance, centerY)
        };

        await _controller.SwipeAsync(serial, x1, y1, x2, y2, 300, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"OK: scroll {direction}");
    }

    public async Task<ToolResult> ScreenAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var png = await _controller.CaptureScreenAsync(serial, cancellationToken).ConfigureAwait(false);
        var content = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "image",
                ["data"] = Convert.ToBase64String(png),
                ["mimeType"] = "image/png"
            },
            new JsonObject
            {
                ["type"] = "text",
                ["text"] = $"PNG {png.Length} bytes"
            }
        };

        return new ToolResult(content);
    }

    public async Task<ToolResult> UiTreeAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var contains = OptionalString(arguments, "contains");
        var xml = await _controller.GetUiTreeAsync(serial, cancellationToken).ConfigureAwait(false);
        if (contains is null)
        {
            return ToolResult.Text(xml);
        }

        var lines = UiTreeParser.Compact(xml, contains);
        return ToolResult.Text(
            lines.Count == 0
                ? $"No nodes containing '{contains}'."
                : string.Join("\n", lines));
    }

    public async Task<ToolResult> ScreenTextAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var maxNodes = OptionalInt(arguments, "maxNodes", 150);
        var xml = await _controller.GetUiTreeAsync(serial, cancellationToken).ConfigureAwait(false);
        var elements = UiTreeParser.ParseElements(xml);
        return ToolResult.Text(UiTreeParser.RenderScreen(elements, maxNodes));
    }

    public async Task<ToolResult> TapElementAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var index = RequiredInt(arguments, "index");
        var xml = await _controller.GetUiTreeAsync(serial, cancellationToken).ConfigureAwait(false);
        var element = UiTreeParser.ParseElements(xml).FirstOrDefault(e => e.Index == index);
        if (element is null)
        {
            return ToolResult.Text($"No element with index {index} on the current screen.", true);
        }

        await _controller
            .TapAsync(serial, element.CenterX, element.CenterY, cancellationToken)
            .ConfigureAwait(false);
        return ToolResult.Text($"OK: tapped #{index} at {element.CenterX},{element.CenterY}");
    }

    public async Task<ToolResult> CurrentAppAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var serial = OptionalString(arguments, "serial");
        var focus = await _controller.GetCurrentAppAsync(serial, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text($"Current app: {focus}");
    }

    private static string StateText(DeviceState state) => state switch
    {
        DeviceState.Device => "device",
        DeviceState.Offline => "offline",
        DeviceState.Unauthorized => "unauthorized",
        _ => "unknown"
    };

    private static JsonElement? GetProperty(JsonElement arguments, string name)
    {
        if (arguments.ValueKind == JsonValueKind.Object &&
            arguments.TryGetProperty(name, out var value) &&
            value.ValueKind != JsonValueKind.Null)
        {
            return value;
        }

        return null;
    }

    private static string? OptionalString(JsonElement arguments, string name)
    {
        var value = GetProperty(arguments, name);
        if (value is null)
        {
            return null;
        }

        if (value.Value.ValueKind != JsonValueKind.String)
        {
            throw new PhoneBridgeException($"Argument '{name}' must be a string.");
        }

        return value.Value.GetString();
    }

    private static string RequiredString(JsonElement arguments, string name)
    {
        return OptionalString(arguments, name)
            ?? throw new PhoneBridgeException($"Missing required argument '{name}'.");
    }

    private static int RequiredInt(JsonElement arguments, string name)
    {
        var value = GetProperty(arguments, name)
            ?? throw new PhoneBridgeException($"Missing required argument '{name}'.");

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var result))
        {
            throw new PhoneBridgeException($"Argument '{name}' must be an integer.");
        }

        return result;
    }

    private static int OptionalInt(JsonElement arguments, string name, int defaultValue)
    {
        var value = GetProperty(arguments, name);
        if (value is null)
        {
            return defaultValue;
        }

        if (value.Value.ValueKind != JsonValueKind.Number || !value.Value.TryGetInt32(out var result))
        {
            throw new PhoneBridgeException($"Argument '{name}' must be an integer.");
        }

        return result;
    }
}
