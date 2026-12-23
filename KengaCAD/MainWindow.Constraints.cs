using System.Linq;
using System.Windows;
using KengaCAD.Core;

namespace KengaCAD;

/// <summary>
/// Методы MainWindow для работы с параметрическими ограничениями.
/// Вынесены в отдельный файл, чтобы не раздувать MainWindow.xaml.cs.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Добавить ограничение типа Horizontal/Vertical к выделенной сущности.
    /// </summary>
    private void AddConstraintToSelected(ConstraintType type)
    {
        var selected = _entities.Where(e => e.IsSelected).ToList();
        if (selected.Count == 0)
        {
            StatusText.Text = "Ограничение: выберите сущность";
            AppendOutput(StatusText.Text);
            return;
        }

        if (selected.Count > 1)
        {
            StatusText.Text = "Ограничение: выберите одну сущность";
            AppendOutput(StatusText.Text);
            return;
        }

        var entity = selected[0];
        var constraint = new Constraint
        {
            Type = type,
            Entity1Id = entity.Id
        };
        _document.Constraints.Add(constraint);
        _document.IsDirty = true;

        StatusText.Text = $"Ограничение добавлено: {type}";
        AppendOutput(StatusText.Text);
    }

    /// <summary>
    /// Добавить ограничение типа Parallel/Perpendicular/Equal к двум выделенным сущностям.
    /// </summary>
    private void AddConstraintToTwoSelected(ConstraintType type)
    {
        var selected = _entities.Where(e => e.IsSelected).ToList();
        if (selected.Count != 2)
        {
            StatusText.Text = $"Ограничение {type}: выберите ровно 2 сущности";
            AppendOutput(StatusText.Text);
            return;
        }

        var constraint = new Constraint
        {
            Type = type,
            Entity1Id = selected[0].Id,
            Entity2Id = selected[1].Id
        };
        _document.Constraints.Add(constraint);
        _document.IsDirty = true;

        StatusText.Text = $"Ограничение добавлено: {type}";
        AppendOutput(StatusText.Text);
    }

    /// <summary>
    /// Запустить solver ограничений для выделенных сущностей.
    /// </summary>
    private void SolveConstraints()
    {
        var selected = _entities.Where(e => e.IsSelected).ToList();
        if (selected.Count == 0)
        {
            StatusText.Text = "Solver: выберите сущности с ограничениями";
            AppendOutput(StatusText.Text);
            return;
        }

        var solver = new ConstraintSolver { MaxIterations = 100, Tolerance = 1e-6 };
        var result = solver.Solve(_document);

        if (result.Converged)
        {
            StatusText.Text = $"Solver: сошлось за {result.Iterations} итераций (ошибка {result.MaxError:F6})";
            AppendOutput(StatusText.Text);
        }
        else
        {
            StatusText.Text = $"Solver: не сошлось ({result.Message})";
            AppendOutput(StatusText.Text);
        }

        // Перерисовать холст после изменения сущностей
        _drawingCanvas?.InvalidateVisual();
        _document.IsDirty = true;
    }
}