using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace KengaCAD.Tests;

/// <summary>
/// CSV round-trip траекторий. Ключевая регрессия: импорт обязан сохранять
/// ориентацию (Rx/Ry/Rz) и скорость — раньше он читал только X/Y/Z.
/// </summary>
public class TrajectoryIoTests
{
    private static string TempCsv() => Path.Combine(Path.GetTempPath(), $"kenga_traj_{Guid.NewGuid():N}.csv");

    private static void Write(string path, string text) => File.WriteAllText(path, text);

    [Fact]
    public void RoundTrip_Waypoints_PreservesOrientationAndSpeed()
    {
        var wps = new List<ProgramWaypoint>
        {
            new() { Index = 1, X = 500, Y = -120.5, Z = 400.25, Rx = 180, Ry = 12.5, Rz = -45, Speed = 95, Accel = 250 },
            new() { Index = 2, X = 610, Y = 80, Z = 350, Rx = 175.5, Ry = -3.25, Rz = 90, Speed = 140, Accel = 400 },
        };
        string path = TempCsv();
        try
        {
            Assert.True(TrajectoryIO.ExportCsvWaypoints(wps, path));
            var back = TrajectoryIO.ImportCsv(path);

            Assert.Equal(2, back.Count);
            for (int i = 0; i < wps.Count; i++)
            {
                Assert.Equal(wps[i].X, back[i].X, 3);
                Assert.Equal(wps[i].Y, back[i].Y, 3);
                Assert.Equal(wps[i].Z, back[i].Z, 3);
                Assert.Equal(wps[i].Rx, back[i].Rx, 3);
                Assert.Equal(wps[i].Ry, back[i].Ry, 3);
                Assert.Equal(wps[i].Rz, back[i].Rz, 3);
                Assert.Equal(wps[i].Speed, back[i].Speed, 1);
                Assert.Equal(wps[i].Accel, back[i].Accel, 1);
                Assert.Equal(i + 1, back[i].Index);
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RoundTrip_TrajectoryPoints_ImportKeepsOrientation()
    {
        // Тот путь, что использует UI: экспорт траектории → импорт путевых точек.
        var pts = new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(400, 0, 300, 180, 10, -20),
            TrajectoryPoint.FromXyz(500, 50, 250, 170, 0, 45),
        };
        string path = TempCsv();
        try
        {
            Assert.True(TrajectoryIO.ExportCsv(pts, path));
            var back = TrajectoryIO.ImportCsv(path);

            Assert.Equal(2, back.Count);
            Assert.Equal(180, back[0].Rx, 3);
            Assert.Equal(10, back[0].Ry, 3);
            Assert.Equal(-20, back[0].Rz, 3);
            Assert.Equal(170, back[1].Rx, 3);
            Assert.Equal(45, back[1].Rz, 3);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Import_HeaderlessPositional_ReadsOrientation()
    {
        string path = TempCsv();
        try
        {
            Write(path, "100,200,300,10,20,30\n110,210,310,11,21,31\n");
            var wps = TrajectoryIO.ImportCsv(path);
            Assert.Equal(2, wps.Count);
            Assert.Equal(10, wps[0].Rx, 6);
            Assert.Equal(20, wps[0].Ry, 6);
            Assert.Equal(30, wps[0].Rz, 6);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Import_OnlyXyz_KeepsDefaultSpeedAndAccel()
    {
        string path = TempCsv();
        try
        {
            Write(path, "X,Y,Z\n100,200,300\n");
            var wps = TrajectoryIO.ImportCsv(path);
            Assert.Single(wps);
            Assert.Equal(120, wps[0].Speed, 6);
            Assert.Equal(300, wps[0].Accel, 6);
            Assert.Equal(0, wps[0].Rx, 6);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Import_ReorderedHeader_MapsByColumnName()
    {
        string path = TempCsv();
        try
        {
            Write(path, "Z,Y,X\n30,20,10\n");
            var wps = TrajectoryIO.ImportCsv(path);
            Assert.Single(wps);
            Assert.Equal(10, wps[0].X, 6);
            Assert.Equal(20, wps[0].Y, 6);
            Assert.Equal(30, wps[0].Z, 6);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Import_SemicolonSeparated_Works()
    {
        string path = TempCsv();
        try
        {
            Write(path, "X;Y;Z;Rx\n1;2;3;45\n");
            var wps = TrajectoryIO.ImportCsv(path);
            Assert.Single(wps);
            Assert.Equal(1, wps[0].X, 6);
            Assert.Equal(3, wps[0].Z, 6);
            Assert.Equal(45, wps[0].Rx, 6);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Import_SkipsGarbageAndBlankLines()
    {
        string path = TempCsv();
        try
        {
            Write(path, "X,Y,Z\n\n1,2,3\nnot,a,table\n4,5,6\n   \n");
            var wps = TrajectoryIO.ImportCsv(path);
            Assert.Equal(2, wps.Count);
            Assert.Equal(1, wps[0].X, 6);
            Assert.Equal(4, wps[1].X, 6);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Import_DecimalSeparatorIsInvariant_UnderRuLocale()
    {
        var saved = CultureInfo.CurrentCulture;
        string path = TempCsv();
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
            Write(path, "X,Y,Z\n1.5,2.25,3.125\n");
            var wps = TrajectoryIO.ImportCsv(path);
            Assert.Single(wps);
            Assert.Equal(1.5, wps[0].X, 6);
            Assert.Equal(2.25, wps[0].Y, 6);
            Assert.Equal(3.125, wps[0].Z, 6);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
            File.Delete(path);
        }
    }

    [Fact]
    public void Import_EmptyFile_ReturnsEmpty()
    {
        string path = TempCsv();
        try
        {
            Write(path, "");
            Assert.Empty(TrajectoryIO.ImportCsv(path));
        }
        finally { File.Delete(path); }
    }
}
