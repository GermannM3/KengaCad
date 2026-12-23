# Передача сессии

## Последняя завершённая работа (Sprint 07 — Симуляция, 4.0.0)

Коммиты:
- `5cc90d7` — Виртуальный ПЛК, конвейеры, датчики:
  - `VirtualPlc`: дискретные входы-выходы (`SetOutput`/`GetOutput`,
    `SetInput`/`GetInput`) и регистры (`SetRegister`/`GetRegister`, 0..65535);
  - `Conveyor`: движущаяся поверхность с объектами (`ConveyorItem`),
    `Advance(deltaMs)` двигает объекты вдоль X, удаляет за концом;
  - `Sensor`: проверка срабатывания по расстоянию (3D), `IsTriggeredBy`
    для объектов конвейера и TCP робота;
  - тесты: `VirtualPlcTests` (10), `ConveyorTests` (9), `SensorTests` (10).
- `c93a9ea` — Часы симуляции:
  - `SimulationClock`: привязка к реальному времени через `Stopwatch`,
    `TimeScale` для ускорения/замедления, пауза/возобновление,
    детерминированный режим `SetTimeMs` для тестов;
  - тесты: `SimulationClockTests` (12).
- `085cca7` — Многороботность:
  - `RobotInstanceCore`: упрощённое представление робота для ядра (без WPF);
  - `MultiRobotWorkcell`: управление несколькими роботами, проверка коллизий;
  - `RobotCollisionChecker`: AABB-коллизии между роботами, `ComputeAabb`,
    `HasCollision`, `CheckAllCollisions`;
  - тесты: `MultiRobotWorkcellTests` (13), `RobotCollisionCheckerTests` (12).
- Версия **4.0.0** (`KengaCAD.csproj`), документация обновлена.

Проверки: ядро **563/563**, UI **89/89**, 4 smoke exit=0, build 0 ошибок,
CI (7 джобов) success. exe запускался — Responding=True (после проверки
остановлен).

Честно: интеграция новых классов в MainWindow (UI) не сделана — классы готовы
в ядре и протестированы, но не подключены к интерфейсу. Это следующий шаг.

## Что делать дальше

Sprint 08 — этап 8 (4.5.0): 3D/CAM/параметрика. См. `NEXT_TASK.md`.

Или интеграция Sprint 07 в UI: подключить `VirtualPlc`/`Conveyor`/`Sensor`/
`SimulationClock`/`MultiRobotWorkcell` к MainWindow.

## Предыдущая завершённая работа (Sprint 06 — Робототехника, 3.5.0)

- `5bd6fec` — MOVC/MOVS: экспорт/импорт INFORM, round-trip тесты.
- `42f4c09` — Паспортные параметры GP-серии (GP7/25/50/180).
- Версия 3.5.0.

## Что на диске (проверено)

- `KengaCAD.Core/`: `VirtualPlc.cs`, `Conveyor.cs`, `Sensor.cs`,
  `SimulationClock.cs`, `MultiRobotWorkcell.cs`, `RobotCollisionChecker.cs`,
  `RobotInstanceCore.cs`
- `KengaCAD.Tests/`: `VirtualPlcTests.cs`, `ConveyorTests.cs`, `SensorTests.cs`,
  `SimulationClockTests.cs`, `MultiRobotWorkcellTests.cs`,
  `RobotCollisionCheckerTests.cs`
- `KengaCAD/KengaCAD.csproj` — 4.0.0

## Проверки пройдены (заход 23.12.2026)

- build `KengaCAD.slnx -c Release`: 0 ошибок
- `KengaCAD.Tests`: **563/563**
- `KengaCAD.Cad.Tests`: **89/89**
- 4 smoke (Yaskawa, Oem, Menu, Ux): exit=0
- exe: `Responding=True`

## С чего продолжать

- Sprint 08 — этап 8 (4.5.0): 3D/CAM/параметрика — B-Rep или OCCT,
  3D-обработка, сборки.
- Или интеграция Sprint 07 в UI: подключить ПЛК/конвейеры/датчики/часы
  к MainWindow.

## Что НЕ сделано (честно)

- Интеграция `VirtualPlc`/`Conveyor`/`Sensor`/`SimulationClock`/
  `MultiRobotWorkcell` в MainWindow — классы готовы, но не подключены к UI.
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