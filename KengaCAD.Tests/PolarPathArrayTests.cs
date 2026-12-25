using System;
using System.Collections.Generic;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Круговой (POLARARRAY) и по траектории (PATHARRAY) массивы, а также
/// полный PEDIT: замкание и ширина полилинии.
/// </summary>
public class PolarPathArrayTests
{
    private static readonly CadColor White = CadColor.FromRgb(255, 255, 255);

    private static CircleEntity Circle(double x, double y, double r) =>
        new(new Point2D(x, y), r, White, "0");

    // ===================== Геометрия: круговой массив =====================

    [Fact]
    public void ArrayPolarCreatesCountMinusOneCopies()
    {
        var c = Circle(10, 0, 5);
        var copies = CadGeometry.ArrayPolar(c, new Point2D(0, 0), 4, 360);
        Assert.Equal(3, copies.Count);   // оригинал + 3 копии
        Assert.DoesNotContain(copies, cp => cp.Id == c.Id);
    }

    [Fact]
    public void ArrayPolarFullCirclePlacesCopiesOnCircle()
    {
        // Круг на радиусе 10 от (0,0), 4 элемента на 360° → шаг 90°.
        var c = Circle(10, 0, 5);
        var copies = CadGeometry.ArrayPolar(c, new Point2D(0, 0), 4, 360);

        // Копии должны лежать на окружности радиуса 10 вокруг центра.
        foreach (var cp in copies.OfType<CircleEntity>())
        {
            double r = Math.Sqrt(cp.Center.X * cp.Center.X + cp.Center.Y * cp.Center.Y);
            Assert.Equal(10, r, 3);
        }
        // Одна из копий — на (0,10) (поворот на 90°).
        Assert.Contains(copies, cp => cp is CircleEntity cc &&
            Math.Abs(cc.Center.X) < 1e-6 && Math.Abs(cc.Center.Y - 10) < 1e-6);
    }

    [Fact]
    public void ArrayPolarPartialFillUsesCountMinusOneStep()
    {
        // Заполнение 90° на 3 элемента → шаг 45° (i=1:45°, i=2:90°).
        var c = Circle(10, 0, 5);
        var copies = CadGeometry.ArrayPolar(c, new Point2D(0, 0), 3, 90);
        Assert.Equal(2, copies.Count);
        Assert.All(copies.OfType<CircleEntity>(), cc =>
        {
            double ang = Math.Atan2(cc.Center.Y, cc.Center.X) * 180 / Math.PI;
            Assert.True(ang > 0 && ang <= 90 + 1e-6, $"угол {ang} вне (0;90]");
        });
    }

    [Fact]
    public void ArrayPolarSingleElementReturnsNothing()
    {
        var c = Circle(10, 0, 5);
        Assert.Empty(CadGeometry.ArrayPolar(c, new Point2D(0, 0), 1, 360));
    }

    // ===================== Геометрия: путь =====================

    [Fact]
    public void PathLengthSumsSegments()
    {
        var path = new List<Point2D> { new(0, 0), new(100, 0), new(100, 100) };
        Assert.Equal(200, CadGeometry.PathLength(path), 6);
    }

    [Fact]
    public void PointOnPathAtStartAndMidAndEnd()
    {
        var path = new List<Point2D> { new(0, 0), new(100, 0), new(100, 100) };

        var (p0, a0) = CadGeometry.PointOnPath(path, 0);
        Assert.Equal(0, p0.X, 6);
        Assert.Equal(0, p0.Y, 6);
        Assert.Equal(0, a0, 6);   // вдоль +X

        var (p1, _) = CadGeometry.PointOnPath(path, 100);
        Assert.Equal(100, p1.X, 6);
        Assert.Equal(0, p1.Y, 6);

        var (p2, a2) = CadGeometry.PointOnPath(path, 200);
        Assert.Equal(100, p2.X, 6);
        Assert.Equal(100, p2.Y, 6);
        Assert.Equal(Math.PI / 2, a2, 6);   // вдоль +Y
    }

    [Fact]
    public void ArrayAlongPathCreatesRequestedCopies()
    {
        var path = new List<Point2D> { new(0, 0), new(100, 0), new(100, 100) };
        var c = Circle(0, 0, 5);
        var copies = CadGeometry.ArrayAlongPath(c, path, 3);
        Assert.Equal(3, copies.Count);
        // Копии в разных позициях.
        var centers = copies.OfType<CircleEntity>().Select(cc => (cc.Center.X, cc.Center.Y)).ToList();
        Assert.Equal(3, centers.Distinct().Count());
    }

    // ===================== Команды =====================

    [Fact]
    public void PolarArrayCommandAppliesInOneUndoStep()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var circle = Circle(10, 0, 5);
        circle.IsSelected = true;
        doc.Entities.Add(circle);

        var cmd = new PolarArrayCommand(ctx);
        cmd.OnPoint(new Point2D(0, 0));    // центр
        Assert.True(cmd.OnNumber(4));      // число элементов
        Assert.False(cmd.IsFinished);
        Assert.True(cmd.OnNumber(360));    // угол

        Assert.True(cmd.IsFinished);
        Assert.Equal(4, doc.Entities.Count);   // оригинал + 3 копии
        Assert.Contains("Круговой массив", cmd.LastMessage);

        history.Undo();
        Assert.Single(doc.Entities);
    }

    [Fact]
    public void PolarArrayCommandPicksSourceByClickWhenNothingSelected()
    {
        var doc = new CadDocument();
        var ctx = new CommandContext(doc, new UndoRedoManager());
        var circle = Circle(10, 0, 5);
        doc.Entities.Add(circle);
        ctx.HitTest = _ => circle;

        var cmd = new PolarArrayCommand(ctx);
        cmd.OnPoint(new Point2D(10, 0));   // клик по объекту → источник
        Assert.True(circle.IsSelected);
        cmd.OnPoint(new Point2D(0, 0));    // центр
        cmd.OnNumber(4);
        cmd.OnNumber(360);
        Assert.True(cmd.IsFinished);
        Assert.Equal(4, doc.Entities.Count);
    }

    [Fact]
    public void PathArrayCommandAppliesInOneUndoStep()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var circle = Circle(0, 0, 5);
        circle.IsSelected = true;
        doc.Entities.Add(circle);
        var path = new PolylineEntity(new[] { new Point2D(0, 0), new(100, 0), new(100, 100) }, White, "0");
        doc.Entities.Add(path);
        ctx.HitTest = p => path;   // клик по пути

        var cmd = new PathArrayCommand(ctx);
        cmd.OnPoint(new Point2D(50, 0));   // клик по полилинии-пути
        Assert.True(cmd.OnNumber(3));      // число копий

        Assert.True(cmd.IsFinished);
        // оригинал (круг + полилиния) + 3 копии круга
        Assert.Equal(5, doc.Entities.Count);
        Assert.Contains("Массив по траектории", cmd.LastMessage);

        history.Undo();
        Assert.Equal(2, doc.Entities.Count);
    }

    [Fact]
    public void PathArrayCommandRejectsNonPolylinePath()
    {
        var doc = new CadDocument();
        var ctx = new CommandContext(doc, new UndoRedoManager());
        var circle = Circle(0, 0, 5);
        circle.IsSelected = true;
        doc.Entities.Add(circle);
        var line = new LineEntity(new Point2D(0, 0), new Point2D(100, 0), White, "0");
        doc.Entities.Add(line);
        ctx.HitTest = _ => line;   // путь — не полилиния

        var cmd = new PathArrayCommand(ctx);
        Assert.False(cmd.OnPoint(new Point2D(50, 0)));
        Assert.Contains("полилинией", cmd.LastMessage);
    }

    // ===================== Полный PEDIT: Close + Width =====================

    [Fact]
    public void PeditCloseTogglesIsClosed()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var poly = new PolylineEntity(new[] { new Point2D(0, 0), new(100, 0), new(100, 100) }, White, "0")
        {
            IsSelected = true
        };
        doc.Entities.Add(poly);

        var cmd = new PeditCommand(ctx);
        Assert.True(cmd.OnEnter());   // замкнуть
        // EditEntityCommand подменяет объект в документе: проверяем документ, а не исходную ссылку.
        var closed = Assert.IsType<PolylineEntity>(Assert.Single(doc.Entities));
        Assert.True(closed.IsClosed);
        Assert.Contains("замкнута", cmd.LastMessage);

        history.Undo();
        var reopened = Assert.IsType<PolylineEntity>(Assert.Single(doc.Entities));
        Assert.False(reopened.IsClosed);
    }

    [Fact]
    public void PeditWidthSetsPolylineWidth()
    {
        var doc = new CadDocument();
        var history = new UndoRedoManager();
        var ctx = new CommandContext(doc, history);
        var poly = new PolylineEntity(new[] { new Point2D(0, 0), new(100, 0) }, White, "0")
        {
            IsSelected = true
        };
        doc.Entities.Add(poly);

        var cmd = new PeditCommand(ctx);
        Assert.True(cmd.OnNumber(5));   // ширина 5 мм
        var edited = Assert.IsType<PolylineEntity>(Assert.Single(doc.Entities));
        Assert.Equal(5, edited.Width, 6);
        Assert.Contains("ширина", cmd.LastMessage);

        history.Undo();
        var back = Assert.IsType<PolylineEntity>(Assert.Single(doc.Entities));
        Assert.Equal(0, back.Width, 6);
    }

    [Fact]
    public void PeditWidthRejectsNegative()
    {
        var doc = new CadDocument();
        var ctx = new CommandContext(doc, new UndoRedoManager());
        var poly = new PolylineEntity(new[] { new Point2D(0, 0), new(100, 0) }, White, "0") { IsSelected = true };
        doc.Entities.Add(poly);

        var cmd = new PeditCommand(ctx);
        Assert.False(cmd.OnNumber(-1));
        Assert.Equal(0, poly.Width, 6);
    }

    // ===================== Сериализация ширины =====================

    [Fact]
    public void PolylineWidthRoundTrip()
    {
        var doc = new CadDocument();
        doc.Entities.Add(new PolylineEntity(
            new[] { new Point2D(0, 0), new(10, 0), new(10, 10) }, White, "0", false, 7.5));

        var json = DocumentSerializer.Serialize(doc);
        var restored = DocumentSerializer.Deserialize(json);
        var pl = Assert.IsType<PolylineEntity>(Assert.Single(restored.Entities));
        Assert.Equal(7.5, pl.Width, 6);
        Assert.False(pl.IsClosed);
    }

    [Fact]
    public void RegistryKnowsPolarAndPathArray()
    {
        var reg = new CommandRegistry();
        Assert.True(reg.IsKnown("POLARARRAY"));
        Assert.True(reg.IsKnown("PA"));
        Assert.True(reg.IsKnown("PATHARRAY"));
        Assert.True(reg.IsKnown("PATH"));
    }
}