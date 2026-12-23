# Передача сессии

## Последняя завершённая работа (Sprint 06 — Робототехника, 3.5.0)

Коммиты:
- `5bd6fec` — MOVC/MOVS (круговые и сплайн-движения в INFORM):
  - `TrajectoryPoint.ArcKind` (`TrajectoryArcKind`: None/Circular/Spline);
  - `PostprocessorEngine.BuildPointList` отдаёт шаблону поле `arc`
    ("circular"/"spline"/"none");
  - `config/templates/yaskawa_inform.sbn`: `MOVC`/`MOVS` для дуг, `MOVL`
    иначе (Scriban 7: сравнение через `==`, не `eq`);
  - `Postprocessors.FormatYaskawaMotion(..., arcKind)` — `MOVC`/`MOVS` без
    зоны CNT (по DX100 у дуг `PL=`/`FINE=`);
  - `InformImporter.MotionRegex` + `ControllerProgramImporter` (ParseYaskawa
    и TryParseInform): `MOVC`→`MoveC`, `MOVS`→`MoveS`;
  - тесты `ControllerProgramImporterTests`: `ArcRoundTrip_MovcMovsExportThenImport`
    (экспорт→импорт→те же точки, зоны у дуг -1), `OldFormatJbi_MovcMovsParsed`.
- `42f4c09` — паспортные параметры GP-серии:
  - `RobotDefinition.RepeatabilityMm`/`MassKg` + парсинг `repeatability_mm`/
    `mass_kg` в `RobotLibrary`;
  - `robots.json`: GP7/GP25/GP50/GP180 — скорости осей °/с (S,L,U,R,B,T),
    повторяемость ISO 9283, масса, `spec_source` (официальные даташиты
    yaskawa.co.th); исправлены устаревшие скорости GP25 (было
    `[210,210,265,420,700,0]` с перепутанными B/T → официальные
    `[210,210,265,420,420,885]`);
  - тесты `JointLimitCycleTimeTests`: `RobotsJson_ParsesAxisSpeeds` (обновлён
    под официальные данные), `RobotsJson_ParsesRepeatabilityAndMass`.
- Версия **3.5.0** (`KengaCAD.csproj`), документация обновлена.

Проверки: ядро **497/497**, UI **89/89**, 4 smoke exit=0, build 0 ошибок,
CI (7 джобов) success. exe запускался — Responding=True (после проверки
остановлен).

Честно: паспортные скорости осей KUKA/ABB/Fanuc — UNKNOWN (публичные даташиты
не нормизируют их в °/с; сторонние агрегаторы расходятся). `HasJointSpeedLimits=false`
→ оценка времени по пути TCP. См. `KNOWN_ISSUES` п.6.

## Что делать дальше

Sprint 07 — этап 7 (4.0.0): симуляция (реальное время, ПЛК, конвейеры,
датчики, многороботность). См. `NEXT_TASK.md`.

## Предыдущая завершённая работа (Sprint 05 — Импорт/экспорт, 3.0.0)

- `5c504df` — DXF-полировки: экспорт слоёв (`NetDxfIO.Export(..., LayerManager?)`),
  `ImportDocument` со слоями, UI открытие/сохранение `.dxf` со слоями.
- `5389c30` — импорт старого .jbi (`TryParseInform`), честные отказы DWG/STEP
  (`ExternalCadConverterTests`).
- Версия 3.0.0.

## Что на диске (проверено)

- `KengaCAD.Core/`: `TrajectoryPoint.cs` (ArcKind), `Postprocessors.cs`,
  `PostprocessorEngine.cs`, `ControllerProgramImporter.cs`, `InformImporter.cs`,
  `RobotLibrary.cs` (RepeatabilityMm/MassKg), `PathBlending.cs`
- `KengaCAD/config/robots.json` — GP7/GP25/GP50/GP180 с паспортными данными
- `KengaCAD/config/templates/yaskawa_inform.sbn` — MOVC/MOVS
- `KengaCAD.Tests/`: `ControllerProgramImporterTests.cs`, `JointLimitCycleTimeTests.cs`
- `KengaCAD/KengaCAD.csproj` — 3.5.0

## Проверки пройдены (заход 23.12.2026)

- build `KengaCAD.slnx -c Release`: 0 ошибок
- `KengaCAD.Tests`: **497/497**
- `KengaCAD.Cad.Tests`: **89/89**
- 4 smoke (Yaskawa, Oem, Menu, Ux): exit=0
- exe: `Responding=True`

## С чего продолжать

- Sprint 07 — этап 7 (4.0.0): симуляция — реальное время, ПЛК, конвейеры,
  датчики, многороботность.
- Или RoboCAD-линия: автоповтор JOG, виртуальный ПЛК, MOVC в UI-редакторе
  траекторий (сейчас MOVC/MOVS только в экспорте/импорте INFORM).

## Что НЕ сделано (честно)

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