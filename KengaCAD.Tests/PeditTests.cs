using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// PEDIT: отрезки собираются в одну ломаную, разветвления и разрывы отклоняются.
/// </summary>
public class PeditTests
{
    private static readonly CadColor White = CadColor.FromRgb(255, 255, 255);

    private static LineEntity Seg(double x1, double y1, double x2, double y2) =>
        new(new Point2D(x1, y1), new Point2D(x2, y2), White, "0");

    [Fact]
    public void JoinLinesBuildsOpenPolyline()
    {
        var a = Seg(0, 0, 100, 0);
        var b = Seg(100, 0, 100, 50);
        var c = Seg(100, 50, 0, 50);

        Assert.True(CadGeometry.TryJoinLines(new[] { c, a, b }, 1e-6, out var result));

        Assert.NotNull(result);
        Assert.False(result!.IsClosed);
        // Четыре вершины: старт (0,50) → обход по отрезкам в любом исходном порядке.
        Assert.Equal(4, result.Points.Count);
        Assert.Equal(White, result.Color);
        Assert.Equal("0", result.Layer);
    }

    [Fact]
    public void JoinLinesClosesLoop()
    {
        var a = Seg(0, 0, 100, 0);
        var b = Seg(100, 0, 100, 50);
        var c = Seg(100, 50, 0, 50);
        var d = Seg(0, 50, 0, 0);

        Assert.True(CadGeometry.TryJoinLines(new[] { a, b, c, d }, 1e-6, out var result));
        Assert.True(result!.IsClosed);
        Assert.Equal(4, result.Points.Count);   // дубль замыкающей точки убран
    }

    [Fact]
    public void JoinLinesRespectsTolerance()
    {
        // Концы расходятся на 0.4 — в пределах допуска 1.
        var a = Seg(0, 0, 100, 0);
        var b = Seg(100.4, 0, 100, 50);

        Assert.True(CadGeometry.TryJoinLines(new[] { a, b }, 1.0, out var result));
        Assert.NotNull(result);
        Assert.Equal(3, result!.Points.Count);

        Assert.False(CadGeometry.TryJoinLines(new[] { a, b }, 0.1, out var _));
    }

    [Fact]
    public void JoinLinesRejectsBranching()
    {
        var a = Seg(0, 0, 100, 0);
        var b = Seg(100, 0, 100, 50);
        var c = Seg(100, 0, 200, 0);   // в вершине (100,0) три сегмента

        Assert.False(CadGeometry.TryJoinLines(new[] { a, b, c }, 1e-6, out var result));
        Assert.Null(result);
    }

    [Fact]
    public void JoinLinesRejectsDisconnectedGroups()
    {
        var a = Seg(0, 0, 100, 0);
        var b = Seg(100, 0, 100, 50);
        var c = Seg(500, 500, 600, 500);   // отдельно висящая группа

        Assert.False(CadGeometry.TryJoinLines(new[] { a, b, c }, 1e-6, out _));
    }

    [Fact]
    public void JoinLinesRejectsSingleSegment()
    {
        Assert.False(CadGeometry.TryJoinLines(new[] { Seg(0, 0, 10, 0) }, 1e-6, out var result));
        Assert.Null(result);
    }

    [Fact]
    public void PeditCommandReplacesLinesWithPolylineInOneUndoStep()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var a = Seg(0, 0, 100, 0);
        var b = Seg(100, 0, 100, 50);
        doc.Entities.Add(a);
        doc.Entities.Add(b);

        ctx.HitTest = p => p.X < 99 ? a : b;
        var cmd = new PeditCommand(ctx);
        cmd.OnPoint(new Point2D(50, 0));
        Assert.False(cmd.IsFinished);   // ждём продолжения
        cmd.OnPoint(new Point2D(100, 25));
        Assert.True(cmd.OnEnter());

        var polyline = Assert.IsType<PolylineEntity>(Assert.Single(doc.Entities));
        Assert.Equal(3, polyline.Points.Count);
        Assert.Contains("Полилиния: точек 3", cmd.LastMessage);

        history.Undo();
        Assert.Equal(2, doc.Entities.Count);
        Assert.All(doc.Entities, e => Assert.IsType<LineEntity>(e));
    }

    [Fact]
    public void PeditCommandUsesSelectionWhenNothingPicked()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var a = Seg(0, 0, 100, 0);
        a.IsSelected = true;
        var b = Seg(100, 0, 100, 50);
        b.IsSelected = true;
        doc.Entities.Add(a);
        doc.Entities.Add(b);

        var cmd = new PeditCommand(ctx);
        Assert.True(cmd.OnEnter());
        Assert.IsType<PolylineEntity>(Assert.Single(doc.Entities));
    }

    [Fact]
    public void PeditCommandReportsTooFewLines()
    {
        var doc = new CadDocument();
        var ctx = new CommandContext(doc, new UndoRedoManager());
        doc.Entities.Add(Seg(0, 0, 100, 0));

        var cmd = new PeditCommand(ctx);
        Assert.False(cmd.OnEnter());
        Assert.Contains("минимум два", cmd.LastMessage);
        Assert.Single(doc.Entities);
    }

    [Fact]
    public void PeditCommandReportsNonJoinableLines()
    {
        var doc = new CadDocument();
        var ctx = new CommandContext(doc, new UndoRedoManager());
        doc.Entities.Add(Seg(0, 0, 100, 0));
        doc.Entities[doc.Entities.Count - 1].IsSelected = true;
        doc.Entities.Add(Seg(500, 500, 600, 500));
        doc.Entities[doc.Entities.Count - 1].IsSelected = true;

        var cmd = new PeditCommand(ctx);
        Assert.False(cmd.OnEnter());
        Assert.Contains("не образуют одну ломаную", cmd.LastMessage);
        Assert.Equal(2, doc.Entities.Count);
    }

    [Fact]
    public void RegistryKnowsPeditWithAlias()
    {
        var ctx = new CommandContext(new CadDocument(), new UndoRedoManager());
        var registry = new CommandRegistry();

        foreach (var name in new[] { "PEDIT", "PE" })
        {
            var request = registry.Parse(name, ctx);
            Assert.Equal(CommandKind.Interactive, request.Kind);
            Assert.IsType<PeditCommand>(request.Command);
        }
    }
}