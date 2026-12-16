# PhoneBridge

MCP-сервер и WPF-клиент для управления Android-устройствами через ADB:
беспроводное сопряжение (QR или код), тапы, свайпы, ввод текста, скриншоты,
UI-дерево, запуск приложений.

## Состав

- `PhoneBridge.Core` — ADB, mDNS-обнаружение, сопряжение, парсеры.
- `PhoneBridge.MCPServer` — MCP-сервер (stdio), 17 инструментов.
- `PhoneBridge.Desktop` — WPF-клиент: список устройств, живое превью экрана,
  сопряжение, отправка текста.

## Сборка и тесты

```
dotnet build PhoneBridge.slnx
dotnet test PhoneBridge.Tests/PhoneBridge.Tests.csproj
```

Тестовый проект намеренно исключён из Git — он для разработки, не для релиза.

## Инструменты MCP

`phone_devices`, `phone_device_info`, `phone_pair_qr`, `phone_pair_code`,
`phone_tap`, `phone_swipe`, `phone_long_press`, `phone_drag`, `phone_scroll`,
`phone_tap_text`, `phone_wait_for`, `phone_text`, `phone_text_unicode`,
`phone_key`, `phone_open_app`, `phone_screen`, `phone_ui_tree`.

## Установка для агентов

Инструкция для агента, который ставит сервер сам, лежит в `AGENT_README.md` —
этот файл кладётся в корень релизного архива. Пользователю достаточно передать
архив своему агенту.

## Релиз

Три артефакта: Desktop-only, MCP-only и полный (Desktop + MCP). Self-contained
сборки win-x64:

```
dotnet publish PhoneBridge.Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o <folder>\desktop
dotnet publish PhoneBridge.MCPServer -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o <folder>\mcp
```

## Примечания

- `phone_key` принимает только whitelist: HOME, BACK, ENTER, APP_SWITCH.
- `phone_text_unicode` принимает только ASCII: Android `input text` не умеет
  вводить не-ASCII символы (NPE в `InputShellCommand.sendText`), инструмент
  возвращает понятную ошибку вместо непонятного падения Android.
- `phone_ui_tree` поддерживает параметр `contains` — компактный вывод вместо
  полного XML (экономия токенов).
- Для стабильной локальной сети держите VPN выключенным на телефоне: mDNS
  работает в одной Wi-Fi сети.
- В PowerShell 5.1 выставляйте `[Console]::OutputEncoding` и `$OutputEncoding`
  в UTF8, иначе кириллица в аргументах инструментов портится.