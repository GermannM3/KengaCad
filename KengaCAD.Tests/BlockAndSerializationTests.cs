using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// BlockReferenceEntity и сериализация новых сущностей (Ellipse, Spline, BlockRef).
/// </summary>
public class BlockAndSerializationTests
{
    [Fact]
    public void BlockReferenceClone()
    {
        var b = new BlockReferenceEntity("Door", new Point2D(10, 20), 0.5, 2.0);
        var c = (BlockReferenceEntity)b.Clone();
        Assert.Equal("Door", c.BlockName);
        Assert.Equal(10, c.InsertPoint.X, 6);
        Assert.Equal(20, c.InsertPoint.Y, 6);
        Assert.Equal(0.5, c.RotationRad, 6);
        Assert.Equal(2.0, c.Scale, 6);
    }

    [Fact]
    public void BlockReferenceBounds()
    {
        var b = new BlockReferenceEntity("Door", new Point2D(0, 0), 0, 1.0);
        var bounds = b.GetBounds();
        Assert.Equal(-50, bounds.MinX, 6);
        Assert.Equal(50, bounds.MaxX, 6);
    }

    [Fact]
    public void EllipseRoundTrip()
    {
        var doc = new CadDocument();
        doc.Entities.Add(new EllipseEntity(new Point2D(10, 20), 30, 15, 0.785));
        var json = DocumentSerializer.Serialize(doc);
        var restored = DocumentSerializer.Deserialize(json);
        var e = Assert.Single(restored.Entities.OfType<EllipseEntity>());
        Assert.Equal(10, e.Center.X, 6);
        Assert.Equal(20, e.Center.Y, 6);
        Assert.Equal(30, e.MajorRadius, 6);
        Assert.Equal(15, e.MinorRadius, 6);
        Assert.Equal(0.785, e.RotationRad, 6);
    }

    [Fact]
    public void SplineRoundTrip()
    {
        var doc = new CadDocument();
        doc.Entities.Add(new SplineEntity(new[]
        {
            new Point2D(0, 0), new Point2D(10, 5), new Point2D(20, 0)
        }, isClosed: true));
        var json = DocumentSerializer.Serialize(doc);
        var restored = DocumentSerializer.Deserialize(json);
        var s = Assert.Single(restored.Entities.OfType<SplineEntity>());
        Assert.Equal(3, s.ControlPoints.Count);
        Assert.True(s.IsClosed);
        Assert.Equal(3, s.Degree);
    }

    [Fact]
    public void BlockReferenceRoundTrip()
    {
        var doc = new CadDocument();
        doc.Entities.Add(new BlockReferenceEntity("Window", new Point2D(5, 10), 1.57, 0.5));
        var json = DocumentSerializer.Serialize(doc);
        var restored = DocumentSerializer.Deserialize(json);
        var b = Assert.Single(restored.Entities.OfType<BlockReferenceEntity>());
        Assert.Equal("Window", b.BlockName);
        Assert.Equal(5, b.InsertPoint.X, 6);
        Assert.Equal(10, b.InsertPoint.Y, 6);
        Assert.Equal(1.57, b.RotationRad, 6);
        Assert.Equal(0.5, b.Scale, 6);
    }

    [Fact]
    public void InstantiateBlockShiftsEntities()
    {
        var block = new CadBlockDefinition
        {
            Name = "Test",
            BasePoint = new Point2D(0, 0),
            Entities = { new LineEntity(new Point2D(0, 0), new Point2D(10, 0)) }
        };
        var instances = CadGeometry.InstantiateBlock(block, new Point2D(5, 5));
        Assert.Single(instances);
        var line = Assert.IsType<LineEntity>(instances[0]);
        Assert.Equal(5, line.Start.X, 6);
        Assert.Equal(5, line.Start.Y, 6);
        Assert.Equal(15, line.End.X, 6);
    }
}