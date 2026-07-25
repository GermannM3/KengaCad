using System;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace KengaCAD;

public partial class UsbExportWindow : Window
{
    private readonly string _brandKey;
    private readonly string _brandDisplay;
    private readonly Func<string, bool> _writeProgram;
    private string? _customFolder;

    public string? WrittenPath { get; private set; }

    public UsbExportWindow(string brandKey, string brandDisplay, Func<string, bool> writeProgram)
    {
        InitializeComponent();
        _brandKey = brandKey;
        _brandDisplay = brandDisplay;
        _writeProgram = writeProgram;
        var pack = UsbProgramPack.ForBrand(brandKey);
        BrandHint.Text = $"{brandDisplay} → папка {pack.SuggestedSubfolder}\\{pack.FileName}";
        RefreshDrives();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshDrives();

    private void RefreshDrives()
    {
        DriveCombo.Items.Clear();
        _customFolder = null;
        var drives = UsbProgramPack.ListCandidateRoots();
        foreach (var (root, label) in drives)
            DriveCombo.Items.Add(new ComboBoxItem { Content = label, Tag = root });

        // Предпочитаем USB
        for (int i = 0; i < DriveCombo.Items.Count; i++)
        {
            if (DriveCombo.Items[i] is ComboBoxItem cbi &&
                cbi.Content?.ToString()?.Contains("USB", StringComparison.Ordinal) == true)
            {
                DriveCombo.SelectedIndex = i;
                break;
            }
        }
        if (DriveCombo.SelectedIndex < 0 && DriveCombo.Items.Count > 0)
            DriveCombo.SelectedIndex = 0;

        StatusText.Text = drives.Count == 0
            ? "Съёмных дисков не видно. Вставьте флешку и нажмите «Обновить», либо «Другая папка…»."
            : "Выберите диск флешки и нажмите «Записать на флешку».";
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Папка флешки или каталог для программы" };
        if (dlg.ShowDialog() != true) return;
        _customFolder = dlg.FolderName;
        DriveCombo.Items.Clear();
        DriveCombo.Items.Add(new ComboBoxItem
        {
            Content = $"Папка: {_customFolder}",
            Tag = _customFolder,
            IsSelected = true
        });
        DriveCombo.SelectedIndex = 0;
        StatusText.Text = $"Выбрана папка: {_customFolder}";
    }

    private void Write_Click(object sender, RoutedEventArgs e)
    {
        string? root = _customFolder;
        if (root == null && DriveCombo.SelectedItem is ComboBoxItem cbi)
            root = cbi.Tag as string;

        if (string.IsNullOrWhiteSpace(root))
        {
            StatusText.Text = "Сначала выберите диск или папку.";
            return;
        }

        var (ok, msg, path) = UsbProgramPack.WritePack(root, _brandKey, _brandDisplay, _writeProgram);
        StatusText.Text = msg;
        if (!ok) return;

        WrittenPath = path;
        try
        {
            var dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                System.Diagnostics.Process.Start("explorer.exe", dir);
        }
        catch { /* ignore */ }

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
