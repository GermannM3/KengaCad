# Результаты тестов

Дата: декабрь 2026 (Sprint 03, версия 2.8.0).

## KengaCAD.Tests (net8.0, xUnit)

**434 пройдено / 0 провалено** (`KengaCAD.Tests`) + **79 / 0** (`KengaCAD.Cad.Tests`).

Добавлено в Sprint 03: 61 тест `CommandSystemTests.cs` (разбор точек, реестр и
алиасы, все интерактивные команды рисования и правки, отмена, `CommandProcessor`,
`DimLinear`/`DimRadius`/`Text`, undo/redo созданного) и 12 UI-тестов
`MainWindowCommandTests.cs` (командная строка рисует линию, алиасы, слой/цвет,
интерактивный режим, неизвестная команда, битые координаты, UNDO/REDO через
ядро, лента → команда ядра, DIMLINEAR, ROTATE, Esc).

| Файл | Область |
|---|---|
| `Geometry2DTests.cs` | 2D-ядро: расстояния, проекции, пересечения (17) |
| `OsnapServiceTests.cs` | OSNAP: все 8 видов, допуск, приоритет, самопересечения (15) |
| `PendantStateTests.cs` | пульт: JOG, MANUAL/PLAY, E-Stop |
| `SceneClickPolicyTests.cs` | клик-политика 3D-сцены |
| `PathBlendingTests.cs` | зоны CNT |
| `KinematicsFkTests.cs`, `IkRobustnessTests.cs`, `ReachAndSingularityTests.cs` | кинематика |
| `CollisionTests.cs`, `SweptCollisionTests.cs` | коллизии |
| `ContourToolpathTests.cs`, `ContourOffsetTests.cs`, `ContourReportTests.cs`, `ContourToProgramTests.cs`, `ContourApproachTests.cs`, `ContourExportRoundTripTests.cs` | CAM |
| `CycleTimeTests.cs`, `JointLimitCycleTimeTests.cs` | оценка цикла |
| `ExportTests.cs` | экспорт/импорт + зоны CNT/C_DIS/zN/r для 5 брендов |
| `DxfRoundTripTests.cs`, `TrajectoryIoTests.cs`, `WorkplaneToolpathTests.cs` | DXF, траектории, рабочая плоскость |
| `PlannerAndValidatorTests.cs` | валидация |
| `MotionTimelineTests.cs` | время кадров симуляции (7) |
| `DocumentModelTests.cs` | документ: коллекция, команды, сериализация, миграция (17) |
| `ProjectRecoveryTests.cs` | автосохранение и восстановление (5) |
| `CommandSystemTests.cs` | командная система ядра: реестр, команды, процессор (61) |

## KengaCAD.Cad.Tests (net8.0-windows, xUnit, STA)

**79 пройдено / 0 провалено.**

| Файл | Область |
|---|---|
| `CadSnapGeometryTests.cs` | адаптер OSNAP (9) |
| `MainWindowPendantTests.cs` | пульт в окне |
| `MainWindowSceneTests.cs` | 3D-сцена, FitView |
| `MainWindowContourPipelineTests.cs` | контурный конверт |
| `MainWindowSimulationTimingTests.cs` | реальное время симуляции (4) |
| `MainWindowProgramImportTests.cs` | импорт программ и калибровка TCP (5) |
| `MainWindowHistoryTests.cs` | история команд в окне (3) |
| `MainWindowCommandTests.cs` | командная строка и лента через ядро (12) |
| `DxfRoundTripTests.cs`, `ContourTrajectoryTests.cs` | DXF, контуры |

## Smoke

| Smoke | Результат |
|---|---|
| YaskawaSmoke | OK (FK + INFORM `.jbi` + USB) |
| OemSmoke | OK (ячейка + reach + planner + USB) |
| UxSmoke | OK (экспорт + ru-RU) |
| MenuSmoke | OK (лента + extrude + AI-шаблоны) |

## Запуск exe

`KengaCAD.exe` — Responding=True, после проверки остановлен.