namespace KengaCAD;

/// <summary>Что делает клик левой кнопкой по полу 3D-сцены.</summary>
public enum GroundClickAction
{
    /// <summary>Поставить точку траектории в место клика — основное действие.</summary>
    AddWaypoint,

    /// <summary>Взять базу робота и тащить.</summary>
    DragRobotBase,

    /// <summary>Ничего: второй и последующие клики серии, точку уже поставили.</summary>
    Ignore
}

/// <summary>
/// Правило разбора клика по полу 3D-сцены.
///
/// Раньше любой одиночный клик левой кнопкой начинал тащить базу робота: оператор,
/// осматривая ячейку, двигал робота вместо того, чтобы поставить точку. Правило вынесено
/// из обработчика окна в отдельный тип, чтобы его можно было проверить тестом без WPF.
///
/// Раскладка:
///   ЛКМ        — точка траектории (как в RoboCAD teach);
///   Ctrl+ЛКМ   — перемещение базы робота;
///   второй клик — игнор, иначе двойной клик ставил бы две точки в одну секунду.
/// </summary>
public static class SceneClickPolicy
{
    public static GroundClickAction Resolve(int clickCount, bool ctrlDown)
    {
        if (ctrlDown) return GroundClickAction.DragRobotBase;
        return clickCount == 1 ? GroundClickAction.AddWaypoint : GroundClickAction.Ignore;
    }
}
