# Выполненные задачи

## Калибровка инструмента (TCP) по касаниям

- `KengaCAD.Core/ToolCalibration.cs`: 4-точечный метод. Для каждой зафиксированной
  позы фланца (позиция P и поворот R из FK) смещение инструмента считается как
  `d = Rᵀ·(N − P)`, где N — точка касания иглы; итог — среднее, а RMS-расхождение
  показывает, были ли касания в одной точке.
  Отказы: меньше 3 поз; позы почти не отличаются поворотом (< 5°) — вращать вокруг
  иглы не было, и результат был бы выдумкой.
- UI: `ToolCalibrationDialog` (координата иглы, «Зафиксировать позу», «Рассчитать»,
  имя инструмента, «Применить») и кнопка «TCP⚙» (Tag `CALIBTCP`) в риббоне;
  `ApplyToolCalibration` записывает систему инструмента в `_toolFrames` и выбирает её.
- Тесты: `ToolCalibrationTests` (5) — восстановление известного смещения,
  обнаружение сдвинутой иглы, отказ при малом числе поз и при отсутствии поворота,
  согласованность с реальным FK GP25; `MainWindowProgramImportTests` (2 UI-теста
  на кнопку и применение).

## Импорт программ всех брендов (KUKA/ABB/Fanuc/UR/Yaskawa)

- `KengaCAD.Core/ControllerProgramImporter.cs`: `TryParse/TryParseText` →
  `ControllerProgram { Brand, Waypoints }`. Бренд определяется по расширению
  (`.krl/.src`, `.mod`, `.ls`, `.urp`, `.jbi`).
  - KUKA KRL: `PTP/LIN {X..,Y..,Z..,A..,B..,C..}` → Rx=C, Ry=B, Rz=A.
  - ABB RAPID: `MoveJ/MoveL [[x,y,z],[q1..q4],...]` → кватернион → углы Эйлера
    (`QuaternionToEuler`, обратная к `TrajectoryPoint.Quaternion`).
  - Fanuc TP: секция `/POS` `P[n:"name"]{ X/Y/Z = .. mm, W/P/R = .. deg }`.
  - UR Script: `movel(p[x,y,z,rx,ry,rz], ...)` — метры→мм, радианы→градусы.
  - Yaskawa INFORM: секция `//POS` `Cxxxxx=x,y,z,rx,ry,rz`.
- UI: кнопка «JBI→» заменена на «PRG→» (Tag `IMPORTPRG`, `ImportControllerProgram`):
  один диалог на все форматы; точки заменяют `_programWaypoints`.
- Исправлен баг шаблона `ur_script.sbn`: ориентация писалась в градусах, а UR
  ждёт радианы (в `ProgramExporter.WriteUr` было уже верно) — теперь радианы,
  round-trip экспорт→импорт сходится.
- Тесты: `ControllerProgramImporterTests.cs` (17) — round-trip для 5 брендов,
  рукописный текст каждого диалекта, бренд по расширению, кватернион, операции
  (MoveJ/MoveL/IO/WAIT) для всех 5 брендов; 333 всего.
- Операции: `ControllerProgram.Operations` — MoveJ/MoveL (со ссылкой на точку),
  IO (IoChannel/IoValue), WAIT (WaitMs). Скорости из V=/v=/speed/$VEL.CP.
  UI (`ApplyImportedProgram`) заполняет и точки, и операции.
- Зоны при импорте сохраняются: `ProgramOperation.ZonePercent` (0 — точно, <0 — не
  задана). Импорт: Yaskawa `CNTn`/`FINE`, KUKA `C_DIS`, ABB `zN`(N·2)/`fine`,
  Fanuc `CNTn`/`FINE`, UR `r=` → процент от расстояния до следующей точки.
  `ProgramExporter.CellBlendMap` отдаёт приоритет явной зоне операции над общей
  настройкой; в Yaskawa-экспорте первая операция сохранена как `MOVL`, если у неё
  явно задана зона (раньше подход всегда превращался в MOVJ — потеря данных).
- UI-тесты: `MainWindowProgramImportTests` (3) — кнопка PRG→ в риббоне,
  `ApplyImportedProgram` заполняет точки/операции/сетку, реальный .jbi проходит
  экспорт → импорт → сетка.

## Зоны в программе ячейки (ProgramExporter) — вместо зашитых констант

- `ProgramExporter.Export` получил `blendPercent`/`exactPoints`; зоны считает
  `CellBlendMap` по линейным движениям MoveL (MoveJ — всегда точный), правило
  `PathBlending.ForContour` (первое/последнее линейное и принудительные — точные).
- KUKA: `C_DIS` только при зоне (раньше всегда); ABB: `zN`/`fine` (раньше `z50`);
  Fanuc: `CNTn`/`FINE` (раньше `CNT100`); UR: `r`-радиус в метрах (раньше не было);
  Yaskawa: `CNTn`/`FINE` (раньше не было). IO/WAIT сохранены.
- Исправлен баг `WriteYaskawa`: номер последней точки сравнивался с растущим
  `points.Count`, из-за чего зона ставилась не той точке; сборка теперь в два прохода.
- `Postprocessors.FormatFanucZone` → общий `FormatCntZone` (шкала Yaskawa/Fanuc).
- `MainWindow.WriteShopProgramToPath` передаёт `blendPercent` и в ветку программы.
- Тесты: `ProgramExporterBlendTests.cs` (12) — 316 всего в `KengaCAD.Tests`.

## Импорт программ Yaskawa INFORM (.jbi) — обратный ход OLP

- `KengaCAD.Core/InformImporter.cs`: `InformImporter.TryParse/TryParseText` →
  `InformJob { Name, Waypoints, Instructions }`, `InformInstruction { Kind, Raw,
  PointIndex, Speed, SpeedJ, Zone }`. Разбирает `//NAME`, `//POS` (Cxxxxx=...),
  `//INST` (MOVJ/MOVL/DOUT/TIMER/NOP, неизвестные — `OTHER`).
- UI: кнопка «JBI→» (Tag `IMPORTJBI`) → `MainWindow.ImportInformProgram()`:
  точки программы заменяют `_programWaypoints` (как импорт CSV).
- Тесты: `InformImporterTests.cs` (9) — round-trip экспорт→импорт (координаты,
  MOVJ-подход, зоны CNT20/FINE), имя, DOUT/TIMER, неизвестные инструкции,
  скорость V/VJ, пустой файл/отсутствующий файл.
- Честно: зоны/IO/WAIT из импортированного файла в траекторию не переносятся;
  другие бренды (KUKA/ABB/Fanuc/UR) не импортируются.

## Зоны непрерывного пути для всех брендов (после Sprint 01)

- `PathBlending` используется не только у Yaskawa: `Postprocessors` получили
  параметры `blendPercent`/`exactPoints` для KUKA KRL, ABB RAPID, Fanuc TP,
  UR Script; правила — первая/последняя точка и принудительные точки всегда точные.
- Диалекты: Yaskawa `CNTn`, KUKA `C_DIS` (вкл/выкл), ABB `zN`/`fine`,
  Fanuc `CNTn`/`FINE`, UR `r`-радиус (процент от расстояния до следующей точки).
- Scriban-шаблоны всех 5 брендов переведены на `blends[pt.i].*`.
- `MainWindow.WriteShopProgramToPath` передаёт зону из «Цеха» всем брендам.
- Тесты: 8 новых в `ExportTests.cs` (295 всего в `KengaCAD.Tests`).

## Sprint 01 (2.6.1)

- Симуляция по реальному времени: `MotionTimeline` (`KengaCAD.Core`) считает момент
  прохождения каждого шага при трапецеидальном профиле (разгон/плато/торможение,
  тот же профиль, что в `MotionProfile.TravelTime` и в оценке времени цикла).
  `ExecutionFrame.TimeMs` заполняется в `BuildExecutionFrames`: WAIT — ровно заданные
  миллисекунды, MoveL — по скорости и ускорению операции, MoveJ — прежний темп 50 мс/кадр.
  `SimTimer_Tick` показывает кадры по часам (`Stopwatch`), события WAIT/IO/MOVE
  проигрываются по одному разу при прохождении кадра; интервал таймера 15 мс.
  7 тестов `MotionTimelineTests.cs` + 4 UI-теста `MainWindowSimulationTimingTests.cs`.
  Продолжение: время MoveJ берётся из паспортных скоростей осей (`MotionProfile.JointTravelTime`),
  а темп воспроизведения переключается в риббоне вкладки «Симуляция» (0.25×…4×,
  `SimSpeedComboBox` → `_simSpeedFactor`, время накапливается инкрементом).
- Аудит подсистем: `docs/audit/*.md` (12 документов) — фактические статусы, без
  прикрас.
- Геометрическое ядро 2D в `KengaCAD.Core`:
  `Geometry2D.cs` (Point2D, Vector2D, Segment2D, Circle2D, Arc2D, BoundingBox2D,
  Transform2D, GeometryTolerance) и `Geometry2DServices.cs` (DistanceService,
  ProjectionService, IntersectionService). 17 тестов.
- Настоящий OSNAP: `OsnapService.cs` (8 видов привязок с приоритетом, допуск,
  пересечения между сущностями и самопересечения полилинии),
  `CadSnapGeometry.cs` (адаптер сущностей), `MainWindow.SnapToPoint` переведён
  на OSNAP, статус-строка показывает тип привязки. 15 + 9 тестов.
- xUnit-тесты в CI: job `test-core` и `test-ui`.
- Версия 2.6.0 → 2.6.1.

## Ранее (до Sprint 01)

- Teach-пульт (SERVO, E-Stop, MANUAL/PLAY, deadman, JOG %) — 2.6.0.
- Клик-политика 3D-сцены (`SceneClickPolicy`), `FitViewToContent`.
- Зоны `CNT` в INFORM, `PathBlending` (первая/последняя точка всегда FINE).
- Контурная CAM: `ContourToolpath`, `ContourOffset`, `WorkplaneToolpath`.
- Кинематика: FK/IK/reach/сингулярности; коллизии AABB/OBB/sweep/self/robot-robot.
- Постпроцессоры 5 брендов (Scriban + fallback).

## Документная модель в ядре (Sprint 02, 2.7.0)

- `KengaCAD.Core/CadEntities.cs`: `EntityId`, `CadColor`, `CadBounds`, `CadEntity`
  и наследники (`LineEntity`, `CircleEntity`, `RectangleEntity`, `PolylineEntity`,
  `ArcEntity`, `TextEntity`, `DimLinearEntity`, `DimRadiusEntity`), `CadBlockDefinition`.
- `KengaCAD.Core/CadGeometry.cs`: геометрия 2D-сущностей на `Point2D`/double.
- `KengaCAD.Core/CadDocument.cs`: `EntityCollection` (индекс по `EntityId`, выбор,
  `Changed`) и `CadDocument` (сущности, блоки, путь, `IsDirty`).
- `KengaCAD.Core/DocumentHistory.cs`: `AddEntityCommand`, `RemoveEntityCommand`,
  `EditEntityCommand`, `ReplaceEntityCommand`, `CompositeCommand`, `UndoRedoManager`.
- `KengaCAD.Core/DocumentSerializer.cs`: `.kengacad` версии 3.0.0, `DocumentMigration`
  (2.1.0 → 3.0.0: у сущностей появляются `Id`).
- `KengaCAD.Core/ProjectRecovery.cs`: атомарное автосохранение в
  `%LocalAppData%\KengaCAD\recovery`, восстановление при запуске.
- `KengaCAD/CadEntityRenderer.cs`: `CadRenderer` — адаптер модели к Skia/WPF.
- `MainWindow`: правки идут через `UndoRedoManager`; `_entities` — коллекция документа.
- Тесты: `DocumentModelTests` (17), `ProjectRecoveryTests` (5),
  `MainWindowHistoryTests` (3); UI-тесты идут последовательно (`AssemblyInfo.cs`).

## Командная система в ядре (Sprint 03, 2.8.0)

- `KengaCAD.Core/Commands.cs`: `CommandContext` (документ, история, слой/цвет,
  `HitTest`), `InteractiveCommand` (конечный автомат `OnPoint`/`OnEnter`/`OnCancel`/
  `OnNumber`, `Prompt`, `IsFinished`, `Points`, `LastMessage`), команды рисования
  (`LineCommand`, `CircleCommand`, `RectangleCommand`, `PolylineCommand`, `ArcCommand`,
  `TextCommand`), правки (`MoveCommand`, `CopyCommand`, `RotateCommand`, `ScaleCommand`,
  `MirrorCommand`, `TrimCommand`, `ExtendCommand`, `FilletCommand`), размерные
  (`DimLinearCommand`, `DimRadiusCommand`), `CommandPoints` (разбор `0,0 100,0`).
- `KengaCAD.Core/CommandRegistry.cs`: имя и алиасы → фабрика команды
  (`LINE`/`L`, `CIRCLE`/`C`, `RECTANGLE`/`REC`, `POLYLINE`/`PL`, `ARC`/`A`,
  `TEXT`/`T`, `MOVE`/`M`, `COPY`/`CO`, `ROTATE`/`RO`, `SCALE`/`SC`, `MIRROR`/`MI`,
  `TRIM`/`TR`, `EXTEND`/`EX`, `FILLET`/`F`, `DIMLINEAR`/`DIM`, `DIMRADIUS`/`DR`),
  `MarkImmediate` для UNDO/REDO/ZOOM/DELETE.
- `KengaCAD.Core/CommandProcessor.cs`: `Process(text, ctx)` → `CommandResult`
  (`Done`/`NeedsMorePoints`/`NoEffect`/`Unknown`); `LINE 0,0 100,0` рисует линию
  из командной строки без кликов.
- `MainWindow`: `_activeCommand` — лента и командная строка запускают одну и ту же
  команду ядра; превью, OSNAP, Enter/Esc и `StartSimulation` работают через неё.
  Удалены `_polylinePoints`, `_arcPoints`, `FinishPolyline`, `_editBaseSet`,
  `_editBasePoint`, `_editRefEntity2`, `_dimPoints`, `_editRefEntity`;
  `TryHandleEditCommand` оставлен только для `INSERTBLOCK`.
- Тесты: `CommandSystemTests` (61), `MainWindowCommandTests` (12).

## CAD-ядро: слои и команды правки (Sprint 04, 2.9.0)

- `KengaCAD.Core/LayerManager.cs`: `CadLayer` (имя, видимость, заморозка,
  блокировка, цвет, тип линии, толщина) и `LayerManager` (слой «0» всегда,
  текущий слой, `Add`/`Remove`/`Get`/`Exists`/`SetCurrent`, `IsVisible`,
  `IsEditable`, `VisibleEntities`, событие `Changed`).
- `CadDocument.Layers`; `DocumentSerializer` — формат **3.1.0**
  (`CadLayerDto`, `Layers`, `CurrentLayer`); старые файлы получают слои по
  именам сущностей.
- UI: комбобокс слоёв из `_document.Layers`, кнопки «Скрыть/Показать»,
  «Заморозить», «Блок»; скрытые и заблокированные сущности не рисуются и не
  выбираются; слои переносятся при открытии файла и сбрасываются при «Новый».
- `KengaCAD.Core/CadGeometry.cs`: `OffsetEntity` (линия, окружность, дуга,
  прямоугольник, полилиния), `TryChamferLines`, `StretchEntity` (вершины внутри
  рамки), `ArrayEntity` (сетка строки × столбцы), `TryJoinLines` (цепочка
  отрезков в одну полилинию, отказ на разветвлениях и разрывах).
- `KengaCAD.Core/Commands.cs`: `OffsetCommand` (`O`), `ChamferCommand` (`CHA`),
  `StretchCommand` (`S`), `ArrayCommand` (`AR`, числа через `AcceptsNumbers`/
  `OnNumber`), `PeditCommand` (`PE`, Enter — объединить). `CommandProcessor`
  получил числовую ветку; `CommandPoints.ParseNumbers`.
- UI: кнопки ленты OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT; ввод чисел в командной
  строке для команд с `AcceptsNumbers`.
- Тесты: `LayerManagerTests` (13), `OffsetTests` (11), `ChamferTests` (7),
  `StretchTests` (7), `ArrayTests` (9), `PeditTests` (11),
  `MainWindowLayerTests` (4). Итого ядро 492, UI 83.

## Импорт/экспорт: DXF-слои, честные отказы, старый .jbi (Sprint 05, 3.0.0)

- `NetDxfIO.Export(path, entities, LayerManager?)` — таблица слоёв DXF:
  имя, цвет, видимость, заморозка, блокировка, linetype (добавляется в
  `Linetypes`), толщина (ближайшее стандартное значение, 0.5 мм → 0.50 мм).
- `NetDxfIO.ImportDocument(path)` — DXF → `CadDocument` со слоями:
  `Color/Visible/Frozen/Locked/Linetype/Lineweight` восстанавливаются в
  `LayerManager`; слой «0» присутствует всегда.
- `CadDocumentIO.ImportDxfDocument` / `ExportDxf(..., layers)`; UI: открытие
  `.dxf` через `ImportDxfDocument`, сохранение `.dxf` со слоями документа.
- `ControllerProgramImporter.TryParseInform(path, out program)` — старый
  формат .jbi (`//POS C00000=...` + `//INST MOVJ/MOVL/DOUT/TIMER`) →
  `ControllerProgram` (MoveJ/MoveL/Io/Wait; зоны CNTn→n, FINE→0).
- UI «PRG→»: fallback на `TryParseInform`, если основной парсер не нашёл
  точки (старые .jbi теперь импортируются).
- `ExternalCadConverterTests` (4): нет файла → null; файл есть, но нет
  ODA/FreeCAD → честный `null` без падения; `DependencyStatus` читаем.
- Тесты: ядро +2 (494), UI +6 (89). Round-trip DXF со слоями —
  `LayerProperties_SurviveExportImport`, `LayerWithoutManager_DoesNotBreakExport`.
