using System;
using System.Collections.Generic;
using System.Linq;
using KengaCAD;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Тесты послойных срезов mesh-модели: пересечение с плоскостью,
/// сборка отрезков в контуры, слои.
/// </summary>
public class MeshSlicerTests
{
    /// <summary>Куб 0..s по всем осям (12 треугольников).</summary>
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
            0, 1, 2,  0, 2, 3,     // низ
            4, 6, 5,  4, 7, 6,     // верх
            0, 5, 1,  0, 4, 5,     // передняя (y=0)
            2, 6, 7,  2, 7, 3,     // задняя (y=v)
            3, 7, 4,  3, 4, 0,     // левая (x=0)
            1, 5, 6,  1, 6, 2      // правая (x=v)
        };
        return new MeshData { Positions = positions, Indices = indices };
    }

    [Fact]
    public void CubeSliceAtMidHeightGivesSquareContour()
    {
        var mesh = Cube(10);

        var contours = MeshSlicer.SliceContours(mesh, 5);

        Assert.Single(contours);
        var c = contours[0];
        Assert.True(c.IsClosed);
        // Грань куба разбита на 2 треугольника — срез даёт ломаную с точками
        // на диагоналях граней (не менее 4 точек), периметр при этом точный.
        Assert.True(c.Points.Count >= 4, $"точек в контуре: {c.Points.Count}");
        Assert.Equal(40.0, c.LengthMm, 3); // квадрат 10×10
    }

    [Fact]
    public void CubeSliceAtDifferentHeightSameSquare()
    {
        var mesh = Cube(10);

        var contours = MeshSlicer.SliceContours(mesh, 7);

        Assert.Single(contours);
        Assert.True(contours[0].IsClosed);
        Assert.Equal(40.0, contours[0].LengthMm, 3);
    }

    [Fact]
    public void TwoCubesGiveTwoContours()
    {
        // Внешний куб 0..10 и внутренний 2..8 — срез даёт внешний квадрат
        // и внутренний квадрат (эмуляция «отверстия» в детали).
        var outer = Cube(10);
        var inner = Cube(6); // 0..6
        // Сдвигаем внутренний куб на (2,2,2): смещение позиций
        var shifted = new float[inner.Positions.Length];
        for (int i = 0; i + 2 < inner.Positions.Length; i += 3)
        {
            shifted[i] = inner.Positions[i] + 2;
            shifted[i + 1] = inner.Positions[i + 1] + 2;
            shifted[i + 2] = inner.Positions[i + 2] + 2;
        }
        var combined = new MeshData
        {
            Positions = outer.Positions.Concat(shifted).ToArray(),
            Indices = outer.Indices.Concat(inner.Indices.Select(i => i + 8)).ToArray()
        };

        var contours = MeshSlicer.SliceContours(combined, 5);

        Assert.Equal(2, contours.Count);
        var perims = contours.Select(c => c.LengthMm).OrderBy(p => p).ToList();
        Assert.Equal(24.0, perims[0], 3); // внутренний квадрат 6×6
        Assert.Equal(40.0, perims[1], 3); // внешний квадрат 10×10
        Assert.All(contours, c => Assert.True(c.IsClosed));
    }

    [Fact]
    public void SliceOutsideModelIsEmpty()
    {
        var mesh = Cube(10);

        var segments = MeshSlicer.Slice(mesh, 100);
        var contours = MeshSlicer.SliceContours(mesh, 100);

        Assert.Empty(segments);
        Assert.Empty(contours);
    }

    [Fact]
    public void EmptyMeshIsEmpty()
    {
        var mesh = new MeshData();

        var segments = MeshSlicer.Slice(mesh, 5);
        var contours = MeshSlicer.SliceContours(mesh, 5);

        Assert.Empty(segments);
        Assert.Empty(contours);
    }

    [Fact]
    public void FlatTriangleInPlaneGivesTriangleContour()
    {
        // Плоский треугольник, лежащий в плоскости среза
        var mesh = new MeshData
        {
            Positions = new float[] { 0, 0, 5,  10, 0, 5,  5, 10, 5 },
            Indices = new int[] { 0, 1, 2 }
        };

        var segments = MeshSlicer.Slice(mesh, 5);
        var contours = MeshSlicer.SliceContours(mesh, 5);

        Assert.Equal(3, segments.Count);
        Assert.Single(contours);
        Assert.True(contours[0].IsClosed);
        Assert.Equal(3, contours[0].Points.Count);
    }

    [Fact]
    public void LayerContoursCoversRangeWithStep()
    {
        var mesh = Cube(10);

        var layers = MeshSlicer.LayerContours(mesh, 1, 9, 4);

        // Слои: z=1, 5, 9 — все внутри куба
        Assert.Equal(3, layers.Count);
        Assert.Equal(1.0, layers[0].Z, 6);
        Assert.Equal(5.0, layers[1].Z, 6);
        Assert.Equal(9.0, layers[2].Z, 6);
        Assert.All(layers, l =>
        {
            Assert.Single(l.Contours);
            Assert.True(l.Contours[0].IsClosed);
        });
    }

    [Fact]
    public void LayerContoursSkipsEmptyLayers()
    {
        var mesh = Cube(10);

        // Слои 1,5,9,13,17: внутри куба только 1,5,9
        var layers = MeshSlicer.LayerContours(mesh, 1, 17, 4);

        Assert.Equal(3, layers.Count);
    }

    [Fact]
    public void SliceSegmentsHaveEndpointsOnSquareBorder()
    {
        var mesh = Cube(10);

        var segments = MeshSlicer.Slice(mesh, 5);

        // 4 боковых грани × 2 треугольника = 8 отрезков среза
        Assert.Equal(8, segments.Count);
        Assert.All(segments, s =>
        {
            foreach (var p in new[] { s.Start, s.End })
            {
                bool onBorder = Math.Abs(p.X) < 1e-6 || Math.Abs(p.X - 10) < 1e-6
                    || Math.Abs(p.Y) < 1e-6 || Math.Abs(p.Y - 10) < 1e-6;
                Assert.True(onBorder, $"точка среза ({p.X},{p.Y}) не на границе квадрата");
            }
        });
    }
}