using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KengaCAD.Core;

/// <summary>Сущность в файле документа.</summary>
public class CadEntityDto
{
    public string Type { get; set; } = "";
    public string Layer { get; set; } = "0";

    /// <summary>Цвет: имя палитры или #RRGGBB (старые файлы) либо #AARRGGBB.</summary>
    public string Color { get; set; } = "White";

    /// <summary>Идентификатор сущности. В файлах до 3.0 его нет — генерируется при чтении.</summary>
    public string Id { get; set; } = "";

    public double X0 { get; set; }
    public double Y0 { get; set; }
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double Radius { get; set; }
    public double StartAngle { get; set; }
    public double SweepAngle { get; set; }
    public List<double[]>? Points { get; set; }
    public string? Text { get; set; }
    public double TextHeight { get; set; } = 24;

    /// <summary>Замкнутость полилинии.</summary>
    public bool IsClosed { get; set; }

    /// <summary>Глобальная ширина полилинии (PEDIT Width), мм.</summary>
    public double Width { get; set; }

    /// <summary>Выпуклость сегментов полилинии (DXF bulge); пишется только при наличии дуг (с 3.3.0).</summary>
    public List<double>? Bulges { get; set; }

    /// <summary>Значения атрибутов вставки блока (TAG → значение).</summary>
    public Dictionary<string, string>? AttributeValues { get; set; }

    /// <summary>Тип линии сущности; пустая строка — из слоя.</summary>
    public string Linetype { get; set; } = "";

    /// <summary>Толщина линии сущности, мм; ноль — из слоя.</summary>
    public double Lineweight { get; set; }
}

/// <summary>Определение блока в файле документа.</summary>
public class CadBlockDto
{
    public string Name { get; set; } = "";
    public double BaseX { get; set; }
    public double BaseY { get; set; }
    public List<CadEntityDto> Entities { get; set; } = new();
    public List<CadBlockAttributeDto> Attributes { get; set; } = new();
}

/// <summary>Определение атрибута блока (ATTDEF).</summary>
public class CadBlockAttributeDto
{
    public string Tag { get; set; } = "";
    public string DefaultValue { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Height { get; set; } = 12;
}

/// <summary>Слой в файле документа (появился в версии 3.1.0).</summary>
public class CadLayerDto
{
    public string Name { get; set; } = "0";
    public bool Visible { get; set; } = true;
    public bool Frozen { get; set; }
    public bool Locked { get; set; }
    public string Color { get; set; } = "White";
    public string Linetype { get; set; } = "Continuous";
    public double Lineweight { get; set; } = 0.25;
}

/// <summary>Файл документа целиком.</summary>
public class CadDocumentDto
{
    public string Version { get; set; } = DocumentSerializer.CurrentVersion;
    public string Name { get; set; } = "";
    public List<CadEntityDto> Entities { get; set; } = new();
    public List<CadBlockDto> Blocks { get; set; } = new();
    public List<CadLayerDto> Layers { get; set; } = new();
    public string CurrentLayer { get; set; } = "0";
    public List<SheetDto>? Sheets { get; set; }

    /// <summary>Программа движений документа (появилась в версии 3.2.0).</summary>
    public List<ProgramWaypoint> ProgramWaypoints { get; set; } = new();
    public List<ProgramOperation> ProgramOperations { get; set; } = new();
}

public class SheetDto
{
    public string Name { get; set; } = "";
    public string Format { get; set; } = "A3";
    public double Scale { get; set; } = 1.0;
    public bool ShowFrame { get; set; } = true;
    public bool ShowTitleBlock { get; set; } = true;
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string Number { get; set; } = "";
}

/// <summary>
/// Сериализация документа в .kengacad (JSON). Версия пишется в файл: по ней
/// <see cref="DocumentMigration"/> решает, нужно ли приводить старый формат.
/// </summary>
public static class DocumentSerializer
{
    public const string CurrentVersion = "3.3.0";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static string Serialize(CadDocument document)
    {
        var dto = new CadDocumentDto
        {
            Version = CurrentVersion,
            Name = document.Name,
            Entities = document.Entities.Select(ToDto).ToList(),
            Blocks = document.Blocks.Select(ToBlockDto).ToList(),
            Layers = document.Layers.Select(l => new CadLayerDto
            {
                Name = l.Name,
                Visible = l.Visible,
                Frozen = l.Frozen,
                Locked = l.Locked,
                Color = l.Color.NameOrHex(),
                Linetype = l.Linetype,
                Lineweight = l.Lineweight
            }).ToList(),
            CurrentLayer = document.Layers.Current,
            Sheets = document.Sheets.Select(ToSheetDto).ToList(),
            ProgramWaypoints = document.ProgramWaypoints.ToList(),
            ProgramOperations = document.ProgramOperations.ToList()
        };
        return JsonSerializer.Serialize(dto, Options);
    }

    public static CadDocument Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Пустой файл документа.");

        var dto = JsonSerializer.Deserialize<CadDocumentDto>(json)
            ?? throw new InvalidDataException("Некорректный файл KengaCAD.");

        var doc = new CadDocument { Name = dto.Name };
        foreach (var e in dto.Entities)
        {
            var entity = FromDto(e);
            if (entity != null) doc.Entities.Add(entity);
        }
        foreach (var b in dto.Blocks)
        {
            doc.Blocks.Add(new CadBlockDefinition
            {
                Name = b.Name,
                BasePoint = new Point2D(b.BaseX, b.BaseY),
                Entities = b.Entities.Select(FromDto).Where(e => e != null).Cast<CadEntity>().ToList(),
                Attributes = b.Attributes.Select(a => new BlockAttributeDefinition
                {
                    Tag = a.Tag,
                    DefaultValue = a.DefaultValue,
                    Position = new Point2D(a.X, a.Y),
                    Height = a.Height
                }).ToList()
            });
        }

        // Слои: из файла 3.1.0, а для старых файлов — по именам, встреченным
        // у сущностей (иначе сущности на несуществующих слоях пропали бы с экрана).
        if (dto.Layers.Count > 0)
        {
            foreach (var l in dto.Layers)
            {
                var layer = doc.Layers.Add(l.Name);
                if (layer == null) continue;
                layer.Visible = l.Visible;
                layer.Frozen = l.Frozen;
                layer.Locked = l.Locked;
                layer.Color = CadColor.Parse(l.Color);
                layer.Linetype = string.IsNullOrWhiteSpace(l.Linetype) ? "Continuous" : l.Linetype;
                layer.Lineweight = l.Lineweight;
            }
        }
        else
        {
            foreach (var name in doc.Entities.Select(e => e.Layer).Distinct(StringComparer.OrdinalIgnoreCase))
                doc.Layers.Add(name);
        }
        if (doc.Layers.Exists(dto.CurrentLayer))
            doc.Layers.SetCurrent(dto.CurrentLayer);

        // Листы: из файла 4.1.0; старые файлы без листов получают лист по умолчанию.
        if (dto.Sheets != null)
        {
            foreach (var s in dto.Sheets)
            {
                doc.Sheets.Add(new Sheet
                {
                    Name = s.Name,
                    Format = Enum.TryParse<SheetFormat>(s.Format, out var f) ? f : SheetFormat.A3,
                    Scale = s.Scale,
                    ShowFrame = s.ShowFrame,
                    ShowTitleBlock = s.ShowTitleBlock,
                    Title = s.Title,
                    Author = s.Author,
                    Number = s.Number
                });
            }
        }
        else
        {
            doc.Sheets.Add(new Sheet());
        }

        // Программа движений: из файла 3.2.0. Старые файлы без программы читаются
        // как пустая — чертёж при этом остаётся валидным.
        foreach (var w in dto.ProgramWaypoints)
            doc.ProgramWaypoints.Add(w);
        foreach (var op in dto.ProgramOperations)
            doc.ProgramOperations.Add(op);
        return doc;
    }

    private static SheetDto ToSheetDto(Sheet s) => new()
    {
        Name = s.Name,
        Format = s.Format.ToString(),
        Scale = s.Scale,
        ShowFrame = s.ShowFrame,
        ShowTitleBlock = s.ShowTitleBlock,
        Title = s.Title,
        Author = s.Author,
        Number = s.Number
    };

    public static void Save(string path, CadDocument document) =>
        File.WriteAllText(path, Serialize(document));

    public static CadDocument Load(string path) => Deserialize(File.ReadAllText(path));

    public static CadEntityDto ToDto(CadEntity e)
    {
        var dto = new CadEntityDto
        {
            Id = e.Id.Value.ToString("X"),
            Layer = e.Layer,
            Color = e.Color.NameOrHex(),
            Linetype = e.Linetype,
            Lineweight = e.Lineweight
        };
        switch (e)
        {
            case LineEntity l:
                dto.Type = "LINE";
                dto.X0 = l.Start.X; dto.Y0 = l.Start.Y; dto.X1 = l.End.X; dto.Y1 = l.End.Y;
                break;
            case CircleEntity c:
                dto.Type = "CIRCLE";
                dto.X0 = c.Center.X; dto.Y0 = c.Center.Y; dto.Radius = c.Radius;
                break;
            case ArcEntity a:
                dto.Type = "ARC";
                dto.X0 = a.Center.X; dto.Y0 = a.Center.Y; dto.Radius = a.Radius;
                dto.StartAngle = a.StartAngle; dto.SweepAngle = a.SweepAngle;
                break;
            case RectangleEntity r:
                dto.Type = "RECT";
                dto.X0 = r.X0; dto.Y0 = r.Y0; dto.X1 = r.X1; dto.Y1 = r.Y1;
                break;
            case PolylineEntity pl:
                dto.Type = "POLYLINE";
                dto.Points = pl.Points.Select(p => new[] { p.X, p.Y }).ToList();
                dto.IsClosed = pl.IsClosed;
                dto.Width = pl.Width;
                // Дуги (bulge) пишем только если они есть — старые файлы и
                // прямые полилинии не меняют свой вид.
                if (pl.HasBulges) dto.Bulges = pl.Bulges.ToList();
                break;
            case TextEntity t:
                dto.Type = "TEXT";
                dto.X0 = t.Position.X; dto.Y0 = t.Position.Y;
                dto.Text = t.Text; dto.TextHeight = t.Height;
                break;
            case MTextEntity mt:
                dto.Type = "MTEXT";
                dto.X0 = mt.Position.X; dto.Y0 = mt.Position.Y;
                dto.Text = mt.Text; dto.TextHeight = mt.Height; dto.Radius = mt.Width;
                break;
            case DimDiameterEntity dd:
                dto.Type = "DIMDIAMETER";
                dto.X0 = dd.Center.X; dto.Y0 = dd.Center.Y; dto.Radius = dd.Radius;
                dto.X1 = dd.LabelPoint.X; dto.Y1 = dd.LabelPoint.Y;
                break;
            case DimAngularEntity da:
                dto.Type = "DIMANGULAR";
                dto.Points = new List<double[]>
                {
                    new[] { da.Vertex.X, da.Vertex.Y },
                    new[] { da.P1.X, da.P1.Y },
                    new[] { da.P2.X, da.P2.Y },
                    new[] { da.LabelPoint.X, da.LabelPoint.Y }
                };
                break;
            case DimLinearEntity d:
                dto.Type = "DIMLINEAR";
                dto.X0 = d.P1.X; dto.Y0 = d.P1.Y; dto.X1 = d.P2.X; dto.Y1 = d.P2.Y;
                dto.Radius = d.DimLinePoint.X; dto.StartAngle = d.DimLinePoint.Y;
                break;
            case DimRadiusEntity dr:
                dto.Type = "DIMRADIUS";
                dto.X0 = dr.Center.X; dto.Y0 = dr.Center.Y; dto.Radius = dr.Radius;
                dto.X1 = dr.LabelPoint.X; dto.Y1 = dr.LabelPoint.Y;
                break;
            case EllipseEntity el:
                dto.Type = "ELLIPSE";
                dto.X0 = el.Center.X; dto.Y0 = el.Center.Y;
                dto.Radius = el.MajorRadius; dto.StartAngle = el.MinorRadius;
                dto.TextHeight = el.RotationRad;
                break;
            case SplineEntity sp:
                dto.Type = "SPLINE";
                dto.Points = sp.ControlPoints.Select(p => new[] { p.X, p.Y }).ToList();
                dto.IsClosed = sp.IsClosed;
                dto.TextHeight = sp.Degree;
                break;
            case BlockReferenceEntity br:
                dto.Type = "BLOCKREF";
                dto.X0 = br.InsertPoint.X; dto.Y0 = br.InsertPoint.Y;
                dto.Text = br.BlockName; dto.StartAngle = br.RotationRad;
                dto.TextHeight = br.Scale;
                if (br.AttributeValues.Count > 0)
                    dto.AttributeValues = new Dictionary<string, string>(br.AttributeValues);
                break;
            case HatchEntity h:
                dto.Type = "HATCH";
                dto.Points = h.Boundary.Points.Select(p => new[] { p.X, p.Y }).ToList();
                dto.IsClosed = true;
                dto.StartAngle = h.AngleDeg;
                dto.Radius = h.Spacing;
                break;
        }
        return dto;
    }

    public static CadEntity? FromDto(CadEntityDto dto)
    {
        var color = CadColor.Parse(dto.Color);
        string layer = dto.Layer;
        CadEntity? entity = dto.Type switch
        {
            "LINE" => new LineEntity(new Point2D(dto.X0, dto.Y0), new Point2D(dto.X1, dto.Y1), color, layer),
            "CIRCLE" => new CircleEntity(new Point2D(dto.X0, dto.Y0), dto.Radius, color, layer),
            "ARC" => new ArcEntity(new Point2D(dto.X0, dto.Y0), dto.Radius, dto.StartAngle, dto.SweepAngle, color, layer),
            "RECT" => new RectangleEntity(new Point2D(dto.X0, dto.Y0), new Point2D(dto.X1, dto.Y1), color, layer),
            "POLYLINE" => new PolylineEntity(
                (dto.Points ?? new()).Select(p => new Point2D(p[0], p[1])).ToList(),
                color, layer, dto.IsClosed, dto.Width, dto.Bulges),
            "TEXT" => new TextEntity(new Point2D(dto.X0, dto.Y0), dto.Text ?? "", color, layer, dto.TextHeight),
            "MTEXT" => new MTextEntity(new Point2D(dto.X0, dto.Y0), dto.Text ?? "", color, layer, dto.TextHeight, dto.Radius),
            "DIMDIAMETER" => new DimDiameterEntity(new Point2D(dto.X0, dto.Y0), dto.Radius,
                new Point2D(dto.X1, dto.Y1), color, layer),
            "DIMANGULAR" => (dto.Points is { Count: >= 4 })
                ? new DimAngularEntity(
                    new Point2D(dto.Points[0][0], dto.Points[0][1]),
                    new Point2D(dto.Points[1][0], dto.Points[1][1]),
                    new Point2D(dto.Points[2][0], dto.Points[2][1]),
                    new Point2D(dto.Points[3][0], dto.Points[3][1]), color, layer)
                : null,
            "DIMLINEAR" => new DimLinearEntity(new Point2D(dto.X0, dto.Y0), new Point2D(dto.X1, dto.Y1),
                new Point2D(dto.Radius, dto.StartAngle), color, layer),
            "DIMRADIUS" => new DimRadiusEntity(new Point2D(dto.X0, dto.Y0), dto.Radius,
                new Point2D(dto.X1, dto.Y1), color, layer),
            "ELLIPSE" => new EllipseEntity(new Point2D(dto.X0, dto.Y0), dto.Radius, dto.StartAngle,
                dto.TextHeight, color, layer),
            "SPLINE" => new SplineEntity(
                (dto.Points ?? new()).Select(p => new Point2D(p[0], p[1])).ToList(),
                color, layer, dto.IsClosed, (int)dto.TextHeight),
            "BLOCKREF" => new BlockReferenceEntity(dto.Text ?? "", new Point2D(dto.X0, dto.Y0),
                dto.StartAngle, dto.TextHeight, color, layer)
            {
                AttributeValues = dto.AttributeValues != null
                    ? new Dictionary<string, string>(dto.AttributeValues)
                    : new Dictionary<string, string>()
            },
            "HATCH" => new HatchEntity(
                new PolylineEntity((dto.Points ?? new()).Select(p => new Point2D(p[0], p[1])).ToList(),
                    color, layer, true),
                dto.StartAngle, dto.Radius, HatchPattern.Lines, color, layer),
            _ => null
        };
        if (entity == null) return null;

        // Идентификатор из файла сохраняем: выбор и команды ссылаются на него.
        if (!string.IsNullOrWhiteSpace(dto.Id) && long.TryParse(dto.Id,
                System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out var idValue))
            entity.Id = new EntityId(idValue);
        entity.Linetype = dto.Linetype ?? "";
        entity.Lineweight = dto.Lineweight;
        return entity;
    }

    private static CadBlockDto ToBlockDto(CadBlockDefinition b) => new()
    {
        Name = b.Name,
        BaseX = b.BasePoint.X,
        BaseY = b.BasePoint.Y,
        Entities = b.Entities.Select(ToDto).ToList(),
        Attributes = b.Attributes.Select(a => new CadBlockAttributeDto
        {
            Tag = a.Tag,
            DefaultValue = a.DefaultValue,
            X = a.Position.X,
            Y = a.Position.Y,
            Height = a.Height
        }).ToList()
    };
}

/// <summary>
/// Приведение файла к текущей версии. Сейчас миграция одна: в файлах до 3.0
/// у сущностей не было идентификаторов — им генерируются новые.
/// </summary>
public static class DocumentMigration
{
    /// <summary>Версия файла до миграции (null — уже текущая).</summary>
    public static string? NeedsMigration(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("Version", out var v)) return "2.1.0";
            var version = v.GetString();
            return version == DocumentSerializer.CurrentVersion ? null : version;
        }
        catch (JsonException)
        {
            return "unknown";
        }
    }

    /// <summary>Прочитать файл любого известного формата.</summary>
    public static CadDocument LoadAny(string path)
    {
        string json = File.ReadAllText(path);
        string? version = NeedsMigration(json);
        if (version == null)
            return DocumentSerializer.Deserialize(json);

        // Старый формат отличался только отсутствием Id и версиями полей —
        // структура DTO та же, поэтому читаем тем же десериализатором.
        return DocumentSerializer.Deserialize(json);
    }
}
