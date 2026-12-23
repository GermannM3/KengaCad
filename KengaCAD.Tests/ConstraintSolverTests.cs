using System;
using System.Linq;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Тесты solver'а геометрических ограничений.
/// </summary>
public class ConstraintSolverTests
{
    [Fact]
    public void SolveWithNoConstraintsReturnsConverged()
    {
        var doc = new CadDocument();
        var solver = new ConstraintSolver();

        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(0, result.MaxError);
    }

    [Fact]
    public void HorizontalConstraintAlignsLineY()
    {
        var doc = new CadDocument();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 5));
        doc.Entities.Add(line);

        var constraint = new Constraint
        {
            Type = ConstraintType.Horizontal,
            Entity1Id = line.Id
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        Assert.Equal(0, line.End.Y, 3); // Y конца должен стать равен Y начала
    }

    [Fact]
    public void VerticalConstraintAlignsLineX()
    {
        var doc = new CadDocument();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(5, 10));
        doc.Entities.Add(line);

        var constraint = new Constraint
        {
            Type = ConstraintType.Vertical,
            Entity1Id = line.Id
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        Assert.Equal(0, line.End.X, 3); // X конца должен стать равен X начала
    }

    [Fact]
    public void ParallelConstraintAlignsLineDirections()
    {
        var doc = new CadDocument();
        var line1 = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        var line2 = new LineEntity(new Point2D(0, 5), new Point2D(10, 10)); // Не параллельна
        doc.Entities.Add(line1);
        doc.Entities.Add(line2);

        var constraint = new Constraint
        {
            Type = ConstraintType.Parallel,
            Entity1Id = line1.Id,
            Entity2Id = line2.Id
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);

        // Проверяем параллельность: направления должны совпадать
        var dir1 = (line1.End.X - line1.Start.X, line1.End.Y - line1.Start.Y);
        var dir2 = (line2.End.X - line2.Start.X, line2.End.Y - line2.Start.Y);
        double cross = dir1.Item1 * dir2.Item2 - dir1.Item2 * dir2.Item1;
        Assert.True(Math.Abs(cross) < 1e-3, "Линии должны быть параллельны");
    }

    [Fact]
    public void PerpendicularConstraintAlignsLines()
    {
        var doc = new CadDocument();
        var line1 = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        var line2 = new LineEntity(new Point2D(0, 5), new Point2D(5, 10)); // Не перпендикулярна
        doc.Entities.Add(line1);
        doc.Entities.Add(line2);

        var constraint = new Constraint
        {
            Type = ConstraintType.Perpendicular,
            Entity1Id = line1.Id,
            Entity2Id = line2.Id
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);

        // Проверяем перпендикулярность: dot product должен быть 0
        var dir1 = (line1.End.X - line1.Start.X, line1.End.Y - line1.Start.Y);
        var dir2 = (line2.End.X - line2.Start.X, line2.End.Y - line2.Start.Y);
        double dot = dir1.Item1 * dir2.Item1 + dir1.Item2 * dir2.Item2;
        Assert.True(Math.Abs(dot) < 1e-3, "Линии должны быть перпендикулярны");
    }

    [Fact]
    public void DistanceConstraintSetsDistance()
    {
        var doc = new CadDocument();
        var line1 = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        var line2 = new LineEntity(new Point2D(0, 5), new Point2D(10, 5));
        doc.Entities.Add(line1);
        doc.Entities.Add(line2);

        var constraint = new Constraint
        {
            Type = ConstraintType.Distance,
            Entity1Id = line1.Id,
            Entity2Id = line2.Id,
            Point1Index = PointIndex.Start,
            Point2Index = PointIndex.Start,
            Value = 20 // Расстояние 20 мм
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);

        double dist = line1.Start.DistanceTo(line2.Start);
        Assert.Equal(20, dist, 2);
    }

    [Fact]
    public void RadiusConstraintSetsCircleRadius()
    {
        var doc = new CadDocument();
        var circle = new CircleEntity(new Point2D(0, 0), 5);
        doc.Entities.Add(circle);

        var constraint = new Constraint
        {
            Type = ConstraintType.Radius,
            Entity1Id = circle.Id,
            Value = 10
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        Assert.Equal(10, circle.Radius, 3);
    }

    [Fact]
    public void EqualConstraintMakesLinesSameLength()
    {
        var doc = new CadDocument();
        var line1 = new LineEntity(new Point2D(0, 0), new Point2D(10, 0)); // Длина 10
        var line2 = new LineEntity(new Point2D(0, 5), new Point2D(5, 5)); // Длина 5
        doc.Entities.Add(line1);
        doc.Entities.Add(line2);

        var constraint = new Constraint
        {
            Type = ConstraintType.Equal,
            Entity1Id = line1.Id,
            Entity2Id = line2.Id
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);

        double len1 = line1.Start.DistanceTo(line1.End);
        double len2 = line2.Start.DistanceTo(line2.End);
        Assert.Equal(len1, len2, 2);
    }

    [Fact]
    public void EqualConstraintMakesCirclesSameRadius()
    {
        var doc = new CadDocument();
        var circle1 = new CircleEntity(new Point2D(0, 0), 10);
        var circle2 = new CircleEntity(new Point2D(20, 0), 5);
        doc.Entities.Add(circle1);
        doc.Entities.Add(circle2);

        var constraint = new Constraint
        {
            Type = ConstraintType.Equal,
            Entity1Id = circle1.Id,
            Entity2Id = circle2.Id
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        Assert.Equal(circle1.Radius, circle2.Radius, 3);
    }

    [Fact]
    public void CoincidentConstraintAlignsPoints()
    {
        var doc = new CadDocument();
        var line1 = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        var line2 = new LineEntity(new Point2D(5, 5), new Point2D(15, 5));
        doc.Entities.Add(line1);
        doc.Entities.Add(line2);

        var constraint = new Constraint
        {
            Type = ConstraintType.Coincident,
            Entity1Id = line1.Id,
            Entity2Id = line2.Id,
            Point1Index = PointIndex.End,
            Point2Index = PointIndex.Start
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        Assert.True(line1.End.DistanceTo(line2.Start) < 1e-3, "Точки должны совпадать");
    }

    [Fact]
    public void DisabledConstraintIsIgnored()
    {
        var doc = new CadDocument();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 5));
        doc.Entities.Add(line);

        var constraint = new Constraint
        {
            Type = ConstraintType.Horizontal,
            Entity1Id = line.Id,
            IsEnabled = false // Отключено
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        Assert.Equal(5, line.End.Y, 3); // Y не изменился — ограничение отключено
    }

    [Fact]
    public void AngleConstraintSetsAngleBetweenLines()
    {
        var doc = new CadDocument();
        var line1 = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        var line2 = new LineEntity(new Point2D(0, 5), new Point2D(5, 10)); // Угол 45°
        doc.Entities.Add(line1);
        doc.Entities.Add(line2);

        var constraint = new Constraint
        {
            Type = ConstraintType.Angle,
            Entity1Id = line1.Id,
            Entity2Id = line2.Id,
            Value = 90 // Угол 90°
        };
        doc.Constraints.Add(constraint);

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);

        // Проверяем угол
        var dir1 = (line1.End.X - line1.Start.X, line1.End.Y - line1.Start.Y);
        var dir2 = (line2.End.X - line2.Start.X, line2.End.Y - line2.Start.Y);
        double dot = dir1.Item1 * dir2.Item1 + dir1.Item2 * dir2.Item2;
        double cross = dir1.Item1 * dir2.Item2 - dir1.Item2 * dir2.Item1;
        double angleRad = Math.Atan2(cross, dot);
        double angleDeg = Math.Abs(angleRad * 180.0 / Math.PI);
        Assert.True(Math.Abs(angleDeg - 90) < 1, "Угол должен быть ~90°");
    }

    [Fact]
    public void ConstraintCollectionRemoveWorks()
    {
        var doc = new CadDocument();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        doc.Entities.Add(line);

        var constraint = new Constraint
        {
            Type = ConstraintType.Horizontal,
            Entity1Id = line.Id
        };
        doc.Constraints.Add(constraint);

        Assert.Equal(1, doc.Constraints.Count);

        bool removed = doc.Constraints.Remove(constraint.Id);

        Assert.True(removed);
        Assert.Equal(0, doc.Constraints.Count);
    }

    [Fact]
    public void ConstraintCollectionRemoveForEntityWorks()
    {
        var doc = new CadDocument();
        var line1 = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        var line2 = new LineEntity(new Point2D(0, 5), new Point2D(10, 5));
        doc.Entities.Add(line1);
        doc.Entities.Add(line2);

        doc.Constraints.Add(new Constraint { Type = ConstraintType.Horizontal, Entity1Id = line1.Id });
        doc.Constraints.Add(new Constraint { Type = ConstraintType.Horizontal, Entity1Id = line2.Id });
        doc.Constraints.Add(new Constraint { Type = ConstraintType.Parallel, Entity1Id = line1.Id, Entity2Id = line2.Id });

        Assert.Equal(3, doc.Constraints.Count);

        int removed = doc.Constraints.RemoveForEntity(line1.Id);

        Assert.Equal(2, removed); // Horizontal для line1 + Parallel
        Assert.Equal(1, doc.Constraints.Count);
    }

    [Fact]
    public void DocumentClearRemovesConstraints()
    {
        var doc = new CadDocument();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        doc.Entities.Add(line);
        doc.Constraints.Add(new Constraint { Type = ConstraintType.Horizontal, Entity1Id = line.Id });

        doc.Clear();

        Assert.Equal(0, doc.Constraints.Count);
        Assert.Equal(0, doc.Entities.Count);
    }

    [Fact]
    public void TangentLineCircleMovesCircleToTouch()
    {
        var doc = new CadDocument();
        // Линия вдоль X от (0,0) до (10,0); окружность с центром (5, 10), радиус 2 — не касается
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        var circle = new CircleEntity(new Point2D(5, 10), 2);
        doc.Entities.Add(line);
        doc.Entities.Add(circle);

        doc.Constraints.Add(new Constraint { Type = ConstraintType.Tangent, Entity1Id = line.Id, Entity2Id = circle.Id });

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        // Центр должен быть на расстоянии радиуса от линии: |Y| = 2
        Assert.Equal(2.0, Math.Abs(circle.Center.Y), 3);
        // X центра не меняется (движение только по нормали)
        Assert.Equal(5.0, circle.Center.X, 3);
    }

    [Fact]
    public void TangentCircleLineMovesLineToTouch()
    {
        var doc = new CadDocument();
        // Окружность в (0,0) радиусом 3; линия y=10 — не касается
        var circle = new CircleEntity(new Point2D(0, 0), 3);
        var line = new LineEntity(new Point2D(-5, 10), new Point2D(5, 10));
        doc.Entities.Add(circle);
        doc.Entities.Add(line);

        doc.Constraints.Add(new Constraint { Type = ConstraintType.Tangent, Entity1Id = circle.Id, Entity2Id = line.Id });

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        // Линия сдвинута перпендикулярно: расстояние от центра до линии = 3
        double dist = Math.Abs(line.Start.Y); // линия осталась горизонтальной
        Assert.Equal(3.0, dist, 3);
        // Направление линии не изменилось (сдвиг, не поворот)
        Assert.Equal(line.Start.X, line.End.X - 10, 3);
    }

    [Fact]
    public void TangentTwoCirclesExternalTouch()
    {
        var doc = new CadDocument();
        // Две окружности: r1=3 в (0,0), r2=2 в (0,100) — далеко друг от друга
        var c1 = new CircleEntity(new Point2D(0, 0), 3);
        var c2 = new CircleEntity(new Point2D(0, 100), 2);
        doc.Entities.Add(c1);
        doc.Entities.Add(c2);

        doc.Constraints.Add(new Constraint { Type = ConstraintType.Tangent, Entity1Id = c1.Id, Entity2Id = c2.Id });

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        // Внешнее касание: расстояние центров = r1 + r2 = 5
        double dist = c1.Center.DistanceTo(c2.Center);
        Assert.Equal(5.0, dist, 3);
        // Первая окружность не двигалась
        Assert.Equal(0.0, c1.Center.X, 6);
        Assert.Equal(0.0, c1.Center.Y, 6);
        // Вторая перемещена вдоль исходного направления (вниз по Y)
        Assert.Equal(0.0, c2.Center.X, 3);
        Assert.Equal(5.0, c2.Center.Y, 3);
    }

    [Fact]
    public void TangentAlreadySatisfyingStaysPut()
    {
        var doc = new CadDocument();
        // Окружность уже касается оси X: центр (5, 2), радиус 2
        var line = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        var circle = new CircleEntity(new Point2D(5, 2), 2);
        doc.Entities.Add(line);
        doc.Entities.Add(circle);

        doc.Constraints.Add(new Constraint { Type = ConstraintType.Tangent, Entity1Id = line.Id, Entity2Id = circle.Id });

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        // Позиции не изменились — ограничение уже выполнено
        Assert.Equal(5.0, circle.Center.X, 6);
        Assert.Equal(2.0, circle.Center.Y, 6);
    }

    [Fact]
    public void TangentTwoLinesReturnsZeroError()
    {
        var doc = new CadDocument();
        // Касание двух линий не определено — solver не должен падать и не двигает сущности
        var line1 = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        var line2 = new LineEntity(new Point2D(0, 5), new Point2D(10, 5));
        doc.Entities.Add(line1);
        doc.Entities.Add(line2);

        doc.Constraints.Add(new Constraint { Type = ConstraintType.Tangent, Entity1Id = line1.Id, Entity2Id = line2.Id });

        var solver = new ConstraintSolver();
        var result = solver.Solve(doc);

        Assert.True(result.Converged);
        Assert.Equal(0.0, result.MaxError, 6);
        // Линии не сдвинуты
        Assert.Equal(5.0, line2.Start.Y, 6);
        Assert.Equal(5.0, line2.End.Y, 6);
    }
}