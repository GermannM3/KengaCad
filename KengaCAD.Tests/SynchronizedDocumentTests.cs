using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KengaCAD;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Синхронный документ: чертёж, траектория и программа движений живут в одном
/// <see cref="CadDocument"/> и сохраняются в .kengacad вместе. Открыл чертёж —
/// получил и его программу, сохранил — сохранил и её (а не склеил два файла).
/// </summary>
public class SynchronizedDocumentTests
{
    private static readonly CadColor White = CadColor.FromRgb(255, 255, 255);

    private static CadDocument BuildDocWithProgram()
    {
        var doc = new CadDocument { Name = "Фланец" };
        doc.Entities.Add(new LineEntity(new Point2D(0, 0), new Point2D(100, 0), White, "0"));
        doc.Entities.Add(new CircleEntity(new Point2D(50, 50), 10, White, "0"));
        doc.ProgramWaypoints.Add(new ProgramWaypoint
        {
            Index = 1, X = 0, Y = 0, Z = 5, Rx = 180, Ry = 0, Rz = 0, Speed = 120, Accel = 300
        });
        doc.ProgramWaypoints.Add(new ProgramWaypoint
        {
            Index = 2, X = 100, Y = 0, Z = 0, Rx = 180, Ry = 0, Rz = 0, Speed = 80, Accel = 200
        });
        doc.ProgramOperations.Add(new ProgramOperation
        {
            Index = 1, Type = "MoveJ", WaypointIndex = 1, Speed = 120, Accel = 300
        });
        doc.ProgramOperations.Add(new ProgramOperation
        {
            Index = 2, Type = "MoveL", WaypointIndex = 2, Speed = 80, Accel = 200, ZonePercent = 30
        });
        return doc;
    }

    [Fact]
    public void ProgramSurvivesDocumentRoundTrip()
    {
        var doc = BuildDocWithProgram();
        string json = DocumentSerializer.Serialize(doc);
        var back = DocumentSerializer.Deserialize(json);

        Assert.Equal(2, back.Entities.Count);
        Assert.Equal(2, back.ProgramWaypoints.Count);
        Assert.Equal(2, back.ProgramOperations.Count);

        var w2 = back.ProgramWaypoints[1];
        Assert.Equal(100, w2.X, 6);
        Assert.Equal(80, w2.Speed, 6);
        Assert.Equal(180, w2.Rx, 6);

        var op2 = back.ProgramOperations[1];
        Assert.Equal("MoveL", op2.Type);
        Assert.Equal(2, op2.WaypointIndex);
        Assert.Equal(30, op2.ZonePercent, 6);
    }

    [Fact]
    public void ProgramSurvivesFileSaveLoad()
    {
        var doc = BuildDocWithProgram();
        string path = Path.Combine(Path.GetTempPath(), "kengacad_sync_" + Guid.NewGuid().ToString("N") + ".kengacad");
        try
        {
            DocumentSerializer.Save(path, doc);
            var back = DocumentMigration.LoadAny(path);
            Assert.Equal(2, back.ProgramWaypoints.Count);
            Assert.Equal(2, back.ProgramOperations.Count);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void OldDocumentWithoutProgramStillLoads()
    {
        // Файл версии 3.1.0 без полей программы: чертёж читается, программа пустая.
        string json = "{\"Version\":\"3.1.0\",\"Name\":\"Старый\",\"Entities\":[],\"Blocks\":[],\"Layers\":[],\"CurrentLayer\":\"0\"}";
        var back = DocumentSerializer.Deserialize(json);
        Assert.Equal("Старый", back.Name);
        Assert.Empty(back.ProgramWaypoints);
        Assert.Empty(back.ProgramOperations);
    }

    [Fact]
    public void ClearResetsProgramTogetherWithEntities()
    {
        var doc = BuildDocWithProgram();
        doc.Clear();
        Assert.Empty(doc.Entities);
        Assert.Empty(doc.ProgramWaypoints);
        Assert.Empty(doc.ProgramOperations);
    }

    [Fact]
    public void ProgramIsWrittenToCurrentVersion()
    {
        var doc = BuildDocWithProgram();
        string json = DocumentSerializer.Serialize(doc);
        Assert.Contains("ProgramWaypoints", json);
        Assert.Contains("ProgramOperations", json);
        Assert.Contains("3.2.0", json);
    }
}