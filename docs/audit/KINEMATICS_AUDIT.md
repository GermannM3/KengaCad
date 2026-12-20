# Аудит кинематики

## Представление

`DhParams` — параметры Денавита–Хартенберга (стандартная запись). Для каждого
робота — свой массив DH (`RobotKinematics.GetDhForRobot`), `RobotLibrary` читает
`robots.json` (DH, пределы, reach, скорость/ускорение осей).

## Прямая кинематика

`FkFull(jointsDeg, dh)` → `FkResult` (матрицы звеньев, позиция TCP, RPY).
`FkTcp` — только позиция. Проверено тестами `KinematicsFkTests`.

## Обратная кинематика

- `SolveIkPosition` — численный решатель (Levenberg–Marquardt / damped least squares).
- `SolveIkPositionWithRetries` — мульти-старт из разных начальных конфигураций.
- `SolveIkFull` — позиция + ориентация.
- При отказе возвращается `false` / диагностика (`ReachResult`), фиктивная поза
  не подставляется. Проверено `IkRobustnessTests`.

## Достижимость и сингулярности

- `CheckReach(target, dh, jointMin, jointMax, maxReachMm, seed)` → `ReachResult`
  (Reachable, Reason, JointsDeg). Различает «вне рабочего объёма», «IK не сошлась»,
  «сустав за лимитом».
- `CheckSingularity` — manipulability-инвариант якобиана, выделяет сингулярность
  сферического запястья (J5 ≈ 0/180°).

## Ограничения

- Модель — стандартный DH, без учёта modified DH и Product of Exponentials.
- Нет явного разделения конфигураций плеча/локтя/запястья (решатель численный).
- Нет внешних осей (линейные/поворотные) в кинематике.
- Нет матрицы Якоби как публичного контракта (`ComputeJacobian` не выделен).
- Нет 7-осевых роботов, SCARA, Delta.

## Приоритет

1. Выделить `IKinematicsSolver` / `ComputeJacobian` как явный контракт (Sprint 03).
2. Внешние оси и `MoveExternalAxis`.
3. Поддержка modified DH.
