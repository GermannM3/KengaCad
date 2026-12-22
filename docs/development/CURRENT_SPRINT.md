# Текущий спринт — Sprint 03 (завершён)

Версия: **2.8.0**. Отчёт — в `SESSION_HANDOFF.md`.

## Задачи

| # | Задача | Статус |
|---|---|---|
| 1 | `CommandRegistry` (имя/алиасы → фабрика), `CommandContext` (документ, история, слой/цвет, `HitTest`) | ✅ |
| 2 | `InteractiveCommand` — конечный автомат: `OnPoint`/`OnEnter`/`OnCancel`/`Prompt`/`IsFinished`/`Points`/`LastMessage` | ✅ |
| 3 | Команды рисования: `Line`, `Circle`, `Rectangle`, `Polyline`, `Arc`, `Text` | ✅ |
| 4 | Команды правки: `Move`, `Copy`, `Rotate`, `Scale`, `Mirror`, `Trim`, `Extend`, `Fillet` | ✅ |
| 5 | Размерные команды: `DimLinear` (3 точки), `DimRadius` (окружность + выноска) | ✅ |
| 6 | `CommandProcessor` + `CommandPoints`: `LINE 0,0 100,0` рисует линию из строки | ✅ |
| 7 | `MainWindow` — тонкий адаптер: `_activeCommand`, лента и командная строка запускают одну команду | ✅ |
| 8 | Тесты: 61 ядро + 12 UI; build 0 ошибок; 4 smoke exit=0; версия 2.8.0 | ✅ |

## Что осталось долгом

- `DocumentTransaction` (мультишаговая транзакция) — заменён `CompositeCommand`.
- Слои: `Layer` у сущностей есть, но UI их не показывает и не фильтрует.
- OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT — Sprint 04.

## Следующий спринт

Sprint 04 — CAD-ядро (2.9.0): размеры 3 видов, менеджер слоёв, OFFSET/CHAMFER/
STRETCH/ARRAY/PEDIT. См. `NEXT_TASK.md`.