using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// CHAMFER: фаска между двумя линиями — отступ от угла, укороченные линии,
/// отрезок фаски, составная команда с отменой одним шагом.
/// </summary>
public class ChamferTests
{
    private static readonly CadColor White = CadColor.FromRgb(255, 255, 255);

    private static (LineEntity L1, LineEntity L2) CornerLines()
    {
        var l1 = new LineEntity(new Point2D(0, 0), new Point2D(100, 0), White, "0");
        var l2 = new LineEntity(new Point2D(0, 0), new Point2D(0, 100), White, "0");
        return (l1, l2);
    }

    [Fact]
    public void ChamferTrimsLinesAndAddsBevel()
    {
        var (l1, l2) = CornerLines();

        Assert.True(CadGeometry.TryChamferLines(l1, l2, 10, out var trim1, out var trim2, out var chamfer));

        Assert.NotNull(trim1);
        Assert.NotNull(trim2);
        Assert.NotNull(chamfer);

        // Линии укорочены до точек отступа (10,0) и (0,10).
        Assert.Equal(100, trim1!.Start.X, 6);
        Assert.Equal(10, trim1.End.X, 6);
        Assert.Equal(0, trim1.End.Y, 6);
        Assert.Equal(100, trim2!.Start.Y, 6);
        Assert.Equal(10, trim2.End.Y, 6);

        // Фаска соединяет точки отступа.
        Assert.Equal(10, chamfer!.Start.X, 6);
        Assert.Equal(0, chamfer.Start.Y, 6);
        Assert.Equal(0, chamfer.End.X, 6);
        Assert.Equal(10, chamfer.End.Y, 6);
        Assert.Equal(Math.Sqrt(200), chamfer.Start.DistanceTo(chamfer.End), 6);
    }

    [Fact]
    public void ChamferRejectsParallelLines()
    {
        var l1 = new LineEntity(new Point2D(0, 0), new Point2D(100, 0), White, "0");
        var l2 = new LineEntity(new Point2D(0, 20), new Point2D(100, 20), White, "0");

        Assert.False(CadGeometry.TryChamferLines(l1, l2, 10, out _, out _, out _));
    }

    [Fact]
    public void ChamferRejectsTooLargeDistance()
    {
        var (l1, l2) = CornerLines();
        // Линии длиной 100: отступ 95 оставил бы от них почти ничего.
        Assert.False(CadGeometry.TryChamferLines(l1, l2, 95, out _, out _, out _));
    }

    [Fact]
    public void ChamferCommandReplacesLinesAndAddsBevelInOneUndoStep()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var (l1, l2) = CornerLines();
        doc.Entities.Add(l1);
        doc.Entities.Add(l2);
        ctx.HitTest = p => p.X < 1 ? l2 : l1;

        var cmd = new ChamferCommand(ctx);
        Assert.True(cmd.OnPoint(new Point2D(50, 0)));   // первая линия
        Assert.True(cmd.OnPoint(new Point2D(0, 50)));   // вторая линия
        Assert.False(cmd.IsFinished);
        Assert.True(cmd.OnPoint(new Point2D(10, 0)));   // отступ 10 от угла

        Assert.True(cmd.IsFinished);
        Assert.Equal(3, doc.Entities.Count);
        Assert.Contains("Фаска 10", cmd.LastMessage);
        Assert.True(history.CanUndo);

        // Отмена возвращает обе исходные линии и убирает фаску одним шагом.
        history.Undo();
        Assert.Equal(2, doc.Entities.Count);
        Assert.All(doc.Entities, e => Assert.IsType<LineEntity>(e));
        // Первая линия снова 0→(100,0), вторая — 0→(0,100).
        var first = doc.Entities[0];
        var second = doc.Entities[1];
        Assert.Equal(100, first.GetBounds().MaxX, 6);
        Assert.Equal(100, second.GetBounds().MaxY, 6);
        Assert.NotEqual(first.Id, second.Id);

        history.Redo();
        Assert.Equal(3, doc.Entities.Count);
    }

    [Fact]
    public void ChamferCommandRejectsNonLine()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var circle = new CircleEntity(new Point2D(0, 0), 50, White, "0");
        doc.Entities.Add(circle);
        var ctx = new CommandContext(doc, history) { HitTest = _ => circle };

        var cmd = new ChamferCommand(ctx);
        Assert.False(cmd.OnPoint(new Point2D(50, 0)));
        Assert.Contains("не найдена", cmd.LastMessage);
    }

    [Fact]
    public void ChamferCommandCancelClearsLines()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var (l1, l2) = CornerLines();
        doc.Entities.Add(l1);
        doc.Entities.Add(l2);
        ctx.HitTest = _ => l1;

        var cmd = new ChamferCommand(ctx);
        cmd.OnPoint(new Point2D(50, 0));
        cmd.OnCancel();

        Assert.Equal("CHAMFER: выберите первую линию", cmd.Prompt);
    }

    [Fact]
    public void RegistryKnowsChamferWithAlias()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var registry = new CommandRegistry();

        foreach (var name in new[] { "CHAMFER", "CHA" })
        {
            var request = registry.Parse(name, ctx);
            Assert.Equal(CommandKind.Interactive, request.Kind);
            Assert.IsType<ChamferCommand>(request.Command);
        }
    }
}