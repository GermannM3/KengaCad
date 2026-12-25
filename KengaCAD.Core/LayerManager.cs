using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD.Core;

/// <summary>
/// Слой документа: имя, видимость, заморозка, блокировка и стиль по умолчанию.
/// Слой «0» существует всегда и не удаляется — как в AutoCAD.
/// </summary>
public class CadLayer
{
    public CadLayer(string name)
    {
        Name = Normalize(name);
    }

    public string Name { get; }

    /// <summary>Рисовать ли сущности этого слоя.</summary>
    public bool Visible { get; set; } = true;

    /// <summary>
    /// Заморозка: слой не рисуется и не участвует в привязках, выборе и
    /// операциях (в отличие от Off — это состояние «выключен из расчёта»).
    /// </summary>
    public bool Frozen { get; set; }

    /// <summary>Блокировка: сущности видны, но редактировать и удалять их нельзя.</summary>
    public bool Locked { get; set; }

    /// <summary>Цвет по умолчанию для сущностей слоя.</summary>
    public CadColor Color { get; set; } = CadColor.FromRgb(255, 255, 255);

    /// <summary>Тип линии: Continuous, Dashed, Dotted, DashDot.</summary>
    public string Linetype { get; set; } = "Continuous";

    /// <summary>Толщина линии в мм.</summary>
    public double Lineweight { get; set; } = 0.25;

    /// <summary>Имя слоя сущности, если он описан; иначе имя самого слоя.</summary>
    public string DisplayName => Name;

    public static string Normalize(string name)
    {
        var trimmed = (name ?? "").Trim();
        return trimmed.Length == 0 ? "0" : trimmed;
    }

    public CadLayer Clone() => new(Name)
    {
        Visible = Visible,
        Frozen = Frozen,
        Locked = Locked,
        Color = Color,
        Linetype = Linetype,
        Lineweight = Lineweight
    };
}

/// <summary>
/// Менеджер слоёв документа. Хранит слои и текущий (слой, куда падают новые
/// сущности). Все изменения проходят через <see cref="LayerChanged"/>, чтобы UI
/// мог перерисовать список и холст.
/// </summary>
public class LayerManager : IEnumerable<CadLayer>
{
    private readonly List<CadLayer> _layers = new();

    /// <summary>Слои изменились (состав, видимость, текущий).</summary>
    public event Action? Changed;

    /// <summary>Имя слоя, на который создаются новые сущности.</summary>
    public string Current { get; private set; } = "0";

    public LayerManager()
    {
        Add("0");
    }

    public int Count => _layers.Count;

    public IReadOnlyList<CadLayer> All => _layers;

    public CadLayer this[string name] =>
        Get(name) ?? throw new KeyNotFoundException($"Слой «{name}» не найден.");

    public bool Exists(string name) => Get(name) != null;

    public CadLayer? Get(string name) =>
        _layers.FirstOrDefault(l => string.Equals(l.Name, CadLayer.Normalize(name), StringComparison.OrdinalIgnoreCase));

    /// <summary>Добавить слой. Возвращает null, если слой с таким именем уже есть.</summary>
    public CadLayer? Add(string name)
    {
        var normalized = CadLayer.Normalize(name);
        if (Exists(normalized)) return null;
        var layer = new CadLayer(normalized);
        _layers.Add(layer);
        Changed?.Invoke();
        return layer;
    }

    /// <summary>Удалить слой. Слой «0» и слои с сущностями не удаляются.</summary>
    public bool Remove(string name, CadDocument? document = null)
    {
        var layer = Get(name);
        if (layer == null) return false;
        if (string.Equals(layer.Name, "0", StringComparison.OrdinalIgnoreCase)) return false;
        if (document != null && document.Entities.Any(e =>
                string.Equals(e.Layer, layer.Name, StringComparison.OrdinalIgnoreCase)))
            return false;

        _layers.Remove(layer);
        if (string.Equals(Current, layer.Name, StringComparison.OrdinalIgnoreCase))
            Current = "0";
        Changed?.Invoke();
        return true;
    }

    /// <summary>Сделать слой текущим. Бросает, если слоя нет.</summary>
    public void SetCurrent(string name)
    {
        var layer = Get(name) ?? throw new KeyNotFoundException($"Слой «{name}» не найден.");
        if (Current == layer.Name) return;
        Current = layer.Name;
        Changed?.Invoke();
    }

    /// <summary>Изменить стиль слоя: цвет, тип линии, толщину (null — не менять).</summary>
    public bool SetStyle(string name, CadColor? color, string? linetype, double? lineweight)
    {
        var layer = Get(name);
        if (layer == null) return false;
        if (color.HasValue) layer.Color = color.Value;
        if (!string.IsNullOrWhiteSpace(linetype)) layer.Linetype = linetype;
        if (lineweight.HasValue) layer.Lineweight = lineweight.Value;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Слой сущности; неизвестный слой считается видимым слоем «0».</summary>
    public CadLayer Resolve(CadEntity entity) =>
        Get(entity.Layer) ?? Get("0")!;

    /// <summary>Видна ли сущность: слой существует, не выключен и не заморожен.</summary>
    public bool IsVisible(CadEntity entity)
    {
        var layer = Resolve(entity);
        return layer.Visible && !layer.Frozen;
    }

    /// <summary>Можно ли редактировать сущность: слой не заблокирован.</summary>
    public bool IsEditable(CadEntity entity) => !Resolve(entity).Locked;

    /// <summary>Сущности, видимые на чертеже (для отрисовки).</summary>
    public List<CadEntity> VisibleEntities(IEnumerable<CadEntity> entities) =>
        entities.Where(IsVisible).ToList();

    public IEnumerator<CadLayer> GetEnumerator() => _layers.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _layers.GetEnumerator();
}