using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Core;

/// <summary>
/// Полигональный B-Rep: топологическое представление (вершины, рёбра, грани)
/// поверх треугольного <see cref="MeshData"/>. Это B-Rep в полигональном виде —
/// без solid-ядра OCCT (офлайн-платформа, нативных бинарников нет).
/// </summary>
public sealed class PolygonalBrep
{
    /// <summary>Вершины (уникальные, дедуплицированные с допуском).</summary>
    public IReadOnlyList<Point3> Vertices { get; private set; } = Array.Empty<Point3>();

    /// <summary>Уникальные рёбра: пары индексов вершин (i &lt; j).</summary>
    public IReadOnlyList<(int A, int B)> Edges { get; private set; } = Array.Empty<(int, int)>();

    /// <summary>Грани (треугольники): тройки индексов вершин.</summary>
    public IReadOnlyList<(int A, int B, int C)> Faces { get; private set; } = Array.Empty<(int, int, int)>();

    /// <summary>Построить B-Rep из MeshData (дедупликация вершин с допуском).</summary>
    public static PolygonalBrep FromMesh(MeshData mesh, double tol = 1e-6)
    {
        if (mesh == null) throw new ArgumentNullException(nameof(mesh));

        var vertices = new List<Point3>();
        var faces = new List<(int, int, int)>();
        var edgeSet = new HashSet<(int, int)>();
        var edges = new List<(int, int)>();

        // Сопоставление позиции → индекс вершины (дедупликация)
        var map = new Dictionary<long, int>();
        int VertexIndex(Point3 p)
        {
            long key = Quantize(p, tol);
            if (map.TryGetValue(key, out int idx)) return idx;
            idx = vertices.Count;
            vertices.Add(p);
            map[key] = idx;
            return idx;
        }

        var pos = mesh.Positions;
        for (int i = 0; i + 2 < pos.Length; i += 3)
            VertexIndex(new Point3(pos[i], pos[i + 1], pos[i + 2]));

        // Грани из индексов: индексы маппятся через VertexIndex (дедупликация)
        for (int i = 0; i + 2 < mesh.Indices.Length; i += 3)
        {
            int ia = mesh.Indices[i], ib = mesh.Indices[i + 1], ic = mesh.Indices[i + 2];
            int vcount = pos.Length / 3;
            if (ia < 0 || ib < 0 || ic < 0 || ia >= vcount || ib >= vcount || ic >= vcount)
                continue; // некорректный индекс — пропускаем
            int a = VertexIndex(new Point3(pos[ia * 3], pos[ia * 3 + 1], pos[ia * 3 + 2]));
            int b = VertexIndex(new Point3(pos[ib * 3], pos[ib * 3 + 1], pos[ib * 3 + 2]));
            int c = VertexIndex(new Point3(pos[ic * 3], pos[ic * 3 + 1], pos[ic * 3 + 2]));
            faces.Add((a, b, c));
            AddEdge(edgeSet, edges, a, b);
            AddEdge(edgeSet, edges, b, c);
            AddEdge(edgeSet, edges, c, a);
        }

        return new PolygonalBrep { Vertices = vertices, Edges = edges, Faces = faces };
    }

    private static void AddEdge(HashSet<(int, int)> set, List<(int, int)> edges, int a, int b)
    {
        if (a == b) return; // вырожденное ребро
        var key = a < b ? (a, b) : (b, a);
        if (set.Add(key)) edges.Add(key);
    }

    /// <summary>Квантование позиции до ключа (дедупликация вершин).</summary>
    private static long Quantize(Point3 p, double tol)
    {
        // Ключ из округлённых координат; tol задаёт шаг сетки
        double inv = 1.0 / Math.Max(tol, 1e-9);
        long x = (long)Math.Round(p.X * inv);
        long y = (long)Math.Round(p.Y * inv);
        long z = (long)Math.Round(p.Z * inv);
        // Смешение координат в один ключ (хеш-коллизии допустимы: вершины
        // с одинаковым ключом и разные позиции не сливаются, т.к. позиция
        // хранится в Vertices; коллизия ключей может привести к слиянию
        // вершин, но для разумных допусков (1e-6) практически исключена)
        return x * 73856093 ^ y * 19349663 ^ z * 83492791;
    }

    /// <summary>Каждое ребро инцидентно ровно 2 граням → mesh замкнут.</summary>
    public bool IsClosed()
    {
        var edgeFaceCount = CountEdgeFaceIncidence();
        return edgeFaceCount.Values.All(c => c == 2);
    }

    /// <summary>Manifold: каждое ребро инцидентно ≤ 2 граням, грань — треугольник.</summary>
    public bool IsManifold()
    {
        var edgeFaceCount = CountEdgeFaceIncidence();
        return edgeFaceCount.Values.All(c => c <= 2);
    }

    private Dictionary<(int, int), int> CountEdgeFaceIncidence()
    {
        var count = new Dictionary<(int, int), int>();
        foreach (var (a, b, c) in Faces)
        {
            IncEdge(count, a, b);
            IncEdge(count, b, c);
            IncEdge(count, c, a);
        }
        return count;
    }

    private static void IncEdge(Dictionary<(int, int), int> dict, int a, int b)
    {
        if (a == b) return;
        var key = a < b ? (a, b) : (b, a);
        dict[key] = dict.TryGetValue(key, out int v) ? v + 1 : 1;
    }

    /// <summary>Знаковый объём (мм³): (1/6)·Σ (a×b)·c по треугольникам.
    /// Для замкнутого меша с внешними нормалями — положительный.</summary>
    public double SignedVolume()
    {
        double vol = 0;
        foreach (var (ai, bi, ci) in Faces)
        {
            var a = Vertices[ai];
            var b = Vertices[bi];
            var c = Vertices[ci];
            var av = a.ToVector();
            var bv = b.ToVector();
            var cv = c.ToVector();
            var cross = Vector3.Cross(av, bv);
            vol += cross.Dot(cv) / 6.0;
        }
        return vol;
    }

    /// <summary>Объём (мм³), модуль знакового.</summary>
    public double Volume() => Math.Abs(SignedVolume());

    /// <summary>Площадь поверхности (мм²): сумма площадей треугольников.</summary>
    public double SurfaceArea()
    {
        double area = 0;
        foreach (var (ai, bi, ci) in Faces)
        {
            var a = Vertices[ai].ToVector();
            var b = Vertices[bi].ToVector();
            var c = Vertices[ci].ToVector();
            // Площадь треугольника = 0.5·|AB × AC|
            var ab = new Vector3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            var ac = new Vector3(c.X - a.X, c.Y - a.Y, c.Z - a.Z);
            area += Vector3.Cross(ab, ac).Length * 0.5;
        }
        return area;
    }

    /// <summary>Слияние двух B-Rep (объединение топологий, без boolean-операций).
    /// Индексы второй модели смещаются на число вершин первой.</summary>
    public static PolygonalBrep Merge(PolygonalBrep a, PolygonalBrep b)
    {
        if (a == null) throw new ArgumentNullException(nameof(a));
        if (b == null) throw new ArgumentNullException(nameof(b));

        int offset = a.Vertices.Count;
        var vertices = a.Vertices.Concat(b.Vertices).ToList();
        var faces = a.Faces
            .Concat(b.Faces.Select(f => (f.A + offset, f.B + offset, f.C + offset)))
            .ToList();

        var edgeSet = new HashSet<(int, int)>();
        var edges = new List<(int, int)>();
        foreach (var (x, y, z) in faces)
        {
            AddEdge(edgeSet, edges, x, y);
            AddEdge(edgeSet, edges, y, z);
            AddEdge(edgeSet, edges, z, x);
        }

        return new PolygonalBrep { Vertices = vertices, Edges = edges, Faces = faces };
    }
}