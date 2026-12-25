using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using KengaCAD;

namespace KengaCAD.Core;

/// <summary>
/// Коллекция сущностей документа: список плюс индекс по идентификатору.
/// Индекс нужен, чтобы команды отмены и выбор ссылались на сущность, а не на
/// позицию: позиция меняется при вставке и удалении.
/// </summary>
public class EntityCollection : IEnumerable<CadEntity>
{
    private readonly List<CadEntity> _items = new();
    private readonly Dictionary<EntityId, int> _index = new();

    /// <summary>Сработало любое изменение состава. UI по нему перерисовывает холст.</summary>
    public event Action? Changed;

    public int Count => _items.Count;

    public CadEntity this[int i]
    {
        get => _items[i];
        set
        {
            var old = _items[i];
            _items[i] = value;
            _index[value.Id] = i;
            _index.Remove(old.Id);
            Changed?.Invoke();
        }
    }

    public void Add(CadEntity entity)
    {
        _items.Add(entity);
        _index[entity.Id] = _items.Count - 1;
        Changed?.Invoke();
    }

    public void AddRange(IEnumerable<CadEntity> entities)
    {
        foreach (var e in entities) Add(e);
    }

    /// <summary>Заменить сущность на позиции <paramref name="i"/> (обрезка, продление, правка).</summary>
    public void ReplaceAt(int i, CadEntity entity) => this[i] = entity;

    /// <summary>Вставить сущность на позицию <paramref name="i"/> (откат удаления).</summary>
    public void InsertAt(int i, CadEntity entity)
    {
        if (i < 0 || i > _items.Count) i = _items.Count;
        _items.Insert(i, entity);
        RebuildIndex();
        Changed?.Invoke();
    }

    private void RebuildIndex()
    {
        _index.Clear();
        for (int k = 0; k < _items.Count; k++)
            _index[_items[k].Id] = k;
    }

    public bool Remove(CadEntity entity)
    {
        int i = IndexOf(entity);
        if (i < 0) return false;
        RemoveAt(i);
        return true;
    }

    public void RemoveAt(int i)
    {
        if (i < 0 || i >= _items.Count) return;
        var old = _items[i];
        _items.RemoveAt(i);
        _index.Remove(old.Id);
        // Индексы всех последующих сдвигаются — перестраиваем хвост.
        for (int k = i; k < _items.Count; k++)
            _index[_items[k].Id] = k;
        Changed?.Invoke();
    }

    public void Clear()
    {
        if (_items.Count == 0) return;
        _items.Clear();
        _index.Clear();
        Changed?.Invoke();
    }

    public int IndexOf(CadEntity entity)
    {
        for (int i = 0; i < _items.Count; i++)
            if (ReferenceEquals(_items[i], entity)) return i;
        return -1;
    }

    public bool Contains(CadEntity entity) => IndexOf(entity) >= 0;

    public CadEntity? FindById(EntityId id) =>
        _index.TryGetValue(id, out var i) && i >= 0 && i < _items.Count ? _items[i] : null;

    public List<CadEntity> Selected => _items.Where(e => e.IsSelected).ToList();

    /// <summary>Оставить выделенной только одну сущность (или никого).</summary>
    public void SelectOnly(CadEntity? entity)
    {
        foreach (var e in _items)
            e.IsSelected = ReferenceEquals(e, entity);
    }

    public void DeselectAll()
    {
        foreach (var e in _items)
            e.IsSelected = false;
    }

    public CadBounds Bounds => CadGeometry.GetBounds(_items);

    /// <summary>Копии всех сущностей с теми же идентификаторами — снимок для отмены.</summary>
    public List<CadEntity> Snapshot() => _items.Select(e => e.Clone()).ToList();

    public void Restore(List<CadEntity> snapshot)
    {
        _items.Clear();
        _index.Clear();
        foreach (var e in snapshot)
        {
            _items.Add(e);
            _index[e.Id] = _items.Count - 1;
        }
        Changed?.Invoke();
    }

    public IEnumerator<CadEntity> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
}

/// <summary>
/// Документ: сущности, определения блоков, путь файла и признак изменений.
/// Это тот объект, который сериализуется в .kengacad и который откатывают команды.
/// </summary>
public class CadDocument
{
    public CadDocument() { }

    /// <summary>Документ поверх уже существующей коллекции — чтобы UI мог держать свою.</summary>
    public CadDocument(EntityCollection entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        Entities = entities;
    }

    public EntityCollection Entities { get; } = new();

    public List<CadBlockDefinition> Blocks { get; } = new();

    /// <summary>Листы (Layouts): формат бумаги, масштаб, штамп.</summary>
    public List<Sheet> Sheets { get; } = new();

    /// <summary>Слои документа: видимость, заморозка, блокировка, стиль.</summary>
    public LayerManager Layers { get; } = new();

    /// <summary>Геометрические ограничения для параметрического эскиза.</summary>
    public ConstraintCollection Constraints { get; } = new();

    /// <summary>
    /// Программа движений документа: точки и операции. Живёт вместе с чертежом и
    /// сериализуется в .kengacad — при открытии документа программа восстанавливается,
    /// поэтому чертёж, траектория и постпроцессор синхронны, а не склеены отдельно.
    /// </summary>
    public List<ProgramWaypoint> ProgramWaypoints { get; } = new();

    /// <summary>Операции программы движений (MoveJ/MoveL, зоны, IO).</summary>
    public List<ProgramOperation> ProgramOperations { get; } = new();

    public string Name { get; set; } = "";

    public string FilePath { get; set; } = "";

    /// <summary>Есть несохранённые изменения. UI по нему ставит «*» в заголовке.</summary>
    public bool IsDirty { get; set; }

    public CadBounds Bounds => Entities.Bounds;

    public void Clear()
    {
        Entities.Clear();
        Blocks.Clear();
        Constraints.Clear();
        ProgramWaypoints.Clear();
        ProgramOperations.Clear();
        IsDirty = true;
    }
}

/// <summary>Лист (Layout): формат бумаги, масштаб, рамка, штамп.</summary>
public class Sheet
{
    public string Name { get; set; } = "Лист 1";
    public SheetFormat Format { get; set; } = SheetFormat.A3;
    public double Scale { get; set; } = 1.0;
    public bool ShowFrame { get; set; } = true;
    public bool ShowTitleBlock { get; set; } = true;
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string Number { get; set; } = "";

    /// <summary>Ширина бумаги в мм (для масштаба печати).</summary>
    public double WidthMm => Format switch
    {
        SheetFormat.A4 => 297,
        SheetFormat.A3 => 420,
        SheetFormat.A2 => 594,
        SheetFormat.A1 => 841,
        SheetFormat.A0 => 1189,
        _ => 420
    };

    public double HeightMm => Format switch
    {
        SheetFormat.A4 => 210,
        SheetFormat.A3 => 297,
        SheetFormat.A2 => 420,
        SheetFormat.A1 => 594,
        SheetFormat.A0 => 841,
        _ => 297
    };
}

public enum SheetFormat { A4, A3, A2, A1, A0 }
