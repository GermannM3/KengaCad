using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// HatchEntity и команда HATCH.
/// </summary>
public class HatchTests
{
    private static PolylineEntity Triangle() => new(
        new[] { new Point2D(0, 0), new Point2D(100, 0), new Point2D(50, 80) },
        isClosed: true);

    [Fact]
    public void HatchLinesGenerated()
    {
        var hatch = new HatchEntity(Triangle(), 45, 10);
        var lines = hatch.GetHatchLines();
        Assert.NotEmpty(lines);
        // Каждая линия — отрезок с разными концами
        Assert.All(lines, l => Assert.NotEqual(l.Start, l.End));
    }

    [Fact]
    public void HatchSpacingAffectsLineCount()
    {
        var dense = new HatchEntity(Triangle(), 45, 5);
        var sparse = new HatchEntity(Triangle(), 45, 20);
        Assert.True(dense.GetHatchLines().Count > sparse.GetHatchLines().Count);
    }

    [Fact]
    public void HatchBoundsMatchBoundary()
    {
        var hatch = new HatchEntity(Triangle());
        var b = hatch.GetBounds();
        Assert.Equal(0, b.MinX, 6);
        Assert.Equal(0, b.MinY, 6);
        Assert.Equal(100, b.MaxX, 6);
        Assert.Equal(80, b.MaxY, 6);
    }

    [Fact]
    public void HatchHitTestOnBoundary()
    {
        var hatch = new HatchEntity(Triangle());
        Assert.True(hatch.HitTest(new Point2D(50, 0), 2)); // на границе
        Assert.False(hatch.HitTest(new Point2D(500, 500), 2)); // далеко
    }

    [Fact]
    public void HatchRoundTrip()
    {
        var doc = new CadDocument();
        doc.Entities.Add(new HatchEntity(Triangle(), 30, 7.5));
        var json = DocumentSerializer.Serialize(doc);
        var restored = DocumentSerializer.Deserialize(json);
        var h = Assert.Single(restored.Entities.OfType<HatchEntity>());
        Assert.Equal(3, h.Boundary.Points.Count);
        Assert.Equal(30, h.AngleDeg, 6);
        Assert.Equal(7.5, h.Spacing, 6);
    }

    [Fact]
    public void HatchCommandCreatesEntity()
    {
        var s = new ScriptSession();
        // Точки и параметры одной строкой: точка+запятая = точка, одиночные = числа
        var r = s.Execute("HATCH 0,0 100,0 50,80 45 10");
        Assert.Equal(CommandOutcome.Done, r.Outcome);
        var hatch = Assert.Single(s.Document.Entities.OfType<HatchEntity>());
        Assert.Equal(3, hatch.Boundary.Points.Count);
        Assert.Equal(45, hatch.AngleDeg, 6);
        Assert.Equal(10, hatch.Spacing, 6);
    }
}