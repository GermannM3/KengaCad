using KengaCAD.Core;
using System.Collections.Generic;
using System.IO;
using SkiaSharp;

namespace KengaCAD
{
    public static class PdfExporter
    {
        public static bool ExportDrawing(IEnumerable<CadEntity> entities, string filePath, float width = 1200, float height = 800)
        {
            using var stream = File.OpenWrite(filePath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = "KengaCAD Drawing",
                Author = "KengaCAD Professional",
                Creator = "KengaCAD Professional v2.1"
            });
            using var canvas = doc.BeginPage(width, height);
            canvas.Clear(SKColor.Parse("#FFFFFF"));
            canvas.Translate(40, 40);
            float scale = ComputeScale(entities, width - 80, height - 80);
            canvas.Scale(scale, scale);
            foreach (var ent in entities)
            {
                var clone = ent.Clone();
                // Белый на белом невидим — на бумаге рисуем тёмным.
                if (clone.Color.R + clone.Color.G + clone.Color.B > 600)
                    clone.Color = CadColor.FromRgb(0, 0, 0);
                CadRenderer.Draw(clone, canvas);
            }
            doc.EndPage();
            doc.Close();
            return true;
        }

        /// <summary>
        /// Экспорт листа с рамкой и штампом: формат A0-A4, масштаб, поля.
        /// </summary>
        public static bool ExportSheet(IEnumerable<CadEntity> entities, Sheet sheet, string filePath)
        {
            // 1 мм = 3.7795 точек (72 dpi / 25.4)
            const double MmToPoint = 72.0 / 25.4;
            float pageW = (float)(sheet.WidthMm * MmToPoint);
            float pageH = (float)(sheet.HeightMm * MmToPoint);

            using var stream = File.OpenWrite(filePath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = sheet.Title.Length > 0 ? sheet.Title : sheet.Name,
                Author = sheet.Author.Length > 0 ? sheet.Author : "KengaCAD Professional",
                Creator = "KengaCAD Professional v5.1"
            });
            using var canvas = doc.BeginPage(pageW, pageH);
            canvas.Clear(SKColor.Parse("#FFFFFF"));

            using var framePaint = new SKPaint
            {
                Color = SKColors.Black,
                StrokeWidth = 1.5f,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke
            };
            using var textPaint = new SKPaint
            {
                Color = SKColors.Black,
                TextSize = 12f,
                IsAntialias = true
            };

            // Рамка: отступ 10 мм
            float margin = (float)(10 * MmToPoint);
            if (sheet.ShowFrame)
                canvas.DrawRect(margin, margin, pageW - 2 * margin, pageH - 2 * margin, framePaint);

            // Чертёж в рабочей области с масштабом листа
            float drawW = pageW - 2 * margin - 40;
            float drawH = pageH - 2 * margin - 40 - (sheet.ShowTitleBlock ? 60 : 0);
            float scale = ComputeScale(entities, drawW, drawH) * (float)sheet.Scale;
            canvas.Save();
            canvas.Translate(margin + 20, margin + 20);
            canvas.Scale(scale, scale);
            foreach (var ent in entities)
            {
                var clone = ent.Clone();
                if (clone.Color.R + clone.Color.G + clone.Color.B > 600)
                    clone.Color = CadColor.FromRgb(0, 0, 0);
                CadRenderer.Draw(clone, canvas);
            }
            canvas.Restore();

            // Штамп: правый нижний угол, 180×60 мм
            if (sheet.ShowTitleBlock)
            {
                float tbW = (float)(180 * MmToPoint);
                float tbH = (float)(60 * MmToPoint);
                float tbX = pageW - margin - tbW;
                float tbY = pageH - margin - tbH;
                canvas.DrawRect(tbX, tbY, tbW, tbH, framePaint);
                // Горизонтальные линии
                canvas.DrawLine(tbX, tbY + tbH / 3, tbX + tbW, tbY + tbH / 3, framePaint);
                canvas.DrawLine(tbX, tbY + 2 * tbH / 3, tbX + tbW, tbY + 2 * tbH / 3, framePaint);
                // Вертикальная линия
                canvas.DrawLine(tbX + tbW / 2, tbY, tbX + tbW / 2, tbY + tbH, framePaint);
                // Текст
                canvas.DrawText(sheet.Title.Length > 0 ? sheet.Title : sheet.Name, tbX + 8, tbY + 20, textPaint);
                canvas.DrawText($"М 1:{sheet.Scale:0.##}", tbX + tbW / 2 + 8, tbY + 20, textPaint);
                canvas.DrawText(sheet.Author, tbX + 8, tbY + tbH / 3 + 20, textPaint);
                canvas.DrawText($"Формат {sheet.Format}", tbX + tbW / 2 + 8, tbY + tbH / 3 + 20, textPaint);
                canvas.DrawText(sheet.Number, tbX + 8, tbY + 2 * tbH / 3 + 20, textPaint);
                canvas.DrawText($"{sheet.WidthMm:0}×{sheet.HeightMm:0} мм", tbX + tbW / 2 + 8, tbY + 2 * tbH / 3 + 20, textPaint);
            }

            doc.EndPage();
            doc.Close();
            return true;
        }

        private static float ComputeScale(IEnumerable<CadEntity> entities, float viewW, float viewH)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (var e in entities)
            {
                var b = e.GetBounds();
                minX = System.Math.Min(minX, (float)b.MinX); minY = System.Math.Min(minY, (float)b.MinY);
                maxX = System.Math.Max(maxX, (float)b.MaxX); maxY = System.Math.Max(maxY, (float)b.MaxY);
            }
            float w = System.Math.Max(50, maxX - minX);
            float h = System.Math.Max(50, maxY - minY);
            return System.Math.Min(viewW / w, viewH / h) * 0.9f;
        }
    }
}
