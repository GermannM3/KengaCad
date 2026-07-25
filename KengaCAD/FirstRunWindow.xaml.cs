using System.Windows;
using System.Windows.Controls;

namespace KengaCAD;

public partial class FirstRunWindow : Window
{
    private int _step;
    public FirstRunData Result { get; } = new();

    public FirstRunWindow()
    {
        InitializeComponent();
        foreach (var r in RobotLibrary.Robots)
            RobotCombo.Items.Add(r.DisplayName);
        if (RobotCombo.Items.Count > 0) RobotCombo.SelectedIndex = 0;

        foreach (var p in RobotLinkPresets.All)
        {
            if (p.Brand is "Generic TCP" or "OPC UA (desktop)") continue;
            BrandCombo.Items.Add(p.Brand);
        }
        if (BrandCombo.Items.Count > 0) BrandCombo.SelectedIndex = 0;

        ShowStep(0);
    }

    private void ShowStep(int step)
    {
        _step = step;
        RobotCombo.Visibility = Visibility.Collapsed;
        ShopPanel.Visibility = Visibility.Collapsed;
        BackBtn.Visibility = step > 0 ? Visibility.Visible : Visibility.Collapsed;
        NextBtn.Content = step >= 3 ? "Начать работу" : "Далее";
        StepTitle.Text = $"Шаг {step + 1} из 4";

        switch (step)
        {
            case 0:
                StepHeading.Text = "Добро пожаловать в KengaCAD";
                StepBody.Text =
                    "Офлайн-программирование роботов для цеха: траектория, впрыск герметика, экспорт KRL/RAPID/TP и заливка на контроллер по FTP.\n\n" +
                    "Сейчас настроим робота и (по желанию) IP контроллера.";
                break;
            case 1:
                StepHeading.Text = "Модель робота";
                StepBody.Text = "Выберите робота ячейки. Модель появится в 3D-сцене справа. Параметры DH можно сменить позже на вкладке «Робот».";
                RobotCombo.Visibility = Visibility.Visible;
                break;
            case 2:
                StepHeading.Text = "Связь с контроллером";
                StepBody.Text = "Если ноутбук уже в сети с роботом — укажите IP. Иначе оставьте как есть и настройте позже в блоке «Цех» слева.";
                ShopPanel.Visibility = Visibility.Visible;
                break;
            default:
                StepHeading.Text = "Готово";
                StepBody.Text =
                    "1. Нарисуйте полилинию на 2D-поле (вкладка «Главная» → POLYLINE).\n" +
                    "2. Добавьте точки TCP и операции «Впрыск ВКЛ/ВЫКЛ».\n" +
                    "3. Блок «Цех» → Проверить → Экспорт+ → Залить FTP.\n\n" +
                    "Удачной настройки ячейки!";
                break;
        }
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_step > 0) ShowStep(_step - 1);
    }

    private void NextBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_step == 1)
            Result.RobotName = RobotCombo.SelectedItem?.ToString();
        if (_step == 2)
        {
            Result.ShopBrand = BrandCombo.SelectedItem?.ToString();
            Result.RobotHost = HostBox.Text?.Trim();
        }

        if (_step >= 3)
        {
            DialogResult = true;
            Close();
            return;
        }
        ShowStep(_step + 1);
    }
}
