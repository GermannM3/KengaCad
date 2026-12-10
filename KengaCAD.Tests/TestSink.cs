using System.Collections.Generic;

namespace KengaCAD.Tests;

/// <summary>Простой накопитель строк метрик, чтобы тесты могли печатать измеренные цифры.</summary>
internal static class TestSink
{
    public static readonly List<string> Lines = new();
    public static void Log(string s)
    {
        Lines.Add(s);
        System.Console.WriteLine(s);
    }
}
