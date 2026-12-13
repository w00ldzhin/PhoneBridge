using System.Text.Json;
using System.Text.Json.Nodes;
using PhoneBridge.Core;

namespace PhoneBridge.MCPServer;

public sealed class PhoneTools
{
    private readonly IDeviceController _controller;

    public PhoneTools(IDeviceController controller)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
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
        var xml = await _controller.GetUiTreeAsync(serial, cancellationToken).ConfigureAwait(false);
        return ToolResult.Text(xml);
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
