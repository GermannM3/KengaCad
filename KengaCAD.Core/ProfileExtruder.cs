namespace KengaCAD;

/// <summary>EXTRUDE замкнутого 2D-профиля в prism mesh (AutoCAD-подобно).</summary>
public static class ProfileExtruder
{
    public static (bool Ok, string Error, MeshData? Mesh) ExtrudeRectangle(
        double x0, double y0, double x1, double y1, double heightMm)
    {
        if (heightMm <= 0.01)
            return (false, "Высота выдавливания должна быть > 0.", null);
        double minX = Math.Min(x0, x1), maxX = Math.Max(x0, x1);
        double minY = Math.Min(y0, y1), maxY = Math.Max(y0, y1);
        if (maxX - minX < 0.1 || maxY - minY < 0.1)
            return (false, "Прямоугольник слишком мал.", null);
        return (true, "", MakeBox((float)minX, (float)minY, 0, (float)maxX, (float)maxY, (float)heightMm));
    }

    public static (bool Ok, string Error, MeshData? Mesh) ExtrudeCircle(
        double cx, double cy, double radius, double heightMm, int segments = 32)
    {
        if (heightMm <= 0.01) return (false, "Высота выдавливания должна быть > 0.", null);
        if (radius < 0.1) return (false, "Радиус слишком мал.", null);
        segments = Math.Clamp(segments, 8, 128);
        var ring = new List<(float X, float Y)>(segments);
        for (int i = 0; i < segments; i++)
        {
            double a = 2 * Math.PI * i / segments;
            ring.Add(((float)(cx + radius * Math.Cos(a)), (float)(cy + radius * Math.Sin(a))));
        }
        return ExtrudeClosedPolyline(ring, heightMm);
    }

    public static (bool Ok, string Error, MeshData? Mesh) ExtrudeClosedPolyline(
        IReadOnlyList<(float X, float Y)> points, double heightMm)
    {
        if (heightMm <= 0.01) return (false, "Высота выдавливания должна быть > 0.", null);
        if (points == null || points.Count < 3)
            return (false, "Нужен замкнутый контур (≥ 3 точки).", null);

        var pts = NormalizeClosed(points);
        if (pts.Count < 3)
            return (false, "Контур не замкнут или вырожден (REGION).", null);

        float z0 = 0, z1 = (float)heightMm;
        int n = pts.Count;
        var pos = new List<float>(n * 2 * 3);
        for (int i = 0; i < n; i++)
        {
            pos.Add(pts[i].X); pos.Add(pts[i].Y); pos.Add(z0);
        }
        for (int i = 0; i < n; i++)
        {
            pos.Add(pts[i].X); pos.Add(pts[i].Y); pos.Add(z1);
        }

        var idx = new List<int>();
        // bottom (CW looking from +Z → flip for outward)
        for (int i = 1; i < n - 1; i++)
        {
            idx.Add(0); idx.Add(i + 1); idx.Add(i);
        }
        // top
        for (int i = 1; i < n - 1; i++)
        {
            idx.Add(n); idx.Add(n + i); idx.Add(n + i + 1);
        }
        // sides
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            int b0 = i, b1 = j, t0 = n + i, t1 = n + j;
            idx.Add(b0); idx.Add(b1); idx.Add(t1);
            idx.Add(b0); idx.Add(t1); idx.Add(t0);
        }

        return (true, "", new MeshData { Positions = pos.ToArray(), Indices = idx.ToArray() });
    }

    public static bool IsClosedPolyline(IReadOnlyList<(float X, float Y)> points, float tol = 1.5f)
    {
        if (points == null || points.Count < 3) return false;
        var a = points[0];
        var b = points[^1];
        float dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy) <= tol || points.Count >= 3 && NearlySame(a, b, tol);
    }

    private static List<(float X, float Y)> NormalizeClosed(IReadOnlyList<(float X, float Y)> points)
    {
        var list = new List<(float X, float Y)>(points);
        if (list.Count >= 2 && NearlySame(list[0], list[^1], 1.5f))
            list.RemoveAt(list.Count - 1);
        // drop near-duplicates
        for (int i = list.Count - 1; i > 0; i--)
        {
            if (NearlySame(list[i], list[i - 1], 0.05f))
                list.RemoveAt(i);
        }
        return list;
    }

    private static bool NearlySame((float X, float Y) a, (float X, float Y) b, float tol)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y;
        return dx * dx + dy * dy <= tol * tol;
    }

    public static MeshData MakeBox(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
    {
        // 8 corners
        var p = new float[]
        {
            minX, minY, minZ,  maxX, minY, minZ,  maxX, maxY, minZ,  minX, maxY, minZ,
            minX, minY, maxZ,  maxX, minY, maxZ,  maxX, maxY, maxZ,  minX, maxY, maxZ
        };
        var i = new int[]
        {
            0,2,1, 0,3,2, // bottom
            4,5,6, 4,6,7, // top
            0,1,5, 0,5,4, // -Y
            1,2,6, 1,6,5, // +X
            2,3,7, 2,7,6, // +Y
            3,0,4, 3,4,7  // -X
        };
        return new MeshData { Positions = p, Indices = i };
    }

    public static MeshData MakeCylinder(float cx, float cy, float radius, float height, int segments = 32)
    {
        var (ok, _, mesh) = ExtrudeCircle(cx, cy, radius, height, segments);
        return mesh ?? MakeBox(cx - radius, cy - radius, 0, cx + radius, cy + radius, height);
    }
}
