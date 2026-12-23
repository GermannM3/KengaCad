using System;
using System.Collections.Generic;
using KengaCAD;

namespace KengaCAD.Core;

/// <summary>
/// Послойные срезы треугольной mesh-модели: пересечение плоскостью Z = const.
/// База для 3D-обработки по модели (CAM по слоям, аддитивное производство,
/// контроль сечений). Реализовано честно: пересечение рёбер треугольников
/// с плоскостью + сборка отрезков в замкнутые контуры.
/// </summary>
public static class MeshSlicer
{
    /// <summary>Отрезок среза в плоскости (X, Y), мм.</summary>
    public readonly record struct SliceSegment(Point2D Start, Point2D End);

    /// <summary>Контур среза: последовательность точек в плоскости.</summary>
    public sealed class SliceContour
    {
        /// <summary>Точки контура (без дубля замыкающей точки).</summary>
        public List<Point2D> Points { get; } = new();

        /// <summary>Замкнут ли контур (начало == конец).</summary>
        public bool IsClosed { get; set; }

        /// <summary>Периметр контура, мм.</summary>
        public double LengthMm
        {
            get
            {
                double len = 0;
                for (int i = 0; i + 1 < Points.Count; i++)
                    len += Points[i].DistanceTo(Points[i + 1]);
                if (IsClosed && Points.Count > 1)
                    len += Points[^1].DistanceTo(Points[0]);
                return len;
            }
        }

        public override string ToString() =>
            $"Контур: {Points.Count} точек, {(IsClosed ? "замкнут" : "открыт")}, периметр {LengthMm:F1} мм";
    }

    /// <summary>Слой среза: высота Z и контуры на ней.</summary>
    public sealed class LayerSlices
    {
        public double Z { get; init; }
        public List<SliceContour> Contours { get; init; } = new();
    }

    /// <summary>
    /// Пересечь mesh плоскостью Z = z. Возвращает отрезки пересечения
    /// (по одному на каждый треугольник, пересекающий плоскость).
    /// </summary>
    /// <param name="mesh">Треугольная модель.</param>
    /// <param name="z">Высота среза, мм.</param>
    /// <param name="tol">Допуск совпадения вершин, мм.</param>
    public static List<SliceSegment> Slice(MeshData mesh, double z, double tol = 1e-6)
    {
        var segments = new List<SliceSegment>();
        if (mesh == null || mesh.Positions.Length == 0) return segments;

        var pos = mesh.Positions;
        var idx = mesh.Indices;

        for (int t = 0; t + 2 < idx.Length; t += 3)
        {
            int i0 = idx[t], i1 = idx[t + 1], i2 = idx[t + 2];

            // Собираем уникальные точки пересечения рёбер с плоскостью
            var pts = new List<Point2D>();
            CollectEdgeIntersections(pos, i0, i1, z, tol, pts);
            CollectEdgeIntersections(pos, i1, i2, z, tol, pts);
            CollectEdgeIntersections(pos, i2, i0, z, tol, pts);

            if (pts.Count == 2)
            {
                segments.Add(new SliceSegment(pts[0], pts[1]));
            }
            else if (pts.Count == 3)
            {
                // Треугольник лежит в плоскости среза: три отрезка
                segments.Add(new SliceSegment(pts[0], pts[1]));
                segments.Add(new SliceSegment(pts[1], pts[2]));
                segments.Add(new SliceSegment(pts[2], pts[0]));
            }
        }

        return segments;
    }

    /// <summary>Собрать отрезки среза в контуры (замкнутые полилинии).</summary>
    public static List<SliceContour> SliceContours(MeshData mesh, double z, double tol = 1e-6)
    {
        var segments = Slice(mesh, z, tol);
        var contours = new List<SliceContour>();
        var unused = new List<SliceSegment>(segments);

        while (unused.Count > 0)
        {
            var first = unused[0];
            unused.RemoveAt(0);

            var contour = new SliceContour();
            contour.Points.Add(first.Start);
            contour.Points.Add(first.End);

            while (true)
            {
                var tail = contour.Points[^1];

                // Замыкание: текущий конец совпал с началом контура
                if (contour.Points.Count > 2 && tail.DistanceTo(contour.Points[0]) <= tol)
                {
                    contour.IsClosed = true;
                    contour.Points.RemoveAt(contour.Points.Count - 1); // дубль начальной точки
                    break;
                }

                // Продолжение вперёд: отрезок, начинающийся в tail
                int idx = unused.FindIndex(s => s.Start.DistanceTo(tail) <= tol);
                if (idx >= 0)
                {
                    contour.Points.Add(unused[idx].End);
                    unused.RemoveAt(idx);
                    continue;
                }

                // Продолжение назад: отрезок, заканчивающийся в tail
                idx = unused.FindIndex(s => s.End.DistanceTo(tail) <= tol);
                if (idx >= 0)
                {
                    contour.Points.Add(unused[idx].Start);
                    unused.RemoveAt(idx);
                    continue;
                }

                // Тупик: контур не замкнут (обрыв) — фиксируем как есть
                break;
            }

            contours.Add(contour);
        }

        return contours;
    }

    /// <summary>
    /// Послойные срезы модели: слои от zStart до zEnd с шагом step.
    /// Слои с пустым срезом (вне модели) пропускаются.
    /// </summary>
    public static List<LayerSlices> LayerContours(MeshData mesh, double zStart, double zEnd, double step, double tol = 1e-6)
    {
        var layers = new List<LayerSlices>();
        if (mesh == null || step <= 0) return layers;

        for (double z = zStart; z <= zEnd + tol; z += step)
        {
            var contours = SliceContours(mesh, z, tol);
            if (contours.Count > 0)
            {
                layers.Add(new LayerSlices { Z = z, Contours = contours });
            }
        }

        return layers;
    }

    /// <summary>
    /// Собрать точки пересечения ребра (a, b) с плоскостью Z = z.
    /// Ребро, лежащее в плоскости, даёт обе свои вершины.
    /// </summary>
    private static void CollectEdgeIntersections(float[] pos, int a, int b, double z, double tol, List<Point2D> pts)
    {
        double za = pos[a * 3 + 2], zb = pos[b * 3 + 2];
        bool aIn = Math.Abs(za - z) <= tol;
        bool bIn = Math.Abs(zb - z) <= tol;

        if (aIn && bIn)
        {
            AddUnique(pts, new Point2D(pos[a * 3], pos[a * 3 + 1]), tol);
            AddUnique(pts, new Point2D(pos[b * 3], pos[b * 3 + 1]), tol);
            return;
        }
        if (aIn)
        {
            AddUnique(pts, new Point2D(pos[a * 3], pos[a * 3 + 1]), tol);
            return;
        }
        if (bIn)
        {
            AddUnique(pts, new Point2D(pos[b * 3], pos[b * 3 + 1]), tol);
            return;
        }

        // Ребро пересекает плоскость: оба конца с разных сторон
        if ((za - z) * (zb - z) > 0) return;

        double t = (z - za) / (zb - za);
        double x = pos[a * 3] + (pos[b * 3] - pos[a * 3]) * t;
        double y = pos[a * 3 + 1] + (pos[b * 3 + 1] - pos[a * 3 + 1]) * t;
        AddUnique(pts, new Point2D(x, y), tol);
    }

    private static void AddUnique(List<Point2D> pts, Point2D p, double tol)
    {
        foreach (var q in pts)
            if (q.DistanceTo(p) <= tol) return;
        pts.Add(p);
    }
}