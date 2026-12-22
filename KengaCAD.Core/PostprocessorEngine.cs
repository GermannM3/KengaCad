using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Scriban;
using Scriban.Runtime;

namespace KengaCAD
{
    public static class PostprocessorEngine
    {
        private static readonly Dictionary<string, Dictionary<string, JsonElement>> _configCache = new();

        public static string GetConfigDirectory() => AppPaths.GetConfigDirectory();

        public static bool TryExport(string brandKey, IReadOnlyList<TrajectoryPoint> points, string filePath,
            double speedOverride = 0, double blendPercent = 0, IEnumerable<int>? exactPoints = null)
        {
            if (points == null || points.Count == 0) return false;
            try
            {
                var configDir = GetConfigDirectory();
                if (!LoadBrandConfig(configDir, brandKey, out var cfg)) return false;
                string templateName = cfg.TryGetValue("template", out var tEl) ? tEl.GetString() ?? "" : "";
                if (string.IsNullOrEmpty(templateName)) return false;
                templateName = Path.ChangeExtension(templateName, ".sbn");
                var templatePath = Path.Combine(configDir, "templates", templateName);
                if (!File.Exists(templatePath))
                    templatePath = Path.Combine(configDir, "templates", Path.GetFileNameWithoutExtension(templateName) + ".sbn");
                if (!File.Exists(templatePath)) return false;

                var templateText = File.ReadAllText(templatePath);
                var template = Template.Parse(templateText);
                if (template.HasErrors) return false;

                var scriptObj = new ScriptObject();
                foreach (var kv in cfg)
                    scriptObj.Add(kv.Key, JsonToObject(kv.Value));

                var inv = System.Globalization.CultureInfo.InvariantCulture;

                // Скорость в мм/с: override → default_speed_mms → default_speed_ms*1000 → 100.
                double speed = speedOverride > 0 ? speedOverride :
                    cfg.TryGetValue("default_speed_mms", out var sp) ? sp.GetDouble() :
                    cfg.TryGetValue("default_speed_ms", out var spMs) ? spMs.GetDouble() * 1000.0 : 100.0;
                double accel = cfg.TryGetValue("default_accel", out var acEl) ? acEl.GetDouble() : 1.2;

                // Числовые значения (не строки): шаблоны выполняют арифметику
                // (pt.x / 1000.0) и числовое форматирование (math.format / math.round).
                scriptObj.Add("speed_mms", speed);
                scriptObj.Add("speed_ms", speed / 1000.0);
                scriptObj.Add("accel", accel);
                scriptObj.Add("date", DateTime.Now.ToString("yyyy/MM/dd HH:mm", inv));
                scriptObj.Add("points", BuildPointList(points));

                // Зона непрерывного пути: индекс по точкам для шаблона и общее правило.
                // exactPoints — индексы, где остановка обязательна (сварка, обход).
                var blend = PathBlending.ForContour(points.Count, blendPercent, exactPoints);
                scriptObj.Add("blend_percent", blendPercent);
                scriptObj.Add("blends", BuildBlendList(points, blend, inv));

                // Scriban форматирует числа через собственный инвариантный контекст (не потоковый
                // CurrentCulture), поэтому ru-RU в цехе не ломает десятичный разделитель.
                var context = new TemplateContext();
                context.PushGlobal(scriptObj);
                var result = template.Render(context);
                File.WriteAllText(filePath, result);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static List<object> BuildPointList(IReadOnlyList<TrajectoryPoint> points)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var list = new List<object>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                var pt = points[i];
                var q = pt.Quaternion;
                // Числа (double), а не строки: шаблоны делают арифметику и math.format.
                // idx/i — предвычисленные индексы, чтобы не зависеть от for.index0 (нет в Scriban).
                list.Add(new
                {
                    i = i,
                    i1 = i + 1,
                    idx = i.ToString("D5", inv),
                    x = pt.X,
                    y = pt.Y,
                    z = pt.Z,
                    rx = pt.Rx,
                    ry = pt.Ry,
                    rz = pt.Rz,
                    q1 = q.Q1,
                    q2 = q.Q2,
                    q3 = q.Q3,
                    q4 = q.Q4,
                    // Тип дуги для INFORM: "circular" → MOVC, "spline" → MOVS, иначе MOVL.
                    arc = pt.ArcKind switch
                    {
                        TrajectoryArcKind.Circular => "circular",
                        TrajectoryArcKind.Spline => "spline",
                        _ => "none"
                    }
                });
            }
            return list;
        }

        /// <summary>
        /// Список зон по точкам для шаблона. Каждое имя — имя точки (C00001, C00002, ...).
        /// Значение каждой зоны — готовые строки для диалектов:
        ///   cnt   — "FINE" / "CNT20"   (Yaskawa INFORM, Fanuc TP — процент)
        ///   abb   — "fine" / "z10"     (ABB RAPID: zN = round(percent/2), 1..50)
        ///   kuka  — "" / " C_DIS"      (KUKA KRL: приближённое позиционирование)
        ///   ur_r  — радиус в метрах (процент от расстояния до следующей точки, 0 — точно)
        /// Готовая строка, а не число: диалекты пишут зону по-разному.
        /// </summary>
        private static List<object> BuildBlendList(IReadOnlyList<TrajectoryPoint> points,
            BlendDecision[] blend, System.Globalization.CultureInfo inv)
        {
            var list = new List<object>(blend.Length);
            for (int i = 0; i < blend.Length; i++)
            {
                var d = blend[i];
                double radiusM = 0;
                if (!d.IsExact && i + 1 < points.Count)
                {
                    var cur = points[i];
                    var next = points[i + 1];
                    double dx = next.X - cur.X, dy = next.Y - cur.Y, dz = next.Z - cur.Z;
                    double distanceMm = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    radiusM = d.Value / 100.0 * distanceMm / 1000.0;
                }

                int abbN = (int)Math.Round(d.Value / 2.0);
                if (abbN < 1) abbN = 1;
                if (abbN > 50) abbN = 50;

                list.Add(new
                {
                    i = i,
                    idx = i.ToString("D5", inv),
                    name = $"C{i:D5}",
                    exact = d.IsExact,
                    percent = d.Value,
                    cnt = d.IsExact ? "FINE" : $"CNT{(int)Math.Round(d.Value)}",
                    abb = d.IsExact ? "fine" : $"z{abbN}",
                    kuka = d.IsExact ? "" : " C_DIS",
                    ur_r = radiusM
                });
            }
            return list;
        }

        private static bool LoadBrandConfig(string configDir, string brandKey, out Dictionary<string, JsonElement> cfg)
        {
            cfg = new Dictionary<string, JsonElement>();
            if (!_configCache.TryGetValue(brandKey, out cfg!))
            {
                var jsonPath = Path.Combine(configDir, "postprocessors.json");
                if (!File.Exists(jsonPath)) return false;
                var root = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(jsonPath));
                if (root == null || !root.TryGetValue(brandKey, out var brandEl)) return false;
                cfg = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(brandEl.GetRawText())
                      ?? new Dictionary<string, JsonElement>();
                _configCache[brandKey] = cfg;
            }
            return cfg.Count > 0;
        }

        private static object? JsonToObject(JsonElement el) => el.ValueKind switch
        {
            JsonValueKind.String => el.GetString(),
            JsonValueKind.Number => el.TryGetInt64(out var l) ? l : el.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            _ => el.GetRawText()
        };
    }
}
