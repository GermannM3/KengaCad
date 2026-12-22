# Результаты тестов

Дата: декабрь 2026 (Sprint 04, версия 2.9.0).

## KengaCAD.Tests (net8.0, xUnit)

**492 пройдено / 0 провалено** (`KengaCAD.Tests`) + **83 / 0** (`KengaCAD.Cad.Tests`).

Добавлено в Sprint 04: `LayerManagerTests.cs` (13), `OffsetTests.cs` (11),
`ChamferTests.cs` (7), `StretchTests.cs` (7), `ArrayTests.cs` (9),
`PeditTests.cs` (11) — менеджер слоёв, формат 3.1.0 с миграцией, OFFSET,
CHAMFER, STRETCH, ARRAY (числа из строки), PEDIT (JOIN, замкнутый контур,
отказ на разветвлениях), все с проверкой отмены одним шагом.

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
| `LayerManagerTests.cs` | слои: Add/Remove/Current, видимость/заморозка/блокировка, формат 3.1.0 (13) |
| `OffsetTests.cs` | OFFSET: линия, окружность, дуга, прямоугольник, полилиния (11) |
| `ChamferTests.cs` | CHAMFER: две линии, отмена одним шагом (7) |
| `StretchTests.cs` | STRETCH: вершины в рамке, окно без вершин, отмена (7) |
| `ArrayTests.cs` | ARRAY: сетка копий, числа из строки, отмена (9) |
| `PeditTests.cs` | PEDIT: JOIN, допуск, замкнутый контур, отказ на ветвлении (11) |

## KengaCAD.Cad.Tests (net8.0-windows, xUnit, STA)

**83 пройдено / 0 провалено.**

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
| `MainWindowLayerTests.cs` | слои в окне: комбобокс, создание, скрытие, блокировка (4) |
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