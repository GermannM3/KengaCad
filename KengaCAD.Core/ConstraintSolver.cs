using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Core;

/// <summary>
/// Solver геометрических ограничений для параметрического эскиза.
/// Итеративно подгоняет сущности под ограничения (проекторный метод).
/// </summary>
public class ConstraintSolver
{
    /// <summary>Максимальное количество итераций.</summary>
    public int MaxIterations { get; set; } = 100;

    /// <summary>Допуск сходимости (мм для Distance, градусы для Angle).</summary>
    public double Tolerance { get; set; } = 1e-6;

    /// <summary>
    /// Результат решения: сошёлся ли solver, количество итераций, максимальная ошибка.
    /// </summary>
    public class SolveResult
    {
        public bool Converged { get; set; }
        public int Iterations { get; set; }
        public double MaxError { get; set; }
        public string? Message { get; set; }
    }

    /// <summary>
    /// Разрешить ограничения документа. Изменяет сущности на месте.
    /// </summary>
    /// <param name="document">Документ с сущностями и ограничениями.</param>
    /// <returns>Результат решения.</returns>
    public SolveResult Solve(CadDocument document)
    {
        if (document == null)
            throw new ArgumentNullException(nameof(document));

        var constraints = document.Constraints.All.Where(c => c.IsEnabled).ToList();
        if (constraints.Count == 0)
        {
            return new SolveResult { Converged = true, Iterations = 0, MaxError = 0 };
        }

        double maxError = 0;
        for (int iteration = 0; iteration < MaxIterations; iteration++)
        {
            maxError = 0;

            foreach (var constraint in constraints)
            {
                double error = ApplyConstraint(document, constraint);
                maxError = Math.Max(maxError, error);
            }

            if (maxError < Tolerance)
            {
                return new SolveResult
                {
                    Converged = true,
                    Iterations = iteration + 1,
                    MaxError = maxError
                };
            }
        }

        return new SolveResult
        {
            Converged = false,
            Iterations = MaxIterations,
            MaxError = maxError,
            Message = $"Не сошлось за {MaxIterations} итераций (ошибка {maxError:F6})"
        };
    }

    /// <summary>
    /// Применить одно ограничение к документу. Возвращает ошибку (нарушение ограничения).
    /// </summary>
    private double ApplyConstraint(CadDocument document, Constraint constraint)
    {
        var entity1 = document.Entities.FirstOrDefault(e => e.Id == constraint.Entity1Id);
        if (entity1 == null) return 0; // Сущность удалена — ограничение игнорируется

        CadEntity? entity2 = null;
        if (constraint.Entity2Id.HasValue)
        {
            entity2 = document.Entities.FirstOrDefault(e => e.Id == constraint.Entity2Id.Value);
            if (entity2 == null) return 0;
        }

        return constraint.Type switch
        {
            ConstraintType.Coincident => ApplyCoincident(document, entity1, entity2, constraint),
            ConstraintType.Parallel => ApplyParallel(entity1, entity2),
            ConstraintType.Perpendicular => ApplyPerpendicular(entity1, entity2),
            ConstraintType.Horizontal => ApplyHorizontal(entity1),
            ConstraintType.Vertical => ApplyVertical(entity1),
            ConstraintType.Distance => ApplyDistance(document, entity1, entity2, constraint),
            ConstraintType.Angle => ApplyAngle(entity1, entity2, constraint),
            ConstraintType.Radius => ApplyRadius(entity1, constraint),
            ConstraintType.Equal => ApplyEqual(entity1, entity2),
            ConstraintType.Tangent => ApplyTangent(entity1, entity2), // TODO: упрощённо
            _ => 0
        };
    }

    /// <summary>
    /// Coincident: две точки совпадают. Подвигаем вторую точку к первой.
    /// </summary>
    private double ApplyCoincident(CadDocument document, CadEntity entity1, CadEntity? entity2, Constraint constraint)
    {
        if (entity2 == null || !constraint.Point1Index.HasValue || !constraint.Point2Index.HasValue)
            return 0;

        var p1 = GetPoint(entity1, constraint.Point1Index.Value);
        var p2 = GetPoint(entity2, constraint.Point2Index.Value);
        if (p1 == null || p2 == null) return 0;

        double error = p1.Value.DistanceTo(p2.Value);

        // Подвигаем точку entity2 к точке entity1
        SetPoint(entity2, constraint.Point2Index.Value, p1.Value);

        return error;
    }

    /// <summary>
    /// Parallel: две линии параллельны. Подравниваем направление второй линии к первой.
    /// </summary>
    private double ApplyParallel(CadEntity entity1, CadEntity? entity2)
    {
        if (entity2 == null) return 0;
        if (entity1 is not LineEntity line1 || entity2 is not LineEntity line2)
            return 0; // Пока поддерживаем только линии

        var dir1 = (line1.End.X - line1.Start.X, line1.End.Y - line1.Start.Y);
        var dir2 = (line2.End.X - line2.Start.X, line2.End.Y - line2.Start.Y);

        double len1 = Math.Sqrt(dir1.Item1 * dir1.Item1 + dir1.Item2 * dir1.Item2);
        double len2 = Math.Sqrt(dir2.Item1 * dir2.Item1 + dir2.Item2 * dir2.Item2);
        if (len1 < 1e-9 || len2 < 1e-9) return 0;

        // Нормализуем
        dir1 = (dir1.Item1 / len1, dir1.Item2 / len1);
        dir2 = (dir2.Item1 / len2, dir2.Item2 / len2);

        // Угол между направлениями
        double dot = dir1.Item1 * dir2.Item1 + dir1.Item2 * dir2.Item2;
        double cross = dir1.Item1 * dir2.Item2 - dir1.Item2 * dir2.Item1;
        double angle = Math.Atan2(Math.Abs(cross), dot);

        // Подравниваем направление line2 к line1
        double midX = (line2.Start.X + line2.End.X) / 2;
        double midY = (line2.Start.Y + line2.End.Y) / 2;
        double halfLen = len2 / 2;
        line2.Start = new Point2D(midX - dir1.Item1 * halfLen, midY - dir1.Item2 * halfLen);
        line2.End = new Point2D(midX + dir1.Item1 * halfLen, midY + dir1.Item2 * halfLen);

        return angle; // Угол в радианах как мера ошибки
    }

    /// <summary>
    /// Perpendicular: две линии перпендикулярны.
    /// </summary>
    private double ApplyPerpendicular(CadEntity entity1, CadEntity? entity2)
    {
        if (entity2 == null) return 0;
        if (entity1 is not LineEntity line1 || entity2 is not LineEntity line2)
            return 0;

        var dir1 = (line1.End.X - line1.Start.X, line1.End.Y - line1.Start.Y);
        var dir2 = (line2.End.X - line2.Start.X, line2.End.Y - line2.Start.Y);

        double len1 = Math.Sqrt(dir1.Item1 * dir1.Item1 + dir1.Item2 * dir1.Item2);
        double len2 = Math.Sqrt(dir2.Item1 * dir2.Item1 + dir2.Item2 * dir2.Item2);
        if (len1 < 1e-9 || len2 < 1e-9) return 0;

        dir1 = (dir1.Item1 / len1, dir1.Item2 / len1);
        dir2 = (dir2.Item1 / len2, dir2.Item2 / len2);

        double dot = dir1.Item1 * dir2.Item1 + dir1.Item2 * dir2.Item2;
        double error = Math.Abs(dot); // Должно быть 0 для перпендикуляров

        // Подравниваем line2 к перпендикуляру line1
        double perpX = -dir1.Item2;
        double perpY = dir1.Item1;
        double midX = (line2.Start.X + line2.End.X) / 2;
        double midY = (line2.Start.Y + line2.End.Y) / 2;
        double halfLen = len2 / 2;
        line2.Start = new Point2D(midX - perpX * halfLen, midY - perpY * halfLen);
        line2.End = new Point2D(midX + perpX * halfLen, midY + perpY * halfLen);

        return error;
    }

    /// <summary>
    /// Horizontal: линия горизонтальна. Подравниваем Y-координату конца к началу.
    /// </summary>
    private double ApplyHorizontal(CadEntity entity1)
    {
        if (entity1 is not LineEntity line) return 0;

        double error = Math.Abs(line.End.Y - line.Start.Y);
        line.End = new Point2D(line.End.X, line.Start.Y);
        return error;
    }

    /// <summary>
    /// Vertical: линия вертикальна. Подравниваем X-координату конца к началу.
    /// </summary>
    private double ApplyVertical(CadEntity entity1)
    {
        if (entity1 is not LineEntity line) return 0;

        double error = Math.Abs(line.End.X - line.Start.X);
        line.End = new Point2D(line.Start.X, line.End.Y);
        return error;
    }

    /// <summary>
    /// Distance: расстояние между точками. Подвигаем вторую точку к первой на заданном расстоянии.
    /// </summary>
    private double ApplyDistance(CadDocument document, CadEntity entity1, CadEntity? entity2, Constraint constraint)
    {
        if (entity2 == null || !constraint.Point1Index.HasValue || !constraint.Point2Index.HasValue || !constraint.Value.HasValue)
            return 0;

        var p1 = GetPoint(entity1, constraint.Point1Index.Value);
        var p2 = GetPoint(entity2, constraint.Point2Index.Value);
        if (p1 == null || p2 == null) return 0;

        double currentDist = p1.Value.DistanceTo(p2.Value);
        double targetDist = constraint.Value.Value;
        double error = Math.Abs(currentDist - targetDist);

        // Подвигаем p2 вдоль направления p1→p2 на targetDist
        double dx = p2.Value.X - p1.Value.X;
        double dy = p2.Value.Y - p1.Value.Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist < 1e-9)
        {
            // Точки совпадают — задаём направление по X
            dx = 1;
            dy = 0;
            dist = 1;
        }

        double newX = p1.Value.X + dx / dist * targetDist;
        double newY = p1.Value.Y + dy / dist * targetDist;
        SetPoint(entity2, constraint.Point2Index.Value, new Point2D(newX, newY));

        return error;
    }

    /// <summary>
    /// Angle: угол между двумя линиями (в градусах).
    /// </summary>
    private double ApplyAngle(CadEntity entity1, CadEntity? entity2, Constraint constraint)
    {
        if (entity2 == null || !constraint.Value.HasValue) return 0;
        if (entity1 is not LineEntity line1 || entity2 is not LineEntity line2) return 0;

        var dir1 = (line1.End.X - line1.Start.X, line1.End.Y - line1.Start.Y);
        var dir2 = (line2.End.X - line2.Start.X, line2.End.Y - line2.Start.Y);

        double len1 = Math.Sqrt(dir1.Item1 * dir1.Item1 + dir1.Item2 * dir1.Item2);
        double len2 = Math.Sqrt(dir2.Item1 * dir2.Item1 + dir2.Item2 * dir2.Item2);
        if (len1 < 1e-9 || len2 < 1e-9) return 0;

        dir1 = (dir1.Item1 / len1, dir1.Item2 / len1);
        dir2 = (dir2.Item1 / len2, dir2.Item2 / len2);

        double dot = dir1.Item1 * dir2.Item1 + dir1.Item2 * dir2.Item2;
        double cross = dir1.Item1 * dir2.Item2 - dir1.Item2 * dir2.Item1;
        double currentAngleRad = Math.Atan2(cross, dot);
        double currentAngleDeg = currentAngleRad * 180.0 / Math.PI;

        double targetAngleDeg = constraint.Value.Value;
        double error = Math.Abs(currentAngleDeg - targetAngleDeg);

        // Подворачиваем dir2 к целевому углу
        double targetAngleRad = targetAngleDeg * Math.PI / 180.0;
        double cos = Math.Cos(targetAngleRad);
        double sin = Math.Sin(targetAngleRad);
        double newDir2X = dir1.Item1 * cos - dir1.Item2 * sin;
        double newDir2Y = dir1.Item1 * sin + dir1.Item2 * cos;

        double midX = (line2.Start.X + line2.End.X) / 2;
        double midY = (line2.Start.Y + line2.End.Y) / 2;
        double halfLen = len2 / 2;
        line2.Start = new Point2D(midX - newDir2X * halfLen, midY - newDir2Y * halfLen);
        line2.End = new Point2D(midX + newDir2X * halfLen, midY + newDir2Y * halfLen);

        return error;
    }

    /// <summary>
    /// Radius: радиус окружности. Подгоняем радиус к заданному.
    /// </summary>
    private double ApplyRadius(CadEntity entity1, Constraint constraint)
    {
        if (entity1 is not CircleEntity circle || !constraint.Value.HasValue) return 0;

        double error = Math.Abs(circle.Radius - constraint.Value.Value);
        circle.Radius = constraint.Value.Value;
        return error;
    }

    /// <summary>
    /// Equal: две сущности равны (длины линий или радиусы окружностей).
    /// </summary>
    private double ApplyEqual(CadEntity entity1, CadEntity? entity2)
    {
        if (entity2 == null) return 0;

        // Линии:равниваем длину второй к первой
        if (entity1 is LineEntity line1 && entity2 is LineEntity line2)
        {
            double len1 = line1.Start.DistanceTo(line1.End);
            double len2 = line2.Start.DistanceTo(line2.End);
            double error = Math.Abs(len1 - len2);

            double dirX = line2.End.X - line2.Start.X;
            double dirY = line2.End.Y - line2.Start.Y;
            double dist = Math.Sqrt(dirX * dirX + dirY * dirY);
            if (dist > 1e-9)
            {
                double scale = len1 / dist;
                line2.End = new Point2D(line2.Start.X + dirX * scale, line2.Start.Y + dirY * scale);
            }

            return error;
        }

        // Окружности:равниваем радиус второй к первой
        if (entity1 is CircleEntity circle1 && entity2 is CircleEntity circle2)
        {
            double error = Math.Abs(circle1.Radius - circle2.Radius);
            circle2.Radius = circle1.Radius;
            return error;
        }

        return 0;
    }

    /// <summary>
    /// Tangent: касание. Поддерживаемые пары:
    /// - линия + окружность: расстояние от центра до линии = радиус;
    /// - окружность + линия: то же, подвигаем линию перпендикулярно ей;
    /// - окружность + окружность: внешнее касание, расстояние центров = r1 + r2.
    /// Линия + линия: касание не определено (линии либо параллельны, либо пересекаются).
    /// </summary>
    private double ApplyTangent(CadEntity entity1, CadEntity? entity2)
    {
        if (entity2 == null) return 0;

        // Линия + окружность: двигаем центр окружности к касанию
        if (entity1 is LineEntity line1 && entity2 is CircleEntity circle)
        {
            double dist = DistancePointToLine(circle.Center, line1.Start, line1.End);
            double error = Math.Abs(dist - circle.Radius);
            if (error < 1e-12) return error;

            // Нормаль к линии, направленная ОТ линии К центру
            double dx = line1.End.X - line1.Start.X;
            double dy = line1.End.Y - line1.Start.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9) return error;

            // Знаковое расстояние: < 0 — центр слева от направления линии
            double signedDist = ((circle.Center.X - line1.Start.X) * dy
                               - (circle.Center.Y - line1.Start.Y) * dx) / len;
            double nx, ny;
            if (signedDist >= 0)
            {
                nx = dy / len;  ny = -dx / len;
            }
            else
            {
                nx = -dy / len; ny = dx / len;
            }

            // Двигаем центр так, чтобы расстояние стало равным радиусу
            circle.Center = new Point2D(
                circle.Center.X + nx * (circle.Radius - dist),
                circle.Center.Y + ny * (circle.Radius - dist));

            return error;
        }

        // Окружность + линия: двигаем линию перпендикулярно ей
        if (entity1 is CircleEntity circle1 && entity2 is LineEntity line2)
        {
            double dist = DistancePointToLine(circle1.Center, line2.Start, line2.End);
            double error = Math.Abs(dist - circle1.Radius);
            if (error < 1e-12) return error;

            double dx = line2.End.X - line2.Start.X;
            double dy = line2.End.Y - line2.Start.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9) return error;

            double signedDist = ((circle1.Center.X - line2.Start.X) * dy
                               - (circle1.Center.Y - line2.Start.Y) * dx) / len;
            double nx, ny;
            if (signedDist >= 0)
            {
                nx = dy / len;  ny = -dx / len;
            }
            else
            {
                nx = -dy / len; ny = dx / len;
            }

            // Сдвигаем обе точки линии к центру на (dist - radius):
            // нормаль направлена ОТ линии К центру, Movement по нормали
            // уменьшает расстояние до центра.
            double shift = dist - circle1.Radius;
            line2.Start = new Point2D(line2.Start.X + nx * shift, line2.Start.Y + ny * shift);
            line2.End = new Point2D(line2.End.X + nx * shift, line2.End.Y + ny * shift);

            return error;
        }

        // Окружность + окружность: внешнее касание, двигаем вторую
        if (entity1 is CircleEntity c1 && entity2 is CircleEntity c2)
        {
            double dx = c2.Center.X - c1.Center.X;
            double dy = c2.Center.Y - c1.Center.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double targetDist = c1.Radius + c2.Radius;
            double error = Math.Abs(dist - targetDist);
            if (dist < 1e-9) return error;

            // Двигаем центр второй окружности на нужное расстояние от первой
            c2.Center = new Point2D(
                c1.Center.X + dx / dist * targetDist,
                c1.Center.Y + dy / dist * targetDist);

            return error;
        }

        // Линия + линия: касание не определено
        return 0;
    }

    /// <summary>Расстояние от точки до прямой (бесконечной), проходящей через две точки.</summary>
    private static double DistancePointToLine(Point2D point, Point2D a, Point2D b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-9) return point.DistanceTo(a);

        // Площадь параллелограмма / основание
        return Math.Abs((point.X - a.X) * dy - (point.Y - a.Y) * dx) / len;
    }

    /// <summary>
    /// Получить точку сущности по индексу.
    /// </summary>
    private Point2D? GetPoint(CadEntity entity, PointIndex index)
    {
        return entity switch
        {
            LineEntity line => index switch
            {
                PointIndex.Start => line.Start,
                PointIndex.End => line.End,
                PointIndex.Middle => new Point2D((line.Start.X + line.End.X) / 2, (line.Start.Y + line.End.Y) / 2),
                _ => null
            },
            CircleEntity circle => index switch
            {
                PointIndex.Center => circle.Center,
                PointIndex.Start => new Point2D(circle.Center.X + circle.Radius, circle.Center.Y),
                _ => null
            },
            _ => null
        };
    }

    /// <summary>
    /// Установить точку сущности по индексу.
    /// </summary>
    private void SetPoint(CadEntity entity, PointIndex index, Point2D point)
    {
        switch (entity)
        {
            case LineEntity line:
                if (index == PointIndex.Start) line.Start = point;
                else if (index == PointIndex.End) line.End = point;
                break;
            case CircleEntity circle:
                if (index == PointIndex.Center) circle.Center = point;
                break;
        }
    }
}