using System;
using System.Collections.Generic;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests
{
    public class Geometry2DTests
    {
        [Fact]
        public void PointDistanceAndLerp()
        {
            var a = new Point2D(0, 0);
            var b = new Point2D(3, 4);
            Assert.Equal(5.0, a.DistanceTo(b), 6);
            var mid = a.Lerp(b, 0.5);
            Assert.Equal(1.5, mid.X, 6);
            Assert.Equal(2.0, mid.Y, 6);
        }

        [Fact]
        public void PointEqualityUsesTolerance()
        {
            var a = new Point2D(10, 10);
            var b = new Point2D(10 + 1e-8, 10);
            Assert.Equal(a, b);
            Assert.False(a == new Point2D(10.1, 10));
        }

        [Fact]
        public void PointRotateAroundCenter()
        {
            var p = new Point2D(10, 0);
            var c = new Point2D(0, 0);
            var r = p.Rotate(Math.PI / 2, c);
            Assert.Equal(0.0, r.X, 6);
            Assert.Equal(10.0, r.Y, 6);
        }

        [Fact]
        public void SegmentLengthMidpointDirection()
        {
            var s = new Segment2D(new Point2D(0, 0), new Point2D(10, 0));
            Assert.Equal(10.0, s.Length, 6);
            Assert.Equal(5.0, s.Midpoint.X, 6);
            Assert.Equal(1.0, s.Direction.X, 6);
            Assert.Equal(0.0, s.Direction.Y, 6);
        }

        [Fact]
        public void VectorProperties()
        {
            var v = new Vector2D(1, 1);
            Assert.Equal(Math.Sqrt(2), v.Length, 6);
            var n = v.Normalized();
            Assert.Equal(1.0, n.Length, 6);
            Assert.Equal(1.0, new Vector2D(1, 0).Cross(new Vector2D(0, 1)), 6);
            Assert.Equal(-1.0, new Vector2D(0, 1).Cross(new Vector2D(1, 0)), 6);
            Assert.Equal(45.0, new Vector2D(1, 1).AngleDeg(), 6);
        }

        [Fact]
        public void CirclePointAtDegrees()
        {
            var c = new Circle2D(new Point2D(0, 0), 10);
            var p = c.PointAtDeg(90);
            Assert.Equal(0.0, p.X, 6);
            Assert.Equal(10.0, p.Y, 6);
        }

        [Fact]
        public void ArcContainsAngleAndEndpoints()
        {
            var arc = new Arc2D(new Point2D(0, 0), 10, 0, 90);
            Assert.Equal(10.0, arc.StartPoint.X, 6);
            Assert.Equal(10.0, arc.EndPoint.Y, 6);
            Assert.True(arc.ContainsAngleDeg(45));
            Assert.False(arc.ContainsAngleDeg(200));
            Assert.Null(arc.PointOnArcDeg(200));
            Assert.NotNull(arc.PointOnArcDeg(90));
        }

        [Fact]
        public void BoundingBoxUnionAndContains()
        {
            var a = new BoundingBox2D(new Point2D(0, 0), new Point2D(10, 10));
            var b = new BoundingBox2D(new Point2D(20, 5), new Point2D(30, 15));
            var u = a.Union(b);
            Assert.Equal(30, u.Max.X);
            Assert.Equal(0, u.Min.X);
            Assert.True(u.Contains(new Point2D(25, 12)));
            Assert.False(u.Contains(new Point2D(100, 100)));
            Assert.True(a.Intersects(new BoundingBox2D(new Point2D(5, 5), new Point2D(15, 15))));
            Assert.False(a.Intersects(b));
        }

        [Fact]
        public void TransformApplyAndInverseRoundTrip()
        {
            var t = new Transform2D(new Point2D(5, 7), 90, 2);
            var p = new Point2D(1, 0);
            var q = t.Apply(p);
            var back = t.ApplyInverse(q);
            Assert.Equal(p.X, back.X, 6);
            Assert.Equal(p.Y, back.Y, 6);
        }

        [Fact]
        public void PointToSegmentClampsToEndpoints()
        {
            var s = new Segment2D(new Point2D(0, 0), new Point2D(10, 0));
            var inside = DistanceService.PointToSegment(new Point2D(5, 3), s);
            Assert.Equal(3.0, inside.Distance, 6);
            Assert.Equal(5.0, inside.Closest.X, 6);

            var outside = DistanceService.PointToSegment(new Point2D(-5, 0), s);
            Assert.Equal(5.0, outside.Distance, 6);
            Assert.Equal(0.0, outside.Closest.X, 6);
        }

        [Fact]
        public void PointToCircleAndArc()
        {
            var c = new Circle2D(new Point2D(0, 0), 10);
            var r = DistanceService.PointToCircle(new Point2D(12, 0), c);
            Assert.Equal(2.0, r.Distance, 6);
            Assert.Equal(10.0, r.Closest.X, 6);

            var arc = new Arc2D(new Point2D(0, 0), 10, 0, 90);
            var onArc = DistanceService.PointToArc(new Point2D(10, 10), arc);
            Assert.Equal(10.0 * Math.Sqrt(2) - 10.0, onArc.Distance, 4);
            Assert.Equal(10.0 / Math.Sqrt(2), onArc.Closest.X, 4);
            Assert.Equal(10.0 / Math.Sqrt(2), onArc.Closest.Y, 4);
        }

        [Fact]
        public void SegmentSegmentIntersection()
        {
            var a = new Segment2D(new Point2D(0, 0), new Point2D(10, 0));
            var b = new Segment2D(new Point2D(5, -5), new Point2D(5, 5));
            var p = IntersectionService.SegmentSegment(a, b);
            Assert.NotNull(p);
            Assert.Equal(5.0, p!.Value.X, 6);
            Assert.Equal(0.0, p.Value.Y, 6);

            var c = new Segment2D(new Point2D(0, 1), new Point2D(10, 1));
            Assert.Null(IntersectionService.SegmentSegment(a, c)); // параллельны
            var d = new Segment2D(new Point2D(20, -5), new Point2D(20, 5));
            Assert.Null(IntersectionService.SegmentSegment(a, d)); // вне отрезка
        }

        [Fact]
        public void LineLineIntersectionIgnoresSegmentBounds()
        {
            var a = new Segment2D(new Point2D(0, 0), new Point2D(1, 0));
            var b = new Segment2D(new Point2D(5, -5), new Point2D(5, 5));
            var p = IntersectionService.LineLine(a, b);
            Assert.NotNull(p);
            Assert.Equal(5.0, p!.Value.X, 6);
        }

        [Fact]
        public void SegmentCircleIntersections()
        {
            var c = new Circle2D(new Point2D(0, 0), 10);
            var s = new Segment2D(new Point2D(-20, 0), new Point2D(20, 0));
            var pts = IntersectionService.SegmentCircle(s, c);
            Assert.Equal(2, pts.Count);
            Assert.Contains(pts, p => Math.Abs(p.X - 10) < 1e-6);
            Assert.Contains(pts, p => Math.Abs(p.X + 10) < 1e-6);

            var tangent = new Segment2D(new Point2D(-20, 10), new Point2D(20, 10));
            Assert.Single(IntersectionService.SegmentCircle(tangent, c));

            var miss = new Segment2D(new Point2D(-20, 20), new Point2D(20, 20));
            Assert.Empty(IntersectionService.SegmentCircle(miss, c));
        }

        [Fact]
        public void CircleCircleIntersections()
        {
            var a = new Circle2D(new Point2D(0, 0), 10);
            var b = new Circle2D(new Point2D(10, 0), 10);
            var pts = IntersectionService.CircleCircle(a, b);
            Assert.Equal(2, pts.Count);
            foreach (var p in pts)
            {
                Assert.Equal(5.0, p.X, 6);
                Assert.Equal(Math.Sqrt(75), Math.Abs(p.Y), 6);
            }

            Assert.Empty(IntersectionService.CircleCircle(a, new Circle2D(new Point2D(100, 0), 1)));
            Assert.Single(IntersectionService.CircleCircle(a, new Circle2D(new Point2D(15, 0), 5)));
        }

        [Fact]
        public void SegmentArcIntersectionFiltersOutsideArc()
        {
            var arc = new Arc2D(new Point2D(0, 0), 10, 0, 90);
            var s = new Segment2D(new Point2D(0, -20), new Point2D(0, 20));
            var pts = IntersectionService.SegmentArc(s, arc);
            Assert.Single(pts);
            Assert.Equal(10.0, pts[0].Y, 6);
        }

        [Fact]
        public void ProjectionServiceProjects()
        {
            var s = new Segment2D(new Point2D(0, 0), new Point2D(10, 0));
            var p = ProjectionService.ProjectOntoSegment(new Point2D(4, 7), s);
            Assert.Equal(4.0, p.X, 6);
            Assert.Equal(0.0, p.Y, 6);

            var c = new Circle2D(new Point2D(0, 0), 10);
            var pc = ProjectionService.ProjectOntoCircle(new Point2D(0, 5), c);
            Assert.Equal(0.0, pc.X, 6);
            Assert.Equal(10.0, pc.Y, 6);

            var arc = new Arc2D(new Point2D(0, 0), 10, 0, 90);
            Assert.NotNull(ProjectionService.ProjectOntoArc(new Point2D(5, 5), arc));
            Assert.Null(ProjectionService.ProjectOntoArc(new Point2D(5, -5), arc));
        }
    }
}
