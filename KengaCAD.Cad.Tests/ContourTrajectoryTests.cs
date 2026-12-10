using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SkiaSharp;
using Xunit;

namespace KengaCAD.Cad.Tests;

/// <summary>
/// Сквозной сценарий «чертёж из AutoCAD → траектория робота»: DXF → сущности → контур → точки TCP.
///
/// Раньше этот путь был разорван: круг в траекторию попадал одной точкой в центре, дуга
/// терялась, замкнутая полилиния шла по вершинам. Здесь проверяется, что после импорта DXF
/// контур превращается в реальный путь с точками на окружности.
/// </summary>
public class ContourTrajectoryTests
{
    private static readonly System.Windows.Media.Color Red = System.Windows.Media.Color.FromRgb(255, 0, 0);

    private static string TempDxf() => Path.Combine(Path.GetTempPath(), $"kenga_ct_{Guid.NewGuid():N}.dxf");

    /// <summary>Тот же маппинг, что в MainWindow.GetTrajectoryFromEntities.</summary>
    private static List<ContourPrimitive> ToPrimitives(IEnumerable<CadEntity> entities)
    {
        var prims = new List<ContourPrimitive>();
        foreach (var entity in entities)
        {
            switch (entity)
            {
                case LineEntity line:
                    prims.Add(ContourPrimitive.Line(line.Start.X, line.Start.Y, line.End.X, line.End.Y));
                    break;
                case ArcEntity arc:
                    prims.Add(ContourPrimitive.Arc(arc.Center.X, arc.Center.Y, arc.Radius,
                        arc.StartAngle, arc.SweepAngle));
                    break;
                case CircleEntity circle:
                    prims.Add(ContourPrimitive.Circle(circle.Center.X, circle.Center.Y, circle.Radius));
                    break;
                case RectangleEntity rect:
                    prims.Add(ContourPrimitive.Line(rect.X0, rect.Y0, rect.X1, rect.Y0));
                    prims.Add(ContourPrimitive.Line(rect.X1, rect.Y0, rect.X1, rect.Y1));
                    prims.Add(ContourPrimitive.Line(rect.X1, rect.Y1, rect.X0, rect.Y1));
                    prims.Add(ContourPrimitive.Line(rect.X0, rect.Y1, rect.X0, rect.Y0));
                    break;
                case PolylineEntity pl when pl.Points.Count > 1:
                    for (int i = 1; i < pl.Points.Count; i++)
                        prims.Add(ContourPrimitive.Line(pl.Points[i - 1].X, pl.Points[i - 1].Y,
                            pl.Points[i].X, pl.Points[i].Y));
                    if (pl.IsClosed)
                        prims.Add(ContourPrimitive.Line(pl.Points[^1].X, pl.Points[^1].Y,
                            pl.Points[0].X, pl.Points[0].Y));
                    break;
            }
        }
        return prims;
    }

    private static List<TrajectoryPoint> TrajectoryFromDxf(List<CadEntity> entities, double stepMm)
        => ContourToolpath.Build(ToPrimitives(entities), stepMm);

    [Fact]
    public void Circle_FromDxf_BecomesRingOfPoints()
    {
        string path = TempDxf();
        try
        {
            NetDxfIO.Export(path, new List<CadEntity>
            {
                new CircleEntity(new SKPoint(50, 50), 40, Red, "0")
            });
            var back = NetDxfIO.Import(path);
            var traj = TrajectoryFromDxf(back, 5);

            Assert.True(traj.Count > 40, $"круг дал всего {traj.Count} точек");
            foreach (var p in traj)
                Assert.Equal(40, Math.Sqrt(Math.Pow(p.X - 50, 2) + Math.Pow(p.Y - 50, 2)), 2);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Arc_FromDxf_IsNotLost()
    {
        string path = TempDxf();
        try
        {
            NetDxfIO.Export(path, new List<CadEntity>
            {
                new ArcEntity(new SKPoint(0, 0), 60, 0, 90, Red, "0")
            });
            var back = NetDxfIO.Import(path);
            var traj = TrajectoryFromDxf(back, 5);

            Assert.True(traj.Count > 5, $"дуга дала всего {traj.Count} точек");
            foreach (var p in traj)
                Assert.Equal(60, Math.Sqrt(p.X * p.X + p.Y * p.Y), 2);
            // Концы сектора: (60,0) и (0,60).
            Assert.Equal(60, traj[0].X, 2);
            Assert.Equal(60, traj[^1].Y, 2);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void ClosedPolyline_FromDxf_ReturnsToStart()
    {
        string path = TempDxf();
        try
        {
            NetDxfIO.Export(path, new List<CadEntity>
            {
                new PolylineEntity(new List<SKPoint>
                {
                    new(0, 0), new(100, 0), new(100, 100)
                }, Red, "0", isClosed: true)
            });
            var back = NetDxfIO.Import(path);
            var traj = TrajectoryFromDxf(back, 10);

            Assert.True(traj.Count > 10);
            // Треугольник обязан замкнуться обратно в первую вершину.
            Assert.Equal(0, traj[0].X, 6);
            Assert.Equal(0, traj[0].Y, 6);
            Assert.Equal(0, traj[^1].X, 6);
            Assert.Equal(0, traj[^1].Y, 6);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Rectangle_FromDxf_WalksAllFourSides()
    {
        string path = TempDxf();
        try
        {
            NetDxfIO.Export(path, new List<CadEntity>
            {
                new RectangleEntity(new SKPoint(0, 0), new SKPoint(80, 40), Red, "0")
            });
            var back = NetDxfIO.Import(path);
            var traj = TrajectoryFromDxf(back, 10);

            Assert.True(traj.Count >= 12);
            // Все точки на периметре прямоугольника.
            foreach (var p in traj)
            {
                bool onEdge =
                    Math.Abs(p.X) < 1e-3 || Math.Abs(p.X - 80) < 1e-3 ||
                    Math.Abs(p.Y) < 1e-3 || Math.Abs(p.Y - 40) < 1e-3;
                Assert.True(onEdge, $"точка ({p.X},{p.Y}) вне периметра");
            }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void EmptyDrawing_GivesEmptyTrajectory()
    {
        string path = TempDxf();
        try
        {
            NetDxfIO.Export(path, new List<CadEntity>());
            var traj = TrajectoryFromDxf(NetDxfIO.Import(path), 10);
            Assert.Empty(traj);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
