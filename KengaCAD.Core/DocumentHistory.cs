using System;
using System.Collections.Generic;

namespace KengaCAD.Core;

/// <summary>
/// Команда документа — объект, который умеет применить себя и отменить себя.
/// Это замена снимкам «весь список сущностей»: отмена точечная, а не «откатить всё».
/// </summary>
public abstract class DocumentCommand
{
    protected DocumentCommand(CadDocument document, string name)
    {
        Document = document;
        Name = name;
    }

    public CadDocument Document { get; }

    /// <summary>Что делает команда — показывается в статусе и в истории.</summary>
    public string Name { get; }

    public abstract void Redo();

    public abstract void Undo();
}

/// <summary>Добавить сущность в документ.</summary>
public class AddEntityCommand : DocumentCommand
{
    private readonly CadEntity _entity;

    public AddEntityCommand(CadDocument document, CadEntity entity, string? name = null)
        : base(document, name ?? $"Добавить {entity.GetType().Name}")
    {
        _entity = entity;
    }

    public CadEntity Entity => _entity;

    public override void Redo() => Document.Entities.Add(_entity);

    public override void Undo()
    {
        int i = Document.Entities.IndexOf(_entity);
        if (i >= 0) Document.Entities.RemoveAt(i);
    }
}

/// <summary>Удалить сущность, помня позицию для отмены.</summary>
public class RemoveEntityCommand : DocumentCommand
{
    private readonly CadEntity _entity;
    private readonly int _index;

    public RemoveEntityCommand(CadDocument document, CadEntity entity, string? name = null)
        : base(document, name ?? $"Удалить {entity.GetType().Name}")
    {
        _entity = entity;
        _index = document.Entities.IndexOf(entity);
    }

    public CadEntity Entity => _entity;

    public override void Redo()
    {
        int i = Document.Entities.IndexOf(_entity);
        if (i >= 0) Document.Entities.RemoveAt(i);
    }

    public override void Undo() => Document.Entities.InsertAt(_index, _entity);
}

/// <summary>
/// Заменить сущность на новой (обрезка, продление, правка свойства).
/// «До» и «после» — снимки: исходный объект можно мутировать дальше, история не поедет.
/// Позиция в коллекции ищется по <see cref="EntityId"/>, а не по ссылке: сущность могла
/// заменить на клон, а ссылка в команде указывать на старый объект.
/// </summary>
public class ReplaceEntityCommand : DocumentCommand
{
    private readonly EntityId _id;
    private readonly CadEntity _before;
    private readonly CadEntity _after;
    private int _index;

    public ReplaceEntityCommand(CadDocument document, CadEntity before, CadEntity after, string? name = null)
        : base(document, name ?? $"Изменить {before.GetType().Name}")
    {
        _id = before.Id;
        _before = before.Clone();
        _after = after.Clone();
        _index = document.Entities.IndexOf(before);
    }

    /// <summary>Текущая позиция сущности в коллекции; -1 если её там нет.</summary>
    private int Locate()
    {
        var current = Document.Entities.FindById(_id);
        if (current != null) _index = Document.Entities.IndexOf(current);
        return _index;
    }

    public override void Redo()
    {
        int i = Locate();
        if (i >= 0 && i < Document.Entities.Count)
            Document.Entities.ReplaceAt(i, _after);
        else
            Document.Entities.Add(_after);
    }

    public override void Undo()
    {
        int i = Locate();
        if (i >= 0 && i < Document.Entities.Count)
            Document.Entities.ReplaceAt(i, _before);
    }
}

/// <summary>
/// Изменение существующей сущности на месте (перемещение, поворот, зеркало, масштаб).
/// Мутатор применяется один раз — в конструкторе, поэтому «до» и «после» честные.
/// </summary>
public class EditEntityCommand : DocumentCommand
{
    private readonly EntityId _id;
    private readonly CadEntity _before;
    private readonly CadEntity _after;
    private int _index;

    public EditEntityCommand(CadDocument document, CadEntity entity, Action<CadEntity> mutate, string? name = null)
        : base(document, name ?? $"Изменить {entity.GetType().Name}")
    {
        _id = entity.Id;
        _before = entity.Clone();
        mutate(entity);
        _after = entity.Clone();
        _index = document.Entities.IndexOf(entity);
    }

    private int Locate()
    {
        var current = Document.Entities.FindById(_id);
        if (current != null) _index = Document.Entities.IndexOf(current);
        return _index;
    }

    public override void Redo()
    {
        int i = Locate();
        if (i >= 0 && i < Document.Entities.Count)
            Document.Entities.ReplaceAt(i, _after);
        else
            Document.Entities.Add(_after);
    }

    public override void Undo()
    {
        int i = Locate();
        if (i >= 0 && i < Document.Entities.Count)
            Document.Entities.ReplaceAt(i, _before);
    }
}

/// <summary>Несколько команд как одна: отмена одним действием (например, «удалить выделенное»).</summary>
public class CompositeCommand : DocumentCommand
{
    private readonly List<DocumentCommand> _commands = new();

    public CompositeCommand(CadDocument document, string name) : base(document, name) { }

    public IReadOnlyList<DocumentCommand> Commands => _commands;

    public CompositeCommand Add(DocumentCommand command)
    {
        _commands.Add(command);
        return this;
    }

    public override void Redo()
    {
        foreach (var c in _commands) c.Redo();
    }

    public override void Undo()
    {
        // Откат в обратном порядке — иначе состав списка поедет.
        for (int i = _commands.Count - 1; i >= 0; i--)
            _commands[i].Undo();
    }
}

/// <summary>
/// Менеджер отмены/повтора. Команды исполняются через <see cref="Execute"/> —
/// тогда каждая автоматически попадает в стек отмены.
/// </summary>
public class UndoRedoManager
{
    private readonly Stack<DocumentCommand> _undo = new();
    private readonly Stack<DocumentCommand> _redo = new();
    private bool _applying;

    /// <summary>Сработало после Execute/Undo/Redo/Clear: UI обновляет кнопки.</summary>
    public event Action? StateChanged;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int UndoCount => _undo.Count;

    public int RedoCount => _redo.Count;

    /// <summary>Название последнего действия — для статусной строки.</summary>
    public string? LastAction { get; private set; }

    /// <summary>Исполнить команду и положить её в стек отмены.</summary>
    public void Execute(DocumentCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Redo();
        _undo.Push(command);
        _redo.Clear();
        LastAction = command.Name;
        command.Document.IsDirty = true;
        StateChanged?.Invoke();
    }

    public void Undo()
    {
        if (_undo.Count == 0) return;
        var command = _undo.Pop();
        _applying = true;
        try { command.Undo(); }
        finally { _applying = false; }
        _redo.Push(command);
        LastAction = $"Отмена: {command.Name}";
        command.Document.IsDirty = true;
        StateChanged?.Invoke();
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
        var command = _redo.Pop();
        _applying = true;
        try { command.Redo(); }
        finally { _applying = false; }
        _undo.Push(command);
        LastAction = command.Name;
        command.Document.IsDirty = true;
        StateChanged?.Invoke();
    }

    /// <summary>Очистить историю (например, после открытия другого документа).</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        LastAction = null;
        StateChanged?.Invoke();
    }

    /// <summary>Идёт ли сейчас откат/повтор — вложенные Execute не должны плодить записи.</summary>
    public bool IsApplying => _applying;
}
