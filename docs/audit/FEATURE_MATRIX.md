# Матрица функций: факт против целевой платформы

Легенда: ✅ есть и проверено тестами; 🟡 частично; ❌ нет; ⚠️ есть, но выдаётся
за другое (вводит в заблуждение).

## 2D-черчение (AutoCAD)

| Функция | Статус | Комментарий |
|---|---|---|
| LINE | ✅ | `LINE` |
| POLYLINE | 🟡 | ломаная, без дуг |
| ARC | ✅ | `ARC` |
| CIRCLE | ✅ | `CIRCLE` |
| RECTANGLE | ✅ | `RECTANGLE` |
| ELLIPSE | ❌ | |
| SPLINE | ❌ | |
| TEXT | ✅ | `TEXT` (ядро, `TextCommand`) |
| MTEXT | ❌ | |
| DIMLINEAR | ✅ | `DIMLINEAR` (ядро, 3 точки) |
| DIMRADIUS | ✅ | `DIMRADIUS` (ядро, окружность + выноска) |
| DIMALIGNED / DIMANGULAR / DIMDIAMETER | ❌ | |
| HATCH | ❌ | |
| BLOCK / INSERT | 🟡 | `INSERTBLOCK` без определения блока |
| LAYER | 🟡 | только имя |
| OSNAP | ⚠️→✅ | было grid snap; закрыто в Sprint 01 |
| OFFSET | ❌ | в Core есть `ContourOffset`, но команды нет |
| TRIM / EXTEND | ✅ | |
| FILLET | ✅ | |
| CHAMFER | ❌ | |
| MOVE / COPY / ROTATE / SCALE / MIRROR | ✅ | |
| ARRAY / STRETCH / PEDIT | ❌ | |
| UNDO / REDO | ✅ | `UndoRedoManager` + команды; отмена точечная |
| DWG | ⚠️ | только через ODA (внешний) |
| DXF | ✅ | `NetDxfIO` |
| PDF / печать | 🟡 | растр 1200×800 |
| Model space / Layout | ❌ | |
| Документная модель в ядре | ✅ | `CadDocument`, `EntityCollection`, `EntityId` |
| Формат .kengacad 3.0.0 + миграция | ✅ | `DocumentSerializer`, `DocumentMigration` |
| Аварийное восстановление | ✅ | `ProjectRecovery` (автосохранение при выходе) |
| Слои (видимость, стиль) | ❌ | `Layer` у сущностей есть, UI не использует |
| Командная система в ядре | ✅ | `Commands.cs`, `CommandRegistry` (алиасы), `CommandProcessor`; лента и строка запускают одни команды |
| Команды из командной строки с координатами | ✅ | `LINE 0,0 100,0` рисует сразу; `CommandPoints` |

## Робототехника (RoboDK / RoboCAD)

| Функция | Статус | Комментарий |
|---|---|---|
| Библиотека роботов | 🟡 | 21 модель, параметры неполные |
| FK | ✅ | `FkFull` |
| IK | ✅ | LM/DLS, мульти-старт |
| Reach / сингулярности | ✅ | |
| Коллизии (AABB/OBB/sweep) | ✅ | |
| Teach-пульт | ✅ | SERVO/E-Stop/MANUAL-PLAY/deadman/JOG |
| TCP-JOG | ✅ | |
| Траектория по контуру | ✅ | `ContourToolpath`, `WorkplaneToolpath` |
| CAM (контурная резка/сварка) | ✅ | ~80% |
| 3D-обработка по модели | ❌ | |
| Постпроцессоры (5 брендов) | 🟡 | экспорт есть, импорт нет |
| Зоны сглаживания | ✅ | CNT (Yaskawa/Fanuc), C_DIS (KUKA), zN/fine (ABB), r-радиус (UR); правило PathBlending |
| MOVC / MOVS | ❌ | |
| Оценка цикла | ✅ | |
| Симуляция | 🟡 | кадры по реальному времени (`MotionTimeline`, `ExecutionFrame.TimeMs`): WAIT = заданные мс, MoveL = профиль скорости/ускорения, MoveJ = паспортные скорости осей; темп 0.25×…4×; ПЛК/конвейер нет |
| Производственная линия | ❌ | |
| Виртуальный ПЛК | ❌ | |
| Импорт программ контроллера | 🟡 | точки + операции (MoveJ/MoveL/IO/WAIT) + зоны всех 5 брендов (`ControllerProgramImporter`, кнопка «PRG→») |
| Калибровка инструмента (TCP) | 🟡 | 4-точечный метод по касаниям (`ToolCalibration`, кнопка «TCP⚙»); Z-калибровки и калибровки базы нет |
| Многороботная симуляция | ❌ | |
| B-Rep / параметрика / сборки | ❌ | |

## Итоговая оценка

- **Замена AutoCAD:** ~25%. Есть базовое черчение и DXF, нет ядра, OSNAP был
  сеткой, нет параметрики, листов, блоков.
- **Замена RoboCAD/RoboDK:** ~75%. Кинематика, коллизии, CAM по контуру и
  постпроцессоры работают; нет импорта программ, 3D-обработки, симуляции
  реального времени и производственной линии.
