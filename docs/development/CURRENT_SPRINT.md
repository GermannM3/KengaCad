# Текущий спринт — Sprint 07 (завершён)

Версия: **4.0.0**. Отчёт — в `SESSION_HANDOFF.md`.

## Задачи

| # | Задача | Статус |
|---|---|---|
| 1 | Виртуальный ПЛК: `VirtualPlc` с дискретными входы-выходами и регистрами | ✅ |
| 2 | Конвейеры: `Conveyor` с движущимися объектами, `ConveyorItem` | ✅ |
| 3 | Датчики: `Sensor` с проверкой срабатывания по расстоянию (3D) | ✅ |
| 4 | Часы симуляции: `SimulationClock` с привязкой к реальному времени (Stopwatch) и ускорением | ✅ |
| 5 | Многороботность: `MultiRobotWorkcell`, `RobotCollisionChecker` (AABB), `RobotInstanceCore` | ✅ |
| 6 | Тесты: ядро +66 (563 всего), UI 89 | ✅ |
| 7 | Версия 4.0.0, документация Sprint 07 | ✅ |

## Что осталось долгом

- Интеграция `VirtualPlc`/`Conveyor`/`Sensor`/`SimulationClock`/`MultiRobotWorkcell` в MainWindow (UI) — не сделана, классы готовы в ядре.
- `DocumentTransaction` — роль играет `CompositeCommand`.
- `INSERTBLOCK` — обработчик окна, не команда ядра.
- Панель свойств слоя (стиль/цвет/тип линии) не сделана.
- PEDIT — только JOIN.
- `ExternalCadConverter` end-to-end с реальным ODA/FreeCAD не проверен.
- Реальный YRC1000 не проверялся.

## Следующий спринт

Sprint 08 — этап 8 (4.5.0): 3D/CAM/параметрика (B-Rep или OCCT, 3D-обработка, сборки). См. `NEXT_TASK.md`.