using System.Text.Json;
using System.Text.Json.Nodes;
using PhoneBridge.Core;

namespace PhoneBridge.MCPServer;

public sealed class McpProtocol
{
    public const string ProtocolVersion = "2024-11-05";

    private const string ServerName = "phonebridge";
    private const string ServerVersion = "1.0.0";

    private readonly PhoneTools _tools;

    public McpProtocol(PhoneTools tools)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
    }

    public async Task<string?> HandleLineAsync(
        string line,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            return ErrorResponse(null, -32700, "Parse error");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ErrorResponse(null, -32600, "Invalid Request");
            }

            var hasId = root.TryGetProperty("id", out var id);
            if (!root.TryGetProperty("method", out var methodElement) ||
                methodElement.ValueKind != JsonValueKind.String)
            {
                return hasId ? ErrorResponse(id, -32600, "Invalid Request") : null;
            }

            if (!hasId)
            {
                return null;
            }

            var method = methodElement.GetString()!;
            return method switch
            {
                "initialize" => ResultResponse(id, BuildInitialize()),
                "notifications/initialized" => null,
                "ping" => ResultResponse(id, new JsonObject()),
                "tools/list" => ResultResponse(id, BuildToolList()),
                "tools/call" => await HandleToolCallAsync(id, root, cancellationToken)
                    .ConfigureAwait(false),
                _ => ErrorResponse(id, -32601, $"Method not found: {method}")
            };
        }
    }

    private async Task<string> HandleToolCallAsync(
        JsonElement id,
        JsonElement root,
        CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("params", out var parameters) ||
            parameters.ValueKind != JsonValueKind.Object)
        {
            return ErrorResponse(id, -32602, "Invalid params: object expected.");
        }

        if (!parameters.TryGetProperty("name", out var nameElement) ||
            nameElement.ValueKind != JsonValueKind.String)
        {
            return ErrorResponse(id, -32602, "Invalid params: tool name is required.");
        }

        var name = nameElement.GetString()!;
        var arguments = parameters.TryGetProperty("arguments", out var argumentsElement) &&
                        argumentsElement.ValueKind == JsonValueKind.Object
            ? argumentsElement
            : default;

        try
        {
            var result = name switch
            {
                "phone_devices" => await _tools.DevicesAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_device_info" => await _tools.DeviceInfoAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_pair_qr" => await _tools.PairQrAsync(cancellationToken)
                    .ConfigureAwait(false),
                "phone_pair_code" => await _tools.PairCodeAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_tap" => await _tools.TapAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_swipe" => await _tools.SwipeAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_text" => await _tools.TextAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_key" => await _tools.KeyAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_install_apk" => await _tools.InstallAppAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_push_file" => await _tools.PushFileAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_pull_file" => await _tools.PullFileAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_app_list" => await _tools.AppListAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_app_force_stop" => await _tools.ForceStopAppAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_app_clear_data" => await _tools.ClearAppDataAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_grant_permission" => await _tools.GrantPermissionAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_app_uninstall" => await _tools.UninstallAppAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_logcat" => await _tools.LogcatAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_screen_record" => await _tools.RecordScreenAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_open_app" => await _tools.OpenAppAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_long_press" => await _tools.LongPressAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_drag" => await _tools.DragAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_scroll" => await _tools.ScrollAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_tap_text" => await _tools.TapTextAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_wait_for" => await _tools.WaitForTextAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_text_unicode" => await _tools.TextUnicodeAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_screen" => await _tools.ScreenAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_ui_tree" => await _tools.UiTreeAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_screen_text" => await _tools.ScreenTextAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_tap_element" => await _tools.TapElementAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                "phone_current_app" => await _tools.CurrentAppAsync(arguments, cancellationToken)
                    .ConfigureAwait(false),
                _ => throw new PhoneBridgeException($"Unknown tool: {name}")
            };

            return ResultResponse(id, result.ToJson());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return ResultResponse(id, ToolResult.Text(exception.Message, true).ToJson());
        }
    }

    private static JsonObject BuildInitialize()
    {
        return new JsonObject
        {
            ["protocolVersion"] = ProtocolVersion,
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject()
            },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = ServerName,
                ["version"] = ServerVersion
            }
        };
    }

    private static JsonObject BuildToolList()
    {
        var tools = new JsonArray
        {
            CreateTool(
                "phone_device_info",
                "Show device model, brand, Android version, battery level, and IP address.",
                new JsonObject
                {
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                }),
            CreateTool(
                "phone_devices",
                "List Android devices connected via adb.",
                new JsonObject()),
            CreateTool(
                "phone_pair_qr",
                "Create and display a QR code to pair an Android device over wireless debugging.",
                new JsonObject()),
            CreateTool(
                "phone_pair_code",
                "Pair an Android device using its wireless debugging IP, port, and six-digit code.",
                new JsonObject
                {
                    ["ip"] = StringProperty("Device IP address."),
                    ["port"] = IntegerProperty("Wireless debugging pairing port."),
                    ["code"] = StringProperty("Six-digit pairing code.")
                },
                "ip",
                "port",
                "code"),
            CreateTool(
                "phone_tap",
                "Tap the screen at the given device pixel coordinates.",
                new JsonObject
                {
                    ["x"] = IntegerProperty("X coordinate in device pixels."),
                    ["y"] = IntegerProperty("Y coordinate in device pixels."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "x",
                "y"),
            CreateTool(
                "phone_swipe",
                "Swipe across the screen from one point to another.",
                new JsonObject
                {
                    ["x1"] = IntegerProperty("Start X coordinate."),
                    ["y1"] = IntegerProperty("Start Y coordinate."),
                    ["x2"] = IntegerProperty("End X coordinate."),
                    ["y2"] = IntegerProperty("End Y coordinate."),
                    ["durationMs"] = IntegerProperty("Swipe duration in milliseconds. Default 300."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "x1",
                "y1",
                "x2",
                "y2"),
            CreateTool(
                "phone_text",
                "Type text into the focused input field.",
                new JsonObject
                {
                    ["text"] = StringProperty("Text to type."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "text"),
            CreateTool(
                "phone_text_unicode",
                "Type ASCII text into the focused input field. Non-ASCII characters are rejected: Android input text cannot inject them.",
                new JsonObject
                {
                    ["text"] = StringProperty("Text to type."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "text"),
            CreateTool(
                "phone_app_list",
                "List installed package names on the device.",
                new JsonObject
                {
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                }),
            CreateTool(
                "phone_app_force_stop",
                "Force-stop an installed app (adb shell am force-stop).",
                new JsonObject
                {
                    ["package"] = StringProperty("Package name, e.g. com.android.contacts."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "package"),
            CreateTool(
                "phone_app_clear_data",
                "Clear an app's data and cache (adb shell pm clear).",
                new JsonObject
                {
                    ["package"] = StringProperty("Package name to reset."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "package"),
            CreateTool(
                "phone_grant_permission",
                "Grant a runtime permission to an app (adb shell pm grant).",
                new JsonObject
                {
                    ["package"] = StringProperty("Package name."),
                    ["permission"] = StringProperty("Permission name, e.g. android.permission.CAMERA."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "package",
                "permission"),
            CreateTool(
                "phone_app_uninstall",
                "Uninstall an app (adb shell pm uninstall).",
                new JsonObject
                {
                    ["package"] = StringProperty("Package name to remove."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "package"),
            CreateTool(
                "phone_key",
                "Send a whitelisted key event: HOME, BACK, ENTER, or APP_SWITCH.",
                new JsonObject
                {
                    ["key"] = StringProperty("Key event name. One of: HOME, BACK, ENTER, APP_SWITCH."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "key"),
            CreateTool(
                "phone_install_apk",
                "Install an APK on the device (adb install -r).",
                new JsonObject
                {
                    ["path"] = StringProperty("Local path to the .apk file."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "path"),
            CreateTool(
                "phone_push_file",
                "Push a local file to an absolute path on the device (adb push).",
                new JsonObject
                {
                    ["localPath"] = StringProperty("Local file to send."),
                    ["remotePath"] = StringProperty("Absolute destination path on the device."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "localPath",
                "remotePath"),
            CreateTool(
                "phone_pull_file",
                "Pull a file from an absolute device path to a local file (adb pull).",
                new JsonObject
                {
                    ["remotePath"] = StringProperty("Absolute source path on the device."),
                    ["localPath"] = StringProperty("Local destination file."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "remotePath",
                "localPath"),
            CreateTool(
                "phone_logcat",
                "Dump the last N lines of the device logcat.",
                new JsonObject
                {
                    ["lines"] = IntegerProperty("Number of recent lines to dump. Default 200, max 5000."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                }),
            CreateTool(
                "phone_screen_record",
                "Record the device screen for a few seconds and save the mp4 to a local temp file.",
                new JsonObject
                {
                    ["seconds"] = IntegerProperty("Recording length in seconds. Default 10, max 180."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                }),
            CreateTool(
                "phone_open_app",
                "Launch an installed app by package ID or by a partial package name.",
                new JsonObject
                {
                    ["app"] = StringProperty("Package ID (e.g. com.android.contacts) or partial package name."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "app"),
            CreateTool(
                "phone_long_press",
                "Press and hold at the given coordinates for a duration, like a long tap.",
                new JsonObject
                {
                    ["x"] = IntegerProperty("X coordinate in device pixels."),
                    ["y"] = IntegerProperty("Y coordinate in device pixels."),
                    ["durationMs"] = IntegerProperty("Hold duration in milliseconds. Default 1000."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "x",
                "y"),
            CreateTool(
                "phone_drag",
                "Drag from one point to another with a slow, deliberate gesture.",
                new JsonObject
                {
                    ["x1"] = IntegerProperty("Start X coordinate."),
                    ["y1"] = IntegerProperty("Start Y coordinate."),
                    ["x2"] = IntegerProperty("End X coordinate."),
                    ["y2"] = IntegerProperty("End Y coordinate."),
                    ["durationMs"] = IntegerProperty("Drag duration in milliseconds. Default 800."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "x1",
                "y1",
                "x2",
                "y2"),
            CreateTool(
                "phone_scroll",
                "Scroll the screen in the given direction: up, down, left, or right.",
                new JsonObject
                {
                    ["direction"] = StringProperty("Scroll direction: up, down, left, or right."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "direction"),
            CreateTool(
                "phone_tap_text",
                "Tap the center of the first element whose text or content description matches exactly.",
                new JsonObject
                {
                    ["text"] = StringProperty("Exact element text or content description to tap."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "text"),
            CreateTool(
                "phone_wait_for",
                "Wait until an element with the given text or content description appears in the UI tree.",
                new JsonObject
                {
                    ["text"] = StringProperty("Exact element text or content description to wait for."),
                    ["timeoutMs"] = IntegerProperty("Maximum time to wait in milliseconds. Default 10000."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "text"),
            CreateTool(
                "phone_screen",
                "Capture the current screen as a PNG image.",
                new JsonObject
                {
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                }),
            CreateTool(
                "phone_ui_tree",
                "Dump the current uiautomator hierarchy as XML, or compact matching lines with the contains filter.",
                new JsonObject
                {
                    ["contains"] = StringProperty("Optional case-insensitive substring filter; when set, only matching nodes are returned as compact lines."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                }),
            CreateTool(
                "phone_screen_text",
                "Return a compact numbered text summary of the current screen for agents without vision. Every visible interactive element gets an index, class, label, bounds, and state flags. Use the index with phone_tap_element.",
                new JsonObject
                {
                    ["maxNodes"] = IntegerProperty("Maximum number of elements to list. Default 150."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                }),
            CreateTool(
                "phone_tap_element",
                "Tap the element with the given index from a previous phone_screen_text call.",
                new JsonObject
                {
                    ["index"] = IntegerProperty("Element index as printed by phone_screen_text."),
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                },
                "index"),
            CreateTool(
                "phone_current_app",
                "Show the package and activity of the app currently in the foreground (dumpsys).",
                new JsonObject
                {
                    ["serial"] = StringProperty("Device serial. Optional when exactly one device is connected.")
                })
        };

        return new JsonObject { ["tools"] = tools };
    }

    private static JsonObject CreateTool(
        string name,
        string description,
        JsonObject properties,
        params string[] required)
    {
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties
        };

        if (required.Length > 0)
        {
            var requiredArray = new JsonArray();
            foreach (var propertyName in required)
            {
                requiredArray.Add(propertyName);
            }

            schema["required"] = requiredArray;
        }

        return new JsonObject
        {
            ["name"] = name,
            ["description"] = description,
            ["inputSchema"] = schema
        };
    }

    private static JsonObject IntegerProperty(string description)
    {
        return new JsonObject
        {
            ["type"] = "integer",
            ["description"] = description
        };
    }

    private static JsonObject StringProperty(string description)
    {
        return new JsonObject
        {
            ["type"] = "string",
            ["description"] = description
        };
    }

    private static string ResultResponse(JsonElement id, JsonNode result)
    {
        var response = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = JsonNode.Parse(id.GetRawText()),
            ["result"] = result
        };

        return response.ToJsonString();
    }

    private static string ErrorResponse(JsonElement? id, int code, string message)
    {
        var response = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id is null ? null : JsonNode.Parse(id.Value.GetRawText()),
            ["error"] = new JsonObject
            {
                ["code"] = code,
                ["message"] = message
            }
        };

        return response.ToJsonString();
    }
}
