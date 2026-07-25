namespace KengaCAD;

/// <summary>Платформенно-независимый треугольный mesh (мм).</summary>
public sealed class MeshData
{
    public float[] Positions { get; init; } = Array.Empty<float>(); // xyz packed
    public int[] Indices { get; init; } = Array.Empty<int>();

    public int TriangleCount => Indices.Length / 3;

    public void GetBounds(out float minX, out float minY, out float minZ,
        out float maxX, out float maxY, out float maxZ)
    {
        minX = minY = minZ = float.MaxValue;
        maxX = maxY = maxZ = float.MinValue;
        for (int i = 0; i + 2 < Positions.Length; i += 3)
        {
            minX = Math.Min(minX, Positions[i]);
            maxX = Math.Max(maxX, Positions[i]);
            minY = Math.Min(minY, Positions[i + 1]);
            maxY = Math.Max(maxY, Positions[i + 1]);
            minZ = Math.Min(minZ, Positions[i + 2]);
            maxZ = Math.Max(maxZ, Positions[i + 2]);
        }
        if (Positions.Length == 0)
            minX = minY = minZ = maxX = maxY = maxZ = 0;
    }
}
