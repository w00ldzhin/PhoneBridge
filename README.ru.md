# PhoneBridge

[English](README.md) | [Русский](README.ru.md)

PhoneBridge управляет Android по ADB: подключается по USB или Wi-Fi, тапает,
свайпает, печатает текст, снимает скриншоты и читает дерево интерфейса. Сервер
говорит по MCP, поэтому телефон может водить любой агент; десктопный клиент
зеркалит экран и делает сопряжение.

Беспроводное сопряжение происходит по QR-коду, как в настройках телефона, и
через IP с шестизначным кодом как запасной путь.

## Состав

- `PhoneBridge.Core` - adb, mDNS, сопряжение, парсеры.
- `PhoneBridge.MCPServer` - MCP-сервер поверх stdio, 17 инструментов.
- `PhoneBridge.Desktop` - WPF-клиент: список устройств, живое зеркало экрана,
  сопряжение, отправка текста.

## Сборка и тесты

```
dotnet build PhoneBridge.slnx
```

Тестовый проект намеренно не лежит в Git; запускай его локально из дерева исходников.

## Инструменты

`phone_devices`, `phone_device_info`, `phone_pair_qr`, `phone_pair_code`,
`phone_tap`, `phone_swipe`, `phone_long_press`, `phone_drag`, `phone_scroll`,
`phone_tap_text`, `phone_wait_for`, `phone_text`, `phone_text_unicode`,
`phone_key`, `phone_open_app`, `phone_screen`, `phone_ui_tree`.

## Для агентов

`AGENT_README.md` кладётся в корень релизного архива. Пользователь даёт архив
своему агенту, и агент сам регистрирует сервер в своём клиенте; пошаговые
инструкции для каждого клиента лежат там же.

Базовая конфигурация stdio:

```json
{
  "mcpServers": {
    "phonebridge": {
      "command": "C:\\Tools\\phonebridge-mcp\\PhoneBridge.MCPServer.exe"
    }
  }
}
```

## Релиз

Три артефакта: только десктоп, только MCP и полный. Сборки self-contained под
win-x64, .NET на целевой машине не нужен:

```
dotnet publish PhoneBridge.Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o <folder>\desktop
dotnet publish PhoneBridge.MCPServer -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o <folder>\mcp
```

## Проблемы

- VPN. mDNS слышит телефон только в одной Wi-Fi сети. Телефон на VPN выключи.
- Кириллица. `input text` в Android кидает NPE на не-ASCII символах, поэтому
  `phone_text_unicode` отдаёт понятную ошибку. Это ограничение ОС, проверено на
  Android 16, а не баг сервера.
- `phone_key` знает четыре клавиши: HOME, BACK, ENTER, APP_SWITCH. Остальное
  не пускать.
- `phone_ui_tree` без фильтра отдаёт весь XML, и агент съедает десятки тысяч
  токенов. С параметром `contains` придёт компактный список подходящих узлов.
- PowerShell 5.1: перед отправкой JSON в stdin сервера выставь кодировку UTF-8,
  иначе кириллица в аргументах инструментов испортится.