using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace KengaCAD
{
    public class RobotDefinition
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Manufacturer { get; set; } = "";
        public string Description { get; set; } = "";
        /// <summary>Путь к полной модели (GLB/STL) относительно exe или assets/.</summary>
        public string ModelPath { get; set; } = "";
        /// <summary>Параметрические mesh звеньев (OEM look без проприетарных CAD).</summary>
        public List<LinkMeshSpec> LinkMeshes { get; set; } = new();
        public DhParams[] DhParams { get; set; } = Array.Empty<DhParams>();
        public double[] JointMin { get; set; } = new double[6];
        public double[] JointMax { get; set; } = new double[6];
        public double MaxReachMm { get; set; }
        public double PayloadKg { get; set; }

        public string DisplayName =>
            string.IsNullOrWhiteSpace(Manufacturer) ? Name : $"{Manufacturer} {Name}";

        /// <summary>Преобразовать в описание сосписками mesh (procedural fallback по бренду).</summary>
        public IReadOnlyList<LinkMeshSpec> ResolveLinkMeshes()
        {
            if (LinkMeshes.Count > 0) return LinkMeshes;
            return BuildDefaultLinkMeshes(Manufacturer);
        }

        public static List<LinkMeshSpec> BuildDefaultLinkMeshes(string manufacturer)
        {
            var (r, g, b) = manufacturer.ToUpperInvariant() switch
            {
                var m when m.Contains("KUKA") => ((byte)255, (byte)102, (byte)0),
                var m when m.Contains("ABB") => ((byte)255, (byte)50, (byte)50),
                var m when m.Contains("FANUC") => ((byte)255, (byte)210, (byte)0),
                var m when m.Contains("UR") || m.Contains("UNIVERSAL") => ((byte)30, (byte)90, (byte)180),
                var m when m.Contains("YASKAWA") || m.Contains("MOTOMAN") => ((byte)255, (byte)196, (byte)0),
                _ => ((byte)200, (byte)200, (byte)210)
            };
            double[] radii = { 70, 55, 48, 40, 32, 28, 22 };
            var list = new List<LinkMeshSpec>();
            for (int i = 0; i < radii.Length; i++)
            {
                list.Add(new LinkMeshSpec
                {
                    LinkIndex = i,
                    RadiusMm = radii[i],
                    ColorR = r, ColorG = g, ColorB = b
                });
            }
            return list;
        }
    }

    /// <summary>Загрузка библиотеки роботов из config/robots.json.</summary>
    public static class RobotLibrary
    {
        private static List<RobotDefinition>? _robots;

        public static IReadOnlyList<RobotDefinition> Robots
        {
            get
            {
                if (_robots == null) LoadInternal();
                return _robots!;
            }
        }

        public static void Load()
        {
            _robots = null;
            LoadInternal();
        }

        public static void Reload() => Load();

        private static void LoadInternal()
        {
            _robots = new List<RobotDefinition>();
            string path = Path.Combine(AppPaths.GetConfigDirectory(), "robots.json");
            if (!File.Exists(path))
            {
                _robots.Add(CreateFallback("demo", "Демо (6 осей)", "", RobotKinematics.DefaultDh,
                    new[] { -180.0, -120.0, -170.0, -190.0, -120.0, -350.0 },
                    new[] { 180.0, 120.0, 170.0, 190.0, 120.0, 350.0 }));
                return;
            }

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("robots", out var arr)) return;
                foreach (var item in arr.EnumerateArray())
                {
                    var id = item.GetProperty("id").GetString() ?? "";
                    var name = item.GetProperty("name").GetString() ?? id;
                    var mfr = item.TryGetProperty("manufacturer", out var m) ? m.GetString() ?? "" : "";
                    var desc = item.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "";
                    var dh = ParseDh(item);
                    var (jMin, jMax) = ParseJointLimits(item);
                    double reach = item.TryGetProperty("max_reach_mm", out var r) ? r.GetDouble() : 0;
                    double payload = item.TryGetProperty("payload_kg", out var p) ? p.GetDouble() : 0;
                    string modelPath = item.TryGetProperty("path", out var mp) ? mp.GetString() ?? "" : "";
                    var linkMeshes = ParseLinkMeshes(item, mfr);
                    _robots.Add(new RobotDefinition
                    {
                        Id = id,
                        Name = name,
                        Manufacturer = mfr,
                        Description = desc,
                        ModelPath = modelPath,
                        LinkMeshes = linkMeshes,
                        DhParams = dh,
                        JointMin = jMin,
                        JointMax = jMax,
                        MaxReachMm = reach,
                        PayloadKg = payload
                    });
                }
            }
            catch
            {
                _robots.Clear();
                _robots.Add(CreateFallback("demo", "Демо (6 осей)", "", RobotKinematics.DefaultDh,
                    new[] { -180.0, -120.0, -170.0, -190.0, -120.0, -350.0 },
                    new[] { 180.0, 120.0, 170.0, 190.0, 120.0, 350.0 }));
            }
        }

        public static RobotDefinition? FindByDisplayName(string displayName)
        {
            return Robots.FirstOrDefault(r =>
                r.DisplayName.Equals(displayName, StringComparison.OrdinalIgnoreCase) ||
                r.Name.Equals(displayName, StringComparison.OrdinalIgnoreCase));
        }

        public static RobotDefinition? FindById(string id)
            => Robots.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

        private static DhParams[] ParseDh(JsonElement item)
        {
            if (!item.TryGetProperty("dh_params", out var arr)) return RobotKinematics.DefaultDh;
            var list = new List<DhParams>();
            foreach (var row in arr.EnumerateArray())
            {
                var vals = row.EnumerateArray().Select(v => v.GetDouble()).ToArray();
                if (vals.Length >= 4)
                    list.Add(new DhParams(vals[0], vals[1], vals[2], vals[3]));
            }
            return list.Count >= 6 ? list.ToArray() : RobotKinematics.DefaultDh;
        }

        private static (double[] Min, double[] Max) ParseJointLimits(JsonElement item)
        {
            var jMin = Enumerable.Repeat(-180.0, 6).ToArray();
            var jMax = Enumerable.Repeat(180.0, 6).ToArray();
            if (!item.TryGetProperty("joint_limits", out var arr)) return (jMin, jMax);
            int i = 0;
            foreach (var pair in arr.EnumerateArray())
            {
                if (i >= 6) break;
                var vals = pair.EnumerateArray().Select(v => v.GetDouble()).ToArray();
                if (vals.Length >= 2)
                {
                    jMin[i] = vals[0];
                    jMax[i] = vals[1];
                }
                i++;
            }
            return (jMin, jMax);
        }

        private static List<LinkMeshSpec> ParseLinkMeshes(JsonElement item, string manufacturer)
        {
            var list = new List<LinkMeshSpec>();
            if (item.TryGetProperty("link_meshes", out var arr))
            {
                foreach (var el in arr.EnumerateArray())
                {
                    list.Add(new LinkMeshSpec
                    {
                        LinkIndex = el.TryGetProperty("link", out var li) ? li.GetInt32() : list.Count,
                        MeshPath = el.TryGetProperty("mesh", out var m) ? m.GetString() : null,
                        RadiusMm = el.TryGetProperty("radius_mm", out var rad) ? rad.GetDouble() : 40,
                        LengthScale = el.TryGetProperty("length_scale", out var ls) ? ls.GetDouble() : 1.0,
                        ColorR = el.TryGetProperty("r", out var cr) ? (byte)cr.GetInt32() : (byte)200,
                        ColorG = el.TryGetProperty("g", out var cg) ? (byte)cg.GetInt32() : (byte)200,
                        ColorB = el.TryGetProperty("b", out var cb) ? (byte)cb.GetInt32() : (byte)210
                    });
                }
            }
            if (list.Count == 0)
                list = RobotDefinition.BuildDefaultLinkMeshes(manufacturer);
            return list;
        }

        /// <summary>Разрешить путь модели относительно config/assets/exe.</summary>
        public static string? ResolveModelFile(RobotDefinition def)
        {
            if (string.IsNullOrWhiteSpace(def.ModelPath)) return null;
            var candidates = new[]
            {
                def.ModelPath,
                Path.Combine(AppContext.BaseDirectory, def.ModelPath),
                Path.Combine(AppContext.BaseDirectory, "assets", Path.GetFileName(def.ModelPath)),
                Path.Combine(AppPaths.GetConfigDirectory(), "..", def.ModelPath),
                Path.Combine(AppPaths.GetConfigDirectory(), "..", "assets", Path.GetFileName(def.ModelPath))
            };
            foreach (var c in candidates)
            {
                try
                {
                    var full = Path.GetFullPath(c);
                    if (File.Exists(full)) return full;
                }
                catch { /* ignore */ }
            }
            return null;
        }

        private static RobotDefinition CreateFallback(string id, string name, string mfr, DhParams[] dh,
            double[] jMin, double[] jMax) => new()
        {
            Id = id,
            Name = name,
            Manufacturer = mfr,
            DhParams = dh,
            JointMin = jMin,
            JointMax = jMax,
            LinkMeshes = RobotDefinition.BuildDefaultLinkMeshes(mfr),
            MaxReachMm = 800
        };
    }
}
