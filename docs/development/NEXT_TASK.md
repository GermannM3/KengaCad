# Следующая задача — Sprint 05 (этап 5 роадмапа): импорт/экспорт, версия 3.0.0

Критерий готовности этапа: DXF-полировки, DWG, STEP (или честный отказ) и
импорт программ — всё с тестами и без заглушек.

## Контекст

- DXF уже есть: `NetDxfIO` (netDxf) + round-trip тест `DxfRoundTripTests`.
  Что полируется: слои при экспорте/импорте, полилинии (LWPOLYLINE), размеры
  (DIMLINEAR/DIMRADIUS), цвет по слою.
- DWG — только через внешний ODA File Converter (`ExternalCadConverter`);
  STEP/IGES — через внешний FreeCAD → сетка. Честный отказ = понятная ошибка
  и статус, а не тихий провал.
- Импорт программ: `ControllerProgramImporter` (5 брендов) есть; в UI — кнопка
  «PRG→». `InformImporter` (.jbi) в UI не задействован.
- Тесты: `KengaCAD.Tests` (492) — ядро; `KengaCAD.Cad.Tests` (83) — UI (STA,
  `WpfTestApp.Ensure()`, `DisableTestParallelization`).
- Проверка захода: `Stop-Process KengaCAD` → build → оба test-проекта →
  4 smoke → запуск exe + `Responding` → commit/push.

## Задачи

1. **DXF-полировки** (`NetDxfIO`):
   - экспорт слоёв (цвет/видимость), полилиний (LWPOLYLINE) и размеров;
   - импорт: слои восстанавливаются в `LayerManager`, полилинии — в
     `PolylineEntity`; round-trip тест на файл с обоими.
2. **DWG**: проверить `ExternalCadConverter` end-to-end; если ODA нет —
   честная ошибка в статусной строке и тест «ODA отсутствует → понятное
   сообщение», без падения.
3. **STEP/IGES**: та же политика — сетка через FreeCAD есть; если инструмент
   отсутствует — честный отказ; записать в KNOWN_ISSUES, что это сетка,
   а не B-Rep.
4. **Импорт программ**: `InformImporter` (.jbi) в UI — кнопка/пункт меню,
   импорт точек и операций в документ/программу; тест.
5. **Тесты**: round-trip DXF со слоями и полилиниями, импорт программ,
   поведение при отсутствии внешних инструментов.
6. **Документация**: версия 3.0.0, `SESSION_HANDOFF`, `CURRENT_SPRINT`,
   `NEXT_TASK`, `FEATURE_MATRIX`, `CURRENT_STATE`, `KNOWN_ISSUES`, `ROADMAP`.

## Ограничения

- Не выдавать сетку за B-Rep и экспорт за совместимость с контроллером.
- Не удалять работающие модули (`ExternalCadConverter` работает).
- `MainWindow.xaml.cs` править точечно.
- После каждого шага: build → test → smoke → commit/push.
