using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using KengaCAD;

namespace KengaCAD.Mobile;

public partial class MainPage : ContentPage
{
    private readonly double[] _joints = new double[RobotKinematics.NumJoints];
    private DhParams[] _dh = RobotKinematics.DefaultDh;
    private double[] _jMin = Enumerable.Repeat(-180.0, 6).ToArray();
    private double[] _jMax = Enumerable.Repeat(180.0, 6).ToArray();
    private readonly ObservableCollection<WaypointRow> _waypoints = new();
    private readonly List<ProgramOperation> _operations = new();
    private readonly Slider[] _sliders = null!;
    private readonly Label[] _jointLabels = null!;
    private bool _updating;
    private string? _lastExportPath;
    private string _exportBrand = "kuka";

    public MainPage()
    {
        InitializeComponent();
        _sliders = [J1, J2, J3, J4, J5, J6];
        _jointLabels = [J1Val, J2Val, J3Val, J4Val, J5Val, J6Val];
        WaypointsList.ItemsSource = _waypoints;
        Loaded += async (_, _) => await InitAsync();
    }

    private async Task InitAsync()
    {
        await MobileConfig.EnsureAsync();
        RobotPicker.ItemsSource = RobotLibrary.Robots.Select(r => r.DisplayName).ToList();
        if (RobotPicker.ItemsSource is IList<string> list && list.Count > 0)
            RobotPicker.SelectedIndex = 0;
        ExportBrandPicker.ItemsSource = new[] { "KUKA", "ABB", "Fanuc", "Yaskawa", "UR" };
        ExportBrandPicker.SelectedIndex = 0;
        StatusLabel.Text = "Добавьте точки или «Демо-путь» → «Поделиться программой»";
        UpdateTcp();
    }

    private void OnRobotChanged(object? sender, EventArgs e)
    {
        if (RobotPicker.SelectedIndex < 0) return;
        var name = RobotPicker.ItemsSource is IList<string> items ? items[RobotPicker.SelectedIndex] : "";
        var def = RobotLibrary.FindByDisplayName(name);
        if (def == null) return;
        _dh = def.DhParams.Length >= 6 ? def.DhParams : RobotKinematics.DefaultDh;
        _jMin = def.JointMin.ToArray();
        _jMax = def.JointMax.ToArray();
        _updating = true;
        for (int i = 0; i < 6; i++)
        {
            _sliders[i].Minimum = _jMin[i];
            _sliders[i].Maximum = _jMax[i];
            _sliders[i].Value = 0;
            _joints[i] = 0;
            _jointLabels[i].Text = "0";
        }
        _updating = false;
        UpdateTcp();
    }

    private void OnExportBrandChanged(object? sender, EventArgs e)
    {
        var b = ExportBrandPicker.SelectedItem?.ToString() ?? "KUKA";
        _exportBrand = b.ToLowerInvariant() switch
        {
            "abb" => "abb",
            "fanuc" => "fanuc",
            "yaskawa" => "yaskawa",
            "ur" => "ur",
            _ => "kuka"
        };
    }

    private void OnJointChanged(object? sender, ValueChangedEventArgs e)
    {
        if (_updating) return;
        for (int i = 0; i < 6; i++)
        {
            _joints[i] = _sliders[i].Value;
            _jointLabels[i].Text = $"{_joints[i]:F0}";
        }
        UpdateTcp();
    }

    private void UpdateTcp()
    {
        var fk = RobotKinematics.FkFull(_joints, _dh);
        TcpLabel.Text =
            $"TCP  X={fk.TcpPos.X.ToString("F1", CultureInfo.InvariantCulture)}  " +
            $"Y={fk.TcpPos.Y.ToString("F1", CultureInfo.InvariantCulture)}  " +
            $"Z={fk.TcpPos.Z.ToString("F1", CultureInfo.InvariantCulture)}";
    }

    private void OnZeroJoints(object? sender, EventArgs e)
    {
        _updating = true;
        for (int i = 0; i < 6; i++)
        {
            _joints[i] = 0;
            _sliders[i].Value = 0;
            _jointLabels[i].Text = "0";
        }
        _updating = false;
        UpdateTcp();
    }

    private void OnAddWaypoint(object? sender, EventArgs e)
    {
        var fk = RobotKinematics.FkFull(_joints, _dh);
        AddWaypoint(fk.TcpPos.X, fk.TcpPos.Y, fk.TcpPos.Z, fk.TcpRpyDeg.Rx, fk.TcpRpyDeg.Ry, fk.TcpRpyDeg.Rz);
        StatusLabel.Text = $"Добавлена P{_waypoints.Count:000}";
    }

    private void AddWaypoint(double x, double y, double z, double rx, double ry, double rz, double speed = 80)
    {
        int idx = _waypoints.Count + 1;
        _waypoints.Add(new WaypointRow
        {
            Index = idx,
            X = x, Y = y, Z = z,
            Rx = rx, Ry = ry, Rz = rz
        });
        _operations.Add(new ProgramOperation
        {
            Index = _operations.Count + 1,
            Type = "MoveL",
            WaypointIndex = idx,
            Speed = speed
        });
    }

    private void OnSprayOn(object? sender, EventArgs e) => AddIo(true);
    private void OnSprayOff(object? sender, EventArgs e) => AddIo(false);

    private void AddIo(bool on)
    {
        if (_waypoints.Count == 0)
        {
            StatusLabel.Text = "Сначала добавьте точку TCP";
            return;
        }
        _operations.Add(new ProgramOperation
        {
            Index = _operations.Count + 1,
            Type = "IO",
            WaypointIndex = _waypoints[^1].Index,
            IoChannel = "DO3",
            IoValue = on
        });
        StatusLabel.Text = on ? "Впрыск ВКЛ (DO3)" : "Впрыск ВЫКЛ (DO3)";
    }

    private void OnDemoPath(object? sender, EventArgs e)
    {
        _waypoints.Clear();
        _operations.Clear();
        AddWaypoint(100, 0, 200, 0, 0, 0, 80);
        AddWaypoint(100, 0, 50, 0, 0, 0, 60);
        AddIo(true);
        AddWaypoint(400, 0, 50, 0, 0, 0, 60);
        AddIo(false);
        AddWaypoint(400, 0, 200, 0, 0, 0, 80);
        StatusLabel.Text = "Демо: 4 точки + впрыск DO3. Жмите «Поделиться программой».";
    }

    private void OnClearWaypoints(object? sender, EventArgs e)
    {
        _waypoints.Clear();
        _operations.Clear();
        StatusLabel.Text = "Очищено";
    }

    private async void OnExportProgram(object? sender, EventArgs e) => await ExportAndShareAsync();

    private async Task ExportAndShareAsync()
    {
        if (_waypoints.Count == 0)
        {
            await DisplayAlert("Экспорт", "Нет точек. Добавьте TCP или нажмите «Демо-путь».", "OK");
            return;
        }

        var wps = _waypoints.Select(w => new ProgramWaypoint
        {
            Index = w.Index,
            X = w.X, Y = w.Y, Z = w.Z,
            Rx = w.Rx, Ry = w.Ry, Rz = w.Rz,
            Speed = 80
        }).ToList();
        var ops = _operations.Count > 0
            ? _operations
            : wps.Select(w => new ProgramOperation
            {
                Index = w.Index,
                Type = "MoveL",
                WaypointIndex = w.Index,
                Speed = 80
            }).ToList();

        var pack = UsbProgramPack.ForBrand(_exportBrand);
        var dir = Path.Combine(FileSystem.CacheDirectory, "usb_pack");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, pack.FileName);
        if (!ProgramExporter.Export(_exportBrand, wps, ops, path))
        {
            StatusLabel.Text = "Ошибка экспорта";
            return;
        }

        var brandDisplay = ExportBrandPicker.SelectedItem?.ToString() ?? "KUKA";
        var readmePath = Path.Combine(dir, "README_KengaCAD.txt");
        await File.WriteAllTextAsync(readmePath, UsbProgramPack.BuildReadme(brandDisplay, pack, pack.FileName), Encoding.UTF8);

        _lastExportPath = path;
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = $"KengaCAD → {pack.FileName}",
            File = new ShareFile(path)
        });
        StatusLabel.Text = $"{pack.FileName} · выберите Файлы/USB в меню Share\n{pack.PendantHintRu}";
    }

    private async void OnUploadFtp(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_lastExportPath) || !File.Exists(_lastExportPath))
        {
            await DisplayAlert("FTP", "Сначала «Поделиться программой» (файл создаётся при экспорте).", "OK");
            return;
        }

        var profiles = RobotLinkStore.Load(ConnectionPage.StorePath);
        var profile = profiles.FirstOrDefault(p => p.Protocol == RobotLinkProtocol.FtpUpload)
                      ?? profiles.FirstOrDefault();
        if (profile == null)
        {
            await DisplayAlert("FTP", "На вкладке «Связь» укажите IP и FTP-логин шкафа.", "OK");
            return;
        }

        if (profile.Protocol == RobotLinkProtocol.UrDashboard)
        {
            await DisplayAlert("UR", "Для UR используйте вкладку «Связь» → Dashboard.", "OK");
            return;
        }

        StatusLabel.Text = $"FTP → {profile.Host}…";
        var (ok, msg) = await FtpProgramUploader.UploadAsync(profile, _lastExportPath);
        StatusLabel.Text = msg;
        await DisplayAlert(ok ? "Загружено" : "Ошибка FTP", msg, "OK");
    }

    private sealed class WaypointRow
    {
        public int Index { get; set; }
        public double X, Y, Z, Rx, Ry, Rz;
        public string Display => $"P{Index:000}  X={X:F0} Y={Y:F0} Z={Z:F0}";
    }
}
