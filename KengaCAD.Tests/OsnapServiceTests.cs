using System;
using System.Collections.Generic;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests
{
    /// <summary>Линия из одного отрезка.</summary>
    internal sealed class LineGeom : ISnapGeometry
    {
        public bool IsVisible { get; set; } = true;
        private readonly List<Segment2D> _segments = new();
        public IReadOnlyList<Segment2D> Segments => _segments;
        public IReadOnlyList<Arc2D> Arcs { get; } = Array.Empty<Arc2D>();
        public IReadOnlyList<Circle2D> Circles { get; } = Array.Empty<Circle2D>();
        public Point2D? Center => null;

        public LineGeom(Point2D a, Point2D b) => _segments.Add(new Segment2D(a, b));
    }

    /// <summary>Полилиния.</summary>
    internal sealed class PolylineGeom : ISnapGeometry
    {
        public bool IsVisible { get; set; } = true;
        private readonly List<Segment2D> _segments = new();
        public IReadOnlyList<Segment2D> Segments => _segments;
        public IReadOnlyList<Arc2D> Arcs { get; } = Array.Empty<Arc2D>();
        public IReadOnlyList<Circle2D> Circles { get; } = Array.Empty<Circle2D>();
        public Point2D? Center => null;

        public PolylineGeom(params Point2D[] points)
        {
            for (int i = 0; i + 1 < points.Length; i++)
                _segments.Add(new Segment2D(points[i], points[i + 1]));
        }
    }

    /// <summary>Окружность.</summary>
    internal sealed class CircleGeom : ISnapGeometry
    {
        public bool IsVisible { get; set; } = true;
        public IReadOnlyList<Segment2D> Segments { get; } = Array.Empty<Segment2D>();
        public IReadOnlyList<Arc2D> Arcs { get; } = Array.Empty<Arc2D>();
        public IReadOnlyList<Circle2D> Circles { get; }
        public Point2D? Center => Circles.Count > 0 ? Circles[0].Center : null;

        public CircleGeom(Point2D center, double radius) =>
            Circles = new List<Circle2D> { new Circle2D(center, radius) };
    }

    public class OsnapServiceTests
    {
        [Fact]
        public void EndpointSnapFindsLineEnd()
        {
            var line = new LineGeom(new Point2D(0, 0), new Point2D(100, 0));
            var target = new Point2D(101, 3);
            var result = OsnapService.Resolve(target, new ISnapGeometry[] { line }, OsnapOptions.Default());

            Assert.NotNull(result);
            Assert.Equal(OsnapKind.Endpoint, result!.Kind);
            Assert.Equal(100.0, result.Point.X, 6);
            Assert.Equal(0.0, result.Point.Y, 6);
        }

        [Fact]
        public void MidpointSnapFindsSegmentMiddle()
        {
            var line = new LineGeom(new Point2D(0, 0), new Point2D(100, 0));
            var target = new Point2D(51, 2);
            // только Midpoint, иначе Nearest (точка на самой линии) всегда ближе
            var result = OsnapService.Resolve(target, new ISnapGeometry[] { line },
                OsnapOptions.For(OsnapKind.Midpoint));

            Assert.NotNull(result);
            Assert.Equal(OsnapKind.Midpoint, result!.Kind);
            Assert.Equal(50.0, result.Point.X, 6);
        }

        [Fact]
        public void CenterSnapFindsCircleCenter()
        {
            var circle = new CircleGeom(new Point2D(100, 100), 50);
            var target = new Point2D(103, 102);
            var result = OsnapService.Resolve(target, new ISnapGeometry[] { circle }, OsnapOptions.Default());

            Assert.NotNull(result);
            Assert.Equal(OsnapKind.Center, result!.Kind);
            Assert.Equal(100.0, result.Point.X, 6);
            Assert.Equal(100.0, result.Point.Y, 6);
        }

        [Fact]
        public void IntersectionSnapFindsCrossing()
        {
            var a = new LineGeom(new Point2D(0, 0), new Point2D(100, 100));
            var b = new LineGeom(new Point2D(0, 100), new Point2D(100, 0));
            var target = new Point2D(51, 48);
            var result = OsnapService.Resolve(target, new ISnapGeometry[] { a, b },
                OsnapOptions.For(OsnapKind.Intersection));

            Assert.NotNull(result);
            Assert.Equal(OsnapKind.Intersection, result!.Kind);
            Assert.Equal(50.0, result.Point.X, 3);
            Assert.Equal(50.0, result.Point.Y, 3);
        }

        [Fact]
        public void QuadrantSnapFindsTopOfCircle()
        {
            var circle = new CircleGeom(new Point2D(0, 0), 100);
            var target = new Point2D(2, 102);
            var result = OsnapService.Resolve(target, new ISnapGeometry[] { circle },
                OsnapOptions.For(OsnapKind.Quadrant));

            Assert.NotNull(result);
            Assert.Equal(OsnapKind.Quadrant, result!.Kind);
            Assert.Equal(0.0, result.Point.X, 3);
            Assert.Equal(100.0, result.Point.Y, 3);
        }

        [Fact]
        public void NearestSnapFallsBackToNearestPoint()
        {
            var line = new LineGeom(new Point2D(0, 0), new Point2D(100, 0));
            var target = new Point2D(30, 7);
            // отключаем всё, кроме Nearest, чтобы не было Endpoint/Midpoint-кандидатов
            var result = OsnapService.Resolve(target, new ISnapGeometry[] { line },
                OsnapOptions.For(OsnapKind.Nearest));

            Assert.NotNull(result);
            Assert.Equal(OsnapKind.Nearest, result!.Kind);
            Assert.Equal(30.0, result.Point.X, 6);
            Assert.Equal(0.0, result.Point.Y, 6);
        }

        [Fact]
        public void PerpendicularSnapProjectsOntoSegment()
        {
            var line = new LineGeom(new Point2D(0, 0), new Point2D(100, 0));
            var target = new Point2D(40, 10);
            var result = OsnapService.Resolve(target, new ISnapGeometry[] { line },
                OsnapOptions.For(OsnapKind.Perpendicular));

            Assert.NotNull(result);
            Assert.Equal(OsnapKind.Perpendicular, result!.Kind);
            Assert.Equal(40.0, result.Point.X, 6);
            Assert.Equal(0.0, result.Point.Y, 6);
        }

        [Fact]
        public void TangentSnapFindsTouchPointOnCircle()
        {
            var circle = new CircleGeom(new Point2D(0, 0), 100);
            var target = new Point2D(120, 0);
            // допуск захвата больше расстояния до точки касания (~66 мм)
            var options = new OsnapOptions
            {
                Enabled = new HashSet<OsnapKind> { OsnapKind.Tangent },
                ToleranceMm = 100
            };
            var result = OsnapService.Resolve(target, new ISnapGeometry[] { circle }, options);

            Assert.NotNull(result);
            Assert.Equal(OsnapKind.Tangent, result!.Kind);
            // расстояние от точки касания до target должно быть по касательной
            Assert.Equal(Math.Sqrt(120 * 120 - 100 * 100), result.Distance, 3);
            var expected = OsnapService.TangentPoints(target, circle.Circles[0]);
            Assert.Contains(expected, p => p.DistanceTo(result.Point) < 1e-6);
        }

        [Fact]
        public void ToleranceIsRespected()
        {
            var line = new LineGeom(new Point2D(0, 0), new Point2D(100, 0));
            var far = new Point2D(100, 100);
            var result = OsnapService.Resolve(far, new ISnapGeometry[] { line },
                OsnapOptions.For(OsnapKind.Endpoint));
            Assert.Null(result);
        }

        [Fact]
        public void InvisibleEntitiesAreIgnored()
        {
            var line = new LineGeom(new Point2D(0, 0), new Point2D(100, 0)) { IsVisible = false };
            var result = OsnapService.Resolve(new Point2D(101, 1), new ISnapGeometry[] { line },
                OsnapOptions.Default());
            Assert.Null(result);
        }

        [Fact]
        public void EndpointWinsOverNearestAtSameDistance()
        {
            var line = new LineGeom(new Point2D(0, 0), new Point2D(100, 0));
            // точка над концом: дистанция до Endpoint и Nearest одинаковая
            var target = new Point2D(100, 1);
            var result = OsnapService.Resolve(target, new ISnapGeometry[] { line },
                OsnapOptions.For(OsnapKind.Endpoint, OsnapKind.Nearest));

            Assert.NotNull(result);
            Assert.Equal(OsnapKind.Endpoint, result!.Kind);
            Assert.Equal(100.0, result.Point.X, 6);
        }

        [Fact]
        public void EmptyInputReturnsNull()
        {
            Assert.Null(OsnapService.Resolve(new Point2D(0, 0), Array.Empty<ISnapGeometry>(), OsnapOptions.Default()));
        }

        [Fact]
        public void PolylineEndsAndMidpointsAreFound()
        {
            var poly = new PolylineGeom(
                new Point2D(0, 0), new Point2D(100, 0), new Point2D(100, 100));
            var ends = OsnapService.Resolve(new Point2D(100, 101), new ISnapGeometry[] { poly },
                OsnapOptions.For(OsnapKind.Endpoint));
            Assert.NotNull(ends);
            Assert.Equal(100.0, ends!.Point.X, 6);
            Assert.Equal(100.0, ends.Point.Y, 6);

            var mids = OsnapService.Resolve(new Point2D(50, 2), new ISnapGeometry[] { poly },
                OsnapOptions.For(OsnapKind.Midpoint));
            Assert.NotNull(mids);
            Assert.Equal(50.0, mids!.Point.X, 6);
        }

        [Fact]
        public void SelfIntersectionOfPolylineIsFound()
        {
            var poly = new PolylineGeom(
                new Point2D(0, 0), new Point2D(100, 100), new Point2D(100, 0), new Point2D(0, 100));
            var result = OsnapService.Resolve(new Point2D(51, 49), new ISnapGeometry[] { poly },
                OsnapOptions.For(OsnapKind.Intersection));
            Assert.NotNull(result);
            Assert.Equal(50.0, result!.Point.X, 3);
            Assert.Equal(50.0, result.Point.Y, 3);
        }
    }
}
