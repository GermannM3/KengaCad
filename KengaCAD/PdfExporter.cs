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
