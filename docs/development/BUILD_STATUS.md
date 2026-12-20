# Состояние сборки

Дата: декабрь 2026 (Sprint 01, версия 2.6.1).

## Локально

| Проверка | Результат |
|---|---|
| `dotnet build KengaCAD.slnx -c Release` | **0 ошибок**, 4 предупреждения |
| `dotnet test KengaCAD.Tests` | 287/287 |
| `dotnet test KengaCAD.Cad.Tests` | 55/55 |
| 4 smoke | OK |
| `KengaCAD.exe` | Responding=True |

## Предупреждения (известные, не блокируют)

- `ExternalCadConverter.cs(33)` CS8602 — возможный null.
- `ObjLoader.cs(20)` CS8618 — Material не инициализирован.
- `MotionPlanner.cs(205)` CS8601 — возможный null.
- `RobotLink.cs(93)` SYSLIB0014 — устаревший `WebRequest`.

## CI

`.github/workflows/ci.yml`:
- `build-desktop`, `build-core`, `test-core` (новый), `test-ui` (новый),
  `smoke-core`, `test-legacy-export`, `build-android`.

## Замечания

- .NET 8 в проектах; SDK на машине — 10.0.301.
- `NU1900` (не удалось загрузить индекс NuGet) — сетевое, не влияет на сборку.
