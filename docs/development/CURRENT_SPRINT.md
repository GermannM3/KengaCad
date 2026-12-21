# Текущий спринт — Sprint 02 (завершён)

Версия: **2.7.0**. Отчёт — в `SESSION_HANDOFF.md`.

## Задачи

| # | Задача | Статус |
|---|---|---|
| 1 | Перенести `CadEntity` и наследников в `KengaCAD.Core` без WPF/SkiaSharp | ✅ |
| 2 | `EntityId`, `EntityCollection` (индекс, выбор, `Changed`), `CadDocument` | ✅ |
| 3 | Команды и `UndoRedoManager` вместо снимков `Stack<List<CadEntity>>` | ✅ |
| 4 | `DocumentSerializer` (`.kengacad` 3.0.0) и `DocumentMigration` (2.1.0 → 3.0.0) | ✅ |
| 5 | `ProjectRecovery` — автосохранение и восстановление после сбоя | ✅ |
| 6 | Тесты round-trip документа, undo/redo, миграции, восстановления | ✅ |
| 7 | UI-тесты идут последовательно (BAML грузится в общий `Application.Resources`) | ✅ |
| 8 | Документация и версия 2.7.0 | ✅ |

## Что осталось долгом

- `DocumentTransaction` (мультишаговая транзакция) — заменён `CompositeCommand`.
- Слои: `Layer` у сущностей есть, но UI их не показывает и не фильтрует.
- OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT — Sprint 04.

## Следующий спринт

Sprint 03 — Командная система (2.8.0). См. `NEXT_TASK.md`.
