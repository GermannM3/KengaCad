using System;
using System.Windows;
using Microsoft.Win32;

namespace KengaCAD;

public partial class AiSettingsWindow : Window
{
    public AiCadSettings Result { get; private set; } = new();

    public AiSettingsWindow()
    {
        InitializeComponent();
        var s = AiCadSettings.Load();
        BaseUrlBox.Text = s.BaseUrl;
        ApiKeyBox.Text = s.ApiKey;
        ModelBox.Text = s.Model;
        OpenScadBox.Text = s.OpenScadPath;
        var scad = OpenScadRunner.FindExecutable(s.OpenScadPath);
        StatusText.Text = scad != null
            ? $"OpenSCAD: {scad}"
            : "OpenSCAD не найден — шаблоны вставятся как mesh; LLM-код сохранится в .scad.";
    }

    private void BrowseOpenScad_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "OpenSCAD (openscad.exe)|openscad.exe|All (*.*)|*.*",
            Title = "Укажите openscad.exe"
        };
        if (dlg.ShowDialog() == true)
            OpenScadBox.Text = dlg.FileName;
    }

    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        var s = Collect();
        StatusText.Text = "Проверка…";
        var (ok, msg) = await OpenAiCompatClient.TestConnectionAsync(s);
        StatusText.Text = msg;
        if (!ok)
            MessageBox.Show(msg, "AI CAD", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Result = Collect();
        Result.Save();
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private AiCadSettings Collect() => new()
    {
        BaseUrl = BaseUrlBox.Text?.Trim() ?? "",
        ApiKey = ApiKeyBox.Text?.Trim() ?? "",
        Model = ModelBox.Text?.Trim() ?? "",
        OpenScadPath = OpenScadBox.Text?.Trim() ?? "",
        Enabled = true
    };
}
