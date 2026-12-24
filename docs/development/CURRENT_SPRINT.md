# Текущий спринт — Sprint 09 (завершён)

Версия: **5.0.0**. Отчёт — в `SESSION_HANDOFF.md`.

## Задачи

| # | Задача | Статус |
|---|---|---|
| 1 | Плагины: `IPlugin`, `PluginContext`, `PluginHost` — загрузка .dll из каталога, регистрация команд в `CommandRegistry`, ошибка плагина не ломает остальные (`KengaCAD.Core/Plugins.cs`) | ✅ |
| 2 | SDK: `KengaCadSdk` (Version 5.0.0, PluginApiVersion 1), публичные контракты ядра, пример плагина `tools/ExamplePlugin` (команда `HELLO`) | ✅ |
| 3 | Python API: `ScriptSession` (документ + история + `CommandProcessor`), `PythonApiGenerator` → модуль `kengacad.py`, консольный раннер `tools/KengaScript` (JSON-протокол, `--plugins`, сохранение документа между вызовами) | ✅ |
| 4 | Корпоративная лицензия: `LicenseValidator`/`LicenseGenerator`/`LicenseService` — ECDSA P-256 (ES256), base64url, срок действия, редакции Community/Professional/Enterprise, offline-активация (`KengaCAD.Core/Licensing.cs`) | ✅ |
| 5 | Тесты: `PluginHostTests` (9), `LicensingTests` (10), `PythonApiTests` (9) — всего 28 новых, ядро 654 | ✅ |
| 6 | Smoke KengaScript вживую: `--script -` + `--plugins` — команды плагина и черчения работают, JSON camelCase | ✅ |
| 7 | Документация: версия 5.0.0 (csproj, заголовок окна, AGENTS), ROADMAP, MASTER_ROADMAP, CURRENT_STATE, FEATURE_MATRIX, NEXT_TASK | ✅ |

## Итог

- **Плагины**: `PluginHost.LoadFromDirectory` / `LoadAssembly` / `Register`;
  несовместимая версия API отклоняется; исключение в `Initialize` фиксируется
  в `PluginInfo.Error`, остальные плагины продолжают загружаться.
- **Python API**: `KengaCAD` в Python вызывает `KengaScript --script -`;
  документ переносится между вызовами через JSON; методы `line`, `circle`,
  `rect`, `polyline`, `arc`, `move_all`, `copy_all`, `export_json`,
  `entity_count`.
- **Лицензия**: ключ = base64url(payload JSON) + "." + base64url(ES256);
  приватный ключ у вендора, публичный в приложении; без сети.
- **Проверки**: ядро 654/654, UI 102/102, 4 smoke exit=0,
  exe Responding=True.

## Что осталось долгом

- Плагины и лицензия — только в ядре/KengaScript; в WPF-окне нет загрузки
  плагинов и диалога активации лицензии.
- Solid B-Rep/OCCT нет (только полигональный B-Rep).
- Сборки и CAM-параметры — в ядре, без диалогов в UI.
- PEDIT — только JOIN; ARRAY — только прямоугольный.
- Реальный YRC1000 не проверялся.
- Нативный DWG — только через внешний ODA/FreeCAD.

## Следующий спринт

Этапы MASTER_ROADMAP 0–9 закрыты (2.6.0 → 5.0.0).
«Ещё 10%» (Sprint 10): Ellipse/Spline/Hatch ✅, блоки с резолвом ✅,
листы + PDF ✅, DXF round-trip ✅, EXTRUDE эллипсов/сплайнов ✅,
MTEXT ✅, DIMDIAMETER ✅, DIMANGULAR ✅ (DIMALIGNED — алиас DIMLINEAR ✅).
Осталось: нативный DWG, solid B-Rep, UI-диалоги CAM, сборки в UI,
панель свойств слоя.
См. `NEXT_TASK.md`.
