using System;
using System.Collections.Generic;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Сборки: компоненты + ограничения взаимного расположения
/// (Coincident/Distance/Parallel/Perpendicular) и решатель.
/// </summary>
public class AssemblySolverTests
{
    /// <summary>Куб s×s×s от (0,0,0) — mesh ядра.</summary>
    private static MeshData Cube(double s = 10)
    {
        float f = (float)s;
        var pos = new float[]
        {
            0,0,0, f,0,0, f,f,0, 0,f,0,
            0,0,f, f,0,f, f,f,f, 0,f,f
        };
        var idx = new int[]
        {
            0,1,2, 0,2,3, 4,6,5, 4,7,6,
            0,5,1, 0,4,5, 2,6,7, 2,7,3,
            3,7,4, 3,4,0, 1,5,6, 1,6,2
        };
        return new MeshData { Positions = pos, Indices = idx };
    }

    [Fact]
    public void EmptyAssemblyConverges()
    {
        var solver = new AssemblySolver();
        var result = solver.Solve(new Assembly());
        Assert.True(result.Converged);
        Assert.Equal(0, result.Iterations);
    }

    [Fact]
    public void CoincidentMovesPartsTogether()
    {
        var assembly = new Assembly();
        var a = assembly.AddPart("base", Cube(10), new Point3(0, 0, 0));
        var b = assembly.AddPart("lid", Cube(10), new Point3(50, 0, 0));

        // Точки привязки: верхняя грань base (5,5,10) и низ lid (0,0,0)
        a.Anchor = new Point3(5, 5, 10);
        b.Anchor = new Point3(0, 0, 0);

        assembly.AddConstraint(new AssemblyConstraint
        {
            Kind = AssemblyConstraintKind.Coincident,
            FirstPartId = "base",
            SecondPartId = "lid",
            FirstAnchor = new Point3(5, 5, 10),
            SecondAnchor = new Point3(0, 0, 0)
        });

        var result = new AssemblySolver().Solve(assembly);
        Assert.True(result.Converged, result.Message);

        var wa = a.WorldPoint(new Point3(5, 5, 10));
        var wb = b.WorldPoint(new Point3(0, 0, 0));
        Assert.True(wa.DistanceTo(wb) < 1e-6, $"Точки не совпали: {wa} vs {wb}");
    }

    [Fact]
    public void DistanceConstraintKeepsDistance()
    {
        var assembly = new Assembly();
        var a = assembly.AddPart("a", Cube(10), new Point3(0, 0, 0));
        var b = assembly.AddPart("b", Cube(10), new Point3(50, 0, 0));

        assembly.AddConstraint(new AssemblyConstraint
        {
            Kind = AssemblyConstraintKind.Distance,
            FirstPartId = "a",
            SecondPartId = "b",
            FirstAnchor = new Point3(0, 0, 0),
            SecondAnchor = new Point3(0, 0, 0),
            DistanceMm = 30
        });

        var result = new AssemblySolver().Solve(assembly);
        Assert.True(result.Converged, result.Message);

        double dist = a.WorldPoint(new Point3(0, 0, 0))
            .DistanceTo(b.WorldPoint(new Point3(0, 0, 0)));
        Assert.True(Math.Abs(dist - 30) < 1e-6, $"Расстояние {dist}, ожидалось 30");
    }

    [Fact]
    public void ParallelConstraintAlignsAxes()
    {
        var assembly = new Assembly();
        var a = assembly.AddPart("a", Cube(10), new Point3(0, 0, 0));
        var b = assembly.AddPart("b", Cube(10), new Point3(50, 0, 0));
        // Ось b повёрнута на 30° вокруг Y
        b.Rotation = Quat.FromAxisAngle(Vector3.UnitY, 30 * Math.PI / 180);

        assembly.AddConstraint(new AssemblyConstraint
        {
            Kind = AssemblyConstraintKind.Parallel,
            FirstPartId = "a",
            SecondPartId = "b"
        });

        var result = new AssemblySolver().Solve(assembly);
        Assert.True(result.Converged, result.Message);

        var cross = Vector3.Cross(a.WorldAxis, b.WorldAxis);
        Assert.True(cross.Length < 1e-6, $"Оси не параллельны: cross={cross}");
    }

    [Fact]
    public void PerpendicularConstraintAlignsAxes()
    {
        var assembly = new Assembly();
        var a = assembly.AddPart("a", Cube(10), new Point3(0, 0, 0));
        var b = assembly.AddPart("b", Cube(10), new Point3(50, 0, 0));
        // Ось b повёрнута на 45° вокруг Y — не перпендикулярна Z
        b.Rotation = Quat.FromAxisAngle(Vector3.UnitY, 45 * Math.PI / 180);

        assembly.AddConstraint(new AssemblyConstraint
        {
            Kind = AssemblyConstraintKind.Perpendicular,
            FirstPartId = "a",
            SecondPartId = "b"
        });

        var result = new AssemblySolver().Solve(assembly);
        Assert.True(result.Converged, result.Message);

        double dot = a.WorldAxis.Dot(b.WorldAxis);
        Assert.True(Math.Abs(dot) < 1e-6, $"Оси не перпендикулярны: dot={dot}");
    }

    [Fact]
    public void RotateAroundKeepsPivotFixed()
    {
        var part = new AssemblyPart
        {
            Id = "p",
            Position = new Point3(10, 0, 0),
            Rotation = Quat.Identity
        };
        var pivot = new Point3(0, 0, 0);

        part.RotateAround(pivot, Vector3.UnitZ, Math.PI * 0.5);

        // Позиция должна остаться на расстоянии 10 от pivot (поворот вокруг него)
        Assert.True(Math.Abs(part.Position.DistanceTo(pivot) - 10) < 1e-9);
        // И повернуться: (10,0,0) → (0,10,0) при повороте на +90° вокруг Z
        Assert.True(Math.Abs(part.Position.X) < 1e-9, $"X={part.Position.X}");
        Assert.True(Math.Abs(part.Position.Y - 10) < 1e-9, $"Y={part.Position.Y}");
    }

    [Fact]
    public void QuaternionRotateMatchesAxisAngle()
    {
        var q = Quat.FromAxisAngle(Vector3.UnitZ, Math.PI * 0.5);
        var v = q.Rotate(Vector3.UnitX);
        Assert.True(Math.Abs(v.X) < 1e-9);
        Assert.True(Math.Abs(v.Y - 1) < 1e-9);
        Assert.True(Math.Abs(v.Z) < 1e-9);
    }

    [Fact]
    public void ConflictingConstraintsDoNotConverge()
    {
        var assembly = new Assembly();
        assembly.AddPart("a", Cube(10), new Point3(0, 0, 0));
        assembly.AddPart("b", Cube(10), new Point3(50, 0, 0));

        // Два противоречащих расстояния между теми же точками
        assembly.AddConstraint(new AssemblyConstraint
        {
            Kind = AssemblyConstraintKind.Distance,
            FirstPartId = "a",
            SecondPartId = "b",
            FirstAnchor = new Point3(0, 0, 0),
            SecondAnchor = new Point3(0, 0, 0),
            DistanceMm = 10
        });
        assembly.AddConstraint(new AssemblyConstraint
        {
            Kind = AssemblyConstraintKind.Distance,
            FirstPartId = "a",
            SecondPartId = "b",
            FirstAnchor = new Point3(0, 0, 0),
            SecondAnchor = new Point3(0, 0, 0),
            DistanceMm = 20
        });

        var result = new AssemblySolver { MaxIterations = 200 }.Solve(assembly);
        Assert.False(result.Converged);
        Assert.NotNull(result.Message);
    }

    [Fact]
    public void WorldVerticesApplyPositionAndRotation()
    {
        var part = new AssemblyPart
        {
            Id = "p",
            Mesh = Cube(10),
            Position = new Point3(100, 0, 0),
            Rotation = Quat.Identity
        };

        var verts = part.WorldVertices();
        Assert.Equal(8, verts.Length);
        Assert.Contains(verts, v => Math.Abs(v.X - 100) < 1e-9 && Math.Abs(v.Y) < 1e-9 && Math.Abs(v.Z) < 1e-9);
        Assert.Contains(verts, v => Math.Abs(v.X - 110) < 1e-9 && Math.Abs(v.Y - 10) < 1e-9 && Math.Abs(v.Z - 10) < 1e-9);
    }
}