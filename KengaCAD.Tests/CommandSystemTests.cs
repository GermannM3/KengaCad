using System;
using System.Collections.Generic;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Командная система ядра: реестр, интерактивные команды, разбор строки.
/// Всё без окна — это и есть смысл выноса логики из MainWindow.
/// </summary>
public class CommandSystemTests
{
    private static (CadDocument doc, UndoRedoManager history, CommandContext ctx) Ctx()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        return (doc, history, new CommandContext(doc, history));
    }

    // ---------- разбор точек ----------

    [Theory]
    [InlineData("0,0 100,0", 2)]
    [InlineData("0 0 100 0", 2)]
    [InlineData("10,20;30,40", 2)]
    [InlineData("5,5", 1)]
    [InlineData("", 0)]
    public void ParsePointsAcceptsCommonSeparators(string text, int expected)
    {
        var points = CommandPoints.Parse(text);
        Assert.NotNull(points);
        Assert.Equal(expected, points!.Count);
    }

    [Theory]
    [InlineData("0,0 100")]     // нечётное количество чисел
    [InlineData("abc")]        // не числа
    [InlineData("0,0 100,x")]
    public void ParsePointsRejectsGarbage(string text)
    {
        Assert.Null(CommandPoints.Parse(text));
    }

    [Fact]
    public void ParsePointsKeepsOrder()
    {
        var points = CommandPoints.Parse("1,2 3,4")!;
        Assert.Equal(1, points[0].X);
        Assert.Equal(2, points[0].Y);
        Assert.Equal(3, points[1].X);
        Assert.Equal(4, points[1].Y);
    }

    // ---------- реестр ----------

    [Theory]
    [InlineData("LINE")]
    [InlineData("L")]
    [InlineData("line")]
    [InlineData("CIRCLE")]
    [InlineData("C")]
    [InlineData("POLYLINE")]
    [InlineData("PL")]
    [InlineData("ARC")]
    [InlineData("RECTANGLE")]
    [InlineData("REC")]
    [InlineData("TEXT")]
    [InlineData("MOVE")]
    [InlineData("M")]
    [InlineData("COPY")]
    [InlineData("CO")]
    public void RegistryKnowsNamesAndAliases(string name)
    {
        var registry = new CommandRegistry();
        var (_, _, ctx) = Ctx();

        var request = registry.Parse(name, ctx);

        Assert.Equal(CommandKind.Interactive, request.Kind);
        Assert.NotNull(request.Command);
    }

    [Fact]
    public void RegistryReportsUnknownCommand()
    {
        var registry = new CommandRegistry();
        var (_, _, ctx) = Ctx();

        var request = registry.Parse("BLEND", ctx);

        Assert.Equal(CommandKind.Unknown, request.Kind);
        Assert.Contains("BLEND", request.Error);
    }

    [Fact]
    public void RegistrySplitsArguments()
    {
        var registry = new CommandRegistry();
        var (_, _, ctx) = Ctx();

        var request = registry.Parse("LINE 0,0 100,50", ctx);

        Assert.Equal("LINE", request.Name);
        Assert.Equal("0,0 100,50", request.Arguments);
    }

    // ---------- интерактивные команды ----------

    [Fact]
    public void LineCommandCreatesLineAfterTwoPoints()
    {
        var (doc, history, ctx) = Ctx();
        var line = new LineCommand(ctx);

        Assert.True(line.OnPoint(new Point2D(0, 0)));
        Assert.False(line.IsFinished);
        Assert.True(line.OnPoint(new Point2D(100, 0)));
        Assert.True(line.IsFinished);

        Assert.Single(doc.Entities);
        var created = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(0, created.Start.X);
        Assert.Equal(100, created.End.X);
        Assert.True(history.CanUndo);
    }

    [Fact]
    public void CircleCommandRejectsZeroRadius()
    {
        var (doc, _, ctx) = Ctx();
        var circle = new CircleCommand(ctx);

        Assert.True(circle.OnPoint(new Point2D(0, 0)));
        Assert.False(circle.OnPoint(new Point2D(0, 0)));
        Assert.Empty(doc.Entities);
        Assert.False(circle.IsFinished);
    }

    [Fact]
    public void RectangleCommandRejectsDegenerate()
    {
        var (doc, _, ctx) = Ctx();
        var rect = new RectangleCommand(ctx);

        rect.OnPoint(new Point2D(0, 0));
        Assert.False(rect.OnPoint(new Point2D(100, 0)));
        Assert.Empty(doc.Entities);
        Assert.True(rect.OnPoint(new Point2D(100, 50)));
        Assert.Single(doc.Entities);
    }

    [Fact]
    public void PolylineCommandClosesOnFirstPoint()
    {
        var (doc, _, ctx) = Ctx();
        var poly = new PolylineCommand(ctx);

        poly.OnPoint(new Point2D(0, 0));
        poly.OnPoint(new Point2D(100, 0));
        poly.OnPoint(new Point2D(100, 100));
        poly.OnPoint(new Point2D(0, 0));

        var created = Assert.IsType<PolylineEntity>(Assert.Single(doc.Entities));
        Assert.True(created.IsClosed);
        Assert.Equal(3, created.Points.Count);
    }

    [Fact]
    public void PolylineCommandEnterFinishesOpen()
    {
        var (doc, _, ctx) = Ctx();
        var poly = new PolylineCommand(ctx);

        poly.OnPoint(new Point2D(0, 0));
        poly.OnPoint(new Point2D(10, 0));
        poly.OnEnter();

        var created = Assert.IsType<PolylineEntity>(Assert.Single(doc.Entities));
        Assert.False(created.IsClosed);
    }

    [Fact]
    public void PolylineCommandEnterWithOnePointCreatesNothing()
    {
        var (doc, _, ctx) = Ctx();
        var poly = new PolylineCommand(ctx);

        poly.OnPoint(new Point2D(0, 0));
        poly.OnEnter();

        Assert.Empty(doc.Entities);
        Assert.True(poly.IsFinished);
    }

    [Fact]
    public void ArcCommandNeedsThreePointsAndRejectsCollinear()
    {
        var (doc, _, ctx) = Ctx();
        var arc = new ArcCommand(ctx);

        Assert.True(arc.OnPoint(new Point2D(0, 0)));
        Assert.True(arc.OnPoint(new Point2D(50, 50)));
        Assert.False(arc.OnPoint(new Point2D(100, 100)));
        Assert.Empty(doc.Entities);
        Assert.True(arc.IsFinished);
    }

    [Fact]
    public void TextCommandWaitsForString()
    {
        var (doc, _, ctx) = Ctx();
        var text = new TextCommand(ctx);

        text.OnPoint(new Point2D(10, 10));
        Assert.Empty(doc.Entities);
        text.OnText("Привет");

        var created = Assert.IsType<TextEntity>(Assert.Single(doc.Entities));
        Assert.Equal("Привет", created.Text);
        Assert.Equal(10, created.Position.X);
    }

    [Fact]
    public void MoveCommandMovesSelected()
    {
        var (doc, _, ctx) = Ctx();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0),
            CadColor.FromRgb(255, 255, 255), "0");
        doc.Entities.Add(line);
        line.IsSelected = true;

        var move = new MoveCommand(ctx);
        move.OnPoint(new Point2D(0, 0));
        move.OnPoint(new Point2D(5, 5));

        var moved = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(5, moved.Start.X);
        Assert.Equal(5, moved.Start.Y);
    }

    [Fact]
    public void CopyCommandDuplicatesSelected()
    {
        var (doc, _, ctx) = Ctx();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0),
            CadColor.FromRgb(255, 255, 255), "0");
        doc.Entities.Add(line);
        line.IsSelected = true;

        var copy = new CopyCommand(ctx);
        copy.OnPoint(new Point2D(0, 0));
        copy.OnPoint(new Point2D(20, 0));

        Assert.Equal(2, doc.Entities.Count);
        Assert.NotSame(line, doc.Entities[1]);
        Assert.Equal(20, Assert.IsType<LineEntity>(doc.Entities[1]).Start.X);
    }

    [Fact]
    public void MoveWithoutSelectionDoesNothing()
    {
        var (doc, _, ctx) = Ctx();
        var move = new MoveCommand(ctx);

        move.OnPoint(new Point2D(0, 0));
        Assert.False(move.OnPoint(new Point2D(5, 5)));
        Assert.Empty(doc.Entities);
    }

    [Fact]
    public void CommandsUseContextLayerAndColor()
    {
        var (doc, _, ctx) = Ctx();
        ctx.Layer = "Контур";
        ctx.Color = CadColor.FromRgb(255, 0, 0);

        var line = new LineCommand(ctx);
        line.OnPoint(new Point2D(0, 0));
        line.OnPoint(new Point2D(10, 0));

        var created = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal("Контур", created.Layer);
        Assert.Equal(CadColor.FromRgb(255, 0, 0), created.Color);
    }

    [Fact]
    public void CancelDropsUnfinishedCommand()
    {
        var (doc, _, ctx) = Ctx();
        var poly = new PolylineCommand(ctx);
        poly.OnPoint(new Point2D(0, 0));
        poly.OnPoint(new Point2D(10, 0));

        poly.OnCancel();

        Assert.Empty(doc.Entities);
        Assert.Empty(poly.Points);
        Assert.True(poly.IsFinished);
    }

    // ---------- процессор строки ----------

    [Fact]
    public void ProcessorCreatesLineFromText()
    {
        var (doc, _, ctx) = Ctx();
        var processor = new CommandProcessor();

        var result = processor.Process("LINE 0,0 100,0", ctx);

        Assert.Equal(CommandOutcome.Done, result.Outcome);
        Assert.Single(doc.Entities);
        Assert.Equal(1, result.Added);
    }

    [Fact]
    public void ProcessorHandlesAliasesAndSpaces()
    {
        var (doc, _, ctx) = Ctx();
        var processor = new CommandProcessor();

        Assert.Equal(CommandOutcome.Done, processor.Process("L 0 0 100 0", ctx).Outcome);
        Assert.Single(doc.Entities);
    }

    [Fact]
    public void ProcessorReportsBadPoints()
    {
        var (doc, _, ctx) = Ctx();
        var processor = new CommandProcessor();

        var result = processor.Process("LINE abc", ctx);

        Assert.Equal(CommandOutcome.NoEffect, result.Outcome);
        Assert.Empty(doc.Entities);
    }

    [Fact]
    public void ProcessorReportsUnknownCommand()
    {
        var (_, _, ctx) = Ctx();
        var processor = new CommandProcessor();

        var result = processor.Process("BLEND", ctx);

        Assert.Equal(CommandOutcome.Unknown, result.Outcome);
    }

    [Fact]
    public void ProcessorCreatesArcFromText()
    {
        var (doc, _, ctx) = Ctx();
        var processor = new CommandProcessor();

        var result = processor.Process("ARC 0,0 50,50 100,0", ctx);

        Assert.Equal(CommandOutcome.Done, result.Outcome);
        Assert.IsType<ArcEntity>(Assert.Single(doc.Entities));
    }

    [Fact]
    public void ProcessorMoveMovesSelected()
    {
        var (doc, _, ctx) = Ctx();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0),
            CadColor.FromRgb(255, 255, 255), "0");
        doc.Entities.Add(line);
        line.IsSelected = true;

        var processor = new CommandProcessor();
        var result = processor.Process("MOVE 0,0 5,5", ctx);

        Assert.Equal(CommandOutcome.NoEffect, result.Outcome); // перемещение не добавляет сущностей
        Assert.Equal(5, Assert.IsType<LineEntity>(doc.Entities[0]).Start.X);
    }

    [Fact]
    public void ProcessorUndoIsImmediate()
    {
        var registry = new CommandRegistry().MarkImmediate("UNDO", "U");
        var (_, _, ctx) = Ctx();
        var processor = new CommandProcessor(registry);

        var result = processor.Process("UNDO", ctx);

        Assert.Equal(CommandKind.Immediate, registry.Parse("UNDO", ctx).Kind);
        Assert.Equal(CommandOutcome.Done, result.Outcome);
    }

    [Fact]
    public void UndoRedoOfCommandCreatedEntity()
    {
        var (doc, history, ctx) = Ctx();
        var processor = new CommandProcessor();
        processor.Process("LINE 0,0 100,0", ctx);

        history.Undo();
        Assert.Empty(doc.Entities);

        history.Redo();
        Assert.Single(doc.Entities);
    }
}