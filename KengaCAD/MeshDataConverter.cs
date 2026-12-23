using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace KengaCAD;

public static class MeshDataConverter
{
    public static MeshGeometry3D ToMeshGeometry3D(MeshData data)
    {
        var mesh = new MeshGeometry3D();
        for (int i = 0; i + 2 < data.Positions.Length; i += 3)
            mesh.Positions.Add(new Point3D(data.Positions[i], data.Positions[i + 1], data.Positions[i + 2]));
        foreach (var idx in data.Indices)
            mesh.TriangleIndices.Add(idx);
        return mesh;
    }

    /// <summary>Обратная конвертация: WPF-меш → платформенно-независимый MeshData ядра.</summary>
    public static MeshData FromMeshGeometry3D(MeshGeometry3D mesh)
    {
        if (mesh == null) return new MeshData();

        var positions = new float[mesh.Positions.Count * 3];
        for (int i = 0; i < mesh.Positions.Count; i++)
        {
            var p = mesh.Positions[i];
            positions[i * 3] = (float)p.X;
            positions[i * 3 + 1] = (float)p.Y;
            positions[i * 3 + 2] = (float)p.Z;
        }

        var indices = new int[mesh.TriangleIndices.Count];
        for (int i = 0; i < mesh.TriangleIndices.Count; i++)
            indices[i] = mesh.TriangleIndices[i];

        return new MeshData { Positions = positions, Indices = indices };
    }

    public static ModelVisual3D ToVisual(MeshData data, Color color)
    {
        var mesh = ToMeshGeometry3D(data);
        var mat = new DiffuseMaterial(new SolidColorBrush(color));
        var geo = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
        var visual = new ModelVisual3D { Content = geo };
        return visual;
    }
}
