using System;

namespace KengaCAD.CadTests;

/// <summary>
/// Единственный способ поднять ресурсы темы для UI-тестов.
///
/// <see cref="System.Windows.Application"/> создаётся в единственном экземпляре на AppDomain, а
/// xUnit исполняет разные классы тестов параллельно: без общей блокировки два потока
/// одновременно проходят проверку «Application.Current == null» и получают
/// «Не нельзя создать более одного экземпляра Application». Поэтому хелпер общий, а не
/// скопированный в каждый класс.
/// </summary>
internal static class WpfTestApp
{
    private static readonly object Gate = new();

    internal static void Ensure()
    {
        lock (Gate)
        {
            if (System.Windows.Application.Current != null) return;
            var app = new App();
            app.InitializeComponent();
        }
    }
}