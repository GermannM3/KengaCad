# Передача сессии

## Последняя завершённая работа (Sprint 02 — Документная модель, 2.7.0)

Коммиты:
- `5117081` — модель документа переехала в ядро:
  - `KengaCAD.Core/CadEntities.cs` — `EntityId`, `CadColor` (ARGB int, `Parse`/`NameOrHex`),
    `CadBounds`, `CadEntity` и наследники (`LineEntity`, `CircleEntity`, `RectangleEntity`,
    `PolylineEntity`, `ArcEntity`, `TextEntity`, `DimLinearEntity`, `DimRadiusEntity`,
    `CadBlockDefinition`) — всё без WPF/SkiaSharp.
  - `KengaCAD.Core/CadGeometry.cs` — перенос геометрических сервисов на `Point2D`/double.
  - `KengaCAD.Core/CadDocument.cs` — `EntityCollection` (список + индекс по `EntityId`,
    событие `Changed`, `Selected`, `SelectOnly`, `Snapshot`/`Restore`) и `CadDocument`.
  - `KengaCAD.Core/DocumentSerializer.cs` — формат `.kengacad` версии **3.0.0** и
    `DocumentMigration` (файлы 2.1.0 читаются тем же десериализатором, `Id` генерируется).
  - `KengaCAD/CadEntityRenderer.cs` — `CadRenderer`: адаптер ядра к Skia и WPF
    (`ToSk`/`ToCore`/`ToWpf`/`FromWpf`, `Draw`, `DrawAll`, `IsHit`).
  - Удалены дубли `KengaCAD/CadEntities.cs` и `KengaCAD/CadGeometry.cs`.
  - `CadDocumentIO.cs`, `NetDxfIO.cs`, `CadSnapGeometry.cs`, `PdfExporter.cs`,
    `TrajectoryBuilder.cs`, `MainWindow.xaml.cs` переведены на типы ядра.
- `5e5e734` — отмена через команды, а не снимками:
  - `MainWindow` держит `CadDocument _document` и `UndoRedoManager _history`;
    `_entities` — та же коллекция, что и в документе; `_blocks` — `document.Blocks`.
  - Все правки (LINE/CIRCLE/ARC/POLYLINE/RECTANGLE/MOVE/COPY/ROTATE/SCALE/MIRROR/
    TRIM/EXTEND/FILLET/TEXT/DIMLINEAR/DIMRADIUS/INSERTBLOCK/DELETE) идут через
    `AddEntityCommand` / `RemoveEntityCommand` / `EditEntityCommand` /
    `ReplaceEntityCommand` / `CompositeCommand`.
  - `EditEntityCommand` мутирует на месте и хранит честные «до»/«после»;
    `ReplaceEntityCommand` ищет позицию по `EntityId`, а не по ссылке.
  - `KengaCAD.Core/ProjectRecovery.cs` — автосохранение в
    `%LocalAppData%\KengaCAD\recovery` (атомарно: `.tmp` → `File.Move`),
    предложение восстановить при запуске, очистка после успешного открытия.
- Версия `KengaCAD.csproj` поднята до **2.7.0**.

## Что на диске (проверено)

- `KengaCAD.Core/`: `CadEntities.cs`, `CadGeometry.cs`, `CadDocument.cs`,
  `DocumentHistory.cs`, `DocumentSerializer.cs`, `ProjectRecovery.cs`,
  `Geometry2D.cs`, `Geometry2DServices.cs`, `OsnapService.cs`, `PathBlending.cs`,
  `Postprocessors.cs`, `PostprocessorEngine.cs`, `ProgramExporter.cs`,
  `MotionProfile.cs`, `MotionTimeline.cs`, `InformImporter.cs`,
  `ControllerProgramImporter.cs`, `ToolCalibration.cs`
- `KengaCAD/`: `CadEntityRenderer.cs`, `CadDocumentIO.cs`, `NetDxfIO.cs`,
  `CadSnapGeometry.cs`, `PdfExporter.cs`, `TrajectoryBuilder.cs`, `MainWindow.xaml{,.cs}`
- `KengaCAD.Tests/`: `DocumentModelTests.cs` (17 тестов: коллекция, команды,
  сериализация, миграция, цвета), `ProjectRecoveryTests.cs` (5 тестов)
- `KengaCAD.Cad.Tests/`: `MainWindowHistoryTests.cs` (3 теста: удаление через
  историю, «Новый» чистит историю, `_entities` == `document.Entities`),
  `AssemblyInfo.cs` — `DisableTestParallelization = true`
- `KengaCAD/KengaCAD.csproj` — 2.7.0
- `docs/audit/*`, `docs/development/*`, `AGENTS.md`, `ROADMAP.md`, `docs/MASTER_ROADMAP.md`

## Проверки пройдены (заход 22.12.2026)

- build `KengaCAD.slnx -c Release`: 0 ошибок
- `KengaCAD.Tests`: **373/373**
- `KengaCAD.Cad.Tests`: **67/67**
- 4 smoke (Yaskawa, Oem, Menu, Ux): exit=0
- exe: `Responding=True`

## Почему UI-тесты стали последовательными

Параллельный запуск классов тестов гонялся за `Application.Current.Resources` и
`System.IO.Packaging.PackagePart` (BAML грузится в общий ресурс). Симптом —
случайные `Collection was modified` и `Index was out of range` в
`MainWindow..ctor`. Лечится `[assembly: CollectionBehavior(DisableTestParallelization = true)]`.

## С чего продолжать

- Sprint 03 — командная система (2.8.0): команды как объекты с параметрами,
  палитра инструментов, конвейер разбора командной строки, `DocumentTransaction`.
- Или RoboCAD-линия: `MOVC`/`MOVS`, автоповтор JOG, виртуальный ПЛК.

## Что НЕ сделано (честно)

- `DocumentTransaction` (мультшаговая транзакция с сохранением на откат) не сделан —
  есть `CompositeCommand` и `UndoRedoManager`.
- Слой/линии по слою (линовидный стиль, видимость, заморозка) — нет: `Layer` есть у
  сущностей, но UI его не показывает и не фильтрует.
- `InformImporter` (инструкции .jbi) в UI не задействован.
- Реальная проверка на YRC1000 — стенда нет.
- OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT, DXF-полировки, DWG, STEP — не сделаны.