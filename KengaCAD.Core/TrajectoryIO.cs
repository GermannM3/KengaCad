using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace KengaCAD
{
    /// <summary>Импорт/экспорт траекторий CSV/JSON (RoboCAD-совместимый).</summary>
    public static class TrajectoryIO
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>
        /// Карта столбцов CSV. По умолчанию — порядок, который пишут ExportCsv*:
        /// X,Y,Z,Rx,Ry,Rz,Speed,Accel. При наличии заголовка столбцы ищутся по именам.
        /// </summary>
        private readonly struct ColumnMap
        {
            public int X { get; init; }
            public int Y { get; init; }
            public int Z { get; init; }
            public int Rx { get; init; }
            public int Ry { get; init; }
            public int Rz { get; init; }
            public int Speed { get; init; }
            public int Accel { get; init; }

            /// <summary>Позиционный порядок без заголовка.</summary>
            public static ColumnMap Positional => new()
            {
                X = 0, Y = 1, Z = 2, Rx = 3, Ry = 4, Rz = 5, Speed = 6, Accel = 7
            };

            public static ColumnMap FromHeader(string[] header)
            {
                var pos = Positional;
                int x = IndexOf(header, "x", "px");
                int y = IndexOf(header, "y", "py");
                if (x < 0 || y < 0) return pos; // заголовок нераспознан → позиционный порядок
                return new ColumnMap
                {
                    X = x,
                    Y = y,
                    Z = IndexOf(header, "z", "pz"),
                    Rx = IndexOf(header, "rx", "roll", "a"),
                    Ry = IndexOf(header, "ry", "pitch", "b"),
                    Rz = IndexOf(header, "rz", "yaw", "c"),
                    Speed = IndexOf(header, "speed", "v", "speed_mms"),
                    Accel = IndexOf(header, "accel", "a_accel")
                };
            }

            private static int IndexOf(string[] header, params string[] names)
            {
                foreach (var n in names)
                {
                    // Заголовки пишут в любом регистре («X,Y,Z» и «x,y,z»).
                    int i = Array.FindIndex(header, h => h.Equals(n, StringComparison.OrdinalIgnoreCase));
                    if (i >= 0) return i;
                }
                return -1;
            }
        }

        /// <summary>
        /// Импорт путевых точек из CSV. Читаются ориентация (Rx/Ry/Rz), скорость и
        /// ускорение — раньше импорт брал только X/Y/Z, из-за чего round-trip терял
        /// позу инструмента.
        /// </summary>
        public static List<ProgramWaypoint> ImportCsv(string filePath)
        {
            var result = new List<ProgramWaypoint>();
            using var reader = new StreamReader(filePath, Encoding.UTF8);

            var map = ColumnMap.Positional;
            string? line;
            bool headerProcessed = false;

            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var cells = Split(line);

                if (!headerProcessed)
                {
                    headerProcessed = true;
                    // Первая строка: либо заголовок, либо сразу данные.
                    if (!IsNumeric(cells[0]))
                    {
                        map = ColumnMap.FromHeader(cells);
                        continue;
                    }
                }

                AddRow(result, cells, map);
            }

            for (int i = 0; i < result.Count; i++)
                result[i].Index = i + 1;
            return result;
        }

        private static string[] Split(string line) =>
            line.Split(',', ';').Select(c => c.Trim()).ToArray();

        private static bool IsNumeric(string cell) =>
            double.TryParse(cell, NumberStyles.Float, Inv, out _);

        private static bool TryGet(string[] cells, int index, out double value)
        {
            value = 0;
            return index >= 0 && index < cells.Length
                   && double.TryParse(cells[index], NumberStyles.Float, Inv, out value);
        }

        private static void AddRow(List<ProgramWaypoint> result, string[] cells, ColumnMap map)
        {
            // X и Y обязательны; остальное — по наличию колонок.
            if (!TryGet(cells, map.X, out var x)) return;
            if (!TryGet(cells, map.Y, out var y)) return;

            var wp = new ProgramWaypoint
            {
                X = x,
                Y = y,
                Z = TryGet(cells, map.Z, out var z) ? z : 0,
                Speed = 120,
                Accel = 300
            };
            if (TryGet(cells, map.Rx, out var rx)) wp.Rx = rx;
            if (TryGet(cells, map.Ry, out var ry)) wp.Ry = ry;
            if (TryGet(cells, map.Rz, out var rz)) wp.Rz = rz;
            if (TryGet(cells, map.Speed, out var speed) && speed > 0) wp.Speed = speed;
            if (TryGet(cells, map.Accel, out var accel) && accel > 0) wp.Accel = accel;
            result.Add(wp);
        }

        public static bool ExportCsv(IReadOnlyList<TrajectoryPoint> points, string filePath)
        {
            var sb = new StringBuilder();
            sb.AppendLine("X,Y,Z,Rx,Ry,Rz");
            foreach (var p in points)
                sb.AppendLine(string.Join(",",
                    p.X.ToString("F3", Inv),
                    p.Y.ToString("F3", Inv),
                    p.Z.ToString("F3", Inv),
                    p.Rx.ToString("F3", Inv),
                    p.Ry.ToString("F3", Inv),
                    p.Rz.ToString("F3", Inv)));
            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
            return true;
        }

        public static bool ExportCsvWaypoints(IReadOnlyList<ProgramWaypoint> waypoints, string filePath)
        {
            var sb = new StringBuilder();
            sb.AppendLine("X,Y,Z,Rx,Ry,Rz,Speed,Accel");
            foreach (var p in waypoints)
                sb.AppendLine(string.Join(",",
                    p.X.ToString("F3", Inv),
                    p.Y.ToString("F3", Inv),
                    p.Z.ToString("F3", Inv),
                    p.Rx.ToString("F3", Inv),
                    p.Ry.ToString("F3", Inv),
                    p.Rz.ToString("F3", Inv),
                    p.Speed.ToString("F1", Inv),
                    p.Accel.ToString("F1", Inv)));
            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
            return true;
        }
    }
}
