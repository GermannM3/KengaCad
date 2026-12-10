namespace KengaCAD;

/// <summary>Валидация программы: reach, singularity, collision, cycle time.</summary>
public static class ProgramValidator
{
    public static ValidationReport Validate(
        IReadOnlyList<ProgramWaypoint> waypoints,
        IReadOnlyList<ProgramOperation> operations,
        RobotDefinition robot,
        IReadOnlyList<AabbObstacle> obstacles,
        double[]? seedJoints = null,
        bool blockOnCollision = true)
    {
        var report = new ValidationReport();
        seedJoints ??= new double[RobotKinematics.NumJoints];
        var dh = robot.DhParams.Length >= 6 ? robot.DhParams : RobotKinematics.DefaultDh;

        var traj = new List<(double X, double Y, double Z)>();
        // Последовательность достижимых поз для проверки коллизий вдоль движения.
        var seq = new List<(string Type, ProgramWaypoint Wp, double[] Q)>();
        foreach (var op in operations)
        {
            var t = (op.Type ?? "").ToUpperInvariant();
            if (t is "WAIT" or "IO") continue;
            var wp = FindWp(waypoints, op.WaypointIndex);
            if (wp == null) continue;
            traj.Add((wp.X, wp.Y, wp.Z));

            var reach = RobotKinematics.CheckReach(
                (wp.X, wp.Y, wp.Z), dh, robot.JointMin, robot.JointMax, robot.MaxReachMm, seedJoints);
            if (!reach.Reachable)
            {
                report.ReachFailCount++;
                report.Errors.Add($"P{wp.Index}: {reach.Reason}");
                report.Hits.Add(new ValidationHit
                {
                    Kind = "reach",
                    Message = reach.Reason,
                    Step = wp.Index,
                    X = wp.X, Y = wp.Y, Z = wp.Z
                });
            }
            else if (reach.JointsDeg != null)
            {
                seedJoints = reach.JointsDeg;
                seq.Add((t, wp, reach.JointsDeg));
                var sing = RobotKinematics.CheckSingularity(seedJoints, dh);
                if (sing.Singular)
                {
                    report.SingularityCount++;
                    report.Warnings.Add($"P{wp.Index}: {sing.Reason}");
                    report.Hits.Add(new ValidationHit
                    {
                        Kind = "singularity",
                        Message = sing.Reason,
                        Step = wp.Index,
                        X = wp.X, Y = wp.Y, Z = wp.Z
                    });
                }
            }
        }

        var coll = CoreCollision.CheckTrajectoryVsObstacles(traj, obstacles);
        report.CollisionCount = coll.Count;
        report.Hits.AddRange(coll);
        foreach (var h in coll)
        {
            if (blockOnCollision)
                report.Errors.Add($"Коллизия: {h.Message} @ step {h.Step}");
            else
                report.Warnings.Add($"Коллизия: {h.Message} @ step {h.Step}");
        }

        // FK sample with OBB capsules vs obstacles
        var fk = RobotKinematics.FkFull(seedJoints, dh);
        var linkHits = CoreCollision.CheckLinksVsObstaclesObb(fk.LinkPositions, obstacles);
        report.Hits.AddRange(linkHits);
        if (linkHits.Count > 0)
        {
            report.CollisionCount += linkHits.Count;
            foreach (var h in linkHits.Take(20))
            {
                if (blockOnCollision)
                    report.Errors.Add($"Link коллизия: {h.Message}");
                else
                    report.Warnings.Add($"Link коллизия: {h.Message}");
            }
        }

        var self = CoreCollision.CheckSelfCollision(fk.LinkPositions);
        report.Hits.AddRange(self);
        if (self.Count > 0)
            report.Warnings.Add($"Self-collision links: {self.Count}");

        // Коллизии вдоль движения (а не только в путевых точках).
        SweepSegments(seq, dh, robot, obstacles, report, blockOnCollision);

        // Оценка цикла с паспортными динамиками осей: MoveJ ограничивают приводы, а не путь TCP.
        report.EstimatedCycleTimeSec = EstimateCycleTime(
            waypoints, operations, null, seq, robot, out int jointLimited);
        report.JointLimitedSegments = jointLimited;
        if (jointLimited > 0)
            report.Warnings.Add(
                $"Ограничение по осям: {jointLimited} сегмент(ов) медленнее траекторного профиля (паспортные скорости осей)");
        return report;
    }

    /// <summary>
    /// Проверка коллизий вдоль сегментов движения. MoveL интерполируется в декартовом
    /// пространстве (IK от предыдущей позы), MoveJ — в пространстве суставов. Так
    /// ловится «проход сквозь» препятствие между путевыми точками, который проверка
    /// только по точкам пропускала.
    /// </summary>
    private static void SweepSegments(
        List<(string Type, ProgramWaypoint Wp, double[] Q)> seq,
        IReadOnlyList<DhParams> dh,
        RobotDefinition robot,
        IReadOnlyList<AabbObstacle> obstacles,
        ValidationReport report,
        bool blockOnCollision)
    {
        for (int i = 1; i < seq.Count; i++)
        {
            var a = seq[i - 1];
            var b = seq[i];
            bool cartesian = b.Type == "MOVEL";
            double dist = Math.Sqrt(
                Math.Pow(b.Wp.X - a.Wp.X, 2) + Math.Pow(b.Wp.Y - a.Wp.Y, 2) + Math.Pow(b.Wp.Z - a.Wp.Z, 2));
            int steps = cartesian ? Math.Clamp((int)Math.Ceiling(dist / 25.0), 4, 20) : 8;
            var prevQ = a.Q;
            for (int s = 1; s < steps; s++)
            {
                double t = s / (double)steps;
                double[] q;
                if (cartesian)
                {
                    var target = (
                        a.Wp.X + (b.Wp.X - a.Wp.X) * t,
                        a.Wp.Y + (b.Wp.Y - a.Wp.Y) * t,
                        a.Wp.Z + (b.Wp.Z - a.Wp.Z) * t);
                    if (!RobotKinematics.SolveIkPosition(
                            target, prevQ, dh, robot.JointMin, robot.JointMax, out q,
                            maxIterations: 40, posEpsMm: 5.0))
                        break; // не сошлись — не выдумываем коллизию
                }
                else
                {
                    q = new double[RobotKinematics.NumJoints];
                    for (int j = 0; j < q.Length; j++) q[j] = a.Q[j] + (b.Q[j] - a.Q[j]) * t;
                }

                var fk = RobotKinematics.FkFull(q, dh);
                var hits = CoreCollision.CheckLinksVsObstaclesObb(fk.LinkPositions, obstacles);
                if (hits.Count > 0)
                {
                    report.CollisionCount += hits.Count;
                    var h = hits[0];
                    string msg = $"Коллизия по пути P{a.Wp.Index}→P{b.Wp.Index}: {h.Message}";
                    if (blockOnCollision) report.Errors.Add(msg);
                    else report.Warnings.Add(msg);
                    report.Hits.Add(new ValidationHit
                    {
                        Kind = "collision",
                        Message = msg,
                        Step = b.Wp.Index,
                        X = h.X, Y = h.Y, Z = h.Z
                    });
                    break;
                }
                prevQ = q;
            }
        }
    }

    private static ProgramWaypoint? FindWp(IReadOnlyList<ProgramWaypoint> wps, int index)
        => wps.FirstOrDefault(w => w.Index == index) ?? (index >= 1 && index <= wps.Count ? wps[index - 1] : null);

    /// <summary>Задержка переключения дискретного выхода (реле/сигнал), с.</summary>
    private const double IoSwitchTimeSec = 0.05;

    /// <summary>
    /// Оценка времени программы. Перемещения считаются по трапециевидному профилю
    /// скорости с учётом разгона/торможения, а не наивным «путь / скорость».
    /// MoveJ оценивается по пути TCP — это нижняя граница: без паспортных скоростей
    /// по осям joint-space время восстановить нельзя.
    /// </summary>
    public static double EstimateCycleTime(
        IReadOnlyList<ProgramWaypoint> waypoints,
        IReadOnlyList<ProgramOperation> operations)
        => EstimateCycleTime(waypoints, operations, null);

    /// <summary>
    /// То же, но от известной стартовой позиции робота: тогда засчитывается и
    /// перемещение home → первая точка программы. Без стартовой позиции первый
    /// переход не учитывается (неизвестно, откуда старт).
    /// </summary>
    public static double EstimateCycleTime(
        IReadOnlyList<ProgramWaypoint> waypoints,
        IReadOnlyList<ProgramOperation> operations,
        (double X, double Y, double Z)? startPos)
        => EstimateCycleTime(waypoints, operations, startPos, null, null);

    /// <summary>
    /// То же с учётом паспортных динамик осей. Для каждого перехода берётся максимум из
    /// времени по пути TCP и времени самой «медленной» оси: привод не может превысить
    /// предельную скорость, поэтому сегмент не короче. Именно это делает MoveJ честным —
    /// поворот оси на 180° при 210°/с занимает больше секунды, даже если TCP при этом
    /// прошёл 20 мм «по воздуху».
    ///
    /// Если у робота паспортные скорости осей неизвестны (нулевые), результат совпадает
    /// с предыдущей оценкой по TCP — выдуманных чисел не подставляется.
    /// </summary>
    /// <param name="seq">
    /// Достижимые позы с типом движения и решением IK (в градусах), в порядке операций.
    /// Передаётся из <see cref="Validate"/>, где IK уже посчитан.
    /// </param>
    /// <param name="robot">Робот с паспортными скоростями/ускорениями осей.</param>
    /// <param name="jointLimitedSegments">Сколько сегментов ограничены осями, а не TCP-профилем.</param>
    public static double EstimateCycleTime(
        IReadOnlyList<ProgramWaypoint> waypoints,
        IReadOnlyList<ProgramOperation> operations,
        (double X, double Y, double Z)? startPos,
        IReadOnlyList<(string Type, ProgramWaypoint Wp, double[] Q)>? seq,
        RobotDefinition? robot,
        out int jointLimitedSegments)
    {
        jointLimitedSegments = 0;
        double total = 0;
        var cur = startPos ?? (0.0, 0.0, 0.0);
        // Первая точка считается только если известна, откуда едем.
        bool skipFirst = startPos == null;
        int seqIdx = -1;
        int searchFrom = 0;
        foreach (var op in operations)
        {
            var t = (op.Type ?? "").ToUpperInvariant();
            if (t == "WAIT") { total += op.WaitMs / 1000.0; continue; }
            if (t == "IO") { total += IoSwitchTimeSec; continue; }
            var wp = FindWp(waypoints, op.WaypointIndex);
            if (wp == null) continue;

            // seq содержит только可达 точки (недостижимые пропущены), поэтому ищем вперёд от searchFrom:
            // WAIT/IO и недостижимые точки не ломают соотнесение операций с позами.
            if (seq != null)
            {
                seqIdx = -1;
                for (int k = searchFrom; k < seq.Count; k++)
                {
                    if (!ReferenceEquals(seq[k].Wp, wp)) continue;
                    seqIdx = k;
                    searchFrom = k + 1;
                    break;
                }
            }

            if (skipFirst) skipFirst = false;
            else
            {
                double dx = wp.X - cur.X, dy = wp.Y - cur.Y, dz = wp.Z - cur.Z;
                double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                double v = op.Speed > 0 ? op.Speed : wp.Speed;
                double a = op.Accel > 0 ? op.Accel : wp.Accel;

                double[]? deltas = null;
                if (seqIdx >= 0 && seq!.Count > seqIdx && seq[seqIdx].Q.Length == RobotKinematics.NumJoints)
                {
                    // предыдущая поза в seq — это seqIdx-1; для первого可达 сегмента оси неизвестны
                    if (seqIdx >= 1)
                    {
                        var prevQ = seq[seqIdx - 1].Q;
                        deltas = new double[RobotKinematics.NumJoints];
                        for (int j = 0; j < deltas.Length; j++)
                            deltas[j] = Math.Abs(seq[seqIdx].Q[j] - prevQ[j]);
                    }
                }

                bool jointLimited = false;
                total += MotionProfile.SegmentTime(
                    dist, v, a,
                    deltas,
                    robot?.JointMaxSpeedDegS,
                    robot?.JointMaxAccelDegS2,
                    out jointLimited);
                if (jointLimited) jointLimitedSegments++;
            }
            cur = (wp.X, wp.Y, wp.Z);
        }
        return total;
    }

    /// <summary>Перегрузка без счётчика ограниченных сегментов.</summary>
    public static double EstimateCycleTime(
        IReadOnlyList<ProgramWaypoint> waypoints,
        IReadOnlyList<ProgramOperation> operations,
        (double X, double Y, double Z)? startPos,
        IReadOnlyList<(string Type, ProgramWaypoint Wp, double[] Q)>? seq,
        RobotDefinition? robot)
        => EstimateCycleTime(waypoints, operations, startPos, seq, robot, out _);
}
