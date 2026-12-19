# PhoneBridge

[![CI](https://github.com/w00ldzhin/PhoneBridge/actions/workflows/ci.yml/badge.svg)](https://github.com/w00ldzhin/PhoneBridge/actions/workflows/ci.yml)

[English](README.md) | [Русский](README.ru.md)

PhoneBridge drives Android over ADB: connect over USB or Wi-Fi, then tap, swipe,
type, screenshot, and read the UI tree. The server speaks MCP, so any agent can
operate the phone, including wireless pairing.

Wireless pairing uses a QR code like the phone's own settings, with IP plus a
six-digit code as the fallback.

## Layout

- `PhoneBridge.Core` - adb, mDNS, pairing, parsers.
- `PhoneBridge.MCPServer` - MCP server over stdio, 30 tools.

## Build and tests

```
dotnet build PhoneBridge.slnx
```

## Tools

`phone_devices`, `phone_device_info`, `phone_pair_qr`, `phone_pair_code`,
`phone_tap`, `phone_swipe`, `phone_long_press`, `phone_drag`, `phone_scroll`,
`phone_tap_text`, `phone_wait_for`, `phone_text`, `phone_text_unicode`,
`phone_key`, `phone_open_app`, `phone_screen`, `phone_screen_record`,
`phone_install_apk`, `phone_push_file`, `phone_pull_file`, `phone_logcat`,
`phone_app_list`, `phone_app_force_stop`, `phone_app_clear_data`,
`phone_grant_permission`, `phone_app_uninstall`, `phone_ui_tree`,
`phone_screen_text`, `phone_tap_element`, `phone_current_app`.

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

One artifact: the MCP server. Builds are self-contained for win-x64, so .NET is
not needed on the target machine:

```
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
- Vision-free operation: `phone_screen_text` returns a compact numbered text
  summary of the screen and `phone_tap_element` taps by that index, so agents
  that cannot receive images can still drive the phone. Games and
  custom-rendered UIs expose almost no accessibility nodes, so they stay
  invisible in text mode.
- PowerShell 5.1: set the console to UTF-8 before piping JSON into the server's
  stdin, or Cyrillic in tool arguments turns to garbage.