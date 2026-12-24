using System.Text.RegularExpressions;
using KengaCAD;

// MenuSmoke: inventory every ribbon Tag + Core smoke for EXTRUDE / AI templates.
var root = FindRepoRoot();
var xaml = Path.Combine(root, "KengaCAD", "MainWindow.xaml");
var cs = Path.Combine(root, "KengaCAD", "MainWindow.xaml.cs");
if (!File.Exists(xaml) || !File.Exists(cs))
{
    Console.Error.WriteLine("FAIL: MainWindow not found");
    return 1;
}

var tags = Regex.Matches(File.ReadAllText(xaml), @"Tag\s*=\s*""([^""]+)""")
    .Select(m => m.Groups[1].Value.ToUpperInvariant())
    .Distinct()
    .OrderBy(t => t)
    .ToList();

var clicks = Regex.Matches(File.ReadAllText(xaml), @"Click\s*=\s*""([^""]+)""")
    .Select(m => m.Groups[1].Value)
    .Distinct()
    .OrderBy(c => c)
    .ToList();

var code = File.ReadAllText(cs);
var handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

// Tags routed via RibbonCommand_Click equality checks
foreach (Match m in Regex.Matches(code, @"cmd\s*==\s*""([A-Z0-9_+-]+)"""))
    handled.Add(m.Groups[1].Value);
// SetCurrentCommand path covers drawing cmds when not early-returned
foreach (var draw in new[]
         {
             "LINE", "CIRCLE", "ARC", "POLYLINE", "RECTANGLE", "MOVE", "COPY", "PAN",
             "TEXT", "DIMLINEAR", "DIMRADIUS", "ROTATE", "SCALE", "MIRROR", "TRIM",
             "EXTEND", "FILLET", "CREATEBLOCK", "INSERTBLOCK",
             "ELLIPSE", "SPLINE", "HATCH",
             "MTEXT", "DIMDIAMETER", "DIMANGULAR"
         })
    handled.Add(draw);

// Jog tags use JogNudgeButton_Click / TcpJogButton_Click — interactive UI, skip invoke
var interactiveOrJog = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "J1+", "J1-", "J2+", "J2-", "J3+", "J3-", "J4+", "J4-", "J5+", "J5-", "J6+", "J6-",
    "X+", "X-", "Y+", "Y-", "Z+", "Z-",
    "AI_SETTINGS", "AI_GENERATE", "AI_TEMPLATES", // dialogs
    "IMPORTSTEP", "IMPORTIGES", "IMPORTSTL", "IMPORTOBJ", "IMPORTGLTF",
    "EXPORTPDF", "EXPORTCSV", "IMPORTCSV", "SAVECELL", "LOADCELL",
    "LOADROBOT", // may open file dialog depending on combo
};

var missing = tags.Where(t => !handled.Contains(t) && !interactiveOrJog.Contains(t)).ToList();
Console.WriteLine($"ribbon tags={tags.Count} named_clicks={clicks.Count}");
foreach (var t in tags)
{
    var kind = handled.Contains(t) ? "handled"
        : interactiveOrJog.Contains(t) ? "interactive"
        : "MISSING";
    Console.WriteLine($"  [{kind}] {t}");
}

if (missing.Count > 0)
{
    Console.Error.WriteLine("FAIL: unhandled tags: " + string.Join(", ", missing));
    return 1;
}

// Required feature tags from plan
foreach (var req in new[] { "WS_2D", "WS_3D", "WS_SPLIT", "EXTRUDE", "AI_SETTINGS", "AI_GENERATE", "AI_TEMPLATES" })
{
    if (!tags.Contains(req))
    {
        Console.Error.WriteLine("FAIL: missing required tag " + req);
        return 1;
    }
}

// Core: EXTRUDE
var (okR, errR, meshR) = ProfileExtruder.ExtrudeRectangle(0, 0, 100, 80, 40);
Console.WriteLine($"extrude rect: ok={okR} tris={meshR?.TriangleCount} err={errR}");
if (!okR || meshR == null || meshR.TriangleCount < 8)
{
    Console.Error.WriteLine("FAIL: extrude rectangle");
    return 1;
}

var (okC, errC, meshC) = ProfileExtruder.ExtrudeCircle(0, 0, 30, 20, 24);
Console.WriteLine($"extrude circle: ok={okC} tris={meshC?.TriangleCount}");
if (!okC || meshC == null)
{
    Console.Error.WriteLine("FAIL: extrude circle " + errC);
    return 1;
}

var openPoly = new List<(float X, float Y)> { (0, 0), (10, 0), (10, 10) };
if (ProfileExtruder.IsClosedPolyline(openPoly))
{
    Console.Error.WriteLine("FAIL: open poly marked closed");
    return 1;
}
var closedPoly = new List<(float X, float Y)> { (0, 0), (10, 0), (10, 10), (0, 10), (0, 0) };
if (!ProfileExtruder.IsClosedPolyline(closedPoly))
{
    Console.Error.WriteLine("FAIL: closed poly not detected");
    return 1;
}

// Templates offline mesh
foreach (var t in OpenScadTemplates.All)
{
    var m = t.MeshFallback();
    Console.WriteLine($"template {t.Id}: tris={m.TriangleCount}");
    if (m.TriangleCount < 1)
    {
        Console.Error.WriteLine("FAIL: empty template " + t.Id);
        return 1;
    }
}

// AI settings roundtrip (temp path)
var tmp = Path.Combine(Path.GetTempPath(), "kengacad_ai_smoke.json");
var settings = new AiCadSettings
{
    BaseUrl = "https://example.local/v1",
    ApiKey = "sk-test",
    Model = "test-model",
    OpenScadPath = ""
};
settings.Save(tmp);
var loaded = AiCadSettings.Load(tmp);
Console.WriteLine($"ai settings: model={loaded.Model} hasKey={loaded.HasCredentials}");
if (loaded.Model != "test-model" || !loaded.HasCredentials)
{
    Console.Error.WriteLine("FAIL: ai settings roundtrip");
    return 1;
}
try { File.Delete(tmp); } catch { /* ignore */ }

Console.WriteLine("MenuSmoke: OK");
return 0;

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "KengaCAD.slnx")) ||
            File.Exists(Path.Combine(dir.FullName, "KengaCAD", "MainWindow.xaml")))
            return dir.FullName;
        dir = dir.Parent;
    }
    return Directory.GetCurrentDirectory();
}
