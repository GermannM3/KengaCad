# Передача сессии

## Последняя завершённая работа (Sprint 03 — Командная система, 2.8.0)

Коммиты:
- `df37e26` — командная система в ядре, командная строка через неё:
  - `KengaCAD.Core/Commands.cs` — `CommandContext` (документ, история, слой/цвет,
    `HitTest`), `InteractiveCommand` (конечный автомат: `OnPoint`/`OnEnter`/
    `OnCancel`/`OnNumber`, `Prompt`, `IsFinished`, `Points`, `LastMessage`),
    команды `LineCommand`, `CircleCommand`, `RectangleCommand`, `PolylineCommand`,
    `ArcCommand`, `TextCommand`, `MoveCommand`, `CopyCommand`; `CommandPoints`
    (разбор `0,0 100,0` / `0 0 100 0`).
  - `KengaCAD.Core/CommandRegistry.cs` — имя/алиасы → фабрика команды
    (`LINE`/`L`, `CIRCLE`/`C`, `POLYLINE`/`PL`, `MOVE`/`M`, …), `MarkImmediate`
    для UNDO/REDO/ZOOM/DELETE.
  - `KengaCAD.Core/CommandProcessor.cs` — `Process(text, ctx)`: разбор строки,
    подача точек команде, `CommandResult` (`Done`/`NeedsMorePoints`/`NoEffect`/`Unknown`).
  - `MainWindow.ProcessCommand` делегирует разбор ядру; `LINE 0,0 100,0` рисует
    линию сразу, без кликов. `KengaCAD.Tests/CommandSystemTests.cs` (47 тестов).
- `0a00a23` — рисование мышью через команды ядра:
  - `MainWindow._activeCommand`: лента (`SetCurrentCommand`) и командная строка
    (`ProcessCommand`) запускают одну и ту же интерактивную команду.
  - Удалены `_polylinePoints`/`_arcPoints`/`FinishPolyline`; превью, OSNAP,
    Enter/Esc и `StartSimulation` работают через `_activeCommand`.
- `35a37b2` — команды правки в ядре:
  - `RotateCommand`, `ScaleCommand`, `MirrorCommand`, `TrimCommand`,
    `ExtendCommand`, `FilletCommand` (+ алиасы `RO`/`SC`/`MI`/`TR`/`EX`/`F`);
    `CommandContext.HitTest` — поиск сущности под точкой (ставит UI).
  - `LastMessage` для статусной строки; числа в сообщениях — инвариантная культура.
  - Из `TryHandleEditCommand` убрано ~150 строк; мёртвые поля
    `_editBaseSet`/`_editBasePoint`/`_editRefEntity2` удалены.
- `7ee08ef` — размерные команды и TEXT через ядро:
  - `DimLinearCommand` (3 точки), `DimRadiusCommand` (окружность + выноска);
    `DIMLINEAR`/`DIM`, `DIMRADIUS`/`DR`.
  - UI: TEXT спрашивает строку после первой точки; в `TryHandleEditCommand`
    осталась только `INSERTBLOCK`; мёртвые `_dimPoints`/`_editRefEntity` удалены.
- Версия `KengaCAD.csproj` поднята до **2.8.0**.

## Что на диске (проверено)

- `KengaCAD.Core/`: `Commands.cs`, `CommandRegistry.cs`, `CommandProcessor.cs`
  (новые) + `CadEntities.cs`, `CadGeometry.cs`, `CadDocument.cs`,
  `DocumentHistory.cs`, `DocumentSerializer.cs`, `ProjectRecovery.cs`,
  `Geometry2D.cs`, `OsnapService.cs`, `Postprocessors.cs`, `MotionProfile.cs`,
  `MotionTimeline.cs`, `InformImporter.cs`, `ControllerProgramImporter.cs`,
  `ToolCalibration.cs`
- `KengaCAD.Tests/`: `CommandSystemTests.cs` (61 тест: разбор точек, реестр,
  все команды, отмена, алиасы, DIM/TEXT), `DocumentModelTests.cs`, `ProjectRecoveryTests.cs`
- `KengaCAD.Cad.Tests/`: `MainWindowCommandTests.cs` (12 тестов: командная строка,
  алиасы, слой/цвет, интерактивный режим, неизвестная команда, битые координаты,
  UNDO/REDO, лента → команда, DIMLINEAR, ROTATE, Esc), `MainWindowHistoryTests.cs`,
  `AssemblyInfo.cs`
- `KengaCAD/MainWindow.xaml.cs` — тонкий адаптер: `_activeCommand`,
  `_commandRegistry`/`_commandProcessor`/`_commandContext`, `HitTest = HitEntity`
- `KengaCAD/KengaCAD.csproj` — 2.8.0

## Проверки пройдены (заход 22.12.2026)

- build `KengaCAD.slnx -c Release`: 0 ошибок
- `KengaCAD.Tests`: **434/434**
- `KengaCAD.Cad.Tests`: **79/79**
- 4 smoke (Yaskawa, Oem, Menu, Ux): exit=0
- exe: `Responding=True`

## С чего продолжать

- Sprint 04 — CAD-ядро (2.9.0): размеры 3 видов, менеджер слоёв
  (видимость/заморозка/блокировка/стиль), OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT.
- Или RoboCAD-линия: `MOVC`/`MOVS`, автоповтор JOG, виртуальный ПЛК.

## Что НЕ сделано (честно)

- `DocumentTransaction` (мультшаговая транзакция с откатом по «порогу») —
  роль играет `CompositeCommand`.
- Слой/линии по слою (видимость, заморозка, стиль) — `Layer` у сущностей есть,
  UI его не показывает и не фильтрует.
- `InformImporter` (инструкции .jbi) в UI не задействован.
- Реальная проверка на YRC1000 — стенда нет.
- OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT, DXF-полировки, DWG, STEP — не сделаны.