# Аудит 2D CAD

## Команды (по факту в `MainWindow.xaml.cs`)

Есть: LINE, POLYLINE, ARC, RECTANGLE, CIRCLE, TEXT, DIMLINEAR, DIMRADIUS,
EXTEND, FILLET, MIRROR, MOVE, COPY, ROTATE, SCALE, TRIM, PAN, LAYERNEW,
INSERTBLOCK, ZOOMEXTENTS/IN/OUT, VIEW*/WS_2D/WS_3D/WS_SPLIT.

Нет: PLINE как polyline с дугами, XLINE, RAY, ELLIPSE, SPLINE, POLYGON, POINT,
DONUT, HELIX, HATCH, REGION, BOUNDARY, CENTERLINE, CENTERMARK, OFFSET, CHAMFER,
STRETCH, BREAK, BREAKATPOINT, JOIN, EXPLODE, LENGTHEN, ALIGN, DIVIDE, MEASURE,
REVERSE, OVERKILL, PEDIT, ARRAY*.

## Привязки — главный разрыв

```csharp
private SKPoint SnapToPoint(SKPoint point)
{
    const int snapGridSize = 25;
    float x = (float)Math.Round(point.X / snapGridSize) * snapGridSize;
    ...
}
```

Это **grid snap**, а не объектная привязка. Ни Endpoint, ни Midpoint, ни Center,
ни Intersection, ни Perpendicular, ни Tangent, ни Quadrant, ни Nearest, ни Node.
При этом в статус-строке UI переключатель называется «ВКЛ/ВЫКЛ» и воспринимается
пользователем как привязка.

## Слои

`_currentLayer` (строка) + `LayerComboBox` с 4 предустановленными именами.
`LAYERNEW` добавляет имя. Нет: видимости, заморозки, блокировки, цвета/типа линии
по слою, фильтров, состояний.

## Размеры

`DimLinearEntity`, `DimRadiusEntity` — статические. Нет стилей, допусков,
ассоциативности, DIMALIGNED/DIMANGULAR/DIMDIAMETER/DIMARC/DIMORDINATE,
DIMBASELINE/DIMCONTINUE, MLEADER, MTEXT, TABLE.

## Блоки

`INSERTBLOCK` есть как команда. Полноценных блоков (определения, атрибуты,
редактор, динамические) нет.

## Печать

`PdfExporter.ExportDrawing` — растр 1200×800. Нет листов, видовых экранов,
масштабов, стилей печати, многостраничного PDF, рамок и штампов ЕСКД.

## Файлы

- DXF — `NetDxfIO` (импорт/экспорт, round-trip тест).
- DWG — только через ODA File Converter (внешний), иначе сообщение.
- `.kengacad` — собственный формат (см. `CadDocumentIO.cs`).

## Приоритет на ближайшие спринты

1. OSNAP (настоящий) — сделано в Sprint 01.
2. Геометрическое ядро 2D в Core (отрезок, круг, дуга, пересечения, проекции,
   расстояния) — основа для OSNAP, TRIM, FILLET, OFFSET.
3. OFFSET, CHAMFER, STRETCH, ARRAY, PEDIT.
4. Менеджер слоёв.
5. Размеры: DIMALIGNED/DIMDIAMETER/DIMANGULAR + ассоциативность.
