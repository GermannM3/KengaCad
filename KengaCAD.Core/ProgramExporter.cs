using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace KengaCAD;

/// <summary>
/// Экспорт программы с MoveL/MoveJ + Wait + IO (впрыск / сварка / захват)
/// в код контроллера — то, что уходит с ноутбука в цех.
/// </summary>
public static class ProgramExporter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string F(double v, string format = "F3") => v.ToString(format, Inv);

    /// <param name="blendPercent">
    /// Процент сглаживания для линейных движений (MoveL). 0 — везде точно.
    /// Подходные движения (MoveJ) всегда точные: подход не режет деталь.
    /// </param>
    /// <param name="exactPoints">Индексы точек, которые обязаны быть точными (сварка, обход препятствия).</param>
    public static bool Export(
        string brand,
        IReadOnlyList<ProgramWaypoint> waypoints,
        IReadOnlyList<ProgramOperation> operations,
        string filePath,
        double defaultSpeedMmS = 100,
        double blendPercent = 0,
        IEnumerable<int>? exactPoints = null)
    {
        if (waypoints == null || waypoints.Count == 0) return false;
        var ops = operations is { Count: > 0 }
            ? operations.ToList()
            : waypoints.Select((_, i) => new ProgramOperation
            {
                Index = i + 1,
                Type = "MoveL",
                WaypointIndex = i + 1,
                Speed = waypoints[i].Speed > 0 ? waypoints[i].Speed : defaultSpeedMmS
            }).ToList();

        var blend = CellBlendMap.Build(waypoints, ops, blendPercent, exactPoints);

        return brand.ToLowerInvariant() switch
        {
            "kuka" or "krl" => WriteKuka(waypoints, ops, filePath, defaultSpeedMmS, blend),
            "abb" or "rapid" => WriteAbb(waypoints, ops, filePath, defaultSpeedMmS, blend),
            "fanuc" or "tp" => WriteFanuc(waypoints, ops, filePath, defaultSpeedMmS, blend),
            "ur" => WriteUr(waypoints, ops, filePath, defaultSpeedMmS, blend),
            "yaskawa" or "inform" => WriteYaskawa(waypoints, ops, filePath, defaultSpeedMmS, blend),
            _ => WriteKuka(waypoints, ops, filePath, defaultSpeedMmS, blend)
        };
    }

    /// <summary>
    /// Зоны по операциям программы ячейки. Правило то же, что у контурной резки
    /// (см. <see cref="PathBlending"/>): считается по линейным движениям MoveL
    /// в их порядке; MoveJ — всегда точный. Так зоны не зашиты в код постпроцессора.
    /// </summary>
    private sealed class CellBlendMap
    {
        private readonly Dictionary<int, BlendDecision> _byOp = new();
        private readonly Dictionary<int, double> _urRadiusM = new();

        /// <summary>Решение для операции; для операций без записи — точная остановка.</summary>
        public BlendDecision For(int opIndex) => _byOp.TryGetValue(opIndex, out var d) ? d : BlendDecision.Exact();

        /// <summary>Радиус сглаживания UR в метрах (0 — точно).</summary>
        public double UrRadius(int opIndex) => _urRadiusM.TryGetValue(opIndex, out var r) ? r : 0;

        public static CellBlendMap Build(IReadOnlyList<ProgramWaypoint> wps, List<ProgramOperation> ops,
            double blendPercent, IEnumerable<int>? exactPoints)
        {
            var map = new CellBlendMap();

            // Линейные движения в порядке следования — по ним и расставляем зоны.
            var linearOps = new List<int>();
            var linearWps = new List<ProgramWaypoint>();
            for (int i = 0; i < ops.Count; i++)
            {
                if (!ops[i].Type.Equals("MoveL", StringComparison.OrdinalIgnoreCase)) continue;
                var wp = FindWp(wps, ops[i].WaypointIndex);
                if (wp == null) continue;
                linearOps.Add(i);
                linearWps.Add(wp);
            }
            if (linearOps.Count == 0) return map;

            // Принудительно точные точки переводим в индексы линейного списка.
            var forced = new HashSet<int>(exactPoints ?? Array.Empty<int>());
            var forcedLinear = new List<int>();
            for (int k = 0; k < linearWps.Count; k++)
                if (forced.Contains(linearWps[k].Index)) forcedLinear.Add(k);

            var decisions = PathBlending.ForContour(linearWps.Count, blendPercent, forcedLinear);
            for (int k = 0; k < linearOps.Count; k++)
            {
                // Явная зона операции (из импортированной программы) важнее общей настройки.
                double explicitZone = ops[linearOps[k]].ZonePercent;
                if (explicitZone >= 0)
                    decisions[k] = explicitZone > 0
                        ? BlendDecision.Percent(explicitZone)
                        : BlendDecision.Exact();

                map._byOp[linearOps[k]] = decisions[k];
                if (decisions[k].IsExact || k + 1 >= linearWps.Count) continue;

                var cur = linearWps[k];
                var next = linearWps[k + 1];
                double dx = next.X - cur.X, dy = next.Y - cur.Y, dz = next.Z - cur.Z;
                double distanceMm = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                map._urRadiusM[linearOps[k]] = decisions[k].Value / 100.0 * distanceMm / 1000.0;
            }
            return map;
        }
    }

    private static ProgramWaypoint? FindWp(IReadOnlyList<ProgramWaypoint> wps, int index)
        => wps.FirstOrDefault(w => w.Index == index) ?? (index >= 1 && index <= wps.Count ? wps[index - 1] : null);

    private static int ChannelNum(string channel)
    {
        var m = Regex.Match(channel ?? "", @"\d+");
        return m.Success && int.TryParse(m.Value, out var n) ? n : 1;
    }

    private static bool WriteKuka(IReadOnlyList<ProgramWaypoint> wps, List<ProgramOperation> ops, string path,
        double defSpeed, CellBlendMap blend)
    {
        var sb = new StringBuilder();
        sb.AppendLine("DEF KengaCAD_Cell()");
        sb.AppendLine("  ; Offline program — KengaCAD Professional");
        sb.AppendLine("  ; DO: захват / впрыск (герметик) / сварка — сверьте номера $OUT с ячейкой");
        sb.AppendLine("  ; $APO.CDIS — approximate positioning, срабатывает только при C_DIS");
        sb.AppendLine("  $APO.CDIS = 50");
        sb.AppendLine("  $TOOL = TOOL_DATA[1]");
        sb.AppendLine("  $BASE = BASE_DATA[0]");
        sb.AppendLine();
        for (int oi = 0; oi < ops.Count; oi++)
        {
            var op = ops[oi];
            switch (op.Type.ToUpperInvariant())
            {
                case "IO":
                    int ch = ChannelNum(op.IoChannel);
                    string val = op.IoValue ? "TRUE" : "FALSE";
                    sb.AppendLine($"  ; IO {op.IoChannel}={(op.IoValue ? 1 : 0)}");
                    sb.AppendLine($"  $OUT[{ch}] = {val}");
                    break;
                case "WAIT":
                    sb.AppendLine($"  WAIT SEC {F(Math.Max(0.01, op.WaitMs / 1000.0))}");
                    break;
                case "MOVEJ":
                {
                    var wp = FindWp(wps, op.WaypointIndex);
                    if (wp == null) break;
                    double vel = Math.Max(0.01, (op.Speed > 0 ? op.Speed : defSpeed) / 1000.0);
                    sb.AppendLine($"  $VEL.CP = {F(vel)}");
                    sb.AppendLine($"  PTP {{X {F(wp.X)}, Y {F(wp.Y)}, Z {F(wp.Z)}, A {F(wp.Rz)}, B {F(wp.Ry)}, C {F(wp.Rx)}}}");
                    break;
                }
                default: // MoveL — зона из настроек сглаживания
                {
                    var wp = FindWp(wps, op.WaypointIndex);
                    if (wp == null) break;
                    double vel = Math.Max(0.01, (op.Speed > 0 ? op.Speed : defSpeed) / 1000.0);
                    sb.AppendLine($"  $VEL.CP = {F(vel)}");
                    string cdis = blend.For(oi).IsExact ? "" : " C_DIS";
                    sb.AppendLine($"  LIN {{X {F(wp.X)}, Y {F(wp.Y)}, Z {F(wp.Z)}, A {F(wp.Rz)}, B {F(wp.Ry)}, C {F(wp.Rx)}}}{cdis}");
                    break;
                }
            }
        }
        sb.AppendLine("END");
        try { File.WriteAllText(path, sb.ToString(), Encoding.UTF8); return true; }
        catch { return false; }
    }

    private static bool WriteAbb(IReadOnlyList<ProgramWaypoint> wps, List<ProgramOperation> ops, string path,
        double defSpeed, CellBlendMap blend)
    {
        var sb = new StringBuilder();
        sb.AppendLine("MODULE KengaCAD_Cell");
        sb.AppendLine("  ! Offline — KengaCAD. Remap SetDO names to cell signals.");
        sb.AppendLine("  PERS tooldata tool0 := [TRUE,[[0,0,0],[1,0,0,0]],[0.001,[0,0,0.001],[1,0,0,0],0,0,0]];");
        sb.AppendLine("  PROC main()");
        sb.AppendLine("    ConfL \\Off;");
        for (int oi = 0; oi < ops.Count; oi++)
        {
            var op = ops[oi];
            switch (op.Type.ToUpperInvariant())
            {
                case "IO":
                    int ch = ChannelNum(op.IoChannel);
                    sb.AppendLine($"    ! {op.IoChannel}={(op.IoValue ? 1 : 0)}");
                    sb.AppendLine($"    SetDO do{ch}, {(op.IoValue ? 1 : 0)};");
                    break;
                case "WAIT":
                    sb.AppendLine($"    WaitTime {F(Math.Max(0.01, op.WaitMs / 1000.0))};");
                    break;
                case "MOVEJ":
                {
                    var wp = FindWp(wps, op.WaypointIndex);
                    if (wp == null) break;
                    int v = (int)Math.Round(op.Speed > 0 ? op.Speed : defSpeed);
                    var q = TrajectoryPoint.FromXyz(wp.X, wp.Y, wp.Z, wp.Rx, wp.Ry, wp.Rz).Quaternion;
                    // Подход точный: резать деталь в подходе нельзя.
                    sb.AppendLine($"    MoveJ [[{F(wp.X)},{F(wp.Y)},{F(wp.Z)}],[{F(q.Q1, "F6")},{F(q.Q2, "F6")},{F(q.Q3, "F6")},{F(q.Q4, "F6")}],[0,0,0,0],[9E9,9E9,9E9,9E9,9E9,9E9]], v{v}, fine, tool0;");
                    break;
                }
                default:
                {
                    var wp = FindWp(wps, op.WaypointIndex);
                    if (wp == null) break;
                    int v = (int)Math.Round(op.Speed > 0 ? op.Speed : defSpeed);
                    var q = TrajectoryPoint.FromXyz(wp.X, wp.Y, wp.Z, wp.Rx, wp.Ry, wp.Rz).Quaternion;
                    string zone = Postprocessors.FormatAbbZone(blend.For(oi));
                    sb.AppendLine($"    MoveL [[{F(wp.X)},{F(wp.Y)},{F(wp.Z)}],[{F(q.Q1, "F6")},{F(q.Q2, "F6")},{F(q.Q3, "F6")},{F(q.Q4, "F6")}],[0,0,0,0],[9E9,9E9,9E9,9E9,9E9,9E9]], v{v}, {zone}, tool0;");
                    break;
                }
            }
        }
        sb.AppendLine("  ENDPROC");
        sb.AppendLine("ENDMODULE");
        try { File.WriteAllText(path, sb.ToString(), Encoding.UTF8); return true; }
        catch { return false; }
    }

    private static bool WriteFanuc(IReadOnlyList<ProgramWaypoint> wps, List<ProgramOperation> ops, string path,
        double defSpeed, CellBlendMap blend)
    {
        var points = new List<ProgramWaypoint>();
        var sb = new StringBuilder();
        sb.AppendLine("/PROG  KENGACAD_CELL");
        sb.AppendLine("/ATTR");
        sb.AppendLine("COMMENT     = \"KengaCAD cell program\";");
        sb.AppendLine("/MN");
        sb.AppendLine("   1:  UTOOL_NUM=1 ;");
        sb.AppendLine("   2:  UFRAME_NUM=0 ;");
        int line = 3;
        int pnum = 1;
        for (int oi = 0; oi < ops.Count; oi++)
        {
            var op = ops[oi];
            switch (op.Type.ToUpperInvariant())
            {
                case "IO":
                    int ch = ChannelNum(op.IoChannel);
                    sb.AppendLine($"   {line}:  DO[{ch}]={(op.IoValue ? "ON" : "OFF")} ;");
                    line++;
                    break;
                case "WAIT":
                    sb.AppendLine($"   {line}:  WAIT  {F(Math.Max(0.01, op.WaitMs / 1000.0), "F2")} sec ;");
                    line++;
                    break;
                default:
                {
                    var wp = FindWp(wps, op.WaypointIndex);
                    if (wp == null) break;
                    points.Add(wp);
                    double spd = op.Speed > 0 ? op.Speed : defSpeed;
                    string motion = op.Type.Equals("MoveJ", StringComparison.OrdinalIgnoreCase) ? "J" : "L";
                    if (motion == "L")
                        sb.AppendLine($"   {line}:{motion} P[{pnum}] {F(spd, "F0")}mm/sec {Postprocessors.FormatFanucZone(blend.For(oi))}    ;");
                    else
                        sb.AppendLine($"   {line}:{motion} P[{pnum}] {F(spd, "F0")}% FINE    ;");
                    line++;
                    pnum++;
                    break;
                }
            }
        }
        sb.AppendLine("/POS");
        for (int i = 0; i < points.Count; i++)
        {
            var wp = points[i];
            sb.AppendLine($"P[{i + 1}]{{");
            sb.AppendLine("  GP1:");
            sb.AppendLine("  UF : 0, UT : 1,");
            sb.AppendLine($"  X = {F(wp.X)}  mm, Y = {F(wp.Y)}  mm, Z = {F(wp.Z)}  mm,");
            sb.AppendLine($"  W = {F(wp.Rx)}  deg, P = {F(wp.Ry)}  deg, R = {F(wp.Rz)}  deg");
            sb.AppendLine("};");
        }
        sb.AppendLine("/END");
        try { File.WriteAllText(path, sb.ToString(), Encoding.UTF8); return true; }
        catch { return false; }
    }

    private static bool WriteUr(IReadOnlyList<ProgramWaypoint> wps, List<ProgramOperation> ops, string path,
        double defSpeed, CellBlendMap blend)
    {
        var sb = new StringBuilder();
        sb.AppendLine("def kengacad_cell():");
        sb.AppendLine("  # KengaCAD — remap digital_out indices to cell");
        for (int oi = 0; oi < ops.Count; oi++)
        {
            var op = ops[oi];
            switch (op.Type.ToUpperInvariant())
            {
                case "IO":
                    int ch = ChannelNum(op.IoChannel);
                    sb.AppendLine($"  set_digital_out({Math.Max(0, ch - 1)}, {(op.IoValue ? "True" : "False")})");
                    break;
                case "WAIT":
                    sb.AppendLine($"  sleep({F(Math.Max(0.01, op.WaitMs / 1000.0))})");
                    break;
                default:
                {
                    var wp = FindWp(wps, op.WaypointIndex);
                    if (wp == null) break;
                    double s = Math.Max(0.01, (op.Speed > 0 ? op.Speed : defSpeed) / 1000.0);
                    // r — радиус сглаживания в метрах; 0 означает точную остановку.
                    double r = blend.UrRadius(oi);
                    sb.AppendLine($"  movel(p[{F(wp.X / 1000.0, "F5")}, {F(wp.Y / 1000.0, "F5")}, {F(wp.Z / 1000.0, "F5")}, {F(wp.Rx * Math.PI / 180.0, "F4")}, {F(wp.Ry * Math.PI / 180.0, "F4")}, {F(wp.Rz * Math.PI / 180.0, "F4")}], a=1.2, v={F(s)}, r={F(r, "F4")})");
                    break;
                }
            }
        }
        sb.AppendLine("end");
        try { File.WriteAllText(path, sb.ToString(), Encoding.UTF8); return true; }
        catch { return false; }
    }

    private static bool WriteYaskawa(IReadOnlyList<ProgramWaypoint> wps, List<ProgramOperation> ops, string path,
        double defSpeed, CellBlendMap blend)
    {
        // Сначала собираем движения, потом пишем инструкции: номер последней точки
        // нужен, чтобы поставить FINE на конце, а счётчик точек растёт в цикле.
        var moves = new List<(int OpIndex, ProgramWaypoint Wp, string Name, double Speed)>();
        var ioLines = new List<(int Order, string Line)>();
        int cIdx = 0;
        for (int oi = 0; oi < ops.Count; oi++)
        {
            var op = ops[oi];
            switch (op.Type.ToUpperInvariant())
            {
                case "IO":
                    int ch = ChannelNum(op.IoChannel);
                    ioLines.Add((cIdx, $"DOUT OT#({ch}) {(op.IoValue ? "ON" : "OFF")}"));
                    break;
                case "WAIT":
                    ioLines.Add((cIdx, $"TIMER T={F(Math.Max(0.01, op.WaitMs / 1000.0), "F2")}"));
                    break;
                default:
                {
                    var wp = FindWp(wps, op.WaypointIndex);
                    if (wp == null) continue;
                    moves.Add((oi, wp, $"C{cIdx:D5}", op.Speed > 0 ? op.Speed : defSpeed));
                    cIdx++;
                    break;
                }
            }
        }

        var inst = new StringBuilder();
        inst.AppendLine("NOP");
        int ioPos = 0;
        for (int i = 0; i < moves.Count; i++)
        {
            var (oi, wp, name, speed) = moves[i];
            while (ioPos < ioLines.Count && ioLines[ioPos].Order == i)
            {
                inst.AppendLine(ioLines[ioPos].Line);
                ioPos++;
            }

            if (i == 0)
            {
                // Подход обычно MOVJ, но если первая операция — MoveL с явной зоной
                // (например, из импортированной программы), тип обязан сохраниться:
                // молча превращать его в подход — это потеря данных.
                var first = ops[oi];
                bool keepLinear = first.Type.Equals("MoveL", StringComparison.OrdinalIgnoreCase)
                                  && first.ZonePercent >= 0;
                if (!keepLinear)
                {
                    inst.AppendLine($"MOVJ {name} VJ=50.00");
                    continue;
                }
                inst.AppendLine($"MOVL {name} V={F(speed, "F1")} {Postprocessors.FormatCntZone(blend.For(oi))}");
                continue;
            }

            // Конец программы — точная остановка; середина — зона из настроек.
            string zone = i == moves.Count - 1 ? "FINE" : Postprocessors.FormatCntZone(blend.For(oi));
            inst.AppendLine($"MOVL {name} V={F(speed, "F1")} {zone}");
        }
        while (ioPos < ioLines.Count)
        {
            inst.AppendLine(ioLines[ioPos].Line);
            ioPos++;
        }
        inst.AppendLine("END");

        var points = moves.Select(m => (m.Wp, m.Name)).ToList();
        var sb = new StringBuilder();
        sb.AppendLine("/JOB");
        sb.AppendLine("//NAME KENGACAD_CELL");
        sb.AppendLine("//POS");
        sb.AppendLine($"///NPOS {points.Count},0,0,0,0,0,0,0");
        sb.AppendLine("///TOOL 0");
        sb.AppendLine("///POSTYPE ROBOT");
        sb.AppendLine("///RECTAN");
        for (int i = 0; i < points.Count; i++)
        {
            var wp = points[i].Wp;
            sb.AppendLine($"C{i:D5}={F(wp.X)},{F(wp.Y)},{F(wp.Z)},{F(wp.Rx)},{F(wp.Ry)},{F(wp.Rz)}");
        }
        sb.AppendLine("//INST");
        sb.AppendLine($"///DATE {DateTime.Now.ToString("yyyy/MM/dd HH:mm", Inv)}");
        sb.AppendLine("///ATTR SC,RW");
        sb.AppendLine("///GROUP1 RB1");
        sb.AppendLine("///COMM KengaCAD cell program with IO");
        sb.Append(inst);
        sb.AppendLine("/END");
        try { File.WriteAllText(path, sb.ToString(), Encoding.UTF8); return true; }
        catch { return false; }
    }
}
