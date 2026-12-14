using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Сквозная связка «чертёж → программа → файл контроллера».
///
/// Зачем: контур, компенсация и подход собирались по отдельности и покрыты тестами, но нигде
/// не проверялось, что то, что видит оператор на экране, действительно доезжает до .jbi в том
/// виде. Здесь контур проходит весь путь и файл разбирается обратно: сверяются числа, порядок
/// операций и то, что подход не потерялся.
/// </summary>
public class ContourExportRoundTripTests
{
    private const double Tolerance = 1e-3;

    /// <summary>Точки контура с ориентацией инструмента «перпендикулярно листу».</summary>
    private static List<TrajectoryPoint> Contour()
        => ContourToolpath.Build(new[]
        {
            ContourPrimitive.Line(0, 0, 100, 0),
            ContourPrimitive.Line(100, 0, 100, 100),
            ContourPrimitive.Line(100, 100, 0, 100),
            ContourPrimitive.Line(0, 100, 0, 0)
        }, stepMm: 25, z: 0, closeLoop: true)
        .Select(p => TrajectoryPoint.FromXyz(p.X, p.Y, p.Z, 180, 0, 0))
        .ToList();

    private static string ExportInform(ContourToProgramResult prog)
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_contour_{Guid.NewGuid():N}.jbi");
        try
        {
            Assert.True(ProgramExporter.Export("yaskawa", prog.Waypoints, prog.Operations, path, 100),
                "экспорт вернул false");
            return File.ReadAllText(path);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    /// <summary>Разбор блока //POS: имя точки и её координаты.</summary>
    private static List<(string Name, double X, double Y, double Z, double W, double P, double R)> ParsePositions(string text)
    {
        var result = new List<(string, double, double, double, double, double, double)>();
        foreach (Match m in Regex.Matches(text, @"^C(\d+)=(.+)$", RegexOptions.Multiline))
        {
            var parts = m.Groups[2].Value.Split(',', StringSplitOptions.TrimEntries);
            Assert.Equal(6, parts.Length);
            double[] v = parts.Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            result.Add(($"C{m.Groups[1].Value}", v[0], v[1], v[2], v[3], v[4], v[5]));
        }
        return result;
    }

    /// <summary>Порядок инструкций движения из блока //INST.</summary>
    private static List<string> ParseMotionInstructions(string text)
    {
        var inst = Regex.Match(text, @"(?s)//INST.*?(?=/END)");
        Assert.True(inst.Success, "в файле нет блока //INST");
        return Regex.Matches(inst.Value, @"^\s*(MOV[JCS]|MOVL|MOVS)\b", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).ToList();
    }

    [Fact]
    public void EmptyContourIsNotExported()
    {
        var empty = ContourToProgram.Build(new List<TrajectoryPoint>());
        Assert.Empty(empty.Waypoints);
        Assert.False(ProgramExporter.Export("yaskawa", empty.Waypoints, empty.Operations,
            Path.Combine(Path.GetTempPath(), "never_written.jbi")));
    }

    [Fact]
    public void ContourProgramExportsToWellFormedInform()
    {
        var prog = ContourToProgram.WithApproach(ContourToProgram.Build(Contour()), 5);
        var text = ExportInform(prog);

        foreach (var marker in new[] { "/JOB", "//NAME KENGACAD_CELL", "///POSTYPE ROBOT", "NOP", "END", "/END" })
            Assert.Contains(marker, text);

        var instructions = ParseMotionInstructions(text);
        Assert.Equal(prog.Operations.Count, instructions.Count);
    }

    [Fact]
    public void ApproachBecomesTheFirstJointMove()
    {
        var prog = ContourToProgram.WithApproach(ContourToProgram.Build(Contour()), 5);
        var instructions = ParseMotionInstructions(ExportInform(prog));

        // Первая инструкция — MOVJ (подход), все остальные — MOVL по контуру.
        Assert.Equal("MOVJ", instructions[0]);
        Assert.All(instructions.Skip(1), i => Assert.Equal("MOVL", i));
    }

    [Fact]
    public void CoordinatesSurviveTheRoundTrip()
    {
        var prog = ContourToProgram.WithApproach(ContourToProgram.Build(Contour()), 5);
        var positions = ParsePositions(ExportInform(prog));

        Assert.Equal(prog.Waypoints.Count, positions.Count);
        for (int i = 0; i < prog.Waypoints.Count; i++)
        {
            var wp = prog.Waypoints[i];
            var p = positions[i];
            Assert.Equal(wp.X, p.X, 3);
            Assert.Equal(wp.Y, p.Y, 3);
            Assert.Equal(wp.Z, p.Z, 3);
            Assert.Equal(wp.Rx, p.W, 3);
            Assert.Equal(wp.Ry, p.P, 3);
            Assert.Equal(wp.Rz, p.R, 3);
        }
    }

    [Fact]
    public void ApproachHeightIsInTheFile()
    {
        var prog = ContourToProgram.WithApproach(ContourToProgram.Build(Contour()), 12);
        var positions = ParsePositions(ExportInform(prog));

        // Подход над стартом и отход над финишем — на 12 мм выше контура.
        Assert.Equal(12, positions[0].Z, 3);
        Assert.Equal(12, positions[^1].Z, 3);
        // Точка касания — на уровне контура.
        Assert.Equal(0, positions[1].Z, 3);
    }

    [Fact]
    public void CompensationShiftIsVisibleInExportedGeometry()
    {
        var plain = ContourToProgram.Build(Contour());
        var offset = ContourToProgram.Build(ContourOffset.Apply(Contour(), 10));

        var plainPos = ParsePositions(ExportInform(plain));
        var offsetPos = ParsePositions(ExportInform(offset));

        // Число точек может отличаться: сдвинутая геометрия по-разному попадает под
        // слияние близких точек. Сравниваем геометрию, а не количество строк.
        double plainMin = plainPos.Min(p => Math.Min(p.X, p.Y));
        double offsetMin = offsetPos.Min(p => Math.Min(p.X, p.Y));
        Assert.True(offsetMin < plainMin - 9.0, $"было {plainMin}, стало {offsetMin}");

        // И обратно: сдвиг внутрь возвращает исходную границу.
        var inward = ContourToProgram.Build(ContourOffset.Apply(Contour(), -10));
        var inwardPos = ParsePositions(ExportInform(inward));
        Assert.True(inwardPos.Min(p => Math.Min(p.X, p.Y)) > plainMin + 9.0,
            $"было {plainMin}, стало {inwardPos.Min(p => Math.Min(p.X, p.Y))}");
    }

    [Fact]
    public void ContourStaysClosedAfterProgramAndCompensation()
    {
        var traj = ContourOffset.Apply(Contour(), 5);
        var prog = ContourToProgram.WithApproach(ContourToProgram.Build(traj), 5);
        var positions = ParsePositions(ExportInform(prog));

        // С подходом: [0] — подход, [1] — касание, [^2] — последняя точка контура, [^1] — отход.
        // Касание и финиш контура совпадают по XY — замкнутость не потерялась по пути.
        Assert.Equal(positions[1].X, positions[^2].X, 3);
        Assert.Equal(positions[1].Y, positions[^2].Y, 3);
    }

    [Fact]
    public void EveryBrandExportsTheContourProgram()
    {
        var prog = ContourToProgram.WithApproach(ContourToProgram.Build(Contour()), 5);

        foreach (var brand in new[] { "yaskawa", "kuka", "abb", "fanuc", "ur" })
        {
            string path = Path.Combine(Path.GetTempPath(), $"kenga_{brand}_{Guid.NewGuid():N}.txt");
            try
            {
                Assert.True(ProgramExporter.Export(brand, prog.Waypoints, prog.Operations, path, 100),
                    $"экспорт для {brand} вернул false");
                Assert.NotEmpty(File.ReadAllText(path).Trim());
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }

    [Fact]
    public void OperationsWithoutWaypointsFallBackToDefaults()
    {
        // Пустой список операций — экспортер обязан достроить MoveL сам, а не выдать NOP-файл.
        var prog = ContourToProgram.Build(Contour());
        var text = WithTemp(".jbi", p => ProgramExporter.Export("yaskawa", prog.Waypoints,
            new List<ProgramOperation>(), p, 100));

        var instructions = ParseMotionInstructions(text);
        Assert.Equal(prog.Waypoints.Count, instructions.Count);
    }

    private static string WithTemp(string ext, Func<string, bool> run)
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_{Guid.NewGuid():N}{ext}");
        try
        {
            Assert.True(run(path), $"экспорт вернул false ({ext})");
            return File.ReadAllText(path);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
