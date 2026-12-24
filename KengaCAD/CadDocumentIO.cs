using KengaCAD.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KengaCAD
{
    /// <summary>
    /// Ввод-вывод документа. Сериализация живёт в ядре (<see cref="DocumentSerializer"/>),
    /// здесь только совместимые сигнатуры для UI и вход/выход DXF.
    /// </summary>
    public static class CadDocumentIO
    {
        /// <summary>Сохранить сущности и блоки в .kengacad (формат 3.1.0 со слоями).</summary>
        public static string SaveNative(string path, IEnumerable<CadEntity> entities, IEnumerable<CadBlockDefinition> blocks)
        {
            var doc = new CadDocument();
            doc.Entities.AddRange(entities);
            doc.Blocks.AddRange(blocks);
            DocumentSerializer.Save(path, doc);
            return path;
        }

        /// <summary>Сохранить документ целиком (вместе с именем и путём).</summary>
        public static string SaveDocument(string path, CadDocument document)
        {
            document.FilePath = path;
            document.IsDirty = false;
            DocumentSerializer.Save(path, document);
            return path;
        }

        /// <summary>Загрузить документ любого известного формата (включая 2.1.0).</summary>
        public static (List<CadEntity> entities, List<CadBlockDefinition> blocks) LoadNative(string path)
        {
            var doc = LoadDocument(path);
            return (doc.Entities.ToList(), doc.Blocks);
        }

        /// <summary>Загрузить документ целиком.</summary>
        public static CadDocument LoadDocument(string path) => DocumentMigration.LoadAny(path);

        public static List<CadEntity> ImportDxf(string path) => NetDxfIO.Import(path);

        /// <summary>Импорт DXF целиком: сущности и слои (цвет, видимость, заморозка, блокировка).</summary>
        public static CadDocument ImportDxfDocument(string path) => NetDxfIO.ImportDocument(path);

        public static void ExportDxf(string path, IEnumerable<CadEntity> entities) => NetDxfIO.Export(path, entities);

        /// <summary>Экспорт DXF вместе со слоями документа (цвет, видимость, заморозка, блокировка).</summary>
        public static void ExportDxf(string path, IEnumerable<CadEntity> entities, LayerManager? layers) =>
            NetDxfIO.Export(path, entities, layers);

        /// <summary>Экспорт DXF вместе со слоями и определениями блоков.</summary>
        public static void ExportDxf(string path, IEnumerable<CadEntity> entities, LayerManager? layers,
            IEnumerable<CadBlockDefinition>? blocks) =>
            NetDxfIO.Export(path, entities, layers, blocks);
    }
}