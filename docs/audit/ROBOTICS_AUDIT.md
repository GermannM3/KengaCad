# Аудит робототехники

## Что реализовано и проверено

| Возможность | Файл | Тесты |
|---|---|---|
| FK (полная поза, TCP, RPY) | `RobotKinematics.FkFull/FkTcp` | `KinematicsFkTests` |
| IK позиционная (LM, DLS, мульти-старт) | `SolveIkPosition`, `SolveIkPositionWithRetries` | `IkRobustnessTests` |
| IK с ориентацией | `SolveIkFull` | `IkRobustnessTests` |
| Достижимость | `CheckReach` | `ReachAndSingularityTests` |
| Сингулярность (J5 ≈ 0/180°) | `CheckSingularity`, manipulability | `ReachAndSingularityTests` |
| Коллизии AABB/OBB, sweep, self, robot↔robot | `CoreCollision` | `CollisionTests`, `SweptCollisionTests` |
| Валидация программы | `ProgramValidator` | `PlannerAndValidatorTests` |
| Оценка времени цикла | `EstimateCycleTime` | `CycleTimeTests`, `JointLimitCycleTimeTests` |
| Контур → траектория → программа | `ContourToolpath`, `ContourOffset`, `ContourToProgram`, `ContourReport` | 60+ тестов |
| Пульт (SERVO, E-Stop, MANUAL/PLAY, deadman, JOG %) | `PendantState` | `PendantStateTests`, `MainWindowPendantTests` |
| Зоны CNT (Yaskawa INFORM) | `PathBlending`, `ExportYaskawaInform` | `PathBlendingTests`, `ExportTests` |
| Калибровка инструмента (TCP) по касаниям | `ToolCalibration`, `ToolCalibrationDialog` | `ToolCalibrationTests`, `MainWindowProgramImportTests` |

## Библиотека роботов

`KengaCAD/config/robots.json`: 21 запись — KUKA 6, ABB 5, Fanuc 4, Yaskawa 4,
демо-робот и «своя модель». Паспортные скорости осей (`joint_speed_dps`) заполнены
только у Yaskawa GP25; у остальных поле пустое → `EstimateCycleTime` использует
значения по умолчанию.

## Постпроцессоры

`Postprocessors.cs` + Scriban-шаблоны (`config/templates/*.sbn`) + `postprocessors.json`:
Yaskawa INFORM `.jbi`, KUKA KRL `.src`, ABB RAPID `.mod`, Fanuc TP `.ls`, UR Script `.script`.
У каждого есть fallback C#-экспорт на случай отсутствия шаблона.

- Зоны сглаживания реализованы для всех 5 брендов: Yaskawa `CNTn`, KUKA `C_DIS`
  (вкл/выкл), ABB `zN`/`fine`, Fanuc `CNTn`/`FINE`, UR `r`-радиус.
  Правило расстановки — `PathBlending` (концы контура и принудительные точки
  всегда точные). Ограничение: у KUKA нет процентной зоны, у UR радиус — приближение.
- Зоны в программе ячейки (`ProgramExporter`, MoveL/MoveJ + IO/WAIT) считаются
  тем же `PathBlending` — раньше были зашиты (`C_DIS` всегда, `z50`, `CNT100`).
- Импорта существующих программ (`.jbi/.src/.mod/.ls`) нет.
- Проверки совместимости с контроллером (кроме структурных тестов) нет.

## Симуляция

`SIMULATE/SIMPAUSE/SIMSTOP/SIMRESET` — проигрывание по точкам в 3D. Без реального
времени, без физики, без ПЛК-логики, без конвейеров/датчиков.

## Разрывы с целевой платформой

1. Нет `MOVC`/`MOVS`/`MoveSpline`.
2. Импорт программ контроллера: точки, операции (MoveJ/MoveL/IO/WAIT) и зоны всех
   5 брендов — `ControllerProgramImporter` (Yaskawa `.jbi`, KUKA `.krl/.src`,
   ABB `.mod`, Fanuc `.ls`, UR `.urp`; кнопка «PRG→»). Зоны читаются из CNTn/zN/
   C_DIS/`r=` и переэкспортируются (`ProgramOperation.ZonePercent`). `InformImporter`
   отдельно разбирает инструкции .jbi (MOVJ/MOVL/DOUT/TIMER).
3. Нет виртуального ПЛК и производственной линии.
4. Нет многороботной симуляции (кроме статической проверки коллизий робот↔робот).
5. Мало данных: паспортные скорости/ускорения у большинства моделей отсутствуют.
6. Нет планирования обхода препятствий (только обнаружение).
