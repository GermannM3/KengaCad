# Аудит KengaCAD Professional 5.0.0 — исходное состояние

Дата аудита: декабрь 2026 (обновлено в Sprint 09, версия 5.0.0). Основано на чтении кода репозитория
(`main`), а не на README.

Статусы: `VERIFIED` — есть тесты и они проходят; `IMPLEMENTED` — есть код,
тестов мало; `PARTIAL` — часть пути; `BROKEN` — есть, но не работает;
`STUB` — заглушка; `MISSING` — нет.

## Сводка по подсистемам

| Подсистема | Статус | Комментарий |
|---|---|---|
| 2D-черчение: примитивы | `PARTIAL` | Line, Circle, Rectangle, Polyline, Arc, Text, Ellipse, Spline, Hatch, MText, Block (резолв + атрибуты), DimLinear, DimRadius, DimDiameter, DimAngular. Нет solid B-Rep. |
| 2D-редактирование | `VERIFIED` | MOVE, COPY, ROTATE, SCALE, MIRROR, TRIM, EXTEND, FILLET, OFFSET, CHAMFER, STRETCH, ARRAY (прямоугольный, круговой POLARARRAY, по траектории PATHARRAY), PEDIT (JOIN/CLOSE/WIDTH) — командами ядра (`Commands.cs`), с тестами. |
| Командная система | `VERIFIED` | `CommandRegistry` (имя/алиасы), `CommandProcessor`, `InteractiveCommand`; `LINE 0,0 100,0` из строки, лента и строка запускают одни команды; `CommandSystemTests` (61), `MainWindowCommandTests` (12). |
| Объектные привязки (OSNAP) | **`VERIFIED`** | Закрыто в Sprint 01: `OsnapService` (8 видов, допуск, приоритет, пересечения), `CadSnapGeometryTests`, `OsnapServiceTests`. |
| Слои | `PARTIAL` | `LayerManager`/`CadLayer` (видимость, заморозка, блокировка, цвет/тип линии/толщина), формат 3.2.0; 13+4 теста. Нет панели свойств слоя и стиля по слою. |
| Undo/Redo | `VERIFIED` | `UndoRedoManager` + команды (`AddEntityCommand`/`RemoveEntityCommand`/`EditEntityCommand`/`ReplaceEntityCommand`/`CompositeCommand`); точечная отмена и повтор, `MainWindowHistoryTests`. |
| Документная модель | `VERIFIED` | `CadDocument` (сущности, блоки, слои, листы, программа движений), `EntityCollection`, `EntityId`, `DocumentSerializer` 3.2.0 (слои + программа), `DocumentMigration`, `ProjectRecovery`; `DocumentModelTests`, `SynchronizedDocumentTests`, `ProjectRecoveryTests`. |
| Размеры | `PARTIAL` | DimLinear, DimRadius — статические, без ассоциативности и стилей. |
| Печать/PDF | `PARTIAL` | `PdfExporter.ExportDrawing` — растр 1200×800, не лист и не масштаб. |
| DXF | `VERIFIED` | `NetDxfIO` (netDxf), round-trip тест `DxfRoundTripTests`; слои (цвет/видимость/заморозка/блокировка/linetype/толщина) round-trip через `ImportDocument`. |
| DWG | `PARTIAL` | Ридер и райтер через авто-поиск внешнего ODA File Converter (DXF→DWG экспорт, DWG→DXF импорт); без него честный отказ (null + сообщение), тесты `ExternalCadConverterTests`. |
| STEP/IGES | **`PARTIAL`** | Только через внешний FreeCAD → STL → **сетка**. Полигональный B-Rep (`PolygonalBrep`: вершины/рёбра/грани поверх mesh, `IsClosed`/`IsManifold`, `Volume`/`SurfaceArea`, `Merge`); solid B-Rep/OCCT нет — честный отказ. |
| STL/OBJ/glTF | `VERIFIED` | Свои загрузчики, импорт как `WorkcellObject` (mesh). |
| 3D-моделирование | `PARTIAL` | Профиль → выдавлено (Extrude), объекты ячейки — примитивы mesh. Полигональный B-Rep (`PolygonalBrep`), сборки (`Assembly`/`AssemblySolver`: Coincident/Distance/Parallel/Perpendicular). Нет solid B-Rep, булевых операций. |
| 3D-обработка по модели (CAM) | `PARTIAL` | `MeshSlicer` (срезы, контуры, слои), `LayerCamToolpath` (подвод/врезание/обход/отвод), коррекция на радиус (`toolRadiusMm` → `ContourOffset`), направление обхода (`climbCut`), внешние/внутренние контуры (even-odd). В UI — кнопка «CAM слои» и диалог параметров (`CamParamsDialog`: выбор модели, шаг Z, контур, safeZ, радиус, направление обхода). |
| FK | `VERIFIED` | `RobotKinematics.FkFull`, `KinematicsFkTests`. |
| IK | `VERIFIED` | `SolveIkPosition`, `SolveIkPositionWithRetries`, `SolveIkFull` (LM, DLS, мульти-старт), `IkRobustnessTests`. |
| Reach / сингулярности | `VERIFIED` | `CheckReach`, `CheckSingularity`; `ReachAndSingularityTests`. |
| Коллизии | `VERIFIED` | AABB/OBB звеньев, sweep по траектории, self-collision, робот↔робот: `CoreCollision`, `CollisionTests`, `SweptCollisionTests`. |
| Валидация программы | `VERIFIED` | `ProgramValidator`, `PlannerAndValidatorTests`. |
| Оценка цикла | `VERIFIED` | `EstimateCycleTime` (по паспортным скоростям), `CycleTimeTests`. |
| Библиотека роботов | `PARTIAL` | 21 определение (KUKA 6, ABB 5, Fanuc 4, Yaskawa 4, демо, «своя»). Паспортные `joint_speed_dps` + повторяемость + масса — у GP-серии (GP7/25/50/180, официальные даташиты Yaskawa); у KUKA/ABB/Fanuc скорости осей UNKNOWN. |
| Контурная обработка (CAM) | `VERIFIED` | `ContourToolpath`, `ContourOffset`, `WorkplaneToolpath`, `ContourReport`; 60+ тестов. |
| Постпроцессоры | `PARTIAL` | 5 брендов (Yaskawa INFORM, KUKA KRL, ABB RAPID, Fanuc TP, UR Script) через Scriban-шаблоны + fallback. Зоны сглаживания — все бренды. Импорт точек: все 5 брендов (`ControllerProgramImporter`). MOVC/MOVS (круговые/сплайн-движения) — экспорт и импорт INFORM. |
| Teach-пульт | `IMPLEMENTED` | `PendantState` (SERVO, E-Stop, MANUAL/PLAY, deadman, JOG %), JOG по осям и TCP; тесты ядра и UI. |
| Симуляция | `VERIFIED` | Кадры по реальному времени (`MotionTimeline`, `ExecutionFrame.TimeMs`); `SimulationClock` с привязкой к Stopwatch; виртуальный ПЛК (`VirtualPlc`); конвейеры (`Conveyor`); датчики (`Sensor`); многороботность (`MultiRobotWorkcell`, `RobotCollisionChecker`). Интеграция в UI: IO→ПЛК, анимация конвейера, датчик S1→DI3, время симуляции. |
| Производственная линия | `VERIFIED` | Конвейер анимируется в 3D (`InitConveyorSimulation`/`UpdateConveyorVisuals`), датчик S1 пишет DI3 в ПЛК (`UpdateSensorSignals`), IO-события дублируются в `VirtualPlc`. |
| Параметрика 2D-эскизов | `VERIFIED` | `Constraint`/`ConstraintSolver` (включая Tangent: линия/окружность, две окружности), интеграция в `CadDocument`, 6 кнопок в ленте «Ограничения»; 20+ тестов. |
| Сборки | `PARTIAL` | `Assembly`/`AssemblySolver`: компоненты с позицией/ориентацией, ограничения Coincident/Distance/Parallel/Perpendicular, проекционный решатель (9 тестов). В UI не подключено; закреплений и проверок коллизий компонентов нет. |
| AI | `PARTIAL` | `OpenAiCompatClient`, `AiCadWindow`, шаблоны OpenSCAD; зависит от внешней модели. |
| Плагины/SDK/Python API | `VERIFIED` | `IPlugin`/`PluginContext`/`PluginHost` (загрузка .dll, регистрация в `CommandRegistry`), `KengaCadSdk` (5.0.0, API v1), `ScriptSession` + `PythonApiGenerator` (модуль `kengacad.py`), `tools/KengaScript` (JSON-протокол, `--plugins`), `tools/ExamplePlugin`; 27 тестов (`PluginHostTests` 9, `LicensingTests` 10, `PythonApiTests` 9). |
| Корпоративная лицензия | `VERIFIED` | `LicenseValidator`/`LicenseGenerator`/`LicenseService`: ECDSA P-256 (ES256), base64url, срок действия, редакции Community/Professional/Enterprise, offline-активация; 10 тестов. В UI активации нет. |
| Кроссплатформенность | `PARTIAL` | Ядро — кроссплатформенное. Linux-клиент — только `_legacy` (Python) и staging-копии. |
| Мобильное приложение | `PARTIAL` | `KengaCAD.Mobile` (MAUI, Android) — просмотр/подключение, отдельный код. |
| CI | `VERIFIED` | `.github/workflows/ci.yml`: build + оба test-проекта + 4 smoke + legacy; `build-android` пинит SDK 9 (образ содержит SDK 11). |

## Ключевые числа

- Тестов: **756** (`KengaCAD.Tests` 654 + `KengaCAD.Cad.Tests` 102), все зелёные.
- TODO/FIXME/NotImplementedException/Stub: **0** (по grep).
- Версии: .NET 8 в проектах; SDK на машине — 10.0.301.

## Главные разрывы с целевой платформой

1. Нет solid B-Rep/OCCT (только полигональный B-Rep); STEP/IGES — через
   FreeCAD → сетка.
2. Сборки — в ядре, без диалога настроек в UI (закрепления, коллизии
   компонентов). CAM-диалог в UI есть.
3. `MainWindow` — ~5400 строк UI-адаптера; команды уже в ядре, но часть
   обработчиков (блоки) всё ещё в окне.
4. ~~Нет панели свойств слоя и стиля~~ — ✅ закрыто (цвет/тип линии/толщина
   по слою, стиль сущностей, сериализация).
5. ~~PEDIT — только JOIN; ARRAY — только прямоугольный~~ — ✅ закрыто
   (PEDIT JOIN/CLOSE/WIDTH; ARRAY прямоугольный + POLARARRAY + PATHARRAY).
6. ~~Нет Ellipse, Spline, Hatch, Block как сущности 2D-черчения~~ — ✅ закрыто
   (все сущности есть, DXF round-trip).
7. Плагины и лицензия — только в ядре/KengaScript; в WPF-окне нет загрузки
   плагинов и диалога активации лицензии.

## Что не проверено (честно)

- Поведение INFORM и CNT на реальном YRC1000 — стенда нет.
- Визуальное поведение окна: скриншоты в среде разработки не работают,
  UI проверяется reflection-тестами.
- Паспортные параметры GP-серии (GP7/25/50/180) сверены с официальными
  даташитами Yaskawa (yaskawa.co.th); у KUKA/ABB/Fanuc скорости осей UNKNOWN
  (публичные даташиты не нормизируют их в °/с), масса/повторяемость не
  добавлялись во избежание неточных сторонних данных.
