namespace KengaCAD;

/// <summary>Коллизии уровня Core: OBB-звенья и AABB-препятствия (без WPF).</summary>
public static class CoreCollision
{
    public static bool AabbOverlap(
        (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ) a,
        (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ) b,
        double margin = 0)
    {
        return a.MinX - margin <= b.MaxX && a.MaxX + margin >= b.MinX
            && a.MinY - margin <= b.MaxY && a.MaxY + margin >= b.MinY
            && a.MinZ - margin <= b.MaxZ && a.MaxZ + margin >= b.MinZ;
    }

    public static (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)
        SphereAabb((double X, double Y, double Z) c, double r) =>
        (c.X - r, c.Y - r, c.Z - r, c.X + r, c.Y + r, c.Z + r);

    public static (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)
        SegmentCapsuleAabb((double X, double Y, double Z) a, (double X, double Y, double Z) b, double radius)
    {
        return (
            Math.Min(a.X, b.X) - radius,
            Math.Min(a.Y, b.Y) - radius,
            Math.Min(a.Z, b.Z) - radius,
            Math.Max(a.X, b.X) + radius,
            Math.Max(a.Y, b.Y) + radius,
            Math.Max(a.Z, b.Z) + radius);
    }

    public static List<ValidationHit> CheckLinksVsObstacles(
        IReadOnlyList<(double X, double Y, double Z)> linkPositions,
        IReadOnlyList<AabbObstacle> obstacles,
        double linkRadius = 35)
    {
        var hits = new List<ValidationHit>();
        for (int i = 0; i < linkPositions.Count; i++)
        {
            var aabb = SphereAabb(linkPositions[i], linkRadius);
            foreach (var obs in obstacles)
            {
                var ob = (obs.MinX, obs.MinY, obs.MinZ, obs.MaxX, obs.MaxY, obs.MaxZ);
                if (AabbOverlap(aabb, ob))
                {
                    hits.Add(new ValidationHit
                    {
                        Kind = "collision",
                        Message = $"link_{i} × {obs.Name}",
                        Step = i,
                        X = linkPositions[i].X,
                        Y = linkPositions[i].Y,
                        Z = linkPositions[i].Z
                    });
                }
            }
        }
        return hits;
    }

    public static List<ValidationHit> CheckTrajectoryVsObstacles(
        IReadOnlyList<(double X, double Y, double Z)> trajectory,
        IReadOnlyList<AabbObstacle> obstacles,
        double margin = 8)
    {
        var hits = new List<ValidationHit>();
        for (int i = 0; i < trajectory.Count; i++)
        {
            var pt = trajectory[i];
            var sphere = SphereAabb(pt, margin);
            foreach (var obs in obstacles)
            {
                var ob = (obs.MinX, obs.MinY, obs.MinZ, obs.MaxX, obs.MaxY, obs.MaxZ);
                if (AabbOverlap(sphere, ob))
                {
                    hits.Add(new ValidationHit
                    {
                        Kind = "collision",
                        Message = $"trajectory × {obs.Name}",
                        Step = i,
                        X = pt.X, Y = pt.Y, Z = pt.Z
                    });
                }
            }
        }
        return hits;
    }

    public static List<ValidationHit> CheckSelfCollision(
        IReadOnlyList<(double X, double Y, double Z)> links,
        double linkRadius = 35,
        double minGap = 15)
    {
        var hits = new List<ValidationHit>();
        for (int i = 0; i < links.Count; i++)
        {
            for (int j = i + 2; j < links.Count; j++)
            {
                var a = links[i];
                var b = links[j];
                double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
                double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (dist < linkRadius * 2 + minGap)
                {
                    hits.Add(new ValidationHit
                    {
                        Kind = "self",
                        Message = $"link_{i} × link_{j}",
                        Step = i,
                        X = a.X, Y = a.Y, Z = a.Z
                    });
                }
            }
        }
        return hits;
    }

    /// <summary>Коллизия двух роботов: сферы вокруг link positions (+ base offset).</summary>
    public static List<ValidationHit> CheckRobotVsRobot(
        IReadOnlyList<(double X, double Y, double Z)> linksA,
        (double X, double Y, double Z) baseA,
        string nameA,
        IReadOnlyList<(double X, double Y, double Z)> linksB,
        (double X, double Y, double Z) baseB,
        string nameB,
        double linkRadius = 40)
    {
        var hits = new List<ValidationHit>();
        var wa = linksA.Select(p => (p.X + baseA.X, p.Y + baseA.Y, p.Z + baseA.Z)).ToList();
        var wb = linksB.Select(p => (p.X + baseB.X, p.Y + baseB.Y, p.Z + baseB.Z)).ToList();
        for (int i = 0; i < wa.Count; i++)
        {
            for (int j = 0; j < wb.Count; j++)
            {
                double dx = wa[i].Item1 - wb[j].Item1;
                double dy = wa[i].Item2 - wb[j].Item2;
                double dz = wa[i].Item3 - wb[j].Item3;
                if (Math.Sqrt(dx * dx + dy * dy + dz * dz) < linkRadius * 2)
                {
                    hits.Add(new ValidationHit
                    {
                        Kind = "collision",
                        Message = $"{nameA}.L{i} × {nameB}.L{j}",
                        Step = i,
                        X = wa[i].Item1, Y = wa[i].Item2, Z = wa[i].Item3
                    });
                }
            }
        }
        return hits;
    }

    public static List<ValidationHit> CheckLinksVsObstaclesObb(
        IReadOnlyList<(double X, double Y, double Z)> linkPositions,
        IReadOnlyList<AabbObstacle> obstacles,
        double linkRadius = 35)
    {
        var hits = new List<ValidationHit>();
        // OBB-proxy: capsule AABB between consecutive links
        for (int i = 1; i < linkPositions.Count; i++)
        {
            var a = linkPositions[i - 1];
            var b = linkPositions[i];
            var aabb = SegmentCapsuleAabb(a, b, linkRadius);
            foreach (var obs in obstacles)
            {
                var ob = (obs.MinX, obs.MinY, obs.MinZ, obs.MaxX, obs.MaxY, obs.MaxZ);
                if (AabbOverlap(aabb, ob))
                {
                    hits.Add(new ValidationHit
                    {
                        Kind = "collision",
                        Message = $"link_{i - 1}-{i} × {obs.Name}",
                        Step = i,
                        X = b.X, Y = b.Y, Z = b.Z
                    });
                }
            }
        }
        hits.AddRange(CheckLinksVsObstacles(linkPositions, obstacles, linkRadius));
        return hits;
    }

    public static bool ConfigurationCollides(
        IReadOnlyList<(double X, double Y, double Z)> links,
        IReadOnlyList<AabbObstacle> obstacles,
        double linkRadius = 35)
        => CheckLinksVsObstacles(links, obstacles, linkRadius).Count > 0
           || CheckSelfCollision(links, linkRadius).Count > 0;
}
