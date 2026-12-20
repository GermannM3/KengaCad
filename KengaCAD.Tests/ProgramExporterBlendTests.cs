using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Зоны непрерывного пути в программе ячейки (MoveL/MoveJ + IO/WAIT).
/// Раньше зоны были зашиты в код постпроцессора (KUKA всегда C_DIS, ABB всегда z50,
/// Fanuc всегда CNT100, Yaskawa и UR без зон). Теперь — из PathBlending по настройке.
/// </summary>
public class ProgramExporterBlendTests
{
    // 4 точки: подход MoveJ(1), затем три линейных движения (2, 3, 4) с IO между 2 и 3.
    // По PathBlending первое и последнее линейное — точные, среднее (точка 3) — по проценту.
    private static (List<ProgramWaypoint> Wps, List<ProgramOperation> Ops) Program()
    {
        var wps = new List<ProgramWaypoint>
        {
            new() { Index = 1, X = 500, Y = 0, Z = 400, Rx = 180, Speed = 80 },
            new() { Index = 2, X = 600, Y = 100, Z = 300, Rx = 180, Speed = 80 },
            new() { Index = 3, X = 700, Y = 0, Z = 400, Rx = 180, Speed = 80 },
            new() { Index = 4, X = 800, Y = 100, Z = 300, Rx = 180, Speed = 80 },
        };
        var ops = new List<ProgramOperation>
        {
            new() { Index = 1, Type = "MoveJ", WaypointIndex = 1, Speed = 80 },
            new() { Index = 2, Type = "MoveL", WaypointIndex = 2, Speed = 80 },
            new() { Index = 3, Type = "IO", IoChannel = "DO1", IoValue = true },
            new() { Index = 4, Type = "MoveL", WaypointIndex = 3, Speed = 80 },
            new() { Index = 5, Type = "MoveL", WaypointIndex = 4, Speed = 80 },
        };
        return (wps, ops);
    }

    private static string Export(string brand, double blendPercent, IEnumerable<int>? exactPoints = null)
    {
        var (wps, ops) = Program();
        string path = Path.Combine(Path.GetTempPath(), $"kenga_cell_{brand}_{Guid.NewGuid():N}.txt");
        try
        {
            Assert.True(ProgramExporter.Export(brand, wps, ops, path, 80, blendPercent, exactPoints),
                $"{brand}: экспорт вернул false");
            return File.ReadAllText(path);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Kuka_ExactByDefaultHasNoCdisOnLin()
    {
        var text = Export("kuka", 0);
        // $APO.CDIS в шапке остаётся (это настройка контроллера), но в LIN-движении зоны нет
        Assert.DoesNotContain("C 180.000} C_DIS", text);
        Assert.Contains("LIN {X 700.000", text);
    }

    [Fact]
    public void Kuka_BlendWritesCdisOnMiddleMove()
    {
        var text = Export("kuka", 20);
        // середина (точка 3) — C_DIS; первое и последнее линейное — точные.
        // KRL: A = Rz, B = Ry, C = Rx (у точек Rz = 0, Rx = 180).
        Assert.Contains("LIN {X 700.000, Y 0.000, Z 400.000, A 0.000, B 0.000, C 180.000} C_DIS", text);
        Assert.DoesNotContain("LIN {X 600.000, Y 100.000, Z 300.000, A 0.000, B 0.000, C 180.000} C_DIS", text);
        Assert.DoesNotContain("LIN {X 800.000, Y 100.000, Z 300.000, A 0.000, B 0.000, C 180.000} C_DIS", text);
    }

    [Fact]
    public void Abb_BlendWritesZoneInsteadOfHardcodedZ50()
    {
        var text = Export("abb", 20);
        Assert.Contains("z10", text);
        Assert.DoesNotContain("z50", text);
        // MoveJ (подход) — точный
        Assert.Contains("v80, fine, tool0;", text);
    }

    [Fact]
    public void Abb_ExactByDefaultWritesFine()
    {
        var text = Export("abb", 0);
        Assert.Contains("v80, fine, tool0;", text);
        Assert.DoesNotContain("z10", text);
    }

    [Fact]
    public void Fanuc_BlendWritesCntInsteadOfHardcodedCnt100()
    {
        var text = Export("fanuc", 30);
        Assert.Contains("CNT30", text);
        Assert.DoesNotContain("CNT100", text);
    }

    [Fact]
    public void Fanuc_ExactByDefaultWritesFine()
    {
        var text = Export("fanuc", 0);
        Assert.Contains("FINE", text);
        Assert.DoesNotContain("CNT", text);
    }

    [Fact]
    public void Ur_BlendWritesRadius()
    {
        var text = Export("ur", 50);
        // 50% от 173.205 мм (точка 3 → 4) = 0.0866 м
        Assert.Contains("r=0.0866", text);
        Assert.Contains("r=0.0000", text);
    }

    [Fact]
    public void Ur_ExactByDefaultWritesZeroRadius()
    {
        var text = Export("ur", 0);
        Assert.Contains("r=0.0000", text);
        Assert.DoesNotContain("r=0.0866", text);
    }

    [Fact]
    public void Yaskawa_BlendWritesCntOnMovel()
    {
        var text = Export("yaskawa", 20);
        // C00001 = точка 2 (начало линейных) — FINE; C00002 = середина — CNT20;
        // C00003 = конец — FINE
        Assert.Contains("MOVL C00001 V=80.0 FINE", text);
        Assert.Contains("MOVL C00002 V=80.0 CNT20", text);
        Assert.Contains("MOVL C00003 V=80.0 FINE", text);
    }

    [Fact]
    public void Yaskawa_ExactByDefaultWritesFine()
    {
        var text = Export("yaskawa", 0);
        Assert.Contains("MOVL C00001 V=80.0 FINE", text);
        Assert.Contains("MOVL C00002 V=80.0 FINE", text);
        Assert.Contains("MOVL C00003 V=80.0 FINE", text);
        Assert.DoesNotContain("CNT", text);
    }

    [Fact]
    public void ExactPointKeepsMovelPrecise()
    {
        // Точка 3 помечена как обязательная (сварка) — зона не ставится даже при blendPercent > 0.
        var text = Export("yaskawa", 20, new[] { 3 });
        Assert.Contains("MOVL C00002 V=80.0 FINE", text);
        Assert.DoesNotContain("CNT20", text);
    }

    [Fact]
    public void IosAndWaitsSurviveAlongsideZones()
    {
        var text = Export("yaskawa", 20);
        Assert.Contains("DOUT OT#(1) ON", text);

        var (wps, ops) = Program();
        ops.Add(new ProgramOperation { Index = 6, Type = "WAIT", WaitMs = 500 });
        ops.Add(new ProgramOperation { Index = 7, Type = "MoveL", WaypointIndex = 4, Speed = 80 });
        string path = Path.Combine(Path.GetTempPath(), $"kenga_cell_wait_{Guid.NewGuid():N}.jbi");
        try
        {
            Assert.True(ProgramExporter.Export("yaskawa", wps, ops, path, 80, blendPercent: 20));
            var withWait = File.ReadAllText(path);
            Assert.Contains("TIMER T=0.50", withWait);
            Assert.Contains("DOUT OT#(1) ON", withWait);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
