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
}