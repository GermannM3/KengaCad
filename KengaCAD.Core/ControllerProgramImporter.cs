using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace KengaCAD;

/// <summary>Программа контроллера, разобранная из файла одного из брендов.</summary>
public sealed class ControllerProgram
{
    /// <summary>Бренд: kuka, abb, fanuc, ur, yaskawa.</summary>
    public string Brand { get; init; } = "";

    /// <summary>Точки из программы (позиции инструмента).</summary>
    public IReadOnlyList<ProgramWaypoint> Waypoints { get; init; } = Array.Empty<ProgramWaypoint>();

    /// <summary>
    /// Операции программы в порядке исполнения: MoveJ/MoveL (WaypointIndex ссылается
    /// на <see cref="Waypoints"/>), IO (IoChannel/IoValue), WAIT (WaitMs).
    /// </summary>
    public IReadOnlyList<ProgramOperation> Operations { get; init; } = Array.Empty<ProgramOperation>();
}

/// <summary>
/// Импорт программ контроллеров KUKA KRL / ABB RAPID / Fanuc TP / UR Script /
/// Yaskawa INFORM — обратный ход OLP: программу с пульта можно загрузить,
/// посмотреть точки и операции (движения, IO, паузы) и пересохранить.
/// Парсер намеренно терпимый: лишние строки игнорируются, но если точек нет
/// вовсе — разбор считается неуспешным.
///
/// Честно: извлекаются позиции/ориентация (где формат даёт её явно) и операции
/// MoveJ/MoveL/IO/WAIT. Зоны сглаживания и скорости в операциях — приближённые
/// (берутся из V=/v=/speed, где есть), точная семантика контроллера не гарантируется.
/// </summary>
public static class ControllerProgramImporter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Импорт из файла. Бренд определяется по расширению, если не задан явно.</summary>
    public static bool TryParse(string filePath, out ControllerProgram? program)
        => TryParse(BrandFromExtension(Path.GetExtension(filePath)), filePath, out program);

    /// <summary>Импорт из файла с явным брендом.</summary>
    public static bool TryParse(string brand, string filePath, out ControllerProgram? program)
    {
        program = null;
        if (!File.Exists(filePath)) return false;
        string text;
        try { text = File.ReadAllText(filePath); }
        catch { return false; }
        return TryParseText(brand, text, out program);
    }

    /// <summary>Импорт из текста (для тестов и строк из буфера).</summary>
    public static bool TryParseText(string brand, string text, out ControllerProgram? program)
    {
        program = null;
        if (string.IsNullOrWhiteSpace(text)) return false;

        (List<ProgramWaypoint> Wps, List<ProgramOperation> Ops)? parsed = brand.ToLowerInvariant() switch
        {
            "kuka" or "krl" => ParseKuka(text),
            "abb" or "rapid" => ParseAbb(text),
            "fanuc" or "tp" => ParseFanuc(text),
            "ur" => ParseUr(text),
            "yaskawa" or "inform" or "jbi" => ParseYaskawa(text),
            _ => null
        };

        if (parsed == null || parsed.Value.Wps.Count == 0) return false;

        program = new ControllerProgram
        {
            Brand = brand,
            Waypoints = parsed.Value.Wps,
            Operations = parsed.Value.Ops
        };
        return true;
    }

    /// <summary>Бренд по расширению файла; неизвестное расширение → пустая строка.</summary>
    public static string BrandFromExtension(string ext) => (ext ?? "").ToLowerInvariant() switch
    {
        ".krl" or ".src" => "kuka",
        ".mod" => "abb",
        ".ls" or ".lst" => "fanuc",
        ".urp" => "ur",
        ".jbi" => "yaskawa",
        _ => ""
    };

    // ── KUKA KRL ────────────────────────────────────────────────────────────────
    private static readonly Regex KukaMotion = new(
        @"^(?<kind>PTP|LIN)\s*\{\s*X\s*(?<x>[-\d.eE+]+)\s*,\s*Y\s*(?<y>[-\d.eE+]+)\s*,\s*Z\s*(?<z>[-\d.eE+]+)\s*,\s*A\s*(?<a>[-\d.eE+]+)\s*,\s*B\s*(?<b>[-\d.eE+]+)\s*,\s*C\s*(?<c>[-\d.eE+]+)\s*\}",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static (List<ProgramWaypoint>, List<ProgramOperation>) ParseKuka(string text)
    {
        var wps = new List<ProgramWaypoint>();
        var ops = new List<ProgramOperation>();
        double lastSpeed = 100;

        foreach (var rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("$VEL.CP", StringComparison.OrdinalIgnoreCase))
            {
                var vm = Regex.Match(line, @"=\s*(?<v>[-\d.eE+]+)");
                if (vm.Success && double.TryParse(vm.Groups["v"].Value, NumberStyles.Float, Inv, out var v))
                    lastSpeed = v * 1000.0; // м/с → мм/с
                continue;
            }

            var mm = KukaMotion.Match(line);
            if (mm.Success)
            {
                // В KRL A = поворот вокруг Z (Rz), B = вокруг Y (Ry), C = вокруг X (Rx).
                var wp = new ProgramWaypoint
                {
                    Index = wps.Count + 1,
                    X = Num(mm, "x"), Y = Num(mm, "y"), Z = Num(mm, "z"),
                    Rz = Num(mm, "a"), Ry = Num(mm, "b"), Rx = Num(mm, "c"),
                    Speed = lastSpeed
                };
                wps.Add(wp);
                bool isPtp = mm.Groups["kind"].Value.Equals("PTP", StringComparison.OrdinalIgnoreCase);
                // KUKA: C_DIS включает сглаживание; без него LIN — точная остановка.
                // Для PTP зона не применяется (оставляем «не задана»).
                double zone = isPtp
                    ? -1
                    : (line.Contains("C_DIS", StringComparison.OrdinalIgnoreCase) ? PathBlending.DefaultPercent : 0);
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = isPtp ? "MoveJ" : "MoveL",
                    WaypointIndex = wp.Index,
                    Speed = lastSpeed,
                    ZonePercent = zone
                });
                continue;
            }

            var io = Regex.Match(line, @"\$OUT\[\s*(?<ch>\d+)\s*\]\s*=\s*(?<val>TRUE|FALSE)", RegexOptions.IgnoreCase);
            if (io.Success)
            {
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "IO",
                    IoChannel = "DO" + io.Groups["ch"].Value,
                    IoValue = io.Groups["val"].Value.Equals("TRUE", StringComparison.OrdinalIgnoreCase)
                });
                continue;
            }

            var wait = Regex.Match(line, @"WAIT\s+SEC\s+(?<t>[-\d.eE+]+)", RegexOptions.IgnoreCase);
            if (wait.Success && double.TryParse(wait.Groups["t"].Value, NumberStyles.Float, Inv, out var sec))
            {
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "WAIT",
                    WaitMs = Math.Max(0, sec * 1000.0)
                });
            }
        }
        return (wps, ops);
    }

    // ── ABB RAPID ───────────────────────────────────────────────────────────────
    private static readonly Regex AbbMotion = new(
        @"^(?<kind>MoveJ|MoveL)\s*\[\[\s*(?<x>[-\d.eE+]+)\s*,\s*(?<y>[-\d.eE+]+)\s*,\s*(?<z>[-\d.eE+]+)\s*\]\s*,\s*\[\s*(?<q1>[-\d.eE+]+)\s*,\s*(?<q2>[-\d.eE+]+)\s*,\s*(?<q3>[-\d.eE+]+)\s*,\s*(?<q4>[-\d.eE+]+)\s*\].*?,\s*v(?<v>\d+)\s*,",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static (List<ProgramWaypoint>, List<ProgramOperation>) ParseAbb(string text)
    {
        var wps = new List<ProgramWaypoint>();
        var ops = new List<ProgramOperation>();

        foreach (var rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;

            var mm = AbbMotion.Match(line);
            if (mm.Success)
            {
                var (rx, ry, rz) = QuaternionToEuler(Num(mm, "q1"), Num(mm, "q2"), Num(mm, "q3"), Num(mm, "q4"));
                var wp = new ProgramWaypoint
                {
                    Index = wps.Count + 1,
                    X = Num(mm, "x"), Y = Num(mm, "y"), Z = Num(mm, "z"),
                    Rx = rx, Ry = ry, Rz = rz
                };
                double speed = double.TryParse(mm.Groups["v"].Value, NumberStyles.Float, Inv, out var v) ? v : 100;
                wp.Speed = speed;
                wps.Add(wp);
                bool isMoveJ = mm.Groups["kind"].Value.Equals("MoveJ", StringComparison.OrdinalIgnoreCase);
                // ABB: зона — аргумент после скорости: fine или zN (N*2 ≈ процент).
                double zone = -1;
                if (!isMoveJ)
                {
                    var zm = Regex.Match(line, @"v\d+\s*,\s*(?<zone>fine|z\d+)", RegexOptions.IgnoreCase);
                    if (zm.Success)
                    {
                        string z = zm.Groups["zone"].Value.ToLowerInvariant();
                        zone = z == "fine" ? 0 : int.Parse(z.Substring(1), Inv) * 2.0;
                    }
                }
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = isMoveJ ? "MoveJ" : "MoveL",
                    WaypointIndex = wp.Index,
                    Speed = speed,
                    ZonePercent = zone
                });
                continue;
            }

            var io = Regex.Match(line, @"SetDO\s+(?<ch>do\d+)\s*,\s*(?<val>[01])", RegexOptions.IgnoreCase);
            if (io.Success)
            {
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "IO",
                    IoChannel = "DO" + Regex.Match(io.Groups["ch"].Value, @"\d+").Value,
                    IoValue = io.Groups["val"].Value == "1"
                });
                continue;
            }

            var wait = Regex.Match(line, @"WaitTime\s+(?<t>[-\d.eE+]+)", RegexOptions.IgnoreCase);
            if (wait.Success && double.TryParse(wait.Groups["t"].Value, NumberStyles.Float, Inv, out var sec))
            {
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "WAIT",
                    WaitMs = Math.Max(0, sec * 1000.0)
                });
            }
        }
        return (wps, ops);
    }

    // ── Fanuc TP ────────────────────────────────────────────────────────────────
    private static readonly Regex FanucPosBlock = new(
        @"P\[\s*(?<n>\d+)(?:\s*:\s*[^\]]*)?\]\s*\{(?<body>.*?)\}\s*;",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static (List<ProgramWaypoint>, List<ProgramOperation>) ParseFanuc(string text)
    {
        var wps = new List<ProgramWaypoint>();
        var ops = new List<ProgramOperation>();
        var pNumToWpIndex = new Dictionary<int, int>();

        // 1) /POS: P[n]{ X = .. mm, Y = .. mm, Z = .. mm, W/P/R = .. deg }
        foreach (Match block in FanucPosBlock.Matches(text))
        {
            string body = block.Groups["body"].Value;
            var wp = new ProgramWaypoint
            {
                Index = wps.Count + 1,
                X = FanucVal(body, "X"), Y = FanucVal(body, "Y"), Z = FanucVal(body, "Z"),
                Rx = FanucVal(body, "W"), Ry = FanucVal(body, "P"), Rz = FanucVal(body, "R")
            };
            wps.Add(wp);
            if (int.TryParse(block.Groups["n"].Value, out var n)) pNumToWpIndex[n] = wp.Index;
        }

        // 2) /MN: движения, IO, паузы (в порядке строк)
        string mn = text;
        int mnIdx = text.IndexOf("/MN", StringComparison.OrdinalIgnoreCase);
        if (mnIdx >= 0) mn = text.Substring(mnIdx);

        foreach (var rawLine in mn.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;

            var mv = Regex.Match(line, @":\s*(?<kind>[LJ])\s+P\[\s*(?<p>\d+)", RegexOptions.IgnoreCase);
            if (mv.Success)
            {
                int pnum = int.Parse(mv.Groups["p"].Value, Inv);
                int wpIndex = pNumToWpIndex.TryGetValue(pnum, out var wi) ? wi : pnum;
                var spd = Regex.Match(line, @"(?<v>[\d.]+)\s*mm/sec", RegexOptions.IgnoreCase);
                double speed = spd.Success && double.TryParse(spd.Groups["v"].Value, NumberStyles.Float, Inv, out var sv) ? sv : 100;
                bool isJ = mv.Groups["kind"].Value.Equals("J", StringComparison.OrdinalIgnoreCase);
                // Fanuc: зона после скорости — CNTn или FINE; у J-перемещений зона не задаётся.
                double zone = -1;
                if (!isJ)
                {
                    var zm = Regex.Match(line, @"\b(?<z>CNT\d+|FINE)\b", RegexOptions.IgnoreCase);
                    if (zm.Success)
                    {
                        string z = zm.Groups["z"].Value.ToUpperInvariant();
                        zone = z == "FINE" ? 0 : double.Parse(z.Substring(3), Inv);
                    }
                }
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = isJ ? "MoveJ" : "MoveL",
                    WaypointIndex = wpIndex,
                    Speed = speed,
                    ZonePercent = zone
                });
                continue;
            }

            var io = Regex.Match(line, @"DO\[\s*(?<ch>\d+)\s*\]\s*=\s*(?<val>ON|OFF)", RegexOptions.IgnoreCase);
            if (io.Success)
            {
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "IO",
                    IoChannel = "DO" + io.Groups["ch"].Value,
                    IoValue = io.Groups["val"].Value.Equals("ON", StringComparison.OrdinalIgnoreCase)
                });
                continue;
            }

            var wait = Regex.Match(line, @"WAIT\s+(?<t>[\d.]+)\s*sec", RegexOptions.IgnoreCase);
            if (wait.Success && double.TryParse(wait.Groups["t"].Value, NumberStyles.Float, Inv, out var sec))
            {
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "WAIT",
                    WaitMs = Math.Max(0, sec * 1000.0)
                });
            }
        }
        return (wps, ops);
    }

    private static double FanucVal(string body, string key)
    {
        var m = Regex.Match(body, key + @"\s*=\s*(?<v>[-\d.eE+]+)");
        return m.Success ? double.Parse(m.Groups["v"].Value, NumberStyles.Float, Inv) : 0;
    }

    // ── UR Script ───────────────────────────────────────────────────────────────
    private static readonly Regex UrMove = new(
        @"^movel\(\s*p\[\s*(?<x>[-\d.eE+]+)\s*,\s*(?<y>[-\d.eE+]+)\s*,\s*(?<z>[-\d.eE+]+)\s*,\s*(?<rx>[-\d.eE+]+)\s*,\s*(?<ry>[-\d.eE+]+)\s*,\s*(?<rz>[-\d.eE+]+)\s*\].*?v\s*=\s*(?<v>[-\d.eE+]+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static (List<ProgramWaypoint>, List<ProgramOperation>) ParseUr(string text)
    {
        var wps = new List<ProgramWaypoint>();
        var ops = new List<ProgramOperation>();
        var radii = new List<(int OpIndex, double RadiusM)>();

        foreach (var rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;

            var mm = UrMove.Match(line);
            if (mm.Success)
            {
                // UR хранит метры и радианы → мм и градусы.
                var wp = new ProgramWaypoint
                {
                    Index = wps.Count + 1,
                    X = Num(mm, "x") * 1000.0, Y = Num(mm, "y") * 1000.0, Z = Num(mm, "z") * 1000.0,
                    Rx = Num(mm, "rx") * 180.0 / Math.PI,
                    Ry = Num(mm, "ry") * 180.0 / Math.PI,
                    Rz = Num(mm, "rz") * 180.0 / Math.PI
                };
                double speed = double.TryParse(mm.Groups["v"].Value, NumberStyles.Float, Inv, out var v) ? v * 1000.0 : 100;
                wp.Speed = speed;
                int opIndex = ops.Count;
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "MoveL",
                    WaypointIndex = wp.Index,
                    Speed = speed
                });
                wps.Add(wp);
                // r= — радиус сглаживания в метрах (0 — точно). В проценты переведём ниже,
                // когда будут известны соседние точки: процент = радиус / путь до следующей.
                var rm = Regex.Match(line, @"\br\s*=\s*(?<r>[-\d.eE+]+)");
                if (rm.Success && double.TryParse(rm.Groups["r"].Value, NumberStyles.Float, Inv, out var r))
                    radii.Add((opIndex, r));
                continue;
            }

            var io = Regex.Match(line, @"set_digital_out\(\s*(?<ch>\d+)\s*,\s*(?<val>True|False)", RegexOptions.IgnoreCase);
            if (io.Success)
            {
                int n = int.Parse(io.Groups["ch"].Value, Inv);
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "IO",
                    IoChannel = "DO" + (n + 1),
                    IoValue = io.Groups["val"].Value.Equals("True", StringComparison.OrdinalIgnoreCase)
                });
                continue;
            }

            var wait = Regex.Match(line, @"sleep\(\s*(?<t>[-\d.eE+]+)\s*\)", RegexOptions.IgnoreCase);
            if (wait.Success && double.TryParse(wait.Groups["t"].Value, NumberStyles.Float, Inv, out var sec))
            {
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "WAIT",
                    WaitMs = Math.Max(0, sec * 1000.0)
                });
            }
        }

        // r-радиус UR (метры) → процент от расстояния до следующей точки: так его
        // не теряет ни экспорт, ни PathBlending. 0 → точная остановка.
        foreach (var (opIndex, radiusM) in radii)
        {
            if (opIndex < 0 || opIndex >= ops.Count) continue;
            int wpIdx = ops[opIndex].WaypointIndex - 1;
            double percent = 0;
            if (radiusM > 0 && wpIdx >= 0 && wpIdx + 1 < wps.Count)
            {
                var cur = wps[wpIdx];
                var next = wps[wpIdx + 1];
                double dx = next.X - cur.X, dy = next.Y - cur.Y, dz = next.Z - cur.Z;
                double distanceMm = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (distanceMm > 1e-6)
                    percent = Math.Clamp(radiusM * 1000.0 / distanceMm * 100.0, 0, 100);
            }
            ops[opIndex].ZonePercent = percent;
        }
        return (wps, ops);
    }

    /// <summary>
    /// Импорт .jbi старого формата (секции //POS и //INST с MOVJ/MOVL/DOUT/TIMER)
    /// через <see cref="InformImporter"/>. Возвращает false, если точек нет.
    /// </summary>
    public static bool TryParseInform(string filePath, out ControllerProgram? program)
    {
        program = null;
        if (!File.Exists(filePath)) return false;

        if (!InformImporter.TryParse(filePath, out var job) || job == null) return false;

        var ops = new List<ProgramOperation>();
        foreach (var inst in job.Instructions)
        {
            switch (inst.Kind)
            {
                case "MOVJ":
                case "MOVL":
                case "MOVC":
                case "MOVS":
                {
                    if (inst.PointIndex == null) break;
                    ops.Add(new ProgramOperation
                    {
                        Index = ops.Count + 1,
                        Type = inst.Kind switch
                        {
                            "MOVJ" => "MoveJ",
                            "MOVC" => "MoveC",
                            "MOVS" => "MoveS",
                            _ => "MoveL"
                        },
                        WaypointIndex = inst.PointIndex.Value + 1,   // C0 → точка 1
                        Speed = inst.Speed ?? 100,
                        ZonePercent = ZonePercent(inst.Zone)
                    });
                    break;
                }
                case "DOUT":
                {
                    ops.Add(new ProgramOperation
                    {
                        Index = ops.Count + 1,
                        Type = "Io",
                        IoChannel = "DO" + (inst.PointIndex ?? 0),
                        IoValue = inst.Raw.Contains("ON", StringComparison.OrdinalIgnoreCase)
                    });
                    break;
                }
                case "TIMER":
                {
                    ops.Add(new ProgramOperation
                    {
                        Index = ops.Count + 1,
                        Type = "Wait",
                        WaitMs = (inst.Speed ?? 0) * 1000.0
                    });
                    break;
                }
                // NOP и OTHER в операции не превращаем — честно пропускаем.
            }
        }

        program = new ControllerProgram
        {
            Brand = "yaskawa",
            Waypoints = job.Waypoints,
            Operations = ops
        };
        return true;
    }

    /// <summary>Зона INFORM → проценты: CNTn → n, FINE → 0, нет → -1.</summary>
    private static double ZonePercent(string? zone)
    {
        if (string.IsNullOrWhiteSpace(zone)) return -1;
        if (zone.Equals("FINE", StringComparison.OrdinalIgnoreCase)) return 0;
        if (zone.StartsWith("CNT", StringComparison.OrdinalIgnoreCase) &&
            double.TryParse(zone.Substring(3), NumberStyles.Float, Inv, out var percent))
            return percent;
        return -1;
    }

    // ── Yaskawa INFORM ──────────────────────────────────────────────────────────
    private static readonly Regex YaskawaPoint = new(
        @"^C(?<n>\d+)\s*=\s*(?<vals>.+)$",
        RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.IgnoreCase);

    private static (List<ProgramWaypoint>, List<ProgramOperation>) ParseYaskawa(string text)
    {
        var wps = new List<ProgramWaypoint>();
        var ops = new List<ProgramOperation>();
        var cNumToWpIndex = new Dictionary<int, int>();

        // 1) //POS: Cxxxxx=x,y,z,rx,ry,rz
        foreach (Match m in YaskawaPoint.Matches(text))
        {
            var vals = m.Groups["vals"].Value.Split(',')
                .Select(v => double.TryParse(v.Trim(), NumberStyles.Float, Inv, out var d) ? d : 0.0)
                .ToArray();
            var wp = new ProgramWaypoint
            {
                Index = wps.Count + 1,
                X = vals.Length > 0 ? vals[0] : 0,
                Y = vals.Length > 1 ? vals[1] : 0,
                Z = vals.Length > 2 ? vals[2] : 0,
                Rx = vals.Length > 3 ? vals[3] : 0,
                Ry = vals.Length > 4 ? vals[4] : 0,
                Rz = vals.Length > 5 ? vals[5] : 0
            };
            wps.Add(wp);
            if (int.TryParse(m.Groups["n"].Value, out var n)) cNumToWpIndex[n] = wp.Index;
        }

        // 2) //INST: MOVJ/MOVL/DOUT/TIMER
        int instIdx = text.IndexOf("//INST", StringComparison.OrdinalIgnoreCase);
        string inst = instIdx >= 0 ? text.Substring(instIdx) : "";

        foreach (var rawLine in inst.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;

            var mv = Regex.Match(line, @"^(?<kind>MOVJ|MOVL|MOVC|MOVS)\s+C(?<c>\d+)(?<rest>.*)$", RegexOptions.IgnoreCase);
            if (mv.Success)
            {
                int cnum = int.Parse(mv.Groups["c"].Value, Inv);
                int wpIndex = cNumToWpIndex.TryGetValue(cnum, out var wi) ? wi : wps.Count + 1;

                double speed = 0;
                var vm = Regex.Match(line, @"V=(?<v>[-\d.]+)");
                if (vm.Success && double.TryParse(vm.Groups["v"].Value, NumberStyles.Float, Inv, out var sv)) speed = sv;

                bool isMovJ = mv.Groups["kind"].Value.Equals("MOVJ", StringComparison.OrdinalIgnoreCase);
                // Yaskawa: зона — FINE или CNTn; у MOVJ и дуг (MOVC/MOVS) зон нет.
                double yZone = -1;
                if (!isMovJ && !mv.Groups["kind"].Value.Equals("MOVC", StringComparison.OrdinalIgnoreCase) &&
                    !mv.Groups["kind"].Value.Equals("MOVS", StringComparison.OrdinalIgnoreCase))
                {
                    var zm = Regex.Match(line, @"\b(?<z>CNT\d+|FINE)\b", RegexOptions.IgnoreCase);
                    if (zm.Success)
                    {
                        string z = zm.Groups["z"].Value.ToUpperInvariant();
                        yZone = z == "FINE" ? 0 : double.Parse(z.Substring(3), Inv);
                    }
                }

                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = mv.Groups["kind"].Value.ToUpperInvariant() switch
                    {
                        "MOVJ" => "MoveJ",
                        "MOVC" => "MoveC",
                        "MOVS" => "MoveS",
                        _ => "MoveL"
                    },
                    WaypointIndex = wpIndex,
                    Speed = speed > 0 ? speed : 100,
                    ZonePercent = yZone
                });
                continue;
            }

            var io = Regex.Match(line, @"DOUT\s+OT#\(\s*(?<ch>\d+)\s*\)\s*(?<val>ON|OFF)", RegexOptions.IgnoreCase);
            if (io.Success)
            {
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "IO",
                    IoChannel = "DO" + io.Groups["ch"].Value,
                    IoValue = io.Groups["val"].Value.Equals("ON", StringComparison.OrdinalIgnoreCase)
                });
                continue;
            }

            var wait = Regex.Match(line, @"TIMER\s+T=(?<t>[-\d.]+)", RegexOptions.IgnoreCase);
            if (wait.Success && double.TryParse(wait.Groups["t"].Value, NumberStyles.Float, Inv, out var sec))
            {
                ops.Add(new ProgramOperation
                {
                    Index = ops.Count + 1,
                    Type = "WAIT",
                    WaitMs = Math.Max(0, sec * 1000.0)
                });
            }
        }
        return (wps, ops);
    }

    private static double Num(Match m, string group) =>
        double.TryParse(m.Groups[group].Value, NumberStyles.Float, Inv, out var v) ? v : 0;

    /// <summary>
    /// Кватернион (w,x,y,z) → углы Эйлера (Rx,Ry,Rz) в градусах. Обратная операция
    /// к <see cref="TrajectoryPoint.Quaternion"/> (та же конвенция XYZ).
    /// </summary>
    public static (double Rx, double Ry, double Rz) QuaternionToEuler(double w, double x, double y, double z)
    {
        double sinPitch = 2.0 * (w * y - z * x);
        // asin аргумент может выйти за [-1,1] из-за округления в файле.
        sinPitch = Math.Clamp(sinPitch, -1.0, 1.0);
        double ry = Math.Asin(sinPitch);
        double rx = Math.Atan2(2.0 * (w * x + y * z), 1.0 - 2.0 * (x * x + y * y));
        double rz = Math.Atan2(2.0 * (w * z + x * y), 1.0 - 2.0 * (y * y + z * z));
        return (rx * 180.0 / Math.PI, ry * 180.0 / Math.PI, rz * 180.0 / Math.PI);
    }
}
