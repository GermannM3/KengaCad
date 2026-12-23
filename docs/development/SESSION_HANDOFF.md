# Передача сессии

## Последняя завершённая работа (Sprint 08 — Интеграция симуляции в UI, 4.0.0)

Классы симуляции Sprint 07 (VirtualPlc, Conveyor, Sensor, SimulationClock,
MultiRobotWorkcell) подключены к интерфейсу MainWindow:

- **Индикатор времени** (`SimTimeText` в XAML, панель «Симуляция»):
  отображает время от старта программы с учётом темпа воспроизведения.
- **VirtualPlc** (`_plc`): `ApplyIoEvent` дублирует IO-события программы
  в ПЛК (DO→SetOutput, DI→SetInput). Кнопка «ПЛК» (`SHOWPLC`) выводит
  состояние выходов/входов/регистров в лог и статусную строку.
- **Конвейер с анимацией**: `InitConveyorSimulation` (вызывается из
  `StartSimulation`) создаёт `Conveyor` из ядра по `WorkcellObject` типа
  Conveyor в ячейке, добавляет 3 демо-объекта с шагом 300 мм.
  `SimTimer_Tick` двигает объекты (`Advance(deltaMs × темп)`) и обновляет
  3D-визуалы через `TranslateTransform3D`. Циклический режим перезапускает
  конвейер. `StopSimulation`/`ResetSimulation`/`CleanupConveyorVisuals`
  убирают визуалы из сцены.
- **7 новых UI-тестов** (`MainWindowSimulationIntegrationTests.cs`):
  IoEventWritesToVirtualPlc, IoEventStillUpdatesSignalsGrid,
  ShowPlcStateDoesNotCrash, InitConveyorSimulationWithoutConveyorKeepsNull,
  InitConveyorSimulationWithConveyorCreatesItems, ResetSimulationClearsConveyorAndTime,
  SimSpeedComboStillDrivesFactorAfterIntegration.

Файлы: `KengaCAD/MainWindow.xaml`, `KengaCAD/MainWindow.xaml.cs`,
`KengaCAD.Cad.Tests/MainWindowSimulationIntegrationTests.cs`.

Проверки: ядро **578/578**, UI **96/96** (89 + 7 новых), 4 smoke exit=0,
build 0 ошибок. exe запускался — Responding=True (после проверки остановлен).

Честно: анимация конвейера — демо (3 фиксированных объекта, скорость 100 мм/с
захардкожена в `InitConveyorSimulation`); Sensor и SimulationClock в UI
отдельно не подключены (время дублируется внутренними часами симуляции).

## Предыдущая завершённая работа (Sprint 08 — Параметрика 2D-эскизов)

- `da3e896` — Параметрические ограничения:
  - `Constraint.cs`: `ConstraintType` enum (Coincident, Parallel, Perpendicular,
    Horizontal, Vertical, Distance, Angle, Radius, Equal, Tangent), `Constraint`
    класс с Id, Type, Entity1Id, Entity2Id, Point1Index, Point2Index, Value,
    IsEnabled; `ConstraintCollection` для управления ограничениями;
  - `ConstraintSolver.cs`: итеративный solver (проекторный метод, максимум 100
    итераций, допуск 1e-6), поддерживает все типы ограничений кроме Tangent
    (заглушка);
  - `CadDocument`: интегрирован `ConstraintCollection` property, `Clear()`
    очищает ограничения;
  - тесты: `ConstraintSolverTests.cs` (15) — Horizontal, Vertical, Parallel,
    Perpendicular, Distance, Radius, Equal (линии и окружности), Coincident,
    Angle, отключение ограничений, удаление, очистка документа.
- `83d1715` — Интеграция параметрики в UI: 6 кнопок в ленте «Ограничения»
  (Горизонт/Вертик/Паралл/Перпенд/Равно/Решить), partial class
  `MainWindow.Constraints.cs` (AddConstraintToSelected,
  AddConstraintToTwoSelected, SolveConstraints).

## Предыдущая завершённая работа (Sprint 07 — Симуляция, 4.0.0)

- `5cc90d7` — Виртуальный ПЛК, конвейеры, датчики.
- `c93a9ea` — Часы симуляции.
- `085cca7` — Многороботность.
- Версия 4.0.0.

## Что на диске (проверено)

- `KengaCAD/MainWindow.xaml` — SimTimeText + кнопка SHOWPLC
- `KengaCAD/MainWindow.xaml.cs` — _plc, _simConveyor, _conveyorItemVisuals,
  InitConveyorSimulation, AddConveyorItemVisual, UpdateConveyorVisuals,
  CleanupConveyorVisuals, ShowPlcState
- `KengaCAD.Cad.Tests/MainWindowSimulationIntegrationTests.cs` (7 тестов)
- `KengaCAD.Core/`: `Constraint.cs`, `ConstraintSolver.cs`, `VirtualPlc.cs`,
  `Conveyor.cs`, `Sensor.cs`, `SimulationClock.cs`, `MultiRobotWorkcell.cs`
- `KengaCAD/KengaCAD.csproj` — 4.0.0

## Проверки пройдены (заход 23.12.2026)

- build `KengaCAD.slnx -c Release`: 0 ошибок
- `KengaCAD.Tests`: **578/578**
- `KengaCAD.Cad.Tests`: **96/96**
- 4 smoke (Yaskawa, Oem, Menu, Ux): exit=0
- exe: `Responding=True`

## С чего продолжать

- Sprint 08 продолжение — 3D/CAM: B-Rep или OCCT, 3D-обработка по модели.
- Или сборки: из компонентов, ограничения взаимного расположения.
- Или Tangent-ограничение (сейчас заглушка).

## Что НЕ сделано (честно)

- Tangent ограничение — заглушка (возвращает 0).
- Sensor в UI не подключён (нужна логика «датчик на конвейере → сигнал ПЛК»).
- SimulationClock в UI не подключён отдельно (время дублируется внутренними
  часами `_simElapsedMs`).
- MultiRobotWorkcell в UI не подключён (колизии нескольких роботов).
- Скорость конвейера (100 мм/с) и число демо-объектов (3) захардкожены.
- Паспортные скорости осей KUKA/ABB/Fanuc — UNKNOWN (см. `KNOWN_ISSUES` п.6).
- `DocumentTransaction` (мультишаговая транзакция) — роль играет `CompositeCommand`.
- `INSERTBLOCK` остался обработчиком окна, а не командой ядра.
- `OnNumber` в UI подключён только для команд с `AcceptsNumbers` (ARRAY).
- FILLET/CHAMFER — только для двух прямых линий.
- PEDIT — только JOIN (без опций «убрать вершину», «дуга»).
- Панель свойств слоя (стиль/цвет/тип линии по слою) не сделана.
- `InformImporter` (инструкции .jbi) в UI не задействован.
- Реальная проверка на YRC1000 — стенда нет.
- Визуальная проверка недоступна (скриншоты не работают).