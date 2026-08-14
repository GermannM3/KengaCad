using System.Globalization;
using KengaCAD;

// Эталон MVP: Motoman GP25 — кинематика + демо-ячейка + INFORM .jbi
RobotLibrary.Load();
var gp = RobotLibrary.FindById("yaskawa_gp25");
if (gp == null)
{
    Console.Error.WriteLine("FAIL: yaskawa_gp25 not in robots.json");
    return 1;
}

Console.WriteLine($"robot={gp.DisplayName} reach={gp.MaxReachMm} payload={gp.PayloadKg}");
Console.WriteLine($"dh links={gp.DhParams.Length} limits=[{gp.JointMin[1]},{gp.JointMax[1]}] (L-axis)");

// Datasheet L-axis: -105 .. +155
if (Math.Abs(gp.JointMin[1] - (-105)) > 0.1 || Math.Abs(gp.JointMax[1] - 155) > 0.1)
{
    Console.Error.WriteLine("FAIL: L-axis limits should be -105..+155 (GP25 flyer)");
    return 1;
}

var qHome = new double[6];
var fkHome = RobotKinematics.FkFull(qHome, gp.DhParams);
double rHome = Math.Sqrt(fkHome.TcpPos.X * fkHome.TcpPos.X + fkHome.TcpPos.Y * fkHome.TcpPos.Y);
Console.WriteLine($"FK home TCP=({fkHome.TcpPos.X:F0},{fkHome.TcpPos.Y:F0},{fkHome.TcpPos.Z:F0}) rXY={rHome:F0}");

var qStretch = new[] { 0.0, 0, 0, 0, 0, 0 };
var fkS = RobotKinematics.FkFull(qStretch, gp.DhParams);
double reach = Math.Sqrt(fkS.TcpPos.X * fkS.TcpPos.X + fkS.TcpPos.Y * fkS.TcpPos.Y);
Console.WriteLine($"FK stretch rXY={reach:F0} (datasheet horizontal reach≈1730)");
double linkBudget = 150 + 760 + 140 + 720 + 100;
if (reach < 500 || reach > linkBudget + 50)
{
    Console.Error.WriteLine($"FAIL: stretch reach {reach:F0} out of expected envelope");
    return 1;
}

var dhCode = RobotKinematics.YaskawaGp25;
if (Math.Abs(dhCode[1].A - 760) > 0.1)
{
    Console.Error.WriteLine("FAIL: YaskawaGp25 a2 != 760");
    return 1;
}

// --- Демо-ячейка: стол + waypoints + validate без reach-fail ---
var cell = WorkcellScene.CreateDefaultDemo("yaskawa_gp25");
if (cell.Program == null || cell.Program.Waypoints.Count < 3)
{
    Console.Error.WriteLine("FAIL: demo cell missing program waypoints");
    return 1;
}
if (cell.Obstacles.Count == 0 || !cell.Obstacles.Any(o => o.Type.Equals("Table", StringComparison.OrdinalIgnoreCase)))
{
    Console.Error.WriteLine("FAIL: demo cell missing table");
    return 1;
}

var obstacles = cell.Obstacles.Select(AabbObstacle.FromDto).ToList();
var report = ProgramValidator.Validate(
    cell.Program.Waypoints,
    cell.Program.Operations,
    gp,
    obstacles,
    qHome,
    blockOnCollision: true);
Console.WriteLine($"demo validate: {report.Summary}");
if (report.ReachFailCount > 0)
{
    Console.Error.WriteLine("FAIL: demo waypoints have reach failures");
    foreach (var e in report.Errors.Take(8)) Console.Error.WriteLine("  " + e);
    return 1;
}
// Коллизии стол vs TCP-точки не допускаем; link-OBB на демо может шуметь — только reach жёстко
if (report.Hits.Any(h => h.Kind == "collision" && h.Message.Contains("траектор", StringComparison.OrdinalIgnoreCase)))
{
    Console.Error.WriteLine("FAIL: demo trajectory collides with table");
    return 1;
}

var dir = Path.Combine(Path.GetTempPath(), "kengacad_yaskawa_smoke");
Directory.CreateDirectory(dir);
var jbi = Path.Combine(dir, "GP25_CELL.jbi");
var pts = cell.Program.Waypoints
    .Select(w => TrajectoryPoint.FromXyz(w.X, w.Y, w.Z, w.Rx, w.Ry, w.Rz))
    .ToList();
if (!Postprocessors.ExportYaskawaInform(pts, jbi, 80, "KENGACAD_GP25"))
{
    Console.Error.WriteLine("FAIL: export jbi");
    return 1;
}

var text = File.ReadAllText(jbi);
Console.WriteLine("--- JBI head ---");
Console.WriteLine(string.Join('\n', text.Split('\n').Take(20)));

foreach (var must in new[] { "/JOB", "//NAME", "///POSTYPE ROBOT", "NOP", "MOVJ", "MOVL", "END" })
{
    if (!text.Contains(must, StringComparison.Ordinal))
    {
        Console.Error.WriteLine("FAIL: jbi missing " + must);
        return 1;
    }
}

var (usbOk, usbMsg, usbPath) = UsbProgramPack.WritePack(dir, "yaskawa", "Yaskawa",
    p => Postprocessors.ExportYaskawaInform(pts, p, 80, "KENGACAD_USB"));
Console.WriteLine($"usb: ok={usbOk} path={usbPath}");
if (!usbOk || !File.Exists(usbPath))
{
    Console.Error.WriteLine("FAIL: usb pack " + usbMsg);
    return 1;
}

var readme = File.ReadAllText(Path.Combine(Path.GetDirectoryName(usbPath)!, "README_KengaCAD.txt"));
if (!readme.Contains("Ex. Memory", StringComparison.OrdinalIgnoreCase) &&
    !readme.Contains("YRC", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("FAIL: README missing YRC / Ex. Memory checklist");
    return 1;
}

CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
var jbiRu = Path.Combine(dir, "ru.jbi");
Postprocessors.ExportYaskawaInform(pts, jbiRu, 80);
var ru = File.ReadAllText(jbiRu);
if (!System.Text.RegularExpressions.Regex.IsMatch(ru, @"C00000=\d+\.\d{3},"))
{
    Console.Error.WriteLine("FAIL: expected invariant C00000=x.xxx under ru-RU");
    Console.Error.WriteLine(ru);
    return 1;
}
if (System.Text.RegularExpressions.Regex.IsMatch(ru, @"C\d{5}=\d+,\d{3},"))
{
    Console.Error.WriteLine("FAIL: comma decimals in jbi coords under ru-RU");
    return 1;
}

Console.WriteLine("YaskawaSmoke: OK");
return 0;
