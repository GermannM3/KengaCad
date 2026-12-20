# Передача сессии

## Последняя завершённая работа (RoboCAD-направление)

Коммиты после Sprint 01:
- `30c9e0e` — зоны сглаживания для всех 5 брендов (KUKA `C_DIS`, ABB `zN`/`fine`,
  Fanuc `CNTn`/`FINE`, UR `r`-радиус, Yaskawa `CNTn`).
- `27650c4` — импорт Yaskawa INFORM (.jbi): `InformImporter`; починен `FormatOsnapKind`.
- `a1762d1` — зоны в программе ячейки `ProgramExporter` из `PathBlending`.
- `473a5b8` — импорт программ KUKA/ABB/Fanuc/UR/Yaskawa (`ControllerProgramImporter`),
  кнопка «PRG→» (Tag `IMPORTPRG`), исправлен `ur_script.sbn` (радианы).
- `d0a84d4` — операции MoveJ/MoveL/IO/WAIT при импорте (`ControllerProgram.Operations`),
  `ApplyImportedProgram`.
- `f0a147a` — зоны в `ProgramOperation.ZonePercent` (CNTn/zN/C_DIS/r → проценты),
  приоритет явной зоны в `CellBlendMap`, `MOVL` первой операции в `WriteYaskawa`.
- `73bf24c` — калибровка инструмента (TCP): `ToolCalibration` (4-точечный метод),
  `ToolCalibrationDialog`, кнопка «TCP⚙» (Tag `CALIBTCP`).
- Текущий (заход G): симуляция по реальному времени — `KengaCAD.Core/MotionTimeline.cs`
  (момент прохождения шага при трапецеидальном профиле), `ExecutionFrame.TimeMs`
  в `BuildExecutionFrames` (WAIT = заданные мс, MoveL = профиль скорости/ускорения),
  `SimTimer_Tick` идёт по часам `Stopwatch` (интервал таймера 15 мс), события
  WAIT/IO/MOVE проигрываются по одному разу при прохождении кадра.

## Что на диске (проверено)

- `KengaCAD.Core/Geometry2D.cs`, `Geometry2DServices.cs`, `OsnapService.cs`
- `KengaCAD.Core/PathBlending.cs`, `Postprocessors.cs`, `PostprocessorEngine.cs`,
  `ProgramExporter.cs`, `MotionProfile.cs`, `MotionTimeline.cs`
- `KengaCAD.Core/InformImporter.cs`, `ControllerProgramImporter.cs`, `ToolCalibration.cs`
- `KengaCAD/config/templates/{kuka_krl,abb_rapid,fanuc_tp,ur_script,yaskawa_inform}.sbn`
- `KengaCAD/CadSnapGeometry.cs`, `ToolCalibrationDialog.xaml{,.cs}`
- `KengaCAD/MainWindow.xaml{,.cs}` — OSNAP, `ImportControllerProgram`, `CalibrateTool`,
  `BuildExecutionFrames`, `SimTimer_Tick`
- `KengaCAD.Tests/` — `Geometry2DTests`, `OsnapServiceTests`, `InformImporterTests`,
  `ProgramExporterBlendTests`, `ControllerProgramImporterTests`, `ToolCalibrationTests`,
  `MotionTimelineTests`, `ExportTests`
- `KengaCAD.Cad.Tests/` — `CadSnapGeometryTests`, `MainWindowProgramImportTests`,
  `MainWindowSimulationTimingTests`
- `.github/workflows/ci.yml` — job `test-core`, `test-ui`
- `KengaCAD/KengaCAD.csproj` — 2.6.1
- `docs/audit/*`, `docs/development/*`, `AGENTS.md`, `ROADMAP.md`, `docs/MASTER_ROADMAP.md`

## Проверки пройдены

- build: 0 ошибок
- `KengaCAD.Tests`: 351/351
- `KengaCAD.Cad.Tests`: 62/62
- 4 smoke: OK
- exe: Responding=True

## С чего продолжать

- RoboCAD-линия: `MOVC`/`MOVS` (дуговое/сплайновое движение INFORM), автоповтор JOG,
  ускорение/замедление воспроизведения симуляции, виртуальный ПЛК.
- Или по ТЗ: Sprint 02 — Документная модель (см. `NEXT_TASK.md`): перенос
  2D-сущностей в ядро, `EntityId`, транзакции, `UndoRedoManager`,
  `DocumentSerializer`, миграции.

## Что НЕ сделано (честно)

- Документная модель, командная система, OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT.
- MoveJ в симуляции по-прежнему идёт по 50 мс на кадр (время не по скоростям осей).
- Скорости/зоны в импортированных программах — приближённые. `InformImporter`
  (инструкции .jbi) в UI не задействован.
- Виртуальный ПЛК, конвейеры, многороботная симуляция, 3D-обработка.
- Реальная проверка на YRC1000 — стенда нет.
