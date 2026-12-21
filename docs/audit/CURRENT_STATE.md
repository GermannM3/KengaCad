# Аудит KengaCAD Professional 2.6.0 — исходное состояние

Дата аудита: декабрь 2026 (обновлено в Sprint 02, версия 2.7.0). Основано на чтении кода репозитория
(`main` = `d32da59`), а не на README.

Статусы: `VERIFIED` — есть тесты и они проходят; `IMPLEMENTED` — есть код,
тестов мало; `PARTIAL` — часть пути; `BROKEN` — есть, но не работает;
`STUB` — заглушка; `MISSING` — нет.

## Сводка по подсистемам

| Подсистема | Статус | Комментарий |
|---|---|---|
| 2D-черчение: примитивы | `PARTIAL` | Line, Circle, Rectangle, Polyline, Arc, Text, DimLinear, DimRadius. Нет Ellipse, Spline, Hatch, Block как сущности. |
| 2D-редактирование | `PARTIAL` | MOVE, COPY, ROTATE, SCALE, MIRROR, TRIM, EXTEND, FILLET. Нет OFFSET, CHAMFER, STRETCH, ARRAY, PEDIT. |
| Объектные привязки (OSNAP) | **`STUB`** | `SnapToPoint` — это округление к сетке 25 мм. Ни Endpoint, ни Midpoint, ни Center, ни Intersection. UI называет это «привязкой» — расхождение. |
| Слои | `PARTIAL` | Строка `Layer` на сущности + ComboBox. Нет менеджера: видимость, заморозка, блокировка, цвет/тип линии по слою. |
| Undo/Redo | `VERIFIED` | `UndoRedoManager` + команды (`AddEntityCommand`/`RemoveEntityCommand`/`EditEntityCommand`/`ReplaceEntityCommand`/`CompositeCommand`); точечная отмена и повтор, `MainWindowHistoryTests`. |
| Документная модель | `VERIFIED` | `CadDocument`, `EntityCollection`, `EntityId`, `DocumentSerializer` 3.0.0, `DocumentMigration`, `ProjectRecovery`; `DocumentModelTests`, `ProjectRecoveryTests`. |
| Размеры | `PARTIAL` | DimLinear, DimRadius — статические, без ассоциативности и стилей. |
| Печать/PDF | `PARTIAL` | `PdfExporter.ExportDrawing` — растр 1200×800, не лист и не масштаб. |
| DXF | `VERIFIED` | `NetDxfIO` (netDxf), round-trip тест `DxfRoundTripTests`. |
| DWG | `PARTIAL` | Только через внешний ODA File Converter (может отсутствовать). |
| STEP/IGES | **`PARTIAL`** | Только через внешний FreeCAD → STL → **сетка**. B-Rep, топологии, CAD-сущностей нет. |
| STL/OBJ/glTF | `VERIFIED` | Свои загрузчики, импорт как `WorkcellObject` (mesh). |
| 3D-моделирование | `PARTIAL` | Профиль → выдавлено (Extrude), объекты ячейки — примитивы mesh. Нет B-Rep, булевых, параметрики. |
| FK | `VERIFIED` | `RobotKinematics.FkFull`, `KinematicsFkTests`. |
| IK | `VERIFIED` | `SolveIkPosition`, `SolveIkPositionWithRetries`, `SolveIkFull` (LM, DLS, мульти-старт), `IkRobustnessTests`. |
| Reach / сингулярности | `VERIFIED` | `CheckReach`, `CheckSingularity`; `ReachAndSingularityTests`. |
| Коллизии | `VERIFIED` | AABB/OBB звеньев, sweep по траектории, self-collision, робот↔робот: `CoreCollision`, `CollisionTests`, `SweptCollisionTests`. |
| Валидация программы | `VERIFIED` | `ProgramValidator`, `PlannerAndValidatorTests`. |
| Оценка цикла | `VERIFIED` | `EstimateCycleTime` (по паспортным скоростям), `CycleTimeTests`. |
| Библиотека роботов | `PARTIAL` | 21 определение (KUKA 6, ABB 5, Fanuc 4, Yaskawa 4, демо, «своя»). Паспортные `joint_speed_dps` — только у GP25. |
| Контурная обработка (CAM) | `VERIFIED` | `ContourToolpath`, `ContourOffset`, `WorkplaneToolpath`, `ContourReport`; 60+ тестов. |
| Постпроцессоры | `PARTIAL` | 5 брендов (Yaskawa INFORM, KUKA KRL, ABB RAPID, Fanuc TP, UR Script) через Scriban-шаблоны + fallback. Зоны сглаживания — все бренды. Импорт точек: все 5 брендов (`ControllerProgramImporter`). |
| Teach-пульт | `IMPLEMENTED` | `PendantState` (SERVO, E-Stop, MANUAL/PLAY, deadman, JOG %), JOG по осям и TCP; тесты ядра и UI. |
| Симуляция | `PARTIAL` | Проигрывание траектории по точкам (SIMULATE), без реального времени и без ПЛК. |
| Производственная линия | `MISSING` | Конвейеров, датчиков, виртуального ПЛК нет (есть только объекты ячейки как меши). |
| AI | `PARTIAL` | `OpenAiCompatClient`, `AiCadWindow`, шаблоны OpenSCAD; зависит от внешней модели. |
| Плагины/SDK/Python API | `MISSING` | Нет. |
| Кроссплатформенность | `PARTIAL` | Ядро — кроссплатформенное. Linux-клиент — только `_legacy` (Python) и staging-копии. |
| Мобильное приложение | `PARTIAL` | `KengaCAD.Mobile` (MAUI, Android) — просмотр/подключение, отдельный код. |
| CI | `PARTIAL` | `.github/workflows/ci.yml`: build + 4 smoke, **xUnit-тесты не запускаются**. |

## Ключевые числа

- Тестов: **302** (`KengaCAD.Tests` 256 + `KengaCAD.Cad.Tests` 46), все зелёные.
- TODO/FIXME/NotImplementedException/Stub: **0** (по grep). Но есть
  функциональные заглушки, не помеченные как таковые (см. OSNAP выше).
- Версии: .NET 8 в проектах; SDK на машине — 10.0.301.

## Главные разрывы с целевой платформой

1. `SnapToPoint` = grid snap, а не OSNAP.
2. STEP/IGES — через FreeCAD → сетка; нет собственного ядра (OCCT не подключён).
3. Нет единой документной модели и транзакций: `MainWindow` = 4600+ строк,
   логика и UI смешаны, сущности — в WPF-проекте, а не в ядре.
4. Нет параметрики, сборок, ограничений эскиза.
5. Нет импорта управляющих программ и валидации под контроллер.
6. Нет производственной линии/виртуального ПЛК.
7. CI не прогоняет xUnit-тесты.
8. Нет плагинов/SDK/Python API.

## Что не проверено (честно)

- Поведение INFORM и CNT на реальном YRC1000 — стенда нет.
- Визуальное поведение окна: скриншоты в среде разработки не работают,
  UI проверяется reflection-тестами.
- Паспортные параметры 20 из 21 роботов взяты из литературы, не сверены
  с первоисточниками производителей.
