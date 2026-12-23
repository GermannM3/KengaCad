# Матрица функций: факт против целевой платформы

Легенда: ✅ есть и проверено тестами; 🟡 частично; ❌ нет; ⚠️ есть, но выдаётся
за другое (вводит в заблуждение).

## 2D-черчение (AutoCAD)

| Функция | Статус | Комментарий |
|---|---|---|
| LINE | ✅ | `LINE` |
| POLYLINE | 🟡 | ломаная, без дуг |
| ARC | ✅ | `ARC` |
| CIRCLE | ✅ | `CIRCLE` |
| RECTANGLE | ✅ | `RECTANGLE` |
| ELLIPSE | ❌ | |
| SPLINE | ❌ | |
| TEXT | ✅ | `TEXT` (ядро, `TextCommand`) |
| MTEXT | ❌ | |
| DIMLINEAR | ✅ | `DIMLINEAR` (ядро, 3 точки) |
| DIMRADIUS | ✅ | `DIMRADIUS` (ядро, окружность + выноска) |
| DIMALIGNED / DIMANGULAR / DIMDIAMETER | ❌ | |
| HATCH | ❌ | |
| BLOCK / INSERT | 🟡 | `INSERTBLOCK` без определения блока |
| LAYER | 🟡 | менеджер слоёв (видимость/заморозка/блокировка), нет панели свойств и стиля |
| OSNAP | ⚠️→✅ | было grid snap; закрыто в Sprint 01 |
| OFFSET | ✅ | `OFFSET`/`O` (ядро, `OffsetEntity`) |
| TRIM / EXTEND | ✅ | |
| FILLET | ✅ | |
| CHAMFER | ✅ | `CHAMFER`/`CHA` (ядро, две линии) |
| MOVE / COPY / ROTATE / SCALE / MIRROR | ✅ | |
| ARRAY | ✅ | `ARRAY`/`AR` — прямоугольный (строки × столбцы, шаг) |
| STRETCH | ✅ | `STRETCH`/`S` — вершины внутри рамки |
| PEDIT | 🟡 | `PEDIT`/`PE` — только JOIN отрезков в полилинию |
| UNDO / REDO | ✅ | `UndoRedoManager` + команды; отмена точечная |
| DWG | тЪая╕П | ╤В╨╛╨╗╤М╨║╨╛ ╤З╨╡╤А╨╡╨╖ ODA (╨▓╨╜╨╡╤И╨╜╨╕╨╣); ╤Б╨╜╨╕╨╖╤Г ╤З╨╡╤Б╤В╨╜╤Л╨╣ ╨╛╤В╨║╨░╨╖ ╨▒╨╡╨╖ ╨╜╨╡╨│╨╛ (тБЕ) |
| DXF | тЬЕ | `NetDxfIO`: ╤Б╨╗╨╛╨╕ (╤Ж╨▓╨╡╤В/╨▓╨╕╨┤╨╕╨╝╨╛╤Б╤В╤М/╨╖╨░╨╝╨╛╤А╨╛╨╖╨║╨░/╨▒╨╗╨╛╨║╨╕╤А╨╛╨▓╨║╨░/linetype/╤В╨╛╨╗╤Й╨╕╨╜╨░) round-trip |
| PDF / печать | 🟡 | растр 1200×800 |
| Model space / Layout | ❌ | |
| Документная модель в ядре | ✅ | `CadDocument`, `EntityCollection`, `EntityId` |
| Формат .kengacad 3.1.0 + миграция | ✅ | `DocumentSerializer`, `DocumentMigration`, слои |
| Аварийное восстановление | ✅ | `ProjectRecovery` (автосохранение при выходе) |
| Слои (видимость, стиль) | 🟡 | видимость/заморозка/блокировка — VERIFIED (17 тестов); нет стиля |
| Командная система в ядре | ✅ | `Commands.cs`, `CommandRegistry` (алиасы), `CommandProcessor`; лента и строка запускают одни команды |
| Команды из командной строки с координатами | ✅ | `LINE 0,0 100,0` рисует сразу; `CommandPoints` |

## Робототехника (RoboDK / RoboCAD)

| Функция | Статус | Комментарий |
|---|---|---|
| Библиотека роботов | 🟡 | 21 модель; GP-серия (GP7/25/50/180) с паспортными скоростями осей, повторяемостью ISO 9283 и массой из официальных даташитов Yaskawa; KUKA/ABB/Fanuc — скорости осей UNKNOWN (публичные даташиты не нормизируют их в °/с) |
| FK | ✅ | `FkFull` |
| IK | ✅ | LM/DLS, мульти-старт |
| Reach / сингулярности | ✅ | |
| Коллизии (AABB/OBB/sweep) | ✅ | |
| Teach-пульт | ✅ | SERVO/E-Stop/MANUAL-PLAY/deadman/JOG |
| TCP-JOG | ✅ | |
| Траектория по контуру | ✅ | `ContourToolpath`, `WorkplaneToolpath` |
| CAM (контурная резка/сварка) | ✅ | ~80% |
| 3D-обработка по модели | 🟡 | `MeshSlicer` (срезы, контуры, слои) + `LayerCamToolpath` (обход фрезой: подвод/врезание/отвод) + коррекция на радиус (`toolRadiusMm` → `ContourOffset`) + различение внешних/внутренних контуров (even-odd: отверстия внутрь); в UI — кнопка «CAM слои» (первая ImportedMesh, параметры слоёв по умолчанию); нет выбора направления обхода, диалога параметров и выбора модели |
| Сборки (компоненты + ограничения) | 🟡 | Ядро `Assembly`/`AssemblySolver`: компоненты с позицией/ориентацией, ограничения Coincident/Distance/Parallel/Perpendicular, проекционный решатель (9 тестов); в UI не подключено, закреплений деталей и проверок коллизий нет |
| Полигональный B-Rep | 🟡 | `PolygonalBrep` (ядро): вершины/рёбра/грани поверх mesh, `IsClosed`/`IsManifold`, `Volume`/`SurfaceArea`, `Merge` (7 тестов); solid B-Rep/OCCT нет — честный отказ (нет нативных бинарников в офлайн-контуре) |
| Постпроцессоры (5 брендов) | 🟡 | экспорт есть, импорт нет |
| Зоны сглаживания | ✅ | CNT (Yaskawa/Fanuc), C_DIS (KUKA), zN/fine (ABB), r-радиус (UR); правило PathBlending |
| MOVC / MOVS | ✅ | экспорт INFORM: 3-точечная дуга `MOVC`, сплайн `MOVS` (`TrajectoryPoint.ArcKind`); импорт `MoveC`/`MoveS` в `ControllerProgramImporter`; round-trip тесты |
| Оценка цикла | ✅ | |
| Симуляция | ✅ | Кадры по реальному времени (`MotionTimeline`, `ExecutionFrame.TimeMs`); `SimulationClock` с привязкой к Stopwatch и ускорением; виртуальный ПЛК (`VirtualPlc`); конвейеры (`Conveyor`); датчики (`Sensor`) |
| Производственная линия | ✅ | Конвейер анимируется в 3D (`InitConveyorSimulation`/`UpdateConveyorVisuals`), датчик S1 пишет DI3 в ПЛК (`UpdateSensorSignals`); IO-события дублируются в `VirtualPlc` |
| Виртуальный ПЛК | ✅ | `VirtualPlc`: дискретные входы-выходы, регистры |
| Импорт программ контроллера | ✅ | Точки + операции (MoveJ/MoveL/IO/WAIT) + зоны всех 5 брендов (`ControllerProgramImporter`, кнопка «PRG→»); старый формат .jbi — через `InformImporter` (fallback) |
| Калибровка инструмента (TCP) | 🟡 | 4-точечный метод по касаниям (`ToolCalibration`, кнопка «TCP⚙»); Z-калибровки и калибровки базы нет |
| Многороботная симуляция | ✅ | `MultiRobotWorkcell`: управление несколькими роботами; `RobotCollisionChecker`: AABB-коллизии между роботами |
## Итоговая оценка

Обновлено по состоянию на Sprint 09 (5.0.0, декабрь 2026).

- **Замена AutoCAD (2D-ядро): ~60%.** Базовые примитивы (кроме Ellipse,
  Spline, Hatch, MTEXT), редактирование (кроме кругового ARRAY и
  расширенного PEDIT), OSNAP (8 видов), слои (видимость/заморозка/
  блокировка, цвет/linetype/толщина), параметрика 2D (`Constraint`/
  `ConstraintSolver`, включая Tangent), DXF round-trip, команды и
  алиасы, Undo/Redo. Нет: Ellipse/Spline/Hatch/MTEXT, блоков с
  атрибутами, листов (Model/Layout), стилей, печати в масштабе,
  нативного DWG (только через ODA), solid B-Rep и булевых операций.
- **Полная замена AutoCAD (включая 3D, листы, DWG): ~25–30%.**
- **Замена RoboCAD/RoboDK: ~80%.** FK/IK (LM/DLS, мульти-старт),
  reach/сингулярности, коллизии (AABB/OBB/sweep, self, robot↔robot),
  CAM по контуру и по слоям 3D-модели (`MeshSlicer` + `LayerCamToolpath`),
  постпроцессоры 5 брендов + импорт программ (5 брендов + старый .jbi),
  CNT/зоны сглаживания, MOVC/MOVS, оценка цикла, симуляция реального
  времени (`MotionTimeline`, `SimulationClock`), виртуальный ПЛК,
  конвейер и датчики, teach-пульт, TCP-JOG, сборки и полигональный
  B-Rep в ядре, плагины/SDK/Python API (ядро, KengaScript).
  Нет: UI-диалогов параметров CAM (выбор модели, направление обхода),
  сборок в UI, калибровки базы/Z, solid B-Rep/OCCT, проверки на
  реальном контроллере YRC1000.
