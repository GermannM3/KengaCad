# Передача сессии

## Последняя завершённая работа

Волна после Sprint 01 (RoboCAD-направление, коммит `30c9e0e` + текущий):
- Зоны сглаживания для всех 5 брендов: KUKA `C_DIS`, ABB `zN`/`fine`,
  Fanuc `CNTn`/`FINE`, UR `r`-радиус, Yaskawa `CNTn`.
  `Postprocessors`, `PostprocessorEngine.BuildBlendList`, 4 Scriban-шаблона,
  `MainWindow.WriteShopProgramToPath` (`blendPercent` для всех брендов).
- Импорт Yaskawa INFORM (.jbi): `KengaCAD.Core/InformImporter.cs`
  (`InformJob`/`InformInstruction`), UI-кнопка «JBI→» (Tag `IMPORTJBI`),
  `MainWindow.ImportInformProgram()`.
- Исправлен моджибейк в `MainWindow.xaml.cs` (`FormatOsnapKind`, комментарий OSNAP) —
  статус привязки снова показывает нормальный русский текст.

## Что на диске (проверено)

- `KengaCAD.Core/Geometry2D.cs`, `Geometry2DServices.cs`, `OsnapService.cs`
- `KengaCAD.Core/PathBlending.cs`, `Postprocessors.cs`, `PostprocessorEngine.cs`
- `KengaCAD.Core/InformImporter.cs`
- `KengaCAD/config/templates/{kuka_krl,abb_rapid,fanuc_tp,ur_script,yaskawa_inform}.sbn`
- `KengaCAD/CadSnapGeometry.cs`
- `KengaCAD/MainWindow.xaml{,.cs}` — OSNAP, `WriteShopProgramToPath`, `ImportInformProgram`,
  кнопка `IMPORTJBI`
- `KengaCAD.Tests/Geometry2DTests.cs`, `OsnapServiceTests.cs`, `InformImporterTests.cs`,
  `ExportTests.cs` (зоны + 9 информаторов)
- `KengaCAD.Cad.Tests/CadSnapGeometryTests.cs`
- `.github/workflows/ci.yml` — job `test-core`, `test-ui`
- `KengaCAD/KengaCAD.csproj` — 2.6.1
- `docs/audit/*`, `docs/development/*`, `AGENTS.md`, `ROADMAP.md`, `docs/MASTER_ROADMAP.md`

## Проверки пройдены

- build: 0 ошибок
- `KengaCAD.Tests`: 304/304
- `KengaCAD.Cad.Tests`: 55/55
- 4 smoke: OK
- exe: Responding=True

## С чего продолжать

Sprint 02 — Документная модель (см. `NEXT_TASK.md`): перенос 2D-сущностей в ядро,
`EntityId`, транзакции, `UndoRedoManager`, `DocumentSerializer`, миграции.
Или (RoboCAD-линия): импорт программ KUKA/ABB/Fanuc/UR, `MOVC`/`MOVS`.

## Что НЕ сделано (честно)

- Документная модель, командная система, OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT.
- Импорт программ KUKA/ABB/Fanuc/UR (`.src`, `.mod`, `.ls`, `.urp`).
- Зоны/IO/WAIT из импортированного .jbi в траекторию не переносятся.
- Виртуальный ПЛК, конвейеры, многороботная симуляция, 3D-обработка.
- Пересечение «SNAP» с `SnapCheckBox` (F8): чекбокс включает/выключает OSNAP,
  отдельного grid-snap в UI нет (осознанно).
- Реальная проверка на YRC1000 — стенда нет.
