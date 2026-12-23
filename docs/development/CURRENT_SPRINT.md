# Текущий спринт — Sprint 06 (завершён)

Версия: **3.5.0**. Отчёт — в `SESSION_HANDOFF.md`.

## Задачи

| # | Задача | Статус |
|---|---|---|
| 1 | MOVC/MOVS: `TrajectoryArcKind` (Circular/Spline), экспорт INFORM (3-точечная дуга `MOVC`, сплайн `MOVS`), импорт в `ControllerProgramImporter` + `TryParseInform`, round-trip тесты | ✅ |
| 2 | Зоны всех брендов: CNT (Yaskawa), C_DIS (KUKA), zone/zN (ABB), CNT (Fanuc), blending (UR) — единая модель `PathBlending`, тесты `ProgramExporterBlendTests` (было сделано ранее, подтверждено) | ✅ |
| 3 | Паспортные параметры GP-серии: GP7/GP25/GP50/GP180 — скорости осей °/с, повторяемость ISO 9283, масса; официальные даташиты Yaskawa (`spec_source` в `robots.json`); исправлены устаревшие скорости GP25 | ✅ |
| 4 | Поля `RobotDefinition.RepeatabilityMm`/`MassKg` + парсинг `repeatability_mm`/`mass_kg`; тесты `RobotsJson_ParsesRepeatabilityAndMass` | ✅ |
| 5 | Тесты: ядро +3 (497 всего), UI 89; build 0 ошибок; smoke + exe | ✅ |
| 6 | Версия 3.5.0, документация Sprint 06 | ✅ |

## Что осталось долгом

- Паспортные скорости осей KUKA/ABB/Fanuc — UNKNOWN: публичные даташиты не
  нормизируют их в °/с, сторонние агрегаторы дают расхождения. `HasJointSpeedLimits=false`
  → оценка времени по пути TCP (честно). См. `KNOWN_ISSUES` п.6.
- `DocumentTransaction` — роль играет `CompositeCommand`.
- `INSERTBLOCK` — обработчик окна, не команда ядра.
- Панель свойств слоя (стиль/цвет/тип линии) не сделана.
- PEDIT — только JOIN.
- `ExternalCadConverter` end-to-end с реальным ODA/FreeCAD не проверен.
- Реальный YRC1000 не проверялся.

## Следующий спринт

Sprint 07 — этап 7 (4.0.0): симуляция (реальное время, ПЛК, конвейеры, датчики,
многороботность). См. `NEXT_TASK.md`.