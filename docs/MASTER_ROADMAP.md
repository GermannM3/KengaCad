# KengaCAD Master Roadmap

Цель: полноценная промышленная CAD/CAM/OLP/Simulation-платформа
(KengaCAD Professional 5.0 Enterprise), объединяющая возможности AutoCAD,
RoboCAD/RoboDK, SolidWorks/КОМПАС-3D, Process Simulate, RobotStudio/KUKA.Sim/
ROBOGUIDE/MotoSim, Fusion 360 — в офлайн-контуре без подключения к контроллеру.

## Этапы

| Этап | Версия | Содержание | Критерий готовности |
|---|---|---|---|
| 0 | 2.6.0 | Аудит и стабилизация | `docs/audit/*.md` с фактическими статусами; тесты зелёные |
| 1 | 2.6.1 | Sprint 01: ядро 2D-геометрии, OSNAP, CI-тесты | OSNAP работает на End/Mid/Cen/Int/Quad/Nearest; тесты в CI |
| 2 | 2.7.0 | Документная модель | `EntityId`, транзакции, `DocumentSerializer`, миграции, восстановление |
| 3 | 2.8.0 | Командная система | команды — объекты с параметрами, отмена одной операцией |
| 4 | 2.9.0 | CAD-ядро | размеры (3 вида), слои, OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT |
| 5 | 3.0.0 | Импорт/экспорт | DXF-полировки, DWG, STEP (или честный отказ), импорт программ |
| 6 | 3.5.0 | Робототехника | паспортные параметры всех моделей, зоны всех брендов, MOVC/MOVS |
| 7 | 4.0.0 | Симуляция | реальное время, ПЛК, конвейеры, датчики, многороботность |
| 8 | 4.5.0 | 3D/CAM/параметрика | B-Rep или OCCT, 3D-обработка, сборки |
| 9 | 5.0.0 | Enterprise | Плагины, SDK, Python API, корпоративная лицензия |

**Статус:** этапы 0–9 завершены (версия 5.0.0, декабрь 2026). Этап 7 закрыт:
виртуальный ПЛК (`VirtualPlc`), конвейеры (`Conveyor`), датчики (`Sensor`),
часы симуляции (`SimulationClock`), многороботность (`MultiRobotWorkcell`,
`RobotCollisionChecker`); интеграция в UI выполнена — IO-события дублируются
в ПЛК, конвейер анимируется в 3D, показывается время симуляции.
Этап 8 (4.5.0, 3D/CAM/параметрика) закрыт: параметрика 2D-эскизов
(`Constraint`/`ConstraintSolver`, 6 кнопок в UI); 3D-срезы (`MeshSlicer`) и
CAM по слоям (`LayerCamToolpath`, кнопка «CAM слои» в UI, коррекция на радиус,
even-odd для отверстий); сборки (`Assembly`/`AssemblySolver`, 9 тестов);
полигональный B-Rep (`PolygonalBrep`, 7 тестов); OCCT — честный отказ (нет
нативных бинарников в офлайн-контуре).
Этап 9 (5.0.0, Enterprise) закрыт: плагины (`IPlugin`/`PluginContext`/
`PluginHost` в `KengaCAD.Core/Plugins.cs`, загрузка .dll из каталога,
регистрация команд в `CommandRegistry`, ошибка плагина не ломает остальные);
SDK (`KengaCadSdk`: Version 5.0.0, PluginApiVersion 1); Python API
(`ScriptSession` + `PythonApiGenerator` → модуль `kengacad.py`, консольный
раннер `tools/KengaScript` с JSON-протоколом, `--plugins`, сохранение
документа между вызовами; пример плагина `tools/ExamplePlugin`); корпоративная
лицензия (`LicenseValidator`/`LicenseGenerator`/`LicenseService`: ECDSA P-256,
base64url, срок действия, редакции Community/Professional/Enterprise,
offline-активация). Тесты: PluginHostTests (9), LicensingTests (10),
PythonApiTests (9). Итого 654 теста ядра + 102 UI.

Все этапы MASTER_ROADMAP пройдены. Sprint 11 («одна программа вместо двух»)
закрыл: нативный DWG (ридер/райтер через авто-поиск ODA), атрибуты блоков
(ATTDEF/ATTREF), CAM-диалоги в UI, PEDIT полный (JOIN/CLOSE/WIDTH), ARRAY
круговой и по траектории, синхронный документ (программа движений в
`.kengacad` 3.2.0). Итого 716 тестов ядра + 117 UI.

Осталось «ещё 10%»: solid B-Rep, сборки в UI, панель свойств слоя, плагины/
лицензия в WPF-окне; см. `docs/development/NEXT_TASK.md`.

## Правила

- Один этап = один спринт или несколько, но каждый заход заканчивается
  сборкой, тестами, smoke, документацией и commit/push.
- Функция готова, когда есть код + тест + запись в документации.
- Версия поднимается только при изменении функциональности.
- Ничего не выдавать за реализованное без проверки.
