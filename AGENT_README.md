# PhoneBridge MCP Server - agent install guide

This archive contains a self-contained PhoneBridge MCP server for Windows x64.
It lets any MCP client control Android devices over ADB: wireless pairing,
taps, swipes, text, screenshots, UI tree, app launching.

No .NET installation required. ADB must be on PATH (or set `PHONEBRIDGE_ADB_PATH`).

## Install (do this if you are an agent)

1. Unpack this archive to a folder, for example `C:\Tools\phonebridge-mcp`.
2. Register `PhoneBridge.MCPServer.exe` from that folder as a stdio MCP server
   in your client:

   - Generic MCP config (`mcpServers` JSON):
     ```json
     {
       "mcpServers": {
         "phonebridge": {
           "command": "C:\\Tools\\phonebridge-mcp\\PhoneBridge.MCPServer.exe"
         }
       }
     }
     ```
   - OpenCode (`~/.config/opencode/opencode.json`, section `mcp.servers`):
     `"phonebridge": { "type": "local", "command": ["C:\\Tools\\phonebridge-mcp\\PhoneBridge.MCPServer.exe"] }`
   - Codex (`~/.codex/config.toml`):
     `[mcp_servers.phonebridge] command = 'C:\Tools\phonebridge-mcp\PhoneBridge.MCPServer.exe'`
   - Claude Code:
     `claude mcp add -s user phonebridge -- C:\Tools\phonebridge-mcp\PhoneBridge.MCPServer.exe`
   - Pi:
     `pi mcp add phonebridge -- C:\Tools\phonebridge-mcp\PhoneBridge.MCPServer.exe`

3. Restart the client and verify: call `phone_devices`. An empty list is fine -
   it means the server runs but no phone is connected yet.

## Pairing a phone

- `phone_pair_qr` shows a QR code on this PC; scan it from
  Settings → Developer options → Wireless debugging → Pair device with QR code.
- Fallback: `phone_pair_code` with ip, port and the 6-digit code from the phone.
- Keep VPN disabled on the phone: mDNS discovery works on the local Wi-Fi only.

## Tools

`phone_devices`, `phone_device_info`, `phone_pair_qr`, `phone_pair_code`,
`phone_tap`, `phone_swipe`, `phone_long_press`, `phone_drag`, `phone_scroll`,
`phone_tap_text`, `phone_wait_for`, `phone_text`, `phone_text_unicode`,
`phone_key`, `phone_open_app`, `phone_screen`, `phone_screen_record`,
`phone_ui_tree`, `phone_screen_text`, `phone_tap_element`, `phone_current_app`,
`phone_install_apk`, `phone_push_file`, `phone_pull_file`, `phone_logcat`,
`phone_app_list`, `phone_app_force_stop`, `phone_app_clear_data`,
`phone_grant_permission`, `phone_app_uninstall`.

Notes: `phone_key` accepts HOME, BACK, ENTER, APP_SWITCH. `phone_text_unicode`
accepts ASCII only (Android cannot inject other characters). `phone_ui_tree`
supports a `contains` filter for compact output.

## Blind mode (no screenshots)

If your model cannot receive images, do not call `phone_screen`. Drive the
phone from text alone:

1. `phone_screen_text` - compact numbered list of visible interactive
   elements: index, class, label, bounds, flags (`clickable`, `scrollable`,
   `checked=...`, `disabled`).
2. Act on it: `phone_tap_element` with that index, or `phone_tap` with
   coordinates taken from `bounds`, `phone_swipe` / `phone_scroll` for
   scrolling.
3. Call `phone_screen_text` again to read the new screen; `phone_current_app`
   shows which app is in front.

Limitation: games and custom-rendered UIs expose almost no accessibility
nodes, so they stay invisible in text mode.