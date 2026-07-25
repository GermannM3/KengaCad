using System.Globalization;
using KengaCAD;

var outDir = Path.Combine("installers", "Output", "oem_smoke");
Directory.CreateDirectory(outDir);

// --- WorkcellScene round-trip ---
var scene = WorkcellScene.CreateDefaultDemo();
RobotLibrary.Load();
var demo = RobotLibrary.FindById("demo") ?? RobotLibrary.Robots.First();
var dh = demo.DhParams.Length >= 6 ? demo.DhParams : RobotKinematics.DefaultDh;

// Reachable TCP from known joints
var qHome = new double[] { 0, -30, 40, 0, 30, 0 };
var qGoal = new double[] { 20, -20, 50, 0, 40, 0 };
var pHome = RobotKinematics.FkFull(qHome, dh).TcpPos;
var pGoal = RobotKinematics.FkFull(qGoal, dh).TcpPos;

scene.Program = new ProgramFileDto
{
    Robot = "demo",
    Waypoints =
    {
        new ProgramWaypoint { Index = 1, X = pHome.X, Y = pHome.Y, Z = pHome.Z, Speed = 80 },
        new ProgramWaypoint { Index = 2, X = pGoal.X, Y = pGoal.Y, Z = pGoal.Z, Speed = 60 },
    },
    Operations =
    {
        new ProgramOperation { Index = 1, Type = "MoveJ", WaypointIndex = 1, Speed = 80 },
        new ProgramOperation { Index = 2, Type = "IO", IoChannel = "DO3", IoValue = true },
        new ProgramOperation { Index = 3, Type = "MoveJ", WaypointIndex = 2, Speed = 60 },
        new ProgramOperation { Index = 4, Type = "IO", IoChannel = "DO3", IoValue = false },
    }
};
var cellPath = Path.Combine(outDir, "demo.kengacell");
scene.Save(cellPath);
var loaded = WorkcellScene.Load(cellPath);
Console.WriteLine($"workcell roundtrip robots={loaded.Robots.Count} obstacles={loaded.Obstacles.Count} ops={loaded.Program?.Operations.Count}");
Console.WriteLine($"robot id={demo.Id} modelPath='{demo.ModelPath}' linkMeshes={demo.ResolveLinkMeshes().Count}");
Console.WriteLine($"FK home=({pHome.X:F0},{pHome.Y:F0},{pHome.Z:F0}) goal=({pGoal.X:F0},{pGoal.Y:F0},{pGoal.Z:F0})");

// --- Reach / singularity ---
var reachOk = RobotKinematics.CheckReach(pHome, dh, demo.JointMin, demo.JointMax, demo.MaxReachMm, qHome);
var reachFar = RobotKinematics.CheckReach((5000, 0, 0), dh, demo.JointMin, demo.JointMax, demo.MaxReachMm);
Console.WriteLine($"reach near={reachOk.Reachable} far={reachFar.Reachable} ({reachFar.Reason})");
var sing = RobotKinematics.CheckSingularity(new double[] { 0, -45, 60, 0, 0.5, 0 }, dh);
Console.WriteLine($"singularity wrist≈0: {sing.Singular} ({sing.Reason})");

// Obstacle far from robot path (shouldn't block FK points above)
var obstacles = new List<AabbObstacle>
{
    new("far_table", 1200, 0, 0, 400, 400, 40)
};

var report = ProgramValidator.Validate(scene.Program!.Waypoints, scene.Program.Operations, demo, obstacles, qHome);
Console.WriteLine($"validate program: {report.Summary}");

// Collision positive: line through obstacle
var through = new List<(double X, double Y, double Z)> { (1200, 0, 20), (1200, 0, 30) };
var collHits = CoreCollision.CheckTrajectoryVsObstacles(through, obstacles);
Console.WriteLine($"collision positive hits={collHits.Count}");

// Direct steer when free (empty obstacles) — RRT/IK path
var plan = MotionPlanner.PlanMoveJ(qHome, pGoal, demo, Array.Empty<AabbObstacle>(), maxNodes: 200, seed: 7);
Console.WriteLine($"plan MoveJ free: ok={plan.Ok} msg={plan.Message} nodes={plan.JointPath.Count}");

var moveL = MotionPlanner.PlanMoveL(pHome, pGoal, qHome, demo, obstacles);
Console.WriteLine($"plan MoveL: ok={moveL.Ok} msg={moveL.Message}");

var replan = MotionPlanner.ReplanProgram(
    scene.Program.Waypoints, scene.Program.Operations, demo, Array.Empty<AabbObstacle>(), qHome);
Console.WriteLine($"replan: ok={replan.Ok} msg={replan.Message} wps={replan.ViaWaypoints.Count}");

if (!File.Exists(cellPath)) { Console.Error.WriteLine("FAIL: cell not saved"); Environment.Exit(1); }
if (demo.ResolveLinkMeshes().Count < 6) { Console.Error.WriteLine("FAIL: link meshes"); Environment.Exit(1); }
if (reachFar.Reachable) { Console.Error.WriteLine("FAIL: far point should be unreachable"); Environment.Exit(1); }
if (!reachOk.Reachable) { Console.Error.WriteLine("FAIL: home should be reachable"); Environment.Exit(1); }
if (collHits.Count == 0) { Console.Error.WriteLine("FAIL: expected collision"); Environment.Exit(1); }
if (!plan.Ok && !moveL.Ok && !replan.Ok)
{
    Console.Error.WriteLine("FAIL: all planners failed");
    Environment.Exit(1);
}

// Collision FAIL then elevated path PASS (plan criterion)
var table = new List<AabbObstacle> { new("table", 400, 0, 0, 800, 600, 40) };
var throughTable = new List<(double X, double Y, double Z)> { (400, 0, 20), (500, 0, 20) };
var hitThrough = CoreCollision.CheckTrajectoryVsObstacles(throughTable, table);
var overTable = new List<(double X, double Y, double Z)> { (400, 0, 200), (500, 0, 200) };
var hitOver = CoreCollision.CheckTrajectoryVsObstacles(overTable, table);
Console.WriteLine($"criterion table: through={hitThrough.Count} over={hitOver.Count}");
if (hitThrough.Count == 0 || hitOver.Count != 0)
{
    Console.Error.WriteLine("FAIL: expected through=FAIL over=PASS");
    Environment.Exit(1);
}

var via = MotionPlanner.PlanMoveL((200, 0, 200), (600, 0, 200), qHome, demo, table);
Console.WriteLine($"criterion replan MoveL: ok={via.Ok} msg={via.Message}");
if (!via.Ok)
{
    Console.Error.WriteLine("FAIL: MoveL via should succeed over table");
    Environment.Exit(1);
}

var usbDir = Path.Combine(Path.GetTempPath(), "kengacad_usb_smoke_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(usbDir);
var usbWps = new List<ProgramWaypoint>
{
    new() { Index = 1, X = 100, Y = 0, Z = 200, Speed = 80 },
    new() { Index = 2, X = 400, Y = 0, Z = 50, Speed = 60 }
};
var usbOps = usbWps.Select(w => new ProgramOperation
{
    Index = w.Index, Type = "MoveL", WaypointIndex = w.Index, Speed = w.Speed
}).ToList();
var (usbOk, usbMsg, usbPath) = UsbProgramPack.WritePack(usbDir, "kuka", "KUKA",
    p => ProgramExporter.Export("kuka", usbWps, usbOps, p));
Console.WriteLine($"usb pack: ok={usbOk} path={usbPath}");
if (!usbOk || !File.Exists(usbPath) || !File.Exists(Path.Combine(Path.GetDirectoryName(usbPath)!, "README_KengaCAD.txt")))
{
    Console.Error.WriteLine("FAIL: USB pack write: " + usbMsg);
    Environment.Exit(1);
}
try { Directory.Delete(usbDir, true); } catch { /* ignore */ }

Console.WriteLine("OemSmoke: OK");
