# Аудит геометрии

## Что есть

- 2D: отрезки, окружности, дуги, полилинии, прямоугольники (в WPF-проекте).
  `CadGeometry` — перемещение, поворот, масштаб, клонирование, зеркало,
  вычисление персечений и т.п. Проверяется косвенно через UI-тесты и DXF round-trip.
- 3D: `MeshData`, `ProfileExtruder`, загрузчики STL/OBJ/glTF, `MeshDataConverter`,
  `MeshGeometryHelper` (габариты, центровка).
- Контурные утилиты в ядре: `ContourOffset` (смещение контура), `ContourReport`
  (длина, площадь, самопересечения), `WorkplaneToolpath`.

## Чего нет

1. **Отдельного геометрического ядра в Core** для 2D: `Point2D`, `Vector2D`,
   `Segment2D`, `Circle2D`, `Arc2D`, `BoundingBox2D`, `Transform2D`,
   `IntersectionService`, `DistanceService`, `ProjectionService`, `OffsetService`,
   `GeometryTolerance`.
   Поэтому OSNAP, CHAMFER, OFFSET, STRETCH приходится писать ad hoc или не писать.
2. **B-Rep / NURBS / булевых операций**. STEP/IGES → только сетка через FreeCAD.
3. **Единых допущений** (tolerance) — сравнения `==` и эпсилоны вразнобой.
4. **Пространственного индекса** (R-tree / grid) для быстрых привязок и выбора
   на больших чертежах.

## Решение

В Sprint 01 в `KengaCAD.Core` добавлено геометрическое ядро 2D
(`Geometry2D.cs`: Point2D, Vector2D, Segment2D, Circle2D, Arc2D, BoundingBox2D,
Transform2D, GeometryTolerance) и сервисы:
`IntersectionService`, `DistanceService`, `ProjectionService` — с тестами.
На этой базе реализован настоящий OSNAP (см. `docs/audit/CAD_AUDIT.md`).
