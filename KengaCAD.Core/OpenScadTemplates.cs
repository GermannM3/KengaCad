namespace KengaCAD;

/// <summary>Offline parametric fixtures (без API-ключа).</summary>
public static class OpenScadTemplates
{
    public sealed record Template(string Id, string NameRu, string Scad, Func<MeshData> MeshFallback);

    public static IReadOnlyList<Template> All { get; } = new[]
    {
        new Template("box", "Куб 100×100×40",
            "cube([100,100,40], center=false);",
            () => ProfileExtruder.MakeBox(0, 0, 0, 100, 100, 40)),
        new Template("cylinder", "Цилиндр Ø80×60",
            "cylinder(h=60, r=40, $fn=48);",
            () => ProfileExtruder.MakeCylinder(0, 0, 40, 60)),
        new Template("flange", "Фланец Ø120 / Ø40",
            """
            difference() {
              cylinder(h=12, r=60, $fn=64);
              translate([0,0,-1]) cylinder(h=14, r=20, $fn=48);
              for (a=[0:90:270])
                rotate([0,0,a]) translate([42,0,-1]) cylinder(h=14, r=4, $fn=24);
            }
            """,
            () => ProfileExtruder.MakeCylinder(0, 0, 60, 12)),
        new Template("lbracket", "L-кронштейн 80×80×5",
            """
            union() {
              cube([80,80,5]);
              cube([80,5,80]);
            }
            """,
            () =>
            {
                var a = ProfileExtruder.MakeBox(0, 0, 0, 80, 80, 5);
                var b = ProfileExtruder.MakeBox(0, 0, 0, 80, 5, 80);
                return Merge(a, b);
            }),
    };

    public static Template? Find(string id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    private static MeshData Merge(MeshData a, MeshData b)
    {
        var pos = new float[a.Positions.Length + b.Positions.Length];
        Array.Copy(a.Positions, pos, a.Positions.Length);
        Array.Copy(b.Positions, 0, pos, a.Positions.Length, b.Positions.Length);
        int off = a.Positions.Length / 3;
        var idx = new int[a.Indices.Length + b.Indices.Length];
        Array.Copy(a.Indices, idx, a.Indices.Length);
        for (int i = 0; i < b.Indices.Length; i++)
            idx[a.Indices.Length + i] = b.Indices[i] + off;
        return new MeshData { Positions = pos, Indices = idx };
    }
}
