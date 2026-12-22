using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// OFFSET: смещение линии, окружности, дуги, прямоугольника и полилинии,
/// команда OffsetCommand (выбор объекта → сторона и расстояние).
/// </summary>
public class OffsetTests
{
    private static readonly CadColor White = CadColor.FromRgb(255, 255, 255);

    [Fact]
    public void OffsetLineMovesToSideOfPoint()
    {
        var line = new LineEntity(new Point2D(0, 0), new Point2D(100, 0), White, "0");

        // Точка сверху (0, 30) — смещение вверх на 30.
        var up = Assert.IsType<LineEntity>(CadGeometry.OffsetEntity(line, 30, new Point2D(50, 30)));
        Assert.Equal(0, up.Start.X, 6);
        Assert.Equal(30, up.Start.Y, 6);
        Assert.Equal(100, up.End.X, 6);
        Assert.Equal(30, up.End.Y, 6);

        // Точка снизу — смещение вниз.
        var down = Assert.IsType<LineEntity>(CadGeometry.OffsetEntity(line, 10, new Point2D(50, -20)));
        Assert.Equal(-10, down.Start.Y, 6);
        Assert.Equal(-10, down.End.Y, 6);
    }

    [Fact]
    public void OffsetCircleOutwardAndInward()
    {
        var circle = new CircleEntity(new Point2D(0, 0), 50, White, "0");

        var outer = Assert.IsType<CircleEntity>(CadGeometry.OffsetEntity(circle, 10, new Point2D(80, 0)));
        Assert.Equal(60, outer.Radius, 6);

        var inner = Assert.IsType<CircleEntity>(CadGeometry.OffsetEntity(circle, 10, new Point2D(5, 0)));
        Assert.Equal(40, inner.Radius, 6);
    }

    [Fact]
    public void OffsetCircleTooFarInwardReturnsNull()
    {
        var circle = new CircleEntity(new Point2D(0, 0), 10, White, "0");
        Assert.Null(CadGeometry.OffsetEntity(circle, 15, new Point2D(0, 0)));
    }

    [Fact]
    public void OffsetRectangleGrowsOutwardAndShrinksInward()
    {
        var rect = new RectangleEntity(new Point2D(0, 0), new Point2D(100, 50), White, "0");

        var outer = Assert.IsType<RectangleEntity>(CadGeometry.OffsetEntity(rect, 5, new Point2D(-10, 25)));
        Assert.Equal(-5, outer.X0, 6);
        Assert.Equal(-5, outer.Y0, 6);
        Assert.Equal(105, outer.X1, 6);
        Assert.Equal(55, outer.Y1, 6);

        var inner = Assert.IsType<RectangleEntity>(CadGeometry.OffsetEntity(rect, 5, new Point2D(50, 25)));
        Assert.Equal(5, inner.X0, 6);
        Assert.Equal(5, inner.Y0, 6);
        Assert.Equal(95, inner.X1, 6);
        Assert.Equal(45, inner.Y1, 6);
    }

    [Fact]
    public void OffsetArcKeepsAnglesAndChangesRadius()
    {
        var arc = new ArcEntity(new Point2D(0, 0), 20, 0, 90, White, "0");
        var outer = Assert.IsType<ArcEntity>(CadGeometry.OffsetEntity(arc, 5, new Point2D(30, 30)));
        Assert.Equal(25, outer.Radius, 6);
        Assert.Equal(0, outer.StartAngle, 6);
        Assert.Equal(90, outer.SweepAngle, 6);
    }

    [Fact]
    public void OffsetOpenPolylineShiftsVertices()
    {
        var pl = new PolylineEntity(new[]
        {
            new Point2D(0, 0), new Point2D(100, 0), new Point2D(100, 100)
        }, White, "0");

        // Смещение вверх на 10: (0,10) → (90,10) → (90,100).
        var offset = Assert.IsType<PolylineEntity>(CadGeometry.OffsetEntity(pl, 10, new Point2D(50, 5)));
        Assert.Equal(3, offset.Points.Count);
        Assert.Equal(0, offset.Points[0].X, 6);
        Assert.Equal(10, offset.Points[0].Y, 6);
        Assert.Equal(90, offset.Points[1].X, 6);
        Assert.Equal(10, offset.Points[1].Y, 6);
        Assert.Equal(90, offset.Points[2].X, 6);
        Assert.Equal(100, offset.Points[2].Y, 6);
    }

    [Fact]
    public void OffsetClosedPolylineKeepsClosed()
    {
        var pl = new PolylineEntity(new[]
        {
            new Point2D(0, 0), new Point2D(100, 0), new Point2D(100, 100), new Point2D(0, 100)
        }, White, "0", isClosed: true);

        // Точка внутри квадрата — смещение внутрь на 10.
        var offset = Assert.IsType<PolylineEntity>(CadGeometry.OffsetEntity(pl, 10, new Point2D(50, 50)));
        Assert.True(offset.IsClosed);
        Assert.Equal(4, offset.Points.Count);
        Assert.All(offset.Points, p => Assert.InRange(p.X, 9.99, 90.01));
        Assert.All(offset.Points, p => Assert.InRange(p.Y, 9.99, 90.01));
    }

    [Fact]
    public void OffsetCommandPicksEntityThenSide()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var line = new LineEntity(new Point2D(0, 0), new Point2D(100, 0), White, "0");
        doc.Entities.Add(line);
        ctx.HitTest = _ => line;

        var cmd = new OffsetCommand(ctx);
        Assert.True(cmd.OnPoint(new Point2D(50, 0)));
        Assert.False(cmd.IsFinished);
        Assert.True(cmd.OnPoint(new Point2D(50, 20)));

        Assert.True(cmd.IsFinished);
        Assert.Equal(2, doc.Entities.Count);
        var offset = Assert.IsType<LineEntity>(doc.Entities[1]);
        Assert.Equal(20, offset.Start.Y, 6);
        Assert.True(history.CanUndo);
    }

    [Fact]
    public void OffsetCommandWithoutEntityFails()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history) { HitTest = _ => null };

        var cmd = new OffsetCommand(ctx);
        Assert.False(cmd.OnPoint(new Point2D(0, 0)));
        Assert.Contains("не найден", cmd.LastMessage);
        Assert.False(cmd.IsFinished);
    }

    [Fact]
    public void OffsetCommandCancelClearsSource()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0), White, "0");
        doc.Entities.Add(line);
        ctx.HitTest = _ => line;

        var cmd = new OffsetCommand(ctx);
        cmd.OnPoint(new Point2D(5, 0));
        cmd.OnCancel();

        // После отмены первая точка снова ищет объект.
        Assert.Equal("OFFSET: выберите объект", cmd.Prompt);
    }

    [Fact]
    public void RegistryKnowsOffsetWithAlias()
    {
        var registry = new CommandRegistry();
        var (_, _, ctx) = Ctx();

        foreach (var name in new[] { "OFFSET", "O" })
        {
            var request = registry.Parse(name, ctx);
            Assert.Equal(CommandKind.Interactive, request.Kind);
            Assert.IsType<OffsetCommand>(request.Command);
        }
    }

    private static (CadDocument Doc, UndoRedoManager History, CommandContext Ctx) Ctx()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        return (doc, history, new CommandContext(doc, history));
    }
}