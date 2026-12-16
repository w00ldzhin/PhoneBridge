# PhoneBridge

[English](README.md) | [Русский](README.ru.md)

PhoneBridge drives Android over ADB: connect over USB or Wi-Fi, then tap, swipe,
type, screenshot, and read the UI tree. The server speaks MCP, so any agent can
operate the phone; the desktop client mirrors the screen and handles pairing.

Wireless pairing uses a QR code like the phone's own settings, with IP plus a
six-digit code as the fallback.

## Layout

- `PhoneBridge.Core` - adb, mDNS, pairing, parsers.
- `PhoneBridge.MCPServer` - MCP server over stdio, 17 tools.
- `PhoneBridge.Desktop` - WPF client: device list, live screen mirror, pairing,
  text sending.

## Build and tests

```
dotnet build PhoneBridge.slnx
```

The test project lives outside Git on purpose; run it locally from the source tree.

## Tools

`phone_devices`, `phone_device_info`, `phone_pair_qr`, `phone_pair_code`,
`phone_tap`, `phone_swipe`, `phone_long_press`, `phone_drag`, `phone_scroll`,
`phone_tap_text`, `phone_wait_for`, `phone_text`, `phone_text_unicode`,
`phone_key`, `phone_open_app`, `phone_screen`, `phone_ui_tree`.

## For agents

`AGENT_README.md` goes into the root of the release archive. The user hands the
archive to their own agent, and the agent registers the server in its client;
step-by-step instructions for each client live in that file.

Basic stdio configuration:

```json
{
  "mcpServers": {
    "phonebridge": {
      "command": "C:\\Tools\\phonebridge-mcp\\PhoneBridge.MCPServer.exe"
    }
  }
}
```

## Release

Three artifacts: desktop only, MCP only, and the full bundle. Builds are
self-contained for win-x64, so .NET is not needed on the target machine:

```
dotnet publish PhoneBridge.Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o <folder>\desktop
dotnet publish PhoneBridge.MCPServer -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o <folder>\mcp
```

## Known issues

- VPN. mDNS only hears the phone on one Wi-Fi network. Turn the VPN off on the
  phone.
- Non-ASCII input. Android `input text` throws an NPE on characters outside
  ASCII, so `phone_text_unicode` returns a clear error instead. OS limitation,
  verified on Android 16.
- `phone_key` accepts four keys: HOME, BACK, ENTER, APP_SWITCH.
- `phone_ui_tree` without a filter returns the whole XML and burns tens of
  thousands of tokens. The `contains` parameter returns compact matching lines.
- PowerShell 5.1: set the console to UTF-8 before piping JSON into the server's
  stdin, or Cyrillic in tool arguments turns to garbage.