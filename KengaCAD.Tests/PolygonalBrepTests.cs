using System;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Полигональный B-Rep: топология поверх MeshData
/// (вершины/рёбра/грани, замкнутость, manifold, объём, площадь, слияние).
/// </summary>
public class PolygonalBrepTests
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
    public void CubeHasExpectedTopology()
    {
        var brep = PolygonalBrep.FromMesh(Cube(10));
        Assert.Equal(8, brep.Vertices.Count);
        // 12 рёбер куба + 6 диагоналей граней = 18 уникальных рёбер
        Assert.Equal(18, brep.Edges.Count);
        Assert.Equal(12, brep.Faces.Count);
    }

    [Fact]
    public void CubeIsClosedAndManifold()
    {
        var brep = PolygonalBrep.FromMesh(Cube(10));
        Assert.True(brep.IsClosed());
        Assert.True(brep.IsManifold());
    }

    [Fact]
    public void CubeVolumeIs1000()
    {
        var brep = PolygonalBrep.FromMesh(Cube(10));
        Assert.True(Math.Abs(brep.Volume() - 1000) < 1e-6, $"Volume={brep.Volume()}");
    }

    [Fact]
    public void CubeSurfaceAreaIs600()
    {
        var brep = PolygonalBrep.FromMesh(Cube(10));
        Assert.True(Math.Abs(brep.SurfaceArea() - 600) < 1e-6, $"Area={brep.SurfaceArea()}");
    }

    [Fact]
    public void SingleTriangleIsNotClosed()
    {
        var mesh = new MeshData
        {
            Positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 },
            Indices = new int[] { 0, 1, 2 }
        };
        var brep = PolygonalBrep.FromMesh(mesh);
        // Открытая поверхность: ребро инцидентно 1 грани → не замкнут,
        // но при этом manifold (≤ 2 граней на ребро)
        Assert.False(brep.IsClosed());
        Assert.True(brep.IsManifold());
        Assert.Equal(3, brep.Edges.Count);
    }

    [Fact]
    public void DuplicateVerticesAreDeduplicated()
    {
        // Куб с дублированными позициями (каждая вершина 3 раза)
        var pos = new float[24 * 3];
        var src = Cube(10).Positions;
        for (int i = 0; i < 8; i++)
        {
            pos[i * 3] = src[i * 3];
            pos[i * 3 + 1] = src[i * 3 + 1];
            pos[i * 3 + 2] = src[i * 3 + 2];
            pos[(8 + i) * 3] = src[i * 3];
            pos[(8 + i) * 3 + 1] = src[i * 3 + 1];
            pos[(8 + i) * 3 + 2] = src[i * 3 + 2];
            pos[(16 + i) * 3] = src[i * 3];
            pos[(16 + i) * 3 + 1] = src[i * 3 + 1];
            pos[(16 + i) * 3 + 2] = src[i * 3 + 2];
        }
        var mesh = new MeshData { Positions = pos, Indices = Cube(10).Indices };
        var brep = PolygonalBrep.FromMesh(mesh);
        Assert.Equal(8, brep.Vertices.Count); // дубликаты схлопнуты
    }

    [Fact]
    public void MergeCombinesTopology()
    {
        var a = PolygonalBrep.FromMesh(Cube(10));
        var bMesh = Cube(10);
        // Второй куб сдвинут
        var pos2 = new float[bMesh.Positions.Length];
        for (int i = 0; i + 2 < bMesh.Positions.Length; i += 3)
        {
            pos2[i] = bMesh.Positions[i] + 50;
            pos2[i + 1] = bMesh.Positions[i + 1];
            pos2[i + 2] = bMesh.Positions[i + 2];
        }
        var b = PolygonalBrep.FromMesh(new MeshData { Positions = pos2, Indices = bMesh.Indices });

        var merged = PolygonalBrep.Merge(a, b);
        Assert.Equal(16, merged.Vertices.Count);
        Assert.Equal(24, merged.Faces.Count);
        Assert.True(merged.IsClosed()); // каждый куб замкнут
        Assert.True(Math.Abs(merged.Volume() - 2000) < 1e-6);
    }
}