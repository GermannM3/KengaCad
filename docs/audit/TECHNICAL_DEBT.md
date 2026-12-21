# Технический долг

## Высокий приоритет

1. **`SnapToPoint` = grid snap вместо OSNAP.** Выдавалось за привязку. Закрыто
   в Sprint 01 (настоящий OSNAP на геометрическом ядре).
2. ~~**Сущности 2D в WPF-проекте** (`CadEntities.cs` в `KengaCAD/`), а не в ядре:
   нельзя переиспользовать в Core/CLI/мобильном.~~ Закрыто в Sprint 02:
   модель (`CadEntities.cs`, `CadGeometry.cs`) и геометрия переехали в
   `KengaCAD.Core`; в `KengaCAD/` остался `CadEntityRenderer.cs` (адаптер Skia/WPF).
3. **`MainWindow.xaml.cs` — 5100+ строк**, UI и логика смешаны.
4. ~~**CI не запускает xUnit-тесты** — регрессии ловятся только локально.~~
   Закрыто в Sprint 01 (`.github/workflows/ci.yml`, jobs `test-core`, `test-ui`).
5. ~~**`_undoStack` — снимки всего документа**, без транзакций и команд.~~
   Закрыто в Sprint 02: `UndoRedoManager` + команды (`AddEntityCommand`,
   `RemoveEntityCommand`, `EditEntityCommand`, `ReplaceEntityCommand`,
   `CompositeCommand`). Долг-остаток: нет `DocumentTransaction` (мультишаговая
   транзакция с откатом) — сейчас её роль играет `CompositeCommand`.

## Средний приоритет

6. Нет геометрического ядра 2D в Core (закрыто частично в Sprint 01).
7. Нет пространственного индекса: привязки/выбор линейны.
8. ~~`SKPoint` в логике вместо собственных `Point2D`.~~ Закрыто в Sprint 02:
   логика и модель работают на `Point2D` (double); `SKPoint` остался только
   в рендерере и в обработчиках холста.
9. Паспортные скорости/ускорения осей есть только у GP25.
10. ~~Зоны сглаживания только для Yaskawa.~~ Закрыто: зоны для всех 5 брендов
    (Yaskawa CNT, KUKA C_DIS, ABB zN, Fanuc CNT, UR r-радиус), в том числе
    в программе ячейки `ProgramExporter` (раньше `C_DIS`/`z50`/`CNT100` были
    зашиты в код).
11. Импорт программ контроллера: точки, операции и зоны всех 5 брендов
    (`ControllerProgramImporter`). Скорости в операциях — приближённые;
    для .jbi есть отдельный `InformImporter` с инструкциями, но в UI не задействован.
12. Нет менеджера слоёв (видимость/заморозка/блокировка/стиль).
12a. Симуляция идёт по реальному времени (`MotionTimeline`, `ExecutionFrame.TimeMs`),
    MoveJ — по паспортным скоростям осей (ускорения осей в библиотеке не заданы —
    равномерный профиль), темп 0.25×…4×. Нет синхронизации с ПЛК/конвейером и
    внешними осями.

## Низкий приоритет

13. `_legacy/` — Python-клиент, дублирует функционал; не удалять до паритета.
14. `installers/Output/crossplatform-staging/` — staging-копии,易 путаница.
15. Нет central package management и lock-файлов.
16. Нет бенчмарков.

## Правила по долгу

- Не «чинить» долг попутно, если задача не про него — сначала закончить задачу.
- Каждый закрытый долг — запись в `docs/development/COMPLETED_TASKS.md`
  и в `docs/audit/TECHNICAL_DEBT.md` (этот файл).
