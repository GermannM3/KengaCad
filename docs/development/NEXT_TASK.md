# Следующая задача — Sprint 08 продолжение (этап 8 роадмапа): 3D/CAM, версия 4.5.0

Критерий готовности этапа: B-Rep или OCCT для 3D-моделей, 3D-обработка по модели,
сборки — всё с тестами и без заглушек.

## Контекст

- Параметрика 2D-эскизов готова: `Constraint`, `ConstraintSolver`, интеграция
  в `CadDocument`, 15 тестов. Tangent — заглушка.
- Симуляция готова в ядре (Sprint 07): `VirtualPlc`, `Conveyor`, `Sensor`,
  `SimulationClock`, `MultiRobotWorkcell`, `RobotCollisionChecker`.
- 3D-графика сейчас: `SkiaSharp` для 2D, `MeshGeometryHelper` для 3D-мешей,
  `ObjLoader`/`StlLoader`/`GltfLoader` для загрузки моделей.
- `docs/MASTER_ROADMAP.md`, этап 8: «B-Rep или OCCT, 3D-обработка, сборки».

## Задачи

1. **B-Rep или OCCT**: интеграция библиотеки для solid-моделирования (OpenCASCADE
   через P/Invoke или свой B-Rep). Альтернатива: честный отказ с документацией.
2. **3D-обработка по модели**: фрезеровка/сверление по 3D-модели (контур по
   поверхности, карманы, отверстия).
3. **Сборки**: сборка из компонентов, ограничения взаимного расположения.
4. **Tangent ограничение**: реализовать касание линии и окружности, двух
   окружностей (сейчас заглушка).
5. **Интеграция в UI**: кнопки добавления ограничений, панель свойств,
   визуализация ограничений на холсте.
6. **Тесты**: на каждый подпункт — ядро (`KengaCAD.Tests`) или UI
   (`KengaCAD.Cad.Tests`, STA-поток).
7. **Документация**: версия 4.5.0, `SESSION_HANDOFF`, `CURRENT_SPRINT`,
   `NEXT_TASK`, `FEATURE_MATRIX`, `CURRENT_STATE`, `KNOWN_ISSUES`, `ROADMAP`.

## Альтернативный путь

Интеграция Sprint 07 и параметрики в UI: подключить `VirtualPlc`/`Conveyor`/
`Sensor`/`SimulationClock`/`MultiRobotWorkcell` и `ConstraintSolver` к MainWindow
(кнопки, панели, визуализация).

## Ограничения

- Не выдумывать физику/геометрию: если логика не определена — UNKNOWN,
  а не «разумное» значение.
- Не удалять работающие модули.
- `MainWindow.xaml.cs` править точечно.
- После каждого шага: build → test → smoke → commit/push.