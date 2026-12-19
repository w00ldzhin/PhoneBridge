# Журнал изменений

## Не опубликовано

- Новые инструменты: `phone_push_file`, `phone_pull_file`, `phone_app_list`,
  `phone_app_force_stop`, `phone_app_clear_data`, `phone_grant_permission`,
  `phone_app_uninstall`. Пакеты и разрешения валидируются от shell-метасимволов.
- Blind-режим без скриншотов: `phone_screen_text` (компактная нумерованная
  текстовая сводка экрана: индекс, класс, подпись, bounds, флаги),
  `phone_tap_element` (тап по индексу из сводки), `phone_current_app`
  (приложение на переднем плане). Для моделей без поддержки изображений.

## 1.0.0

- Удалён десктопный клиент `PhoneBridge.Desktop`: PhoneBridge теперь только
  MCP-сервер; релиз - один self-contained артефакт MCP.
- Новые MCP-инструменты: `phone_install_apk`, `phone_logcat`,
  `phone_screen_record`.
- Рефакторинг: `ScanWifiDevicesAsync` использует внедрённый runner (учитывает
  `PHONEBRIDGE_ADB_PATH`); удалён мёртвый `PairWirelessAsync`; `ExpireQrServerAsync`
  отменяется вместе с временем жизни QR-сессии.

## 0.2.0

- Новые MCP-инструменты: `phone_pair_qr`, `phone_pair_code`, `phone_key`,
  `phone_open_app`, `phone_long_press`, `phone_drag`, `phone_scroll`,
  `phone_tap_text`, `phone_wait_for`, `phone_device_info`,
  `phone_text_unicode`.
- Исправлен `phone_pair_code`: после успешного `adb pair` подключение идёт на
  `_adb-tls-connect`-порт, найденный в выводе `adb mdns services` (раньше
  соединялись с pairing-портом и получали ложный «Pairing failed»).
- `phone_pair_qr`: mDNS-слушатель переживает неудачную попытку сопряжения и
  освобождается только при успехе, таймауте или остановке сервера; connect-порт
  определяется по актуальному выводу `adb mdns services` после pairing.
- `phone_text_unicode` возвращает понятную ошибку для не-ASCII текста: это
  ограничение платформы Android, а не баг сервера.
- `phone_ui_tree`: опциональный параметр `contains` — компактный вывод только
  подходящих узлов вместо полного XML (экономия токенов для агентов).
- Портативные self-contained сборки win-x64 и README с инструкциями для
  OpenCode, Codex, Claude Code и Pi.

## 0.1.0

- Базовый набор: `phone_devices`, `phone_tap`, `phone_swipe`, `phone_text`,
  `phone_screen`, `phone_ui_tree`.