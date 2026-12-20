using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace KengaCAD;

/// <summary>
/// Калибровка инструмента по касаниям: оператор вводит точку иглы, фиксирует позы
/// (робот касается иглы при разных поворотах фланца) и получает смещение инструмента
/// в системе фланца. Расчёт — <see cref="ToolCalibration"/>, здесь только ввод/вывод.
/// </summary>
public partial class ToolCalibrationDialog : Window
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly Func<FlangePose?> _currentPose;
    private readonly List<FlangePose> _poses = new();
    private ToolCalibrationResult? _result;

    public string ToolName { get; private set; } = "TOOL_CAL";
    public double Dx { get; private set; }
    public double Dy { get; private set; }
    public double Dz { get; private set; }

    /// <param name="currentPose">Текущая поза фланца активного робота (или null, если недоступна).</param>
    public ToolCalibrationDialog(Func<FlangePose?> currentPose)
    {
        InitializeComponent();
        _currentPose = currentPose;
    }

    private bool TryReadNeedle(out (double X, double Y, double Z) needle)
    {
        needle = default;
        if (!double.TryParse(NeedleXBox.Text?.Replace(',', '.'), NumberStyles.Float, Inv, out var x) ||
            !double.TryParse(NeedleYBox.Text?.Replace(',', '.'), NumberStyles.Float, Inv, out var y) ||
            !double.TryParse(NeedleZBox.Text?.Replace(',', '.'), NumberStyles.Float, Inv, out var z))
        {
            ResultText.Text = "Координаты иглы заданы неверно.";
            ResultText.Foreground = System.Windows.Media.Brushes.OrangeRed;
            return false;
        }
        needle = (x, y, z);
        return true;
    }

    private void Capture_Click(object sender, RoutedEventArgs e)
    {
        var pose = _currentPose();
        if (pose == null)
        {
            ResultText.Text = "Текущая поза робота недоступна.";
            ResultText.Foreground = System.Windows.Media.Brushes.OrangeRed;
            return;
        }
        _poses.Add(pose.Value);
        RenderPoses();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _poses.Clear();
        RenderPoses();
    }

    private void RenderPoses()
    {
        PosesList.Items.Clear();
        for (int i = 0; i < _poses.Count; i++)
        {
            var p = _poses[i];
            PosesList.Items.Add($"P{i + 1}: X={p.Px:F2} Y={p.Py:F2} Z={p.Pz:F2} мм");
        }
    }

    private void Compute_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadNeedle(out var needle)) return;

        _result = ToolCalibration.CalibrateFromPoses(_poses, needle);
        if (!_result.Success)
        {
            ResultText.Text = _result.Message;
            ResultText.Foreground = System.Windows.Media.Brushes.OrangeRed;
            ApplyButton.IsEnabled = false;
            return;
        }

        Dx = _result.Dx;
        Dy = _result.Dy;
        Dz = _result.Dz;
        ResultText.Text =
            $"ΔX={Dx:F3}  ΔY={Dy:F3}  ΔZ={Dz:F3} мм\n" +
            $"Поз: {_result.PoseCount}, расхождение: {_result.ResidualMm:F3} мм, " +
            $"макс. отклонение: {_result.MaxErrorMm:F3} мм\n" +
            _result.Message;
        ResultText.Foreground = _result.ResidualMm < 0.05
            ? System.Windows.Media.Brushes.LightGreen
            : System.Windows.Media.Brushes.Khaki;
        ApplyButton.IsEnabled = true;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_result == null || !_result.Success) return;
        string name = ToolNameBox.Text?.Trim() ?? "";
        if (name.Length == 0)
        {
            ResultText.Text = "Укажите имя инструмента.";
            ResultText.Foreground = System.Windows.Media.Brushes.OrangeRed;
            return;
        }
        ToolName = name;
        DialogResult = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
