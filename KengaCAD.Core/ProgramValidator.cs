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

        report.EstimatedCycleTimeSec = EstimateCycleTime(waypoints, operations);
        return report;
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
    {
        double total = 0;
        var cur = startPos ?? (0.0, 0.0, 0.0);
        // Первая точка считается только если известна, откуда едем.
        bool skipFirst = startPos == null;
        foreach (var op in operations)
        {
            var t = (op.Type ?? "").ToUpperInvariant();
            if (t == "WAIT") { total += op.WaitMs / 1000.0; continue; }
            if (t == "IO") { total += IoSwitchTimeSec; continue; }
            var wp = FindWp(waypoints, op.WaypointIndex);
            if (wp == null) continue;
            if (skipFirst) skipFirst = false;
            else
            {
                double dx = wp.X - cur.X, dy = wp.Y - cur.Y, dz = wp.Z - cur.Z;
                double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                double v = op.Speed > 0 ? op.Speed : wp.Speed;
                double a = op.Accel > 0 ? op.Accel : wp.Accel;
                total += MotionProfile.TravelTime(dist, v, a);
            }
            cur = (wp.X, wp.Y, wp.Z);
        }
        return total;
    }
}
