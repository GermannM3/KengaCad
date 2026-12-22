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

    // ---------- команды редактирования ----------

    private static LineEntity SelectLine(CadDocument doc, double x0, double y0, double x1, double y1)
    {
        var line = new LineEntity(new Point2D(x0, y0), new Point2D(x1, y1),
            CadColor.FromRgb(255, 255, 255), "0");
        doc.Entities.Add(line);
        line.IsSelected = true;
        return line;
    }

    [Fact]
    public void RotateCommandRotatesSelectedAroundCenter()
    {
        var (doc, history, ctx) = Ctx();
        var line = SelectLine(doc, 10, 0, 20, 0);

        var rotate = new RotateCommand(ctx);
        Assert.True(rotate.OnPoint(new Point2D(0, 0)));   // центр
        Assert.True(rotate.OnPoint(new Point2D(0, 10)));  // угол 90°

        var rotated = Assert.IsType<LineEntity>(doc.Entities[0]);
        // (10,0) после поворота на 90° -> (0,10)
        Assert.Equal(0, rotated.Start.X, 6);
        Assert.Equal(10, rotated.Start.Y, 6);
        Assert.True(history.CanUndo);

        history.Undo();
        var back = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(10, back.Start.X, 6);
        Assert.Equal(0, back.Start.Y, 6);
    }

    [Fact]
    public void RotateCommandWithoutSelectionFinishesWithMessage()
    {
        var (doc, _, ctx) = Ctx();
        var rotate = new RotateCommand(ctx);

        rotate.OnPoint(new Point2D(0, 0));
        Assert.False(rotate.OnPoint(new Point2D(0, 10)));
        Assert.True(rotate.IsFinished);
        Assert.Contains("Выделите", rotate.LastMessage);
        Assert.Empty(doc.Entities);
    }

    [Fact]
    public void ScaleCommandScalesSelected()
    {
        var (doc, _, ctx) = Ctx();
        SelectLine(doc, 0, 0, 10, 0);

        var scale = new ScaleCommand(ctx);
        scale.OnPoint(new Point2D(0, 0));      // база
        scale.OnPoint(new Point2D(100, 0));    // коэффициент 100/100 = 1 — без изменений

        var scaled = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(0, scaled.Start.X, 6);
        Assert.Equal(10, scaled.End.X, 6);

        // Второй раз: коэффициент x2 (расстояние 200 / 100)
        var scale2 = new ScaleCommand(ctx);
        scale2.OnPoint(new Point2D(0, 0));
        scale2.OnPoint(new Point2D(200, 0));

        var scaled2 = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(0, scaled2.Start.X, 6);
        Assert.Equal(20, scaled2.End.X, 6);
        Assert.Equal("Масштаб: x2.00", scale2.LastMessage);
    }

    [Fact]
    public void MirrorCommandMirrorsSelected()
    {
        var (doc, _, ctx) = Ctx();
        SelectLine(doc, 10, 0, 20, 0);

        // Ось — Y (через (0,0) и (0,100)): линия (10,0)-(20,0) уходит в (-10,0)-(-20,0).
        var mirror = new MirrorCommand(ctx);
        mirror.OnPoint(new Point2D(0, 0));
        mirror.OnPoint(new Point2D(0, 100));

        var mirrored = Assert.IsType<LineEntity>(doc.Entities[0]);
        Assert.Equal(-10, mirrored.Start.X, 6);
        Assert.Equal(0, mirrored.Start.Y, 6);
        Assert.Equal("Зеркало выполнено", mirror.LastMessage);
    }

    [Fact]
    public void TrimCommandTrimsLineAgainstBoundary()
    {
        var (doc, history, ctx) = Ctx();
        // Граница — вертикаль x=50; цель — горизонталь от 0 до 100.
        var boundary = new LineEntity(new Point2D(50, -10), new Point2D(50, 10),
            CadColor.FromRgb(255, 255, 255), "0");
        var target = new LineEntity(new Point2D(0, 0), new Point2D(100, 0),
            CadColor.FromRgb(255, 255, 255), "0");
        doc.Entities.Add(boundary);
        doc.Entities.Add(target);

        ctx.HitTest = point =>
        {
            if (Math.Abs(point.X - 50) < 1 && Math.Abs(point.Y) < 20) return boundary;
            if (Math.Abs(point.Y) < 1 && point.X >= 0 && point.X <= 100) return target;
            return null;
        };

        var trim = new TrimCommand(ctx);
        Assert.True(trim.OnPoint(new Point2D(50, 5)));    // граница
        Assert.True(trim.OnPoint(new Point2D(80, 0)));    // pick справа от пересечения

        // Пересечение с границей — (50,0); pickT=0.8 > 0.5, остаётся правая часть.
        var trimmed = Assert.IsType<LineEntity>(doc.Entities[1]);
        Assert.Equal(50, trimmed.Start.X, 6);
        Assert.Equal(100, trimmed.End.X, 6);
        Assert.Equal("Обрезка выполнена", trim.LastMessage);
        Assert.True(history.CanUndo);
    }

    [Fact]
    public void TrimCommandWithoutBoundaryFails()
    {
        var (doc, _, ctx) = Ctx();
        ctx.HitTest = _ => null;

        var trim = new TrimCommand(ctx);
        Assert.False(trim.OnPoint(new Point2D(10, 10)));
        Assert.Contains("граница не найдена", trim.LastMessage);
        Assert.Empty(doc.Entities);
    }

    [Fact]
    public void FilletCommandCreatesArcBetweenTwoLines()
    {
        var (doc, history, ctx) = Ctx();
        // Две перпендикулярные линии, Meeting в (0,0).
        var l1 = new LineEntity(new Point2D(0, 0), new Point2D(50, 0),
            CadColor.FromRgb(255, 255, 255), "0");
        var l2 = new LineEntity(new Point2D(0, 0), new Point2D(0, 50),
            CadColor.FromRgb(255, 255, 255), "0");
        doc.Entities.Add(l1);
        doc.Entities.Add(l2);

        ctx.HitTest = point =>
        {
            if (point.Y < 1 && point.X >= 0 && point.X <= 50) return l1;
            if (point.X < 1 && point.Y >= 0 && point.Y <= 50) return l2;
            return null;
        };

        var fillet = new FilletCommand(ctx);
        Assert.True(fillet.OnPoint(new Point2D(25, 0)));   // первая линия
        Assert.True(fillet.OnPoint(new Point2D(0, 25)));   // вторая линия
        Assert.True(fillet.OnPoint(new Point2D(20, 20)));  // радиус от угла

        var arc = Assert.IsType<ArcEntity>(Assert.Single(doc.Entities.Skip(2)));
        Assert.True(arc.Radius > 0);
        Assert.Contains("Скругление", fillet.LastMessage);
        Assert.True(history.CanUndo);
    }

    [Fact]
    public void FilletCommandCancelClearsState()
    {
        var (doc, _, ctx) = Ctx();
        ctx.HitTest = _ => null;

        var fillet = new FilletCommand(ctx);
        fillet.OnCancel();
        Assert.True(fillet.IsFinished);
        Assert.Empty(doc.Entities);
    }

    [Fact]
    public void RegistryKnowsEditCommands()
    {
        var registry = new CommandRegistry();
        var (_, _, ctx) = Ctx();

        foreach (var name in new[] { "ROTATE", "RO", "SCALE", "SC", "MIRROR", "MI", "TRIM", "TR", "EXTEND", "EX", "FILLET", "F" })
        {
            var request = registry.Parse(name, ctx);
            Assert.Equal(CommandKind.Interactive, request.Kind);
            Assert.NotNull(request.Command);
        }
    }

    // ---------- размерные команды ----------

    [Fact]
    public void DimLinearCommandNeedsThreePoints()
    {
        var (doc, history, ctx) = Ctx();
        var dim = new DimLinearCommand(ctx);

        Assert.True(dim.OnPoint(new Point2D(0, 0)));
        Assert.True(dim.OnPoint(new Point2D(100, 0)));
        Assert.False(dim.IsFinished);
        Assert.True(dim.OnPoint(new Point2D(50, 20)));

        var created = Assert.IsType<DimLinearEntity>(Assert.Single(doc.Entities));
        Assert.Equal(0, created.P1.X);
        Assert.Equal(100, created.P2.X);
        Assert.Equal(20, created.DimLinePoint.Y);
        Assert.True(history.CanUndo);
    }

    [Fact]
    public void DimLinearFromCommandLine()
    {
        var (doc, _, ctx) = Ctx();
        var processor = new CommandProcessor();

        var result = processor.Process("DIMLINEAR 0,0 100,0 50,20", ctx);

        Assert.Equal(CommandOutcome.Done, result.Outcome);
        Assert.IsType<DimLinearEntity>(Assert.Single(doc.Entities));
    }

    [Fact]
    public void DimRadiusCommandPicksCircleThenPosition()
    {
        var (doc, history, ctx) = Ctx();
        var circle = new CircleEntity(new Point2D(0, 0), 50,
            CadColor.FromRgb(255, 255, 255), "0");
        doc.Entities.Add(circle);

        ctx.HitTest = point => point.DistanceTo(new Point2D(0, 0)) < 60 ? circle : null;

        var dim = new DimRadiusCommand(ctx);
        Assert.True(dim.OnPoint(new Point2D(10, 10)));   // окружность
        Assert.True(dim.OnPoint(new Point2D(60, 60)));   // выноска

        var created = Assert.IsType<DimRadiusEntity>(doc.Entities[1]);
        Assert.Equal(50, created.Radius);
        Assert.Equal("Радиальный размер добавлен", dim.LastMessage);
        Assert.True(history.CanUndo);
    }

    [Fact]
    public void DimRadiusCommandRejectsNonCircle()
    {
        var (doc, _, ctx) = Ctx();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0),
            CadColor.FromRgb(255, 255, 255), "0");
        doc.Entities.Add(line);

        ctx.HitTest = _ => line;

        var dim = new DimRadiusCommand(ctx);
        Assert.False(dim.OnPoint(new Point2D(5, 0)));
        Assert.Contains("окружность", dim.LastMessage);
        Assert.Equal(1, doc.Entities.Count);
    }

    [Fact]
    public void TextCommandFromCoreCreatesText()
    {
        var (doc, history, ctx) = Ctx();
        var text = new TextCommand(ctx);

        text.OnPoint(new Point2D(10, 10));
        text.OnText("Размер");

        var created = Assert.IsType<TextEntity>(Assert.Single(doc.Entities));
        Assert.Equal("Размер", created.Text);
        Assert.True(history.CanUndo);
    }
}