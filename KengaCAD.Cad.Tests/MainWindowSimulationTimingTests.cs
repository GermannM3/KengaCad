using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Controls;
using Xunit;

namespace KengaCAD.CadTests;

/// <summary>
/// Симуляция обязана идти по реальному времени: кадры получают TimeMs от старта
/// программы (WAIT — ровно столько, сколько задано, MoveL — по скорости и
/// ускорению операции). Раньше кадр листался раз в 50 мс тика, и цикл на экране
/// не имел отношения к заданным скоростям.
/// </summary>
public class MainWindowSimulationTimingTests
{
    private static T Run<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var done = new ManualResetEventSlim();

        var t = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();

        Assert.True(done.Wait(60000), "UI-поток не успел за 60 с");
        if (error != null) throw new AggregateException("UI-тест упал", error);
        return result;
    }

    private static object? Field(MainWindow w, string name)
        => typeof(MainWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?
            .GetValue(w);

    private static void Invoke(MainWindow w, string method, params object?[] args)
        => typeof(MainWindow).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(w, args);

    private static List<ExecutionFrame> Frames(MainWindow w)
        => (List<ExecutionFrame>)Field(w, "_execFrames")!;

    [Fact]
    public void MoveLAndWaitGetRealTimestamps()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                // Стартуем из текущей позы робота — точка заведомо достижима,
                // смещения по Z вниз хватает для хода без выхода из зоны.
                var joints = (double[])Field(w, "_jointAngles")!;
                var home = RobotKinematics.FkFull(joints).TcpPos;
                double x = home.X, y = home.Y, z = home.Z;

                var wps = (IList)Field(w, "_programWaypoints")!;
                wps.Add(new ProgramWaypoint { Index = 1, X = x + 60, Y = y, Z = z - 40, Speed = 100, Accel = 500 });
                wps.Add(new ProgramWaypoint { Index = 2, X = x + 60, Y = y + 80, Z = z - 40, Speed = 100, Accel = 500 });

                var ops = (IList)Field(w, "_programOperations")!;
                ops.Add(new ProgramOperation { Index = 1, Type = "MoveL", WaypointIndex = 1, Speed = 100, Accel = 500 });
                ops.Add(new ProgramOperation { Index = 2, Type = "Wait", WaitMs = 500 });
                ops.Add(new ProgramOperation { Index = 3, Type = "MoveL", WaypointIndex = 2, Speed = 100, Accel = 500 });

                Invoke(w, "BuildExecutionFrames");

                var frames = Frames(w);
                Assert.True(frames.Count > 4, "симуляция не построила кадров — IK не сошёлся для тестовых точек");

                // Время кадров не убывает.
                for (int i = 1; i < frames.Count; i++)
                    Assert.True(frames[i].TimeMs >= frames[i - 1].TimeMs,
                        $"кадр {i}: {frames[i].TimeMs} < {frames[i - 1].TimeMs}");

                int waitIdx = frames.FindIndex(f => f.EventMessage != null && f.EventMessage.StartsWith("WAIT"));
                Assert.True(waitIdx > 0, "кадр WAIT не найден");

                double dist1 = Distance(home, (x + 60, y, z - 40));
                double dist2 = Distance((x + 60, y, z - 40), (x + 60, y + 80, z - 40));

                double expectedWaitStart = MotionProfile.TravelTime(dist1, 100, 500) * 1000.0;
                Assert.Equal(expectedWaitStart, frames[waitIdx].TimeMs, 1);

                // WAIT 500 мс — ровно 500 мс, а не «10 кадров по 50 мс тика».
                double expectedEnd = expectedWaitStart + 500.0 + MotionProfile.TravelTime(dist2, 100, 500) * 1000.0;
                Assert.Equal(expectedEnd, frames[^1].TimeMs, 1);

                // И кадры MoveL после WAIT не раньше конца паузы.
                var afterWait = frames.Skip(waitIdx).FirstOrDefault(f => f.EventMessage != null && f.EventMessage.StartsWith("MOVEL"));
                Assert.NotNull(afterWait);
                Assert.True(afterWait!.TimeMs >= expectedWaitStart + 500.0 - 1e-6,
                    "MoveL после WAIT начался до окончания паузы");
                return 0;
            }
            finally { w.Close(); }
        });
    }

    [Fact]
    public void FasterMoveProducesEarlierTimestamps()
    {
        Run(() =>
        {
            WpfTestApp.Ensure();
            var w = new MainWindow();
            try
            {
                var joints = (double[])Field(w, "_jointAngles")!;
                var home = RobotKinematics.FkFull(joints).TcpPos;
                double x = home.X, y = home.Y, z = home.Z;

                double LastTimeForSpeed(double speed)
                {
                    var wps = (IList)Field(w, "_programWaypoints")!;
                    var ops = (IList)Field(w, "_programOperations")!;
                    wps.Clear();
                    ops.Clear();
                    wps.Add(new ProgramWaypoint { Index = 1, X = x + 60, Y = y, Z = z - 40, Speed = speed, Accel = 500 });
                    ops.Add(new ProgramOperation { Index = 1, Type = "MoveL", WaypointIndex = 1, Speed = speed, Accel = 500 });
                    Invoke(w, "BuildExecutionFrames");
                    var frames = Frames(w);
                    Assert.True(frames.Count > 1, "IK не сошёлся");
                    return frames[^1].TimeMs;
                }

                double slow = LastTimeForSpeed(50);
                double fast = LastTimeForSpeed(400);
                Assert.True(fast < slow * 0.5, $"быстрый ход ({fast} мс) не короче медленного ({slow} мс)");
                return 0;
            }
            finally { w.Close(); }
        });
    }

    private static double Distance((double X, double Y, double Z) a, (double X, double Y, double Z) b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
