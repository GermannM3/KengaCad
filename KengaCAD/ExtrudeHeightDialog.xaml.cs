using System.Globalization;
using System.Windows;

namespace KengaCAD;

public partial class ExtrudeHeightDialog : Window
{
    public double HeightMm { get; private set; } = 40;

    public ExtrudeHeightDialog()
    {
        InitializeComponent();
        HeightBox.SelectAll();
        HeightBox.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(HeightBox.Text?.Replace(',', '.'), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var h) || h <= 0)
        {
            MessageBox.Show("Введите высоту > 0 (мм).", "EXTRUDE", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        HeightMm = h;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
