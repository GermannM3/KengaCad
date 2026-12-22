# Передача сессии

## Последняя завершённая работа (Sprint 05 — Импорт/экспорт, 3.0.0)

Коммиты:
- `5c504df` — DXF-полировки:
  - `NetDxfIO.Export(path, entities, LayerManager?)` — таблица слоёв DXF
    (имя, цвет, видимость, заморозка, блокировка, linetype, толщина →
    ближайшее стандартное значение, 0.5 мм → 0.50 мм);
  - `NetDxfIO.ImportDocument(path)` — DXF → `CadDocument` со слоями
    (`ImportDocument` восстанавливает `Color/Visible/Frozen/Locked/Linetype/
    Lineweight` в `LayerManager`);
  - `CadDocumentIO.ImportDxfDocument` / `ExportDxf(..., layers)`;
  - UI: открытие `.dxf` через `ImportDxfDocument` (слои в документе),
    сохранение `.dxf` со слоями документа;
  - тесты `DxfRoundTripTests` +2 (слой со свойствами; экспорт без
    LayerManager).
- `5389c30` — импорт программ и честные отказы:
  - `ControllerProgramImporter.TryParseInform(path, out program)` — старый
    формат .jbi (`//POS C00000=...` + `//INST MOVJ/MOVL/DOUT/TIMER`) →
    `ControllerProgram` (MoveJ/MoveL/Io/Wait, зоны CNTn→n, FINE→0);
  - UI «PRG→»: fallback на `TryParseInform`, если основной парсер не нашёл
    точки;
  - `ExternalCadConverterTests` (4): нет файла → null; есть файл, но нет
    ODA/FreeCAD → честный `null` без падения; `DependencyStatus` читаем;
  - STEP/IGES → STL уже был подключён с честным отказом
    (`CadImportHints.StepHint`) — проверено.
- Версия **3.0.0** (`KengaCAD.csproj`), документация обновлена.

Проверки: ядро **494/494**, UI **89/89**, 4 smoke exit=0, build 0 ошибок,
CI (7 джобов) success. exe запускался — Responding=True (после проверки
остановлен).

## Что делать дальше

Sprint 06 — этап 6 (3.5.0): робототехника. См. `NEXT_TASK.md`.

## Предыдущая завершённая работа (Sprint 04 — CAD-ядро, 2.9.0)

Коммиты:
- `48d43ef` — менеджер слоёв:
  - `KengaCAD.Core/LayerManager.cs` (новый): `CadLayer` (`Name`, `Visible`,
    `Frozen`, `Locked`, `Color`, `Linetype`, `Lineweight`, `Clone`, `Normalize`)
    и `LayerManager` (слой «0» всегда, `Current`, `All`, `Count`, `Get`,
    `Exists`, `Add`, `Remove`, `SetCurrent`, `Resolve`, `IsVisible` =
    `Visible && !Frozen`, `IsEditable` = `!Locked`, `VisibleEntities`, событие
    `Changed`, `IEnumerable<CadLayer>`).
  - `CadDocument.Layers`; формат `.kengacad` **3.1.0** (`CadLayerDto`,
    `Layers`/`CurrentLayer`); старые файлы получают слои по именам сущностей.
  - UI: комбобокс слоёв из `_document.Layers`, кнопки «Скрыть/Показать»,
    «Заморозить», «Блок»; скрытые/заблокированные не рисуются и не
    выбираются; перенос слоёв при открытии, сброс при «Новый».
  - `KengaCAD.Tests/LayerManagerTests.cs` (13), `MainWindowLayerTests.cs` (4).
- `b0d04bc` — OFFSET (`O`): `CadGeometry.OffsetEntity` (линия, окружность,
  дуга, прямоугольник, полилиния; `OffsetPolyline`), `OffsetCommand`,
  кнопка ленты. `OffsetTests.cs` (11).
- `fe2c2fe` — CHAMFER (`CHA`): `CadGeometry.TryChamferLines` (две линии +
  расстояние), `ChamferCommand` (один шаг отмены через `CompositeCommand`),
  кнопка ленты. `ChamferTests.cs` (7).
- `14c176f` — STRETCH (`S`): `CadGeometry.StretchEntity` (вершины внутри
  рамки сдвигаются, остальные стоят; line/polyline/rectangle/circle/arc/text/
  размеры), `StretchCommand` (рамка 2 точки + база + назначение), один шаг
  отмены, кнопка ленты. `StretchTests.cs` (7).
- `8b0e3fd` — ARRAY (`AR`): `CadGeometry.ArrayEntity` (сетка строки × столбцы
  с шагом dx/dy, оригинал остаётся), `ArrayCommand` (4 числа через
  `AcceptsNumbers`/`OnNumber`, один шаг отмены, выбор кликом при пустом
  выделении), `CommandPoints.ParseNumbers`, числовая ветка в
  `CommandProcessor`, ввод чисел в командной строке окна, кнопка ленты.
  `ArrayTests.cs` (9).
- `b7cf239` — PEDIT (`PE`): `CadGeometry.TryJoinLines` (цепочка отрезков по
  допуску, отклоняет разветвления и разрывы, определяет замкнутый контур),
  `PeditCommand` (клик/выделение, Enter — объединить в одну полилинию одним
  шагом отмены), кнопка «Объединить». `PeditTests.cs` (11).
- Версия `KengaCAD.csproj` поднята до **2.9.0**; CI: `build-android` пин
  SDK 9 через `global.json` (см. ниже).

## Что на диске (проверено)

- `KengaCAD.Core/`: `LayerManager.cs`, `Commands.cs`, `CommandRegistry.cs`,
  `CommandProcessor.cs`, `CadGeometry.cs` (+`OffsetEntity`, `TryChamferLines`,
  `StretchEntity`, `ArrayEntity`, `TryJoinLines`), `DocumentSerializer.cs`
  (3.1.0), `CadDocument.cs`
- `KengaCAD.Tests/`: `LayerManagerTests.cs` (13), `OffsetTests.cs` (11),
  `ChamferTests.cs` (7), `StretchTests.cs` (7), `ArrayTests.cs` (9),
  `PeditTests.cs` (11)
- `KengaCAD.Cad.Tests/`: `MainWindowLayerTests.cs` (4)
- `KengaCAD/MainWindow.xaml` — кнопки OFFSET, CHAMFER, STRETCH, ARRAY, PEDIT,
  LAYERVISIBLE, LAYERFREEZE, LAYERLOCK
- `KengaCAD/KengaCAD.csproj` — 2.9.0
- `.github/workflows/ci.yml` — `build-android`: шаг «Pin .NET SDK for MAUI»
  (global.json 9.0.100, rollForward latestFeature) перед установкой workload

## Проверки пройдены (заход 22.12.2026)

- build `KengaCAD.slnx -c Release`: 0 ошибок
- `KengaCAD.Tests`: **492/492**
- `KengaCAD.Cad.Tests`: **83/83**
- 4 smoke (Yaskawa, Oem, Menu, Ux): exit=0
- exe: `Responding=True`
- CI: прогон 22.12.2026 — все 7 джобов success (build-android починен пином SDK 9)

## С чего продолжать

- Sprint 05 — этап 5 (3.0.0): импорт/экспорт — DXF-полировки, DWG, STEP или
  честный отказ, импорт программ.
- Или RoboCAD-линия: `MOVC`/`MOVS`, автоповтор JOG, виртуальный ПЛК.

## Что НЕ сделано (честно)

- `DocumentTransaction` (мультишаговая транзакция) — роль играет `CompositeCommand`.
- `INSERTBLOCK` остался обработчиком окна, а не командой ядра.
- `OnNumber` в UI подключён только для команд с `AcceptsNumbers` (ARRAY).
- FILLET/CHAMFER — только для двух прямых линий.
- PEDIT — только JOIN (без опций «убрать вершину», «дуга»).
- Панель свойств слоя (стиль/цвет/тип линии по слою) не сделана: есть
  комбобокс и кнопки видимости/заморозки/блокировки.
- `InformImporter` (инструкции .jbi) в UI не задействован.
- Реальная проверка на YRC1000 — стенда нет.
- Визуальная проверка недоступна (скриншоты не работают).
