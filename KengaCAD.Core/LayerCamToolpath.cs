using System;
using System.Collections.Generic;
using System.Linq;
using KengaCAD;

namespace KengaCAD.Core;

/// <summary>
/// CAM-траектория по слоям 3D-модели: для каждого слоя среза <see cref="MeshSlicer"/>
/// фреза обходит контуры на глубине слоя: подвод на безопасной высоте → врезание →
/// обход контура с шагом → отвод. Инструмент ориентирован вниз (Rx=180°, Ry=Rz=0).
///
/// Честно: черновая траектория по слоям — коррекция на радиус фрезы есть
/// (`toolRadiusMm` → `ContourOffset`), направление обхода (попутное/встречное)
/// есть (`climbCut`), но нет различения внешних/внутренних контуров
/// (смещение всегда в пустоту: внешний — наружу, отверстие — внутрь).
/// </summary>
public static class LayerCamToolpath
{
    /// <summary>Безопасная высота над слоем по умолчанию, мм.</summary>
    public const double DefaultSafeZMm = 10.0;

    /// <summary>Шаг дискретизации контура по умолчанию, мм.</summary>
    public const double DefaultStepMm = 2.0;

    /// <summary>
    /// Построить траекторию фрезы по слоям среза модели.
    /// </summary>
    /// <param name="mesh">Треугольная модель.</param>
    /// <param name="zStart">Начальная высота слоёв, мм.</param>
    /// <param name="zEnd">Конечная высота слоёв, мм.</param>
    /// <param name="stepZ">Шаг по Z между слоями, мм.</param>
    /// <param name="contourStepMm">Шаг точек по контуру, мм.</param>
    /// <param name="safeZMm">Безопасная высота над слоем, мм.</param>
    /// <param name="toolRadiusMm">Радиус фрезы, мм. При &gt; 0 контур смещается
    /// наружу на радиус (<see cref="ContourOffset"/>): траектория центра фрезы
    /// идёт снаружи контура, чтобы фреза резала по контуру.</param>
    /// <param name="climbCut">Направление обхода. true — попутное (climb):
    /// внешний контур обходится по часовой стрелке, отверстие — против;
    /// false — встречное (conventional), наоборот. Для фрезы, вращающейся по
    /// часовой стрелке, попутное — подача совпадает с направлением резания.</param>
    public static List<TrajectoryPoint> Build(
        MeshData mesh,
        double zStart,
        double zEnd,
        double stepZ,
        double contourStepMm = DefaultStepMm,
        double safeZMm = DefaultSafeZMm,
        double toolRadiusMm = 0,
        bool climbCut = false)
    {
        var result = new List<TrajectoryPoint>();
        if (mesh == null || stepZ <= 0) return result;
        if (contourStepMm <= 0) contourStepMm = DefaultStepMm;
        if (safeZMm < 0) safeZMm = DefaultSafeZMm;
        if (toolRadiusMm < 0) toolRadiusMm = 0;

        var layers = MeshSlicer.LayerContours(mesh, zStart, zEnd, stepZ);
        foreach (var layer in layers)
        {
            // Вложенность контуров внутри слоя (even-odd rule): чётное число
            // вложений — внешний контур (граница детали), нечётное — отверстие.
            // Смещение всегда в пустоту: внешний — наружу, отверстие — внутрь.
            var contours = layer.Contours;
            foreach (var contour in contours)
            {
                if (contour.Points.Count < 2) continue;
                bool outward = toolRadiusMm <= 1e-12 || IsOuterContour(contours, contour);
                AppendContour(result, contour, layer.Z, contourStepMm, safeZMm,
                    toolRadiusMm, outward, climbCut);
            }
        }

        return result;
    }

    /// <summary>
    /// Внешний ли контур (чётное число вложений других контуров слоя).
    /// Точка-представитель — первая точка контура; вложенность считается
    /// ray-casting'ом (point-in-polygon).
    /// </summary>
    public static bool IsOuterContour(List<MeshSlicer.SliceContour> contours, MeshSlicer.SliceContour contour)
    {
        var probe = contour.Points[0];
        int containing = 0;
        foreach (var other in contours)
        {
            if (ReferenceEquals(other, contour)) continue;
            if (other.Points.Count < 3) continue;
            if (PointInContour(probe, other.Points)) containing++;
        }
        return containing % 2 == 0;
    }

    /// <summary>Point-in-polygon (ray casting): точка внутри замкнутого контура.</summary>
    public static bool PointInContour(Point2D p, List<Point2D> contour)
    {
        bool inside = false;
        int n = contour.Count;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var pi = contour[i];
            var pj = contour[j];
            // Пересечение горизонтального луча из p с ребром pi→pj
            if ((pi.Y > p.Y) != (pj.Y > p.Y) &&
                p.X < (pj.X - pi.X) * (p.Y - pi.Y) / (pj.Y - pi.Y) + pi.X)
                inside = !inside;
        }
        return inside;
    }

    /// <summary>Один контур: (коррекция на радиус в пустоту) → подвод → врезание → обход → отвод.</summary>
    private static void AppendContour(
        List<TrajectoryPoint> pts,
        MeshSlicer.SliceContour contour,
        double z,
        double stepMm,
        double safeZMm,
        double toolRadiusMm,
        bool outward,
        bool climbCut)
    {
        // Ориентация фрезы: сверху вниз (Z инструмента = -Z мира).
        const double rx = 180.0, ry = 0.0, rz = 0.0;

        var c = contour.Points;

        // Направление обхода: попутное (climb) — внешний контур по часовой,
        // отверстие против часовой; встречное — наоборот. Разворот списка
        // точек меняет направление обхода. Знак площади считается по
        // исходным точкам до разворота: ContourOffset внутри сам определяет
        // «наружу» по знаку площади, поэтому радиус не инвертируется.
        double signedArea = ContourOffset.SignedAreaMm2(
            c.Select(p => TrajectoryPoint.FromXyz(p.X, p.Y, z)).ToList());
        bool clockwise = signedArea < 0;
        bool targetClockwise = outward ? climbCut : !climbCut;
        bool reversed = clockwise != targetClockwise;
        if (reversed) c = Enumerable.Reverse(c).ToList();

        if (toolRadiusMm > 1e-12)
        {
            // Коррекция на радиус в пустоту: внешний контур — наружу (+R),
            // отверстие — внутрь (−R). ContourOffset определяет «наружу»
            // по знаку площади, поэтому для отверстия берём отрицательный радиус.
            var flat = new List<TrajectoryPoint>(c.Count);
            foreach (var p in c) flat.Add(TrajectoryPoint.FromXyz(p.X, p.Y, z));
            double radius = outward ? toolRadiusMm : -toolRadiusMm;
            var shifted = ContourOffset.Offset(flat, radius, contour.IsClosed);
            c = shifted.Select(t => new Point2D(t.X, t.Y)).ToList();
        }

        var first = c[0];

        // Подвод на безопасной высоте над первой точкой контура.
        pts.Add(TrajectoryPoint.FromXyz(first.X, first.Y, z + safeZMm, rx, ry, rz));
        // Врезание на глубину слоя.
        pts.Add(TrajectoryPoint.FromXyz(first.X, first.Y, z, rx, ry, rz));

        // Обход контура: сегменты с шагом stepMm. Первая точка сегмента уже есть
        // (врезание или конец предыдущего сегмента), поэтому skipFirst для всех.
        int count = c.Count;
        int segCount = contour.IsClosed ? count : count - 1;
        for (int s = 0; s < segCount; s++)
        {
            var a = c[s];
            var b = c[(s + 1) % count];
            AppendSegment(pts, a, b, z, stepMm, rx, ry, rz);
        }

        // Отвод на безопасную высоту от последней точки обхода.
        var last = contour.IsClosed ? c[0] : c[^1];
        pts.Add(TrajectoryPoint.FromXyz(last.X, last.Y, z + safeZMm, rx, ry, rz));
    }

    /// <summary>Точки сегмента a→b с шагом stepMm (без первой точки — она уже добавлена).</summary>
    private static void AppendSegment(
        List<TrajectoryPoint> pts,
        Point2D a,
        Point2D b,
        double z,
        double stepMm,
        double rx,
        double ry,
        double rz)
    {
        double len = a.DistanceTo(b);
        if (len < 1e-9) return;

        int n = Math.Max(1, (int)Math.Ceiling(len / stepMm));
        for (int i = 1; i <= n; i++)
        {
            double t = (double)i / n;
            double x = a.X + (b.X - a.X) * t;
            double y = a.Y + (b.Y - a.Y) * t;
            pts.Add(TrajectoryPoint.FromXyz(x, y, z, rx, ry, rz));
        }
    }
}