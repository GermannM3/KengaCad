# Передача сессии

## Последняя завершённая работа (RoboCAD-направление)

Коммиты после Sprint 01:
- `30c9e0e` — зоны сглаживания для всех 5 брендов (KUKA `C_DIS`, ABB `zN`/`fine`,
  Fanuc `CNTn`/`FINE`, UR `r`-радиус, Yaskawa `CNTn`); `Postprocessors`,
  `PostprocessorEngine.BuildBlendList`, 4 Scriban-шаблона.
- `27650c4` — импорт Yaskawa INFORM (.jbi): `InformImporter`; починен моджибейк
  `FormatOsnapKind` (статус OSNAP снова по-русски).
- `a1762d1` — зоны в программе ячейки `ProgramExporter` из `PathBlending` вместо
  зашитых `C_DIS`/`z50`/`CNT100`; исправлен баг `WriteYaskawa` (номер последней
  точки сравнивался с растущим `points.Count`).
- Текущий: импорт программ KUKA/ABB/Fanuc/UR/Yaskawa — `ControllerProgramImporter`
  (`TryParse` по расширению → `ControllerProgram { Brand, Waypoints, Operations }`),
  UI-кнопка «PRG→» (Tag `IMPORTPRG`, `ImportControllerProgram` →
  `ApplyImportedProgram`); исправлен шаблон `ur_script.sbn` (ориентация в радианах
  по протоколу UR). Операции MoveJ/MoveL/IO/WAIT и **зоны**
  (`ProgramOperation.ZonePercent`) переносятся и переэкспортируются.
- Текущий (заход F): калибровка инструмента по касаниям — `ToolCalibration`
  (4-точечный метод, FK-позы, отказ при <3 позах и без поворота вокруг иглы),
  `ToolCalibrationDialog`, кнопка «TCP⚙» (Tag `CALIBTCP`), `ApplyToolCalibration`.

## Что на диске (проверено)

- `KengaCAD.Core/Geometry2D.cs`, `Geometry2DServices.cs`, `OsnapService.cs`
- `KengaCAD.Core/PathBlending.cs`, `Postprocessors.cs`, `PostprocessorEngine.cs`,
  `ProgramExporter.cs`
- `KengaCAD.Core/InformImporter.cs`, `ControllerProgramImporter.cs`
- `KengaCAD/config/templates/{kuka_krl,abb_rapid,fanuc_tp,ur_script,yaskawa_inform}.sbn`
- `KengaCAD/CadSnapGeometry.cs`
- `KengaCAD/MainWindow.xaml{,.cs}` — OSNAP, `WriteShopProgramToPath`,
  `ImportControllerProgram`, кнопка `IMPORTPRG`
- `KengaCAD.Tests/` — `Geometry2DTests`, `OsnapServiceTests`, `InformImporterTests`,
  `ProgramExporterBlendTests`, `ControllerProgramImporterTests`, `ExportTests`
- `KengaCAD.Cad.Tests/CadSnapGeometryTests.cs`
- `.github/workflows/ci.yml` — job `test-core`, `test-ui`
- `KengaCAD/KengaCAD.csproj` — 2.6.1
- `docs/audit/*`, `docs/development/*`, `AGENTS.md`, `ROADMAP.md`, `docs/MASTER_ROADMAP.md`

## Проверки пройдены

- build: 0 ошибок
- `KengaCAD.Tests`: 344/344
- `KengaCAD.Cad.Tests`: 60/60
- 4 smoke: OK
- exe: Responding=True

## С чего продолжать

- RoboCAD-линия: `MOVC`/`MOVS` (дуговое/сплайновое движение INFORM), автоповтор JOG.
- Или по ТЗ: Sprint 02 — Документная модель (см. `NEXT_TASK.md`): перенос
  2D-сущностей в ядро, `EntityId`, транзакции, `UndoRedoManager`,
  `DocumentSerializer`, миграции.

## Что НЕ сделано (честно)

- Документная модель, командная система, OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT.
- Импорт IO/WAIT/MoveJ/MoveL из программ контроллеров теперь переносится в
  `_programOperations`; скорости/зоны приближённые. `InformImporter` (инструкции
  .jbi) в UI не задействован.
- Виртуальный ПЛК, конвейеры, многороботная симуляция, 3D-обработка.
- Пересечение «SNAP» с `SnapCheckBox` (F8): чекбокс включает/выключает OSNAP.
- Реальная проверка на YRC1000 — стенда нет.
