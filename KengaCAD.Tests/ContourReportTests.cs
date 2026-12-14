using System;
using System.Collections.Generic;

namespace KengaCAD.Tests;

/// <summary>
/// Отчёт по контуру: то, что видно на чертеже и должно называться до записи флешки —
/// самопересечения, разрывы между примитивами, нулевые отрезки, габарит и площадь.
/// Проверяется геометрия в координатах чертежа, без привязки к миру робота.
/// </summary>
public class ContourReportTests
{
    private static TrajectoryPoint P(double x, double y, double z = 0)
        => TrajectoryPoint.FromXyz(x, y, z, 0, 0, 0);

    private static List<TrajectoryPoint> Cc() => new()
    {
        P(0, 0), P(100, 0), P(100, 50), P(0, 50), P(0, 0)
    };

    /// <summary>Замкнутая ломаная, пересекающая сама себя в центре: фигура «бабочка».</summary>
    private static List<TrajectoryPoint> Bowtie() => new()
    {
        P(0, 0), P(100, 100), P(100, 0), P(0, 100), P(0, 0)
    };

    [Fact]
    public void NullAndEmptyAreSafe()
    {
        var nullReport = ContourReport.Build(null);
        Assert.Contains("пуст", nullReport.Summary);
        Assert.NotEmpty(nullReport.Warnings);

        var emptyReport = ContourReport.Build(new List<TrajectoryPoint>());
        Assert.Equal(0, emptyReport.PointCount);
        Assert.Contains("пуст", emptyReport.Summary);
    }

    [Fact]
    public void SinglePointIsDegenerateButDoesNotThrow()
    {
        var r = ContourReport.Build(new List<TrajectoryPoint> { P(10, 20) });
        Assert.Equal(1, r.PointCount);
        Assert.Equal(0, r.SegmentCount);
        Assert.Equal(0, r.PerimeterMm, 9);
        Assert.False(r.Closed);
    }

    [Fact]
    public void ClosedRectangleReportsPerimeterAreaAndSize()
    {
        var r = ContourReport.Build(Cc());

        Assert.True(r.Closed);
        Assert.Equal(4, r.SegmentCount);
        Assert.Equal(300, r.PerimeterMm, 6);          // 2·(100+50)
        Assert.Equal(5000, r.AreaMm2, 6);
        Assert.Equal(100, r.WidthMm, 6);
        Assert.Equal(50, r.HeightMm, 6);
        Assert.Equal(0, r.ZeroLengthSegments);
        Assert.Empty(r.SelfIntersections);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void AreaSignFollowsWindingDirection()
    {
        double ccw = ContourReport.Build(Cc()).SignedAreaMm2;
        var cw = new List<TrajectoryPoint> { P(0, 0), P(0, 50), P(100, 50), P(100, 0), P(0, 0) };
        double clockwise = ContourReport.Build(cw).SignedAreaMm2;

        Assert.True(ccw > 0, $"CCW должна давать плюс, получено {ccw}");
        Assert.True(clockwise < 0, $"CW должна давать минус, получено {clockwise}");
        Assert.Equal(ccw, -clockwise, 6);
    }

    [Fact]
    public void OpenContourHasNoAreaAndNoClosingSegment()
    {
        var open = new List<TrajectoryPoint> { P(0, 0), P(100, 0), P(100, 100), P(0, 100) };
        var r = ContourReport.Build(open);

        Assert.False(r.Closed);
        Assert.Equal(0, r.SignedAreaMm2, 9);
        // Три отрезка из четырёх точек: замыкающий не дорисовывается.
        Assert.Equal(3, r.SegmentCount);
        Assert.Equal(300, r.PerimeterMm, 6);

        var closed = ContourReport.Build(new List<TrajectoryPoint>
            { P(0, 0), P(100, 0), P(100, 100), P(0, 100), P(0, 0) });
        Assert.Equal(closed.SegmentCount, r.SegmentCount + 1);
    }

    [Fact]
    public void DiscretizedCirclePerimeterMatchesGeometry()
    {
        const double radius = 50;
        const double step = 1.0;
        int segments = (int)Math.Ceiling(2 * Math.PI * radius / step);

        var pts = new List<TrajectoryPoint>(segments + 1);
        for (int i = 0; i <= segments; i++)
        {
            double a = 2 * Math.PI * i / segments;
            pts.Add(P(radius * Math.Cos(a), radius * Math.Sin(a)));
        }

        var r = ContourReport.Build(pts);

        Assert.True(r.Closed);
        Assert.Equal(2 * Math.PI * radius, r.PerimeterMm, 1); // вписанный ломаный ≈ длине дуги
        Assert.Equal(0, r.ZeroLengthSegments);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void SelfIntersectingContourIsReportedWithLocation()
    {
        var r = ContourReport.Build(Bowtie());

        Assert.Single(r.SelfIntersections);
        var hit = r.SelfIntersections[0];
        // Диагонали (0,0)→(100,100) и (100,0)→(0,100) сходятся в центре.
        Assert.Equal(50, hit.X, 6);
        Assert.Equal(50, hit.Y, 6);
        Assert.Contains(r.Warnings, w => w.Contains("Самопересечени"));
    }

    [Fact]
    public void AdjacentSegmentsSharingAVertexAreNotCrossings()
    {
        // Ломаная «зигзаг»: соседние отрезки сходятся в вершинах — это не дефект.
        var zigzag = new List<TrajectoryPoint>
        {
            P(0, 0), P(50, 100), P(100, 0), P(150, 100), P(200, 0)
        };
        var r = ContourReport.Build(zigzag);

        Assert.Empty(r.SelfIntersections);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void FirstAndLastSegmentOfARingAreNotCountedAsCrossing()
    {
        // Кольцо замыкается в стартовой вершине: первый и последний отрезки сходятся там же
        // и по индексам далёкие. Без исключения кольцо давало бы «самопересечение» в нуле.
        var ring = new List<TrajectoryPoint>
        {
            P(0, 0), P(100, 0), P(100, 100), P(0, 100), P(0, 0)
        };
        Assert.Empty(ContourReport.Build(ring).SelfIntersections);
    }

    [Fact]
    public void PrimitiveGapsAreReportedAsWarnings()
    {
        // Обводка не сошлась: между линиями 200 мм. По длине отрезка это не видно —
        // отрезок сам по себе законный, дефект в стыке примитивов.
        var pts = new List<TrajectoryPoint> { P(0, 0), P(10, 0), P(210, 0), P(220, 0) };
        var gaps = new List<ContourGap> { new() { From = 0, To = 1, LengthMm = 200 } };
        var r = ContourReport.Build(pts, gaps);

        Assert.Single(r.Gaps);
        Assert.Equal(200, r.Gaps[0].LengthMm, 6);
        Assert.Contains(r.Warnings, w => w.Contains("Разрывов обводки"));
        Assert.Contains("200", string.Join(" ", r.Warnings));
    }

    [Fact]
    public void LongStraightLineIsNotAMistakenGap()
    {
        // Линия чертежа в 1000 мм — один законный отрезок при любом шаге. Раньше сравнение
        // его длины с шагом давало ложное «разрывы» на исправном контуре.
        var pts = new List<TrajectoryPoint> { P(0, 0), P(1000, 0), P(1000, 500) };
        var r = ContourReport.Build(pts);

        Assert.Equal(1000, r.MaxSegmentMm, 6);
        Assert.Empty(r.Gaps);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void DuplicateVertexIsReportedAsZeroLengthSegment()
    {
        // Совпадающие точки — типичный мусор после булева вычитания или ручной обводки.
        var pts = new List<TrajectoryPoint> { P(0, 0), P(10, 0), P(10, 0), P(20, 0) };
        var r = ContourReport.Build(pts);

        Assert.Equal(1, r.ZeroLengthSegments);
        Assert.Contains(r.Warnings, w => w.Contains("Нулевых отрезков"));
        // Вырожденный отрезок не входит в путь и не считается сегментом обхода.
        Assert.Equal(2, r.SegmentCount);
        Assert.Equal(20, r.PerimeterMm, 6);
    }

    [Fact]
    public void HugeContourSkipsSelfCheckSaysSoAndStaysFast()
    {
        // 5000+ сегментов — квадратичный поиск не запускаем, но и не делаем вид, что проверили.
        var pts = new List<TrajectoryPoint>(5003);
        for (int i = 0; i <= 5000; i++)
            pts.Add(P(i * 0.01, 0));   // отрезки по 0.01 мм: шаг дискретизации 1 мм не нарушен
        pts.Add(P(50, 50));            // «разрыв» в конце — на проверку самопересечений не влияет
        pts.Add(P(0, 0));              // замыкание кольца

        var r = ContourReport.Build(pts);

        Assert.False(r.SelfCheckPerformed);
        Assert.DoesNotContain(r.Warnings, w => w.Contains("Самопересечений контура:"));
        Assert.Contains(r.Warnings, w => w.Contains("не проверялись"));
    }

    [Fact]
    public void SummaryCarriesTheNumbersAnOperatorNeeds()
    {
        var r = ContourReport.Build(Cc());

        Assert.Contains("замкнут", r.Summary);
        Assert.Contains("5000", r.Summary);   // площадь
        Assert.Contains("100×50", r.Summary); // габарит
        Assert.Contains("300", r.Summary);    // путь
    }

    [Fact]
    public void CleanContourHasNoWarnings()
    {
        Assert.Empty(ContourReport.Build(Cc()).Warnings);
    }
}