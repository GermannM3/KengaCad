using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace KengaCAD
{
    /// <summary>Конвертация DWG/STEP через ODA File Converter или FreeCAD (если установлены).</summary>
    public static class ExternalCadConverter
    {
        /// <summary>Кандидаты пути к ODAFileConverter.exe (Windows).</summary>
        private static readonly string[] OdaCandidates =
        {
            @"C:\Program Files\ODA\ODAFileConverter\ODAFileConverter.exe",
            @"C:\Program Files (x86)\ODA\ODAFileConverter\ODAFileConverter.exe",
            @"C:\Program Files\ODAFileConverter\ODAFileConverter.exe",
            @"C:\Program Files (x86)\ODAFileConverter\ODAFileConverter.exe",
        };

        public static string? TryConvertToDxf(string sourcePath, string targetFormat = "dxf")
        {
            var settings = LoadSettings();
            string ext = Path.GetExtension(sourcePath).ToLowerInvariant();
            string tempDir = Path.Combine(Path.GetTempPath(), "KengaCAD", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            if (TryOdaConvert(sourcePath, tempDir, settings, out var odaOut))
                return odaOut;

            if ((ext == ".step" || ext == ".stp" || ext == ".iges" || ext == ".igs") && TryFreeCadConvert(sourcePath, tempDir, settings, out var fcOut))
                return fcOut;

            return null;
        }

        /// <summary>DXF → DWG через ODA File Converter. Возвращает путь к .dwg или null.</summary>
        public static string? TryConvertDxfToDwg(string dxfPath)
        {
            var settings = LoadSettings();
            var oda = ResolveOda(settings);
            if (oda == null) return null;

            string tempDir = Path.Combine(Path.GetTempPath(), "KengaCAD", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var inDir = Path.GetDirectoryName(dxfPath)!;
                var psi = new ProcessStartInfo(oda,
                    $"\"{inDir}\" \"{tempDir}\" \"ACAD2018\" \"DWG\" \"0\" \"1\" \"{Path.GetFileName(dxfPath)}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(120000);
                var dwg = Path.Combine(tempDir, Path.GetFileNameWithoutExtension(dxfPath) + ".dwg");
                if (File.Exists(dwg)) return dwg;
            }
            catch { }
            return null;
        }

        /// <summary>True если ODA File Converter найден (авто-поиск + settings).</summary>
        public static bool IsOdaAvailable()
        {
            var settings = LoadSettings();
            return ResolveOda(settings) != null;
        }

        public static string? TryConvertStepToStl(string stepPath)
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "KengaCAD", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var settings = LoadSettings();
            if (TryFreeCadConvert(stepPath, tempDir, settings, out var stlPath) && stlPath.EndsWith(".stl", StringComparison.OrdinalIgnoreCase))
                return stlPath;
            return null;
        }

        public sealed class DependencyStatus
        {
            public bool FreeCadOk { get; set; }
            public bool OdaOk { get; set; }
            public string FreeCadPath { get; set; } = "";
            public string OdaPath { get; set; } = "";
            public string Summary =>
                $"FreeCAD={(FreeCadOk ? "OK" : "нет")} · ODA={(OdaOk ? "OK" : "нет")}";
            public string Detail =>
                $"STEP/IGES → STL через FreeCADCmd\n  Путь: {(string.IsNullOrEmpty(FreeCadPath) ? "(не задан)" : FreeCadPath)}\n  Статус: {(FreeCadOk ? "найден" : "НЕ НАЙДЕН — установите FreeCAD и укажите путь в config/settings.json")}\n\n" +
                $"DWG → DXF через ODA File Converter\n  Путь: {(string.IsNullOrEmpty(OdaPath) ? "(не найден)" : OdaPath)}\n  Статус: {(OdaOk ? "найден" : "НЕ НАЙДЕН — установите ODAFileConverter (бесплатно) или укажите путь в config/settings.json")}\n\n" +
                "Скачать FreeCAD: https://www.freecad.org/downloads.php\n" +
                "Скачать ODA File Converter: https://www.opendesign.com/guestfiles/oda_file_converter\n" +
                "Без ODA: DWG открывать через FreeCAD или конвертировать вручную в DXF.";
        }

        public static DependencyStatus GetDependencyStatus()
        {
            var s = LoadSettings();
            var free = ResolveFreeCad(s.FreeCadPath);
            var oda = ResolveOda(s);
            return new DependencyStatus
            {
                FreeCadPath = free ?? s.FreeCadPath,
                OdaPath = oda ?? "",
                FreeCadOk = free != null,
                OdaOk = oda != null
            };
        }

        private static string? ResolveFreeCad(string configured)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(configured)) candidates.Add(configured);
            candidates.Add(@"C:\Program Files\FreeCAD 1.0\bin\FreeCADCmd.exe");
            candidates.Add(@"C:\Program Files\FreeCAD 0.21\bin\FreeCADCmd.exe");
            candidates.Add(@"C:\Program Files\FreeCAD 0.20\bin\FreeCADCmd.exe");
            foreach (var c in candidates)
                if (File.Exists(c)) return c;
            return null;
        }

        /// <summary>ODA: сначала settings, потом авто-поиск по стандартным путям и PATH.</summary>
        private static string? ResolveOda(CadSettings settings)
        {
            // 1. Явно заданный путь.
            if (!string.IsNullOrWhiteSpace(settings.OdaConverterPath) && File.Exists(settings.OdaConverterPath))
                return settings.OdaConverterPath;

            // 2. Стандартные места установки.
            foreach (var c in OdaCandidates)
                if (File.Exists(c)) return c;

            // 3. PATH.
            try
            {
                var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (var dir in pathEnv.Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    var candidate = Path.Combine(dir.Trim(), "ODAFileConverter.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }

            return null;
        }

        private static bool TryOdaConvert(string input, string outDir, CadSettings settings, out string? outputPath)
        {
            outputPath = null;
            var oda = ResolveOda(settings);
            if (oda == null) return false;
            try
            {
                var inDir = Path.GetDirectoryName(input)!;
                var outFmt = "ACAD2018";
                var psi = new ProcessStartInfo(oda, $"\"{inDir}\" \"{outDir}\" \"{outFmt}\" \"DXF\" \"0\" \"1\" \"{Path.GetFileName(input)}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(120000);
                var dxf = Path.Combine(outDir, Path.GetFileNameWithoutExtension(input) + ".dxf");
                if (File.Exists(dxf)) { outputPath = dxf; return true; }
            }
            catch { }
            return false;
        }

        private static bool TryFreeCadConvert(string input, string outDir, CadSettings settings, out string? outputPath)
        {
            outputPath = null;
            var freeCad = ResolveFreeCad(settings.FreeCadPath) ?? settings.FreeCadPath;
            if (string.IsNullOrWhiteSpace(freeCad) || !File.Exists(freeCad)) return false;
            string outFile = Path.Combine(outDir, Path.GetFileNameWithoutExtension(input) + ".stl");
            string py = $"import FreeCAD, Mesh, Part; doc=FreeCAD.newDocument(); Part.insert(r\"{input.Replace("\\", "\\\\")}\", doc.Name); doc.recompute(); objs=[o for o in doc.Objects if hasattr(o,'Shape')]; Mesh.export(objs, r\"{outFile.Replace("\\", "\\\\")}\"); FreeCAD.closeDocument(doc.Name)";
            try
            {
                var psi = new ProcessStartInfo(freeCad, $"-c \"{py}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(180000);
                if (File.Exists(outFile)) { outputPath = outFile; return true; }
            }
            catch { }
            return false;
        }

        private static CadSettings LoadSettings()
        {
            try
            {
                var path = Path.Combine(PostprocessorEngine.GetConfigDirectory(), "settings.json");
                if (!File.Exists(path)) return new CadSettings();
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var cad = doc.RootElement.TryGetProperty("cad", out var c) ? c : default;
                return new CadSettings
                {
                    OdaConverterPath = cad.TryGetProperty("oda_converter_path", out var o) ? o.GetString() ?? "" : "",
                    FreeCadPath = cad.TryGetProperty("freecad_path", out var f) ? f.GetString() ?? "" : ""
                };
            }
            catch { return new CadSettings(); }
        }

        private class CadSettings
        {
            public string OdaConverterPath { get; set; } = "";
            public string FreeCadPath { get; set; } = @"C:\Program Files\FreeCAD 0.21\bin\FreeCADCmd.exe";
        }
    }
}
