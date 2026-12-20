using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Импорт программ Yaskawa INFORM (.jbi) — обратный ход OLP.
/// Проверяем round-trip: экспорт Demo() → импорт → те же точки и команды.
/// </summary>
public class InformImporterTests
{
    private static List<TrajectoryPoint> Demo() => new()
    {
        TrajectoryPoint.FromXyz(500, 0, 400, 180, 0, 0),
        TrajectoryPoint.FromXyz(600, 100, 300, 180, 0, 0),
        TrajectoryPoint.FromXyz(700, 0, 400, 180, 0, 0),
    };

    [Fact]
    public void RoundTrip_ExportThenImportKeepsPoints()
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_jbi_{Guid.NewGuid():N}.jbi");
        try
        {
            Assert.True(Postprocessors.ExportYaskawaInform(Demo(), path, 80, blendPercent: 20));
            Assert.True(InformImporter.TryParse(path, out var job));
            Assert.NotNull(job);

            Assert.Equal(3, job!.Waypoints.Count);
            Assert.Equal(500, job.Waypoints[0].X, 3);
            Assert.Equal(600, job.Waypoints[1].X, 3);
            Assert.Equal(100, job.Waypoints[1].Y, 3);
            Assert.Equal(700, job.Waypoints[2].X, 3);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void RoundTrip_ExportThenImportKeepsMotions()
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_jbi_{Guid.NewGuid():N}.jbi");
        try
        {
            Assert.True(Postprocessors.ExportYaskawaInform(Demo(), path, 80, blendPercent: 20));
            Assert.True(InformImporter.TryParse(path, out var job));

            // MOVJ для первой точки (подход), MOVL для остальных
            var motions = job!.Instructions.Where(i => i.Kind is "MOVJ" or "MOVL").ToList();
            Assert.Equal(3, motions.Count);
            Assert.Equal("MOVJ", motions[0].Kind);
            Assert.Equal("MOVL", motions[1].Kind);
            Assert.Equal("MOVL", motions[2].Kind);

            // Зона: MOVJ-подход — без зоны, середина — CNT20 (20%), конец — FINE
            Assert.Null(motions[0].Zone);
            Assert.Equal("CNT20", motions[1].Zone);
            Assert.Equal("FINE", motions[2].Zone);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ParseNameFromJobHeader()
    {
        const string text = """
/JOB
//NAME MY_JOB
//POS
C00000=1,2,3,0,0,0
//INST
NOP
END
/END
""";
        Assert.True(InformImporter.TryParseText(text, out var job));
        Assert.Equal("MY_JOB", job!.Name);
        Assert.Single(job.Waypoints);
    }

    [Fact]
    public void ParseDoutAndTimer()
    {
        const string text = """
/JOB
//POS
C00000=1,2,3,0,0,0
//INST
DOUT OT#(5) ON
TIMER T=2.50
MOVL C00000 V=80.0 FINE
END
/END
""";
        Assert.True(InformImporter.TryParseText(text, out var job));
        Assert.NotNull(job);

        var dout = job!.Instructions.First(i => i.Kind == "DOUT");
        Assert.Equal(5, dout.PointIndex);

        var timer = job.Instructions.First(i => i.Kind == "TIMER");
        Assert.NotNull(timer.Speed);
        Assert.Equal(2.5, timer.Speed!.Value, 3);
    }

    [Fact]
    public void UnknownInstructionGoesToOther()
    {
        const string text = """
/JOB
//POS
C00000=1,2,3,0,0,0
//INST
SOME_UNKNOWN THING
END
/END
""";
        Assert.True(InformImporter.TryParseText(text, out var job));
        Assert.Contains(job!.Instructions, i => i.Kind == "OTHER" && i.Raw.Contains("SOME_UNKNOWN"));
    }

    [Fact]
    public void NoPointsReturnsFalse()
    {
        const string text = """
/JOB
//NAME EMPTY
//INST
NOP
END
/END
""";
        Assert.False(InformImporter.TryParseText(text, out _));
    }

    [Fact]
    public void MissingFileReturnsFalse()
    {
        Assert.False(InformImporter.TryParse("Z:\\no_such_file_12345.jbi", out _));
    }

    [Fact]
    public void SpeedIsParsedFromMovel()
    {
        const string text = """
/JOB
//POS
C00000=1,2,3,0,0,0
//INST
MOVL C00000 V=123.4 CNT30
END
/END
""";
        Assert.True(InformImporter.TryParseText(text, out var job));
        var movl = job!.Instructions.First(i => i.Kind == "MOVL");
        Assert.NotNull(movl.Speed);
        Assert.Equal(123.4, movl.Speed!.Value, 3);
        Assert.Equal("CNT30", movl.Zone);
    }

    [Fact]
    public void MoveJSpeedJIsParsed()
    {
        const string text = """
/JOB
//POS
C00000=1,2,3,0,0,0
//INST
MOVJ C00000 VJ=50.00
END
/END
""";
        Assert.True(InformImporter.TryParseText(text, out var job));
        var movj = job!.Instructions.First(i => i.Kind == "MOVJ");
        Assert.NotNull(movj.SpeedJ);
        Assert.Equal(50.0, movj.SpeedJ!.Value, 3);
    }
}
