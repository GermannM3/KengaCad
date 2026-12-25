# Передача сессии

## Последняя завершённая работа (Sprint 11 — «одна программа вместо двух»: PEDIT/ARRAY и синхронный документ)

Закрыто (проверки: ядро **716/716**, UI **117/117**, 4 smoke exit=0, exe Responding=True):

### Шаг 5 — PEDIT полный + ARRAY круговой/по траектории (коммит `a2a30e7`)

- **`PolylineEntity.Width`** — глобальная ширина полилинии (PEDIT Width), мм.
  CloneCore копирует; сериализация `.kenga` (CadEntityDto.Width); DXF
  (StartWidth/EndWidth вершин при экспорте и импорте); рендер
  (DrawPolyline: stroke = Width, иначе 3/2 при выделении).
- **`CadGeometry.ArrayPolar(entity, center, count, fillAngleDeg, rotateCopies)`** —
  круговой массив: полный круг → шаг 360/count, частичный → fill/(count−1);
  rotateCopies=true → поворот вокруг центра, false → орбита без поворота.
- **`CadGeometry.PointOnPath(path, distance)`** / **`PathLength(path)`** /
  **`ArrayAlongPath(entity, path, count)`** — позиция и угол на ломаной,
  копии по траектории с поворотом по касательной.
- **Команды**: `POLARARRAY`/`PA`/`ARRAYPOLAR`, `PATHARRAY`/`PATH`
  (реестр, AcceptsNumbers, один шаг отмены через CompositeCommand).
- **PEDIT полный**: JOIN (отрезки → полилиния), CLOSE (переключает IsClosed
  выделенных полилиний), WIDTH (число → ширина). Подключены в UI
  (роутинг, SetCurrentCommand, статусы, Is2DDraftingCommand).
- **Тесты**: `KengaCAD.Tests/PolarPathArrayTests.cs` (14),
  `DxfRoundTripTests.Polyline_WidthSurvives`.

### Шаг 6 — синхронный документ: чертёж ↔ траектория ↔ постпроцессор (коммит `59b298b`)

- **`CadDocument.ProgramWaypoints` / `ProgramOperations`** — программа движений
  живёт в документе вместе с чертежом и сериализуется в `.kengacad`.
- **`DocumentSerializer` v3.2.0**: CadDocumentDto.ProgramWaypoints/
  ProgramOperations; старые файлы (3.1.0) читаются с пустой программой.
- **UI-синхронизация**: `SyncProgramToDocument()` / `SyncProgramFromDocument()`
  в MainWindow; вызывается при построении программы из контура, добавлении/
  правке/очистке точек и операций, импорте JSON/CSV/программы контроллера,
  обходе, загрузке сцены, открытии документа и перед сохранением.
  «Новый чертёж» очищает программу.
- **Тесты**: `KengaCAD.Tests/SynchronizedDocumentTests.cs` (5),
  `MainWindowContourPipelineTests.BuildProgramSyncsProgramIntoDocument`.

Следующий шаг: solid B-Rep, сборки в UI, панель свойств слоя, плагины/лицензия
в WPF-окне. См. `NEXT_TASK.md`.

## Предыдущая завершённая работа (Sprint 10 — «ещё 10%», часть 2: MTEXT и размеры)

Закрыто (проверки: ядро 692/692, UI 111/111, 4 smoke exit=0, exe Responding=True):

- **MTextEntity**: многострочный текст (Position, Text с `\n`, Height, Width),
  `Lines`, GetBounds/HitTest; команда `MTEXT`/`MT` (строки через `|`), кнопка «МТекст» в ленте.
- **DimDiameterEntity** + команда `DIMDIAMETER`/`DDI` (окружность → выноска, текст «Ø{d}»),
  кнопка «Диаметр».
- **DimAngularEntity** + команда `DIMANGULAR`/`DAN` (вершина, две точки на лучах, угол 0..360°),
  кнопка «Угол».
- **DIMALIGNED** — алиас к существующему `DIMLINEAR` (DimLinearEntity — аналог AlignedDimension).
- **Рендер**: DrawMText (построчно), DrawDimDiameter (линия через центр + выноска),
  DrawDimAngular (лучи + дуга + градусы); hit-test для всех трёх.
- **Move/Scale** в `CadGeometry` для MTextEntity/DimDiameterEntity/DimAngularEntity.
- **Сериализация** `.kenga` (ToDto/FromDto): MTEXT, DIMDIAMETER, DIMANGULAR.
- **DXF (netDxf)**: экспорт/импорт MText (`\P` ↔ `\n`, RectangleWidth),
  DiametricDimension, Angular3PointDimension; 3 round-trip теста в `DxfRoundTripTests`.
- **MenuSmoke**: теги MTEXT, DIMDIAMETER, DIMANGULAR добавлены.
- **Тесты ядра**: `KengaCAD.Tests/MTextAndDimsTests.cs` (12 тестов).
- **README**: строка «Аннотации» в матрице и в разделе v5.0.0, 692+111 тестов.

Следующий шаг: нативный DWG, solid B-Rep, UI-диалоги CAM, сборки в UI, панель свойств слоя. См. `NEXT_TASK.md`.

## Предыдущая завершённая работа (Sprint 10 — «ещё 10%», часть 1)

Закрыто (проверки: ядро 680/680, UI 108/108, 4 smoke exit=0, exe Responding=True):

- **DXF round-trip для новых типов**: `NetDxfIO` экспорт/импорт Ellipse
  (центр+полуоси+поворот), Spline (контрольные точки), Hatch (граница +
  линии), размеры; импорт Insert + таблица блоков DXF → CadBlockDefinition;
  экспорт BlockReferenceEntity → Insert + блок (параметр `blocks` в
  `Export`/`ExportDxf`). 5 тестов round-trip в `DxfRoundTripTests`.
- **Эллипсы/сплайны/штриховка**: сущности + команды (ELLIPSE/SPLINE/HATCH,
  реестр, кнопки в ленте), рендер (эллипс 64 сегмента, сплайн Sample(16),
  штриховка с клипом по границе), Move/Scale для новых типов.
- **Блоки**: `BlockReferenceEntity` + `CadBlockDefinition`; резолв в
  `CadRenderer.BlockResolver` (рендер и hit-test реальных сущностей блока
  с учётом сдвига/поворота/масштаба; fallback — крест).
- **Листы и печать**: `Sheet`/`SheetFormat` (A0–A4) в `CadDocument`,
  `PdfExporter.ExportSheet` (рамка 10 мм + штамп 180×60 мм: Title, М,
  Author, Формат, Number, W×H); `ExportPdfDrawing` в UI использует лист.
- **EXTRUDE 3D**: эллипс (64 сегмента) и сплайн (Sample(16), только
  замкнутый) → `ExtrudeClosedPolyline`.
- **MenuSmoke**: новые теги в списке обрабатываемых.
- **README**: версия 5.0.0, новые фичи, матрица возможностей, 4 smoke,
  структура репозитория; жёсткие версии в командах → плейсхолдеры.

Следующий шаг: нативный DWG, solid B-Rep, UI-диалоги CAM, MTEXT/размеры
(DIMALIGNED/DIMANGULAR/DIMDIAMETER), панель свойств слоя. См. `NEXT_TASK.md`.

## Предыдущая завершённая работа (Sprint 09 — закрытие этапа 9, версия 5.0.0)

Этап 9 (5.0.0, Enterprise) **закрыт**:

- Плагины: `IPlugin`/`PluginContext`/`PluginInfo`/`PluginHost` в
  `KengaCAD.Core/Plugins.cs` — загрузка .dll из каталога, регистрация команд
  в `CommandRegistry`, ошибка плагина не ломает остальные.
- SDK: `KengaCadSdk` (Version 5.0.0, PluginApiVersion 1), пример плагина
  `tools/ExamplePlugin` (команда `HELLO`).
- Python API: `ScriptSession` (документ + история + `CommandProcessor`),
  `PythonApiGenerator` → модуль `kengacad.py`, консольный раннер
  `tools/KengaScript` (`--script <файл|->`, `--plugins <каталог>`,
  JSON camelCase, документ сохраняется между вызовами).
- Корпоративная лицензия: `LicenseValidator`/`LicenseGenerator`/
  `LicenseService` в `KengaCAD.Core/Licensing.cs` — ECDSA P-256 (ES256),
  base64url, срок действия, редакции Community/Professional/Enterprise,
  offline-активация.
- Версия поднята: `KengaCAD.csproj` → **5.0.0**, заголовок окна → «v5.0.0»,
  `AGENTS.md` → 5.0.0.
- Документация: `ROADMAP.md` (5.0.0 ✅, все этапы пройдены), `MASTER_ROADMAP.md`
  (этапы 0–9 завершены), `CURRENT_STATE.md` (756 тестов, статусы плагинов и
  лицензии), `FEATURE_MATRIX.md` (итоговая оценка), `CURRENT_SPRINT.md`
  (Sprint 09 завершён), `NEXT_TASK.md` («ещё 10%»).
- Проверки: ядро **654/654**, UI **102/102**, 4 smoke exit=0,
  KengaScript + плагин проверены вживую.

Дальше — «ещё 10%» по согласованию с владельцем. См. `NEXT_TASK.md`.

## Предыдущая завершённая работа (Sprint 08 — закрытие этапа 8, версия 4.5.0)

Этап 8 (4.5.0, 3D/CAM/параметрика) **закрыт**:

- Версия поднята: `KengaCAD.csproj` → **4.5.0** (Version/AssemblyVersion/
  FileVersion/InformationalVersion), заголовок окна → «v4.5.0» (был v2.5.0).
- Документация: `ROADMAP.md` (4.5.0 ✅, фокус → Sprint 09), `MASTER_ROADMAP.md`
  (этапы 0–8 завершены), `CURRENT_STATE.md` (статусы 3D/CAM/сборок/параметрики,
  728 тестов, разрывы), `FEATURE_MATRIX.md`, `KNOWN_ISSUES.md` (п. 2 — OCCT
  отказ, п. 19 — сборки), `AGENTS.md` (версия, 626 тестов).
- Итог этапа: параметрика 2D (Constraint/ConstraintSolver + 6 кнопок UI),
  3D-срезы (MeshSlicer), CAM по слоям (LayerCamToolpath + кнопка «CAM слои»,
  коррекция на радиус, even-odd), сборки (Assembly/AssemblySolver),
  полигональный B-Rep (PolygonalBrep); OCCT — честный отказ.
- Проверки: ядро **626/626**, UI **102/102**, 4 smoke exit=0, exe Responding=True.

Следующий этап — 9 (5.0.0 Enterprise): плагины, SDK, Python API,
корпоративная лицензия. См. `NEXT_TASK.md`.

## Предыдущая завершённая работа (Sprint 08 — полигональный B-Rep, 4.0.0)

Модуль **`PolygonalBrep`** (`KengaCAD.Core/PolygonalBrep.cs`, namespace `KengaCAD.Core`):

- `FromMesh(MeshData, tol)` — топология поверх треугольного mesh: вершины
  (дедупликация с допуском), уникальные рёбра, грани (треугольники).
- Проверки: `IsClosed()` (каждое ребро ровно 2 грани), `IsManifold()` (≤ 2 граней
  на ребро).
- Метрики: `SignedVolume()`/`Volume()` (мм³), `SurfaceArea()` (мм²).
- `Merge(a, b)` — объединение топологий двух B-Rep (без boolean-операций).
- **7 тестов ядра** (`PolygonalBrepTests`): топология куба (8/18/12),
  замкнутость/manifold, объём 1000, площадь 600, открытый треугольник
  (не closed, но manifold), дедупликация вершин, слияние двух кубов (объём 2000).

Честно: это **полигональный** B-Rep (топология поверх mesh), а не solid B-Rep
с NURBS-поверхностями. OCCT не интегрирован: нативных бинарников OCCT в
офлайн-контуре нет, NuGet-пакета под .NET 8 не найдено (только официальные
C++-примеры Open-Cascade-SAS, требующие нативной библиотеки). Boolean-операций
и NURBS-поверхностей нет.

Проверки: ядро **626/626**, UI **102/102**, 4 smoke exit=0, build 0 ошибок.
exe — Responding=True.

## Предыдущая завершённая работа (Sprint 08 — сборки в ядре, 4.0.0)

Модуль **`Assembly`/`AssemblySolver`** (`KengaCAD.Core/Assembly.cs`, namespace
`KengaCAD.Core`, собственные типы `Point3`/`Vector3`/`Quat` — без конфликта с WPF):

- `AssemblyPart`: mesh + `Position` + `Rotation` (Quat) + `Anchor` (локальная точка
  привязки) + `Axis` (локальный вектор); `WorldPoint`/`WorldAnchor`/`WorldAxis`/
  `WorldVertices`/`RotateAround`.
- `AssemblyConstraint`: `Coincident` (совпадение точек), `Distance` (расстояние),
  `Parallel`/`Perpendicular` (векторы направлений деталей).
- `AssemblySolver.Solve`: проекционный метод — позиционные ограничения решаются
  симметричным сдвигом деталей на половину ошибки, ориентационные — вращением
  вокруг оси (Parallel: угол между векторами; Perpendicular: подбор угла,
  чтобы dot(a,b)=0; коллинеарные — поворот на 90°).
- **9 тестов ядра** (`AssemblySolverTests`): пустая сборка, Coincident, Distance,
  Parallel, Perpendicular, RotateAround (pivot неподвижен), Quat.Rotate,
  конфликтующие ограничения (не сходится), WorldVertices.

Честно: в UI не подключено; закреплений деталей нет (все двигаются симметрично);
проверок коллизий/пересечений между компонентами нет.

Проверки: ядро **619/619**, UI **102/102**, 4 smoke exit=0, build 0 ошибок.
exe — Responding=True.

## Предыдущая завершённая работа (Sprint 08 — CAM по слоям в UI, 4.0.0)

Команда **CAM слои** в ленте (`CAMLAYERS` → `BuildLayerCam`) подключена к 3D-сцене:

- `MeshDataConverter.FromMeshGeometry3D(MeshGeometry3D)` — обратная конвертация
  WPF-меша в платформенно-независимый `MeshData` ядра.
- `BuildLayerCam`: берёт первый `WorkcellObject` типа `ImportedMesh` с `CollisionMesh`,
  сдвигает вершины в мировые координаты (тот же сдвиг, что при импорте визуала),
  вызывает `LayerCamToolpath.Build` с параметрами по умолчанию (шаг по Z 2 мм,
  шаг контура 2 мм, безопасная высота 10 мм, радиус 0), рисует траекторию
  трубками (`AddTube`) в `CamOverlay3D` — отдельный `ModelVisual3D` в XAML.
- `RemoveCamVisual` очищает `CamOverlay3D`; вызывается из `ClearWorkcell`.
- **3 новых UI-теста** (`MainWindowLayerCamTests`): без модели — подсказка и пустой
  overlay; с мешем-кубом — визуал и статус «CAM:»; повторный запуск заменяет визуал,
  не удваивает.
- Кнопка «CAM слои» в панели «Симуляция» (рядом с «ПЛК»).

Честно: параметры слоёв (2/2/10/0 мм) захардкожены — диалога настроек нет;
выбора модели нет (берётся первая ImportedMesh); направление обхода не выбирается;
вложенность по первой точке контура.

Проверки: ядро **610/610**, UI **102/102**, 4 smoke exit=0, build 0 ошибок.
exe — Responding=True.

## Предыдущая завершённая работа (Sprint 08 — различение внешних/внутренних контуров CAM, 4.0.0)

`LayerCamToolpath.Build` различает внешний контур и отверстие по вложенности
(even-odd rule) и смещает контур **в пустоту** на радиус фрезы:

- `IsOuterContour(contours, contour)` — чётное число вложений других контуров
  слоя = внешний контур (граница детали); нечётное = отверстие.
- `PointInContour(p, contour)` — ray-casting (point-in-polygon).
- Внешний контур → смещение наружу (+R), отверстие → внутрь (−R):
  траектория центра фрезы всегда в пустоте, фреза касается стенки.
- **3 новых теста ядра** (итого 17 в `LayerCamToolpathTests.cs`):
  PointInContourDetectsInside, IsOuterContourEvenOddRule,
  ToolRadiusOffsetsHoleInward (труба: без радиуса точки на границе 0/2/8/10,
  с радиусом 1 есть точка строго внутри отверстия).

Честно: вложенность считается по первой точке контура; для контуров с
самопересечениями или совпадающими вершинами результат может быть неверным.
В UI не подключено.

Проверки: ядро **610/610**, UI **99/99**, 4 smoke exit=0, build 0 ошибок.
exe — Responding=True.

## Предыдущая завершённая работа (Sprint 08 — коррекция CAM на радиус фрезы, 4.0.0)

`LayerCamToolpath.Build` получил параметр `toolRadiusMm`:

- При `toolRadiusMm > 0` контур слоя смещается **наружу** на радиус через
  существующий `ContourOffset.Offset` (miter-стыки, авто-направление «наружу»
  по знаку площади) — траектория центра фрезы идёт снаружи контура модели,
  чтобы фреза радиуса R резала по контуру.
- Замечание: `ContourOffset` уже был в ядре (namespace `KengaCAD`, тесты
  `ContourOffsetTests.cs`) — не дублирован, переиспользован.
- **4 новых теста ядра** (итого 14 в `LayerCamToolpathTests.cs`):
  ToolRadiusOffsetsContourOutward (все точки вне куба при R=2),
  ZeroToolRadiusKeepsContourOnBorder, ToolRadiusIncreasesContourLength
  (периметр 56 против 40), NegativeToolRadiusTreatedAsZero.

Честно: нет выбора направления обхода (попутное/встречное) и нет различения
внешних/внутренних контуров (смещение всегда наружу). В UI не подключено.

Проверки: ядро **607/607**, UI **99/99**, 4 smoke exit=0, build 0 ошибок.
exe — Responding=True.

## Предыдущая завершённая работа (Sprint 08 — CAM-траектория по 3D-срезам, 4.0.0)

Траектория фрезы по слоям среза модели (`KengaCAD.Core/LayerCamToolpath.cs`):

- `Build(mesh, zStart, zEnd, stepZ, contourStepMm = 2, safeZMm = 10)` —
  для каждого слоя `MeshSlicer.LayerContours` и каждого контура:
  подвод на `z + safeZ` → врезание на `z` → обход контура с шагом
  `contourStepMm` → отвод на `z + safeZ`. Ориентация фрезы вниз:
  Rx=180°, Ry=Rz=0. Точки — `TrajectoryPoint`.
- **10 тестов ядра** (`KengaCAD.Tests/LayerCamToolpathTests.cs`): пустой mesh,
  нулевой шаг Z, куб даёт точки, первый точка — подвод на безопасной высоте,
  последняя — отвод, все Z на слое или на безопасной высоте, ориентация вниз,
  больше слоёв → больше точек, шаг контура соблюдается, нулевой шаг контура
  → fallback.

Честно: черновая траектория по слоям — без коррекции на радиус фрезы и без
выбора направления обхода (попутное/встречное). В UI не подключено.

Проверки: ядро **603/603**, UI **99/99**, 4 smoke exit=0, build 0 ошибок.
exe — Responding=True.

## Предыдущая завершённая работа (Sprint 08 — 3D-срезы модели, 4.0.0)

3D-обработка по модели: ядро умеет резать треугольный mesh плоскостью Z=const.

- **`KengaCAD.Core/MeshSlicer.cs`** (namespace `KengaCAD.Core`):
  - `Slice(mesh, z, tol)` — отрезки пересечения (по одному на треугольник;
    треугольник, лежащий в плоскости, даёт 3 отрезка);
  - `SliceContours(mesh, z, tol)` — сборка отрезков в контуры
    (`SliceContour`: `Points`, `IsClosed`, `LengthMm`);
  - `LayerContours(mesh, zStart, zEnd, step, tol)` — слои `LayerSlices`
    (`Z`, `Contours`), пустые слои пропускаются.
- Ребра с вершиной в плоскости обрабатываются (точка добавляется один раз),
  ребро целиком в плоскости даёт обе вершины; дубль замыкающей точки при
  сборке контура удаляется.
- **9 тестов ядра** (`KengaCAD.Tests/MeshSlicerTests.cs`): квадратный срез
  куба (периметр 40), срез на другой высоте, два контура (внешний + внутренний
  «отверстие» 24 и 40), срез вне модели, пустой mesh, плоский треугольник в
  плоскости среза (3 точки), слои с шагом 4 (3 слоя), пропуск пустых слоёв,
  точки среза на границе квадрата.

Честно: это срезы, а не CAM-траектории. Генерация траектории фрезы по
срезам (обход контуров, подводы/отводы, глубина за проход) — следующий шаг.

Проверки: ядро **593/593**, UI **99/99**, 4 smoke exit=0, build 0 ошибок.
exe — Responding=True.

## Предыдущая завершённая работа (Sprint 08 — SimulationClock в UI, 4.0.0)

Внутренние часы симуляции (`_simElapsedMs`, `_simLastTick`) заменены на
`SimulationClock` из ядра:

- **MainWindow**: поле `_simClock` (SimulationClock) + `_simClockLastMs`
  (предыдущее показание для шага конвейера). Старые поля удалены.
- **StartSimulation**: `_simClock.Reset(); _simClock.TimeScale = _simSpeedFactor;
  _simClock.Start(); _simClockLastMs = 0;`
- **SimTimer_Tick**: `elapsedMs = _simClock.ElapsedMs;`
  `deltaMs = elapsedMs - _simClockLastMs;` — конвейер получает `Advance(deltaMs)`
  без умножения на темп (темп уже учтён часами).
- **SimSpeedComboBox_SelectionChanged**: `_simClock.TimeScale = _simSpeedFactor;`
  (темп меняется на лету).
- **PauseSimulation**: `_simClock.Pause()`. **StopSimulation**: `_simClock.Reset()`.
  Цикл: `Reset` + `TimeScale` + `Start`.
- **Ядро, SimulationClock**: сеттер `TimeScale` теперь фиксирует накопленное
  время при работающих часах (`_accumulatedMs += elapsed * _timeScale;
  _stopwatch.Restart();`) — смена темпа на лету не пересчитывает прошедшее.
  +1 тест ядра: `ChangingTimeScaleMidRunDoesNotRewindOrJump`.

Проверки: ядро **584/584**, UI **99/99**, 4 smoke exit=0, build 0 ошибок.
exe — Responding=True.

## Предыдущая завершённая работа (Sprint 08 — Sensor → ПЛК, 4.0.0)

Датчик производственной линии подключён к симуляции:

- **`_simSensors`** (List<Sensor>) и **`_simSensorStates`** (Dictionary<Sensor, bool>) —
  поля MainWindow. При старте симуляции `InitConveyorSimulation` создаёт
  датчик `S1` в конце конвейера: `X = EndX − 100`, `Y = CenterY`,
  `Z = Z`, `RangeMm = 100`.
- **`UpdateSensorSignals()`** — вызывается из `SimTimer_Tick` после
  `Advance` конвейера. Для каждого датчика проверяет объекты конвейера
  (`Sensor.IsTriggeredBy`). Передний фронт (было false → стало true):
  `ApplyIoEvent("IO DI3=1")` + запись в лог `Датчик S1: Деталь N — сигнал DI3=1`.
  Спад (было true → стало false): `IO DI3=0` + `деталь уехала — сигнал DI3=0`.
  Состояние датчика хранится в `_simSensorStates`.
- **Очистка**: `CleanupConveyorVisuals` (вызывается из `StopSimulation`,
  `ResetSimulation`, `InitConveyorSimulation`) очищает `_simSensors`
  и `_simSensorStates`.
- **3 новых UI-теста** (`MainWindowSimulationIntegrationTests.cs`, итого 10):
  SensorTriggerWritesPlcInput (деталь в зоне → DI3=1),
  SensorReleaseClearsPlcInput (деталь уехала → DI3=0),
  SensorNotTriggeredWhenNoConveyor (без конвейера не падает).

Проверки: ядро **583/583**, UI **99/99** (89 + 7 + 3), 4 smoke exit=0,
build 0 ошибок. exe — Responding=True.

Честно: датчик один и привязан к DI3; номера каналов и геометрия датчика
захардкожены в `InitConveyorSimulation`. Динамического добавления датчиков
из UI нет.

## Предыдущая завершённая работа (Sprint 08 — Tangent-ограничение, 4.0.0)

`ApplyTangent` в `ConstraintSolver.cs` реализован (был заглушкой, возвращал 0):

- **линия + окружность**: расстояние от центра до прямой = радиус;
  центр окружности двигается по нормали к линии (знаковое расстояние
  определяет сторону, нормаль направляется ОТ линии К центру).
- **окружность + линия**: то же ограничение, двигается линия сдвигом
  (обе точки на одинаковую величину, направление не меняется);
  знак смещения `dist - radius` (нормаль к центру, сдвиг по нормали
  уменьшает расстояние).
- **окружность + окружность**: внешнее касание, расстояние центров = r1 + r2;
  двигается центр второй окружности вдоль направления между центрами.
- **линия + линия**: касание не определено — ограничение игнорируется (0).
- Новый приватный метод `DistancePointToLine` (расстояние от точки до
  бесконечной прямой).
- 5 новых тестов в `ConstraintSolverTests.cs` (итого 20 в файле):
  TangentLineCircleMovesCircleToTouch, TangentCircleLineMovesLineToTouch,
  TangentTwoCirclesExternalTouch, TangentAlreadySatisfyingStaysPut,
  TangentTwoLinesReturnsZeroError.

Проверки: ядро **583/583** (578 + 5), UI **96/96**, 4 smoke exit=0,
build 0 ошибок. exe — Responding=True.

Честно: реализовано внешнее касание окружностей (r1+r2); внутреннее
касание (|r1−r2|) не отличается от внешнего в solver-е — направление
задаётся текущим расположением центров. Tangent-кнопки в UI нет —
ограничение работает через `Constraint` API и solver.

## Предыдущая завершённая работа (Sprint 08 — Интеграция симуляции в UI, 4.0.0)

Классы симуляции Sprint 07 (VirtualPlc, Conveyor, Sensor, SimulationClock,
MultiRobotWorkcell) подключены к интерфейсу MainWindow:

- **Индикатор времени** (`SimTimeText` в XAML, панель «Симуляция»):
  отображает время от старта программы с учётом темпа воспроизведения.
- **VirtualPlc** (`_plc`): `ApplyIoEvent` дублирует IO-события программы
  в ПЛК (DO→SetOutput, DI→SetInput). Кнопка «ПЛК» (`SHOWPLC`) выводит
  состояние выходов/входов/регистров в лог и статусную строку.
- **Конвейер с анимацией**: `InitConveyorSimulation` (вызывается из
  `StartSimulation`) создаёт `Conveyor` из ядра по `WorkcellObject` типа
  Conveyor в ячейке, добавляет 3 демо-объекта с шагом 300 мм.
  `SimTimer_Tick` двигает объекты (`Advance(deltaMs × темп)`) и обновляет
  3D-визуалы через `TranslateTransform3D`. Циклический режим перезапускает
  конвейер. `StopSimulation`/`ResetSimulation`/`CleanupConveyorVisuals`
  убирают визуалы из сцены.
- **7 новых UI-тестов** (`MainWindowSimulationIntegrationTests.cs`):
  IoEventWritesToVirtualPlc, IoEventStillUpdatesSignalsGrid,
  ShowPlcStateDoesNotCrash, InitConveyorSimulationWithoutConveyorKeepsNull,
  InitConveyorSimulationWithConveyorCreatesItems, ResetSimulationClearsConveyorAndTime,
  SimSpeedComboStillDrivesFactorAfterIntegration.

Файлы: `KengaCAD/MainWindow.xaml`, `KengaCAD/MainWindow.xaml.cs`,
`KengaCAD.Cad.Tests/MainWindowSimulationIntegrationTests.cs`.

Проверки: ядро **578/578**, UI **96/96** (89 + 7 новых), 4 smoke exit=0,
build 0 ошибок. exe запускался — Responding=True (после проверки остановлен).

Честно: анимация конвейера — демо (3 фиксированных объекта, скорость 100 мм/с
захардкожена в `InitConveyorSimulation`); Sensor и SimulationClock были
подключены позже (см. выше).

## Предыдущая завершённая работа (Sprint 08 — Параметрика 2D-эскизов)

- `da3e896` — Параметрические ограничения:
  - `Constraint.cs`: `ConstraintType` enum (Coincident, Parallel, Perpendicular,
    Horizontal, Vertical, Distance, Angle, Radius, Equal, Tangent), `Constraint`
    класс с Id, Type, Entity1Id, Entity2Id, Point1Index, Point2Index, Value,
    IsEnabled; `ConstraintCollection` для управления ограничениями;
  - `ConstraintSolver.cs`: итеративный solver (проекторный метод, максимум 100
    итераций, допуск 1e-6), поддерживает все типы ограничений кроме Tangent
    (заглушка);
  - `CadDocument`: интегрирован `ConstraintCollection` property, `Clear()`
    очищает ограничения;
  - тесты: `ConstraintSolverTests.cs` (15) — Horizontal, Vertical, Parallel,
    Perpendicular, Distance, Radius, Equal (линии и окружности), Coincident,
    Angle, отключение ограничений, удаление, очистка документа.
- `83d1715` — Интеграция параметрики в UI: 6 кнопок в ленте «Ограничения»
  (Горизонт/Вертик/Паралл/Перпенд/Равно/Решить), partial class
  `MainWindow.Constraints.cs` (AddConstraintToSelected,
  AddConstraintToTwoSelected, SolveConstraints).

## Предыдущая завершённая работа (Sprint 07 — Симуляция, 4.0.0)

- `5cc90d7` — Виртуальный ПЛК, конвейеры, датчики.
- `c93a9ea` — Часы симуляции.
- `085cca7` — Многороботность.
- Версия 4.0.0.

## Что на диске (проверено)

- `KengaCAD/MainWindow.xaml` — SimTimeText + кнопка SHOWPLC
- `KengaCAD/MainWindow.xaml.cs` — _plc, _simConveyor, _conveyorItemVisuals,
  InitConveyorSimulation, AddConveyorItemVisual, UpdateConveyorVisuals,
  CleanupConveyorVisuals, ShowPlcState
- `KengaCAD.Cad.Tests/MainWindowSimulationIntegrationTests.cs` (7 тестов)
- `KengaCAD.Core/`: `Constraint.cs`, `ConstraintSolver.cs`, `VirtualPlc.cs`,
  `Conveyor.cs`, `Sensor.cs`, `SimulationClock.cs`, `MultiRobotWorkcell.cs`
- `KengaCAD/KengaCAD.csproj` — 4.0.0

## Проверки пройдены (заход 23.12.2026)

- build `KengaCAD.slnx -c Release`: 0 ошибок
- `KengaCAD.Tests`: **584/584**
- `KengaCAD.Cad.Tests`: **99/99**
- 4 smoke (Yaskawa, Oem, Menu, Ux): exit=0
- exe: `Responding=True`

## С чего продолжать

- Sprint 08 продолжение — 3D/CAM: B-Rep или OCCT, 3D-обработка по модели.
- Или сборки: из компонентов, ограничения взаимного расположения.
- Или доконнект симуляции: MultiRobotWorkcell (колизии нескольких роботов
  в сцене).

## Что НЕ сделано (честно)

- Tangent-кнопки в UI нет — ограничение работает через `Constraint` API.
- Внутреннее касание окружностей (|r1−r2|) не отделено от внешнего.
- Датчик один (S1 → DI3), геометрия и канал захардкожены; динамического
  добавления датчиков из UI нет.
- MultiRobotWorkcell в UI не подключён (колизии нескольких роботов).
- Скорость конвейера (100 мм/с) и число демо-объектов (3) захардкожены.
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