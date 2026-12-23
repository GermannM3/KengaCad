using System;
using System.Collections.Generic;
using System.Linq;
using KengaCAD;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Тесты CAM-траектории по слоям среза: подвод на безопасной высоте,
/// врезание, обход контура с шагом, отвод, ориентация фрезы вниз.
/// </summary>
public class LayerCamToolpathTests
{
    /// <summary>Куб 0..s по всем осям.</summary>
    private static MeshData Cube(double s = 10)
    {
        float v = (float)s;
        var positions = new float[]
        {
            0, 0, 0,   v, 0, 0,   v, v, 0,   0, v, 0,
            0, 0, v,   v, 0, v,   v, v, v,   0, v, v
        };
        var indices = new int[]
        {
            0, 1, 2,  0, 2, 3,
            4, 6, 5,  4, 7, 6,
            0, 5, 1,  0, 4, 5,
            2, 6, 7,  2, 7, 3,
            3, 7, 4,  3, 4, 0,
            1, 5, 6,  1, 6, 2
        };
        return new MeshData { Positions = positions, Indices = indices };
    }

    [Fact]
    public void EmptyMeshReturnsEmpty()
    {
        var pts = LayerCamToolpath.Build(new MeshData(), 0, 10, 2);

        Assert.Empty(pts);
    }

    [Fact]
    public void ZeroStepZReturnsEmpty()
    {
        var pts = LayerCamToolpath.Build(Cube(), 0, 10, 0);

        Assert.Empty(pts);
    }

    [Fact]
    public void BuildCubeProducesPoints()
    {
        var pts = LayerCamToolpath.Build(Cube(), 1, 9, 4);

        Assert.NotEmpty(pts);
    }

    [Fact]
    public void FirstPointIsSafeApproachAboveLayer()
    {
        var pts = LayerCamToolpath.Build(Cube(), 5, 5, 1, contourStepMm: 2, safeZMm: 10);

        // Слой один (z=5): первая точка — подвод на z+safeZ
        Assert.Equal(15.0, pts[0].Z, 6);
        // Вторая — врезание на глубину слоя, XY совпадает с подводом
        Assert.Equal(5.0, pts[1].Z, 6);
        Assert.Equal(pts[0].X, pts[1].X, 6);
        Assert.Equal(pts[0].Y, pts[1].Y, 6);
    }

    [Fact]
    public void LastPointIsRetractAboveLayer()
    {
        var pts = LayerCamToolpath.Build(Cube(), 5, 5, 1, contourStepMm: 2, safeZMm: 10);

        Assert.Equal(15.0, pts[^1].Z, 6);
        Assert.Equal(5.0, pts[^2].Z, 6);
    }

    [Fact]
    public void AllPointsLieOnLayerOrSafeHeight()
    {
        var pts = LayerCamToolpath.Build(Cube(), 1, 9, 4, contourStepMm: 2, safeZMm: 10);

        // Слои: 1, 5, 9 → Z точек только z или z+10
        foreach (var p in pts)
        {
            bool onLayer = Math.Abs(p.Z - 1) < 1e-6 || Math.Abs(p.Z - 5) < 1e-6
                || Math.Abs(p.Z - 9) < 1e-6;
            bool onSafe = Math.Abs(p.Z - 11) < 1e-6 || Math.Abs(p.Z - 15) < 1e-6
                || Math.Abs(p.Z - 19) < 1e-6;
            Assert.True(onLayer || onSafe, $"неожиданная высота Z={p.Z}");
        }
    }

    [Fact]
    public void ToolOrientationIsDown()
    {
        var pts = LayerCamToolpath.Build(Cube(), 5, 5, 1);

        Assert.All(pts, p =>
        {
            Assert.Equal(180.0, p.Rx, 6);
            Assert.Equal(0.0, p.Ry, 6);
            Assert.Equal(0.0, p.Rz, 6);
        });
    }

    [Fact]
    public void MoreLayersGiveMorePoints()
    {
        var coarse = LayerCamToolpath.Build(Cube(), 1, 9, 8); // 1 слой (z=1, 9)
        var fine = LayerCamToolpath.Build(Cube(), 1, 9, 2);   // 5 слоёв

        Assert.True(fine.Count > coarse.Count,
            $"тонкая сетка {fine.Count} должна дать больше точек, чем грубая {coarse.Count}");
    }

    [Fact]
    public void ContourPointsRespectStep()
    {
        // Один слой, один контур. Проверяем шаг на сегментах обхода:
        // исключаем подвод/врезание (первые 2) и отвод (последний).
        double stepMm = 2.0;
        var pts = LayerCamToolpath.Build(Cube(), 5, 5, 1, contourStepMm: stepMm, safeZMm: 10);
        var contour = pts.Skip(2).Take(pts.Count - 3).ToList();

        Assert.True(contour.Count >= 2);
        for (int i = 0; i + 1 < contour.Count; i++)
        {
            double dx = contour[i + 1].X - contour[i].X;
            double dy = contour[i + 1].Y - contour[i].Y;
            double d = Math.Sqrt(dx * dx + dy * dy);
            // Каждый шаг не длиннее шага дискретизации (с допуском на округление).
            Assert.True(d <= stepMm + 1e-6, $"шаг {d:F3} мм больше {stepMm} мм");
        }
    }

    [Fact]
    public void ZeroContourStepFallsBackToDefault()
    {
        var pts = LayerCamToolpath.Build(Cube(), 5, 5, 1, contourStepMm: 0);

        Assert.NotEmpty(pts);
    }

    [Fact]
    public void ToolRadiusOffsetsContourOutward()
    {
        // Куб 0..10, радиус фрезы 2 мм: все точки траектории должны лежать
        // снаружи квадрата [0,10]×[0,10] (на расстоянии радиуса от контура).
        var pts = LayerCamToolpath.Build(Cube(), 5, 5, 1, contourStepMm: 2, safeZMm: 10, toolRadiusMm: 2);

        Assert.NotEmpty(pts);
        Assert.All(pts, p =>
        {
            bool outside = p.X < -1e-6 || p.X > 10 + 1e-6 || p.Y < -1e-6 || p.Y > 10 + 1e-6;
            Assert.True(outside, $"точка ({p.X:F3},{p.Y:F3}) внутри контура при радиусе 2 мм");
        });
    }

    [Fact]
    public void ZeroToolRadiusKeepsContourOnBorder()
    {
        var pts = LayerCamToolpath.Build(Cube(), 5, 5, 1, contourStepMm: 2, safeZMm: 10, toolRadiusMm: 0);

        Assert.NotEmpty(pts);
        Assert.All(pts, p =>
        {
            bool onBorder = Math.Abs(p.X) < 1e-6 || Math.Abs(p.X - 10) < 1e-6
                || Math.Abs(p.Y) < 1e-6 || Math.Abs(p.Y - 10) < 1e-6;
            Assert.True(onBorder, $"точка ({p.X:F3},{p.Y:F3}) не на границе куба");
        });
    }

    [Fact]
    public void ToolRadiusIncreasesContourLength()
    {
        var plain = LayerCamToolpath.Build(Cube(), 5, 5, 1, contourStepMm: 2);
        var offset = LayerCamToolpath.Build(Cube(), 5, 5, 1, contourStepMm: 2, toolRadiusMm: 2);

        // Периметр обхода с коррекцией больше: квадрат 14×14 против 10×10.
        double plainLen = PathLength(plain);
        double offsetLen = PathLength(offset);
        Assert.True(offsetLen > plainLen, $"длина с коррекцией {offsetLen:F1} должна быть больше {plainLen:F1}");
    }

    [Fact]
    public void NegativeToolRadiusTreatedAsZero()
    {
        var neg = LayerCamToolpath.Build(Cube(), 5, 5, 1, contourStepMm: 2, toolRadiusMm: -3);
        var zero = LayerCamToolpath.Build(Cube(), 5, 5, 1, contourStepMm: 2, toolRadiusMm: 0);

        Assert.Equal(zero.Count, neg.Count);
    }

    private static double PathLength(List<TrajectoryPoint> pts)
    {
        double len = 0;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            double dx = pts[i + 1].X - pts[i].X;
            double dy = pts[i + 1].Y - pts[i].Y;
            double dz = pts[i + 1].Z - pts[i].Z;
            len += Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
        return len;
    }
}