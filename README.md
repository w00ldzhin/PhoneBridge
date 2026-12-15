# PhoneBridge MCP Server

MCP-сервер (stdio) для управления Android-устройствами через ADB: сопряжение
по Wi-Fi (QR или код), ввод, свайпы, скриншоты, UI-дерево и запуск приложений.
Работает с любым агентом, говорящим на MCP: OpenCode, Codex, Claude Code, Pi и
другими.

## Сборка и установка

```
dotnet build PhoneBridge.slnx
dotnet test PhoneBridge.Tests/PhoneBridge.Tests.csproj
dotnet publish PhoneBridge.MCPServer -c Release -o C:\Users\User\.local\bin\phonebridge-mcp
```

Публикуемый исполняемый файл:
`C:\Users\User\.local\bin\phonebridge-mcp\PhoneBridge.MCPServer.exe`.
Все клиенты ниже указывают именно на него; после пересборки путь не меняется.

## Инструменты (17)

`phone_devices`, `phone_device_info`, `phone_pair_qr`, `phone_pair_code`,
`phone_tap`, `phone_swipe`, `phone_long_press`, `phone_drag`, `phone_scroll`,
`phone_tap_text`, `phone_wait_for`, `phone_text`, `phone_text_unicode`,
`phone_key`, `phone_open_app`, `phone_screen`, `phone_ui_tree`.

## Регистрация у агентов

### OpenCode

В `~/.config/opencode/opencode.json` в секции `mcp.servers`:

```json
"phonebridge": {
  "type": "local",
  "command": ["C:\\Users\\User\\.local\\bin\\phonebridge-mcp\\PhoneBridge.MCPServer.exe"]
}
```

### Codex

В `~/.codex/config.toml`:

```toml
[mcp_servers.phonebridge]
command = 'C:\Users\User\.local\bin\phonebridge-mcp\PhoneBridge.MCPServer.exe'
```

### Claude Code

```
claude mcp add -s user phonebridge -- C:\Users\User\.local\bin\phonebridge-mcp\PhoneBridge.MCPServer.exe
```

### Pi

```
pi mcp add phonebridge -- C:\Users\User\.local\bin\phonebridge-mcp\PhoneBridge.MCPServer.exe
```

### Портативный архив (установка на другом компьютере)

`PhoneBridge-MCP.zip` содержит self-contained сервер (не требует установленного
.NET) и этот README. Код проекта менять не нужно.

Инструкция для агента, который устанавливает сервер:

1. Распакуйте архив в удобную папку, например `C:\Tools\phonebridge-mcp`.
2. Зарегистрируйте сервер в своём MCP-клиенте командами выше, подставив путь к
   `PhoneBridge.MCPServer.exe` из распакованной папки.
3. Проверьте связь вызовом `phone_devices`.

Требования: Windows 10/11 x64; ADB в PATH или переменная окружения
`PHONEBRIDGE_ADB_PATH`.

## Примечания

- Сервер читает stdin/stdout как UTF-8; в PowerShell перед вызовом выставляйте
  `[Console]::OutputEncoding` и `$OutputEncoding` в UTF8, иначе кириллица
  в аргументах инструментов портится.
- `phone_key` принимает только whitelist: HOME, BACK, ENTER, APP_SWITCH.
- `phone_text_unicode` принимает только ASCII: Android `input text` не умеет
  вводить не-ASCII символы (NPE в `InputShellCommand.sendText`), инструмент
  возвращает понятную ошибку вместо непонятного падения Android.
- Для стабильной локальной сети держите VPN выключенным на телефоне: ADB
  обнаруживает устройство по mDNS в одной Wi-Fi сети.