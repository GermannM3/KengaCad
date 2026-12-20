# Аудит архитектуры

## Фактическое устройство

```text
KengaCAD/          WPF, net8.0-windows. MainWindow 4600+ строк: UI + логика + документ.
  CadEntities.cs       LineEntity, CircleEntity, RectangleEntity, PolylineEntity,
                       ArcEntity, TextEntity, DimLinearEntity, DimRadiusEntity
  CadGeometry.cs       Move/Rotate/Scale/Clone и прочие операции над сущностями
  NetDxfIO.cs          DXF import/export (netDxf)
  PdfExporter.cs       растр в PDF
  ExternalCadConverter.cs  DWG → ODA, STEP → FreeCAD → STL (внешние процессы)
  StlLoader/ObjLoader/GltfLoader  меши
  RobotVisualBuilder, WorkcellObject, CollisionDetector, OpcUaClient
KengaCAD.Core/     net8.0, без WPF.
  RobotKinematics, RobotLibrary, RobotLink  — FK/IK/reach/сингулярности
  CoreCollision, MotionPlanner, MotionProfile — движение и коллизии
  ProgramValidator, ProgramExporter, Postprocessors, PostprocessorEngine
  ContourToolpath/Offset/Report/ToProgram, WorkplaneToolpath, ProfileExtruder
  PendantState, PathBlending, SceneClickPolicy
```

## Что хорошо

- Ядро уже отделено от UI: кинематика, коллизии, постпроцессоры проверяются
  xUnit-тестами без WPF (256 тестов).
- Постпроцессоры вынесены в Scriban-шаблоны + JSON-конфиг — добавление бренда
  не требует правки кода.
- Есть устойчивые точки расширения: `PathBlending`, `SceneClickPolicy`,
  `ContourReport` — логика в ядре, тесты рядом.

## Проблемы (подтверждённые чтением кода)

1. **Нет единой документной модели.** `_entities` — `List<CadEntity>` прямо в
   `MainWindow`. Undo — `Stack<List<CadEntity>>` со снимками. Нет `EntityId`,
   нет транзакций, нет сериализатора документа как сущности.
2. **Сущности 2D живут в WPF-проекте**, а не в ядре: их нельзя использовать в
   `KengaCAD.Core`, CLI или мобильном без привязки к WPF.
3. **`MainWindow.xaml.cs` — монолит** (4600+ строк). Правка точечная возможна,
   но любая новая команда добавляет ещё строк туда же.
4. **CI не запускает xUnit-тесты** (только build и 4 smoke).
5. **Импорт STEP/IGES зависит от внешних программ** (FreeCAD/ODA) и даёт только
   сетку, не B-Rep.
6. **Нет DI/настройки жизненного цикла**: состояние документа — поля окна.

## Решение для следующего этапа

Не переписывать сразу. Порядок:
1. Выносить проверяемые правила в ядро (сделано частично: PathBlending, SceneClickPolicy).
2. Геометрическое ядро 2D в `KengaCAD.Core` (Point2D/Vector2D/Segment2D/…) и
   подключать его из WPF-сущностей и из OSNAP.
3. Добавить xUnit в CI.
4. Затем — `EntityId`, транзакции и `DocumentSerializer` как отдельный слой.
