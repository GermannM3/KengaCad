using System.Diagnostics;
using System.Text;

namespace KengaCAD;

/// <summary>Внешний OpenSCAD CLI → STL (как FreeCAD: отдельный процесс).</summary>
public static class OpenScadRunner
{
    public static string? FindExecutable(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
            return configuredPath;

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator))
        {
            try
            {
                var p = Path.Combine(dir.Trim(), OperatingSystem.IsWindows() ? "openscad.exe" : "openscad");
                if (File.Exists(p)) return p;
            }
            catch { /* ignore */ }
        }

        if (OperatingSystem.IsWindows())
        {
            foreach (var root in new[]
                     {
                         @"C:\Program Files\OpenSCAD\openscad.exe",
                         @"C:\Program Files (x86)\OpenSCAD\openscad.exe"
                     })
            {
                if (File.Exists(root)) return root;
            }
        }

        return null;
    }

    public static async Task<(bool Ok, string StlPath, string Error)> RenderToStlAsync(
        string scadSource,
        string? openscadPath = null,
        CancellationToken ct = default)
    {
        var exe = FindExecutable(openscadPath);
        if (exe == null)
            return (false, "", "OpenSCAD не найден. Установите OpenSCAD или укажите путь в настройках AI.");

        var tmp = Path.Combine(Path.GetTempPath(), "kengacad_scad_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        var scadPath = Path.Combine(tmp, "part.scad");
        var stlPath = Path.Combine(tmp, "part.stl");
        await File.WriteAllTextAsync(scadPath, scadSource, Encoding.UTF8, ct).ConfigureAwait(false);

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = $"-o \"{stlPath}\" \"{scadPath}\"",
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null)
                return (false, "", "Не удалось запустить OpenSCAD.");
            var stderr = await proc.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            if (proc.ExitCode != 0 || !File.Exists(stlPath))
                return (false, "", "OpenSCAD ошибка: " + (string.IsNullOrWhiteSpace(stderr) ? $"exit {proc.ExitCode}" : stderr.Trim()));
            return (true, stlPath, "");
        }
        catch (Exception ex)
        {
            return (false, "", ex.Message);
        }
    }
}
