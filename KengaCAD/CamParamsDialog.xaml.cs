using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using KengaCAD.Core;

namespace KengaCAD;

/// <summary>
/// Диалог параметров CAM-траектории по слоям: выбор 3D-модели, шаг по Z,
/// шаг контура, безопасная высота, радиус фрезы. Возвращает <see cref="SelectedModel"/>
/// и <see cref="Params"/> после успешного OK.
/// </summary>
public partial class CamParamsDialog : Window
{
    /// <summary>Выбранная 3D-модель (после OK).</summary>
    public WorkcellObject? SelectedModel { get; private set; }

    /// <summary>Параметры CAM (после OK).</summary>
    public CamLayerParams Params { get; } = new();

    public CamParamsDialog(System.Collections.Generic.IReadOnlyList<WorkcellObject> models)
    {
        InitializeComponent();
        for (int i = 0; i < models.Count; i++)
        {
            var m = models[i];
            ModelBox.Items.Add(new ComboBoxItem
            {
                Content = string.IsNullOrWhiteSpace(m.Name) ? $"Модель {i + 1}" : m.Name,
                Tag = m
            });
        }
        if (ModelBox.Items.Count > 0) ModelBox.SelectedIndex = 0;
    }

    private static bool TryParse(TextBox box, out double value) =>
        double.TryParse(box.Text?.Replace(',', '.'), NumberStyles.Float,
            CultureInfo.InvariantCulture, out value);

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (ModelBox.SelectedItem is not ComboBoxItem item || item.Tag is not WorkcellObject model)
        {
            MessageBox.Show("Выберите 3D-модель.", "CAM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!TryParse(StepZBox, out var stepZ) || stepZ <= 0)
        {
            MessageBox.Show("Шаг по Z должен быть > 0 (мм).", "CAM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!TryParse(ContourStepBox, out var contourStep) || contourStep <= 0)
        {
            MessageBox.Show("Шаг контура должен быть > 0 (мм).", "CAM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!TryParse(SafeZBox, out var safeZ) || safeZ < 0)
        {
            MessageBox.Show("Безопасная высота должна быть >= 0 (мм).", "CAM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!TryParse(ToolRadiusBox, out var toolRadius) || toolRadius < 0)
        {
            MessageBox.Show("Радиус фрезы должен быть >= 0 (мм).", "CAM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SelectedModel = model;
        Params.StepZ = stepZ;
        Params.ContourStep = contourStep;
        Params.SafeZ = safeZ;
        Params.ToolRadius = toolRadius;
        Params.ClimbCut = ClimbCutCheck.IsChecked == true;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}