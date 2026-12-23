using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD;

/// <summary>
/// Виртуальный ПЛК: модель дискретных входов-выходов и регистров для симуляции.
/// Позволяет проверять логику программ (DOUT, WAIT IN) без реального контроллера.
/// </summary>
public class VirtualPlc
{
    private readonly Dictionary<string, bool> _discreteOutputs = new();
    private readonly Dictionary<string, bool> _discreteInputs = new();
    private readonly Dictionary<string, int> _registers = new();

    /// <summary>Установить дискретный выход в состояние on/off.</summary>
    public void SetOutput(string name, bool value)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Имя выхода не может быть пустым", nameof(name));
        _discreteOutputs[name] = value;
    }

    /// <summary>Прочитать состояние дискретного выхода.</summary>
    public bool GetOutput(string name)
    {
        return _discreteOutputs.TryGetValue(name ?? "", out bool value) && value;
    }

    /// <summary>Установить дискретный вход в состояние on/off (эмуляция внешнего сигнала).</summary>
    public void SetInput(string name, bool value)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Имя входа не может быть пустым", nameof(name));
        _discreteInputs[name] = value;
    }

    /// <summary>Прочитать состояние дискретного входа.</summary>
    public bool GetInput(string name)
    {
        return _discreteInputs.TryGetValue(name ?? "", out bool value) && value;
    }

    /// <summary>Установить значение регистра (16-битное, 0..65535).</summary>
    public void SetRegister(string name, int value)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Имя регистра не может быть пустым", nameof(name));
        if (value < 0 || value > 65535)
            throw new ArgumentOutOfRangeException(nameof(value), "Регистр должен быть в диапазоне 0..65535");
        _registers[name] = value;
    }

    /// <summary>Прочитать значение регистра.</summary>
    public int GetRegister(string name)
    {
        return _registers.TryGetValue(name ?? "", out int value) ? value : 0;
    }

    /// <summary>Все имена дискретных выходов.</summary>
    public IEnumerable<string> OutputNames => _discreteOutputs.Keys.ToList();

    /// <summary>Все имена дискретных входов.</summary>
    public IEnumerable<string> InputNames => _discreteInputs.Keys.ToList();

    /// <summary>Все имена регистров.</summary>
    public IEnumerable<string> RegisterNames => _registers.Keys.ToList();

    /// <summary>Очистить все состояния (для теста).</summary>
    public void Clear()
    {
        _discreteOutputs.Clear();
        _discreteInputs.Clear();
        _registers.Clear();
    }
}