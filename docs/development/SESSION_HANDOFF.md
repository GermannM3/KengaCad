# Передача сессии

## Последняя завершённая работа (Sprint 08 — Параметрика 2D-эскизов, 4.0.0)

Коммиты:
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
- Версия **4.0.0** (`KengaCAD.csproj`), документация обновлена.

Проверки: ядро **578/578**, UI **89/89**, 4 smoke exit=0, build 0 ошибок,
CI (7 джобов) success. exe запускался — Responding=True (после проверки
остановлен).

Честно: Tangent не реализован (заглушка возвращает 0). Solver итеративный,
сходится для простых эскизов, но не garantирует сходимость для сложных
переопределённых систем. Интеграция в UI не сделана — классы готовы в ядре.

## Что делать дальше

Sprint 08 продолжение: 3D/CAM (B-Rep или OCCT, 3D-обработка), сборки.
Или интеграция параметрики в UI (кнопки добавления ограничений, панель
свойств, визуализация).

## Предыдущая завершённая работа (Sprint 07 — Симуляция, 4.0.0)

- `5cc90d7` — Виртуальный ПЛК, конвейеры, датчики.
- `c93a9ea` — Часы симуляции.
- `085cca7` — Многороботность.
- Версия 4.0.0.

## Что на диске (проверено)

- `KengaCAD.Core/`: `Constraint.cs`, `ConstraintSolver.cs`, `CadDocument.cs`
  (с ConstraintCollection)
- `KengaCAD.Tests/`: `ConstraintSolverTests.cs` (15)
- `KengaCAD/KengaCAD.csproj` — 4.0.0

## Проверки пройдены (заход 23.12.2026)

- build `KengaCAD.slnx -c Release`: 0 ошибок
- `KengaCAD.Tests`: **578/578**
- `KengaCAD.Cad.Tests`: **89/89**
- 4 smoke (Yaskawa, Oem, Menu, Ux): exit=0
- exe: `Responding=True`

## С чего продолжать

- Sprint 08 продолжение — 3D/CAM/параметрика: B-Rep или OCCT, 3D-обработка,
  сборки.
- Или интеграция параметрики в UI: кнопки добавления ограничений, панель
  свойств, визуализация ограничений на холсте.

## Что НЕ сделано (честно)

- Tangent ограничение — заглушка (возвращает 0).
- Интеграция параметрики в UI — классы готовы, но не подключены к интерфейсу.
- Интеграция Sprint 07 (VirtualPlc/Conveyor/Sensor/SimulationClock/
  MultiRobotWorkcell) в UI — классы готовы, но не подключены.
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