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
}

/// <summary>
/// Импорт программ контроллеров KUKA KRL / ABB RAPID / Fanuc TP / UR Script —
/// обратный ход OLP: программу с пульта можно загрузить, посмотреть точки и
/// пересохранить. Парсер намеренно терпимый: лишние строки игнорируются, но
/// если точек нет вовсе — разбор считается неуспешным.
///
/// Честно: извлечены позиции (и ориентация, где формат её даёт явно). IO/WAIT и
/// зоны в список точек не переносятся — это данные программы, а не геометрии.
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

        List<ProgramWaypoint>? points = brand.ToLowerInvariant() switch
        {
            "kuka" or "krl" => ParseKuka(text),
            "abb" or "rapid" => ParseAbb(text),
            "fanuc" or "tp" => ParseFanuc(text),
            "ur" => ParseUr(text),
            "yaskawa" or "inform" or "jbi" => ParseYaskawa(text),
            _ => null
        };

        if (points == null || points.Count == 0) return false;

        program = new ControllerProgram { Brand = brand, Waypoints = points };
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

    // ── KUKA KRL: PTP/LIN {X .., Y .., Z .., A .., B .., C ..} ──────────────────
    private static readonly Regex KukaRegex = new(
        @"(?:PTP|LIN)\s*\{\s*X\s*(?<x>[-\d.eE+]+)\s*,\s*Y\s*(?<y>[-\d.eE+]+)\s*,\s*Z\s*(?<z>[-\d.eE+]+)\s*,\s*A\s*(?<a>[-\d.eE+]+)\s*,\s*B\s*(?<b>[-\d.eE+]+)\s*,\s*C\s*(?<c>[-\d.eE+]+)\s*\}",
        RegexOptions.Compiled);

    private static List<ProgramWaypoint> ParseKuka(string text)
    {
        var result = new List<ProgramWaypoint>();
        foreach (Match m in KukaRegex.Matches(text))
        {
            // В KRL A = поворот вокруг Z (Rz), B = вокруг Y (Ry), C = вокруг X (Rx).
            result.Add(new ProgramWaypoint
            {
                Index = result.Count + 1,
                X = Num(m, "x"), Y = Num(m, "y"), Z = Num(m, "z"),
                Rz = Num(m, "a"), Ry = Num(m, "b"), Rx = Num(m, "c")
            });
        }
        return result;
    }

    // ── ABB RAPID: MoveJ/MoveL [[x,y,z],[q1,q2,q3,q4],...] ──────────────────────
    private static readonly Regex AbbRegex = new(
        @"(?:MoveJ|MoveL)\s*\[\[\s*(?<x>[-\d.eE+]+)\s*,\s*(?<y>[-\d.eE+]+)\s*,\s*(?<z>[-\d.eE+]+)\s*\]\s*,\s*\[\s*(?<q1>[-\d.eE+]+)\s*,\s*(?<q2>[-\d.eE+]+)\s*,\s*(?<q3>[-\d.eE+]+)\s*,\s*(?<q4>[-\d.eE+]+)\s*\]",
        RegexOptions.Compiled);

    private static List<ProgramWaypoint> ParseAbb(string text)
    {
        var result = new List<ProgramWaypoint>();
        foreach (Match m in AbbRegex.Matches(text))
        {
            var (rx, ry, rz) = QuaternionToEuler(Num(m, "q1"), Num(m, "q2"), Num(m, "q3"), Num(m, "q4"));
            result.Add(new ProgramWaypoint
            {
                Index = result.Count + 1,
                X = Num(m, "x"), Y = Num(m, "y"), Z = Num(m, "z"),
                Rx = rx, Ry = ry, Rz = rz
            });
        }
        return result;
    }

    // ── Fanuc TP: /POS P[n]{...} или P[n:"имя"]{ ... X = .. mm, W/P/R = .. deg } ──
    private static readonly Regex FanucPosRegex = new(
        @"P\[\s*(?<n>\d+)(?:\s*:\s*[^\]]*)?\]\s*\{(?<body>.*?)\}\s*;",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static List<ProgramWaypoint> ParseFanuc(string text)
    {
        var result = new List<ProgramWaypoint>();
        foreach (Match block in FanucPosRegex.Matches(text))
        {
            string body = block.Groups["body"].Value;
            double x = FanucVal(body, "X");
            double y = FanucVal(body, "Y");
            double z = FanucVal(body, "Z");
            // W/P/R — углы Эйлера в градусах (W=Rx, Ry=P, R=Rz в нашей модели).
            double w = FanucVal(body, "W");
            double p = FanucVal(body, "P");
            double r = FanucVal(body, "R");
            result.Add(new ProgramWaypoint
            {
                Index = result.Count + 1,
                X = x, Y = y, Z = z,
                Rx = w, Ry = p, Rz = r
            });
        }
        return result;
    }

    private static double FanucVal(string body, string key)
    {
        var m = Regex.Match(body, key + @"\s*=\s*(?<v>[-\d.eE+]+)");
        return m.Success ? double.Parse(m.Groups["v"].Value, NumberStyles.Float, Inv) : 0;
    }

    // ── UR Script: movel(p[x,y,z,rx,ry,rz], a=, v=, r=) ─────────────────────────
    // Координаты в метрах, углы в радианах.
    private static readonly Regex UrRegex = new(
        @"movel\(\s*p\[\s*(?<x>[-\d.eE+]+)\s*,\s*(?<y>[-\d.eE+]+)\s*,\s*(?<z>[-\d.eE+]+)\s*,\s*(?<rx>[-\d.eE+]+)\s*,\s*(?<ry>[-\d.eE+]+)\s*,\s*(?<rz>[-\d.eE+]+)\s*\]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static List<ProgramWaypoint> ParseUr(string text)
    {
        var result = new List<ProgramWaypoint>();
        foreach (Match m in UrRegex.Matches(text))
        {
            result.Add(new ProgramWaypoint
            {
                Index = result.Count + 1,
                X = Num(m, "x") * 1000.0, Y = Num(m, "y") * 1000.0, Z = Num(m, "z") * 1000.0,
                Rx = Num(m, "rx") * 180.0 / Math.PI,
                Ry = Num(m, "ry") * 180.0 / Math.PI,
                Rz = Num(m, "rz") * 180.0 / Math.PI
            });
        }
        return result;
    }

    // ── Yaskawa INFORM: Cxxxxx=x,y,z,rx,ry,rz (секция //POS) ────────────────────
    private static readonly Regex YaskawaPointRegex = new(
        @"^C(?<n>\d+)\s*=\s*(?<vals>.+)$",
        RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.IgnoreCase);

    private static List<ProgramWaypoint> ParseYaskawa(string text)
    {
        var result = new List<ProgramWaypoint>();
        foreach (Match m in YaskawaPointRegex.Matches(text))
        {
            var vals = m.Groups["vals"].Value.Split(',')
                .Select(v => double.TryParse(v.Trim(), NumberStyles.Float, Inv, out var d) ? d : 0.0)
                .ToArray();
            result.Add(new ProgramWaypoint
            {
                Index = result.Count + 1,
                X = vals.Length > 0 ? vals[0] : 0,
                Y = vals.Length > 1 ? vals[1] : 0,
                Z = vals.Length > 2 ? vals[2] : 0,
                Rx = vals.Length > 3 ? vals[3] : 0,
                Ry = vals.Length > 4 ? vals[4] : 0,
                Rz = vals.Length > 5 ? vals[5] : 0
            });
        }
        return result;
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
