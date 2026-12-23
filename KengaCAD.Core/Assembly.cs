using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Core;

/// <summary>Точка в 3D (мм). Ядро не зависит от WPF — собственные типы.</summary>
public readonly struct Point3
{
    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    public Point3(double x, double y, double z) { X = x; Y = y; Z = z; }

    public static Point3 Origin => new(0, 0, 0);

    public Vector3 ToVector() => new(X, Y, Z);

    /// <summary>Сдвинуть точку на вектор.</summary>
    public Point3 Offset(Vector3 v) => new(X + v.X, Y + v.Y, Z + v.Z);

    public double DistanceTo(Point3 other)
    {
        double dx = X - other.X, dy = Y - other.Y, dz = Z - other.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    public override string ToString() => $"({X:F3}, {Y:F3}, {Z:F3})";
}

/// <summary>Вектор в 3D.</summary>
public readonly struct Vector3
{
    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    public Vector3(double x, double y, double z) { X = x; Y = y; Z = z; }

    public static Vector3 Zero => new(0, 0, 0);
    public static Vector3 UnitX => new(1, 0, 0);
    public static Vector3 UnitY => new(0, 1, 0);
    public static Vector3 UnitZ => new(0, 0, 1);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    public Vector3 Normalized()
    {
        double len = Length;
        return len < 1e-12 ? Zero : new Vector3(X / len, Y / len, Z / len);
    }

    public double Dot(Vector3 other) => X * other.X + Y * other.Y + Z * other.Z;

    public static Vector3 Cross(Vector3 a, Vector3 b) =>
        new(a.Y * b.Z - a.Z * b.Y,
            a.Z * b.X - a.X * b.Z,
            a.X * b.Y - a.Y * b.X);

    public Vector3 Scale(double k) => new(X * k, Y * k, Z * k);

    public override string ToString() => $"({X:F3}, {Y:F3}, {Z:F3})";
}

/// <summary>Кватернион поворота (w, x, y, z).</summary>
public readonly struct Quat
{
    public double W { get; }
    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    public Quat(double w, double x, double y, double z) { W = w; X = x; Y = y; Z = z; }

    public static Quat Identity => new(1, 0, 0, 0);

    /// <summary>Поворот вокруг единичной оси на угол (радианы).</summary>
    public static Quat FromAxisAngle(Vector3 axis, double radians)
    {
        var a = axis.Normalized();
        double half = radians * 0.5;
        double s = Math.Sin(half);
        return new Quat(Math.Cos(half), a.X * s, a.Y * s, a.Z * s);
    }

    /// <summary>Произведение поворотов: сначала this, потом other.</summary>
    public Quat Multiply(Quat other) => new(
        W * other.W - X * other.X - Y * other.Y - Z * other.Z,
        W * other.X + X * other.W + Y * other.Z - Z * other.Y,
        W * other.Y - X * other.Z + Y * other.W + Z * other.X,
        W * other.Z + X * other.Y - Y * other.X + Z * other.W);

    /// <summary>Нормализовать (кватернион должен быть единичным).</summary>
    public Quat Normalized()
    {
        double len = Math.Sqrt(W * W + X * X + Y * Y + Z * Z);
        return len < 1e-12 ? Identity : new Quat(W / len, X / len, Y / len, Z / len);
    }

    /// <summary>Повернуть вектор: v' = q * v * q⁻¹.</summary>
    public Vector3 Rotate(Vector3 v)
    {
        // q = (w, x, y, z); v' = v + 2w(q×v) + 2(q×(q×v))
        var q = new Vector3(X, Y, Z);
        var t = Vector3.Cross(q, v).Scale(2 * W);
        var u = Vector3.Cross(q, Vector3.Cross(q, v)).Scale(2);
        return new Vector3(v.X + t.X + u.X, v.Y + t.Y + u.Y, v.Z + t.Z + u.Z);
    }
}

/// <summary>Компонент сборки: mesh + позиция + ориентация + привязки.</summary>
public sealed class AssemblyPart
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public MeshData Mesh { get; set; } = new();

    /// <summary>Позиция начала локальных координат детали (мировые, мм).</summary>
    public Point3 Position { get; set; }

    /// <summary>Ориентация детали (кватернион).</summary>
    public Quat Rotation { get; set; } = Quat.Identity;

    /// <summary>Локальная точка привязки (центр отверстия, вершина и т.п.).</summary>
    public Point3 Anchor { get; set; }

    /// <summary>Локальный вектор направления (для Parallel/Perpendicular).</summary>
    public Vector3 Axis { get; set; } = Vector3.UnitZ;

    /// <summary>Локальная точка → мировые координаты.</summary>
    public Point3 WorldPoint(Point3 local)
    {
        var v = Rotation.Rotate(local.ToVector());
        return Position.Offset(v);
    }

    /// <summary>Мировая точка привязки.</summary>
    public Point3 WorldAnchor => WorldPoint(Anchor);

    /// <summary>Мировой вектор направления (нормализованный).</summary>
    public Vector3 WorldAxis => Rotation.Rotate(Axis).Normalized();

    /// <summary>Все вершины mesh в мировых координатах.</summary>
    public Point3[] WorldVertices()
    {
        var src = Mesh.Positions;
        var result = new Point3[src.Length / 3];
        for (int i = 0; i + 2 < src.Length; i += 3)
            result[i / 3] = WorldPoint(new Point3(src[i], src[i + 1], src[i + 2]));
        return result;
    }

    /// <summary>Повернуть деталь вокруг мировой оси n через точку pivot (мировые).</summary>
    public void RotateAround(Point3 pivot, Vector3 axis, double radians)
    {
        var q = Quat.FromAxisAngle(axis, radians);
        var center = pivot.ToVector();
        var delta = new Vector3(Position.X - center.X, Position.Y - center.Y, Position.Z - center.Z);
        var rotated = q.Rotate(delta);
        Position = new Point3(center.X + rotated.X, center.Y + rotated.Y, center.Z + rotated.Z);
        Rotation = q.Multiply(Rotation).Normalized();
    }
}

/// <summary>Типы ограничений взаимного расположения компонентов сборки.</summary>
public enum AssemblyConstraintKind
{
    /// <summary>Совпадение точек: FirstAnchor первой детали == SecondAnchor второй.</summary>
    Coincident,

    /// <summary>Расстояние между точками равно DistanceMm.</summary>
    Distance,

    /// <summary>Векторы (оси) деталей параллельны.</summary>
    Parallel,

    /// <summary>Векторы (оси) деталей перпендикулярны.</summary>
    Perpendicular
}

/// <summary>
/// Ограничение взаимного расположения. Для Coincident/Distance используются
/// точки FirstAnchor/SecondAnchor (локальные координаты деталей); для
/// Parallel/Perpendicular — векторы (направление Axis деталей или явные
/// FirstAnchor/SecondAnchor как векторы).
/// </summary>
public sealed class AssemblyConstraint
{
    public AssemblyConstraintKind Kind { get; set; }
    public string FirstPartId { get; set; } = "";
    public string SecondPartId { get; set; } = "";

    /// <summary>Локальная точка (Coincident/Distance) или локальный вектор (Parallel/Perpendicular).</summary>
    public Point3 FirstAnchor { get; set; }

    /// <summary>Локальная точка (Coincident/Distance) или локальный вектор (Parallel/Perpendicular).</summary>
    public Point3 SecondAnchor { get; set; }

    /// <summary>Требуемое расстояние (мм) для Distance.</summary>
    public double DistanceMm { get; set; }

    public bool IsEnabled { get; set; } = true;
}

/// <summary>Сборка: компоненты + ограничения взаимного расположения.</summary>
public sealed class Assembly
{
    public List<AssemblyPart> Parts { get; } = new();
    public List<AssemblyConstraint> Constraints { get; } = new();

    public AssemblyPart AddPart(string id, MeshData mesh, Point3 position)
    {
        var part = new AssemblyPart
        {
            Id = id,
            Name = id,
            Mesh = mesh,
            Position = position
        };
        Parts.Add(part);
        return part;
    }

    public AssemblyPart? FindPart(string id) =>
        Parts.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public AssemblyConstraint AddConstraint(AssemblyConstraint constraint)
    {
        Constraints.Add(constraint);
        return constraint;
    }
}

/// <summary>
/// Решатель сборок: итеративно подгоняет позиции и ориентации компонентов
/// под ограничения взаимного расположения (проекторный метод).
/// Позиционные ограничения (Coincident/Distance) решаются сдвигом деталей,
/// ориентационные (Parallel/Perpendicular) — вращением вокруг оси.
/// </summary>
public class AssemblySolver
{
    /// <summary>Максимум итераций.</summary>
    public int MaxIterations { get; set; } = 100;

    /// <summary>Допуск сходимости: мм для позиционных, градусы для угловых.</summary>
    public double Tolerance { get; set; } = 1e-6;

    /// <summary>Результат решения.</summary>
    public class SolveResult
    {
        public bool Converged { get; set; }
        public int Iterations { get; set; }
        /// <summary>Максимальная ошибка: мм (позиционные) или градусы (угловые).</summary>
        public double MaxError { get; set; }
        public string? Message { get; set; }
    }

    /// <summary>Решить ограничения сборки. Изменяет позиции/ориентации на месте.</summary>
    public SolveResult Solve(Assembly assembly)
    {
        if (assembly == null) throw new ArgumentNullException(nameof(assembly));

        var constraints = assembly.Constraints.Where(c => c.IsEnabled).ToList();
        if (constraints.Count == 0)
            return new SolveResult { Converged = true, Iterations = 0, MaxError = 0 };

        double maxError = 0;
        for (int iteration = 0; iteration < MaxIterations; iteration++)
        {
            maxError = 0;
            foreach (var constraint in constraints)
            {
                double error = ApplyConstraint(assembly, constraint);
                maxError = Math.Max(maxError, error);
            }

            if (maxError < Tolerance)
                return new SolveResult { Converged = true, Iterations = iteration + 1, MaxError = maxError };
        }

        return new SolveResult
        {
            Converged = false,
            Iterations = MaxIterations,
            MaxError = maxError,
            Message = $"Не сошлось за {MaxIterations} итераций (ошибка {maxError:F6})"
        };
    }

    /// <summary>Применить одно ограничение. Возвращает ошибку (нарушение).</summary>
    private double ApplyConstraint(Assembly assembly, AssemblyConstraint constraint)
    {
        var first = assembly.FindPart(constraint.FirstPartId);
        var second = assembly.FindPart(constraint.SecondPartId);
        if (first == null || second == null) return double.MaxValue;

        switch (constraint.Kind)
        {
            case AssemblyConstraintKind.Coincident:
                return ApplyCoincident(first, second, constraint);
            case AssemblyConstraintKind.Distance:
                return ApplyDistance(first, second, constraint);
            case AssemblyConstraintKind.Parallel:
                return ApplyParallel(first, second, constraint);
            case AssemblyConstraintKind.Perpendicular:
                return ApplyPerpendicular(first, second, constraint);
            default:
                return double.MaxValue;
        }
    }

    /// <summary>Совпадение точек: сдвигаем обе детали навстречу на половину ошибки.</summary>
    private double ApplyCoincident(AssemblyPart first, AssemblyPart second, AssemblyConstraint constraint)
    {
        var a = first.WorldPoint(constraint.FirstAnchor);
        var b = second.WorldPoint(constraint.SecondAnchor);
        double error = a.DistanceTo(b);
        if (error < 1e-12) return 0;

        // Вектор от a к b: первая деталь идёт к b, вторая — к a
        var ab = new Vector3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
        first.Position = first.Position.Offset(ab.Scale(0.5));
        second.Position = second.Position.Offset(ab.Scale(-0.5));
        return error;
    }

    /// <summary>Расстояние между точками: сдвигаем вдоль линии на половину ошибки.</summary>
    private double ApplyDistance(AssemblyPart first, AssemblyPart second, AssemblyConstraint constraint)
    {
        var a = first.WorldPoint(constraint.FirstAnchor);
        var b = second.WorldPoint(constraint.SecondAnchor);
        double error = a.DistanceTo(b) - constraint.DistanceMm;
        if (Math.Abs(error) < 1e-12) return 0;

        var ab = new Vector3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
        double len = ab.Length;
        if (len < 1e-12) return Math.Abs(error);
        var dir = ab.Scale(1.0 / len);

        // error > 0 — дальше требуемого, сближаем; error < 0 — раздвигаем
        first.Position = first.Position.Offset(dir.Scale(error * 0.5));
        second.Position = second.Position.Offset(dir.Scale(-error * 0.5));
        return Math.Abs(error);
    }

    /// <summary>Параллельность векторов: вращаем вторую деталь вокруг оси cross(a,b).</summary>
    private double ApplyParallel(AssemblyPart first, AssemblyPart second, AssemblyConstraint constraint)
    {
        var a = WorldAxisOf(first, constraint);
        var b = WorldAxisOf(second, constraint);
        if (a.Length < 1e-12 || b.Length < 1e-12) return 0;

        a = a.Normalized();
        b = b.Normalized();

        var cross = Vector3.Cross(a, b);
        double sinAngle = cross.Length;
        double cosAngle = a.Dot(b);
        // Угол между векторами (0..π); при sinAngle≈0 векторы уже параллельны
        double angle = Math.Atan2(sinAngle, cosAngle);
        // Ошибка в градусах
        double error = Math.Abs(angle) * 180.0 / Math.PI;
        if (error < 1e-9) return 0;

        // Ось поворота — перпендикулярна Both; если векторы коллинеарны, поворот не нужен
        if (sinAngle < 1e-12) return 0;
        var axis = cross.Normalized();
        second.RotateAround(second.WorldAnchor, axis, -angle);
        return error;
    }

    /// <summary>Перпендикулярность векторов: вращаем вторую деталь, чтобы dot(a,b)=0.</summary>
    private double ApplyPerpendicular(AssemblyPart first, AssemblyPart second, AssemblyConstraint constraint)
    {
        var a = WorldAxisOf(first, constraint);
        var b = WorldAxisOf(second, constraint);
        if (a.Length < 1e-12 || b.Length < 1e-12) return 0;

        a = a.Normalized();
        b = b.Normalized();

        double dot = a.Dot(b);
        double error = Math.Abs(dot);
        if (error < 1e-9) return 0;

        var cross = Vector3.Cross(a, b);
        if (cross.Length < 1e-12)
        {
            // Векторы коллинеарны: dot=±1, поворот вокруг любой оси, перпендикулярной a
            var anyAxis = Math.Abs(a.X) < 0.9 ? Vector3.UnitX : Vector3.UnitY;
            var axis = Vector3.Cross(a, anyAxis).Normalized();
            second.RotateAround(second.WorldAnchor, axis, Math.PI * 0.5);
            return error;
        }

        var n = cross.Normalized();
        // b'(θ) = b·cosθ + (n×b)·sinθ; ищем θ: dot(a, b'(θ)) = 0
        // dot(a,b)·cosθ + dot(a, n×b)·sinθ = 0
        double k1 = dot;
        double k2 = a.Dot(Vector3.Cross(n, b));
        double theta = Math.Atan2(-k1, k2);
        second.RotateAround(second.WorldAnchor, n, theta);
        return error;
    }

    /// <summary>Мировой вектор направления детали (для Parallel/Perpendicular).</summary>
    private static Vector3 WorldAxisOf(AssemblyPart part, AssemblyConstraint constraint)
        => part.WorldAxis;
}