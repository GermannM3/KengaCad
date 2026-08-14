using System;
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
        // Эталон MVP — GP25
        var gp25 = RobotLibrary.FindById("yaskawa_gp25")?.DisplayName;
        if (gp25 != null && RobotCombo.Items.Contains(gp25))
            RobotCombo.SelectedItem = gp25;
        else if (RobotCombo.Items.Count > 0)
            RobotCombo.SelectedIndex = 0;

        foreach (var p in RobotLinkPresets.All)
        {
            if (p.Brand is "Generic TCP" or "OPC UA (desktop)") continue;
            BrandCombo.Items.Add(p.Brand);
        }
        // Цех: Yaskawa первым
        for (int i = 0; i < BrandCombo.Items.Count; i++)
        {
            if (string.Equals(BrandCombo.Items[i]?.ToString(), "Yaskawa", StringComparison.OrdinalIgnoreCase))
            {
                BrandCombo.SelectedIndex = i;
                break;
            }
        }
        if (BrandCombo.SelectedIndex < 0 && BrandCombo.Items.Count > 0)
            BrandCombo.SelectedIndex = 0;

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
                    "Цех: один понятный путь — робот в 3D, точки, флешка с программой (.jbi для Yaskawa).\n\n" +
                    "Сейчас выберем эталон (Motoman GP25) и при желании IP шкафа.";
                break;
            case 1:
                StepHeading.Text = "Робот (эталон GP25)";
                StepBody.Text =
                    "По умолчанию — Yaskawa Motoman GP25: кинематика с даташита, жёлтый Motoman в 3D.\n" +
                    "Другие модели роботисты добавят позже (DH + лимиты в robots.json).";
                RobotCombo.Visibility = Visibility.Visible;
                break;
            case 2:
                StepHeading.Text = "Контроллер";
                StepBody.Text =
                    "Бренд — Yaskawa (INFORM .jbi). IP нужен только для FTP; основной перенос — USB-флешка.";
                ShopPanel.Visibility = Visibility.Visible;
                break;
            default:
                StepHeading.Text = "Готово";
                StepBody.Text =
                    "1. 3D: Jog осями GP25 — смотрите TCP.\n" +
                    "2. При необходимости: Вид → Чертёж 2D → контур → EXTRUDE → 3D.\n" +
                    "3. Точки программы → Цех → На флешку → .jbi в терминал.\n\n" +
                    "Архитектура: docs/ARCHITECTURE.md";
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
