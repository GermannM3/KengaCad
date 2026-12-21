# Результаты тестов

Дата: декабрь 2026 (Sprint 02, версия 2.7.0).

## KengaCAD.Tests (net8.0, xUnit)

**373 пройдено / 0 провалено** (`KengaCAD.Tests`) + **67 / 0** (`KengaCAD.Cad.Tests`).

Добавлено в этой волне: 9 тестов `InformImporterTests.cs` (round-trip экспорт→импорт
.jbi, зоны CNT/FINE, DOUT/TIMER, неизвестные инструкции), 12 тестов
`ProgramExporterBlendTests.cs` (зоны в программе ячейки для 5 брендов, IO/WAIT),
23 теста `ControllerProgramImporterTests.cs` (импорт KUKA/ABB/Fanuc/UR/Yaskawa,
операции MoveJ/MoveL/IO/WAIT, сохранение зон CNT/zN/C_DIS/r), 5 тестов
`ToolCalibrationTests.cs` (калибровка инструмента по касаниям), 5 тестов
`MainWindowProgramImportTests.cs` (кнопки PRG→/TCP⚙, загрузка точек/операций,
применение системы инструмента) и 7 тестов `MotionTimelineTests.cs` (реальное время
кадров симуляции: трапеция/треугольник, монотонность, совпадение с `MotionProfile`).

UI-тесты за эту же волну: `MainWindowSimulationTimingTests.cs` (4) — кадры симуляции
получают TimeMs по скорости и ускорению операции, WAIT длится ровно заданные мс,
MoveJ идёт по паспортным скоростям осей, «Темп» в риббоне меняет множитель времени.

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

## KengaCAD.Cad.Tests (net8.0-windows, xUnit, STA)

**62 пройдено / 0 провалено.**

| Файл | Область |
|---|---|
| `CadSnapGeometryTests.cs` | адаптер OSNAP (9) |
| `MainWindowPendantTests.cs` | пульт в окне |
| `MainWindowSceneTests.cs` | 3D-сцена, FitView |
| `MainWindowContourPipelineTests.cs` | контурный конверт |
| `MainWindowSimulationTimingTests.cs` | реальное время симуляции (4) |
| `MainWindowProgramImportTests.cs` | импорт программ и калибровка TCP (5) |
| `MainWindowHistoryTests.cs` | история команд в окне (3) |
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
