# Sprint 01 — Stabilization & Engineering Foundation · отчёт

Версия: 2.6.0 → **2.6.1**
Дата: декабрь 2026.

## Что сделано

### 1. Аудит (этап №0)
- `AGENTS.md` (корень) — правила для агента, команды, особенности среды.
- `ROADMAP.md`, `docs/MASTER_ROADMAP.md` — дорожная карта до 5.0.0.
- `docs/audit/`: `CURRENT_STATE.md`, `ARCHITECTURE_AUDIT.md`, `CAD_AUDIT.md`,
  `ROBOTICS_AUDIT.md`, `KINEMATICS_AUDIT.md`, `GEOMETRY_AUDIT.md`,
  `PERFORMANCE_AUDIT.md`, `UI_UX_AUDIT.md`, `DEPENDENCIES.md`,
  `TECHNICAL_DEBT.md`, `FEATURE_MATRIX.md`, `IMPLEMENTATION_PLAN.md`.
- Зафиксирован главный разрыв: **`SnapToPoint` был grid snap, а не OSNAP** —
  это было STUB, выданный за привязку.

### 2. Геометрическое ядро 2D в `KengaCAD.Core` (задача 4)
- `Geometry2D.cs`: `Point2D`, `Vector2D`, `Segment2D`, `Circle2D`, `Arc2D`,
  `BoundingBox2D`, `Transform2D`, `GeometryTolerance`.
- `Geometry2DServices.cs`: `DistanceService` (точка→отрезок/окружность/дуга),
  `ProjectionService`, `IntersectionService` (отрезок–отрезок, прямая–прямая,
  отрезок–окружность, окружность–окружность, отрезок–дуга).
- Тесты: `KengaCAD.Tests/Geometry2DTests.cs` (17 тестов).

### 3. Настоящий OSNAP (задача 5)
- `OsnapService.cs`: `OsnapKind` (Endpoint, Midpoint, Center, Intersection,
  Quadrant, Perpendicular, Tangent, Nearest), `OsnapOptions`, `OsnapResult`,
  `ISnapGeometry`, `OsnapService.Resolve`.
  Приоритет: Endpoint → Midpoint → Center → Intersection → Quadrant →
  Perpendicular → Tangent → Nearest; учитывает допуск захвата и видимость.
  Пересечения — между сущностями и самопересечения полилинии.
- `KengaCAD/CadSnapGeometry.cs` — адаптер сущностей чертежа
  (Line, Circle, Rectangle, Polyline, Arc, Text — текст пропускается).
- `MainWindow.xaml.cs`: `SnapToPoint` больше не округляет к сетке 25 мм, а
  вызывает `OsnapService.Resolve` по всем сущностям; в статус-строку выводится
  тип найденной привязки (КОНЕЦ/СЕРЕДИНА/ЦЕНТР/ПЕРЕСЕЧЕНИЕ/КВАДРАНТ/…).
  Если в допуске ничего нет — точка не меняется (как в AutoCAD).
- Тесты: `KengaCAD.Tests/OsnapServiceTests.cs` (15 тестов),
  `KengaCAD.Cad.Tests/CadSnapGeometryTests.cs` (9 тестов).

### 4. Проверка GP25 (задача 6)
- `YaskawaSmoke` — OK: FK + INFORM `.jbi` + USB-пакет.
- `OemSmoke`, `UxSmoke`, `MenuSmoke` — OK.

### 5. xUnit в CI (задача 7)
- `.github/workflows/ci.yml`: добавлены job `test-core` (ubuntu, `KengaCAD.Tests`)
  и `test-ui` (windows, `KengaCAD.Cad.Tests`). Раньше CI гонял только build и smoke.

### 6. Версия
- `KengaCAD.csproj`: 2.6.0 → **2.6.1** (реальное изменение поведения: OSNAP).

## Честно: что НЕ сделано в Sprint 01

Из исходного списка задач Sprint 01 не реализованы:
- **Единая документная модель** (`CadDocument`, `EntityId`, `EntityCollection`,
  `LayerManager`, `SelectionService`, `CommandManager`, `UndoRedoManager`,
  `DocumentTransaction`, `DocumentSerializer`, `DocumentMigration`,
  `ProjectRecovery`) — требует переноса 2D-сущностей из WPF-проекта в ядро,
  это Sprint 02.
- **Командная система** (`ICommand`, `CommandManager`, команды объектами) —
  Sprint 03.
- **Команды 2D** сверх существующих (OFFSET, CHAMFER, STRETCH, ARRAY, PEDIT) —
  Sprint 04.

Это честная запись, чтобы не выдавать невыполненное за готовое.

## Проверки

| Проверка | Результат |
|---|---|
| `dotnet build KengaCAD.slnx -c Release` | 0 ошибок |
| `KengaCAD.Tests` | 287 пройдено (было 256) |
| `KengaCAD.Cad.Tests` | 55 пройдено (было 46) |
| 4 smoke | OK |
| Запуск KengaCAD.exe | Responding=True |

## Известные флейки

- `MainWindowContourPipelineTests.BrokenCompensationInputFallsBackToZero` и
  `MainWindowPendantTests.JogButtonsRequireHeldDeadman` — один раз упали в
  полном прогоне, в изоляции и при повторном прогоне прошли (см. KNOWN_ISSUES).
