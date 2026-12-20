using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Импорт программ контроллеров KUKA KRL / ABB RAPID / Fanuc TP / UR Script.
/// Round-trip: экспорт через Postprocessors → импорт → те же точки. Плюс прямой
/// разбор рукописного текста каждого диалекта.
/// </summary>
public class ControllerProgramImporterTests
{
    private static List<TrajectoryPoint> Demo() => new()
    {
        TrajectoryPoint.FromXyz(500, 0, 400, 30, 20, 45),
        TrajectoryPoint.FromXyz(600, 100, 300, 30, 20, 45),
        TrajectoryPoint.FromXyz(700, 0, 400, 30, 20, 45),
    };

    private static string Export(string brand)
    {
        string ext = brand switch
        {
            "kuka" => ".krl",
            "abb" => ".mod",
            "fanuc" => ".ls",
            "ur" => ".urp",
            _ => ".jbi"
        };
        string path = Path.Combine(Path.GetTempPath(), $"kenga_imp_{brand}_{Guid.NewGuid():N}{ext}");
        bool ok = brand switch
        {
            "kuka" => Postprocessors.ExportKukaKrl(Demo(), path, 80),
            "abb" => Postprocessors.ExportAbbRapid(Demo(), path, 80),
            "fanuc" => Postprocessors.ExportFanucTp(Demo(), path, 80),
            "ur" => Postprocessors.ExportUrScript(Demo(), path, 80),
            _ => Postprocessors.ExportYaskawaInform(Demo(), path, 80)
        };
        Assert.True(ok, $"{brand}: экспорт вернул false");
        return path;
    }

    [Fact]
    public void Kuka_RoundTripKeepsPoints()
    {
        string path = Export("kuka");
        try
        {
            Assert.True(ControllerProgramImporter.TryParse(path, out var program));
            Assert.Equal("kuka", program!.Brand);
            Assert.Equal(3, program.Waypoints.Count);
            Assert.Equal(500, program.Waypoints[0].X, 2);
            Assert.Equal(100, program.Waypoints[1].Y, 2);
            Assert.Equal(700, program.Waypoints[2].X, 2);
            // KUKA: A=Rz, B=Ry, C=Rx
            Assert.Equal(45, program.Waypoints[0].Rz, 2);
            Assert.Equal(20, program.Waypoints[0].Ry, 2);
            Assert.Equal(30, program.Waypoints[0].Rx, 2);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Fanuc_RoundTripKeepsPoints()
    {
        string path = Export("fanuc");
        try
        {
            Assert.True(ControllerProgramImporter.TryParse(path, out var program));
            Assert.Equal("fanuc", program!.Brand);
            Assert.Equal(3, program.Waypoints.Count);
            Assert.Equal(500, program.Waypoints[0].X, 2);
            Assert.Equal(300, program.Waypoints[1].Z, 2);
            // Fanuc: W=Rx, P=Ry, R=Rz
            Assert.Equal(30, program.Waypoints[0].Rx, 2);
            Assert.Equal(20, program.Waypoints[0].Ry, 2);
            Assert.Equal(45, program.Waypoints[0].Rz, 2);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Abb_RoundTripKeepsPoints()
    {
        string path = Export("abb");
        try
        {
            Assert.True(ControllerProgramImporter.TryParse(path, out var program));
            Assert.Equal("abb", program!.Brand);
            Assert.Equal(3, program.Waypoints.Count);
            Assert.Equal(500, program.Waypoints[0].X, 2);
            Assert.Equal(100, program.Waypoints[1].Y, 2);
            Assert.Equal(300, program.Waypoints[1].Z, 2);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Ur_RoundTripKeepsPoints()
    {
        string path = Export("ur");
        try
        {
            Assert.True(ControllerProgramImporter.TryParse(path, out var program));
            Assert.Equal("ur", program!.Brand);
            Assert.Equal(3, program.Waypoints.Count);
            // UR хранит метры → импорт возвращает миллиметры
            Assert.Equal(500, program.Waypoints[0].X, 1);
            Assert.Equal(100, program.Waypoints[1].Y, 1);
            Assert.Equal(400, program.Waypoints[2].Z, 1);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Yaskawa_RoundTripKeepsPoints()
    {
        string path = Export("yaskawa");
        try
        {
            Assert.True(ControllerProgramImporter.TryParse(path, out var program));
            Assert.Equal("yaskawa", program!.Brand);
            Assert.Equal(3, program.Waypoints.Count);
            Assert.Equal(500, program.Waypoints[0].X, 2);
            Assert.Equal(600, program.Waypoints[1].X, 2);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    // ── Прямой разбор рукописного текста ────────────────────────────────────────

    [Fact]
    public void ParseKuka_Handwritten()
    {
        const string text = """
DEF prog()
  PTP {X 100.000, Y 200.000, Z 300.000, A 10.000, B 20.000, C 30.000}
  LIN {X 400.000, Y 500.000, Z 600.000, A 10.000, B 20.000, C 30.000} C_DIS
END
""";
        Assert.True(ControllerProgramImporter.TryParseText("kuka", text, out var program));
        Assert.Equal(2, program!.Waypoints.Count);
        Assert.Equal(100, program.Waypoints[0].X, 3);
        Assert.Equal(500, program.Waypoints[1].Y, 3);
        Assert.Equal(10, program.Waypoints[0].Rz, 3);
        Assert.Equal(30, program.Waypoints[0].Rx, 3);
    }

    [Fact]
    public void ParseFanuc_Handwritten()
    {
        const string text = """
/PROG  P
/MN
   1:  L P[1:point1] 80mm/sec CNT30    ;
/POS
P[1:"point1"]{
   GP1:
  UF : 0, UT : 1,
  X = 111.000  mm, Y = 222.000  mm, Z = 333.000  mm,
  W = 10.000  deg, P = 20.000  deg, R = 30.000  deg
};
/END
""";
        Assert.True(ControllerProgramImporter.TryParseText("fanuc", text, out var program));
        Assert.Single(program!.Waypoints);
        var wp = program.Waypoints[0];
        Assert.Equal(111, wp.X, 3);
        Assert.Equal(222, wp.Y, 3);
        Assert.Equal(333, wp.Z, 3);
        Assert.Equal(10, wp.Rx, 3);
        Assert.Equal(30, wp.Rz, 3);
    }

    [Fact]
    public void ParseAbb_Handwritten()
    {
        const string text = """
MODULE m
  PROC main()
    MoveL [[111,222,333],[1,0,0,0],[0,0,0,0],[9E9,9E9,9E9,9E9,9E9,9E9]], v80, fine, tool0;
  ENDPROC
ENDMODULE
""";
        Assert.True(ControllerProgramImporter.TryParseText("abb", text, out var program));
        var wp = program!.Waypoints[0];
        Assert.Equal(111, wp.X, 3);
        Assert.Equal(222, wp.Y, 3);
        Assert.Equal(333, wp.Z, 3);
    }

    [Fact]
    public void ParseUr_Handwritten()
    {
        const string text = """
def prog():
  movel(p[0.111, 0.222, 0.333, 0.5, 0.0, 0.0], a=1.2, v=0.08, r=0.0)
end
""";
        Assert.True(ControllerProgramImporter.TryParseText("ur", text, out var program));
        var wp = program!.Waypoints[0];
        Assert.Equal(111, wp.X, 1);
        Assert.Equal(222, wp.Y, 1);
        Assert.Equal(333, wp.Z, 1);
        // 0.5 рад ≈ 28.65°
        Assert.Equal(0.5 * 180.0 / Math.PI, wp.Rx, 2);
    }

    [Fact]
    public void NoPointsReturnsFalse()
    {
        Assert.False(ControllerProgramImporter.TryParseText("kuka", "DEF prog()\nEND", out _));
        Assert.False(ControllerProgramImporter.TryParseText("unknown_brand", "whatever", out _));
    }

    [Fact]
    public void BrandFromExtension()
    {
        Assert.Equal("kuka", ControllerProgramImporter.BrandFromExtension(".krl"));
        Assert.Equal("abb", ControllerProgramImporter.BrandFromExtension(".mod"));
        Assert.Equal("fanuc", ControllerProgramImporter.BrandFromExtension(".ls"));
        Assert.Equal("ur", ControllerProgramImporter.BrandFromExtension(".urp"));
        Assert.Equal("yaskawa", ControllerProgramImporter.BrandFromExtension(".jbi"));
        Assert.Equal("", ControllerProgramImporter.BrandFromExtension(".txt"));
    }

    [Fact]
    public void QuaternionToEuler_IdentityIsZero()
    {
        var (rx, ry, rz) = ControllerProgramImporter.QuaternionToEuler(1, 0, 0, 0);
        Assert.Equal(0, rx, 3);
        Assert.Equal(0, ry, 3);
        Assert.Equal(0, rz, 3);
    }

    // ── Операции (MoveJ/MoveL/IO/WAIT) ──────────────────────────────────────────

    [Fact]
    public void Yaskawa_ParsesOperations()
    {
        const string text = """
/JOB
//POS
C00000=100,200,300,0,0,0
C00001=400,500,600,0,0,0
//INST
NOP
MOVJ C00000 VJ=50.00
MOVL C00001 V=80.0 CNT30
DOUT OT#(5) ON
TIMER T=2.50
END
/END
""";
        Assert.True(ControllerProgramImporter.TryParseText("yaskawa", text, out var program));
        var ops = program!.Operations;
        Assert.Equal(4, ops.Count);
        Assert.Equal("MoveJ", ops[0].Type);
        Assert.Equal(1, ops[0].WaypointIndex);
        Assert.Equal("MoveL", ops[1].Type);
        Assert.Equal(2, ops[1].WaypointIndex);
        Assert.Equal(80, ops[1].Speed, 1);
        Assert.Equal("IO", ops[2].Type);
        Assert.Equal("DO5", ops[2].IoChannel);
        Assert.True(ops[2].IoValue);
        Assert.Equal("WAIT", ops[3].Type);
        Assert.Equal(2500, ops[3].WaitMs, 1);
    }

    [Fact]
    public void Kuka_ParsesOperations()
    {
        const string text = """
DEF prog()
  $VEL.CP = 0.080
  PTP {X 100.000, Y 200.000, Z 300.000, A 0.000, B 0.000, C 0.000}
  LIN {X 400.000, Y 500.000, Z 600.000, A 0.000, B 0.000, C 0.000}
  $OUT[3] = TRUE
  WAIT SEC 1.25
END
""";
        Assert.True(ControllerProgramImporter.TryParseText("kuka", text, out var program));
        var ops = program!.Operations;
        Assert.Equal(4, ops.Count);
        Assert.Equal("MoveJ", ops[0].Type);
        Assert.Equal(80, ops[0].Speed, 1); // $VEL.CP 0.08 м/с → 80 мм/с
        Assert.Equal("MoveL", ops[1].Type);
        Assert.Equal("IO", ops[2].Type);
        Assert.Equal("DO3", ops[2].IoChannel);
        Assert.True(ops[2].IoValue);
        Assert.Equal("WAIT", ops[3].Type);
        Assert.Equal(1250, ops[3].WaitMs, 1);
    }

    [Fact]
    public void Abb_ParsesOperations()
    {
        const string text = """
MODULE m
  PROC main()
    MoveL [[111,222,333],[1,0,0,0],[0,0,0,0],[9E9,9E9,9E9,9E9,9E9,9E9]], v100, fine, tool0;
    SetDO do7, 1;
    WaitTime 0.75;
  ENDPROC
ENDMODULE
""";
        Assert.True(ControllerProgramImporter.TryParseText("abb", text, out var program));
        var ops = program!.Operations;
        Assert.Equal(3, ops.Count);
        Assert.Equal("MoveL", ops[0].Type);
        Assert.Equal(100, ops[0].Speed, 1);
        Assert.Equal("IO", ops[1].Type);
        Assert.Equal("DO7", ops[1].IoChannel);
        Assert.True(ops[1].IoValue);
        Assert.Equal("WAIT", ops[2].Type);
        Assert.Equal(750, ops[2].WaitMs, 1);
    }

    [Fact]
    public void Fanuc_ParsesOperations()
    {
        const string text = """
/PROG  P
/MN
   1:  L P[1:point1] 80mm/sec CNT30    ;
   2:  J P[2:point2] 50% FINE    ;
   3:  DO[4]=ON ;
   4:  WAIT  1.50 sec ;
/POS
P[1:"point1"]{
   GP1:
  UF : 0, UT : 1,
  X = 111.000  mm, Y = 222.000  mm, Z = 333.000  mm,
  W = 0.000  deg, P = 0.000  deg, R = 0.000  deg
};
P[2:"point2"]{
   GP1:
  UF : 0, UT : 1,
  X = 444.000  mm, Y = 555.000  mm, Z = 666.000  mm,
  W = 0.000  deg, P = 0.000  deg, R = 0.000  deg
};
/END
""";
        Assert.True(ControllerProgramImporter.TryParseText("fanuc", text, out var program));
        var ops = program!.Operations;
        Assert.Equal(4, ops.Count);
        Assert.Equal("MoveL", ops[0].Type);
        Assert.Equal(1, ops[0].WaypointIndex);
        Assert.Equal(80, ops[0].Speed, 1);
        Assert.Equal("MoveJ", ops[1].Type);
        Assert.Equal(2, ops[1].WaypointIndex);
        Assert.Equal("IO", ops[2].Type);
        Assert.Equal("DO4", ops[2].IoChannel);
        Assert.True(ops[2].IoValue);
        Assert.Equal("WAIT", ops[3].Type);
        Assert.Equal(1500, ops[3].WaitMs, 1);
    }

    [Fact]
    public void Ur_ParsesOperations()
    {
        const string text = """
def prog():
  set_digital_out(2, True)
  sleep(0.5)
  movel(p[0.111, 0.222, 0.333, 0.0, 0.0, 0.0], a=1.2, v=0.08, r=0.0)
end
""";
        Assert.True(ControllerProgramImporter.TryParseText("ur", text, out var program));
        var ops = program!.Operations;
        Assert.Equal(3, ops.Count);
        Assert.Equal("IO", ops[0].Type);
        Assert.Equal("DO3", ops[0].IoChannel); // 0-based индекс → DO3
        Assert.True(ops[0].IoValue);
        Assert.Equal("WAIT", ops[1].Type);
        Assert.Equal(500, ops[1].WaitMs, 1);
        Assert.Equal("MoveL", ops[2].Type);
        Assert.Equal(80, ops[2].Speed, 1); // 0.08 м/с → 80 мм/с
    }
}
