# Результаты тестов

Дата: декабрь 2026 (Sprint 08, версия 4.0.0).

## KengaCAD.Tests (net8.0, xUnit)

**578 пройдено / 0 провалено** (`KengaCAD.Tests`) + **89 / 0** (`KengaCAD.Cad.Tests`).

Добавлено в Sprint 04: `LayerManagerTests.cs` (13), `OffsetTests.cs` (11),
`ChamferTests.cs` (7), `StretchTests.cs` (7), `ArrayTests.cs` (9),
`PeditTests.cs` (11) — менеджер слоёв, формат 3.1.0 с миграцией, OFFSET,
CHAMFER, STRETCH, ARRAY (числа из строки), PEDIT (JOIN, замкнутый контур,
отказ на разветвлениях), все с проверкой отмены одним шагом.

Добавлено в Sprint 05: `ControllerProgramImporterTests.cs` (+2: старый .jbi
через `TryParseInform`, отсутствующий файл) — импорт `//POS`+`//INST` в точки
и операции MoveJ/MoveL/Io/Wait с зонами CNT/FINE.

Добавлено в Sprint 06: `ControllerProgramImporterTests.cs` (+2:
`ArcRoundTrip_MovcMovsExportThenImport` — экспорт→импорт дуги MOVC/сплайна
MOVS с теми же точками; `OldFormatJbi_MovcMovsParsed`), `JointLimitCycleTimeTests.cs`
(+1: `RobotsJson_ParsesRepeatabilityAndMass`; `RobotsJson_ParsesAxisSpeeds`
обновлён под официальные скорости GP25/GP7).

Добавлено в Sprint 07: `VirtualPlcTests.cs` (10), `ConveyorTests.cs` (9),
`SensorTests.cs` (10), `SimulationClockTests.cs` (12), `MultiRobotWorkcellTests.cs`
(13), `RobotCollisionCheckerTests.cs` (12) — виртуальный ПЛК, конвейеры,
датчики, часы симуляции, многороботность, AABB-коллизии.

Добавлено в Sprint 08: `ConstraintSolverTests.cs` (15) — параметрические
ограничения 2D-эскизов: Horizontal, Vertical, Parallel, Perpendicular,
Distance, Radius, Equal, Coincident, Angle, отключение ограничений,
удаление ограничений, очистка документа.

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

**89 пройдено / 0 провалено.**

Добавлено в Sprint 05: `ExternalCadConverterTests.cs` (4: нет файла, нет
ODE/FreeCAD → честный `null`, статус зависимостей читаем) и +2 round-trip
в `DxfRoundTripTests.cs` (слой с цветом/видимостью/заморозкой/блокировкой
и 0.5 мм → 0.50 мм; экспорт без LayerManager).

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
| `DxfRoundTripTests.cs`, `ContourTrajectoryTests.cs` | DXF (со слоями), контуры |
| `ExternalCadConverterTests.cs` | DWG/STEP: честный отказ без внешних инструментов (4) |

## Smoke

| Smoke | Результат |
|---|---|
| YaskawaSmoke | OK (FK + INFORM `.jbi` + USB) |
| OemSmoke | OK (ячейка + reach + planner + USB) |
| UxSmoke | OK (экспорт + ru-RU) |
| MenuSmoke | OK (лента + extrude + AI-шаблоны) |

## Запуск exe

`KengaCAD.exe` — Responding=True, после проверки остановлен.