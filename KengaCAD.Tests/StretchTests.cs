using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// STRETCH: вершины внутри рамки сдвигаются, остальные стоят;
/// команда из 4 точек и отмена одним шагом.
/// </summary>
public class StretchTests
{
    private static readonly CadColor White = CadColor.FromRgb(255, 255, 255);

    [Fact]
    public void StretchLineMovesOnlyEndpointInsideWindow()
    {
        var line = new LineEntity(new Point2D(0, 0), new Point2D(100, 0), White, "0");
        var window = new CadBounds(90, -10, 110, 10);

        Assert.True(CadGeometry.StretchEntity(line, window, new Point2D(0, 50)));
        Assert.Equal(0, line.Start.X, 6);
        Assert.Equal(0, line.Start.Y, 6);
        Assert.Equal(100, line.End.X, 6);
        Assert.Equal(50, line.End.Y, 6);
    }

    [Fact]
    public void StretchLineWithoutVerticesInWindowDoesNothing()
    {
        var line = new LineEntity(new Point2D(0, 0), new Point2D(100, 0), White, "0");
        var window = new CadBounds(40, -10, 60, 10);   // рамка посередине, вершины снаружи

        Assert.False(CadGeometry.StretchEntity(line, window, new Point2D(0, 50)));
        Assert.Equal(0, line.End.Y, 6);
    }

    [Fact]
    public void StretchPolylineMovesVerticesInWindow()
    {
        var pl = new PolylineEntity(new[]
        {
            new Point2D(0, 0), new Point2D(100, 0), new Point2D(100, 100)
        }, White, "0");

        // В рамке только вершина (100, 100).
        Assert.True(CadGeometry.StretchEntity(pl, new CadBounds(90, 90, 110, 110), new Point2D(30, 0)));
        Assert.Equal(0, pl.Points[0].X, 6);
        Assert.Equal(100, pl.Points[1].X, 6);
        Assert.Equal(130, pl.Points[2].X, 6);
        Assert.Equal(100, pl.Points[2].Y, 6);
    }

    [Fact]
    public void StretchRectangleMovesCornerInsideWindow()
    {
        var rect = new RectangleEntity(new Point2D(0, 0), new Point2D(100, 50), White, "0");

        Assert.True(CadGeometry.StretchEntity(rect, new CadBounds(90, 40, 110, 60), new Point2D(20, 10)));
        Assert.Equal(0, rect.X0, 6);
        Assert.Equal(0, rect.Y0, 6);
        Assert.Equal(120, rect.X1, 6);
        Assert.Equal(60, rect.Y1, 6);
    }

    [Fact]
    public void StretchCommandMovesEndpointsInOneUndoStep()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var line = new LineEntity(new Point2D(0, 0), new Point2D(100, 0), White, "0");
        doc.Entities.Add(line);

        var cmd = new StretchCommand(ctx);
        Assert.True(cmd.OnPoint(new Point2D(90, -10)));    // угол рамки
        Assert.True(cmd.OnPoint(new Point2D(110, 10)));    // второй угол
        Assert.True(cmd.OnPoint(new Point2D(100, 0)));     // база
        Assert.False(cmd.IsFinished);
        Assert.True(cmd.OnPoint(new Point2D(100, 40)));    // назначение

        Assert.True(cmd.IsFinished);
        Assert.Contains("Растянуто объектов: 1", cmd.LastMessage);

        var after = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(40, after.End.Y, 6);
        Assert.Equal(0, after.Start.Y, 6);

        history.Undo();
        var back = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(0, back.End.Y, 6);
    }

    [Fact]
    public void StretchCommandReportsEmptyWindow()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(100, 0), White, "0"));

        var cmd = new StretchCommand(ctx);
        cmd.OnPoint(new Point2D(40, 40));
        cmd.OnPoint(new Point2D(60, 60));
        cmd.OnPoint(new Point2D(50, 50));
        cmd.OnPoint(new Point2D(60, 50));

        Assert.Contains("нет вершин", cmd.LastMessage);
        Assert.Equal(0, ((LineEntity)doc.Entities[0]).End.Y, 6);
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void RegistryKnowsStretchWithAlias()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var registry = new CommandRegistry();

        foreach (var name in new[] { "STRETCH", "S" })
        {
            var request = registry.Parse(name, ctx);
            Assert.Equal(CommandKind.Interactive, request.Kind);
            Assert.IsType<StretchCommand>(request.Command);
        }
    }
}