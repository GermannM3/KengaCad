# План реализации

Полная дорожная карта — `docs/MASTER_ROADMAP.md`. Здесь — Sprint 01 и порядок.

## Sprint 01 — Stabilization & Engineering Foundation

| # | Задача | Статус |
|---|---|---|
| 1 | Проверка состояния (git, dotnet, restore, build, test, smoke) | ✅ |
| 2 | Инвентаризация TODO/FIXME/заглушек | ✅ |
| 3 | Аудит подсистем → `docs/audit/*.md` | ✅ |
| 4 | Геометрическое ядро 2D в Core + тесты | ✅ |
| 5 | Настоящий OSNAP поверх ядра + тесты | ✅ |
| 6 | Проверка GP25 (FK/IK/INFORM) | ✅ |
| 7 | xUnit в CI | ✅ |
| 8 | `SPRINT_01_REPORT.md` | ✅ |

Отложено (не сделано, честно):
- Единая документная модель (`EntityId`, транзакции, `DocumentSerializer`) —
  требует переноса сущностей в ядро, это отдельный спринт.
- Менеджер слоёв, OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT.

## Порядок дальше

1. **Sprint 02 — Документная модель:** перенос 2D-сущностей в `KengaCAD.Core`,
   `EntityId`, `DocumentTransaction`, `UndoRedoManager`, `DocumentSerializer`,
   миграции форматов, восстановление после сбоя.
2. **Sprint 03 — Командная система:** `ICommand`, `CommandManager`, команды как
   объекты с параметрами; команды 2D переезжают туда.
3. **Sprint 04 — CAD-ядро:** размеры (DIMALIGNED/DIMANGULAR/DIMDIAMETER), слои,
   OFFSET, CHAMFER, STRETCH, ARRAY, PEDIT, HATCH.
4. **Sprint 05 — Импорт/экспорт:** DXF-полировки, DWG через ODA с проверкой,
   STEP/IGES через OCCT (или честный отказ), импорт `.jbi/.src/.mod/.ls`.
5. **Sprint 06 — Робототехника:** паспортные параметры всех моделей, зоны
   сглаживания для остальных брендов, MOVC/MOVS, обход препятствий.
6. **Sprint 07 — Симуляция:** реальное время, ПЛК, конвейеры, датчики.
7. **Sprint 08+ — 3D/CAM/параметрика, плагины, SDK, Python API.**

## Правила для каждого спринта

- Задача заканчивается, когда есть код **и** тест **и** запись в документации.
- После каждого спринта — `SPRINT_XX_REPORT.md` и bump версии, если изменилась
  функциональность.
- Ничего не объявлять готовым без прогона тестов.
