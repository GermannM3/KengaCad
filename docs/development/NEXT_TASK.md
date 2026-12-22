# Следующая задача — Sprint 04 (этап 4 роадмапа): CAD-ядро, версия 2.9.0

Критерий готовности этапа: размеры (3 вида), слои, OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT.

## Контекст

- Командная система уже в ядре (Sprint 03): `Commands.cs`, `CommandRegistry.cs`,
  `CommandProcessor.cs`; все команды — объекты `InteractiveCommand` с алиасами.
  Новые команды добавлять туда же и регистрировать в `CommandRegistry`.
- `Layer` уже есть у сущностей (`CadEntity.Layer`), но менеджер слоёв не сделан:
  нет видимости/заморозки/блокировки/стиля и UI-панели.
- Тесты: `KengaCAD.Tests` (434) — ядро; `KengaCAD.Cad.Tests` (79) — UI (STA,
  `WpfTestApp.Ensure()`, `DisableTestParallelization`).
- Проверка захода: `Stop-Process KengaCAD` → build → оба test-проекта →
  4 smoke → запуск exe + `Responding` → commit/push.

## Задачи

1. **Менеджер слоёв** (`KengaCAD.Core/LayerManager.cs`):
   - `CadLayer` (`Name`, `Visible`, `Frozen`, `Locked`, `Color`, `Linetype`, `Lineweight`),
     `LayerManager` (`Add`, `Remove`, `Get`, `Exists`, `SetCurrent`).
   - Сериализация в `CadDocument`/`DocumentSerializer` (формат 3.1.0, миграция 3.0.0).
   - `EntityCollection`/рендер учитывают `Visible`/`Frozen` (фильтрация на отрисовке
     и в `HitEntity`).
   - UI: панель слоёв (список, видимость, заморозка, текущий слой) — если времени
     не хватит, хотя бы API + тесты + честная запись в KNOWN_ISSUES.
2. **OFFSET** (`OffsetCommand` + `CadGeometry.OffsetEntity`):
   - линия/окружность/полилиния/дуга; через `HitTest` выбрать, расстояние точкой;
   - в ядро (тестируемо), алиас `O`.
3. **CHAMFER** (`ChamferCommand`):
   - две линии + расстояние(я) точкой/числом; укоротить/обрезать, вставить фаску;
   - в ядро, алиас `CHA`.
4. **STRETCH** (`StretchCommand`):
   - рамка или точка + базовая/целевая точка; двигать только вершины внутри рамки;
   - в ядро, алиас `S`.
5. **ARRAY** (`ArrayCommand`):
   - прямоугольный массив (строки × столбцы, шаг) выделенных сущностей;
   - в ядро, алиас `AR`.
6. **PEDIT** (`PeditCommand`):
   - объединение коллинеарных отрезков/ломаных в одну полилинию (упрощённый JOIN);
   - в ядро, алиас `PE`.
7. **Тесты**: на каждую команду и менеджер слоёв — ядро; UI-тест на панель слоёв
   (если сделана). Не ломать существующие 434/79 и 4 smoke.
8. **Документация**: версия 2.9.0, `SESSION_HANDOFF`, `CURRENT_SPRINT`, `NEXT_TASK`,
   `FEATURE_MATRIX`, `CURRENT_STATE`, `KNOWN_ISSUES`, `ROADMAP`.

## Ограничения

- `MainWindow.xaml.cs` править точечно: новые команды запускать через
  `StartInteractiveCommand`/реестр, не переписывать окно.
- Не выдавать заглушку за реализацию: если UI-панель слоёв не успевает — честно
  записать в `KNOWN_ISSUES.md`, API и тесты должны быть.
- После каждого шага: build → test → smoke → commit/push.