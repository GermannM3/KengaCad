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

        report.EstimatedCycleTimeSec = EstimateCycle(operations, waypoints);
        return report;
    }

    private static ProgramWaypoint? FindWp(IReadOnlyList<ProgramWaypoint> wps, int index)
        => wps.FirstOrDefault(w => w.Index == index) ?? (index >= 1 && index <= wps.Count ? wps[index - 1] : null);

    private static double EstimateCycle(IReadOnlyList<ProgramOperation> ops, IReadOnlyList<ProgramWaypoint> wps)
    {
        double total = 0;
        (double X, double Y, double Z) cur = (0, 0, 0);
        bool first = true;
        foreach (var op in ops)
        {
            var t = (op.Type ?? "").ToUpperInvariant();
            if (t == "WAIT") { total += op.WaitMs / 1000.0; continue; }
            if (t == "IO") { total += 0.05; continue; }
            var wp = FindWp(wps, op.WaypointIndex);
            if (wp == null) continue;
            if (!first)
            {
                double dx = wp.X - cur.X, dy = wp.Y - cur.Y, dz = wp.Z - cur.Z;
                double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                total += dist / Math.Max(1.0, op.Speed);
                if (t == "MOVEJ") total += 0.25;
            }
            first = false;
            cur = (wp.X, wp.Y, wp.Z);
        }
        return total;
    }
}
