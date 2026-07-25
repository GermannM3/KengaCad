using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace KengaCAD;

public partial class AiCadWindow : Window
{
    public MeshData? ResultMesh { get; private set; }
    public string? ResultName { get; private set; }
    public string? ResultScadPath { get; private set; }

    public AiCadWindow()
    {
        InitializeComponent();
        foreach (var t in OpenScadTemplates.All)
            TemplateCombo.Items.Add(new ComboBoxItem { Content = t.NameRu, Tag = t.Id });
        if (TemplateCombo.Items.Count > 0)
            TemplateCombo.SelectedIndex = 0;
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var w = new AiSettingsWindow { Owner = this };
        w.ShowDialog();
    }

    private void InsertTemplate_Click(object sender, RoutedEventArgs e)
    {
        var id = (TemplateCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        var t = OpenScadTemplates.Find(id ?? "");
        if (t == null) return;
        ScadBox.Text = t.Scad;
        ResultMesh = t.MeshFallback();
        ResultName = t.NameRu;
        StatusText.Text = $"Шаблон «{t.NameRu}» готов · нажмите «В ячейку»";
    }

    private async void Generate_Click(object sender, RoutedEventArgs e)
    {
        var settings = AiCadSettings.Load();
        StatusText.Text = "Генерация…";
        var (ok, scad, err) = await OpenAiCompatClient.GenerateOpenScadAsync(settings, PromptBox.Text ?? "");
        if (!ok)
        {
            StatusText.Text = err;
            MessageBox.Show(err, "AI CAD", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ScadBox.Text = scad;
        StatusText.Text = "OpenSCAD получен · рендер / вставка…";

        var (rendOk, stl, rendErr) = await OpenScadRunner.RenderToStlAsync(scad, settings.OpenScadPath);
        if (rendOk && File.Exists(stl))
        {
            ResultScadPath = stl;
            // Mesh loaded by caller via StlLoader — store path hint
            ResultName = "AI_Part";
            StatusText.Text = "STL готов · «В ячейку» загрузит mesh";
            Tag = stl; // stash path
            return;
        }

        // Save .scad for user; no mesh without OpenSCAD
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "KengaCAD");
        Directory.CreateDirectory(dir);
        var scadPath = Path.Combine(dir, $"ai_part_{DateTime.Now:yyyyMMdd_HHmmss}.scad");
        await File.WriteAllTextAsync(scadPath, scad);
        ResultScadPath = scadPath;
        ResultMesh = null;
        StatusText.Text = rendErr + $"\nСохранено: {scadPath}";
        MessageBox.Show(StatusText.Text, "AI CAD", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Insert_Click(object sender, RoutedEventArgs e)
    {
        if (ResultMesh == null && Tag is not string)
        {
            // try template from current scad if matches known offline path — use selected template mesh
            if (ResultMesh == null && !string.IsNullOrWhiteSpace(ScadBox.Text))
            {
                MessageBox.Show(
                    "Нет mesh. Выберите шаблон или сгенерируйте с установленным OpenSCAD.",
                    "AI CAD", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }
        DialogResult = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
