# Следующая задача

Sprint 02 — Документная модель (2.7.0).

## Цель

Вынести 2D-сущности и логику документа из WPF-проекта в ядро и сделать
документ一等ным объектом с транзакциями.

## Задачи

1. Перенести `CadEntity` и наследников (`LineEntity`, `CircleEntity`,
   `RectangleEntity`, `PolylineEntity`, `ArcEntity`, `TextEntity`,
   `DimLinearEntity`, `DimRadiusEntity`) в `KengaCAD.Core` как
   `CadDocument`-модель без зависимости от WPF/SkiaSharp.
   UI-рендер остаётся в `KengaCAD/` и работает поверх новой модели.
2. `EntityId` (стабильный GUID/long), `EntityCollection` (индекс, выбор).
3. `DocumentTransaction` + `UndoRedoManager` — команды-объекты вместо
   снимков `Stack<List<CadEntity>>`.
4. `DocumentSerializer` — сериализация `.kengacad` через модель, миграции
   старых форматов (`DocumentMigration`).
5. `ProjectRecovery` — восстановление после сбоя.
6. Тесты: round-trip документа, undo/redo, миграция.

## Ограничения

- `MainWindow.xaml.cs` править точечно: только подмену `_entities` на новый
  тип документа и вызовы `UndoRedoManager`.
- Не ломать существующие 342 теста.
- После каждого шага: build → test → smoke → commit/push.

## Почему не раньше

Перенос сущностей в ядро затрагивает весь WPF-код (рендер, выбор, команды).
Делать это поверх готового OSNAP безопаснее, чем совмещать.
