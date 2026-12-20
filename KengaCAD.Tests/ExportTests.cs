using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace KengaCAD.Tests;

/// <summary>
/// Экспорт траектории в форматы контроллеров через публичный API Postprocessors.
/// Проверяем структуру каждого диалекта и инвариантный десятичный разделитель
/// (цех часто в ru-RU, а контроллер ждёт точку).
/// </summary>
public class ExportTests
{
    private static List<TrajectoryPoint> Demo() => new()
    {
        TrajectoryPoint.FromXyz(500, 0, 400, 180, 0, 0),
        TrajectoryPoint.FromXyz(600, 100, 300, 180, 0, 0),
        TrajectoryPoint.FromXyz(700, 0, 400, 180, 0, 0),
    };

    private static string WithTemp(string ext, Func<string, bool> run)
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_{Guid.NewGuid():N}{ext}");
        try
        {
            Assert.True(run(path), $"экспорт вернул false ({ext})");
            return File.ReadAllText(path);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void YaskawaInform_StructureIsWellFormed()
    {
        var text = WithTemp(".jbi", p => Postprocessors.ExportYaskawaInform(Demo(), p, 80, "KENGACAD_GP25"));
        foreach (var m in new[] { "/JOB", "//NAME", "///POSTYPE ROBOT", "NOP", "MOVJ C00000", "MOVL C00001", "END", "/END" })
            Assert.Contains(m, text);
    }

    [Fact]
    public void YaskawaInform_StopsExactlyByDefault()
    {
        // По умолчанию рез заканчивается там, где задумано: CNT не должно появляться само.
        var text = WithTemp(".jbi", p => Postprocessors.ExportYaskawaInform(Demo(), p, 80));
        Assert.DoesNotContain("CNT", text);
        Assert.Contains("FINE", text);
    }

    [Fact]
    public void YaskawaInform_WritesBlendZonesWhenAsked()
    {
        var text = WithTemp(".jbi", p => Postprocessors.ExportYaskawaInform(Demo(), p, 80, blendPercent: 25));

        // Подход и последняя точка остаются точными, середина получает зону.
        Assert.Contains("MOVJ C00000 VJ=50.00", text);
        Assert.Contains("MOVL C00001 V=80.0 CNT25", text);
        Assert.Contains("MOVL C00002 V=80.0 FINE", text);
    }

    [Fact]
    public void YaskawaInform_ForcedPointsStayExact()
    {
        // Сварка в точке 1: зона там недопустима, даже когда оператор включил сглаживание.
        var text = WithTemp(".jbi", p => Postprocessors.ExportYaskawaInform(Demo(), p, 80,
            blendPercent: 30, exactPoints: new[] { 1 }));

        Assert.Contains("MOVL C00001 V=80.0 FINE", text);
    }

    [Fact]
    public void KukaKrl_HasLinqAndVelocity()
    {
        var text = WithTemp(".krl", p => Postprocessors.ExportKukaKrl(Demo(), p, 100));
        Assert.Contains("DEF", text);
        Assert.Contains("$VEL.CP", text);
        Assert.Contains("LIN", text);
        Assert.Contains("END", text);
    }

    [Fact]
    public void AbbRapid_HasModuleAndProc()
    {
        var text = WithTemp(".mod", p => Postprocessors.ExportAbbRapid(Demo(), p, 100));
        Assert.Contains("MODULE", text);
        Assert.Contains("PROC main", text);
        Assert.Contains("MoveL", text);
        Assert.Contains("ENDPROC", text);
        Assert.Contains("ENDMODULE", text);
    }

    [Fact]
    public void FanucTp_HasProgAndMotion()
    {
        var text = WithTemp(".ls", p => Postprocessors.ExportFanucTp(Demo(), p, 100));
        Assert.Contains("/PROG", text);
        Assert.Contains("/MN", text);
        Assert.Contains("/POS", text);
        Assert.Contains("/END", text);
    }

    [Fact]
    public void UrScript_HasDefAndMovel()
    {
        var text = WithTemp(".urp", p => Postprocessors.ExportUrScript(Demo(), p));
        Assert.Contains("def", text);
        Assert.Contains("movel(", text);
        Assert.Contains("end", text);
    }

    [Fact]
    public void GCode_HasMotionAndStop()
    {
        var text = WithTemp(".nc", p => Postprocessors.ExportGCode(Demo(), p));
        Assert.Contains("G1 X", text);
        Assert.Contains("M30", text);
    }

    // ── Зоны непрерывного пути: KUKA / ABB / Fanuc / UR ──────────────────────────
    // Раньше зоны были только у Yaskawa (CNT), остальные бренды всегда ехали с
    // C_DIS / z50 / CNT100 / без r. Теперь зона берётся из PathBlending у всех.

    [Fact]
    public void KukaKrl_ExactByDefaultHasNoCDIS()
    {
        var text = WithTemp(".krl", p => Postprocessors.ExportKukaKrl(Demo(), p, 100));
        Assert.DoesNotContain("C_DIS", text);
        Assert.Contains("LIN {X", text);
    }

    [Fact]
    public void KukaKrl_BlendWritesCDIS()
    {
        var text = WithTemp(".krl", p => Postprocessors.ExportKukaKrl(Demo(), p, 100, blendPercent: 20));
        Assert.Contains("C_DIS", text);
        // первая и последняя точки — без C_DIS (подход и конец реза)
        Assert.DoesNotContain("LIN {X 500.000, Y 0.000, Z 400.000, A 180.000, B 0.000, C 0.000} C_DIS", text);
    }

    [Fact]
    public void AbbRapid_ExactByDefaultWritesFine()
    {
        var text = WithTemp(".mod", p => Postprocessors.ExportAbbRapid(Demo(), p, 100));
        Assert.Contains("fine", text);
        Assert.DoesNotContain("z10", text);
    }

    [Fact]
    public void AbbRapid_BlendWritesZone()
    {
        var text = WithTemp(".mod", p => Postprocessors.ExportAbbRapid(Demo(), p, 100, blendPercent: 20));
        // 20% → z10 в середине; концы остаются точными (fine)
        Assert.Contains("z10", text);
        Assert.Contains("fine", text);
    }

    [Fact]
    public void FanucTp_ExactByDefaultWritesFine()
    {
        var text = WithTemp(".ls", p => Postprocessors.ExportFanucTp(Demo(), p, 100));
        Assert.Contains("FINE", text);
        Assert.DoesNotContain("CNT", text);
    }

    [Fact]
    public void FanucTp_BlendWritesCnt()
    {
        var text = WithTemp(".ls", p => Postprocessors.ExportFanucTp(Demo(), p, 100, blendPercent: 30));
        Assert.Contains("CNT30", text);
        // концы контура остаются точными
        Assert.Contains("FINE", text);
    }

    [Fact]
    public void UrScript_ExactByDefaultHasZeroRadius()
    {
        var text = WithTemp(".urp", p => Postprocessors.ExportUrScript(Demo(), p));
        Assert.Contains("r=0.0000", text);
    }

    [Fact]
    public void UrScript_BlendWritesRadius()
    {
        var text = WithTemp(".urp", p => Postprocessors.ExportUrScript(Demo(), p, blendPercent: 50));
        // середина: 50% от 173.205 мм = 0.0866 м
        Assert.Contains("r=0.0866", text);
        // концы — точные (0)
        Assert.Contains("r=0.0000", text);
    }

    [Fact]
    public void YaskawaInform_DecimalIsInvariantUnderRuLocale()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
            var text = WithTemp(".jbi", p => Postprocessors.ExportYaskawaInform(Demo(), p, 80));
            // Координаты вида C00000=500.000,... — десятичный разделитель обязан быть точкой.
            Assert.Matches(@"C00000=\d+\.\d{3},", text);
            // Недопустимо: запятая как десятичный разделитель (C00000=500,000,...).
            Assert.DoesNotMatch(@"C\d{5}=\d+,\d{3},", text);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void Export_EmptyPoints_Fails()
    {
        string path = Path.Combine(Path.GetTempPath(), $"kenga_empty_{Guid.NewGuid():N}.jbi");
        Assert.False(Postprocessors.ExportYaskawaInform(new List<TrajectoryPoint>(), path));
    }

    /// <summary>
    /// Регрессия на «мёртвый» движок: раньше Scriban-шаблоны всегда падали
    /// (движок передавал строки, шаблоны ждали числа + for.index0) и молча
    /// отваливались в хардкод-fallback. Теперь TryExport обязан реально рендерить
    /// шаблон для каждого бренда — иначе кастомные постпроцессоры OEM не работают.
    /// </summary>
    [Theory]
    [InlineData("kuka_krl")]
    [InlineData("abb_rapid")]
    [InlineData("fanuc_tp")]
    [InlineData("yaskawa_inform")]
    [InlineData("ur_script")]
    public void PostprocessorEngine_TemplateActuallyRenders(string brandKey)
    {
        var pts = new List<TrajectoryPoint>
        {
            TrajectoryPoint.FromXyz(500, 0, 400, 180, 0, 0),
            TrajectoryPoint.FromXyz(600, 100, 300, 180, 0, 0),
        };
        string path = Path.Combine(Path.GetTempPath(), $"kenga_eng_{brandKey}_{Guid.NewGuid():N}.txt");
        try
        {
            bool ok = PostprocessorEngine.TryExport(brandKey, pts, path, 80);
            Assert.True(ok, $"{brandKey}: Scriban-шаблон не отрендерился (движок отвалился в fallback)");
            var text = File.ReadAllText(path);
            Assert.False(string.IsNullOrWhiteSpace(text), $"{brandKey}: шаблон дал пустой вывод");
            // Разделитель обязан быть точкой даже под ru-RU (проверяется отдельным тестом ниже).
            Assert.Contains(".", text);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
