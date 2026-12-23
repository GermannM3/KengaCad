# KengaCAD — дорожная карта (кратко)

Подробности и критерии готовности — в `docs/MASTER_ROADMAP.md`.

| Версия | Тема | Статус |
|---|---|---|
| 2.6.0 | Teach-пульт, зоны CNT, клик-политика, FitView | ✅ релиз |
| 2.6.1 | Sprint 01: ядро 2D-геометрии, OSNAP, аудит, CI-тесты | ✅ завершён |
| 2.7.0 | Документная модель, команды отмены, сериализация 3.0.0, восстановление | ✅ завершён |
| 2.8.0 | Командная система: команды-объекты, реестр, процессор, команды 2D и правки | ✅ завершён |
| 2.9.0 | CAD-ядро: слои, OFFSET/CHAMFER/STRETCH/ARRAY/PEDIT | ✅ завершён |
| 3.0.0 | Импорт/экспорт: DXF-полировки, DWG, STEP, импорт программ | ✅ завершён |
| 3.5.0 | Робототехника: параметры моделей, зоны, MOVC/MOVS | ✅ завершён |
| 4.0.0 | Симуляция реального времени, ПЛК, производственная линия | ✅ завершён |
| 4.5.0 | 3D/CAM по модели, параметрика, сборки | ✅ завершён |
| 5.0.0 | Плагины, SDK, Python API, Enterprise | ✅ завершён |

## Текущий фокус

Все 10 этапов MASTER_ROADMAP (2.6.0 → 5.0.0) закрыты.
Этап 9 (5.0.0) закрыт: плагины (`IPlugin`/`PluginHost` в `KengaCAD.Core/Plugins.cs`),
SDK (`KengaCadSdk`), Python API (`ScriptSession` + `PythonApiGenerator` +
консольный раннер `tools/KengaScript` + пример плагина `tools/ExamplePlugin`),
корпоративная лицензия (`LicenseValidator`/`LicenseGenerator`/`LicenseService`,
ECDSA P-256, offline-активация).
Дальше — «ещё 10%» (обсуждение с владельцем): Ellipse/Spline/Hatch, блоки,
листы, нативный DWG, solid B-Rep, UI-диалоги CAM и сборок.
См. `docs/development/CURRENT_SPRINT.md` и `docs/development/NEXT_TASK.md`.