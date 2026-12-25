namespace KengaCAD.Core;

/// <summary>
/// Параметры CAM-траектории по слоям 3D-модели (MeshSlicer + LayerCamToolpath).
/// Используются диалогом CAM и <see cref="LayerCamToolpath.Build"/>.
/// </summary>
public class CamLayerParams
{
    /// <summary>Шаг по Z между слоями, мм.</summary>
    public double StepZ { get; set; } = LayerCamToolpath.DefaultStepMm;

    /// <summary>Шаг точек по контуру, мм.</summary>
    public double ContourStep { get; set; } = LayerCamToolpath.DefaultStepMm;

    /// <summary>Безопасная высота над слоем, мм.</summary>
    public double SafeZ { get; set; } = LayerCamToolpath.DefaultSafeZMm;

    /// <summary>Радиус фрезы, мм (0 — без смещения контура).</summary>
    public double ToolRadius { get; set; } = 0;

    /// <summary>Направление обхода: true — попутное (climb), false — встречное (conventional).</summary>
    public bool ClimbCut { get; set; } = false;
}