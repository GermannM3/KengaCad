using System.Text.Json;
using System.Text.Json.Serialization;

namespace KengaCAD;

/// <summary>Описание mesh звена (параметрический цилиндр или путь к STL/OBJ).</summary>
public sealed class LinkMeshSpec
{
    public int LinkIndex { get; set; }
    /// <summary>Относительный путь к mesh (STL/OBJ), пусто = procedural cylinder.</summary>
    public string? MeshPath { get; set; }
    public double RadiusMm { get; set; } = 40;
    public double LengthScale { get; set; } = 1.0;
    public byte ColorR { get; set; } = 255;
    public byte ColorG { get; set; } = 102;
    public byte ColorB { get; set; } = 0;
}

/// <summary>Сохранённый экземпляр робота в ячейке.</summary>
public sealed class WorkcellRobotInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string RobotDefinitionId { get; set; } = "demo";
    public string DisplayName { get; set; } = "Robot";
    public double BaseX { get; set; }
    public double BaseY { get; set; }
    public double BaseZ { get; set; }
    public double[] JointsDeg { get; set; } = new double[6];
    public string ToolFrame { get; set; } = "TOOL0";
    public string BaseFrame { get; set; } = "BASE0";
}

/// <summary>Оснастка / препятствие (platform-agnostic AABB).</summary>
public sealed class WorkcellObstacleDto
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Object";
    /// <summary>Table | Fixture | Fence | Conveyor | ImportedMesh</summary>
    public string Type { get; set; } = "Table";
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public double SizeX { get; set; } = 800;
    public double SizeY { get; set; } = 600;
    public double SizeZ { get; set; } = 40;
    public bool Visible { get; set; } = true;
    public string? MeshPath { get; set; }
}

/// <summary>Цифровой двойник ячейки — JSON round-trip для WPF и Linux.</summary>
public sealed class WorkcellScene
{
    public string Name { get; set; } = "Cell";
    public string Version { get; set; } = "1.0";
    public List<WorkcellRobotInstance> Robots { get; set; } = new();
    public List<WorkcellObstacleDto> Obstacles { get; set; } = new();
    public ProgramFileDto? Program { get; set; }
    public Dictionary<string, double[]> ToolFrames { get; set; } = new();
    public Dictionary<string, double[]> BaseFrames { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static WorkcellScene FromJson(string json)
        => JsonSerializer.Deserialize<WorkcellScene>(json, JsonOpts) ?? new WorkcellScene();

    public static WorkcellScene Load(string path) => FromJson(File.ReadAllText(path));

    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, ToJson());
    }

    public static WorkcellScene CreateDefaultDemo(string robotId = "demo")
    {
        return new WorkcellScene
        {
            Name = "DemoCell",
            Robots =
            {
                new WorkcellRobotInstance
                {
                    RobotDefinitionId = robotId,
                    DisplayName = "R1",
                    BaseX = 0, BaseY = 0, BaseZ = 0
                }
            },
            Obstacles =
            {
                new WorkcellObstacleDto
                {
                    Name = "Стол",
                    Type = "Table",
                    X = 400, Y = 0, Z = 0,
                    SizeX = 800, SizeY = 600, SizeZ = 40
                }
            },
            ToolFrames = { ["TOOL0"] = new[] { 0.0, 0, 0 } },
            BaseFrames = { ["BASE0"] = new[] { 0.0, 0, 0 } }
        };
    }
}

/// <summary>Отчёт валидации программы / конфигурации.</summary>
public sealed class ValidationReport
{
    public bool Ok => Errors.Count == 0;
    public bool HasWarnings => Warnings.Count > 0;
    public List<string> Errors { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public List<ValidationHit> Hits { get; set; } = new();
    public double EstimatedCycleTimeSec { get; set; }
    public int ReachFailCount { get; set; }
    public int SingularityCount { get; set; }
    public int CollisionCount { get; set; }

    public string Summary =>
        Ok
            ? (HasWarnings
                ? $"OK с предупреждениями ({Warnings.Count}), цикл ≈ {EstimatedCycleTimeSec:F1} с"
                : $"OK, цикл ≈ {EstimatedCycleTimeSec:F1} с")
            : $"FAIL: {Errors.Count} ошибок, коллизий={CollisionCount}, reach={ReachFailCount}, sing={SingularityCount}";
}

public sealed class ValidationHit
{
    public string Kind { get; set; } = ""; // reach | singularity | collision | self
    public string Message { get; set; } = "";
    public int Step { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
}

/// <summary>AABB-препятствие для Core-коллизий (без WPF).</summary>
public readonly struct AabbObstacle
{
    public string Name { get; }
    public double MinX { get; }
    public double MinY { get; }
    public double MinZ { get; }
    public double MaxX { get; }
    public double MaxY { get; }
    public double MaxZ { get; }

    public AabbObstacle(string name, double x, double y, double z, double sx, double sy, double sz)
    {
        Name = name;
        double hx = sx * 0.5, hy = sy * 0.5;
        MinX = x - hx; MaxX = x + hx;
        MinY = y - hy; MaxY = y + hy;
        MinZ = z; MaxZ = z + sz;
    }

    public static AabbObstacle FromDto(WorkcellObstacleDto o)
        => new(o.Name, o.X, o.Y, o.Z, o.SizeX, o.SizeY, o.SizeZ);
}
