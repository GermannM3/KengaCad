using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KengaCAD.Core;
using SkiaSharp;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// Адаптер CadSnapGeometry → ISnapGeometry: проверяет, что сущности чертежа
/// правильно превращаются в геометрию для OSNAP.
/// </summary>
public class CadSnapGeometryTests
{
    [Fact]
    public void LineEntityBecomesOneSegment()
    {
        var line = new LineEntity(new SKPoint(0, 0), new SKPoint(100, 0),
            System.Windows.Media.Colors.White, "0");
        var geom = CadSnapGeometry.FromEntity(line);

        Assert.Single(geom.Segments);
        Assert.Equal(0.0, geom.Segments[0].Start.X, 6);
        Assert.Equal(100.0, geom.Segments[0].End.X, 6);
        Assert.Empty(geom.Arcs);
        Assert.Empty(geom.Circles);
    }

    [Fact]
    public void CircleEntityBecomesCircle()
    {
        var circle = new CircleEntity(new SKPoint(50, 50), 25,
            System.Windows.Media.Colors.White, "0");
        var geom = CadSnapGeometry.FromEntity(circle);

        Assert.Single(geom.Circles);
        Assert.Equal(50.0, geom.Circles[0].Center.X, 6);
        Assert.Equal(25.0, geom.Circles[0].Radius, 6);
        Assert.Equal(50.0, geom.Center!.Value.X, 6);
    }

    [Fact]
    public void RectangleEntityBecomesFourSegments()
    {
        var rect = new RectangleEntity(new SKPoint(0, 0), new SKPoint(100, 50),
            System.Windows.Media.Colors.White, "0");
        var geom = CadSnapGeometry.FromEntity(rect);

        Assert.Equal(4, geom.Segments.Count);
        // все стороны прямоугольника замкнуты
        var all = geom.Segments.SelectMany(s => new[] { s.Start, s.End }).ToList();
        Assert.Contains(all, p => p.X == 0 && p.Y == 0);
        Assert.Contains(all, p => p.X == 100 && p.Y == 0);
        Assert.Contains(all, p => p.X == 100 && p.Y == 50);
        Assert.Contains(all, p => p.X == 0 && p.Y == 50);
    }

    [Fact]
    public void PolylineEntityBecomesSegments()
    {
        var poly = new PolylineEntity(new List<SKPoint>
        {
            new(0, 0), new(100, 0), new(100, 100)
        }, System.Windows.Media.Colors.White, "0");
        var geom = CadSnapGeometry.FromEntity(poly);

        Assert.Equal(2, geom.Segments.Count);
        Assert.Equal(0.0, geom.Segments[0].Start.X, 6);
        Assert.Equal(100.0, geom.Segments[1].End.Y, 6);
    }

    [Fact]
    public void ClosedPolylineAddsClosingSegment()
    {
        var poly = new PolylineEntity(new List<SKPoint>
        {
            new(0, 0), new(100, 0), new(100, 100)
        }, System.Windows.Media.Colors.White, "0", isClosed: true);
        var geom = CadSnapGeometry.FromEntity(poly);

        Assert.Equal(3, geom.Segments.Count);
        var last = geom.Segments[2];
        Assert.Equal(100.0, last.Start.X, 6);
        Assert.Equal(100.0, last.Start.Y, 6);
        Assert.Equal(0.0, last.End.X, 6);
        Assert.Equal(0.0, last.End.Y, 6);
    }

    [Fact]
    public void ArcEntityBecomesArc()
    {
        var arc = new ArcEntity(new SKPoint(50, 50), 25, 0, 90,
            System.Windows.Media.Colors.White, "0");
        var geom = CadSnapGeometry.FromEntity(arc);

        Assert.Single(geom.Arcs);
        Assert.Equal(50.0, geom.Arcs[0].Center.X, 6);
        Assert.Equal(25.0, geom.Arcs[0].Radius, 6);
        Assert.Equal(90.0, geom.Arcs[0].SweepAngleDeg, 6);
        Assert.Equal(50.0, geom.Center!.Value.X, 6);
    }

    [Fact]
    public void TextEntityIsSkipped()
    {
        var text = new TextEntity(new SKPoint(0, 0), "test",
            System.Windows.Media.Colors.White, "0", 10);
        var geom = CadSnapGeometry.FromEntity(text);

        Assert.Empty(geom.Segments);
        Assert.Empty(geom.Arcs);
        Assert.Empty(geom.Circles);
    }

    [Fact]
    public void FromEntitiesFiltersTextAndKeepsOthers()
    {
        var entities = new List<CadEntity>
        {
            new LineEntity(new SKPoint(0, 0), new SKPoint(10, 0), System.Windows.Media.Colors.White, "0"),
            new TextEntity(new SKPoint(0, 0), "label", System.Windows.Media.Colors.White, "0", 10),
            new CircleEntity(new SKPoint(5, 5), 3, System.Windows.Media.Colors.White, "0")
        };
        var geoms = CadSnapGeometry.FromEntities(entities);

        Assert.Equal(2, geoms.Count);
        Assert.Single(geoms.SelectMany(g => g.Segments));
        Assert.Single(geoms.SelectMany(g => g.Circles));
    }

    [Fact]
    public void OsnapWorksOnAdaptedLine()
    {
        var line = new LineEntity(new SKPoint(0, 0), new SKPoint(100, 0),
            System.Windows.Media.Colors.White, "0");
        var geom = new List<ISnapGeometry> { CadSnapGeometry.FromEntity(line) };
        var target = new Point2D(101, 3);

        var hit = OsnapService.Resolve(target, geom, OsnapOptions.Default());

        Assert.NotNull(hit);
        Assert.Equal(OsnapKind.Endpoint, hit!.Kind);
        Assert.Equal(100.0, hit.Point.X, 6);
    }
}
