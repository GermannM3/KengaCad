# Зависимости

## Прямые NuGet-пакеты

| Проект | Пакет | Версия | Назначение |
|---|---|---|---|
| KengaCAD | netDxf | 2023.11.10 | DXF import/export |
| KengaCAD | SkiaSharp | 2.88.7 | 2D-черчение |
| KengaCAD | SkiaSharp.Views.WPF | 2.88.7 | хост Skia в WPF |
| KengaCAD | SharpGLTF.Toolkit | 1.0.3 | glTF/GLB |
| KengaCAD | OPCFoundation.NetStandard.Opc.Ua.Client | 1.5.374.158 | OPC UA клиент |
| KengaCAD.Core | Scriban | 7.2.5 | шаблоны постпроцессоров |
| KengaCAD.Tests | xunit | 2.9.3 | тесты |
| KengaCAD.Tests | Microsoft.NET.Test.Sdk | 17.14.1 | тесты |
| KengaCAD.Tests | xunit.runner.visualstudio | 3.1.4 | тесты |
| KengaCAD.Cad.Tests | xunit + Test.Sdk + runner | те же | UI-тесты |
| KengaCAD.Mobile | Microsoft.Maui.* | MAUI | Android |

## Внешние программы (не NuGet)

| Инструмент | Нужен для | Что если нет |
|---|---|---|
| ODA File Converter | DWG → DXF | сообщение, импорт недоступен |
| FreeCAD (FreeCADCmd) | STEP/IGES → STL | сообщение, импорт недоступен |
| OpenSCAD | параметрическая 3D-генерация | сообщение |

## Target framework

- `KengaCAD` — `net8.0-windows`
- `KengaCAD.Core`, `KengaCAD.Tests` — `net8.0`
- `KengaCAD.Cad.Tests` — `net8.0-windows`
- Установленный SDK на машине: **10.0.301** (проект собирается как net8.0).

## Проблемы

- Нет lock-файла (нет `packages.lock.json`), нет `Directory.Packages.props`
  (central package management) — версии разбросаны.
- Версии NuGet зафиксированы, но проверок на уязвимости нет.
- CI не прогоняет тесты (см. ARCHITECTURE_AUDIT).
- `SKPoint` (SkiaSharp) используется в логике — смешение UI-типа и геометрии.
