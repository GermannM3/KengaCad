using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Раскладка клика по полу 3D-сцены. Тест дешёвый, но закрывает реальную жалобу:
/// «каждое касание перемещает робота, а не выставляет точки».
/// </summary>
public class SceneClickPolicyTests
{
    [Fact]
    public void PlainClickAddsWaypoint()
    {
        Assert.Equal(GroundClickAction.AddWaypoint, SceneClickPolicy.Resolve(1, ctrlDown: false));
    }

    [Fact]
    public void CtrlClickDragsRobotBase()
    {
        Assert.Equal(GroundClickAction.DragRobotBase, SceneClickPolicy.Resolve(1, ctrlDown: true));
    }

    [Fact]
    public void SecondClickOfDoubleClickIsIgnored()
    {
        // Первый клик серии уже поставил точку; второй не должен ставить вторую.
        Assert.Equal(GroundClickAction.Ignore, SceneClickPolicy.Resolve(2, ctrlDown: false));
        Assert.Equal(GroundClickAction.Ignore, SceneClickPolicy.Resolve(3, ctrlDown: false));
    }

    [Fact]
    public void CtrlDragWorksOnSecondClickToo()
    {
        // Перетаскивание базы не должно зависеть от того, попал ли оператор в серию кликов.
        Assert.Equal(GroundClickAction.DragRobotBase, SceneClickPolicy.Resolve(2, ctrlDown: true));
    }

    [Fact]
    public void PlainClickNeverMovesTheRobot()
    {
        // Главное утверждение: без Ctrl база робота не двигается ни при каком числе кликов.
        for (int clicks = 1; clicks <= 5; clicks++)
            Assert.NotEqual(GroundClickAction.DragRobotBase, SceneClickPolicy.Resolve(clicks, ctrlDown: false));
    }
}
