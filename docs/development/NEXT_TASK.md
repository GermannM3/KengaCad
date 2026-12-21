# Следующая задача

Sprint 03 — Командная система (2.8.0).

## Цель

Команды — объекты с параметрами, а не `switch` в `MainWindow`: одинаково
работают из ленты, командной строки, горячих клавиш и тестов; одна операция —
одно действие отмены.

## Задачи

1. Вынести разбор командной строки (`ProcessCommand`, `TryHandleEditCommand`)
   из `MainWindow` в ядро: `CommandRegistry` (имя/алиас → фабрика команды),
   `CommandContext` (документ, история, текущие настройки слоя/цвета).
2. Команды-объекты с состоянием: `LineCommand`, `CircleCommand`, `PolylineCommand`,
   `MoveCommand`, `CopyCommand`, `RotateCommand`, `ScaleCommand`, `MirrorCommand`,
   `TrimCommand`, `ExtendCommand`, `FilletCommand`, `TextCommand`, `DimCommand`.
   Каждая — конечный автомат: `OnPoint(Point2D)`, `OnEnter()`, `OnCancel()`,
   `Prompt`, `IsFinished`.
3. `MainWindow` становится тонким адаптером: клик по холсту → `activeCommand.OnPoint`,
   Enter/Esc → `OnEnter`/`OnCancel`, статус — `activeCommand.Prompt`.
4. Тесты ядра: полный сценарий каждой команды без окна (ввод точек → проверка
   документа и истории), отмена на каждом шаге, алиасы.
5. UI-тесты: ввод `LINE 0,0 100,0` в командной строке даёт линию; Esc отменяет
   незавершённую команду.

## Ограничения

- `MainWindow.xaml.cs` править точечно: вынос разбора команд, не переписывать окно.
- Не ломать 373 + 67 тестов и 4 smoke.
- После каждого шага: build → test → smoke → commit/push.
