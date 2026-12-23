# Следующая задача — Sprint 09 (этап 9 роадмапа): Enterprise, версия 5.0.0

Критерий готовности этапа: плагины, SDK, Python API, корпоративная лицензия —
всё с тестами и без заглушек.

## Контекст (этап 8 закрыт, версия 4.5.0)

- Параметрика 2D-эскизов готова: `Constraint`, `ConstraintSolver`, интеграция
  в `CadDocument`, 20 тестов (включая Tangent: линия/окружность, две
  окружности). Подключена к UI: 6 кнопок в ленте «Ограничения»
  (`MainWindow.Constraints.cs`).
- Симуляция Sprint 07 подключена к UI: IO-события дублируются в `VirtualPlc`
  (кнопка «ПЛК» показывает состояние), конвейер ячейки анимируется
  (`InitConveyorSimulation`/`UpdateConveyorVisuals`), датчик S1 на конвейере
  пишет DI3 в ПЛК (`UpdateSensorSignals`), время идёт через `SimulationClock`
  ядра (`_simClock`), показывается время симуляции (`SimTimeText`).
  10 UI-тестов интеграции.
- 3D-срезы модели готовы: `MeshSlicer` (ядро, `KengaCAD.Core`):
  `Slice` (отрезки), `SliceContours` (замкнутые контуры), `LayerContours`
  (слои Z с шагом). 9 тестов ядра.
- CAM-траектория по слоям готова: `LayerCamToolpath` (ядро): подвод на
  `z+safeZ`, врезание, обход контура с шагом, отвод; фреза вниз (Rx=180°).
  Коррекция на радиус фрезы: `toolRadiusMm` → `ContourOffset` в пустоту;
  внешние контуры и отверстия различаются по even-odd rule (отверстия
  смещаются внутрь). 17 тестов ядра.
- CAM по слоям подключён к UI: команда `CAMLAYERS` → `BuildLayerCam`
  (кнопка «CAM слои» в панели «Симуляция»): берёт первую `ImportedMesh`,
  `MeshDataConverter.FromMeshGeometry3D` → `LayerCamToolpath.Build`
  (2/2/10/0 мм) → трубки в `CamOverlay3D`. 3 UI-теста
  (`MainWindowLayerCamTests`). Параметры слоёв захардкожены, выбора модели
  и направления обхода нет.
- Сборки готовы в ядре: `Assembly`/`AssemblySolver` (`KengaCAD.Core/Assembly.cs`):
  компоненты с позицией/ориентацией, ограничения Coincident/Distance/Parallel/
  Perpendicular, проекционный решатель. 9 тестов ядра. В UI не подключено.
- Полигональный B-Rep: `PolygonalBrep` (`KengaCAD.Core/PolygonalBrep.cs`):
  топология поверх mesh (вершины/рёбра/грани), `IsClosed`/`IsManifold`,
  `Volume`/`SurfaceArea`, `Merge`. 7 тестов ядра. OCCT — честный отказ
  (нет нативных бинарников в офлайн-контуре; NuGet под .NET 8 не найден).
- 3D-графика сейчас: `SkiaSharp` для 2D, `MeshGeometryHelper` для 3D-мешей,
  `ObjLoader`/`StlLoader`/`GltfLoader` для загрузки моделей.
- `docs/MASTER_ROADMAP.md`, этап 8: «B-Rep или OCCT, 3D-обработка, сборки».

## Решения (зафиксировано)

- **`MultiRobotWorkcell` в UI не подключать**: `RunCollisionCheck` уже проверяет
  robot↔robot через `CoreCollision.CheckRobotVsRobot` по `LinkPositions`
  (точнее AABB из `RobotCollisionChecker.CheckAllCollisions`). Подключение
  `MultiRobotWorkcell` было бы дублированием с худшей точностью.

## Задачи

1. **Плагины**: загрузчик плагинов (копия плагина → отдельная сборка/директория,
   интерфейс `IPlugin`, регистрация в реестре команд). Альтернатива: честный
   отказ с документацией, если без нативных бинарников нельзя.
2. **SDK**: публичный API ядра (стабильные контракты `KengaCAD.Core`),
   версия/семантика, пример плагина.
3. **Python API**: обёртка ядра для Python (netDxf-аналог: свой Python-мост
   через embedded-рантайм или внешний процесс; честный отказ при отсутствии).
4. **Корпоративная лицензия**: схема лицензирования (offline-активация),
   тесты активации.
5. **Тесты**: на каждый подпункт — ядро (`KengaCAD.Tests`) или UI
   (`KengaCAD.Cad.Tests`, STA-поток).
6. **Документация**: версия 5.0.0, `SESSION_HANDOFF`, `CURRENT_SPRINT`,
   `NEXT_TASK`, `FEATURE_MATRIX`, `CURRENT_STATE`, `KNOWN_ISSUES`, `ROADMAP`.

## Ограничения

- Не выдумывать физику/геометрию: если логика не определена — UNKNOWN,
  а не «разумное» значение.
- Не удалять работающие модули.
- `MainWindow.xaml.cs` править точечно.
- После каждого шага: build → test → smoke → commit/push.
