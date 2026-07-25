namespace KengaCAD;

/// <summary>
/// Планировщик движений: RRT-Connect в joint space + дискретизация MoveL.
/// </summary>
public static class MotionPlanner
{
    public sealed class PlanResult
    {
        public bool Ok { get; set; }
        public string Message { get; set; } = "";
        public List<double[]> JointPath { get; set; } = new();
        public List<ProgramWaypoint> ViaWaypoints { get; set; } = new();
        public List<ProgramOperation> Operations { get; set; } = new();
    }

    /// <summary>Collision-free MoveJ: RRT-Connect от startJoints к IK(goal).</summary>
    public static PlanResult PlanMoveJ(
        double[] startJoints,
        (double X, double Y, double Z) goal,
        RobotDefinition robot,
        IReadOnlyList<AabbObstacle> obstacles,
        int maxNodes = 800,
        double stepDeg = 12,
        double goalBias = 0.15,
        int? seed = null)
    {
        var dh = robot.DhParams.Length >= 6 ? robot.DhParams : RobotKinematics.DefaultDh;
        // Prefer joint goal when available — avoids fragile cartesian IK in planner entry.
        if (!RobotKinematics.SolveIkPosition(goal, startJoints, dh, robot.JointMin, robot.JointMax, out var goalQ, maxIterations: 200, posEpsMm: 2.0))
        {
            // Fallback: treat start as goal if already close
            var fk = RobotKinematics.FkFull(startJoints, dh).TcpPos;
            double dx = goal.X - fk.X, dy = goal.Y - fk.Y, dz = goal.Z - fk.Z;
            if (Math.Sqrt(dx * dx + dy * dy + dz * dz) < 5)
                goalQ = startJoints.ToArray();
            else
                return new PlanResult { Ok = false, Message = "IK к цели не сошлась" };
        }

        if (!ConfigFree(goalQ, dh, obstacles))
            return new PlanResult { Ok = false, Message = "Цель в коллизии" };
        if (!ConfigFree(startJoints, dh, obstacles))
            return new PlanResult { Ok = false, Message = "Старт в коллизии" };

        // Short path: direct steer in joint space
        if (SteerFree(startJoints, goalQ, dh, obstacles))
        {
            return BuildJointPathResult(new List<double[]> { startJoints.ToArray(), goalQ }, dh, "Direct MoveJ");
        }

        var rng = seed.HasValue ? new Random(seed.Value) : new Random(42);
        var path = RrtToGoal(startJoints, goalQ, robot, dh, obstacles, rng, maxNodes, stepDeg, goalBias);
        if (path == null)
            return new PlanResult { Ok = false, Message = "RRT не нашёл путь" };

        path = Shortcut(path, dh, obstacles);
        return BuildJointPathResult(path, dh, $"RRT OK, {path.Count} узлов");
    }

    private static PlanResult BuildJointPathResult(List<double[]> path, IReadOnlyList<DhParams> dh, string message)
    {
        var vias = new List<ProgramWaypoint>();
        var ops = new List<ProgramOperation>();
        int idx = 1;
        foreach (var q in path)
        {
            var fk = RobotKinematics.FkFull(q, dh).TcpPos;
            vias.Add(new ProgramWaypoint
            {
                Index = idx,
                X = fk.X, Y = fk.Y, Z = fk.Z,
                Speed = 80
            });
            ops.Add(new ProgramOperation
            {
                Index = idx,
                Type = "MoveJ",
                WaypointIndex = idx,
                Speed = 80
            });
            idx++;
        }

        return new PlanResult
        {
            Ok = true,
            Message = message,
            JointPath = path,
            ViaWaypoints = vias,
            Operations = ops
        };
    }

    /// <summary>
    /// MoveL с проверкой сегмента; при коллизии — поиск via через midpoint вверх + RRT.
    /// </summary>
    public static PlanResult PlanMoveL(
        (double X, double Y, double Z) from,
        (double X, double Y, double Z) to,
        double[] seedJoints,
        RobotDefinition robot,
        IReadOnlyList<AabbObstacle> obstacles,
        int samples = 24)
    {
        var dh = robot.DhParams.Length >= 6 ? robot.DhParams : RobotKinematics.DefaultDh;
        var pts = new List<(double X, double Y, double Z)>();
        for (int i = 0; i <= samples; i++)
        {
            double t = i / (double)samples;
            pts.Add((
                from.X + (to.X - from.X) * t,
                from.Y + (to.Y - from.Y) * t,
                from.Z + (to.Z - from.Z) * t));
        }

        var coll = CoreCollision.CheckTrajectoryVsObstacles(pts, obstacles);
        if (coll.Count == 0)
        {
            return new PlanResult
            {
                Ok = true,
                Message = "MoveL прямая OK",
                ViaWaypoints =
                {
                    new ProgramWaypoint { Index = 1, X = from.X, Y = from.Y, Z = from.Z, Speed = 100 },
                    new ProgramWaypoint { Index = 2, X = to.X, Y = to.Y, Z = to.Z, Speed = 100 }
                },
                Operations =
                {
                    new ProgramOperation { Index = 1, Type = "MoveL", WaypointIndex = 1, Speed = 100 },
                    new ProgramOperation { Index = 2, Type = "MoveL", WaypointIndex = 2, Speed = 100 }
                }
            };
        }

        // Try vias above the midpoints
        for (int lift = 100; lift <= 400; lift += 100)
        {
            var mid = (
                (from.X + to.X) * 0.5,
                (from.Y + to.Y) * 0.5,
                Math.Max(from.Z, to.Z) + lift);
            var a = PlanMoveJ(seedJoints, mid, robot, obstacles, maxNodes: 400);
            if (!a.Ok || a.JointPath.Count == 0) continue;
            var qMid = a.JointPath[^1];
            var b = PlanMoveJ(qMid, to, robot, obstacles, maxNodes: 400);
            if (!b.Ok) continue;

            var vias = new List<ProgramWaypoint>();
            var ops = new List<ProgramOperation>();
            int idx = 1;
            void AddFk(double[] q, string type)
            {
                var p = RobotKinematics.FkFull(q, dh).TcpPos;
                vias.Add(new ProgramWaypoint { Index = idx, X = p.X, Y = p.Y, Z = p.Z, Speed = 80 });
                ops.Add(new ProgramOperation { Index = idx, Type = type, WaypointIndex = idx, Speed = 80 });
                idx++;
            }

            vias.Add(new ProgramWaypoint { Index = idx, X = from.X, Y = from.Y, Z = from.Z, Speed = 80 });
            ops.Add(new ProgramOperation { Index = idx, Type = "MoveJ", WaypointIndex = idx, Speed = 80 });
            idx++;
            AddFk(qMid, "MoveJ");
            vias.Add(new ProgramWaypoint { Index = idx, X = to.X, Y = to.Y, Z = to.Z, Speed = 80 });
            ops.Add(new ProgramOperation { Index = idx, Type = "MoveL", WaypointIndex = idx, Speed = 80 });

            return new PlanResult
            {
                Ok = true,
                Message = $"MoveL через via Z+{lift}",
                ViaWaypoints = vias,
                Operations = ops,
                JointPath = a.JointPath.Concat(b.JointPath).ToList()
            };
        }

        return new PlanResult { Ok = false, Message = "Не удалось обойти коллизию на MoveL" };
    }

    /// <summary>Перестроить программу: вставить объезд для каждого MoveL с коллизией.</summary>
    public static PlanResult ReplanProgram(
        IReadOnlyList<ProgramWaypoint> waypoints,
        IReadOnlyList<ProgramOperation> operations,
        RobotDefinition robot,
        IReadOnlyList<AabbObstacle> obstacles,
        double[]? seedJoints = null)
    {
        seedJoints ??= new double[RobotKinematics.NumJoints];
        var dh = robot.DhParams.Length >= 6 ? robot.DhParams : RobotKinematics.DefaultDh;
        var newWps = new List<ProgramWaypoint>();
        var newOps = new List<ProgramOperation>();
        (double X, double Y, double Z)? last = null;
        var q = seedJoints.ToArray();
        int wi = 1;

        foreach (var op in operations)
        {
            var t = (op.Type ?? "").ToUpperInvariant();
            if (t is "WAIT" or "IO")
            {
                newOps.Add(new ProgramOperation
                {
                    Index = newOps.Count + 1,
                    Type = op.Type,
                    WaypointIndex = op.WaypointIndex,
                    WaitMs = op.WaitMs,
                    IoChannel = op.IoChannel,
                    IoValue = op.IoValue,
                    Speed = op.Speed
                });
                continue;
            }

            var wp = waypoints.FirstOrDefault(w => w.Index == op.WaypointIndex)
                     ?? (op.WaypointIndex >= 1 && op.WaypointIndex <= waypoints.Count
                         ? waypoints[op.WaypointIndex - 1]
                         : null);
            if (wp == null) continue;

            var goal = (wp.X, wp.Y, wp.Z);
            if (last == null || t == "MOVEJ")
            {
                var plan = PlanMoveJ(q, goal, robot, obstacles);
                if (!plan.Ok)
                    return new PlanResult { Ok = false, Message = plan.Message };
                if (plan.JointPath.Count > 0) q = plan.JointPath[^1];
                foreach (var v in plan.ViaWaypoints)
                {
                    var nw = new ProgramWaypoint
                    {
                        Index = wi++,
                        X = v.X, Y = v.Y, Z = v.Z,
                        Speed = op.Speed
                    };
                    newWps.Add(nw);
                    newOps.Add(new ProgramOperation
                    {
                        Index = newOps.Count + 1,
                        Type = "MoveJ",
                        WaypointIndex = nw.Index,
                        Speed = op.Speed
                    });
                }
            }
            else
            {
                var plan = PlanMoveL(last.Value, goal, q, robot, obstacles);
                if (!plan.Ok)
                    return new PlanResult { Ok = false, Message = plan.Message };
                if (plan.JointPath.Count > 0) q = plan.JointPath[^1];
                else if (RobotKinematics.SolveIkPosition(goal, q, dh, robot.JointMin, robot.JointMax, out var gq))
                    q = gq;
                // skip first point of via (duplicate of last)
                foreach (var v in plan.ViaWaypoints.Skip(1))
                {
                    var nw = new ProgramWaypoint
                    {
                        Index = wi++,
                        X = v.X, Y = v.Y, Z = v.Z,
                        Speed = op.Speed
                    };
                    newWps.Add(nw);
                    newOps.Add(new ProgramOperation
                    {
                        Index = newOps.Count + 1,
                        Type = plan.ViaWaypoints.Count > 2 && v != plan.ViaWaypoints[^1] ? "MoveJ" : "MoveL",
                        WaypointIndex = nw.Index,
                        Speed = op.Speed
                    });
                }
            }

            last = goal;
        }

        return new PlanResult
        {
            Ok = true,
            Message = $"Перестроено: {newWps.Count} точек",
            ViaWaypoints = newWps,
            Operations = newOps,
            JointPath = new List<double[]> { q }
        };
    }

    private static bool ConfigFree(double[] q, IReadOnlyList<DhParams> dh, IReadOnlyList<AabbObstacle> obstacles)
    {
        var fk = RobotKinematics.FkFull(q, dh);
        // Planner: obstacles only (self-collision AABB is too noisy for RRT seed)
        return CoreCollision.CheckLinksVsObstacles(fk.LinkPositions, obstacles).Count == 0;
    }

    private static List<double[]>? RrtToGoal(
        double[] start,
        double[] goal,
        RobotDefinition robot,
        IReadOnlyList<DhParams> dh,
        IReadOnlyList<AabbObstacle> obstacles,
        Random rng,
        int maxNodes,
        double stepDeg,
        double goalBias)
    {
        var tree = new List<Node> { new(start, -1) };
        for (int iter = 0; iter < maxNodes; iter++)
        {
            double[] sample = rng.NextDouble() < goalBias ? goal : RandomConfig(robot, rng);
            if (!Extend(tree, sample, robot, dh, obstacles, stepDeg, out var reached))
                continue;
            if (Dist(reached, goal) < stepDeg)
            {
                if (SteerFree(reached, goal, dh, obstacles))
                {
                    tree.Add(new Node(goal, tree.Count - 1));
                    return Trace(tree);
                }
            }
        }
        if (SteerFree(start, goal, dh, obstacles))
            return new List<double[]> { start.ToArray(), goal.ToArray() };
        return null;
    }

    private static bool Extend(
        List<Node> tree,
        double[] target,
        RobotDefinition robot,
        IReadOnlyList<DhParams> dh,
        IReadOnlyList<AabbObstacle> obstacles,
        double stepDeg,
        out double[] reached)
    {
        int nearest = 0;
        double best = double.MaxValue;
        for (int i = 0; i < tree.Count; i++)
        {
            double d = Dist(tree[i].Q, target);
            if (d < best) { best = d; nearest = i; }
        }

        var from = tree[nearest].Q;
        var dir = new double[6];
        double len = 0;
        for (int i = 0; i < 6; i++)
        {
            dir[i] = target[i] - from[i];
            len += dir[i] * dir[i];
        }
        len = Math.Sqrt(len);
        if (len < 1e-6) { reached = from; return true; }
        double scale = Math.Min(1.0, stepDeg / len);
        var next = new double[6];
        for (int i = 0; i < 6; i++)
            next[i] = Math.Clamp(from[i] + dir[i] * scale, robot.JointMin[i], robot.JointMax[i]);

        if (!SteerFree(from, next, dh, obstacles))
        {
            reached = from;
            return false;
        }
        tree.Add(new Node(next, nearest));
        reached = next;
        return true;
    }

    private static bool SteerFree(double[] a, double[] b, IReadOnlyList<DhParams> dh, IReadOnlyList<AabbObstacle> obstacles)
    {
        for (int s = 1; s <= 4; s++)
        {
            double t = s / 4.0;
            var q = new double[6];
            for (int i = 0; i < 6; i++) q[i] = a[i] + (b[i] - a[i]) * t;
            if (!ConfigFree(q, dh, obstacles)) return false;
        }
        return true;
    }

    private static List<double[]> Trace(List<Node> tree)
    {
        var path = new List<double[]>();
        int i = tree.Count - 1;
        while (i >= 0)
        {
            path.Add(tree[i].Q);
            i = tree[i].Parent;
        }
        path.Reverse();
        return path;
    }

    private static List<double[]> Shortcut(List<double[]> path, IReadOnlyList<DhParams> dh, IReadOnlyList<AabbObstacle> obstacles)
    {
        if (path.Count < 3) return path;
        var result = new List<double[]> { path[0] };
        int i = 0;
        while (i < path.Count - 1)
        {
            int j = path.Count - 1;
            while (j > i + 1 && !SteerFree(path[i], path[j], dh, obstacles)) j--;
            result.Add(path[j]);
            i = j;
        }
        return result;
    }

    private static double[] RandomConfig(RobotDefinition robot, Random rng)
    {
        var q = new double[6];
        for (int i = 0; i < 6; i++)
            q[i] = robot.JointMin[i] + rng.NextDouble() * (robot.JointMax[i] - robot.JointMin[i]);
        return q;
    }

    private static double Dist(double[] a, double[] b)
    {
        double s = 0;
        for (int i = 0; i < 6; i++) { double d = a[i] - b[i]; s += d * d; }
        return Math.Sqrt(s);
    }

    private sealed class Node
    {
        public double[] Q { get; }
        public int Parent { get; }
        public Node(double[] q, int parent) { Q = q; Parent = parent; }
    }
}
