using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// ARRAY: прямоугольный массив копий, один шаг отмены,
/// разбор чисел из командной строки.
/// </summary>
public class ArrayTests
{
    private static readonly CadColor White = CadColor.FromRgb(255, 255, 255);

    [Fact]
    public void ArrayEntityCreatesRowsTimesColumnsMinusOneCopies()
    {
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0), White, "0");

        var copies = CadGeometry.ArrayEntity(line, rows: 2, columns: 3, dx: 50, dy: 20);

        Assert.Equal(5, copies.Count);
        Assert.DoesNotContain(copies, c => c.Id == line.Id);
        // Позиция (0,0) — оригинал, её среди копий нет.
        Assert.DoesNotContain(copies, c => c.GetBounds().MinX == 0 && c.GetBounds().MinY == 0);
        // Верхний правый угол сетки: столбец 2 (100), строка 1 (20).
        Assert.Contains(copies, c =>
        {
            var b = c.GetBounds();
            return Math.Abs(b.MinX - 100) < 1e-6 && Math.Abs(b.MinY - 20) < 1e-6;
        });
    }

    [Fact]
    public void ArrayEntitySingleCellReturnsNothing()
    {
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0), White, "0");
        Assert.Empty(CadGeometry.ArrayEntity(line, 1, 1, 50, 50));
    }

    [Fact]
    public void ArrayCommandAppliesNumbersInOneUndoStep()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var circle = new CircleEntity(new Point2D(0, 0), 5, White, "0") { IsSelected = true };
        doc.Entities.Add(circle);

        var cmd = new ArrayCommand(ctx);
        Assert.True(cmd.OnNumber(2));   // строки
        Assert.True(cmd.OnNumber(2));   // столбцов
        Assert.True(cmd.OnNumber(100)); // шаг X
        Assert.False(cmd.IsFinished);
        Assert.True(cmd.OnNumber(0));   // шаг Y

        Assert.True(cmd.IsFinished);
        Assert.Equal(4, doc.Entities.Count);
        Assert.Contains("Массив 2×2", cmd.LastMessage);
        Assert.Contains("3", cmd.LastMessage);

        history.Undo();
        Assert.Single(doc.Entities);
    }

    [Fact]
    public void ArrayCommandWithoutSelectionReportsMessage()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(10, 0), White, "0"));

        var cmd = new ArrayCommand(ctx);
        cmd.OnNumber(2);
        cmd.OnNumber(2);
        cmd.OnNumber(50);
        cmd.OnNumber(0);

        Assert.True(cmd.IsFinished);
        Assert.Contains("Выделите", cmd.LastMessage);
        Assert.Single(doc.Entities);
    }

    [Fact]
    public void ArrayCommandRejectsZeroRows()
    {
        var doc = new CadDocument();
        var ctx = new CommandContext(doc, new UndoRedoManager());
        var cmd = new ArrayCommand(ctx);

        Assert.False(cmd.OnNumber(0));
        Assert.Contains("от 1", cmd.LastMessage);
        Assert.False(cmd.IsFinished);
    }

    [Fact]
    public void ProcessorHandlesArrayNumbersFromCommandLine()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(10, 0), White, "0") { IsSelected = true });

        var processor = new CommandProcessor();
        var result = processor.Process("ARRAY 2 3 50 0", ctx);

        Assert.Equal(CommandOutcome.Done, result.Outcome);
        Assert.Equal(6, doc.Entities.Count);
        Assert.Equal(5, result.Added);
    }

    [Fact]
    public void ProcessorArrayWithoutNumbersAsksForMore()
    {
        var doc = new CadDocument();
        var ctx = new CommandContext(doc, new UndoRedoManager());
        doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(10, 0), White, "0") { IsSelected = true });

        var result = new CommandProcessor().Process("AR 2 3", ctx);

        Assert.Equal(CommandOutcome.NeedsMorePoints, result.Outcome);
        Assert.Single(doc.Entities);
    }

    [Fact]
    public void ProcessorRejectsGarbageNumbersForArray()
    {
        var doc = new CadDocument();
        var ctx = new CommandContext(doc, new UndoRedoManager());
        var result = new CommandProcessor().Process("ARRAY два три", ctx);

        Assert.Equal(CommandOutcome.NoEffect, result.Outcome);
        Assert.Contains("разобрать числа", result.Message);
    }

    [Fact]
    public void ParseNumbersSplitsByWhitespace()
    {
        var numbers = CommandPoints.ParseNumbers("2 3 50,5 -10");
        Assert.NotNull(numbers);
        Assert.Equal(new[] { 2.0, 3.0, 50.5, -10.0 }, numbers!.ToArray());
        Assert.Empty(CommandPoints.ParseNumbers("")!);
        Assert.Null(CommandPoints.ParseNumbers("2 abc"));
    }
}