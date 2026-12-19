# PhoneBridge

[![CI](https://github.com/w00ldzhin/PhoneBridge/actions/workflows/ci.yml/badge.svg)](https://github.com/w00ldzhin/PhoneBridge/actions/workflows/ci.yml)

[English](README.md) | [Русский](README.ru.md)

PhoneBridge управляет Android по ADB: подключается по USB или Wi-Fi, тапает,
свайпает, печатает текст, снимает скриншоты и читает дерево интерфейса. Сервер
говорит по MCP, поэтому телефон может водить любой агент, включая сопряжение.

Беспроводное сопряжение происходит по QR-коду, как в настройках телефона, и
через IP с шестизначным кодом как запасной путь.

## Состав

- `PhoneBridge.Core` - adb, mDNS, сопряжение, парсеры.
- `PhoneBridge.MCPServer` - MCP-сервер поверх stdio, 30 инструментов.

## Сборка и тесты

```
dotnet build PhoneBridge.slnx
```

## Инструменты

`phone_devices`, `phone_device_info`, `phone_pair_qr`, `phone_pair_code`,
`phone_tap`, `phone_swipe`, `phone_long_press`, `phone_drag`, `phone_scroll`,
`phone_tap_text`, `phone_wait_for`, `phone_text`, `phone_text_unicode`,
`phone_key`, `phone_open_app`, `phone_screen`, `phone_screen_record`,
`phone_install_apk`, `phone_push_file`, `phone_pull_file`, `phone_logcat`,
`phone_app_list`, `phone_app_force_stop`, `phone_app_clear_data`,
`phone_grant_permission`, `phone_app_uninstall`, `phone_ui_tree`,
`phone_screen_text`, `phone_tap_element`, `phone_current_app`.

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

Один артефакт: MCP-сервер. Сборки self-contained под win-x64, .NET на целевой
машине не нужен:

```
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
- Работа без скриншотов: `phone_screen_text` отдаёт компактную нумерованную
  текстовую сводку экрана, а `phone_tap_element` тапает по этому индексу, -
  агенту без поддержки картинок телефон тоже подконтролен. Игры и UI с
  собственной отрисовкой почти не отдают accessibility-узлов, поэтому в
  текстовом режиме они невидимы.
- PowerShell 5.1: перед отправкой JSON в stdin сервера выставь кодировку UTF-8,
  иначе кириллица в аргументах инструментов испортится.