using System;
using KengaCAD.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using Microsoft.Win32;
using System.Collections.Generic;
using System.Linq;
using System.Collections.ObjectModel;
using System.Text.Json;

namespace KengaCAD
{
    public partial class MainWindow : Window
    {
        private SKBitmap? _bitmap;
        private SKCanvas? _canvas;
        private SKElement? _drawingCanvas;
        private SKElement DrawingCanvas => _drawingCanvas!;
        
        // Текущая команда
        private string _currentCommand = "";
        private bool _isDrawing = false;
        private Point2D _startPoint;
        private Point2D _currentPoint;

        /// <summary>
        /// Активная интерактивная команда ядра (LINE, CIRCLE, POLYLINE, MOVE, ...).
        /// Точки с холста уходят в неё, она же решает, когда работа закончена.
        /// </summary>
        private InteractiveCommand? _activeCommand;
        
        // Документ: сущности, блоки и путь файла живут в одном объекте ядра.
        // Коллекция одна на весь UI: _entities — просто её имя внутри окна.
        private readonly CadDocument _document = new(new EntityCollection());
        private readonly EntityCollection _entities;

        // Командная система: разбор строки и интерактивные команды живут в ядре,
        // окно только подсказывает слой/цвет и перерисовывает холст.
        private readonly CommandRegistry _commandRegistry;
        private readonly CommandProcessor _commandProcessor;
        private readonly CommandContext _commandContext;
        
        // Настройки
        private bool _orthoMode = false;
        private bool _snapEnabled = true;
        private bool _gridVisible = true;
        private string _currentLayer = "0";

        /// <summary>Идёт синхронизация комбобокса слоёв (защита от рекурсии).</summary>
        private bool _syncingLayers;
        private CadColor _currentColor = CadColor.FromRgb(255, 255, 255);
        private string _currentLinetype = "Continuous";
        
        // История команд вместо снимков всего списка.
        private readonly UndoRedoManager _history = new();

        // Симуляция траектории в 3D
        private DispatcherTimer? _simTimer;
        private List<TrajectoryPoint> _simTrajectory = new();
        private int _simIndex;
        private readonly List<ModelVisual3D> _trajectoryVisuals = new();

        // Зум и панорама 2D
        private double _zoomScale = 1.0;
        private double _panX, _panY;
        private bool _panning;
        private System.Windows.Point _panStart;

        private List<CadBlockDefinition> _blocks => _document.Blocks;
        private CadBlockDefinition? _pendingBlockInsert;
        private string? _currentDrawingPath;

        // 3D-навигация (орбита камеры)
        private bool _orbiting;
        private System.Windows.Point _orbitStart;
        private double _camYaw = -45, _camPitch = 30, _camDist = 900;
        private Point3D _camTarget = new(0, 0, 200);
        private bool _updatingJogUi;
        private bool _syncingRobotSelectors;
        private readonly Dictionary<string, (double X, double Y, double Z)> _toolFrames = new()
        {
            ["TOOL0"] = (0, 0, 0),
            ["GRIPPER_120"] = (0, 0, 120),
            ["WELD_TORCH_220"] = (30, 0, 220)
        };
        private readonly Dictionary<string, (double X, double Y, double Z)> _baseFrames = new()
        {
            ["BASE0"] = (0, 0, 0),
            ["STATION_A"] = (800, 0, 0),
            ["STATION_B"] = (1600, 300, 0)
        };
        private readonly ObservableCollection<ProgramWaypoint> _programWaypoints = new();
        private readonly ObservableCollection<ProgramOperation> _programOperations = new();
        private readonly Dictionary<string, (double[] Min, double[] Max)> _robotJointLimits = new();
        private double[] _jointMinLimits = Enumerable.Repeat(-180.0, RobotKinematics.NumJoints).ToArray();
        private double[] _jointMaxLimits = Enumerable.Repeat(180.0, RobotKinematics.NumJoints).ToArray();
        private int _selectedWaypointIndex = -1;
        private int _selectedOperationIndex = -1;
        private readonly List<ExecutionFrame> _execFrames = new();

        /// <summary>
        /// Состояние пульта. Копия правил YRC1000: без SERVO ON оси не двигаются,
        /// аварийный стоп гасит приводы и требует явного сброса.
        /// </summary>
        private readonly PendantState _pendant = new();

        /// <summary>
        /// Защита от рекурсии при синхронизации ключа режима: RefreshPendantUi выставляет
        /// SelectedIndex, тот порождает SelectionChanged, который снова зовёт RefreshPendantUi.
        /// </summary>
        private bool _syncingPendantMode;

        /// <summary>
        /// Окно достроено. SelectionChanged у ключа режима приходит ещё во время разбора XAML —
        /// когда StatusText и журнал ещё не созданы, и обработчик падал бы на NullReference.
        /// </summary>
        private bool _pendantUiReady;

        private int _execIndex;

        /// <summary>
        /// Часы симуляции: кадры показываются по прошедшему времени (ExecutionFrame.TimeMs),
        /// а не по одному за тик таймера, иначе скорость воспроизведения не соответствует
        /// заданным скоростям программы.
        /// </summary>
        /// <summary>Часы симуляции (ядро): время с учётом темпа воспроизведения.</summary>
        private readonly SimulationClock _simClock = new();
        /// <summary>Предыдущее показание часов для расчёта шага конвейера.</summary>
        private double _simClockLastMs;

        /// <summary>
        /// Темп воспроизведения (0.25×…4×). Накапливаем время инкрементом, а не
        /// «сейчас − старт»: темп можно менять на лету, и тогда время не прыгает.
        /// </summary>
        private double _simSpeedFactor = 1.0;

        private bool _draggingRobotBase;
        private (double X, double Y, double Z) _robotBaseCad = (0, 0, 0);
        private RobotDefinition? _currentRobotDef;
        private readonly List<WorkcellObject> _workcellObjects = new();
        private readonly ObservableCollection<IoSignal> _ioSignals = new();
        private bool _ikConverged = true;
        private readonly List<RobotInstance> _robotInstances = new();
        private int _activeRobotIndex;
        private const int MaxRobotsInCell = 4;
        private readonly OpcUaClient _opcUaClient = new();
        private DispatcherTimer? _opcPollTimer;
        private string? _lastExportPath;

        /// <summary>Виртуальный ПЛК: состояние входов/выходов/регистров для симуляции.</summary>
        private readonly VirtualPlc _plc = new();

        /// <summary>Конвейер с движущимися объектами (связан с WorkcellObject типа Conveyor).</summary>
        private Conveyor? _simConveyor;
        private readonly Dictionary<string, ModelVisual3D> _conveyorItemVisuals = new();

        /// <summary>Датчики производственной линии: срабатывают на объектах конвейера
        /// и пишут сигнал в виртуальный ПЛК (вход DI3).</summary>
        private readonly List<Sensor> _simSensors = new();
        private readonly Dictionary<Sensor, bool> _simSensorStates = new();

        /// <summary>2D: Y вниз (Skia). 3D: Z вверх, для робота инвертируем Y оси CAD.</summary>
        private static Point3D CadToScene3D(double cadX, double cadY, double z = 0)
            => new(cadX, -cadY, z);

        private static Point3D MapRobotFk(double x, double y, double z)
            => new(x, -y, z);
        public MainWindow()
        {
            _entities = _document.Entities;
            _commandRegistry = CommandProcessor.DefaultRegistry();
            _commandProcessor = new CommandProcessor(_commandRegistry);
            _commandContext = new CommandContext(_document, _history);
            _commandContext.HitTest = HitEntity;
            // Резолв блоков для рендера и hit-test (крест → реальные сущности)
            CadRenderer.BlockResolver = name => _document.Blocks.FirstOrDefault(b => b.Name == name);
            InitializeComponent();
            _drawingCanvas = new SKElement();
            _drawingCanvas.HorizontalAlignment = HorizontalAlignment.Stretch;
            _drawingCanvas.VerticalAlignment = VerticalAlignment.Stretch;
            _drawingCanvas.PaintSurface += DrawingCanvas_PaintSurface;
            _drawingCanvas.MouseDown += DrawingCanvas_MouseDown;
            _drawingCanvas.MouseMove += DrawingCanvas_MouseMove;
            _drawingCanvas.MouseUp += DrawingCanvas_MouseUp;
            _drawingCanvas.MouseWheel += DrawingCanvas_MouseWheel;
            DrawingCanvasHost.Children.Insert(0, _drawingCanvas);
            InitializeDrawing();
            InitializeComboBoxes();
            InitializeRobotPresets();
            BindCheckboxes();
            BuildGridFloor();
            FitViewToContent();
            InitializeJogPanel();
            _pendantUiReady = true;
            RefreshPendantUi();
            AppendOutput("KengaCAD запущен. Основной холст — 3D. Чертёж: Вид → Чертёж 2D, затем EXTRUDE → 3D.");
            Loaded += MainWindow_FirstRunLoaded;
            Loaded += (_, _) => ApplyWorkspaceMode("3D");
            Loaded += (_, _) => OfferRecovery();
            Closing += MainWindow_Closing;
        }

        // ===================== АВАРИЙНОЕ ВОССТАНОВЛЕНИЕ =====================

        /// <summary>
        /// После падения приложения в каталоге восстановления остаётся чертёж. Спрашиваем оператора:
        /// молча подменять его нельзя — оператор должен решить, что важнее.
        /// </summary>
        private void OfferRecovery()
        {
            if (!ProjectRecovery.HasRecovery("", "")) return;
            CadDocument? recovered = null;
            try
            {
                recovered = ProjectRecovery.TryRecover("", "");
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Восстановление недоступно: {ex.Message}";
                return;
            }
            if (recovered == null || recovered.Entities.Count == 0)
            {
                ProjectRecovery.ClearRecovery("", "");
                return;
            }

            var answer = MessageBox.Show(
                $"Найдено автосохранённое состояние: {recovered.Entities.Count} объектов.\nВосстановить?",
                "KengaCAD — восстановление", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
            {
                ProjectRecovery.ClearRecovery("", "");
                return;
            }

            _entities.Restore(recovered.Entities.ToList());
            _blocks.Clear();
            _blocks.AddRange(recovered.Blocks);
            _history.Clear();
            _currentDrawingPath = "";
            _document.IsDirty = true;
            DrawingCanvas.InvalidateVisual();
            SyncScene3D();
            ZoomExtents();
            StatusText.Text = $"Восстановлено объектов: {recovered.Entities.Count}";
            AppendOutput(StatusText.Text);
        }

        /// <summary>
        /// Автосохранение перед выходом: если процесс убьют, чертёж останется в каталоге восстановления.
        /// Пустой документ не сохраняем — иначе затрём предыдущее восстановление.
        /// </summary>
        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            try
            {
                if (_entities.Count > 0)
                    ProjectRecovery.AutoSave(_document);
            }
            catch (Exception ex)
            {
                // Отказ в автосохранении не должен мешать выходу.
                AppendOutput($"Автосохранение не выполнено: {ex.Message}");
            }
        }

        private void MainWindow_FirstRunLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= MainWindow_FirstRunLoaded;
            if (FirstRunSettings.ShouldShow())
            {
                var wiz = new FirstRunWindow { Owner = this };
                if (wiz.ShowDialog() == true)
                {
                    var data = wiz.Result;
                    if (!string.IsNullOrEmpty(data.RobotName))
                        LoadRobotPreset(data.RobotName);
                    if (!string.IsNullOrEmpty(data.ShopBrand))
                    {
                        for (int i = 0; i < ShopBrandCombo.Items.Count; i++)
                        {
                            if (ShopBrandCombo.Items[i] is ComboBoxItem cbi &&
                                string.Equals(cbi.Content?.ToString(), data.ShopBrand, StringComparison.OrdinalIgnoreCase))
                            {
                                ShopBrandCombo.SelectedIndex = i;
                                break;
                            }
                        }
                    }
                    if (!string.IsNullOrEmpty(data.RobotHost))
                        ShopHostTextBox.Text = data.RobotHost;
                    FirstRunSettings.MarkCompleted(data);
                }
            }

            // Всегда добиваем стол + демо-точки (first-run раньше пропускал ячейку)
            if (_currentRobotDef == null && string.IsNullOrEmpty(_currentRobotName))
                LoadDefaultRobotScene();
            else
                EnsureGp25DemoCell(loadRobotIfMissing: false);
        }

        private void LoadDefaultRobotScene()
        {
            EnsureGp25DemoCell(loadRobotIfMissing: true);
        }

        /// <summary>
        /// Эталон MVP: GP25 + стол + готовая траектория → «На флешку» за минуту.
        /// </summary>
        private void EnsureGp25DemoCell(bool loadRobotIfMissing)
        {
            if (loadRobotIfMissing || _currentRobotDef == null)
            {
                var demo = RobotLibrary.FindById("yaskawa_gp25")
                           ?? RobotLibrary.Robots.FirstOrDefault(r =>
                               r.Manufacturer.Contains("Yaskawa", StringComparison.OrdinalIgnoreCase))
                           ?? RobotLibrary.Robots.FirstOrDefault();
                if (demo != null)
                {
                    int idx = RobotPresetComboBox.Items.IndexOf(demo.DisplayName);
                    if (idx >= 0) RobotPresetComboBox.SelectedIndex = idx;
                    else LoadRobotPreset(demo.DisplayName);
                }
                else
                    LoadRobotPreset("Демо (6 осей)");
            }

            bool needObstacles = _workcellObjects.Count == 0;
            bool needProgram = _programWaypoints.Count == 0;
            if (needObstacles || needProgram)
            {
                var scene = WorkcellScene.CreateDefaultDemo("yaskawa_gp25");
                if (needObstacles)
                {
                    foreach (var o in scene.Obstacles)
                    {
                        var t = Enum.TryParse<WorkcellType>(o.Type, true, out var wt) ? wt : WorkcellType.Table;
                        _workcellObjects.Add(new WorkcellObject
                        {
                            Id = o.Id,
                            Name = o.Name,
                            Type = t,
                            X = o.X, Y = o.Y, Z = o.Z,
                            SizeX = o.SizeX, SizeY = o.SizeY, SizeZ = o.SizeZ,
                            Visible = o.Visible
                        });
                    }
                    RebuildWorkcell3D();
                }

                if (needProgram && scene.Program != null)
                {
                    _programWaypoints.Clear();
                    foreach (var w in scene.Program.Waypoints)
                        _programWaypoints.Add(w);
                    _programOperations.Clear();
                    foreach (var op in scene.Program.Operations)
                        _programOperations.Add(op);
                    _selectedWaypointIndex = _programWaypoints.Count > 0 ? 0 : -1;
                    RefreshWaypointsGrid();
                    RefreshOperationsGrid();
                    SyncProgramToDocument();
                    UpdateCycleTimeDisplay();
                    if (WaypointsGrid != null && _selectedWaypointIndex >= 0)
                        WaypointsGrid.SelectedIndex = _selectedWaypointIndex;
                }

                RefreshProjectTree();
            }

            SelectShopBrand("Yaskawa");
            AppendOutput("3D: эталон Motoman GP25 — стол + демо-точки. Jog / Добавить TCP · Цех → На флешку (.jbi).");
        }

        private void SelectShopBrand(string brand)
        {
            for (int i = 0; i < ShopBrandCombo.Items.Count; i++)
            {
                if (ShopBrandCombo.Items[i] is ComboBoxItem cbi &&
                    string.Equals(cbi.Content?.ToString(), brand, StringComparison.OrdinalIgnoreCase))
                {
                    ShopBrandCombo.SelectedIndex = i;
                    break;
                }
            }
        }

        private void InitializeJogPanel()
        {
            InitializeRobotJointLimits();
            ToolFrameComboBox.Items.Clear();
            foreach (var key in _toolFrames.Keys)
                ToolFrameComboBox.Items.Add(key);
            ToolFrameComboBox.SelectedIndex = 0;

            BaseFrameComboBox.Items.Clear();
            foreach (var key in _baseFrames.Keys)
                BaseFrameComboBox.Items.Add(key);
            BaseFrameComboBox.SelectedIndex = 0;

            WaypointsGrid.ItemsSource = _programWaypoints;
            OperationsGrid.ItemsSource = _programOperations;
            ApplyJointLimitsForCurrentRobot();
            SyncJointSlidersFromModel();
            UpdateJogTelemetry();
            if (OutputListBox.Items.Count == 0)
                AppendOutput("Готов к программированию робота.");
            ProgramRunModeComboBox.SelectedIndex = 0;
            InitializeIoSignals();
            InitializeRobotInstances();
            InitializeOpcPolling();
            RefreshProjectTree();
        }

        private void InitializeRobotInstances()
        {
            _robotInstances.Clear();
            var first = new RobotInstance { Name = "Робот 1", BaseCad = (0, 0, 0) };
            _robotInstances.Add(first);
            _activeRobotIndex = 0;
            RefreshRobotInstanceCombo();
        }

        private void RefreshRobotInstanceCombo()
        {
            _syncingRobotSelectors = true;
            JogRobotComboBox.Items.Clear();
            foreach (var r in _robotInstances)
                JogRobotComboBox.Items.Add(r.Name);
            JogRobotComboBox.SelectedIndex = Math.Clamp(_activeRobotIndex, 0, Math.Max(0, _robotInstances.Count - 1));
            _syncingRobotSelectors = false;
        }

        private RobotInstance ActiveRobotInstance => _robotInstances[Math.Clamp(_activeRobotIndex, 0, _robotInstances.Count - 1)];

        private void PushActiveRobotToInstance()
        {
            if (_robotInstances.Count == 0) return;
            var inst = ActiveRobotInstance;
            inst.JointAngles = _jointAngles.ToArray();
            inst.Dh = _currentDh;
            inst.Definition = _currentRobotDef;
            inst.BaseCad = _robotBaseCad;
            inst.JointMin = _jointMinLimits.ToArray();
            inst.JointMax = _jointMaxLimits.ToArray();
        }

        private void PullActiveRobotFromInstance()
        {
            if (_robotInstances.Count == 0) return;
            var inst = ActiveRobotInstance;
            _jointAngles = inst.JointAngles.ToArray();
            _currentDh = inst.Dh;
            _currentRobotDef = inst.Definition;
            _robotBaseCad = inst.BaseCad;
            _jointMinLimits = inst.JointMin.ToArray();
            _jointMaxLimits = inst.JointMax.ToArray();
            _currentRobotName = inst.Definition?.DisplayName ?? _currentRobotName;
        }

        private void SwitchActiveRobot(int index)
        {
            if (index < 0 || index >= _robotInstances.Count || index == _activeRobotIndex) return;
            PushActiveRobotToInstance();
            _activeRobotIndex = index;
            PullActiveRobotFromInstance();
            ApplyJointLimitsForCurrentRobot();
            SyncJointSlidersFromModel();
            UpdateJogTelemetry();
            BuildRobot3D();
            SyncScene3D();
        }

        private void AddRobotInstance()
        {
            if (_robotInstances.Count >= MaxRobotsInCell)
            {
                AppendOutput($"Ячейка: максимум {MaxRobotsInCell} робота.");
                return;
            }
            PushActiveRobotToInstance();
            var n = _robotInstances.Count + 1;
            var offset = (900.0 * (n - 1), 250.0 * ((n - 1) % 2), 0.0);
            var clone = ActiveRobotInstance.CloneAtOffset($"Робот {n}", offset);
            clone.JointAngles = new double[RobotKinematics.NumJoints];
            _robotInstances.Add(clone);
            _activeRobotIndex = _robotInstances.Count - 1;
            RefreshRobotInstanceCombo();
            PullActiveRobotFromInstance();
            ApplyJointLimitsForCurrentRobot();
            SyncJointSlidersFromModel();
            BuildRobot3D();
            SyncScene3D();
            AppendOutput($"Workcell: добавлен {clone.Name} @ X={clone.BaseCad.X:F0} Y={clone.BaseCad.Y:F0}");
        }

        private void InitializeOpcPolling()
        {
            _opcPollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _opcPollTimer.Tick += (_, _) => PollOpcSignals();
            _opcPollTimer.Start();
            OpcStatusText.Text = "OPC: offline";
        }

        private async void OpcConnect_Click(object sender, RoutedEventArgs e)
        {
            var endpoint = OpcEndpointTextBox.Text.Trim();
            OpcStatusText.Text = "OPC: подключение...";
            bool ok = await _opcUaClient.ConnectAsync(endpoint);
            OpcStatusText.Text = ok ? $"OPC: {endpoint}" : $"OPC: ошибка — {_opcUaClient.LastError}";
            AppendOutput(OpcStatusText.Text);
        }

        private async void OpcDisconnect_Click(object sender, RoutedEventArgs e)
        {
            await _opcUaClient.DisconnectAsync();
            OpcStatusText.Text = "OPC: offline";
            AppendOutput("OPC UA отключён.");
        }

        private void IoSignalsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.Row.Item is not IoSignal sig || !_opcUaClient.IsConnected) return;
            if (string.IsNullOrWhiteSpace(sig.OpcNodeId)) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (sig.Type is "DO" or "AO")
                    _opcUaClient.WriteBool(sig.OpcNodeId, sig.Value);
            }, DispatcherPriority.Background);
        }

        private void PollOpcSignals()
        {
            if (!_opcUaClient.IsConnected) return;
            bool changed = false;
            foreach (var sig in _ioSignals)
            {
                if (string.IsNullOrWhiteSpace(sig.OpcNodeId)) continue;
                var val = _opcUaClient.ReadBool(sig.OpcNodeId);
                if (val.HasValue && val.Value != sig.Value)
                {
                    sig.Value = val.Value;
                    changed = true;
                }
            }
            if (changed)
                IoSignalsGrid.Items.Refresh();
        }

        private void InitializeIoSignals()
        {
            _ioSignals.Clear();
            // Типичная автоячейка (сварка / герметик / захват) — номера DO сверяются на шкафу
            _ioSignals.Add(new IoSignal { Name = "DO1", Type = "DO", Description = "Захват: открыть", OpcNodeId = "ns=2;s=DO1" });
            _ioSignals.Add(new IoSignal { Name = "DO2", Type = "DO", Description = "Захват: закрыть", OpcNodeId = "ns=2;s=DO2" });
            _ioSignals.Add(new IoSignal { Name = "DO3", Type = "DO", Description = "Впрыск / пушка герметика", OpcNodeId = "ns=2;s=DO3" });
            _ioSignals.Add(new IoSignal { Name = "DO4", Type = "DO", Description = "Сварка / ток", OpcNodeId = "ns=2;s=DO4" });
            _ioSignals.Add(new IoSignal { Name = "DI1", Type = "DI", Description = "Деталь на месте", OpcNodeId = "ns=2;s=DI1" });
            _ioSignals.Add(new IoSignal { Name = "DI2", Type = "DI", Description = "Безопасность OK", OpcNodeId = "ns=2;s=DI2" });
            IoSignalsGrid.ItemsSource = _ioSignals;
        }

        private void InitializeRobotJointLimits()
        {
            _robotJointLimits.Clear();
            _robotJointLimits["default"] = (
                new[] { -180.0, -120.0, -170.0, -190.0, -120.0, -350.0 },
                new[] { 180.0, 120.0, 170.0, 190.0, 120.0, 350.0 });
            _robotJointLimits["KUKA"] = (
                new[] { -170.0, -190.0, -120.0, -185.0, -120.0, -350.0 },
                new[] { 170.0, 45.0, 156.0, 185.0, 120.0, 350.0 });
            _robotJointLimits["ABB"] = (
                new[] { -165.0, -110.0, -110.0, -160.0, -120.0, -400.0 },
                new[] { 165.0, 110.0, 70.0, 160.0, 120.0, 400.0 });
            _robotJointLimits["Fanuc"] = (
                new[] { -170.0, -100.0, -190.0, -190.0, -120.0, -360.0 },
                new[] { 170.0, 145.0, 190.0, 190.0, 120.0, 360.0 });
            _robotJointLimits["UR"] = (
                new[] { -360.0, -360.0, -360.0, -360.0, -360.0, -360.0 },
                new[] { 360.0, 360.0, 360.0, 360.0, 360.0, 360.0 });
        }

        private void ApplyJointLimitsForCurrentRobot()
        {
            if (_currentRobotDef != null)
            {
                _jointMinLimits = _currentRobotDef.JointMin.ToArray();
                _jointMaxLimits = _currentRobotDef.JointMax.ToArray();
            }
            else
            {
                (double[] Min, double[] Max) limits = _robotJointLimits["default"];
                foreach (var pair in _robotJointLimits)
                {
                    if (pair.Key == "default") continue;
                    if (_currentRobotName.Contains(pair.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        limits = pair.Value;
                        break;
                    }
                }
                _jointMinLimits = limits.Min.ToArray();
                _jointMaxLimits = limits.Max.ToArray();
            }

            for (int i = 0; i < RobotKinematics.NumJoints; i++)
            {
                var slider = GetJointSlider(i);
                if (slider == null) continue;
                slider.Minimum = _jointMinLimits[i];
                slider.Maximum = _jointMaxLimits[i];
                _jointAngles[i] = Math.Clamp(_jointAngles[i], slider.Minimum, slider.Maximum);
            }
        }

        private void RefreshWaypointsGrid()
        {
            for (int i = 0; i < _programWaypoints.Count; i++)
                _programWaypoints[i].Index = i + 1;
            WaypointsGrid.Items.Refresh();
            RefreshProjectTree();
        }

        private void RefreshOperationsGrid()
        {
            for (int i = 0; i < _programOperations.Count; i++)
                _programOperations[i].Index = i + 1;
            OperationsGrid.Items.Refresh();
            RefreshProjectTree();
        }

        private void RefreshProjectTree()
        {
            ProjectTreeList.Items.Clear();
            ProjectTreeList.Items.Add("AR1730");
            ProjectTreeList.Items.Add("  Home");
            ProjectTreeList.Items.Add($"  Robot: {_currentRobotName}");
            ProjectTreeList.Items.Add($"  Program");
            ProjectTreeList.Items.Add($"    Waypoints: {_programWaypoints.Count}");
            for (int i = 0; i < Math.Min(5, _programWaypoints.Count); i++)
                ProjectTreeList.Items.Add($"      P{_programWaypoints[i].Index:000}");
            if (_programWaypoints.Count > 5)
                ProjectTreeList.Items.Add("      ...");
            ProjectTreeList.Items.Add($"    Operations: {_programOperations.Count}");
            for (int i = 0; i < Math.Min(5, _programOperations.Count); i++)
                ProjectTreeList.Items.Add($"      O{_programOperations[i].Index:000} {_programOperations[i].Type}");
            if (_programOperations.Count > 5)
                ProjectTreeList.Items.Add("      ...");
            ProjectTreeList.Items.Add($"  Simulation");
            ProjectTreeList.Items.Add($"  Workcell ({_workcellObjects.Count})");
            foreach (var obj in _workcellObjects.Take(6))
                ProjectTreeList.Items.Add($"    {obj.Name} [{obj.Type}]");
            if (_workcellObjects.Count > 6)
                ProjectTreeList.Items.Add("    ...");
            UpdateCycleTimeDisplay();
        }

        private void UpdateCycleTimeDisplay()
        {
            if (_programWaypoints.Count == 0 || _programOperations.Count == 0)
            {
                CycleTimeText.Text = "—";
                return;
            }
            var fk = RobotKinematics.FkFull(_jointAngles, _currentDh);
            var start = ToWorldTcp(fk.TcpPos);
            double sec = CollisionDetector.EstimateCycleTimeSeconds(
                _programOperations, _programWaypoints, start);
            CycleTimeText.Text = $"{sec:F1} с";
        }

        private void AppendOutput(string text)
        {
            string line = $"[{DateTime.Now:HH:mm:ss}] {text}";
            OutputListBox.Items.Add(line);
            if (OutputListBox.Items.Count > 300)
                OutputListBox.Items.RemoveAt(0);
            OutputListBox.ScrollIntoView(line);
        }

        private double JogStepDeg
        {
            get
            {
                if (JogStepComboBox.SelectedItem is ComboBoxItem item &&
                    double.TryParse(item.Content?.ToString(), out double step))
                    return step;
                return 5.0;
            }
        }

        private double TcpStepMm
        {
            get
            {
                if (TcpStepComboBox.SelectedItem is ComboBoxItem item &&
                    double.TryParse(item.Content?.ToString(), out double step))
                    return step;
                return 5.0;
            }
        }

        private (double X, double Y, double Z) SelectedToolOffset
        {
            get
            {
                string key = ToolFrameComboBox.SelectedItem?.ToString() ?? "TOOL0";
                return _toolFrames.TryGetValue(key, out var pose) ? pose : (0, 0, 0);
            }
        }

        private (double X, double Y, double Z) SelectedBaseOffset
        {
            get
            {
                string key = BaseFrameComboBox.SelectedItem?.ToString() ?? "BASE0";
                return _baseFrames.TryGetValue(key, out var pose) ? pose : (0, 0, 0);
            }
        }

        private Slider? GetJointSlider(int index) => index switch
        {
            0 => Joint1Slider,
            1 => Joint2Slider,
            2 => Joint3Slider,
            3 => Joint4Slider,
            4 => Joint5Slider,
            5 => Joint6Slider,
            _ => null
        };

        private void SyncJointSlidersFromModel()
        {
            _updatingJogUi = true;
            for (int i = 0; i < RobotKinematics.NumJoints; i++)
            {
                var slider = GetJointSlider(i);
                if (slider == null) continue;
                slider.Value = _jointAngles[i];
            }
            _updatingJogUi = false;
        }

        private void UpdateJogTelemetry()
        {
            var fk = RobotKinematics.FkFull(_jointAngles, _currentDh);
            var world = ToWorldTcp(fk.TcpPos);
            double x = world.X;
            double y = world.Y;
            double z = world.Z;
            TcpXText.Text = $"X: {x:F2}";
            TcpYText.Text = $"Y: {y:F2}";
            TcpZText.Text = $"Z: {z:F2}";
            TcpRxText.Text = $"Rx: {fk.TcpRpyDeg.Rx:F2}";
            TcpRyText.Text = $"Ry: {fk.TcpRpyDeg.Ry:F2}";
            TcpRzText.Text = $"Rz: {fk.TcpRpyDeg.Rz:F2}";
            IkStatusText.Text = _ikConverged ? "OK" : "FAIL";
            IkStatusText.Foreground = _ikConverged
                ? new SolidColorBrush(Color.FromRgb(80, 200, 80))
                : new SolidColorBrush(Color.FromRgb(220, 80, 80));
        }

        private void JointSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updatingJogUi) return;
            if (!_pendant.JogAllowed)
            {
                // Привод выключен или кнопка мёртвой зоны не удерживается: оси не двигаются.
                // Слайдер уже сдвинут мышью — возвращаем его к фактическому углу, иначе
                // положение на экране разойдётся с положением робота.
                SyncJointSlidersFromModel();
                EnsureJogReady("JOG");
                return;
            }
            _jointAngles[0] = Joint1Slider.Value;
            _jointAngles[1] = Joint2Slider.Value;
            _jointAngles[2] = Joint3Slider.Value;
            _jointAngles[3] = Joint4Slider.Value;
            _jointAngles[4] = Joint5Slider.Value;
            _jointAngles[5] = Joint6Slider.Value;
            BuildRobot3D();
            SyncScene3D();
            UpdateJogTelemetry();
        }

        /// <summary>
        /// JOG одной оси на один шаг. Единая точка для кнопок ± и клавиатуры: привод обязан
        /// проверяться в одном месте, иначе один из путей обходит блокировку.
        /// </summary>
        private void NudgeAxis(int jointIndex, int direction)
        {
            if (jointIndex < 0 || jointIndex >= RobotKinematics.NumJoints) return;
            if (!EnsureJogReady("JOG")) return;

            var slider = GetJointSlider(jointIndex);
            if (slider == null) return;

            double delta = _pendant.ScaleJogStep(direction * JogStepDeg);
            slider.Value = Math.Clamp(slider.Value + delta, slider.Minimum, slider.Maximum);
            AppendOutput($"J{jointIndex + 1}: {slider.Value:F1} deg");
        }

        private void JogNudgeButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.Tag is not string tag || tag.Length < 3)
                return;
            int jointIndex = int.Parse(tag[1].ToString()) - 1;
            bool increment = tag.EndsWith("+", StringComparison.Ordinal);
            NudgeAxis(jointIndex, increment ? 1 : -1);
        }

        private void ZeroJointsButton_Click(object sender, RoutedEventArgs e)
        {
            ZeroJoints();
            AppendOutput("Jog: все оси установлены в 0.");
        }

        private void JogRobotComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingRobotSelectors || JogRobotComboBox.SelectedIndex < 0) return;
            SwitchActiveRobot(JogRobotComboBox.SelectedIndex);
        }

        private void FramesComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateJogTelemetry();
        }

        private void TcpJogButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.Tag is not string tag)
                return;
            double step = _pendant.ScaleJogStep(TcpStepMm);
            double dx = 0, dy = 0, dz = 0;
            if (tag == "X+") dx = step;
            else if (tag == "X-") dx = -step;
            else if (tag == "Y+") dy = step;
            else if (tag == "Y-") dy = -step;
            else if (tag == "Z+") dz = step;
            else if (tag == "Z-") dz = -step;
            else return;
            JogTcpBy(dx, dy, dz);
        }

        private void JogTcpBy(double dx, double dy, double dz)
        {
            if (!EnsureJogReady("TCP-JOG")) return;
            var fk = RobotKinematics.FkFull(_jointAngles, _currentDh);
            var baseOffset = SelectedBaseOffset;
            var toolOffset = SelectedToolOffset;
            var worldTarget = (
                fk.TcpPos.X + baseOffset.X + toolOffset.X + dx,
                fk.TcpPos.Y + baseOffset.Y + toolOffset.Y + dy,
                fk.TcpPos.Z + baseOffset.Z + toolOffset.Z + dz);
            var robotTarget = (
                worldTarget.Item1 - baseOffset.X - toolOffset.X,
                worldTarget.Item2 - baseOffset.Y - toolOffset.Y,
                worldTarget.Item3 - baseOffset.Z - toolOffset.Z);

            // CheckReach вместо голой IK: она различает «цель вне рабочего объёма», «IK не
            // сошлась» и «сустав вышел за лимит». Оператору нужно знать, что делать —
            // подвинуться ближе или переставить базу, — а «нет сходимости» не подсказывает ничего.
            var reach = RobotKinematics.CheckReach(
                robotTarget, _currentDh, _jointMinLimits, _jointMaxLimits,
                _currentRobotDef?.MaxReachMm ?? 0, _jointAngles);
            _ikConverged = reach.Reachable;
            if (!reach.Reachable || reach.JointsDeg == null)
            {
                StatusText.Text = $"TCP-Jog: {reach.Reason}";
                AppendOutput(StatusText.Text);
                return;
            }

            _jointAngles = reach.JointsDeg;
            BuildRobot3D();
            SyncScene3D();
            UpdateJogTelemetry();
            AppendOutput($"TCP-Jog -> X:{worldTarget.Item1:F1} Y:{worldTarget.Item2:F1} Z:{worldTarget.Item3:F1}");
        }

        private bool SolveIkPosition((double X, double Y, double Z) target, out double[] solvedAngles, double[]? seed = null)
        {
            bool ok = RobotKinematics.SolveIkPositionWithRetries(
                target, seed ?? _jointAngles, _currentDh, _jointMinLimits, _jointMaxLimits, out solvedAngles);
            _ikConverged = ok;
            return ok;
        }

        private bool SolveIkFull((double X, double Y, double Z) pos, (double Rx, double Ry, double Rz) rpy,
            out double[] solvedAngles, double[]? seed = null)
        {
            bool ok = RobotKinematics.SolveIkFull(
                pos, rpy, seed ?? _jointAngles, _currentDh, _jointMinLimits, _jointMaxLimits, out solvedAngles);
            _ikConverged = ok;
            return ok;
        }

        private void AddWaypointButton_Click(object sender, RoutedEventArgs e)
        {
            var fk = RobotKinematics.FkFull(_jointAngles, _currentDh);
            var world = ToWorldTcp(fk.TcpPos);
            AddWaypointFromPose(
                world.X,
                world.Y,
                world.Z,
                fk.TcpRpyDeg.Rx,
                fk.TcpRpyDeg.Ry,
                fk.TcpRpyDeg.Rz);
        }

        private void AddWaypointFromPose(double x, double y, double z, double rx, double ry, double rz)
        {
            var pt = TrajectoryPoint.FromXyz(x, y, z, rx, ry, rz);
            double speed = ParseOrDefault(DefaultWaypointSpeedTextBox.Text, 120);
            double accel = ParseOrDefault(DefaultWaypointAccelTextBox.Text, 300);
            _programWaypoints.Add(new ProgramWaypoint
            {
                Index = _programWaypoints.Count + 1,
                X = pt.X,
                Y = pt.Y,
                Z = pt.Z,
                Rx = pt.Rx,
                Ry = pt.Ry,
                Rz = pt.Rz,
                Speed = speed,
                Accel = accel
            });
            RefreshWaypointsGrid();
            _selectedWaypointIndex = _programWaypoints.Count - 1;
            WaypointsGrid.SelectedIndex = _selectedWaypointIndex;
            if (_programOperations.Count == 0)
                AddOperation(ReadTeachMoveType());
            NormalizeOperationWaypointRefs();
            SyncProgramToDocument();
            UpdateCycleTimeDisplay();
            AppendOutput($"Добавлена программная точка P{_programWaypoints.Count:000} ({ReadTeachMoveType()}).");
        }

        private void ClearWaypointsButton_Click(object sender, RoutedEventArgs e)
        {
            _programWaypoints.Clear();
            _selectedWaypointIndex = -1;
            RefreshWaypointsGrid();
            _programOperations.Clear();
            RefreshOperationsGrid();
            SyncProgramToDocument();
            AppendOutput("Программные точки очищены.");
        }

        private void RunWaypointProgramButton_Click(object sender, RoutedEventArgs e)
        {
            if (_programWaypoints.Count == 0)
            {
                StatusText.Text = "Нет программных точек для выполнения.";
                AppendOutput(StatusText.Text);
                return;
            }
            StartSimulation();
        }

        private void StepWaypointProgramButton_Click(object sender, RoutedEventArgs e)
        {
            if (_programWaypoints.Count == 0)
            {
                StatusText.Text = "Нет программных точек.";
                AppendOutput(StatusText.Text);
                return;
            }

            int next = _selectedWaypointIndex + 1;
            if (next >= _programWaypoints.Count) next = 0;
            _selectedWaypointIndex = next;
            WaypointsGrid.SelectedIndex = next;
            var wp = _programWaypoints[next];
            MoveRobotToWaypoint(wp);
            StatusText.Text = $"Шаг программы: P{wp.Index:000}";
            AppendOutput(StatusText.Text);
        }

        private void MoveWaypointUpButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedWaypointIndex <= 0 || _selectedWaypointIndex >= _programWaypoints.Count) return;
            int idx = _selectedWaypointIndex;
            (_programWaypoints[idx - 1], _programWaypoints[idx]) = (_programWaypoints[idx], _programWaypoints[idx - 1]);
            _selectedWaypointIndex--;
            RefreshWaypointsGrid();
            WaypointsGrid.SelectedIndex = _selectedWaypointIndex;
            AppendOutput($"Точка P{_selectedWaypointIndex + 1:000} перемещена вверх.");
        }

        private void MoveWaypointDownButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedWaypointIndex < 0 || _selectedWaypointIndex >= _programWaypoints.Count - 1) return;
            int idx = _selectedWaypointIndex;
            (_programWaypoints[idx + 1], _programWaypoints[idx]) = (_programWaypoints[idx], _programWaypoints[idx + 1]);
            _selectedWaypointIndex++;
            RefreshWaypointsGrid();
            WaypointsGrid.SelectedIndex = _selectedWaypointIndex;
            AppendOutput($"Точка P{_selectedWaypointIndex + 1:000} перемещена вниз.");
        }

        private void DeleteWaypointButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedWaypointIndex < 0 || _selectedWaypointIndex >= _programWaypoints.Count) return;
            int removed = _selectedWaypointIndex + 1;
            _programWaypoints.RemoveAt(_selectedWaypointIndex);
            if (_selectedWaypointIndex >= _programWaypoints.Count) _selectedWaypointIndex = _programWaypoints.Count - 1;
            RefreshWaypointsGrid();
            WaypointsGrid.SelectedIndex = _selectedWaypointIndex;
            NormalizeOperationWaypointRefs();
            AppendOutput($"Удалена точка P{removed:000}.");
        }

        private void SaveProgramButton_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Filter = "Kenga Program (*.kprog)|*.kprog|JSON (*.json)|*.json|All (*.*)|*.*",
                FileName = "robot_program.kprog"
            };
            if (dlg.ShowDialog() != true) return;
            var dto = new ProgramFileDto
            {
                Robot = _currentRobotName,
                Tool = ToolFrameComboBox.SelectedItem?.ToString() ?? "TOOL0",
                Base = BaseFrameComboBox.SelectedItem?.ToString() ?? "BASE0",
                Waypoints = _programWaypoints.ToList(),
                Operations = _programOperations.ToList()
            };
            var options = new JsonSerializerOptions { WriteIndented = true };
            System.IO.File.WriteAllText(dlg.FileName, JsonSerializer.Serialize(dto, options));
            AppendOutput($"Программа сохранена: {dlg.FileName}");
        }

        private void LoadProgramButton_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Kenga Program (*.kprog;*.json)|*.kprog;*.json|All (*.*)|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var json = System.IO.File.ReadAllText(dlg.FileName);
                var dto = JsonSerializer.Deserialize<ProgramFileDto>(json);
                if (dto == null) throw new InvalidOperationException("Пустой файл программы.");

                _programWaypoints.Clear();
                foreach (var wp in dto.Waypoints ?? new List<ProgramWaypoint>())
                    _programWaypoints.Add(wp);
                RefreshWaypointsGrid();
                _programOperations.Clear();
                foreach (var op in dto.Operations ?? new List<ProgramOperation>())
                    _programOperations.Add(op);
                RefreshOperationsGrid();
                NormalizeOperationWaypointRefs();
                SyncProgramToDocument();

                if (!string.IsNullOrWhiteSpace(dto.Robot))
                    LoadRobotPreset(dto.Robot);
                if (!string.IsNullOrWhiteSpace(dto.Tool) && _toolFrames.ContainsKey(dto.Tool))
                    ToolFrameComboBox.SelectedItem = dto.Tool;
                if (!string.IsNullOrWhiteSpace(dto.Base) && _baseFrames.ContainsKey(dto.Base))
                    BaseFrameComboBox.SelectedItem = dto.Base;

                _selectedWaypointIndex = _programWaypoints.Count > 0 ? 0 : -1;
                WaypointsGrid.SelectedIndex = _selectedWaypointIndex;
                _selectedOperationIndex = _programOperations.Count > 0 ? 0 : -1;
                OperationsGrid.SelectedIndex = _selectedOperationIndex;
                AppendOutput($"Программа загружена: {dlg.FileName} ({_programWaypoints.Count} точек).");
            }
            catch (Exception ex)
            {
                AppendOutput($"Ошибка загрузки программы: {ex.Message}");
            }
        }

        private void StopProgramButton_Click(object sender, RoutedEventArgs e)
        {
            StopSimulation();
            AppendOutput("Выполнение программы остановлено.");
        }

        private void WaypointsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selectedWaypointIndex = WaypointsGrid.SelectedIndex;
        }

        private void WaypointsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RefreshWaypointsGrid();
                SyncProgramToDocument();
                if (_selectedWaypointIndex >= 0 && _selectedWaypointIndex < _programWaypoints.Count)
                    AppendOutput($"Изменена точка P{_selectedWaypointIndex + 1:000}.");
            }), DispatcherPriority.Background);
        }

        private void OperationsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selectedOperationIndex = OperationsGrid.SelectedIndex;
        }

        private void OperationsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RefreshOperationsGrid();
                SyncProgramToDocument();
                if (_selectedOperationIndex >= 0 && _selectedOperationIndex < _programOperations.Count)
                    AppendOutput($"Изменена операция O{_selectedOperationIndex + 1:000}.");
            }), DispatcherPriority.Background);
        }

        private void AddMoveLOperationButton_Click(object sender, RoutedEventArgs e)
            => AddOperation("MoveL");
        private void AddMoveJOperationButton_Click(object sender, RoutedEventArgs e)
            => AddOperation("MoveJ");
        private void AddWaitOperationButton_Click(object sender, RoutedEventArgs e)
            => AddOperation("Wait");
        private void AddIoOperationButton_Click(object sender, RoutedEventArgs e)
            => AddOperation("IO");

        private void AddSprayOnButton_Click(object sender, RoutedEventArgs e)
            => AddIoNamed("DO3", true, "Впрыск ВКЛ");

        private void AddSprayOffButton_Click(object sender, RoutedEventArgs e)
            => AddIoNamed("DO3", false, "Впрыск ВЫКЛ");

        private void AddIoNamed(string channel, bool value, string label)
        {
            int wpIndex = _selectedWaypointIndex >= 0 ? _selectedWaypointIndex + 1 : Math.Max(1, _programWaypoints.Count);
            _programOperations.Add(new ProgramOperation
            {
                Index = _programOperations.Count + 1,
                Type = "IO",
                WaypointIndex = wpIndex,
                IoChannel = channel,
                IoValue = value,
                WaitMs = 0
            });
            RefreshOperationsGrid();
            _selectedOperationIndex = _programOperations.Count - 1;
            OperationsGrid.SelectedIndex = _selectedOperationIndex;
            SyncProgramToDocument();
            UpdateCycleTimeDisplay();
            AppendOutput($"{label} → {channel}={(value ? 1 : 0)} (попадает в экспорт на робота)");
        }

        private void AddOperation(string type)
        {
            int wpIndex = _selectedWaypointIndex >= 0 ? _selectedWaypointIndex + 1 : Math.Max(1, _programWaypoints.Count);
            _programOperations.Add(new ProgramOperation
            {
                Index = _programOperations.Count + 1,
                Type = type,
                WaypointIndex = wpIndex,
                Speed = ParseOrDefault(DefaultWaypointSpeedTextBox.Text, 120),
                Accel = ParseOrDefault(DefaultWaypointAccelTextBox.Text, 300),
                WaitMs = 500,
                IoChannel = "DO1",
                IoValue = true
            });
            RefreshOperationsGrid();
            _selectedOperationIndex = _programOperations.Count - 1;
            OperationsGrid.SelectedIndex = _selectedOperationIndex;
            SyncProgramToDocument();
            UpdateCycleTimeDisplay();
            AppendOutput($"Добавлена операция {type}.");
        }

        private void MoveOperationUpButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedOperationIndex <= 0 || _selectedOperationIndex >= _programOperations.Count) return;
            int idx = _selectedOperationIndex;
            (_programOperations[idx - 1], _programOperations[idx]) = (_programOperations[idx], _programOperations[idx - 1]);
            _selectedOperationIndex--;
            RefreshOperationsGrid();
            OperationsGrid.SelectedIndex = _selectedOperationIndex;
            SyncProgramToDocument();
        }

        private void MoveOperationDownButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedOperationIndex < 0 || _selectedOperationIndex >= _programOperations.Count - 1) return;
            int idx = _selectedOperationIndex;
            (_programOperations[idx + 1], _programOperations[idx]) = (_programOperations[idx], _programOperations[idx + 1]);
            _selectedOperationIndex++;
            RefreshOperationsGrid();
            OperationsGrid.SelectedIndex = _selectedOperationIndex;
            SyncProgramToDocument();
        }

        private void DeleteOperationButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedOperationIndex < 0 || _selectedOperationIndex >= _programOperations.Count) return;
            _programOperations.RemoveAt(_selectedOperationIndex);
            if (_selectedOperationIndex >= _programOperations.Count) _selectedOperationIndex = _programOperations.Count - 1;
            RefreshOperationsGrid();
            OperationsGrid.SelectedIndex = _selectedOperationIndex;
            AppendOutput("Команда отменена.");
        }

        private void NormalizeOperationWaypointRefs()
        {
            int maxWp = _programWaypoints.Count;
            foreach (var op in _programOperations)
            {
                if (maxWp <= 0) op.WaypointIndex = 0;
                else if (op.WaypointIndex < 1) op.WaypointIndex = 1;
                else if (op.WaypointIndex > maxWp) op.WaypointIndex = maxWp;
            }
            RefreshOperationsGrid();
        }

        private double ParseOrDefault(string? text, double fallback)
            => double.TryParse(text, out double v) ? v : fallback;

        private void BindCheckboxes()
        {
            GridCheckBox.Checked += (_, __) => { _gridVisible = true; DrawingCanvas?.InvalidateVisual(); };
            GridCheckBox.Unchecked += (_, __) => { _gridVisible = false; DrawingCanvas?.InvalidateVisual(); };
            OrthoCheckBox.Checked += (_, __) => {
                _orthoMode = true;
                OrthoStatus.Text = "ВКЛ";
                OrthoStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"));
            };
            OrthoCheckBox.Unchecked += (_, __) => {
                _orthoMode = false;
                OrthoStatus.Text = "ВЫКЛ";
                OrthoStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F44336"));
            };
            SnapCheckBox.Checked += (_, __) => {
                _snapEnabled = true;
                SnapStatus.Text = "ВКЛ";
                SnapStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"));
            };
            SnapCheckBox.Unchecked += (_, __) => {
                _snapEnabled = false;
                SnapStatus.Text = "ВЫКЛ";
                SnapStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F44336"));
            };
        }

        private void ExportGCode_Click(object sender, RoutedEventArgs e) => ExportGCode_Executed(sender, e);
        private void ExportKRL_Click(object sender, RoutedEventArgs e) => ExportKRL_Executed(sender, e);
        private void ExportRAPID_Click(object sender, RoutedEventArgs e) => ExportRAPID_Executed(sender, e);
        private void ExportTP_Click(object sender, RoutedEventArgs e) => ExportTP_Executed(sender, e);
        private void ExportYaskawa_Click(object sender, RoutedEventArgs e) => ExportYaskawa_Executed(sender, e);
        private void ExportUR_Click(object sender, RoutedEventArgs e) => ExportUR_Executed(sender, e);

        private void RibbonCommand_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as System.Windows.Controls.Button)?.Tag is not string tag) return;
            var cmd = tag.ToUpperInvariant();
            if (cmd == "ZOOMEXTENTS") { ZoomExtents(); return; }
            if (cmd == "ZOOMIN") { ZoomIn(); return; }
            if (cmd == "ZOOMOUT") { ZoomOut(); return; }
            if (cmd == "SIMULATE") { StartSimulation(); return; }
            if (cmd == "SIMPAUSE") { PauseSimulation(); return; }
            if (cmd == "SIMSTOP") { StopSimulation(); return; }
            if (cmd == "SIMRESET") { ResetSimulation(); return; }
            if (cmd == "LOADROBOT") { LoadSelectedRobotPreset(); return; }
            if (cmd == "LOADDEMOROBOT") { LoadDemoRobotAndSimulate(); return; }
            if (cmd == "ZEROJOINTS") { ZeroJoints(); return; }
            if (cmd == "TRAJFROMPOLYLINE") { TrajFromPolyline(); return; }
            if (cmd == "TRAJSPLINE") { BuildTrajectoryFromDrawing("SPLINE"); return; }
            if (cmd == "TRAJSMOOTH") { BuildTrajectoryFromDrawing("SMOOTH"); return; }
            if (cmd == "TRAJSPIRAL") { BuildTrajectoryFromDrawing("SPIRAL"); return; }
            if (cmd == "LAYERNEW") { LayerNew(); return; }
            if (cmd == "LAYERVISIBLE") { LayerToggleVisible(); return; }
            if (cmd == "LAYERFREEZE") { LayerToggleFrozen(); return; }
            if (cmd == "LAYERLOCK") { LayerToggleLocked(); return; }
            if (cmd == "VIEWTOP") { ViewTop_Click(sender, e); return; }
            if (cmd == "VIEWFRONT") { ViewFront_Click(sender, e); return; }
            if (cmd == "VIEWLEFT") { ViewLeft_Click(sender, e); return; }
            if (cmd == "VIEW3D") { ViewIso_Click(sender, e); return; }
            if (cmd == "WS_2D") { ApplyWorkspaceMode("2D"); return; }
            if (cmd == "WS_3D") { ApplyWorkspaceMode("3D"); return; }
            if (cmd == "WS_SPLIT") { ApplyWorkspaceMode("SPLIT"); return; }
            if (cmd == "EXTRUDE") { ExtrudeSelectedProfile(); return; }
            if (cmd == "AI_SETTINGS") { ShowAiSettings(); return; }
            if (cmd == "AI_GENERATE" || cmd == "AI_TEMPLATES") { ShowAiCad(); return; }
            if (cmd == "IMPORTSTEP") { ImportFile("STEP", "STEP (*.stp;*.step)|*.stp;*.step"); return; }
            if (cmd == "IMPORTIGES") { ImportFile("IGES", "IGES (*.igs;*.iges)|*.igs;*.iges"); return; }
            if (cmd == "IMPORTSTL") { ImportFile("STL", "STL (*.stl)|*.stl"); return; }
            if (cmd == "IMPORTOBJ") { ImportFile("OBJ", "OBJ (*.obj)|*.obj"); return; }
            if (cmd == "IMPORTGLTF") { ImportFile("glTF", "glTF (*.gltf;*.glb)|*.gltf;*.glb"); return; }
            if (cmd == "CHECKCOLLISION") { RunCollisionCheck(); return; }
            if (cmd == "VALIDATE") { RunProgramValidation(); return; }
            if (cmd == "REPLAN") { RunReplanCollisions(); return; }
            if (cmd == "CADSTATUS") { ShowCadDepsStatus(); return; }
            if (cmd == "SAVECELL") { SaveWorkcellScene(); return; }
            if (cmd == "LOADCELL") { LoadWorkcellScene(); return; }
            if (cmd == "CYCLETIME") { ShowCycleTime(); return; }
            if (cmd == "SELFCOLLISION") { RunSelfCollisionCheck(); return; }
            if (cmd == "ADDTABLE") { AddWorkcellObject(WorkcellType.Table); return; }
            if (cmd == "ADDFIXTURE") { AddWorkcellObject(WorkcellType.Fixture); return; }
            if (cmd == "ADDFENCE") { AddWorkcellObject(WorkcellType.Fence); return; }
            if (cmd == "ADDCONVEYOR") { AddWorkcellObject(WorkcellType.Conveyor); return; }
            if (cmd == "ADDPED") { AddLibraryWorkcell("pedestal"); return; }
            if (cmd == "ADDTOOLSTAND") { AddLibraryWorkcell("toolstand"); return; }
            if (cmd == "ADDROBOT") { AddRobotInstance(); return; }
            if (cmd == "CLEARWORKCELL") { ClearWorkcell(); return; }
            if (cmd == "EXPORTPDF") { ExportPdfDrawing(); return; }
            if (cmd == "EXPORTCSV") { ExportTrajectoryCsv(); return; }
            if (cmd == "IMPORTCSV") { ImportTrajectoryCsv(); return; }
            if (cmd == "IMPORTPRG") { ImportControllerProgram(); return; }
            if (cmd == "CALIBTCP") { CalibrateTool(); return; }
            if (cmd == "INSERTBLOCK") { BeginInsertBlock(); return; }
            if (cmd == "TEXT" || cmd == "MTEXT" || cmd == "DIMLINEAR" || cmd == "DIMRADIUS" || cmd == "DIMDIAMETER" || cmd == "DIMANGULAR") { SetCurrentCommand(cmd); return; }
            if (cmd == "ROTATE" || cmd == "SCALE" || cmd == "MIRROR" || cmd == "TRIM" || cmd == "EXTEND" || cmd == "FILLET" || cmd == "OFFSET" || cmd == "CHAMFER" || cmd == "STRETCH" || cmd == "ARRAY" || cmd == "PEDIT") { SetCurrentCommand(cmd); return; }
            if (cmd == "CONSTRAINT_HORIZONTAL") { AddConstraintToSelected(ConstraintType.Horizontal); return; }
            if (cmd == "CONSTRAINT_VERTICAL") { AddConstraintToSelected(ConstraintType.Vertical); return; }
            if (cmd == "CONSTRAINT_PARALLEL") { AddConstraintToTwoSelected(ConstraintType.Parallel); return; }
            if (cmd == "CONSTRAINT_PERPENDICULAR") { AddConstraintToTwoSelected(ConstraintType.Perpendicular); return; }
            if (cmd == "CONSTRAINT_EQUAL") { AddConstraintToTwoSelected(ConstraintType.Equal); return; }
            if (cmd == "SOLVE_CONSTRAINTS") { SolveConstraints(); return; }
            if (cmd == "SHOWPLC") { ShowPlcState(); return; }
            if (cmd == "CAMLAYERS") { RunCamDialog(); return; }
            SetCurrentCommand(cmd);
        }

        private void ImportFile(string format, string filter)
        {
            var dlg = new OpenFileDialog { Filter = filter };
            if (dlg.ShowDialog() != true) return;
            try
            {
                string path = dlg.FileName;
                string fname = System.IO.Path.GetFileName(path);
                MeshGeometry3D? mesh = null;
                ModelVisual3D? visual = null;

                if (format == "STL")
                {
                    var stl = StlLoader.Load(path);
                    mesh = stl.Mesh;
                    visual = StlLoader.CreateModelVisual(stl);
                }
                else if (format == "OBJ")
                {
                    var obj = ObjLoader.Load(path);
                    mesh = obj.Mesh;
                    visual = ObjLoader.CreateModelVisual(obj);
                }
                else if (format == "GLTF")
                {
                    var (gMesh, name) = GltfLoader.Load(path);
                    mesh = gMesh;
                    visual = GltfLoader.CreateModelVisual(gMesh);
                    fname = name + System.IO.Path.GetExtension(path);
                }
                else if (format == "STEP" || format == "IGES")
                {
                    var stlPath = ExternalCadConverter.TryConvertStepToStl(path);
                    if (stlPath != null && System.IO.File.Exists(stlPath))
                    {
                        var stl = StlLoader.Load(stlPath);
                        mesh = stl.Mesh;
                        visual = StlLoader.CreateModelVisual(stl);
                        StatusText.Text = $"Импорт {format}: конвертирован через FreeCAD → STL";
                    }
                    else
                    {
                        StatusText.Text = $"Импорт {format}: {CadImportHints.StepHint}";
                        AppendOutput(StatusText.Text);
                        return;
                    }
                }

                if (visual != null && mesh != null)
                {
                    var wc = new WorkcellObject
                    {
                        Name = fname,
                        Type = WorkcellType.ImportedMesh,
                        X = _robotBaseCad.X + 400,
                        Y = _robotBaseCad.Y,
                        Z = 0,
                        Color = Color.FromRgb(120, 130, 150)
                    };
                    MeshGeometryHelper.ApplyBoundsToWorkcell(wc, mesh, _robotBaseCad.X + 400, _robotBaseCad.Y, 0);
                    wc.CollisionMesh = mesh;
                    _workcellObjects.Add(wc);
                    WorkcellModel3D.Children.Add(visual);
                    var b = MeshGeometryHelper.ComputeBounds(mesh);
                    visual.Transform = new TranslateTransform3D(
                        wc.X - (b.MinX + b.MaxX) * 0.5,
                        -(wc.Y + (b.MinY + b.MaxY) * 0.5),
                        wc.Z - b.MinZ);
                    SyncScene3D();
                    RefreshProjectTree();
                    StatusText.Text = $"Импорт {format}: {fname} ({GetMeshTriCount(visual)} треуг., mesh-коллизия)";
                    AppendOutput(StatusText.Text);
                }
                else
                    StatusText.Text = $"Импорт {format}: {fname} — формат не поддерживается";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Ошибка импорта {format}: {ex.Message}";
                AppendOutput(StatusText.Text);
            }
        }

        private static int GetMeshTriCount(ModelVisual3D vis)
        {
            int count = 0;
            foreach (var child in vis.Children)
                if (child is ModelVisual3D mv && mv.Content is GeometryModel3D gm && gm.Geometry is MeshGeometry3D m)
                    count += m.TriangleIndices.Count / 3;
            if (vis.Content is GeometryModel3D g && g.Geometry is MeshGeometry3D mesh)
                count += mesh.TriangleIndices.Count / 3;
            return count;
        }

        private void ExportPdfDrawing()
        {
            var dlg = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = "drawing.pdf" };
            if (dlg.ShowDialog() != true) return;

            // Лист с рамкой и штампом, если он задан; иначе — простой экспорт.
            var sheet = _document.Sheets.FirstOrDefault();
            if (sheet != null)
            {
                if (PdfExporter.ExportSheet(_entities, sheet, dlg.FileName))
                {
                    StatusText.Text = "PDF (лист): " + dlg.FileName;
                    AppendOutput(StatusText.Text);
                    return;
                }
            }
            if (PdfExporter.ExportDrawing(_entities, dlg.FileName))
            {
                StatusText.Text = "PDF экспортирован: " + dlg.FileName;
                AppendOutput(StatusText.Text);
            }
        }

        private void ExportTrajectoryCsv()
        {
            var pts = GetActiveTrajectory();
            if (pts.Count == 0) { StatusText.Text = "Нет траектории для экспорта CSV."; return; }
            var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "trajectory.csv" };
            if (dlg.ShowDialog() != true) return;
            TrajectoryIO.ExportCsv(pts, dlg.FileName);
            StatusText.Text = "CSV экспорт: " + dlg.FileName;
            AppendOutput(StatusText.Text);
        }

        private void ImportTrajectoryCsv()
        {
            var dlg = new OpenFileDialog { Filter = "CSV (*.csv)|*.csv|All (*.*)|*.*" };
            if (dlg.ShowDialog() != true) return;
            var wps = TrajectoryIO.ImportCsv(dlg.FileName);
            if (wps.Count == 0) { StatusText.Text = "CSV: точки не найдены."; return; }
            _programWaypoints.Clear();
            foreach (var wp in wps) _programWaypoints.Add(wp);
            RefreshWaypointsGrid();
            SyncProgramToDocument();
            _selectedWaypointIndex = 0;
            WaypointsGrid.SelectedIndex = 0;
            StatusText.Text = $"CSV импорт: {wps.Count} точек программы";
            AppendOutput(StatusText.Text);
        }

        /// <summary>
        /// <summary>
        /// Импорт программы контроллера в список точек программы (обратный ход OLP):
        /// Yaskawa .jbi, KUKA .krl/.src, ABB .mod, Fanuc .ls, UR .urp. Бренд
        /// определяется по расширению. Точки заменяют текущий список, чтобы можно
        /// было редактировать или пересохранить траекторию как в RoboCAD.
        /// </summary>
        private void ImportControllerProgram()
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Программа контроллера (*.jbi;*.krl;*.src;*.mod;*.ls;*.urp)|*.jbi;*.krl;*.src;*.mod;*.ls;*.urp|All (*.*)|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            if (!ControllerProgramImporter.TryParse(dlg.FileName, out var program) || program == null)
            {
                // .jbi старого формата (//POS + //INST с MOVJ/MOVL) разбирает InformImporter.
                if (!ControllerProgramImporter.TryParseInform(dlg.FileName, out program) || program == null)
                {
                    StatusText.Text = "Импорт программы: точки не найдены.";
                    AppendOutput(StatusText.Text);
                    return;
                }
            }
            ApplyImportedProgram(program);
        }

        /// <summary>Загрузить разобранный контроллером в список точек и операций ячейки.</summary>
        private void ApplyImportedProgram(ControllerProgram program)
        {
            _programWaypoints.Clear();
            foreach (var wp in program.Waypoints) _programWaypoints.Add(wp);
            _programOperations.Clear();
            foreach (var op in program.Operations) _programOperations.Add(op);
            RefreshWaypointsGrid();
            RefreshOperationsGrid();
            SyncProgramToDocument();
            _selectedWaypointIndex = 0;
            WaypointsGrid.SelectedIndex = 0;
            StatusText.Text = $"Импорт {program.Brand.ToUpperInvariant()}: {program.Waypoints.Count} точек, {program.Operations.Count} операций";
            AppendOutput(StatusText.Text);
        }

        /// <summary>Калибровка инструмента по касаниям иглы (4-точечный метод).</summary>
        private void CalibrateTool()
        {
            var dh = _currentDh;
            var dlg = new ToolCalibrationDialog(() => ToolCalibration.PoseFromJoints(_jointAngles, dh))
            {
                Owner = this
            };
            if (dlg.ShowDialog() != true) return;
            ApplyToolCalibration(dlg.ToolName, dlg.Dx, dlg.Dy, dlg.Dz);
        }

        /// <summary>Записать (или создать) систему инструмента и выбрать её.</summary>
        private void ApplyToolCalibration(string name, double dx, double dy, double dz)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            _toolFrames[name] = (dx, dy, dz);

            ToolFrameComboBox.Items.Clear();
            foreach (var key in _toolFrames.Keys) ToolFrameComboBox.Items.Add(key);
            ToolFrameComboBox.SelectedItem = name;

            StatusText.Text = $"Инструмент {name}: ΔX={dx:F2} ΔY={dy:F2} ΔZ={dz:F2} мм";
            AppendOutput(StatusText.Text);
        }

        private void CreateBlock()
        {
            var selected = _entities.Where(e => e.IsSelected).ToList();
            if (selected.Count == 0) { StatusText.Text = "Выделите объекты для блока (хотя бы один)."; return; }
            var name = InputDialog.Prompt("Создать блок", "Имя блока:", $"Block_{_blocks.Count + 1}");
            if (string.IsNullOrWhiteSpace(name)) return;
            float minX = float.MaxValue, minY = float.MaxValue;
            foreach (var e in selected) { var b = e.GetBounds(); minX = (float)Math.Min(minX, b.MinX); minY = (float)Math.Min(minY, b.MinY); }
            var block = new CadBlockDefinition
            {
                Name = name.Trim(),
                BasePoint = new Point2D(minX, minY),
                Entities = selected.Select(e => e.Clone()).ToList()
            };
            _blocks.Add(block);
            StatusText.Text = $"Блок «{block.Name}» создан ({selected.Count} объектов).";
            AppendOutput(StatusText.Text);
        }

        private void BeginInsertBlock()
        {
            if (_blocks.Count == 0) { StatusText.Text = "Нет сохранённых блоков. Сначала создайте блок."; return; }
            _pendingBlockInsert = _blocks[^1];
            SetCurrentCommand("INSERTBLOCK");
            StatusText.Text = $"INSERTBLOCK: укажите точку вставки блока «{_pendingBlockInsert.Name}»";
        }

        private void BuildTrajectoryFromDrawing(string mode)
        {
            var control = TrajectoryBuilder.CollectPolylinePoints(_entities);
            if (control.Count < 2)
            {
                StatusText.Text = "Постройте полилинию или дугу для траектории.";
                AppendOutput(StatusText.Text);
                return;
            }
            Point2D? center = mode == "SPIRAL"
                ? new Point2D(control.Average(p => p.X), control.Average(p => p.Y))
                : null;
            var poly = TrajectoryBuilder.BuildTrajectoryPolyline(_entities, mode, center);
            if (poly == null)
            {
                StatusText.Text = "Не найдена замкнутая полилиния.";
                return;
            }
            _history.Execute(new AddEntityCommand(_document, poly, "Траектория"));
            DrawingCanvas.InvalidateVisual();
            StatusText.Text = $"Траектория ({mode}): {poly.Points.Count} точек. Нажмите Старт для симуляции.";
            AppendOutput(StatusText.Text);
        }

        /// <summary>Перенести слои открытого документа в менеджер слоёв окна.</summary>
        private void TransferLayers(CadDocument source)
        {
            foreach (var layer in source.Layers.All.Where(l => l.Name != "0").ToList())
            {
                var existing = _document.Layers.Get(layer.Name);
                if (existing == null)
                {
                    _document.Layers.Add(layer.Name);
                    continue;
                }
                existing.Visible = layer.Visible;
                existing.Frozen = layer.Frozen;
                existing.Locked = layer.Locked;
                existing.Color = layer.Color;
                existing.Linetype = layer.Linetype;
                existing.Lineweight = layer.Lineweight;
            }

            if (_document.Layers.Exists(source.Layers.Current))
                _document.Layers.SetCurrent(source.Layers.Current);
            _currentLayer = _document.Layers.Current;
            SyncLayersToCombo();
            SyncLayerStyleToControls(_document.Layers.Current);
        }

        private void LayerNew()
        {
            string name;
            int n = _document.Layers.Count;
            do { n++; name = "Слой " + n; } while (_document.Layers.Exists(name));
            _document.Layers.Add(name);
            LayerComboBox.SelectedItem = name;
            _currentLayer = name;
            _document.Layers.SetCurrent(name);
            CurrentLayerText.Text = name;
            _syncingLayerStyle = true;
            try { LayerStyleComboBox.SelectedItem = name; }
            finally { _syncingLayerStyle = false; }
            SyncLayerStyleToControls(name);
            StatusText.Text = "Новый слой: " + name;
            AppendOutput(StatusText.Text);
        }

        /// <summary>Перестроить список слоёв в комбобоксе по менеджеру документа.</summary>
        private void SyncLayersToCombo()
        {
            if (LayerComboBox == null || _syncingLayers) return;
            _syncingLayers = true;
            try
            {
                var selected = LayerComboBox.SelectedItem?.ToString();
                LayerComboBox.Items.Clear();
                foreach (var layer in _document.Layers.All)
                    LayerComboBox.Items.Add(layer.Name);
                if (selected != null && _document.Layers.Exists(selected))
                    LayerComboBox.SelectedItem = selected;
                else
                    LayerComboBox.SelectedItem = _document.Layers.Current;
                if (LayerComboBox.SelectedItem == null && LayerComboBox.Items.Count > 0)
                    LayerComboBox.SelectedIndex = 0;

                // Панель свойств слоя: тот же список слоёв.
                if (LayerStyleComboBox != null)
                {
                    _syncingLayerStyle = true;
                    try
                    {
                        var styleSelected = LayerStyleComboBox.SelectedItem?.ToString();
                        LayerStyleComboBox.Items.Clear();
                        foreach (var layer in _document.Layers.All)
                            LayerStyleComboBox.Items.Add(layer.Name);
                        if (styleSelected != null && _document.Layers.Exists(styleSelected))
                            LayerStyleComboBox.SelectedItem = styleSelected;
                        else
                            LayerStyleComboBox.SelectedItem = _document.Layers.Current;
                    }
                    finally
                    {
                        _syncingLayerStyle = false;
                    }
                }
            }
            finally
            {
                _syncingLayers = false;
            }
        }

        /// <summary>Текущий слой документа (или «0», если имя не найдено).</summary>
        private CadLayer CurrentLayer =>
            _document.Layers.Get(_currentLayer) ?? _document.Layers.Get("0")!;

        private void LayerToggleVisible()
        {
            var layer = CurrentLayer;
            layer.Visible = !layer.Visible;
            AfterLayerChanged($"Слой «{layer.Name}»: {(layer.Visible ? "показан" : "скрыт")}");
        }

        private void LayerToggleFrozen()
        {
            var layer = CurrentLayer;
            layer.Frozen = !layer.Frozen;
            AfterLayerChanged($"Слой «{layer.Name}»: {(layer.Frozen ? "заморожен" : "разморожен")}");
        }

        private void LayerToggleLocked()
        {
            var layer = CurrentLayer;
            layer.Locked = !layer.Locked;
            AfterLayerChanged($"Слой «{layer.Name}»: {(layer.Locked ? "заблокирован" : "разблокирован")}");
        }

        private void AfterLayerChanged(string message)
        {
            StatusText.Text = message;
            AppendOutput(message);
            _document.IsDirty = true;
            DrawingCanvas.InvalidateVisual();
        }

        private void ZeroJoints()
        {
            _jointAngles = new double[6];
            BuildRobot3D();
            StatusText.Text = "Сетка включена";
            AppendOutput(StatusText.Text);
        }

        private void TrajFromPolyline()
        {
            // Команда ленты: контур чертежа заменяет программу. Раньше она лишь показывала
            // число точек, и контур нельзя было проверить/экспортировать как программу.
            BuildProgramFromContour();
        }

        private void SetCurrentCommand(string cmd)
        {
            if (Is2DDraftingCommand(cmd))
                EnsureWorkspace("2D");
            else if (Is3DPrimaryCommand(cmd))
                EnsureWorkspace("3D");

            // Предыдущую команду сбрасываем: незавершённые точки её уже не касаются.
            _activeCommand?.OnCancel();
            _activeCommand = null;
            _currentCommand = cmd;

            // Рисующие и редактирующие команды ведёт ядро: точки с холста идут
            // в интерактивную команду, статус берёт у неё же.
            if (cmd is "LINE" or "L" or "CIRCLE" or "C" or "ARC" or "A"
                or "POLYLINE" or "PL" or "RECTANGLE" or "REC"
                or "ROTATE" or "RO" or "SCALE" or "SC" or "MIRROR" or "MI"
                or "TRIM" or "TR" or "EXTEND" or "EX" or "FILLET" or "F"
                or "OFFSET" or "O" or "CHAMFER" or "CHA" or "STRETCH" or "S" or "ARRAY" or "AR" or "PEDIT" or "PE"
                or "POLARARRAY" or "PA" or "PATHARRAY" or "PATH"
                or "TEXT" or "T" or "MTEXT" or "MT" or "DIMLINEAR" or "DIM" or "DIMRADIUS" or "DR"
                or "DIMDIAMETER" or "DDI" or "DIMANGULAR" or "DAN")
            {
                StartInteractiveCommand(cmd);
                return;
            }

            StatusText.Text = cmd switch
            {
                "LINE" => "LINE: укажите первую точку",
                "CIRCLE" => "CIRCLE: укажите центр окружности",
                "ARC" => "ARC: укажите начальную точку дуги",
                "POLYLINE" => "POLYLINE: укажите первую точку",
                "RECTANGLE" => "RECTANGLE: укажите первый угол",
                "MOVE" => "MOVE: выберите объекты",
                "COPY" => "COPY: выберите объекты",
                "ROTATE" => "ROTATE: выберите объекты",
                "SCALE" => "SCALE: выберите объекты",
                "MIRROR" => "MIRROR: выберите объекты",
                "TRIM" => "TRIM: выберите границу",
                "EXTEND" => "EXTEND: выберите границу",
                "FILLET" => "FILLET: выберите первую линию",
                "OFFSET" => "OFFSET: выберите объект",
                "CHAMFER" => "CHAMFER: выберите первую линию",
                "STRETCH" => "STRETCH: укажите первый угол рамки",
                "ARRAY" => "ARRAY: выделите объекты и введите через командную строку: строки столбцы шагX шагY",
                "PEDIT" => "PEDIT: выберите отрезки и нажмите Enter",
                "POLARARRAY" => "POLARARRAY: кликните объект, центр, затем число и угол",
                "PATHARRAY" => "PATHARRAY: кликните объект, полилинию-путь, затем число копий",
                "LAYERNEW" => "Создание нового слоя",
                "LAYERVISIBLE" => "Скрыть/показать текущий слой",
                "LAYERFREEZE" => "Заморозить/разморозить текущий слой",
                "LAYERLOCK" => "Заблокировать/разблокировать текущий слой",
                "ZOOMIN" => "Увеличение масштаба",
                "ZOOMOUT" => "Уменьшение масштаба",
                "PAN" => "Панорама: перетаскивайте вид",
                "VIEWTOP" => "Вид сверху",
                "VIEWFRONT" => "Вид спереди",
                "VIEWLEFT" => "Вид слева",
                "VIEW3D" => "3D вид",
                "LOADROBOT" => "Загрузить модель робота",
                "LOADDEMOROBOT" => "Демо-робот",
                "ZEROJOINTS" => "Сбросить в ноль",
                "TRAJFROMPOLYLINE" => "Траектория из полилинии",
                "TRAJSPLINE" => "Сплайн траектории",
                "TRAJSMOOTH" => "Сглаженная траектория",
                "TRAJSPIRAL" => "Спиральная траектория",
                "SIMULATE" => "Старт симуляции",
                "SIMPAUSE" => "Пауза",
                "SIMSTOP" => "Стоп",
                "SIMRESET" => "Сброс",
                "IMPORTSTEP" => "Импорт STEP",
                "IMPORTIGES" => "Импорт IGES",
                "IMPORTSTL" => "Импорт STL",
                "IMPORTGLTF" => "Импорт glTF",
                "CREATEBLOCK" => "Создать блок из выделения",
                "INSERTBLOCK" => "Вставить блок",
                "TEXT" => "Разместить текст",
                "DIMLINEAR" => "Линейный размер",
                "DIMRADIUS" => "Радиальный размер",
                _ => $"{cmd}: готово"
            };
        }

        private static bool Is2DDraftingCommand(string cmd) =>
            cmd is "LINE" or "CIRCLE" or "ARC" or "POLYLINE" or "RECTANGLE"
                or "ELLIPSE" or "SPLINE" or "HATCH"
                or "MOVE" or "COPY" or "ROTATE" or "SCALE" or "MIRROR"
                or "TRIM" or "EXTEND" or "FILLET" or "OFFSET" or "CHAMFER" or "STRETCH" or "ARRAY" or "PEDIT" or "TEXT" or "MTEXT" or "DIMLINEAR"
                or "POLARARRAY" or "PA" or "PATHARRAY" or "PATH"
                or "DIMRADIUS" or "DIMDIAMETER" or "DIMANGULAR" or "CREATEBLOCK" or "INSERTBLOCK" or "PAN"
                or "ZOOMIN" or "ZOOMOUT" or "ZOOMEXTENTS";

        private static bool Is3DPrimaryCommand(string cmd) =>
            cmd is "SIMULATE" or "SIMPAUSE" or "SIMSTOP" or "SIMRESET"
                or "LOADROBOT" or "LOADDEMOROBOT" or "ZEROJOINTS"
                or "CHECKCOLLISION" or "VALIDATE" or "REPLAN"
                or "ADDTABLE" or "ADDFIXTURE" or "ADDFENCE" or "ADDCONVEYOR"
                or "ADDPED" or "ADDTOOLSTAND" or "ADDROBOT"
                or "IMPORTSTEP" or "IMPORTIGES" or "IMPORTSTL" or "IMPORTOBJ" or "IMPORTGLTF"
                or "VIEWTOP" or "VIEWFRONT" or "VIEWLEFT" or "VIEW3D";

        private void EnsureWorkspace(string mode)
        {
            if (string.Equals(_workspaceMode, mode, StringComparison.OrdinalIgnoreCase))
                return;
            ApplyWorkspaceMode(mode);
        }

        /// <summary>Шаг дискретизации контура по умолчанию, мм (переопределяется полем UI).</summary>
        private const double ContourStepMmDefault = 10.0;

        /// <summary>
        /// Настройки переноса чертежа в мир из панели UI. Значения читаются с защитой:
        /// пустой/битый ввод не должен ронять симуляцию — берётся предыдущее корректное.
        /// </summary>
        private WorkplaneSettings ReadWorkplaneSettings()
        {
            var settings = new WorkplaneSettings
            {
                Plane = WorkplaneUiMapping.PlaneFromIndex(WorkPlaneComboBox?.SelectedIndex),
                Attitude = WorkplaneUiMapping.AttitudeFromIndex(ToolAttitudeComboBox?.SelectedIndex)
            };

            settings.Offset = WorkplaneUiMapping.NumberFromText(WorkplaneOffsetTextBox?.Text, settings.Offset);
            settings.Rx = WorkplaneUiMapping.NumberFromText(ToolRxTextBox?.Text, settings.Rx);
            settings.Ry = WorkplaneUiMapping.NumberFromText(ToolRyTextBox?.Text, settings.Ry);
            settings.Rz = WorkplaneUiMapping.NumberFromText(ToolRzTextBox?.Text, settings.Rz);
            return settings;
        }

        /// <summary>Шаг дискретизации контура из панели, мм.</summary>
        private double ReadContourStepMm()
        {
            string? text = (ContourStepComboBox?.SelectedItem as System.Windows.Controls.ComboBoxItem)
                ?.Content?.ToString();
            return WorkplaneUiMapping.StepFromText(text, ContourStepMmDefault);
        }

        /// <summary>
        /// Компенсация контура из панели, мм: зазор резака/горелки или припуск.
        /// Пустой ввод означает «без компенсации», а не ноль по молчанию культуры.
        /// </summary>
        private double ReadContourCompensationMm()
            => WorkplaneUiMapping.NumberFromText(ContourCompensationTextBox?.Text, 0.0);

        /// <summary>
        /// Высота подхода над деталью, мм. Отрицательная высота бессмысленна — уходила бы
        /// в материал, поэтому такие значения трактуются как «подхода нет».
        /// </summary>
        private double ReadContourApproachMm()
        {
            double value = WorkplaneUiMapping.NumberFromText(ContourApproachTextBox?.Text, 0.0);
            return value > 0 ? value : 0.0;
        }

        /// <summary>
        /// Траектория контура чертежа в мире робота: перенос в рабочую плоскость, ориентация
        /// инструмента и компенсация резака. Одно место для симуляции и для построения программы,
        /// чтобы настройки панели действовали одинаково и там, и там.
        /// </summary>
        private List<TrajectoryPoint> BuildContourTrajectory()
        {
            var traj = WorkplaneToolpath.Build(BuildContourPrimitives(), ReadContourStepMm(), ReadWorkplaneSettings());

            double comp = ReadContourCompensationMm();
            if (Math.Abs(comp) > 1e-9)
                traj = ContourOffset.Apply(traj, comp);

            return traj;
        }

        /// <summary>
        /// Траектория по плоским сущностям чертежа. Дискретизация с гарантированным шагом:
        /// раньше круг отдавался одной точкой в центре, дуга терялась, полилиния шла без
        /// промежуточных точек — траектория по контуру из AutoCAD была непригодна.
        /// </summary>
        private List<TrajectoryPoint> GetTrajectoryFromEntities() => BuildContourTrajectory();

        /// <summary>Плоские примитивы чертежа в порядке обхода (линии, дуги, окружности, прямоугольники).</summary>
        private List<ContourPrimitive> BuildContourPrimitives()
        {
            var prims = new List<ContourPrimitive>();
            foreach (var entity in _entities)
            {
                switch (entity)
                {
                    case LineEntity line:
                        prims.Add(ContourPrimitive.Line(line.Start.X, line.Start.Y, line.End.X, line.End.Y));
                        break;
                    case ArcEntity arc:
                        prims.Add(ContourPrimitive.Arc(arc.Center.X, arc.Center.Y, arc.Radius,
                            arc.StartAngle, arc.SweepAngle));
                        break;
                    case CircleEntity circle:
                        prims.Add(ContourPrimitive.Circle(circle.Center.X, circle.Center.Y, circle.Radius));
                        break;
                    case RectangleEntity rect:
                        prims.Add(ContourPrimitive.Line(rect.X0, rect.Y0, rect.X1, rect.Y0));
                        prims.Add(ContourPrimitive.Line(rect.X1, rect.Y0, rect.X1, rect.Y1));
                        prims.Add(ContourPrimitive.Line(rect.X1, rect.Y1, rect.X0, rect.Y1));
                        prims.Add(ContourPrimitive.Line(rect.X0, rect.Y1, rect.X0, rect.Y0));
                        break;
                    case PolylineEntity pl when pl.Points.Count > 1:
                        for (int i = 1; i < pl.Points.Count; i++)
                            prims.Add(ContourPrimitive.Line(
                                pl.Points[i - 1].X, pl.Points[i - 1].Y,
                                pl.Points[i].X, pl.Points[i].Y));
                        if (pl.IsClosed)
                            prims.Add(ContourPrimitive.Line(
                                pl.Points[^1].X, pl.Points[^1].Y,
                                pl.Points[0].X, pl.Points[0].Y));
                        break;
                }
            }
            return prims;
        }

        /// <summary>
        /// Контур чертежа → полноценная программа: точки с ориентацией инструмента и операции
        /// (подход MoveJ, обход MoveL). Так контур проходит те же валидацию и экспорт, что и
        /// ручная программа, вместо обходного пути «только траектория».
        /// </summary>
        private void BuildProgramFromContour()
        {
            var prims = BuildContourPrimitives();
            if (prims.Count == 0)
            {
                StatusText.Text = "На чертеже нет контура: постройте линию, дугу, круг, прямоугольник или полилинию.";
                AppendOutput(StatusText.Text);
                return;
            }

            var traj = BuildContourTrajectory();
            if (traj.Count < 2)
            {
                StatusText.Text = "Контур вырожден: нужно минимум две точки. Проверьте размеры и шаг.";
                AppendOutput(StatusText.Text);
                return;
            }

            // Отчёт по геометрии контура — до экспорта на контроллер. Разрывы обводки,
            // самопересечения и нулевые отрезки видны на чертеже и здесь называются сразу;
            // до JE-валидации они доходят уже как отказ пульта в цеху, когда флешка записана.
            var contourReport = ContourReport.Build(
                traj,
                ContourToolpath.PrimitiveGaps(prims, ReadContourStepMm()));
            AppendOutput("Контур: " + contourReport.Summary);
            foreach (var w in contourReport.Warnings.Take(6))
                AppendOutput("  ВНИМАНИЕ: " + w);

            double speed = ParseOrDefault(DefaultWaypointSpeedTextBox.Text, 120);
            double accel = ParseOrDefault(DefaultWaypointAccelTextBox.Text, 300);
            var prog = ContourToProgram.WithApproach(
                ContourToProgram.Build(traj, speed, accel),
                ReadContourApproachMm(), speed, accel);
            if (prog.Waypoints.Count == 0)
            {
                StatusText.Text = "Контур → программа: точек не получилось.";
                AppendOutput(StatusText.Text);
                return;
            }

            _programWaypoints.Clear();
            foreach (var wp in prog.Waypoints) _programWaypoints.Add(wp);
            _programOperations.Clear();
            foreach (var op in prog.Operations) _programOperations.Add(op);
            SyncProgramToDocument();

            RefreshWaypointsGrid();
            RefreshOperationsGrid();
            NormalizeOperationWaypointRefs();
            UpdateCycleTimeDisplay();

            _selectedWaypointIndex = 0;
            WaypointsGrid.SelectedIndex = 0;

            string tail = prog.Truncated
                ? $" ВНИМАНИЕ: контур обрезан до {prog.Waypoints.Count} точек — увеличьте шаг."
                : "";
            double comp = ReadContourCompensationMm();
            string compText = Math.Abs(comp) > 1e-9 ? $", компенсация {comp:0.##} мм" : "";
            double approach = ReadContourApproachMm();
            string approachText = approach > 0 ? $", подход {approach:0.##} мм" : "";
            string warnText = contourReport.Warnings.Count > 0
                ? $" Замечаний по контуру: {contourReport.Warnings.Count} (см. журнал)."
                : "";
            StatusText.Text = $"Контур → программа: {prog.Waypoints.Count} точек, " +
                              $"слито {prog.MergedCount}, путь {prog.PathLengthMm:0.#} мм{compText}{approachText}.{tail}{warnText}";
            if (ContourProgramHintText != null) ContourProgramHintText.Text = StatusText.Text;
            AppendOutput(StatusText.Text);
        }

        private void ContourToProgram_Click(object sender, RoutedEventArgs e) => BuildProgramFromContour();

        /// <summary>
        /// Синхронизация UI-коллекций программы с документом. Программа живёт в
        /// <see cref="CadDocument"/>, поэтому сериализуется в .kengacad вместе с чертежом:
        /// открыл чертёж — получил и его программу, сохранил — сохранил и её.
        /// </summary>
        private void SyncProgramToDocument()
        {
            _document.ProgramWaypoints.Clear();
            foreach (var wp in _programWaypoints) _document.ProgramWaypoints.Add(wp);
            _document.ProgramOperations.Clear();
            foreach (var op in _programOperations) _document.ProgramOperations.Add(op);
        }

        /// <summary>Восстановить UI-коллекции программы из документа (после открытия файла).</summary>
        private void SyncProgramFromDocument()
        {
            _programWaypoints.Clear();
            foreach (var wp in _document.ProgramWaypoints) _programWaypoints.Add(wp);
            _programOperations.Clear();
            foreach (var op in _document.ProgramOperations) _programOperations.Add(op);
            _selectedWaypointIndex = _programWaypoints.Count > 0 ? 0 : -1;
            RefreshWaypointsGrid();
            RefreshOperationsGrid();
            NormalizeOperationWaypointRefs();
            UpdateCycleTimeDisplay();
        }

        /// <summary>Смена настроек рабочей плоскости: показать ручные углы и обновить подсказку.</summary>
        private void WorkplaneSettings_Changed(object sender, RoutedEventArgs e)
        {
            if (CustomRpyPanel == null || WorkplaneHintText == null) return;

            bool custom = ToolAttitudeComboBox?.SelectedIndex == 2;
            CustomRpyPanel.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;

            var settings = ReadWorkplaneSettings();
            string planeName = settings.Plane switch
            {
                WorkPlane.XZ => "стена XZ",
                WorkPlane.YZ => "боковая YZ",
                _ => "плита XY"
            };
            var (rx, ry, rz) = WorkplaneToolpath.ToolRpy(settings.Plane, settings.Attitude, settings);
            double comp = ReadContourCompensationMm();
            string compText = Math.Abs(comp) > 1e-9 ? $", компенсация {comp:0.##} мм" : "";
            WorkplaneHintText.Text =
                $"Чертёж → {planeName}, смещение {settings.Offset:0.#} мм. " +
                $"Инструмент RPY = {rx:0.#}/{ry:0.#}/{rz:0.#}°, шаг {ReadContourStepMm():0.#} мм{compText}.";
        }

        private List<TrajectoryPoint> GetActiveTrajectory()
        {
            if (_programWaypoints.Count > 0)
                return _programWaypoints.Select(p => TrajectoryPoint.FromXyz(p.X, p.Y, p.Z, p.Rx, p.Ry, p.Rz)).ToList();
            return GetTrajectoryFromEntities();
        }

        private void MoveRobotToWaypoint(ProgramWaypoint wp)
        {
            if (!_pendant.MotionAllowed)
            {
                StatusText.Text = "Переход к точке: приводы выключены или активен аварийный стоп.";
                AppendOutput(StatusText.Text);
                return;
            }
            var robotTarget = ToRobotTcp((wp.X, wp.Y, wp.Z));
            var rpy = (wp.Rx, wp.Ry, wp.Rz);
            double[] solvedFull;
            bool ok;
            if (Math.Abs(wp.Rx) + Math.Abs(wp.Ry) + Math.Abs(wp.Rz) > 0.1)
                ok = SolveIkFull(robotTarget, rpy, out solvedFull);
            else
                ok = SolveIkPosition(robotTarget, out solvedFull);
            if (!ok)
            {
                AppendOutput($"IK FAIL для P{wp.Index:000} — подвиньте оси (joint jog) ближе к точке");
                return;
            }
            _jointAngles = solvedFull;
            BuildRobot3D();
            SyncScene3D();
            UpdateJogTelemetry();
        }

        private void ExportKRL_Executed(object sender, RoutedEventArgs e)
            => ExportShopBrand("kuka", "KUKA KRL (*.src;*.krl)|*.src;*.krl|All (*.*)|*.*", "KengaCAD_Cell.src");

        private void ExportRAPID_Executed(object sender, RoutedEventArgs e)
            => ExportShopBrand("abb", "ABB RAPID (*.mod)|*.mod|All (*.*)|*.*", "KengaCAD_Cell.mod");

        private void ExportTP_Executed(object sender, RoutedEventArgs e)
            => ExportShopBrand("fanuc", "Fanuc TP (*.ls)|*.ls|All (*.*)|*.*", "KengaCAD_Cell.ls");

        private void ExportUR_Executed(object sender, RoutedEventArgs e)
            => ExportShopBrand("ur", "UR Script (*.script;*.urp)|*.script;*.urp|All (*.*)|*.*", "KengaCAD_Cell.script");

        private bool ConfirmExportValidationGate()
        {
            List<ProgramWaypoint> wps;
            List<ProgramOperation> ops;
            if (_programWaypoints.Count > 0)
            {
                wps = _programWaypoints.ToList();
                if (_programOperations.Count > 0)
                    ops = _programOperations.ToList();
                else
                {
                    ops = new List<ProgramOperation>();
                    for (int i = 0; i < wps.Count; i++)
                    {
                        ops.Add(new ProgramOperation
                        {
                            Index = i + 1,
                            Type = i == 0 ? "MoveJ" : "MoveL",
                            WaypointIndex = wps[i].Index > 0 ? wps[i].Index : i + 1,
                            Speed = wps[i].Speed > 0 ? wps[i].Speed : 120,
                            Accel = wps[i].Accel > 0 ? wps[i].Accel : 300
                        });
                    }
                }
            }
            else
            {
                var traj = GetActiveTrajectory();
                if (traj.Count == 0) return true;
                wps = new List<ProgramWaypoint>();
                ops = new List<ProgramOperation>();
                for (int i = 0; i < traj.Count; i++)
                {
                    var p = traj[i];
                    wps.Add(new ProgramWaypoint
                    {
                        Index = i + 1,
                        X = p.X, Y = p.Y, Z = p.Z,
                        Rx = p.Rx, Ry = p.Ry, Rz = p.Rz,
                        Speed = 120, Accel = 300
                    });
                    ops.Add(new ProgramOperation
                    {
                        Index = i + 1,
                        Type = i == 0 ? "MoveJ" : "MoveL",
                        WaypointIndex = i + 1,
                        Speed = 120
                    });
                }
            }

            var robot = _currentRobotDef ?? RobotLibrary.Robots.FirstOrDefault()
                ?? new RobotDefinition
                {
                    Name = "demo",
                    DhParams = _currentDh,
                    JointMin = _jointMinLimits,
                    JointMax = _jointMaxLimits,
                    MaxReachMm = 800
                };
            var report = ProgramValidator.Validate(
                wps,
                ops,
                robot,
                BuildAabbObstacles(),
                _jointAngles.ToArray(),
                blockOnCollision: true);
            if (report.Ok) return true;
            var proceed = MessageBox.Show(
                "Проверка не пройдена — экспорт на робот рискован:\n\n" +
                report.Summary + "\n\n" +
                string.Join("\n", report.Errors.Take(8)) +
                "\n\nВсё равно экспортировать?\n(Рекомендуется «Обойти» на вкладке Симуляция.)",
                "Валидация",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (proceed != MessageBoxResult.Yes)
            {
                StatusText.Text = "Экспорт отменён: " + report.Summary;
                AppendOutput(StatusText.Text);
                return false;
            }
            AppendOutput("Экспорт несмотря на ошибки: " + report.Summary);
            return true;
        }

        private bool WriteShopProgramToPath(string brand, string path)
        {
            double blend = ReadBlendPercent();
            if (_programWaypoints.Count > 0)
                return ProgramExporter.Export(brand, _programWaypoints.ToList(), _programOperations.ToList(), path,
                    blendPercent: blend);

            var pts = GetActiveTrajectory();
            return brand switch
            {
                "abb" => Postprocessors.ExportAbbRapid(pts, path, blendPercent: blend),
                "fanuc" => Postprocessors.ExportFanucTp(pts, path, blendPercent: blend),
                "ur" => Postprocessors.ExportUrScript(pts, path, blendPercent: blend),
                "yaskawa" => Postprocessors.ExportYaskawaInform(pts, path, blendPercent: blend),
                _ => Postprocessors.ExportKukaKrl(pts, path, blendPercent: blend)
            };
        }

        /// <summary>
        /// Зона непрерывного пути в процентах, выставленная оператором.
        /// По умолчанию 0 — жёсткие остановки: срезать угол там, где его срезать
        /// нельзя, хуже, чем ехать с остановками.
        /// </summary>
        private double ReadBlendPercent()
        {
            if (BlendPercentBox == null) return 0;
            return ParseOrDefault(BlendPercentBox.Text, 0);
        }

        private string CurrentShopBrandKey()
        {
            var brand = (ShopBrandCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Yaskawa";
            return brand.ToLowerInvariant() switch
            {
                "abb" => "abb",
                "fanuc" => "fanuc",
                "yaskawa" => "yaskawa",
                "ur" => "ur",
                "kuka" => "kuka",
                _ => "yaskawa"
            };
        }

        private void ExportShopBrand(string brand, string filter, string defaultName)
        {
            if (_programWaypoints.Count == 0 && GetActiveTrajectory().Count == 0)
            {
                StatusText.Text = "Нет точек. Добавьте TCP-точки программы или нарисуйте траекторию.";
                return;
            }

            EnsureMoveOpsFromWaypoints();
            if (!ConfirmExportValidationGate()) return;

            var dlg = new SaveFileDialog { Filter = filter, FileName = defaultName };
            if (dlg.ShowDialog() != true) return;

            var ok = WriteShopProgramToPath(brand, dlg.FileName);
            if (ok)
            {
                _lastExportPath = dlg.FileName;
                StatusText.Text = $"Экспорт ({brand}): {dlg.FileName} — можно «На флешку» или FTP";
            }
            else StatusText.Text = "Ошибка экспорта.";
            AppendOutput(StatusText.Text);
        }

        private void ShopUsbExport_Click(object sender, RoutedEventArgs e)
        {
            if (_programWaypoints.Count == 0 && GetActiveTrajectory().Count == 0)
            {
                MessageBox.Show(
                    "Нет точек программы.\nДобавьте TCP-точки или нарисуйте траекторию, затем снова «На флешку».",
                    "Флешка", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            EnsureMoveOpsFromWaypoints();
            if (!ConfirmExportValidationGate()) return;

            var brandKey = CurrentShopBrandKey();
            var brandDisplay = (ShopBrandCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Yaskawa";
            var dlg = new UsbExportWindow(brandKey, brandDisplay, path => WriteShopProgramToPath(brandKey, path))
            {
                Owner = this
            };
            if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.WrittenPath))
            {
                _lastExportPath = dlg.WrittenPath;
                ShopStatusText.Text = "Флешка готова: " + dlg.WrittenPath;
                StatusText.Text = ShopStatusText.Text;
                AppendOutput(ShopStatusText.Text);
                MessageBox.Show(
                    "Программа записана на флешку вместе с README_KengaCAD.txt.\n\n" +
                    "Yaskawa YRC1000: USB → Ex. Memory → Load → .JBI → вызовите JOB.\n" +
                    "Первый пуск — T1 / медленная скорость.",
                    "На флешку", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void EnsureMoveOpsFromWaypoints()
        {
            if (_programWaypoints.Count == 0) return;
            if (_programOperations.Count > 0) return;
            foreach (var wp in _programWaypoints)
            {
                _programOperations.Add(new ProgramOperation
                {
                    Index = _programOperations.Count + 1,
                    Type = _programOperations.Count == 0 ? "MoveJ" : "MoveL",
                    WaypointIndex = wp.Index,
                    Speed = wp.Speed > 0 ? wp.Speed : 120,
                    Accel = wp.Accel > 0 ? wp.Accel : 300
                });
            }
            RefreshOperationsGrid();
        }

        private RobotLinkProfile BuildShopProfile()
        {
            _ = int.TryParse(ShopPortTextBox.Text, out var port);
            var brand = (ShopBrandCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Yaskawa";
            return new RobotLinkProfile
            {
                Name = brand,
                Brand = brand,
                Host = ShopHostTextBox.Text?.Trim() ?? "",
                Port = port > 0 ? port : 21,
                Protocol = brand.Equals("UR", StringComparison.OrdinalIgnoreCase)
                    ? RobotLinkProtocol.UrDashboard
                    : RobotLinkProtocol.FtpUpload,
                Username = ShopUserTextBox.Text ?? "anonymous",
                Password = ShopPassTextBox.Text ?? "",
                RemoteDirectory = string.IsNullOrWhiteSpace(ShopRemoteDirTextBox.Text) ? "/" : ShopRemoteDirTextBox.Text.Trim()
            };
        }

        private void ShopBrandCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ShopPortTextBox == null) return;
            var brand = (ShopBrandCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Yaskawa";
            ShopPortTextBox.Text = brand.Equals("UR", StringComparison.OrdinalIgnoreCase) ? "29999" : "21";
            if (ShopRemoteDirTextBox != null)
            {
                ShopRemoteDirTextBox.Text = brand switch
                {
                    "Yaskawa" => "/",
                    "KUKA" => "/R1/Program",
                    "ABB" => "/",
                    "Fanuc" => "/",
                    "UR" => "/",
                    _ => "/"
                };
            }
            var hint = RobotLinkPresets.All.FirstOrDefault(p =>
                string.Equals(p.Brand, brand, StringComparison.OrdinalIgnoreCase));
            if (ShopStatusText != null && !string.IsNullOrEmpty(hint.Hint))
                ShopStatusText.Text = hint.Hint;
        }

        private async void ShopProbe_Click(object sender, RoutedEventArgs e)
        {
            var p = BuildShopProfile();
            ShopStatusText.Text = $"Проверка {p.Host}:{p.Port}…";
            var (ok, msg) = await RobotLinkProbe.ProbeAsync(p.Host, p.Port);
            ShopStatusText.Text = msg;
            AppendOutput(ok ? $"Цех OK: {msg}" : $"Цех нет связи: {msg}");
            StatusText.Text = ShopStatusText.Text;
        }

        private void ShopExportProgram_Click(object sender, RoutedEventArgs e)
        {
            var brand = (ShopBrandCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Yaskawa";
            switch (brand)
            {
                case "Yaskawa": ExportShopBrand("yaskawa", "Yaskawa INFORM (*.jbi)|*.jbi|All (*.*)|*.*", "KengaCAD_Cell.jbi"); break;
                case "ABB": ExportShopBrand("abb", "ABB RAPID (*.mod)|*.mod|All (*.*)|*.*", "KengaCAD_Cell.mod"); break;
                case "Fanuc": ExportShopBrand("fanuc", "Fanuc TP (*.ls)|*.ls|All (*.*)|*.*", "KengaCAD_Cell.ls"); break;
                case "UR": ExportShopBrand("ur", "UR Script (*.script)|*.script|All (*.*)|*.*", "KengaCAD_Cell.script"); break;
                case "KUKA": ExportShopBrand("kuka", "KUKA KRL (*.src;*.krl)|*.src;*.krl|All (*.*)|*.*", "KengaCAD_Cell.src"); break;
                default: ExportShopBrand("yaskawa", "Yaskawa INFORM (*.jbi)|*.jbi|All (*.*)|*.*", "KengaCAD_Cell.jbi"); break;
            }
        }

        private void ShopSaveProfile_Click(object sender, RoutedEventArgs e)
        {
            var p = BuildShopProfile();
            if (string.IsNullOrWhiteSpace(p.Host))
            {
                MessageBox.Show("Укажите IP контроллера перед сохранением.", "Цех", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            p.Name = $"{p.Brand}_{p.Host}";
            var list = RobotLinkStore.Load();
            list.RemoveAll(x => string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase));
            list.Add(p);
            RobotLinkStore.Save(list);
            ShopStatusText.Text = $"Профиль сохранён: {p.Name}";
            AppendOutput(ShopStatusText.Text);
        }

        private async void ShopUploadFtp_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_lastExportPath) || !System.IO.File.Exists(_lastExportPath))
            {
                MessageBox.Show("Сначала нажмите «Экспорт+» (или экспорт KRL/RAPID/TP) — нужен файл программы.",
                    "Цех", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var p = BuildShopProfile();
            if (string.IsNullOrWhiteSpace(p.Host))
            {
                MessageBox.Show("Укажите IP контроллера.", "Цех", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (p.Protocol == RobotLinkProtocol.UrDashboard)
            {
                ShopStatusText.Text = $"UR Dashboard → {p.Host}:{p.Port}…";
                try
                {
                    await using var ur = new UrDashboardClient();
                    if (!await ur.ConnectAsync(p.Host, p.Port))
                    {
                        ShopStatusText.Text = ur.LastError ?? "Не удалось подключиться к UR Dashboard";
                        MessageBox.Show(ShopStatusText.Text, "UR", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    var progName = System.IO.Path.GetFileNameWithoutExtension(_lastExportPath);
                    var loadResp = await ur.LoadAsync(progName + ".urp");
                    ShopStatusText.Text = loadResp;
                    AppendOutput($"UR load: {loadResp}");
                    MessageBox.Show(
                        "UR: программа загружается через Dashboard (load).\n\n" +
                        "Убедитесь, что файл .urp уже на роботе (USB/SFTP) или используйте teach pendant.\n\n" +
                        loadResp,
                        "UR Dashboard", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    ShopStatusText.Text = ex.Message;
                    MessageBox.Show(ex.Message, "UR", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }

            ShopStatusText.Text = $"FTP → {p.Host}…";
            var (ok, msg) = await FtpProgramUploader.UploadAsync(p, _lastExportPath);
            ShopStatusText.Text = msg;
            AppendOutput(msg);
            StatusText.Text = msg;
            MessageBox.Show(msg, ok ? "Залито на робота" : "Ошибка FTP", MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void ExportYaskawa_Executed(object sender, RoutedEventArgs e)
        {
            var pts = GetActiveTrajectory();
            if (pts.Count == 0) { StatusText.Text = "Нет траектории. Добавьте точки или полилинию."; return; }
            var dlg = new SaveFileDialog { Filter = "Yaskawa INFORM (*.jbi)|*.jbi|All (*.*)|*.*", FileName = "trajectory.jbi" };
            if (dlg.ShowDialog() != true) return;
            if (Postprocessors.ExportYaskawaInform(pts, dlg.FileName, blendPercent: ReadBlendPercent()))
            {
                _lastExportPath = dlg.FileName;
                StatusText.Text = "Экспорт Yaskawa INFORM: " + dlg.FileName;
            }
            else StatusText.Text = "Ошибка экспорта.";
            AppendOutput(StatusText.Text);
        }

        private void ExportGCode_Executed(object sender, RoutedEventArgs e)
        {
            var pts = GetActiveTrajectory();
            if (pts.Count == 0) { StatusText.Text = "Нет траектории. Добавьте точки или полилинию."; return; }
            var dlg = new SaveFileDialog { Filter = "G-code (*.gcode)|*.gcode|All (*.*)|*.*", FileName = "trajectory.gcode" };
            if (dlg.ShowDialog() != true) return;
            if (Postprocessors.ExportGCode(pts, dlg.FileName))
            {
                _lastExportPath = dlg.FileName;
                StatusText.Text = "Экспорт G-code: " + dlg.FileName;
            }
            else StatusText.Text = "Ошибка экспорта.";
            AppendOutput(StatusText.Text);
        }

        // old point-only exports replaced above for KRL/RAPID/TP/UR

        private void DeleteCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            var selected = _entities.Where(x => x.IsSelected).ToList();
            if (selected.Count == 0) return;
            var batch = new CompositeCommand(_document, "Удаление");
            foreach (var entity in selected)
                batch.Add(new RemoveEntityCommand(_document, entity, "Удалить объект"));
            _history.Execute(batch);
            DrawingCanvas?.InvalidateVisual();
            SyncScene3D();
            StatusText.Text = $"Удалено объектов: {selected.Count}";
        }

        private void InitializeDrawing()
        {
            _bitmap = new SKBitmap(2000, 2000);
            _canvas = new SKCanvas(_bitmap);
            _canvas.Clear(SKColor.Parse("#1E1E1E"));
        }

        private void InitializeComboBoxes()
        {
            // Слои: источник истины — менеджер слоёв документа.
            _document.Layers.Add("Dimensions");
            _document.Layers.Add("Text");
            _document.Layers.Add("Hidden");
            _document.Layers.Changed += SyncLayersToCombo;
            SyncLayersToCombo();
            LayerComboBox.SelectionChanged += (s, e) =>
            {
                // Синхронизация из кода не должна запускать обратный вызов.
                if (_syncingLayers) return;
                var name = LayerComboBox.SelectedItem?.ToString() ?? "0";
                _currentLayer = name;
                if (_document.Layers.Exists(name)) _document.Layers.SetCurrent(name);
                CurrentLayerText.Text = name;
                // Панель свойств слоя показывает стиль выбранного слоя.
                _syncingLayerStyle = true;
                try { LayerStyleComboBox.SelectedItem = name; }
                finally { _syncingLayerStyle = false; }
                SyncLayerStyleToControls(name);
            };

            // Цвета
            ColorComboBox.Items.Add("White");
            ColorComboBox.Items.Add("Black");
            ColorComboBox.Items.Add("Red");
            ColorComboBox.Items.Add("Yellow");
            ColorComboBox.Items.Add("Green");
            ColorComboBox.Items.Add("Cyan");
            ColorComboBox.Items.Add("Blue");
            ColorComboBox.Items.Add("Magenta");
            ColorComboBox.SelectedIndex = 0;
            ColorComboBox.SelectionChanged += (s, e) =>
            {
                if (_syncingLayerStyle) return;
                var colorName = ColorComboBox.SelectedItem?.ToString() ?? "White";
                _currentColor = CadColor.Parse(colorName);
                CurrentColorIndicator.Fill = new SolidColorBrush(CadRenderer.ToWpf(_currentColor));
                ApplyLayerStyle();
            };

            // Тип линии
            LineTypeComboBox.Items.Add("Continuous");
            LineTypeComboBox.Items.Add("Dashed");
            LineTypeComboBox.Items.Add("Dotted");
            LineTypeComboBox.Items.Add("DashDot");
            LineTypeComboBox.SelectedIndex = 0;
            LineTypeComboBox.SelectionChanged += (s, e) =>
            {
                if (_syncingLayerStyle) return;
                _currentLinetype = LineTypeComboBox.SelectedItem?.ToString() ?? "Continuous";
                ApplyLayerStyle();
            };

            // Толщина слоя: Enter применяет стиль.
            LayerLineweightBox.KeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter) ApplyLayerStyle();
            };

            // Панель свойств слоя: список слоёв для редактирования.
            LayerStyleComboBox.SelectionChanged += (s, e) =>
            {
                if (_syncingLayerStyle) return;
                var name = LayerStyleComboBox.SelectedItem?.ToString();
                if (name != null && _document.Layers.Exists(name))
                    SyncLayerStyleToControls(name);
            };
        }

        private bool _syncingLayerStyle;

        /// <summary>Показать стиль слоя в панели свойств.</summary>
        private void SyncLayerStyleToControls(string layerName)
        {
            var layer = _document.Layers.Get(layerName);
            if (layer == null) return;
            // Новые сущности на выбранном слое получают его стиль.
            _currentColor = layer.Color;
            _currentLinetype = layer.Linetype;
            CurrentColorIndicator.Fill = new SolidColorBrush(CadRenderer.ToWpf(_currentColor));
            _syncingLayerStyle = true;
            try
            {
                var colorName = layer.Color.NameOrHex();
                ColorComboBox.SelectedItem = ColorComboBox.Items
                    .Cast<string>()
                    .FirstOrDefault(i => string.Equals(i, colorName, StringComparison.OrdinalIgnoreCase));
                if (ColorComboBox.SelectedIndex < 0) ColorComboBox.SelectedIndex = 0;
                LineTypeComboBox.SelectedItem = LineTypeComboBox.Items
                    .Cast<string>()
                    .FirstOrDefault(i => string.Equals(i, layer.Linetype, StringComparison.OrdinalIgnoreCase));
                if (LineTypeComboBox.SelectedIndex < 0) LineTypeComboBox.SelectedIndex = 0;
                LayerLineweightBox.Text = layer.Lineweight.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            }
            finally
            {
                _syncingLayerStyle = false;
            }
        }

        /// <summary>Применить стиль панели свойств к слою и его сущностям.</summary>
        private void ApplyLayerStyle()
        {
            var layer = _document.Layers.Get(LayerStyleComboBox.SelectedItem?.ToString() ?? _currentLayer);
            if (layer == null) return;
            double? lineweight = null;
            if (double.TryParse(LayerLineweightBox.Text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var lw) && lw >= 0)
                lineweight = lw;

            var before = _document.Entities
                .Where(e => string.Equals(e.Layer, layer.Name, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (before.Count == 0)
            {
                _document.Layers.SetStyle(layer.Name, _currentColor, _currentLinetype, lineweight);
                AfterLayerChanged($"Слой «{layer.Name}»: стиль обновлён");
                return;
            }

            // Стиль слоя + сущности слоя — одной командой, отмена одним шагом.
            var batch = new CompositeCommand(_document, $"Стиль слоя «{layer.Name}»");
            foreach (var entity in before)
            {
                var after = entity.Clone();
                after.Color = _currentColor;
                after.Linetype = _currentLinetype;
                after.Lineweight = lineweight ?? 0;
                batch.Add(new ReplaceEntityCommand(_document, entity, after));
            }
            _history.Execute(batch);
            _document.Layers.SetStyle(layer.Name, _currentColor, _currentLinetype, lineweight);
            _document.IsDirty = true;
            DrawingCanvas.InvalidateVisual();
            StatusText.Text = $"Слой «{layer.Name}»: стиль применён к {before.Count} объект(ам)";
            AppendOutput(StatusText.Text);
        }

        private void InitializeRobotPresets()
        {
            RobotPresetComboBox.Items.Clear();
            RobotPresetComboBox.Items.Add("— выберите модель —");
            foreach (var robot in RobotLibrary.Robots)
                RobotPresetComboBox.Items.Add(robot.DisplayName);
            RobotPresetComboBox.SelectedIndex = 0;

            // JogRobotComboBox — экземпляры роботов в ячейке (InitializeRobotInstances)
        }

        private void RobotPresetComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RobotPresetComboBox.SelectedIndex <= 0) return;
            var name = RobotPresetComboBox.SelectedItem?.ToString() ?? "";
            if (string.IsNullOrEmpty(name) || name.StartsWith("—")) return;
            LoadRobotPreset(name);
        }

        private void LoadSelectedRobotPreset()
        {
            if (RobotPresetComboBox.SelectedIndex > 0)
            {
                var name = RobotPresetComboBox.SelectedItem?.ToString() ?? "";
                LoadRobotPreset(name);
                return;
            }
            var dlg = new OpenFileDialog
            {
                Filter = "3D Models (*.stl;*.obj)|*.stl;*.obj|STL (*.stl)|*.stl|OBJ (*.obj)|*.obj",
                Title = "Загрузить 3D-модель робота"
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                ModelVisual3D? visual = null;
                string ext = System.IO.Path.GetExtension(dlg.FileName).ToLower();
                string fname = System.IO.Path.GetFileName(dlg.FileName);
                if (ext == ".stl")
                {
                    var stl = StlLoader.Load(dlg.FileName);
                    visual = StlLoader.CreateModelVisual(stl);
                }
                else if (ext == ".obj")
                {
                    var obj = ObjLoader.Load(dlg.FileName);
                    visual = ObjLoader.CreateModelVisual(obj);
                }
                if (visual != null)
                {
                    RobotModel.Children.Clear();
                    RobotModel.Children.Add(visual);
                    _currentRobotName = fname;
                    SyncScene3D();
                    StatusText.Text = $"Модель загружена из файла: {fname}";
                    UpdateJogTelemetry();
                    AppendOutput(StatusText.Text);
                }
                else
                    StatusText.Text = $"Формат {ext} не поддерживается";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Ошибка загрузки: {ex.Message}";
            }
        }

        private void LoadDemoRobotAndSimulate()
        {
            EnsureGp25DemoCell(loadRobotIfMissing: true);
            StartSimulation();
        }

        private double[] _jointAngles = new double[6];
        private DhParams[] _currentDh = RobotKinematics.DefaultDh;
        private string _currentRobotName = "";

        private static readonly Dictionary<string, (byte R, byte G, byte B)> RobotColors = new()
        {
            { "KUKA", (255, 102, 0) },
            { "ABB", (255, 50, 50) },
            { "Fanuc", (255, 210, 0) },
            { "UR", (30, 90, 180) },
            { "Yaskawa", (255, 196, 0) },
            { "Motoman", (255, 196, 0) },
        };

        private void LoadRobotPreset(string name)
        {
            _currentRobotName = name;
            _currentRobotDef = RobotLibrary.FindByDisplayName(name);
            if (_currentRobotDef != null)
            {
                _currentDh = _currentRobotDef.DhParams.Length >= 6
                    ? _currentRobotDef.DhParams
                    : RobotKinematics.DefaultDh;
            }
            else
            {
                _currentDh = RobotKinematics.GetDhForRobot(name);
            }
            _jointAngles = new double[6];
            ApplyJointLimitsForCurrentRobot();
            PushActiveRobotToInstance();
            if (_currentRobotDef != null)
                ActiveRobotInstance.ApplyDefinition(_currentRobotDef);
            BuildRobot3D();
            SyncScene3D();
            StatusText.Text = _currentRobotDef != null
                ? $"Робот: {_currentRobotDef.DisplayName} (reach {_currentRobotDef.MaxReachMm:F0} mm, {_currentRobotDef.PayloadKg:F0} kg)"
                : $"Робот загружен: {name}";
            AppendOutput(StatusText.Text);
            RefreshProjectTree();
        }

        private (byte R, byte G, byte B) GetRobotBrandColor()
        {
            foreach (var kv in RobotColors)
                if (_currentRobotName.Contains(kv.Key, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            return (70, 130, 210);
        }

        private void BuildRobot3D()
        {
            PushActiveRobotToInstance();
            RobotModel.Children.Clear();
            for (int ri = 0; ri < _robotInstances.Count; ri++)
            {
                var inst = _robotInstances[ri];
                var container = new ModelVisual3D();
                BuildRobotVisualInto(container, inst, ri == _activeRobotIndex);
                container.Transform = new TranslateTransform3D(inst.BaseCad.X, -inst.BaseCad.Y, inst.BaseCad.Z);
                RobotModel.Children.Add(container);
                inst.SceneVisual = container;
            }
            SyncJointSlidersFromModel();
            UpdateJogTelemetry();
        }

        private void BuildRobotVisualInto(ModelVisual3D parent, RobotInstance inst, bool isActive)
        {
            RobotVisualBuilder.Build(
                parent,
                inst,
                isActive,
                (x, y, z) => MapRobotFk(x, y, z),
                AddCylinder,
                AddSphere,
                AddTube);
            BuildProgramPathOverlay(parent, inst);
        }

        private void BuildProgramPathOverlay(ModelVisual3D parent, RobotInstance inst)
        {
            if (_programWaypoints.Count < 2) return;
            var mat = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0, 220, 180)));
            for (int i = 1; i < _programWaypoints.Count; i++)
            {
                var a = _programWaypoints[i - 1];
                var b = _programWaypoints[i];
                var p0 = MapRobotFk(a.X - inst.BaseCad.X, a.Y - inst.BaseCad.Y, a.Z - inst.BaseCad.Z);
                var p1 = MapRobotFk(b.X - inst.BaseCad.X, b.Y - inst.BaseCad.Y, b.Z - inst.BaseCad.Z);
                AddTube(parent, p0, p1, 4, 8, mat);
            }
        }

        private static void AddCylinder(ModelVisual3D parent, Point3D center, double radius, double height, int segments, Material mat)
        {
            var mesh = new MeshGeometry3D();
            for (int i = 0; i < segments; i++)
            {
                double a = 2 * Math.PI * i / segments;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                mesh.Positions.Add(new Point3D(center.X + radius * ca, center.Y + radius * sa, center.Z));
                mesh.Positions.Add(new Point3D(center.X + radius * ca, center.Y + radius * sa, center.Z + height));
                var n = new Vector3D(ca, sa, 0);
                mesh.Normals.Add(n);
                mesh.Normals.Add(n);
            }
            for (int i = 0; i < segments; i++)
            {
                int b = i * 2, n = ((i + 1) % segments) * 2;
                mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(n); mesh.TriangleIndices.Add(n + 1);
                mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(n + 1); mesh.TriangleIndices.Add(b + 1);
            }
            int topCenter = mesh.Positions.Count;
            mesh.Positions.Add(new Point3D(center.X, center.Y, center.Z + height));
            mesh.Normals.Add(new Vector3D(0, 0, 1));
            for (int i = 0; i < segments; i++)
            {
                int cur = i * 2 + 1, nxt = ((i + 1) % segments) * 2 + 1;
                mesh.TriangleIndices.Add(topCenter); mesh.TriangleIndices.Add(cur); mesh.TriangleIndices.Add(nxt);
            }
            var model = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
            parent.Children.Add(new ModelVisual3D { Content = model });
        }

        private static void AddSphere(ModelVisual3D parent, Point3D center, double radius, int div, Material mat)
        {
            var mesh = new MeshGeometry3D();
            for (int lat = 0; lat <= div; lat++)
            {
                double theta = Math.PI * lat / div;
                double sinT = Math.Sin(theta), cosT = Math.Cos(theta);
                for (int lon = 0; lon <= div; lon++)
                {
                    double phi = 2 * Math.PI * lon / div;
                    double x = sinT * Math.Cos(phi), y = sinT * Math.Sin(phi), z = cosT;
                    mesh.Positions.Add(new Point3D(center.X + radius * x, center.Y + radius * y, center.Z + radius * z));
                    mesh.Normals.Add(new Vector3D(x, y, z));
                }
            }
            int cols = div + 1;
            for (int lat = 0; lat < div; lat++)
                for (int lon = 0; lon < div; lon++)
                {
                    int a = lat * cols + lon, b = a + cols;
                    mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(b + 1);
                    mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(b + 1); mesh.TriangleIndices.Add(a + 1);
                }
            var model = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
            parent.Children.Add(new ModelVisual3D { Content = model });
        }

        private static void AddTube(ModelVisual3D parent, Point3D from, Point3D to, double radius, int segments, Material mat)
        {
            var dir = new Vector3D(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
            double len = dir.Length;
            if (len < 1e-6) return;
            dir.Normalize();

            var up = Math.Abs(dir.Z) < 0.99 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
            var right = Vector3D.CrossProduct(dir, up); right.Normalize();
            var fwd = Vector3D.CrossProduct(right, dir); fwd.Normalize();

            var mesh = new MeshGeometry3D();
            for (int i = 0; i < segments; i++)
            {
                double a = 2 * Math.PI * i / segments;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                var offset = right * (radius * ca) + fwd * (radius * sa);
                var n = right * ca + fwd * sa;
                mesh.Positions.Add(new Point3D(from.X + offset.X, from.Y + offset.Y, from.Z + offset.Z));
                mesh.Positions.Add(new Point3D(to.X + offset.X, to.Y + offset.Y, to.Z + offset.Z));
                mesh.Normals.Add(n); mesh.Normals.Add(n);
            }
            for (int i = 0; i < segments; i++)
            {
                int b = i * 2, nx = ((i + 1) % segments) * 2;
                mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(nx); mesh.TriangleIndices.Add(nx + 1);
                mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(nx + 1); mesh.TriangleIndices.Add(b + 1);
            }
            var model = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
            parent.Children.Add(new ModelVisual3D { Content = model });
        }

        private double GetDpiScale()
        {
            var src = PresentationSource.FromVisual(this);
            return src?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        }

        private Point2D ScreenToWorld(System.Windows.Point screen)
        {
            double dpi = GetDpiScale();
            return new Point2D(
                (screen.X * dpi - _panX) / _zoomScale,
                (screen.Y * dpi - _panY) / _zoomScale);
        }

        private void DrawingCanvas_PaintSurface(object? sender, SKPaintSurfaceEventArgs e)
        {
            var canvas = e.Surface.Canvas;
            canvas.Clear(SKColor.Parse("#1E1E1E"));
            canvas.Save();
            canvas.Translate((float)_panX, (float)_panY);
            canvas.Scale((float)_zoomScale, (float)_zoomScale);

            if (_gridVisible)
                DrawGrid(canvas);

            foreach (var entity in _entities)
                if (_document.Layers.IsVisible(entity))
                    CadRenderer.Draw(entity, canvas);

            bool needPreview = _isDrawing && !string.IsNullOrEmpty(_currentCommand)
                || (_activeCommand != null && _activeCommand.Points.Count > 0);
            if (needPreview)
                DrawCurrentObject(canvas);

            DrawCrosshair(canvas, _currentPoint);
            canvas.Restore();
        }

        private void DrawGrid(SKCanvas canvas)
        {
            using var paint = new SKPaint
            {
                Color = SKColor.Parse("#40404040"),
                StrokeWidth = 0.5f,
                IsAntialias = true
            };

            const int gridSize = 50;
            const int majorGridSize = 500;

            // Рисование линий
            for (int x = 0; x < 2000; x += gridSize)
            {
                canvas.DrawLine(x, 0, x, 2000, paint);
            }
            for (int y = 0; y < 2000; y += gridSize)
            {
                canvas.DrawLine(0, y, 2000, y, paint);
            }

            // Рисование линий
            using var majorPaint = new SKPaint
            {
                Color = SKColor.Parse("#64646464"),
                StrokeWidth = 1f,
                IsAntialias = true
            };

            for (int x = 0; x < 2000; x += majorGridSize)
            {
                canvas.DrawLine(x, 0, x, 2000, majorPaint);
            }
            for (int y = 0; y < 2000; y += majorGridSize)
            {
                canvas.DrawLine(0, y, 2000, y, majorPaint);
            }
        }

        private void DrawCrosshair(SKCanvas canvas, Point2D point)
        {
            using var paint = new SKPaint
            {
                Color = SKColor.Parse("#00FF00"),
                StrokeWidth = 1f,
                IsAntialias = true
            };

            const int crosshairSize = 10;

            // Горизонтальные линии
            canvas.DrawLine((float)point.X - crosshairSize, (float)point.Y,
                            (float)point.X + crosshairSize, (float)point.Y, paint);
            // Вертикальные линии
            canvas.DrawLine((float)point.X, (float)point.Y - crosshairSize,
                            (float)point.X, (float)point.Y + crosshairSize, paint);
        }

        private void DrawCurrentObject(SKCanvas canvas)
        {
            using var paint = new SKPaint
            {
                Color = SKColor.Parse("#FFFFFFFF"),
                StrokeWidth = 2f,
                IsAntialias = true,
                IsStroke = true
            };

            // Превью активной команды ядра: уже поставленные точки + резинка к курсору.
            var pts = _activeCommand?.Points;
            if (pts == null || pts.Count == 0) return;

            switch (_currentCommand.ToUpper())
            {
                case "LINE":
                case "L":
                    if (pts.Count == 1)
                        canvas.DrawLine(CadRenderer.ToSk(pts[0]), CadRenderer.ToSk(_currentPoint), paint);
                    break;
                case "CIRCLE":
                case "C":
                    if (pts.Count == 1)
                        canvas.DrawCircle(CadRenderer.ToSk(pts[0]), (float)pts[0].DistanceTo(_currentPoint), paint);
                    break;
                case "RECTANGLE":
                    if (pts.Count == 1)
                        DrawRect(canvas, pts[0], _currentPoint, paint);
                    break;
                case "POLYLINE":
                case "PL":
                    for (int i = 0; i < pts.Count - 1; i++)
                        canvas.DrawLine(CadRenderer.ToSk(pts[i]), CadRenderer.ToSk(pts[i + 1]), paint);
                    if (pts.Count > 0)
                        canvas.DrawLine(CadRenderer.ToSk(pts[pts.Count - 1]), CadRenderer.ToSk(_currentPoint), paint);
                    break;
                case "ARC":
                case "A":
                    if (pts.Count == 1)
                        canvas.DrawLine(CadRenderer.ToSk(pts[0]), CadRenderer.ToSk(_currentPoint), paint);
                    else if (pts.Count == 2)
                    {
                        var previewArc = ArcEntity.From3Points(pts[0], pts[1], _currentPoint,
                            CadColor.FromRgb(255, 255, 255), "0");
                        if (previewArc != null) CadRenderer.Draw(previewArc, canvas);
                    }
                    break;
            }
        }

        private static void DrawRect(SKCanvas canvas, Point2D a, Point2D b, SKPaint paint)
        {
            float x0 = (float)Math.Min(a.X, b.X), x1 = (float)Math.Max(a.X, b.X);
            float y0 = (float)Math.Min(a.Y, b.Y), y1 = (float)Math.Max(a.Y, b.Y);
            canvas.DrawLine(x0, y0, x1, y0, paint);
            canvas.DrawLine(x1, y0, x1, y1, paint);
            canvas.DrawLine(x1, y1, x0, y1, paint);
            canvas.DrawLine(x0, y1, x0, y0, paint);
        }

        private void DrawingCanvas_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.MiddleButton == MouseButtonState.Pressed)
            {
                _panning = true;
                _panStart = e.GetPosition(DrawingCanvas);
                DrawingCanvas.CaptureMouse();
                return;
            }
            if (e.LeftButton != MouseButtonState.Pressed) return;
            var position = e.GetPosition(DrawingCanvas);
            var point = ScreenToWorld(position);
            if (_snapEnabled) point = SnapToPoint(point);

            var cmd = _currentCommand.ToUpper();
            if (cmd == "PAN")
            {
                _panning = true;
                _panStart = position;
                return;
            }

            // MOVE / COPY: две точки, работу делает команда ядра.
            if (cmd == "MOVE" || cmd == "COPY")
            {
                if (_activeCommand == null) StartInteractiveCommand(cmd);
                bool moved = _activeCommand!.OnPoint(point);
                if (_activeCommand.IsFinished)
                    FinishActiveCommand(_activeCommand.LastMessage);
                else
                    StatusText.Text = moved ? _activeCommand.Prompt : "Выделите объекты (клик по объекту или рамкой).";
                DrawingCanvas.InvalidateVisual();
                return;
            }

            if (string.IsNullOrEmpty(_currentCommand))
            {
                SelectObject(point);
                return;
            }

            // Команды ядра (LINE, CIRCLE, ROTATE, TRIM, ...): точки — в активную команду.
            if (_activeCommand != null)
            {
                // Двойной клик на полилинии — закончить.
                if (cmd == "POLYLINE" && e.ClickCount == 2 && _activeCommand.Points.Count >= 2)
                {
                    _activeCommand.OnEnter();
                    FinishActiveCommand(_activeCommand.LastMessage);
                    DrawingCanvas.InvalidateVisual();
                    return;
                }

                bool accepted = _activeCommand.OnPoint(point);
                if (_activeCommand.IsFinished)
                {
                    FinishActiveCommand(_activeCommand.LastMessage);
                }
                else if (_activeCommand is TextCommand textCommand)
                {
                    // TEXT: точка вставки есть — спрашиваем строку.
                    var text = InputDialog.Prompt("Текст", "Введите текст:", "KengaCAD");
                    textCommand.OnText(text);
                    FinishActiveCommand(textCommand.LastMessage);
                }
                else if (_activeCommand is MTextCommand mtextCommand)
                {
                    // MTEXT: строки разделяются символом |.
                    var text = InputDialog.Prompt("Многострочный текст", "Введите текст (строки через |):", "KengaCAD");
                    mtextCommand.OnText(text);
                    FinishActiveCommand(mtextCommand.LastMessage);
                }
                else
                {
                    StatusText.Text = accepted ? _activeCommand.Prompt : "Точка не принята";
                }
                DrawingCanvas.InvalidateVisual();
                return;
            }

            if (TryHandleEditCommand(cmd, point))
                return;

            _isDrawing = true;
            _startPoint = point;
        }

        /// <summary>Завершить активную команду: обновить холст, сцену и статус.</summary>
        private void FinishActiveCommand(string? message = null)
        {
            _document.IsDirty = true;
            EndActiveCommand();
            StatusText.Text = string.IsNullOrWhiteSpace(message) ? "Готово" : message;
            DrawingCanvas.InvalidateVisual();
            SyncScene3D();
        }

        private void DrawingCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            var position = e.GetPosition(DrawingCanvas);
            if (_panning)
            {
                double dpi = GetDpiScale();
                _panX += (position.X - _panStart.X) * dpi;
                _panY += (position.Y - _panStart.Y) * dpi;
                _panStart = position;
                DrawingCanvas.InvalidateVisual();
                return;
            }
            var point = ScreenToWorld(position);
            bool hasCommandPoints = _activeCommand != null && _activeCommand.Points.Count > 0;
            if (_snapEnabled && (_isDrawing || hasCommandPoints))
                point = SnapToPoint(point);
            _currentPoint = point;
            CursorInfo.Text = $"X: {point.X:F2} Y: {point.Y:F2}";
            if (_isDrawing || hasCommandPoints)
                DrawingCanvas.InvalidateVisual();
        }

        private void DrawingCanvas_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_panning) { _panning = false; DrawingCanvas.ReleaseMouseCapture(); return; }
            if (_isDrawing)
            {
                var position = e.GetPosition(DrawingCanvas);
                var endPoint = ScreenToWorld(position);

                if (_snapEnabled)
                {
                    endPoint = SnapToPoint(endPoint);
                }

                var cmd = _currentCommand.ToUpper();
                CadEntity? entity = cmd switch
                {
                    "LINE" or "L" => new LineEntity(_startPoint, endPoint, _currentColor, _currentLayer),
                    "CIRCLE" or "C" => new CircleEntity(_startPoint,
                        _startPoint.DistanceTo(endPoint), _currentColor, _currentLayer),
                    "RECTANGLE" => new RectangleEntity(_startPoint, endPoint, _currentColor, _currentLayer),
                    _ => null
                };

                if (entity != null)
                {
                    _history.Execute(new AddEntityCommand(_document, entity, _currentCommand));
                }

                _isDrawing = false;
                _currentCommand = "";
                DrawingCanvas.InvalidateVisual();
                StatusText.Text = "Прямоугольник";
            }
        }

        // Настройки объектных привязок (OSNAP). См. KengaCAD.Core/OsnapService.cs
        private readonly KengaCAD.Core.OsnapOptions _snapOptions = new()
        {
            ToleranceMm = 15
        };

        private Point2D SnapToPoint(Point2D point)
        {
            var geometry = CadSnapGeometry.FromEntities(_entities);
            var hit = KengaCAD.Core.OsnapService.Resolve(point, geometry, _snapOptions);
            if (hit == null) return point; // ничего близко — привязки нет, оставляем как есть

            var snapped = hit.Point;
            if (SnapStatus != null)
                SnapStatus.Text = FormatOsnapKind(hit.Kind);
            return snapped;
        }

        private static string FormatOsnapKind(KengaCAD.Core.OsnapKind kind) => kind switch
        {
            KengaCAD.Core.OsnapKind.Endpoint => "КОНЕЦ",
            KengaCAD.Core.OsnapKind.Midpoint => "СЕРЕДИНА",
            KengaCAD.Core.OsnapKind.Center => "ЦЕНТР",
            KengaCAD.Core.OsnapKind.Intersection => "ПЕРЕСЕЧЕНИЕ",
            KengaCAD.Core.OsnapKind.Quadrant => "КВАДРАНТ",
            KengaCAD.Core.OsnapKind.Perpendicular => "ПЕРПЕНДИКУЛЯР",
            KengaCAD.Core.OsnapKind.Tangent => "КАСАТЕЛЬНАЯ",
            KengaCAD.Core.OsnapKind.Nearest => "БЛИЖАЙШАЯ",
            _ => "ПРИВЯЗКА"
        };

        private static CadEntity? CloneEntity(CadEntity ent, Point2D delta) => CadGeometry.CloneEntity(ent, delta);

        private bool TryHandleEditCommand(string cmd, Point2D point)
        {
            // TEXT/DIMLINEAR/DIMRADIUS/TRIM/EXTEND/FILLET/ROTATE/SCALE/MIRROR
            // переехали в команды ядра (Commands.cs) и запускаются через
            // StartInteractiveCommand. Здесь остаётся только вставка блока.
            switch (cmd)
            {
                case "INSERTBLOCK":
                    if (_pendingBlockInsert != null)
                    {
                        var batch = new CompositeCommand(_document, $"Вставка блока «{_pendingBlockInsert.Name}»");
                        foreach (var ent in CadGeometry.InstantiateBlock(_pendingBlockInsert, point))
                            batch.Add(new AddEntityCommand(_document, ent, "Объект блока"));
                        _history.Execute(batch);
                        StatusText.Text = $"Блок «{_pendingBlockInsert.Name}» вставлен";
                        _pendingBlockInsert = null;
                        _currentCommand = "";
                        DrawingCanvas.InvalidateVisual();
                    }
                    return true;
            }
            return false;
        }

        private CadEntity? HitEntity(Point2D point)
        {
            for (int i = _entities.Count - 1; i >= 0; i--)
                if (_document.Layers.IsVisible(_entities[i])
                    && _document.Layers.IsEditable(_entities[i])
                    && CadRenderer.IsHit(_entities[i], CadRenderer.ToSk(point)))
                    return _entities[i];
            return null;
        }

        private void SelectObject(Point2D point)
        {
            // Выделение объектов мышью: скрытые и заблокированные не выбираются
            foreach (var entity in _entities)
            {
                if (!_document.Layers.IsVisible(entity) || !_document.Layers.IsEditable(entity))
                    continue;
                if (CadRenderer.IsHit(entity, CadRenderer.ToSk(point)))
                {
                    entity.IsSelected = !entity.IsSelected;
                    DrawingCanvas.InvalidateVisual();
                    StatusText.Text = entity.IsSelected ? "Объект выделен" : "Объект снят с выделения";
                    return;
                }
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                _currentCommand = "";
                _pendingBlockInsert = null;
                _activeCommand?.OnCancel();
                _activeCommand = null;
                _isDrawing = false;
                StatusText.Text = "Готово";
                DrawingCanvas?.InvalidateVisual();
                e.Handled = true;
                return;
            }
            if (TryJogKey(e.Key))
            {
                e.Handled = true;
                return;
            }
            if (e.Key != Key.Enter) return;
            if (_activeCommand != null && _activeCommand.Points.Count >= 2)
            {
                _activeCommand.OnEnter();
                if (_activeCommand.IsFinished) FinishActiveCommand();
                e.Handled = true;
            }
        }

        /// <summary>
        /// JOG с клавиатуры, как на пульте: ←/→ выбирают ось, «−»/«+» двигают её на шаг.
        ///
        /// Ограничение фокуса здесь принципиально: PreviewKeyDown висит на окне и ловит ввод
        /// в любом TextBox. Без проверки «фокус не в поле ввода» стрелки перестали бы
        /// двигать курсор в командной строке, а «+» попадал бы в числа.
        /// </summary>
        private bool TryJogKey(Key key)
        {
            if (key is not (Key.Left or Key.Right or Key.Add or Key.Subtract or Key.OemPlus or Key.OemMinus))
                return false;
            if (_pendant.Mode != PendantMode.Manual) return false;
            if (!IsJogKeyboardFocus()) return false;

            switch (key)
            {
                case Key.Left:
                    _pendant.NextAxis(-1);
                    RefreshPendantUi();
                    StatusText.Text = $"Ось JOG: J{_pendant.SelectedAxis + 1}";
                    return true;
                case Key.Right:
                    _pendant.NextAxis(1);
                    RefreshPendantUi();
                    StatusText.Text = $"Ось JOG: J{_pendant.SelectedAxis + 1}";
                    return true;
                case Key.Add:
                case Key.OemPlus:
                    NudgeAxis(_pendant.SelectedAxis, +1);
                    return true;
                case Key.Subtract:
                case Key.OemMinus:
                    NudgeAxis(_pendant.SelectedAxis, -1);
                    return true;
            }
            return false;
        }

        /// <summary>
        /// JOG-клавиатура работает только когда фокус на чертеже или на самом окне: в поле
        /// ввода, списке или таблице клавиши обязаны оставаться служебными.
        /// </summary>
        private bool IsJogKeyboardFocus()
        {
            var focused = System.Windows.Input.Keyboard.FocusedElement;
            return focused == null
                || ReferenceEquals(focused, this)
                || ReferenceEquals(focused, DrawingCanvas);
        }

        private void CommandLine_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                // Команда с числовыми параметрами (ARRAY): числа вводятся через
                // командную строку, пока команда не завершится.
                if (_activeCommand != null && _activeCommand.AcceptsNumbers)
                {
                    var numbers = CommandPoints.ParseNumbers(CommandLine.Text);
                    if (numbers == null || numbers.Count == 0)
                    {
                        StatusText.Text = _activeCommand.LastMessage ?? _activeCommand.Prompt;
                        CommandLine.Clear();
                        return;
                    }
                    foreach (var number in numbers)
                    {
                        if (_activeCommand.IsFinished) break;
                        if (!_activeCommand.OnNumber(number))
                        {
                            StatusText.Text = _activeCommand.LastMessage ?? _activeCommand.Prompt;
                            CommandLine.Clear();
                            return;
                        }
                    }
                    if (_activeCommand.IsFinished)
                        FinishActiveCommand(_activeCommand.LastMessage);
                    else
                        StatusText.Text = _activeCommand.LastMessage ?? _activeCommand.Prompt;
                    CommandLine.Clear();
                    return;
                }
                // Enter в командной строке: если идёт полилиния — закончить её,
                // PEDIT — объединить выбранные отрезки, иначе разобрать команду.
                if (_activeCommand is PeditCommand && _activeCommand.Points.Count >= 1)
                {
                    _activeCommand.OnEnter();
                    FinishActiveCommand(_activeCommand.LastMessage);
                    CommandLine.Clear();
                    return;
                }
                if (_activeCommand != null && _activeCommand.Points.Count >= 2)
                {
                    _activeCommand.OnEnter();
                    if (_activeCommand.IsFinished) FinishActiveCommand(_activeCommand.LastMessage);
                    CommandLine.Clear();
                    return;
                }
                var command = CommandLine.Text.Trim().ToUpper();
                ProcessCommand(command);
                CommandLine.Clear();
            }
        }

        /// <summary>
        /// Контекст для команд ядра: слой и цвет берутся из панели, выделение — из документа.
        /// </summary>
        private CommandContext CommandContext
        {
            get
            {
                _commandContext.Layer = _currentLayer;
                _commandContext.Color = _currentColor;
                return _commandContext;
            }
        }

        private void ProcessCommand(string command)
        {
            var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var cmd = parts[0].ToUpper();

            // Команды, которым координаты не нужны, — обрабатывает окно.
            switch (cmd)
            {
                case "UNDO":
                case "U":
                    Undo();
                    return;
                case "REDO":
                case "R":
                    Redo();
                    return;
                case "ZOOM":
                case "Z":
                    if (parts.Length > 1 && parts[1] == "E") ZoomExtents();
                    return;
                case "ORTHO":
                    _orthoMode = !_orthoMode;
                    OrthoStatus.Text = _orthoMode ? "ВКЛ" : "ВЫКЛ";
                    OrthoStatus.Foreground = _orthoMode
                        ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"))
                        : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F44336"));
                    StatusText.Text = $"ORTHO: {(_orthoMode ? "ВКЛ" : "ВЫКЛ")}";
                    return;
                case "SNAP":
                    _snapEnabled = !_snapEnabled;
                    SnapStatus.Text = _snapEnabled ? "ВКЛ" : "ВЫКЛ";
                    SnapStatus.Foreground = _snapEnabled
                        ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"))
                        : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F44336"));
                    StatusText.Text = $"SNAP: {(_snapEnabled ? "ВКЛ" : "ВЫКЛ")}";
                    return;
                case "HELP":
                case "?":
                    ShowHelp();
                    return;
            }

            // Всё остальное разбирает ядро: имя, алиасы, аргументы.
            var request = _commandRegistry.Parse(command, CommandContext);
            if (request.Kind == CommandKind.Unknown)
            {
                StatusText.Text = request.Error ?? $"Неизвестная команда: {cmd}";
                return;
            }

            // Без координат — запускаем интерактивный режим: точки дальше ставит мышь.
            if (string.IsNullOrWhiteSpace(request.Arguments))
            {
                StartInteractiveCommand(cmd);
                return;
            }

            // С координатами — команда выполняется сразу, без кликов.
            var result = _commandProcessor.Process(command, CommandContext);
            StatusText.Text = result.Message;
            if (result.Added > 0)
            {
                _document.IsDirty = true;
                DrawingCanvas.InvalidateVisual();
                SyncScene3D();
            }
        }

        /// <summary>Запуск интерактивного режима (дальше точки идут от мыши).</summary>
        private void StartInteractiveCommand(string cmd)
        {
            var request = _commandRegistry.Parse(cmd, CommandContext);
            if (request.Kind != CommandKind.Interactive)
            {
                StatusText.Text = $"Неизвестная команда: {cmd}";
                return;
            }

            _activeCommand = request.Command;
            _currentCommand = cmd;
            StatusText.Text = request.Command!.Prompt;
        }

        /// <summary>Сбросить активную команду (Enter/Esc/завершение).</summary>
        private void EndActiveCommand()
        {
            _activeCommand = null;
            _currentCommand = "";
            _isDrawing = false;
        }

        private void Undo()
        {
            if (!_history.CanUndo) return;
            _history.Undo();
            DrawingCanvas.InvalidateVisual();
            SyncScene3D();
            StatusText.Text = _history.LastAction ?? "Отменено";
        }

        private void Redo()
        {
            if (!_history.CanRedo) return;
            _history.Redo();
            DrawingCanvas.InvalidateVisual();
            SyncScene3D();
            StatusText.Text = _history.LastAction ?? "Повторено";
        }

        private void ZoomExtents()
        {
            double minX = 0, minY = 0, maxX = 2000, maxY = 2000;
            foreach (var e in _entities)
            {
                if (e is LineEntity l) { minX = Math.Min(minX, Math.Min(l.Start.X, l.End.X)); maxX = Math.Max(maxX, Math.Max(l.Start.X, l.End.X)); minY = Math.Min(minY, Math.Min(l.Start.Y, l.End.Y)); maxY = Math.Max(maxY, Math.Max(l.Start.Y, l.End.Y)); }
                else if (e is CircleEntity c) { minX = Math.Min(minX, c.Center.X - c.Radius); maxX = Math.Max(maxX, c.Center.X + c.Radius); minY = Math.Min(minY, c.Center.Y - c.Radius); maxY = Math.Max(maxY, c.Center.Y + c.Radius); }
                else if (e is RectangleEntity r) { minX = Math.Min(minX, r.X0); maxX = Math.Max(maxX, r.X1); minY = Math.Min(minY, r.Y0); maxY = Math.Max(maxY, r.Y1); }
                else if (e is PolylineEntity pl) foreach (var p in pl.Points) { minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X); minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y); }
            }
            double w = maxX - minX, h = maxY - minY;
            if (w < 50) w = 50;
            if (h < 50) h = 50;
            double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            var host = DrawingCanvas?.Parent as System.Windows.FrameworkElement;
            double dpi = GetDpiScale();
            double viewW = (host?.ActualWidth ?? 800) * dpi, viewH = (host?.ActualHeight ?? 600) * dpi;
            _zoomScale = Math.Min(viewW / w, viewH / h) * 0.9;
            _panX = viewW / 2 - cx * _zoomScale;
            _panY = viewH / 2 - cy * _zoomScale;
            DrawingCanvas?.InvalidateVisual();
            StatusText.Text = "ZOOM: показать всё";
        }

        private void ZoomIn()
        {
            _zoomScale *= 1.25;
            if (_zoomScale > 50) _zoomScale = 50;
            DrawingCanvas?.InvalidateVisual();
        }

        private void ZoomOut()
        {
            _zoomScale /= 1.25;
            if (_zoomScale < 0.05) _zoomScale = 0.05;
            DrawingCanvas?.InvalidateVisual();
        }

        private void DrawingCanvas_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            var pos = e.GetPosition(DrawingCanvas);
            double dpi = GetDpiScale();
            double mx = pos.X * dpi, my = pos.Y * dpi;
            double oldZoom = _zoomScale;
            if (e.Delta > 0)
                _zoomScale *= 1.15;
            else
                _zoomScale /= 1.15;
            _zoomScale = Math.Clamp(_zoomScale, 0.05, 50);
            _panX = mx - (mx - _panX) * (_zoomScale / oldZoom);
            _panY = my - (my - _panY) * (_zoomScale / oldZoom);
            DrawingCanvas?.InvalidateVisual();
            e.Handled = true;
        }

        /// <summary>
        /// Отрисовка пульта: подпись и цвет кнопки, индикатор, состояние аварийного стопа.
        /// Вызывается при каждом изменении состояния, чтобы UI не расходился с моделью.
        /// </summary>
        private void RefreshPendantUi()
        {
            bool on = _pendant.IsServoOn;

            if (ServoToggleButton != null)
            {
                ServoToggleButton.Content = on ? "SERVO OFF" : "SERVO ON";
                ServoToggleButton.Background = new SolidColorBrush(on
                    ? Color.FromRgb(0x2E, 0x7D, 0x32)
                    : Color.FromRgb(0xB7, 0x1C, 0x1C));
            }

            if (PendantLed != null)
                PendantLed.Fill = new SolidColorBrush(on
                    ? Color.FromRgb(0x4C, 0xAF, 0x50)
                    : Color.FromRgb(0xB7, 0x1C, 0x1C));

            if (PendantStatusText != null)
            {
                string mode = _pendant.Mode == PendantMode.Play ? "PLAY" : "MANUAL";
                // Кнопка мёртвой зоны показывается отдельным флагом: «привод включён» само по себе
                // не означает, что JOG пойдёт — оператор обязан видеть, почему ось не двигается.
                string enable = _pendant.EnableSwitch switch
                {
                    EnableSwitchState.On => "DEADMAN",
                    EnableSwitchState.Off => "DEADMAN ЖЁСТКО",
                    _ => "DEADMAN ОТПУЩЕНА"
                };
                PendantStatusText.Text = _pendant.EmergencyStop
                    ? "АВАРИЙНЫЙ СТОП · СБРОС ТРЕБУЕТСЯ"
                    : $"{(on ? "ON" : "OFF")} · {mode} · {enable} · {_pendant.JogSpeedPercent}%";
                PendantStatusText.Foreground = new SolidColorBrush(_pendant.EmergencyStop
                    ? Color.FromRgb(0xFF, 0x3B, 0x3B)
                    : on ? Color.FromRgb(0x4C, 0xAF, 0x50) : Color.FromRgb(0xFF, 0x6B, 0x6B));
            }

            if (EnableSwitchButton != null)
            {
                EnableSwitchButton.Background = new SolidColorBrush(_pendant.EnableSwitch switch
                {
                    EnableSwitchState.On => Color.FromRgb(0x2E, 0x7D, 0x32),
                    EnableSwitchState.Off => Color.FromRgb(0xB7, 0x1C, 0x1C),
                    _ => Color.FromRgb(0x3A, 0x3D, 0x42)
                });
            }

            // Ключ обязан следовать за ядром: аварийный стоп принудительно возвращает режим
            // MANUAL, и если не синхронизировать, пульт покажет PLAY при фактически ручном.
            if (PendantModeComboBox != null && !_syncingPendantMode)
            {
                int want = _pendant.Mode == PendantMode.Play ? 1 : 0;
                if (PendantModeComboBox.SelectedIndex != want)
                {
                    _syncingPendantMode = true;
                    PendantModeComboBox.SelectedIndex = want;
                    _syncingPendantMode = false;
                }
            }
        }

        private void ServoToggle_Click(object sender, RoutedEventArgs e)
        {
            bool on = _pendant.ToggleServo();
            RefreshPendantUi();

            if (!on && _pendant.EmergencyStop)
            {
                StatusText.Text = "Аварийный стоп активен: сначала нажмите сброс, затем SERVO ON.";
            }
            else
            {
                StatusText.Text = on
                    ? "Приводы включены (SERVO ON). JOG и симуляция разрешены."
                    : "Приводы выключены (SERVO OFF). Движение запрещено.";
            }
            AppendOutput(StatusText.Text);
        }

        private void EStop_Click(object sender, RoutedEventArgs e)
        {
            bool wasStopped = _pendant.EmergencyStop;
            if (wasStopped)
            {
                _pendant.ResetEmergencyStop();
                RefreshPendantUi();
                StatusText.Text = "Аварийный стоп сброшен. Нажмите SERVO ON для продолжения.";
            }
            else
            {
                StopSimulation();
                _pendant.TriggerEmergencyStop();
                RefreshPendantUi();
                StatusText.Text = "АВАРИЙНЫЙ СТОП: приводы обесточены, движение запрещено.";
            }
            AppendOutput(StatusText.Text);
        }

        /// <summary>
        /// Проверка готовности пульта к движению. Возвращает false и пишет причину в статус,
        /// если привод выключен или активен аварийный стоп.
        /// </summary>
        private bool EnsurePendantReady(string action)
        {
            if (_pendant.MotionAllowed) return true;

            StatusText.Text = _pendant.EmergencyStop
                ? $"{action}: аварийный стоп. Сбросьте кнопку и включите SERVO ON."
                : $"{action}: приводы выключены. Нажмите SERVO ON.";
            AppendOutput(StatusText.Text);
            return false;
        }

        /// <summary>
        /// Гейт JOG: кроме привода и аварийного стопа нужны удерживаемая кнопка мёртвой зоны
        /// и переключатель в MANUAL.
        /// На YRC1000 отпущенная кнопка останавливает оси мгновенно, и оператор привыкает
        /// двигать робота только двумя руками. Симулятор, который этого не повторяет, учит
        /// неверной привычке: на площадке ось встанет посреди движения.
        /// </summary>
        private bool EnsureJogReady(string action)
        {
            if (_pendant.JogAllowed) return true;
            if (!EnsurePendantReady(action)) return false;

            if (_pendant.Mode != PendantMode.Manual)
            {
                StatusText.Text = $"{action}: режим PLAY — ручное перемещение осей запрещено. Переведите ключ пульта в MANUAL.";
                AppendOutput(StatusText.Text);
                return false;
            }

            StatusText.Text = _pendant.EnableSwitch == EnableSwitchState.Off
                ? $"{action}: кнопка мёртвой зоны нажата до упора — движение запрещено. Отпустите до среднего положения."
                : $"{action}: удерживайте кнопку мёртвой зоны (enable switch).";
            AppendOutput(StatusText.Text);
            return false;
        }

        /// <summary>Переключатель режима пульта MANUAL/PLAY — физический ключ на YRC1000.</summary>
        private void PendantModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PendantModeComboBox == null || _syncingPendantMode || !_pendantUiReady) return;
            string text = (PendantModeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "MANUAL";
            _pendant.SetMode(string.Equals(text, "PLAY", StringComparison.OrdinalIgnoreCase)
                ? PendantMode.Play
                : PendantMode.Manual);
            RefreshPendantUi();
            StatusText.Text = _pendant.Mode == PendantMode.Play
                ? "Режим PLAY: выполнение программы разрешено, JOG запрещён."
                : "Режим MANUAL: JOG разрешён, выполнение программы — на свой страх и риск.";
            AppendOutput(StatusText.Text);
        }

        private void EnableSwitchButton_MouseDown(object sender, MouseButtonEventArgs e)
        {
            _pendant.SetEnableSwitch(EnableSwitchState.On);
            RefreshPendantUi();
        }

        private void EnableSwitchButton_MouseUp(object sender, MouseButtonEventArgs e)
        {
            _pendant.SetEnableSwitch(EnableSwitchState.OffCenter);
            RefreshPendantUi();
        }

        /// <summary>Переключатель скорости JOG: процент от шага.</summary>
        private void JogSpeedComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (JogSpeedComboBox == null) return;
            string text = (JogSpeedComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "100";
            _pendant.SetJogSpeedPercent((int)ParseOrDefault(text, 100));
            RefreshPendantUi();
        }

        /// <summary>
        /// Отпускание кнопки мёртвой зоны. Отдельный обработчик, потому что LostMouseCapture —
        /// RoutedEventHandler: без него курсор, унесённый за пределы кнопки, оставил бы
        /// привод «разрешённым» при уже отпущенной кнопке.
        /// </summary>
        private void EnableSwitchButton_LostCapture(object sender, RoutedEventArgs e)
        {
            _pendant.SetEnableSwitch(EnableSwitchState.OffCenter);
            RefreshPendantUi();
        }

        /// <summary>Тип движения, который ставится при записи точки с пульта.</summary>
        private string ReadTeachMoveType()
        {
            string? text = (TeachMoveTypeComboBox?.SelectedItem as ComboBoxItem)?.Content?.ToString();
            return string.Equals(text, "MOVJ", StringComparison.OrdinalIgnoreCase) ? "MoveJ" : "MoveL";
        }

        private void StartSimulation()
        {
            if (!EnsurePendantReady("Симуляция")) return;
            // Незавершённую полилинию закрываем, чтобы она попала в траекторию.
            if (_activeCommand != null && _activeCommand.Points.Count >= 2)
            {
                _activeCommand.OnEnter();
                if (_activeCommand.IsFinished) FinishActiveCommand();
            }
            var pts = GetActiveTrajectory();
            if (pts.Count == 0)
            {
                StatusText.Text = "Нет траектории. Добавьте точки, полилинию или программу.";
                return;
            }
            StopSimulation();
            _simTrajectory = pts;
            BuildExecutionFrames();
            if (_execFrames.Count == 0)
            {
                StatusText.Text = "Не удалось построить траекторию симуляции.";
                AppendOutput(StatusText.Text);
                return;
            }
            BuildTrajectory3D();
            InitConveyorSimulation();
            _simIndex = 0;
            _execIndex = 0;
            _simClock.Reset();
            _simClock.TimeScale = _simSpeedFactor;
            _simClock.Start();
            _simClockLastMs = 0;
            _simTimer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(15)
            };
            _simTimer.Tick += SimTimer_Tick;
            _simTimer.Start();
            UpdateTrajectoryBlink();
            StatusText.Text = "Симуляция: воспроизведение в 3D";
            AppendOutput(StatusText.Text);
        }

        /// <summary>
        /// Инициализация симуляции конвейера из ядра: создаёт Conveyor с объектами
        /// для каждого WorkcellObject типа Conveyor в ячейке.
        /// </summary>
        private void InitConveyorSimulation()
        {
            _simConveyor = null;
            CleanupConveyorVisuals();

            var conveyorObj = _workcellObjects.FirstOrDefault(o => o.Type == WorkcellType.Conveyor && o.Visible);
            if (conveyorObj == null) return;

            _simConveyor = new Conveyor
            {
                StartX = conveyorObj.X - conveyorObj.SizeX * 0.5,
                EndX = conveyorObj.X + conveyorObj.SizeX * 0.5,
                CenterY = conveyorObj.Y,
                Z = conveyorObj.Z + conveyorObj.SizeZ,
                SpeedMmS = 100.0
            };

            // Добавляем демо-объекты на конвейер
            for (int i = 0; i < 3; i++)
            {
                var item = _simConveyor.AddItem($"Деталь {i + 1}", 50.0);
                item.X = _simConveyor.StartX + i * 300; // Размещаем с шагом 300 мм
                AddConveyorItemVisual(item);
            }

            // Датчик в конце конвейера: деталь подъезжает — сигнал в ПЛК (DI3)
            _simSensors.Add(new Sensor
            {
                Name = "S1",
                X = _simConveyor.EndX - 100,
                Y = _simConveyor.CenterY,
                Z = _simConveyor.Z,
                RangeMm = 100.0
            });
            foreach (var s in _simSensors)
                _simSensorStates[s] = false;
        }

        /// <summary>
        /// Проверить датчики по объектам конвейера и передать сигнал в ПЛК.
        /// Передний фронт (датчик сработал) — DI3=1, спад (деталь уехала) — DI3=0.
        /// </summary>
        private void UpdateSensorSignals()
        {
            if (_simConveyor == null || _simSensors.Count == 0) return;

            foreach (var sensor in _simSensors)
            {
                bool wasTriggered = _simSensorStates.GetValueOrDefault(sensor);

                bool triggered = false;
                string? itemName = null;
                foreach (var item in _simConveyor.Items)
                {
                    if (sensor.IsTriggeredBy(item))
                    {
                        triggered = true;
                        itemName = item.Name;
                        break;
                    }
                }

                if (triggered && !wasTriggered)
                {
                    ApplyIoEvent("IO DI3=1");
                    AppendOutput($"Датчик {sensor.Name}: {itemName} — сигнал DI3=1");
                }
                else if (!triggered && wasTriggered)
                {
                    ApplyIoEvent("IO DI3=0");
                    AppendOutput($"Датчик {sensor.Name}: деталь уехала — сигнал DI3=0");
                }

                _simSensorStates[sensor] = triggered;
            }
        }

        /// <summary>Добавить 3D-визуал для объекта конвейера.</summary>
        private void AddConveyorItemVisual(ConveyorItem item)
        {
            var mesh = CreateBoxMesh(item.SizeMm, item.SizeMm, item.SizeMm);
            var mat = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(200, 150, 50)));
            var model = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
            var visual = new ModelVisual3D { Content = model };
            WorkcellModel3D.Children.Add(visual);
            _conveyorItemVisuals[item.Name] = visual;
        }

        /// <summary>Обновить позиции 3D-визуалов объектов конвейера.</summary>
        private void UpdateConveyorVisuals()
        {
            if (_simConveyor == null) return;
            foreach (var (name, visual) in _conveyorItemVisuals)
            {
                var item = _simConveyor.FindItem(name);
                if (item == null)
                {
                    // Объект удалён (выехал за конец) — скрываем визуал
                    visual.Content = null;
                    continue;
                }
                // Позиция: X — вдоль конвейера, Y — поперёк (инвертируем для scene), Z — высота
                visual.Transform = new TranslateTransform3D(
                    item.X,
                    -item.Y,
                    item.Z);
            }
        }

        private void BuildExecutionFrames()
        {
            _execFrames.Clear();
            var ops = _programOperations.Count > 0 ? _programOperations.ToList() : BuildDefaultOperations();
            if (ops.Count == 0) return;

            var currentJoints = _jointAngles.ToArray();
            var currentFk = RobotKinematics.FkFull(currentJoints, _currentDh);
            var currentWorld = ToWorldTcp(currentFk.TcpPos);

            // Время начала каждого кадра от старта программы (мс). Нужно для
            // воспроизведения по часам: WAIT идёт столько, сколько задано, MoveL —
            // по скорости и ускорению операции (MotionTimeline).
            double timelineMs = 0;

            foreach (var op in ops)
            {
                string t = op.Type?.Trim().ToUpperInvariant() ?? "MOVEL";
                if (t == "WAIT")
                {
                    int frames = Math.Max(1, (int)(op.WaitMs / 50.0));
                    double waitMs = Math.Max(0, op.WaitMs);
                    double frameStepMs = waitMs / frames;
                    for (int i = 0; i < frames; i++)
                    {
                        _execFrames.Add(new ExecutionFrame
                        {
                            Joints = currentJoints.ToArray(),
                            WaypointIndex = null,
                            TimeMs = timelineMs + i * frameStepMs,
                            EventMessage = i == 0 ? $"WAIT {op.WaitMs:F0} ms" : null
                        });
                    }
                    timelineMs += waitMs;
                    continue;
                }
                if (t == "IO")
                {
                    _execFrames.Add(new ExecutionFrame
                    {
                        Joints = currentJoints.ToArray(),
                        WaypointIndex = null,
                        TimeMs = timelineMs,
                        EventMessage = $"IO {op.IoChannel}={(op.IoValue ? 1 : 0)}"
                    });
                    continue;
                }
                if (!TryGetWaypoint(op.WaypointIndex, out var wp))
                    continue;

                if (t == "MOVEJ")
                {
                    var robotTargetJ = ToRobotTcp((wp.X, wp.Y, wp.Z));
                    if (!SolveIkPosition(robotTargetJ, out var targetJoints, currentJoints))
                        continue;
                    double maxDiff = 0;
                    for (int j = 0; j < RobotKinematics.NumJoints; j++)
                        maxDiff = Math.Max(maxDiff, Math.Abs(targetJoints[j] - currentJoints[j]));
                    int steps = Math.Max(2, (int)Math.Ceiling(maxDiff / Math.Max(0.5, op.Speed / 15.0)));
                    // Время MoveJ — по паспортным скоростям осей (°/с), а не «кадр за тик».
                    // Скоростей в библиотеке нет — остаётся прежний темп 50 мс на кадр.
                    double vDeg = 0, aDeg = 0;
                    if (_currentRobotDef != null && _currentRobotDef.HasJointSpeedLimits)
                    {
                        vDeg = _currentRobotDef.JointMaxSpeedDegS.Max();
                        aDeg = _currentRobotDef.JointMaxAccelDegS2.Max();
                    }
                    bool profiled = vDeg > 1e-9;
                    for (int i = 1; i <= steps; i++)
                    {
                        double tStep = (double)i / steps;
                        var q = new double[RobotKinematics.NumJoints];
                        for (int j = 0; j < RobotKinematics.NumJoints; j++)
                            q[j] = currentJoints[j] + (targetJoints[j] - currentJoints[j]) * tStep;
                        _execFrames.Add(new ExecutionFrame
                        {
                            Joints = q,
                            WaypointIndex = wp.Index - 1,
                            TimeMs = timelineMs + (profiled
                                ? MotionTimeline.TimeAtDistance(maxDiff * tStep, maxDiff, vDeg, aDeg) * 1000.0
                                : (i - 1) * 50.0),
                            EventMessage = i == 1 ? $"MOVEJ P{wp.Index:000}" : null
                        });
                    }
                    timelineMs += profiled
                        ? MotionProfile.JointTravelTime(maxDiff, vDeg, aDeg) * 1000.0
                        : steps * 50.0;
                    currentJoints = targetJoints.ToArray();
                    currentWorld = (wp.X, wp.Y, wp.Z);
                    continue;
                }

                var targetWorld = (wp.X, wp.Y, wp.Z);
                double dist = Distance3(currentWorld, targetWorld);
                double segmentLen = Math.Max(1.0, op.Speed / 20.0);
                int moveSteps = Math.Max(2, (int)Math.Ceiling(dist / segmentLen));
                var seed = currentJoints.ToArray();
                int segStart = _execFrames.Count;
                for (int i = 1; i <= moveSteps; i++)
                {
                    double k = (double)i / moveSteps;
                    var p = (
                        currentWorld.X + (targetWorld.X - currentWorld.X) * k,
                        currentWorld.Y + (targetWorld.Y - currentWorld.Y) * k,
                        currentWorld.Z + (targetWorld.Z - currentWorld.Z) * k);
                    var robotTarget = ToRobotTcp(p);
                    if (!SolveIkPosition(robotTarget, out var solved, seed))
                        break;
                    seed = solved.ToArray();
                    _execFrames.Add(new ExecutionFrame
                    {
                        Joints = solved,
                        WaypointIndex = wp.Index - 1,
                        EventMessage = i == 1 ? $"MOVEL P{wp.Index:000}" : null
                    });
                }
                int added = _execFrames.Count - segStart;
                if (added > 0)
                {
                    // Время шагов по трапецеидальному профилю: разгон, плато, торможение.
                    double passed = dist * added / moveSteps;
                    double travelSec = MotionProfile.TravelTime(passed, op.Speed, op.Accel);
                    if (travelSec > 1e-9)
                    {
                        var ends = MotionTimeline.StepEndTimes(added, passed, op.Speed, op.Accel);
                        for (int k = 0; k < added; k++)
                            _execFrames[segStart + k].TimeMs = timelineMs + ends[k] * 1000.0;
                        timelineMs += ends[^1] * 1000.0;
                    }
                    else
                    {
                        // Скорость или путь не заданы — прежний темп: кадр за 50 мс.
                        for (int k = 0; k < added; k++)
                            _execFrames[segStart + k].TimeMs = timelineMs + k * 50.0;
                        timelineMs += added * 50.0;
                    }
                }
                currentJoints = seed.ToArray();
                currentWorld = targetWorld;
            }
        }

        private List<ProgramOperation> BuildDefaultOperations()
        {
            var list = new List<ProgramOperation>();
            foreach (var wp in _programWaypoints)
            {
                list.Add(new ProgramOperation
                {
                    Index = list.Count + 1,
                    Type = "MoveL",
                    WaypointIndex = wp.Index,
                    Speed = wp.Speed,
                    Accel = wp.Accel,
                    WaitMs = 0,
                    IoChannel = "",
                    IoValue = false
                });
            }
            return list;
        }

        private bool TryGetWaypoint(int waypointIndex, out ProgramWaypoint wp)
        {
            wp = new ProgramWaypoint();
            if (waypointIndex < 1 || waypointIndex > _programWaypoints.Count) return false;
            wp = _programWaypoints[waypointIndex - 1];
            return true;
        }

        private (double X, double Y, double Z) ToWorldTcp((double X, double Y, double Z) robotTcp)
        {
            var b = SelectedBaseOffset;
            var t = SelectedToolOffset;
            return (
                robotTcp.X + b.X + t.X + _robotBaseCad.X,
                robotTcp.Y + b.Y + t.Y + _robotBaseCad.Y,
                robotTcp.Z + b.Z + t.Z + _robotBaseCad.Z);
        }

        private (double X, double Y, double Z) ToRobotTcp((double X, double Y, double Z) worldTcp)
        {
            var b = SelectedBaseOffset;
            var t = SelectedToolOffset;
            return (
                worldTcp.X - b.X - t.X - _robotBaseCad.X,
                worldTcp.Y - b.Y - t.Y - _robotBaseCad.Y,
                worldTcp.Z - b.Z - t.Z - _robotBaseCad.Z);
        }

        private static double Distance3((double X, double Y, double Z) a, (double X, double Y, double Z) b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            double dz = a.Z - b.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        private void PauseSimulation()
        {
            _simTimer?.Stop();
            _simClock.Pause();
            StatusText.Text = "Симуляция на паузе";
            AppendOutput(StatusText.Text);
        }

        /// <summary>Темп воспроизведения по индексу пункта «Темп» (0.25×…4×).</summary>
        public static double SimSpeedFactorFromIndex(int index) => index switch
        {
            0 => 0.25,
            1 => 0.5,
            3 => 2.0,
            4 => 4.0,
            _ => 1.0
        };

        private void SimSpeedComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _simSpeedFactor = SimSpeedComboBox == null ? 1.0 : SimSpeedFactorFromIndex(SimSpeedComboBox.SelectedIndex);
            // Часы симуляции: темп меняется на лету, прошедшее время не пересчитывается
            _simClock.TimeScale = _simSpeedFactor;
        }

        private void StopSimulation()
        {
            _simTimer?.Stop();
            _simTimer = null;
            _simClock.Reset();
            _simClockLastMs = 0;
            _execFrames.Clear();
            _execIndex = 0;
            CleanupConveyorVisuals();
            StatusText.Text = "Симуляция остановлена";
            AppendOutput(StatusText.Text);
        }

        private void ResetSimulation()
        {
            StopSimulation();
            TrajectoryContainer.Children.Clear();
            _trajectoryVisuals.Clear();
            _simTrajectory.Clear();
            _simConveyor = null;
            if (SimTimeText != null)
                SimTimeText.Text = "0.0 с";
            StatusText.Text = "3D симуляция сброшена";
            AppendOutput(StatusText.Text);
        }

        /// <summary>Удалить 3D-визуалы объектов конвейера из сцены и сбросить датчики.</summary>
        private void CleanupConveyorVisuals()
        {
            foreach (var visual in _conveyorItemVisuals.Values)
                WorkcellModel3D.Children.Remove(visual);
            _conveyorItemVisuals.Clear();
            _simSensors.Clear();
            _simSensorStates.Clear();
        }

        private void SimTimer_Tick(object? sender, EventArgs e)
        {
            if (_execFrames.Count == 0) return;

            // Аварийный стоп гасит приводы — выполнение обязано встать, иначе симулятор
            // показал бы «рабочую» программу, которую на площадке не запустить.
            if (!_pendant.MotionAllowed)
            {
                StopSimulation();
                StatusText.Text = "Выполнение прервано: приводы выключены или аварийный стоп.";
                AppendOutput(StatusText.Text);
                return;
            }

            // Время с начала воспроизведения по часам симуляции (ядро): кадр
            // показывается, когда наступил его TimeMs. Раньше кадр листался
            // раз в тик, и цикл на экране не совпадал с заданными скоростями.
            double elapsedMs = _simClock.ElapsedMs;
            double deltaMs = elapsedMs - _simClockLastMs;
            _simClockLastMs = elapsedMs;

            // Индикатор времени симуляции в панели «Симуляция»
            if (SimTimeText != null)
                SimTimeText.Text = $"{elapsedMs / 1000.0:F1} с";

            // Движение конвейера: объекты едут вдоль X, выехавшие за конец удаляются
            // (deltaMs уже в симуляционном времени — темп учтён часами)
            if (_simConveyor != null)
            {
                _simConveyor.Advance(deltaMs);
                UpdateConveyorVisuals();
                // Датчики линии: срабатывание на объектах → сигнал в ПЛК
                UpdateSensorSignals();
            }

            int last = _execFrames.Count - 1;
            int target = Math.Clamp(_execIndex, 0, last);
            while (target < last && _execFrames[target + 1].TimeMs <= elapsedMs)
                target++;

            // События (WAIT/IO/MOVE) проигрываем по одному разу при прохождении кадра.
            for (int i = _execIndex; i <= target; i++)
            {
                var f = _execFrames[i];
                if (!string.IsNullOrWhiteSpace(f.EventMessage))
                {
                    AppendOutput(f.EventMessage);
                    if (f.EventMessage.StartsWith("IO ", StringComparison.Ordinal))
                        ApplyIoEvent(f.EventMessage);
                }
            }
            _execIndex = target;

            var frame = _execFrames[_execIndex];
            _jointAngles = frame.Joints.ToArray();
            BuildRobot3D();
            SyncScene3D();
            UpdateJogTelemetry();

            if (frame.WaypointIndex.HasValue)
            {
                _selectedWaypointIndex = frame.WaypointIndex.Value;
                WaypointsGrid.SelectedIndex = _selectedWaypointIndex;
                _simIndex = Math.Clamp(_selectedWaypointIndex, 0, Math.Max(0, _simTrajectory.Count - 1));
            }
            UpdateTrajectoryBlink();

            bool finished = _execIndex == last && elapsedMs >= _execFrames[last].TimeMs;
            if (finished)
            {
                bool cyclicMode = ProgramRunModeComboBox.SelectedIndex == 1;
                if (cyclicMode)
                {
                    _execIndex = 0;
                    // Перезапуск часов: время цикла с нуля, темп сохраняется
                    _simClock.Reset();
                    _simClock.TimeScale = _simSpeedFactor;
                    _simClock.Start();
                    _simClockLastMs = 0;
                    // Цикл: конвейер перезапускается с начальными позициями объектов
                    if (_simConveyor != null)
                        InitConveyorSimulation();
                }
                else
                {
                    StopSimulation();
                    AppendOutput("Выполнение программы завершено.");
                }
            }
        }

        private void BuildTrajectory3D()
        {
            TrajectoryContainer.Children.Clear();
            _trajectoryVisuals.Clear();
            double r = 8.0;
            foreach (var pt in _simTrajectory)
            {
                var mesh = CreateCubeMesh(r);
                var mat = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(80, 80, 80)));
                var model = new GeometryModel3D(mesh, mat);
                var p3 = CadToScene3D(pt.X, pt.Y, pt.Z);
                model.Transform = new TranslateTransform3D(p3.X, p3.Y, p3.Z);
                var vis = new ModelVisual3D { Content = model };
                TrajectoryContainer.Children.Add(vis);
                _trajectoryVisuals.Add(vis);
            }
        }

        private static MeshGeometry3D CreateCubeMesh(double halfSize)
        {
            var g = new MeshGeometry3D();
            double s = halfSize;
            g.Positions.Add(new Point3D(-s, -s, -s));
            g.Positions.Add(new Point3D(s, -s, -s));
            g.Positions.Add(new Point3D(s, s, -s));
            g.Positions.Add(new Point3D(-s, s, -s));
            g.Positions.Add(new Point3D(-s, -s, s));
            g.Positions.Add(new Point3D(s, -s, s));
            g.Positions.Add(new Point3D(s, s, s));
            g.Positions.Add(new Point3D(-s, s, s));
            void Tri(int a, int b, int c) { g.TriangleIndices.Add(a); g.TriangleIndices.Add(b); g.TriangleIndices.Add(c); }
            Tri(0, 1, 2); Tri(0, 2, 3); Tri(4, 6, 5); Tri(4, 7, 6);
            Tri(0, 4, 5); Tri(0, 5, 1); Tri(1, 5, 6); Tri(1, 6, 2);
            Tri(2, 6, 7); Tri(2, 7, 3); Tri(3, 7, 4); Tri(3, 4, 0);
            return g;
        }

        private void UpdateTrajectoryBlink()
        {
            for (int i = 0; i < _trajectoryVisuals.Count; i++)
            {
                if (_trajectoryVisuals[i].Content is not GeometryModel3D model) continue;
                bool highlight = (i == _simIndex);
                model.Material = new DiffuseMaterial(new SolidColorBrush(
                    highlight ? Color.FromRgb(0, 200, 100) : Color.FromRgb(70, 70, 70)));
            }
        }

        private void ShowHelp()
        {
            var helpText = @"KengaCAD v2.1.0 - Справка

Основные команды:
  LINE (L)     - линия
  CIRCLE (C)   - окружность
  ARC (A)      - дуга
  RECTANGLE    - прямоугольник
  POLYLINE     - полилиния

Редактирование:
  MOVE (M)     - перемещение
  COPY (CO)    - копирование
  ROTATE (RO)  - поворот
  SCALE (SC)   - масштаб
  TRIM (TR)    - обрезка
  UNDO (U)     - отменить
  REDO (R)     - повторить

Навигация:
  ZOOM (Z)     - масштаб
  ZOOM (E)     - показать всё
  ORTHO (F8)   - ортогональный режим
  SNAP         - привязки

Нажмите ESC для отмены команды";

            MessageBox.Show(helpText, "KengaCAD - Справка",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // Обработчики Ribbon
        private void NewCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            _document.Clear();
            ResetLayerStates();
            _history.Clear();
            _currentDrawingPath = null;
            // Программа — часть документа: новый чертёж начинается и с пустой программой.
            _programWaypoints.Clear();
            _programOperations.Clear();
            RefreshWaypointsGrid();
            RefreshOperationsGrid();
            DrawingCanvas.InvalidateVisual();
            SyncScene3D();
            StatusText.Text = "Новый чертёж создан";
        }

        /// <summary>Новый чертёж: имена слоёв остаются, свойства сбрасываются.</summary>
        private void ResetLayerStates()
        {
            foreach (var layer in _document.Layers.All)
            {
                layer.Visible = true;
                layer.Frozen = false;
                layer.Locked = false;
            }
            _document.Layers.SetCurrent("0");
            _currentLayer = "0";
            SyncLayersToCombo();
            SyncLayerStyleToControls("0");
        }

        private void OpenCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "KengaCAD (*.kengacad)|*.kengacad|DXF (*.dxf)|*.dxf|DWG (*.dwg)|*.dwg|All (*.*)|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var ext = System.IO.Path.GetExtension(dlg.FileName).ToLowerInvariant();
                var doc = new CadDocument();
                if (ext == ".dwg")
                {
                    var converted = ExternalCadConverter.TryConvertToDxf(dlg.FileName);
                    if (converted == null)
                    {
                        MessageBox.Show(
                            "DWG: ODA File Converter не найден.\n\n" +
                            "Скачайте бесплатно: https://www.opendesign.com/guestfiles/oda_file_converter\n" +
                            "Установите и повторите. Или конвертируйте DWG в DXF вручную.",
                            "KengaCAD", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    doc.Entities.AddRange(CadDocumentIO.ImportDxf(converted));
                }
                else if (ext == ".dxf")
                {
                    // DXF: сущности и слои (цвет, видимость, заморозка, блокировка).
                    doc = CadDocumentIO.ImportDxfDocument(dlg.FileName);
                }
                else
                {
                    doc = CadDocumentIO.LoadDocument(dlg.FileName);
                }
                _entities.Restore(doc.Entities.ToList());
                _blocks.Clear();
                _blocks.AddRange(doc.Blocks);
                TransferLayers(doc);
                _history.Clear();
                _currentDrawingPath = dlg.FileName;
                _document.FilePath = dlg.FileName;
                _document.Name = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
                _document.IsDirty = false;
                // Программа движений — часть документа: восстанавливаем её вместе с чертежом.
                _document.ProgramWaypoints.Clear();
                _document.ProgramWaypoints.AddRange(doc.ProgramWaypoints);
                _document.ProgramOperations.Clear();
                _document.ProgramOperations.AddRange(doc.ProgramOperations);
                SyncProgramFromDocument();
                DrawingCanvas.InvalidateVisual();
                SyncScene3D();
                ZoomExtents();
                StatusText.Text = $"Открыто: {dlg.FileName} ({_entities.Count} объектов)";
                AppendOutput(StatusText.Text);
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Ошибка открытия: {ex.Message}";
                AppendOutput(StatusText.Text);
            }
        }

        private void SaveCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_currentDrawingPath))
            {
                var dlg = new SaveFileDialog
                {
                    Filter = "KengaCAD (*.kengacad)|*.kengacad|DXF (*.dxf)|*.dxf|DWG (*.dwg)|*.dwg|All (*.*)|*.*",
                    FileName = "drawing.kengacad"
                };
                if (dlg.ShowDialog() != true) return;
                _currentDrawingPath = dlg.FileName;
            }
            try
            {
                var ext = System.IO.Path.GetExtension(_currentDrawingPath).ToLowerInvariant();
                if (ext == ".dxf")
                    CadDocumentIO.ExportDxf(_currentDrawingPath, _entities, _document.Layers, _blocks);
                else if (ext == ".dwg")
                {
                    // DWG: сохраняем во временный DXF, затем конвертируем через ODA.
                    string tempDxf = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "KengaCAD", Guid.NewGuid().ToString("N") + ".dxf");
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(tempDxf)!);
                    CadDocumentIO.ExportDxf(tempDxf, _entities, _document.Layers, _blocks);
                    var dwg = ExternalCadConverter.TryConvertDxfToDwg(tempDxf);
                    if (dwg != null)
                    {
                        System.IO.File.Copy(dwg, _currentDrawingPath, true);
                        StatusText.Text = $"Сохранено DWG: {_currentDrawingPath}";
                    }
                    else
                    {
                        MessageBox.Show(
                            "DWG: ODA File Converter не найден.\n\n" +
                            "Скачайте бесплатно: https://www.opendesign.com/guestfiles/oda_file_converter\n" +
                            "Или сохраните в DXF — он открывается в AutoCAD.",
                            "KengaCAD", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    try { System.IO.File.Delete(tempDxf); } catch { }
                }
                else
                {
                    // Программа — часть документа: перед записью переносим её из UI.
                    SyncProgramToDocument();
                    CadDocumentIO.SaveDocument(_currentDrawingPath, _document);
                }
                if (ext != ".dwg")
                {
                    StatusText.Text = $"Сохранено: {_currentDrawingPath}";
                }
                AppendOutput(StatusText.Text);
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Ошибка сохранения: {ex.Message}";
                AppendOutput(StatusText.Text);
            }
        }

        private void UndoCommand_Executed(object sender, ExecutedRoutedEventArgs e) => Undo();
        private void RedoCommand_Executed(object sender, ExecutedRoutedEventArgs e) => Redo();

        // Навигация камеры 3D сцены
        // ===================== CAMERA & NAVIGATION =====================

        private void UpdateCamera()
        {
            double yawR = _camYaw * Math.PI / 180;
            double pitchR = _camPitch * Math.PI / 180;
            double x = _camDist * Math.Cos(pitchR) * Math.Cos(yawR);
            double y = _camDist * Math.Cos(pitchR) * Math.Sin(yawR);
            double z = _camDist * Math.Sin(pitchR);
            var pos = new Point3D(_camTarget.X + x, _camTarget.Y + y, _camTarget.Z + z);
            var look = new Vector3D(_camTarget.X - pos.X, _camTarget.Y - pos.Y, _camTarget.Z - pos.Z);
            MainCamera.Position = pos;
            MainCamera.LookDirection = look;
            MainCamera.UpDirection = new Vector3D(0, 0, 1);
        }

        private void ViewIso_Click(object sender, RoutedEventArgs e)
        {
            _camYaw = -45; _camPitch = 22; _camDist = 1650; _camTarget = new Point3D(450, -450, 280);
            UpdateCamera();
        }

        /// <summary>
        /// Вписать вид по содержимому: робот с его рабочим объёмом, объекты ячейки, пол.
        ///
        /// Раньше стартовая камера стояла в 900 мм от нуля координат — то есть показывала
        /// базу робота крупным планом. Оператор открывал программу и не видел ни стола,
        /// ни траектории, а колесо масштабировало вокруг базы. Теперь старт и кнопка
        /// «Вписать» считают габарит содержимого и отодвигают камеру настолько, чтобы оно
        /// целиком попало в кадр.
        /// </summary>
        internal void FitViewToContent()
        {
            // Габарит считаем по содержимому, а не по полу: сетка рисуется от -1400 до 1400,
            // и «вписать весь пол» отодвигало камеру так, что робот становился невидимым.
            double minX = double.NaN, maxX = double.NaN, minY = double.NaN, maxY = double.NaN, maxZ = 0;

            void Include(double x0, double y0, double z0, double x1, double y1, double z1)
            {
                if (double.IsNaN(minX))
                {
                    minX = x0; maxX = x1; minY = y0; maxY = y1; maxZ = z1;
                    return;
                }
                minX = Math.Min(minX, x0); maxX = Math.Max(maxX, x1);
                minY = Math.Min(minY, y0); maxY = Math.Max(maxY, y1);
                maxZ = Math.Max(maxZ, z1);
            }

            // Сцена хранит Y с обратным знаком относительно чертежа.
            foreach (var o in _workcellObjects.Where(o => o.Visible))
            {
                var b = o.GetAabb();
                Include(b.MinX, -b.MaxY, b.MinZ, b.MaxX, -b.MinY, b.MaxZ);
            }

            // База робота есть всегда, даже когда модель ещё не выбрана. Без неё камера
            // уезжала бы к дальнему столу и оставляла робота за кадром.
            double bx = _robotBaseCad.X, by = -_robotBaseCad.Y;
            Include(bx - 300, by - 300, 0, bx + 300, by + 300, 600);

            if (_currentRobotDef != null)
            {
                // Рабочий объём робота, а не только его тушка: иначе рука уезжает за кадр.
                double reach = _currentRobotDef.MaxReachMm > 0 ? _currentRobotDef.MaxReachMm : 1500;
                Include(bx - reach, by - reach, 0, bx + reach, by + reach, reach * 0.7);
            }

            _camTarget = new Point3D((minX + maxX) * 0.5, (minY + maxY) * 0.5, Math.Max(maxZ * 0.5, 150));

            // Экран шире, чем выше, поэтому дальше считаем по большей полуоси.
            // Нижняя граница 2200 мм — чтобы пустая ячейка не показывала робота во всю стену.
            double halfExtent = Math.Max((maxX - minX) * 0.5, (maxY - minY) * 0.5);
            _camDist = Math.Clamp(halfExtent * 2.2, 2200, 5000);
            UpdateCamera();
        }

        private void FitView_Click(object sender, RoutedEventArgs e)
        {
            FitViewToContent();
            StatusText.Text = "Вид вписан по содержимому ячейки.";
        }

        private void ViewTop_Click(object sender, RoutedEventArgs e)
        {
            _camYaw = 0; _camPitch = 89.5; _camDist = 2200; _camTarget = new Point3D(500, -500, 0);
            UpdateCamera();
        }

        private void ViewFront_Click(object sender, RoutedEventArgs e)
        {
            _camYaw = -90; _camPitch = 8; _camDist = 1650; _camTarget = new Point3D(450, -450, 280);
            UpdateCamera();
        }

        private void ViewLeft_Click(object sender, RoutedEventArgs e)
        {
            _camYaw = 180; _camPitch = 8; _camDist = 1650; _camTarget = new Point3D(450, -450, 280);
            UpdateCamera();
        }

        private void ResetView_Click(object sender, RoutedEventArgs e) => ViewIso_Click(sender, e);

        private bool _applyingWorkspace;
        private string _workspaceMode = "3D";

        private void Workspace2D_Click(object sender, RoutedEventArgs e) => ApplyWorkspaceMode("2D");
        private void WorkspaceSplit_Click(object sender, RoutedEventArgs e) => ApplyWorkspaceMode("SPLIT");

        private void Apply3DOnlyMode(bool only3D) => ApplyWorkspaceMode(only3D ? "3D" : "2D");

        /// <summary>
        /// Последовательные холсты (как у роботистов): активен один — 2D или 3D.
        /// Основной режим — 3D; 2D вызывается для чертежа, затем EXTRUDE возвращает в 3D.
        /// </summary>
        private void ApplyWorkspaceMode(string mode)
        {
            if (_applyingWorkspace) return;
            _applyingWorkspace = true;
            try
            {
                mode = (mode ?? "3D").ToUpperInvariant();
                _workspaceMode = mode;
                switch (mode)
                {
                    case "2D":
                        // Только чертёж — 3D полностью скрыт, мышь не пересекается
                        DrawingCanvasHost.Visibility = Visibility.Visible;
                        DrawingCanvasHost.IsHitTestVisible = true;
                        DrawingColumnDefinition.Width = new GridLength(1, GridUnitType.Star);
                        SceneHost.Visibility = Visibility.Collapsed;
                        SceneHost.IsHitTestVisible = false;
                        SceneColumnDefinition.Width = new GridLength(0);
                        ViewportBorder.Visibility = Visibility.Collapsed;
                        StatusText.Text = "Холст: 2D чертёж (3D скрыт). Готово → EXTRUDE → 3D";
                        break;
                    case "SPLIT":
                        DrawingCanvasHost.Visibility = Visibility.Visible;
                        DrawingCanvasHost.IsHitTestVisible = true;
                        DrawingColumnDefinition.Width = new GridLength(1, GridUnitType.Star);
                        SceneHost.Visibility = Visibility.Visible;
                        SceneHost.IsHitTestVisible = true;
                        SceneColumnDefinition.Width = new GridLength(460);
                        ViewportBorder.Visibility = Visibility.Visible;
                        StatusText.Text = "Холст: оба рядом (редко). Обычно: 2D → EXTRUDE → 3D";
                        break;
                    default: // 3D — основной
                        DrawingCanvasHost.Visibility = Visibility.Collapsed;
                        DrawingCanvasHost.IsHitTestVisible = false;
                        DrawingColumnDefinition.Width = new GridLength(0);
                        SceneHost.Visibility = Visibility.Visible;
                        SceneHost.IsHitTestVisible = true;
                        SceneColumnDefinition.Width = new GridLength(1, GridUnitType.Star);
                        ViewportBorder.Visibility = Visibility.Visible;
                        StatusText.Text = "Холст: 3D сцена (основной). Чертёж — Вид → Чертёж 2D";
                        break;
                }
                AppendOutput(StatusText.Text);
            }
            finally
            {
                _applyingWorkspace = false;
            }
        }

        private void ShowAiSettings()
        {
            var w = new AiSettingsWindow { Owner = this };
            if (w.ShowDialog() == true)
            {
                StatusText.Text = "AI CAD: настройки сохранены";
                AppendOutput(StatusText.Text);
            }
        }

        private void ShowAiCad()
        {
            var w = new AiCadWindow { Owner = this };
            if (w.ShowDialog() != true) return;

            if (w.Tag is string stlPath && System.IO.File.Exists(stlPath))
            {
                try
                {
                    var stl = StlLoader.Load(stlPath);
                    AddMeshToWorkcell(stl.Mesh, w.ResultName ?? "AI_Part");
                    ApplyWorkspaceMode("3D");
                    return;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "AI CAD", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            if (w.ResultMesh != null)
            {
                var mesh = MeshDataConverter.ToMeshGeometry3D(w.ResultMesh);
                AddMeshToWorkcell(mesh, w.ResultName ?? "Шаблон");
                ApplyWorkspaceMode("3D");
            }
        }

        private void AddMeshToWorkcell(MeshGeometry3D mesh, string name)
        {
            var visual = new ModelVisual3D
            {
                Content = new GeometryModel3D(mesh, new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(100, 140, 180))))
                {
                    BackMaterial = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(80, 110, 140)))
                }
            };
            var wc = new WorkcellObject
            {
                Name = name,
                Type = WorkcellType.ImportedMesh,
                X = _robotBaseCad.X + 400,
                Y = _robotBaseCad.Y,
                Z = 0,
                Color = Color.FromRgb(100, 140, 180)
            };
            MeshGeometryHelper.ApplyBoundsToWorkcell(wc, mesh, _robotBaseCad.X + 400, _robotBaseCad.Y, 0);
            wc.CollisionMesh = mesh;
            _workcellObjects.Add(wc);
            WorkcellModel3D.Children.Add(visual);
            var b = MeshGeometryHelper.ComputeBounds(mesh);
            visual.Transform = new TranslateTransform3D(
                wc.X - (b.MinX + b.MaxX) * 0.5,
                -(wc.Y + (b.MinY + b.MaxY) * 0.5),
                wc.Z - b.MinZ);
            SyncScene3D();
            RefreshProjectTree();
            StatusText.Text = $"В ячейку: {name}";
            AppendOutput(StatusText.Text);
        }

        private void ExtrudeSelectedProfile()
        {
            var selected = _entities.Where(e => e.IsSelected).ToList();
            if (selected.Count == 0)
            {
                // fallback: last closed shape
                selected = _entities.Where(e => e is RectangleEntity or CircleEntity or PolylineEntity).TakeLast(1).ToList();
            }
            if (selected.Count == 0)
            {
                MessageBox.Show(
                    "Выберите замкнутый контур (прямоугольник, круг или замкнутую полилинию),\nзатем EXTRUDE.",
                    "EXTRUDE", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dlg = new ExtrudeHeightDialog { Owner = this };
            if (dlg.ShowDialog() != true) return;
            double h = dlg.HeightMm;

            MeshData? meshData = null;
            string err = "";
            string name = "Extrude";

            foreach (var ent in selected)
            {
                if (ent is RectangleEntity rect)
                {
                    var r = ProfileExtruder.ExtrudeRectangle(rect.X0, rect.Y0, rect.X1, rect.Y1, h);
                    meshData = r.Mesh; err = r.Error; name = "Extrude_Rect";
                    if (!r.Ok) { MessageBox.Show(err, "EXTRUDE"); return; }
                    break;
                }
                if (ent is CircleEntity cir)
                {
                    var r = ProfileExtruder.ExtrudeCircle(cir.Center.X, cir.Center.Y, cir.Radius, h);
                    meshData = r.Mesh; err = r.Error; name = "Extrude_Circle";
                    if (!r.Ok) { MessageBox.Show(err, "EXTRUDE"); return; }
                    break;
                }
                if (ent is PolylineEntity poly)
                {
                    var pts = poly.Points.Select(p => ((float)p.X, (float)p.Y)).ToList();
                    if (!ProfileExtruder.IsClosedPolyline(pts))
                    {
                        MessageBox.Show(
                            "Полилиния не замкнута (REGION).\nСомкните контур или используйте прямоугольник/круг.",
                            "EXTRUDE", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    var r = ProfileExtruder.ExtrudeClosedPolyline(pts, h);
                    meshData = r.Mesh; err = r.Error; name = "Extrude_Poly";
                    if (!r.Ok) { MessageBox.Show(err, "EXTRUDE"); return; }
                    break;
                }
                if (ent is EllipseEntity ell)
                {
                    // Эллипс как замкнутый полилиния-аппроксимация (64 сегмента).
                    var pts = ell.GetPoints(64).Select(p => ((float)p.X, (float)p.Y)).ToList();
                    var r = ProfileExtruder.ExtrudeClosedPolyline(pts, h);
                    meshData = r.Mesh; err = r.Error; name = "Extrude_Ellipse";
                    if (!r.Ok) { MessageBox.Show(err, "EXTRUDE"); return; }
                    break;
                }
                if (ent is SplineEntity spl)
                {
                    // Сплайн как замкнутая полилиния-аппроксимация.
                    var pts = spl.Sample(16).Select(p => ((float)p.X, (float)p.Y)).ToList();
                    if (!ProfileExtruder.IsClosedPolyline(pts))
                    {
                        MessageBox.Show(
                            "Сплайн не замкнут.\nЗамкните сплайн (первая точка = последняя) или используйте другой контур.",
                            "EXTRUDE", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    var r = ProfileExtruder.ExtrudeClosedPolyline(pts, h);
                    meshData = r.Mesh; err = r.Error; name = "Extrude_Spline";
                    if (!r.Ok) { MessageBox.Show(err, "EXTRUDE"); return; }
                    break;
                }
            }

            if (meshData == null)
            {
                MessageBox.Show("Не удалось выдавить выбранный объект.", "EXTRUDE");
                return;
            }

            AddMeshToWorkcell(MeshDataConverter.ToMeshGeometry3D(meshData), name);
            ApplyWorkspaceMode("3D");
        }

        private void ResetRobotBase_Click(object sender, RoutedEventArgs e)
        {
            _robotBaseCad = (0, 0, 0);
            BuildRobot3D();
            SyncScene3D();
            UpdateJogTelemetry();
            StatusText.Text = "База робота сброшена в 0,0,0";
            AppendOutput(StatusText.Text);
        }

        // ===================== 3D MOUSE INTERACTION =====================

        private void Viewport3D_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            _camDist *= e.Delta > 0 ? 0.9 : 1.1;
            _camDist = Math.Clamp(_camDist, 50, 5000);
            UpdateCamera();
        }

        private void Viewport3D_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            _orbiting = true;
            _orbitStart = e.GetPosition(ViewportBorder);
            ViewportBorder.CaptureMouse();
        }

        private void Viewport3D_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            _orbiting = false;
            if (!_draggingRobotBase)
                ViewportBorder.ReleaseMouseCapture();
        }

        private void Viewport3D_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(ViewportBorder);
            if (!TryGetGroundPointFromScreen(pos, out var groundScene))
                return;

            bool ctrl = Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl);
            switch (SceneClickPolicy.Resolve(e.ClickCount, ctrl))
            {
                case GroundClickAction.DragRobotBase:
                    _draggingRobotBase = true;
                    ViewportBorder.CaptureMouse();
                    MoveRobotBaseCad(groundScene.X, -groundScene.Y, log: true);
                    break;
                case GroundClickAction.AddWaypoint:
                    AddWaypointFromScenePoint(groundScene);
                    break;
            }
        }

        private void Viewport3D_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _draggingRobotBase = false;
            if (!_orbiting)
                ViewportBorder.ReleaseMouseCapture();
        }

        private void Viewport3D_MouseMove(object sender, MouseEventArgs e)
        {
            var pos = e.GetPosition(ViewportBorder);
            if (_draggingRobotBase && e.LeftButton == MouseButtonState.Pressed)
            {
                if (TryGetGroundPointFromScreen(pos, out var groundScene))
                {
                    MoveRobotBaseCad(groundScene.X, -groundScene.Y, log: false);
                }
                return;
            }
            if (!_orbiting) return;
            double dx = pos.X - _orbitStart.X;
            double dy = pos.Y - _orbitStart.Y;
            if (e.MiddleButton == MouseButtonState.Pressed || Keyboard.IsKeyDown(Key.LeftShift))
            {
                double yawR = _camYaw * Math.PI / 180;
                _camTarget.X -= (dx * Math.Sin(yawR) + dy * Math.Cos(yawR)) * 0.5;
                _camTarget.Y += (dx * Math.Cos(yawR) - dy * Math.Sin(yawR)) * 0.5;
            }
            else
            {
                _camYaw -= dx * 0.3;
                _camPitch += dy * 0.3;
                _camPitch = Math.Clamp(_camPitch, -89, 89);
            }
            _orbitStart = pos;
            UpdateCamera();
        }

        private bool TryGetGroundPointFromScreen(System.Windows.Point screen, out Point3D groundPoint)
        {
            groundPoint = new Point3D();
            double width = ViewportBorder.ActualWidth;
            double height = ViewportBorder.ActualHeight;
            if (width < 1 || height < 1) return false;

            var cam = MainCamera;
            var origin = cam.Position;
            var forward = cam.LookDirection;
            if (forward.Length < 1e-9) return false;
            forward.Normalize();
            var up = cam.UpDirection;
            up.Normalize();
            var right = Vector3D.CrossProduct(forward, up);
            if (right.Length < 1e-9) return false;
            right.Normalize();
            up = Vector3D.CrossProduct(right, forward);
            up.Normalize();

            double nx = (2.0 * screen.X / width) - 1.0;
            double ny = 1.0 - (2.0 * screen.Y / height);
            double aspect = width / height;
            double tan = Math.Tan(cam.FieldOfView * Math.PI / 360.0);
            var dir = forward + right * (nx * tan * aspect) + up * (ny * tan);
            dir.Normalize();

            if (Math.Abs(dir.Z) < 1e-9) return false;
            double t = -origin.Z / dir.Z;
            if (t < 0) return false;
            groundPoint = new Point3D(
                origin.X + dir.X * t,
                origin.Y + dir.Y * t,
                0);
            return true;
        }

        private void AddWaypointFromScenePoint(Point3D groundScene)
        {
            // groundScene: X/Y в scene (Y уже «экранный»), Z плоскости = 0
            double cadX = groundScene.X;
            double cadY = -groundScene.Y;
            var fk = RobotKinematics.FkFull(_jointAngles, _currentDh);
            double z = ResolveTeachHeightMm(cadX, cadY, fk.TcpPos.Z);
            AddWaypointFromPose(
                cadX,
                cadY,
                z,
                fk.TcpRpyDeg.Rx,
                fk.TcpRpyDeg.Ry,
                fk.TcpRpyDeg.Rz);
            AppendOutput($"Точка добавлена на 3D (Z={z:F0} мм — стол/TCP, не пол).");
        }

        /// <summary>Высота teach: верх стола + clearance, иначе текущий TCP Z.</summary>
        private double ResolveTeachHeightMm(double cadX, double cadY, double fallbackTcpZ)
        {
            const double clearanceMm = 50;
            double best = double.NaN;
            foreach (var o in _workcellObjects.Where(o => o.Visible && o.Type == WorkcellType.Table))
            {
                double hx = o.SizeX * 0.5, hy = o.SizeY * 0.5;
                if (cadX < o.X - hx || cadX > o.X + hx || cadY < o.Y - hy || cadY > o.Y + hy)
                    continue;
                double top = o.Z + o.SizeZ + clearanceMm;
                if (double.IsNaN(best) || top > best) best = top;
            }

            return double.IsNaN(best) ? fallbackTcpZ : best;
        }

        private void MoveRobotBaseCad(double cadX, double cadY, bool log)
        {
            _robotBaseCad = (cadX, cadY, 0);
            BuildRobot3D();
            SyncScene3D();
            UpdateJogTelemetry();
            if (log)
            {
                StatusText.Text = $"База робота: X={cadX:F1} Y={cadY:F1}";
                AppendOutput(StatusText.Text);
            }
        }

        private void ApplyIoEvent(string message)
        {
            // "IO DO1=1"
            var parts = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return;
            var kv = parts[1].Split('=');
            if (kv.Length < 2) return;
            string channel = kv[0];
            bool val = kv[1] == "1";
            var sig = _ioSignals.FirstOrDefault(s => s.Name == channel);
            if (sig != null)
            {
                sig.Value = val;
                IoSignalsGrid.Items.Refresh();
                if (_opcUaClient.IsConnected && !string.IsNullOrWhiteSpace(sig.OpcNodeId) && sig.Type is "DO" or "AO")
                    _opcUaClient.WriteBool(sig.OpcNodeId, val);
            }

            // Состояние IO дублируется в виртуальный ПЛК: логику программ можно
            // проверять без контроллера — DOUT пишется, WAIT IN читается оттуда же.
            if (channel.StartsWith("DO", StringComparison.OrdinalIgnoreCase))
                _plc.SetOutput(channel, val);
            else if (channel.StartsWith("DI", StringComparison.OrdinalIgnoreCase))
                _plc.SetInput(channel, val);
        }

        /// <summary>Показать состояние виртуального ПЛК: выходы, входы, регистры.</summary>
        private void ShowPlcState()
        {
            var lines = new List<string>();
            lines.Add("=== ВИРТУАЛЬНЫЙ ПЛК ===");

            var outputs = _plc.OutputNames.ToList();
            lines.Add(outputs.Count > 0
                ? "Выходы: " + string.Join(", ", outputs.Select(n => $"{n}={(_plc.GetOutput(n) ? 1 : 0)}"))
                : "Выходы: (пусто)");

            var inputs = _plc.InputNames.ToList();
            lines.Add(inputs.Count > 0
                ? "Входы: " + string.Join(", ", inputs.Select(n => $"{n}={(_plc.GetInput(n) ? 1 : 0)}"))
                : "Входы: (пусто)");

            var regs = _plc.RegisterNames.ToList();
            lines.Add(regs.Count > 0
                ? "Регистры: " + string.Join(", ", regs.Select(n => $"{n}={_plc.GetRegister(n)}"))
                : "Регистры: (пусто)");

            StatusText.Text = "ПЛК: " + (outputs.Count + inputs.Count + regs.Count) + " сигналов";
            AppendOutput(string.Join("\n", lines));
        }

        /// <summary>
        /// CAM по слоям: траектория фрезы по 3D-модели ячейки
        /// (MeshSlicer + LayerCamToolpath). Параметры по умолчанию:
        /// шаг по Z 2 мм, шаг контура 2 мм, безопасная высота 10 мм, радиус 0.
        /// </summary>
        private void BuildLayerCam()
        {
            var model = _workcellObjects.FirstOrDefault(o =>
                o.Type == WorkcellType.ImportedMesh && o.CollisionMesh != null);
            if (model == null)
            {
                StatusText.Text = "CAM: нет загруженной 3D-модели (импортируйте STL/OBJ/glTF)";
                AppendOutput(StatusText.Text);
                return;
            }

            BuildLayerCamCore(model, new CamLayerParams());
        }

        /// <summary>
        /// CAM с диалогом параметров: выбор 3D-модели и параметров реза.
        /// Вызывается командой CAMLAYERS из ленты.
        /// </summary>
        private void RunCamDialog()
        {
            var models = _workcellObjects
                .Where(o => o.Type == WorkcellType.ImportedMesh && o.CollisionMesh != null)
                .ToList();
            if (models.Count == 0)
            {
                StatusText.Text = "CAM: нет загруженной 3D-модели (импортируйте STL/OBJ/glTF)";
                AppendOutput(StatusText.Text);
                return;
            }

            var dlg = new CamParamsDialog(models) { Owner = this };
            if (dlg.ShowDialog() != true) return;

            BuildLayerCamCore(dlg.SelectedModel!, dlg.Params);
        }

        /// <summary>Ядро построения CAM-траектории по слоям для конкретной модели.</summary>
        private void BuildLayerCamCore(WorkcellObject model, CamLayerParams p)
        {
            // Тот же сдвиг в мировые координаты, что и при импорте визуала модели.
            var b = MeshGeometryHelper.ComputeBounds(model.CollisionMesh);
            double dx = model.X - (b.MinX + b.MaxX) * 0.5;
            double dy = -(model.Y + (b.MinY + b.MaxY) * 0.5);
            double dz = model.Z - b.MinZ;

            var meshData = MeshDataConverter.FromMeshGeometry3D(model.CollisionMesh);
            var worldPos = new float[meshData.Positions.Length];
            for (int i = 0; i + 2 < meshData.Positions.Length; i += 3)
            {
                worldPos[i] = meshData.Positions[i] + (float)dx;
                worldPos[i + 1] = meshData.Positions[i + 1] + (float)dy;
                worldPos[i + 2] = meshData.Positions[i + 2] + (float)dz;
            }
            var worldMesh = new MeshData { Positions = worldPos, Indices = meshData.Indices };

            worldMesh.GetBounds(out _, out _, out float minZ, out _, out _, out float maxZ);
            var traj = LayerCamToolpath.Build(worldMesh, minZ, maxZ, p.StepZ, p.ContourStep,
                p.SafeZ, p.ToolRadius, p.ClimbCut);

            if (traj.Count == 0)
            {
                StatusText.Text = "CAM: пустая траектория (проверьте модель)";
                AppendOutput(StatusText.Text);
                return;
            }

            // Отрисовка траектории трубками в 3D-сцене (Y инвертируется, как и для модели).
            CamOverlay3D.Children.Clear();
            var mat = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(255, 150, 40)));
            for (int i = 1; i < traj.Count; i++)
            {
                var a = traj[i - 1];
                var c = traj[i];
                AddTube(CamOverlay3D,
                    CadToScene3D(a.X, a.Y, a.Z),
                    CadToScene3D(c.X, c.Y, c.Z),
                    1.5, 4, mat);
            }

            StatusText.Text = $"CAM: {traj.Count} точек, слои {minZ:F0}…{maxZ:F0} мм (шаг {p.StepZ} мм)";
            AppendOutput(StatusText.Text);
        }

        /// <summary>Убрать CAM-визуал из 3D-сцены.</summary>
        private void RemoveCamVisual()
        {
            CamOverlay3D.Children.Clear();
        }

        private void AddLibraryWorkcell(string kind)
        {
            double bx = _robotBaseCad.X + 500;
            double by = _robotBaseCad.Y;
            WorkcellObject obj = kind switch
            {
                "pedestal" => WorkcellObject.CreateRobotPedestal(bx, by),
                "toolstand" => WorkcellObject.CreateToolStand(bx + 300, by + 200),
                _ => WorkcellObject.CreateTable(bx, by)
            };
            obj.Name = $"{obj.Name} {_workcellObjects.Count + 1}";
            _workcellObjects.Add(obj);
            RebuildWorkcell3D();
            RefreshProjectTree();
            AppendOutput($"Workcell: {obj.Name}");
            StatusText.Text = $"Workcell: {obj.Name}";
        }

        private void AddWorkcellObject(WorkcellType type)
        {
            double bx = _robotBaseCad.X + 500;
            double by = _robotBaseCad.Y;
            WorkcellObject obj = type switch
            {
                WorkcellType.Table => WorkcellObject.CreateTable(bx, by),
                WorkcellType.Fixture => WorkcellObject.CreateFixture(bx + 100, by + 100),
                WorkcellType.Fence => WorkcellObject.CreateFence(bx - 600, by),
                WorkcellType.Conveyor => WorkcellObject.CreateConveyor(bx, by - 400),
                _ => WorkcellObject.CreateTable(bx, by)
            };
            obj.Name = $"{obj.Name} {_workcellObjects.Count + 1}";
            _workcellObjects.Add(obj);
            RebuildWorkcell3D();
            RefreshProjectTree();
            AppendOutput($"Workcell: добавлен {obj.Name}");
            StatusText.Text = $"Workcell: {obj.Name}";
        }

        private void ClearWorkcell()
        {
            _workcellObjects.Clear();
            WorkcellModel3D.Children.Clear();
            RemoveCamVisual();
            RefreshProjectTree();
            AppendOutput("Workcell очищен.");
        }

        private void RebuildWorkcell3D()
        {
            WorkcellModel3D.Children.Clear();
            foreach (var obj in _workcellObjects.Where(o => o.Visible && o.Type != WorkcellType.ImportedMesh))
            {
                var mesh = CreateBoxMesh(obj.SizeX, obj.SizeY, obj.SizeZ);
                var mat = new DiffuseMaterial(new SolidColorBrush(obj.Color));
                var model = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
                var visual = new ModelVisual3D { Content = model };
                visual.Transform = new TranslateTransform3D(
                    obj.X - obj.SizeX * 0.5,
                    -(obj.Y + obj.SizeY * 0.5),
                    obj.Z);
                WorkcellModel3D.Children.Add(visual);
            }
        }

        private static MeshGeometry3D CreateBoxMesh(double sx, double sy, double sz)
        {
            double hx = sx * 0.5, hy = sy * 0.5;
            var mesh = new MeshGeometry3D();
            void Face(Point3D a, Point3D b, Point3D c, Point3D d)
            {
                int i = mesh.Positions.Count;
                mesh.Positions.Add(a); mesh.Positions.Add(b); mesh.Positions.Add(c); mesh.Positions.Add(d);
                mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i + 1); mesh.TriangleIndices.Add(i + 2);
                mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i + 2); mesh.TriangleIndices.Add(i + 3);
            }
            Face(new(hx, hy, sz), new(-hx, hy, sz), new(-hx, -hy, sz), new(hx, -hy, sz));
            Face(new(hx, hy, 0), new(hx, -hy, 0), new(-hx, -hy, 0), new(-hx, hy, 0));
            Face(new(hx, hy, 0), new(hx, hy, sz), new(hx, -hy, sz), new(hx, -hy, 0));
            Face(new(-hx, hy, 0), new(-hx, -hy, 0), new(-hx, -hy, sz), new(-hx, hy, sz));
            Face(new(hx, hy, 0), new(-hx, hy, 0), new(-hx, hy, sz), new(hx, hy, sz));
            Face(new(hx, -hy, 0), new(hx, -hy, sz), new(-hx, -hy, sz), new(-hx, -hy, 0));
            return mesh;
        }

        private void RunCollisionCheck()
        {
            var trajectory = GetTrajectoryPointsForCollision();
            var hits = CollisionDetector.CheckTrajectoryVsObstacles(trajectory, _workcellObjects);
            var fk = RobotKinematics.FkFull(_jointAngles, _currentDh);
            var links = fk.LinkPositions.Select(p => (p.X + _robotBaseCad.X, p.Y + _robotBaseCad.Y, p.Z)).ToList();
            hits.AddRange(CollisionDetector.CheckRobotVsObstacles(links, _workcellObjects));

            // robot ↔ robot
            if (_robotInstances.Count >= 2)
            {
                for (int i = 0; i < _robotInstances.Count; i++)
                {
                    for (int j = i + 1; j < _robotInstances.Count; j++)
                    {
                        var a = _robotInstances[i];
                        var b = _robotInstances[j];
                        var fa = RobotKinematics.FkFull(a.JointAngles, a.Dh).LinkPositions;
                        var fb = RobotKinematics.FkFull(b.JointAngles, b.Dh).LinkPositions;
                        var rr = CoreCollision.CheckRobotVsRobot(
                            fa, a.BaseCad, a.Name, fb, b.BaseCad, b.Name);
                        foreach (var h in rr)
                            hits.Add(new CollisionHit
                            {
                                Step = h.Step,
                                ObjectA = h.Message,
                                ObjectB = "robot↔robot",
                                Point = (h.X, h.Y, h.Z)
                            });
                    }
                }
            }

            if (hits.Count == 0)
            {
                StatusText.Text = "Коллизии: не обнаружены";
                AppendOutput(StatusText.Text);
                return;
            }
            StatusText.Text = $"Коллизии: {hits.Count} точек";
            AppendOutput(StatusText.Text);
            foreach (var h in hits.Take(10))
                AppendOutput($"  шаг {h.Step}: {h.ObjectA} ↔ {h.ObjectB} ({h.Point.X:F0},{h.Point.Y:F0},{h.Point.Z:F0})");
            if (hits.Count > 10)
                AppendOutput($"  ... ещё {hits.Count - 10}");
        }

        private List<AabbObstacle> BuildAabbObstacles()
            => _workcellObjects.Where(o => o.Visible)
                .Select(o => new AabbObstacle(o.Name, o.X, o.Y, o.Z, o.SizeX, o.SizeY, o.SizeZ))
                .ToList();

        /// <summary>
        /// Если программа пуста, но на чертеже есть контур — собрать программу из него.
        ///
        /// Зачем: «Проверка» и «Обойти» работали только с _programWaypoints. Оператор строил
        /// контур, нажимал «Проверка» — и получал «OK» на пустом списке: валидация не видела
        /// ни достижимости, ни коллизий. Тихое «OK» на непроверенной геометрии опаснее отказа.
        /// </summary>
        /// <returns>true, если после вызова есть что проверять.</returns>
        private bool EnsureProgramFromContour()
        {
            if (_programWaypoints.Count > 0) return true;
            if (BuildContourPrimitives().Count == 0) return false;

            BuildProgramFromContour();
            return _programWaypoints.Count > 0;
        }

        private void RunProgramValidation()
        {
            if (!EnsureProgramFromContour())
            {
                StatusText.Text = "Нечего проверять: нет программы и нет контура на чертеже.";
                AppendOutput(StatusText.Text);
                return;
            }
            EnsureMoveOpsFromWaypoints();
            var robot = _currentRobotDef ?? RobotLibrary.Robots.FirstOrDefault()
                ?? new RobotDefinition { Name = "demo", DhParams = _currentDh, JointMin = _jointMinLimits, JointMax = _jointMaxLimits, MaxReachMm = 800 };
            var report = ProgramValidator.Validate(
                _programWaypoints.ToList(),
                _programOperations.ToList(),
                robot,
                BuildAabbObstacles(),
                _jointAngles.ToArray());
            StatusText.Text = "Проверка: " + report.Summary;
            AppendOutput(StatusText.Text);
            foreach (var e in report.Errors.Take(12)) AppendOutput("  ERR " + e);
            foreach (var w in report.Warnings.Take(8)) AppendOutput("  WRN " + w);
            AppendOutput($"  Точек проверено: {_programWaypoints.Count}");
            BuildRobot3D();
        }

        private void RunReplanCollisions()
        {
            if (!EnsureProgramFromContour())
            {
                StatusText.Text = "Обойти: нет программы и нет контура на чертеже.";
                AppendOutput(StatusText.Text);
                return;
            }
            EnsureMoveOpsFromWaypoints();
            if (_programWaypoints.Count == 0)
            {
                StatusText.Text = "Нет точек программы для объезда";
                return;
            }
            var robot = _currentRobotDef ?? RobotLibrary.Robots.FirstOrDefault()
                ?? new RobotDefinition { Name = "demo", DhParams = _currentDh, JointMin = _jointMinLimits, JointMax = _jointMaxLimits, MaxReachMm = 800 };
            var plan = MotionPlanner.ReplanProgram(
                _programWaypoints.ToList(),
                _programOperations.ToList(),
                robot,
                BuildAabbObstacles(),
                _jointAngles.ToArray());
            if (!plan.Ok)
            {
                StatusText.Text = "Обойти: " + plan.Message;
                AppendOutput(StatusText.Text);
                return;
            }
            _programWaypoints.Clear();
            foreach (var wp in plan.ViaWaypoints) _programWaypoints.Add(wp);
            _programOperations.Clear();
            foreach (var op in plan.Operations) _programOperations.Add(op);
            RefreshWaypointsGrid();
            RefreshOperationsGrid();
            SyncProgramToDocument();
            BuildRobot3D();
            StatusText.Text = "Обойти: " + plan.Message;
            AppendOutput(StatusText.Text);
        }

        private void ShowCadDepsStatus()
        {
            var s = ExternalCadConverter.GetDependencyStatus();
            StatusText.Text = s.Summary;
            AppendOutput("CAD deps: " + s.Summary);
            MessageBox.Show(s.Detail, "CAD dependencies", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void SaveWorkcellScene()
        {
            var dlg = new SaveFileDialog { Filter = "KengaCAD cell (*.kengacell)|*.kengacell|JSON (*.json)|*.json", FileName = "cell.kengacell" };
            if (dlg.ShowDialog() != true) return;
            var scene = BuildWorkcellSceneDto();
            scene.Save(dlg.FileName);
            StatusText.Text = "Ячейка сохранена: " + dlg.FileName;
            AppendOutput(StatusText.Text);
        }

        private void LoadWorkcellScene()
        {
            var dlg = new OpenFileDialog { Filter = "KengaCAD cell (*.kengacell;*.json)|*.kengacell;*.json" };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var scene = WorkcellScene.Load(dlg.FileName);
                ApplyWorkcellSceneDto(scene);
                StatusText.Text = "Ячейка загружена: " + dlg.FileName;
                AppendOutput(StatusText.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Ячейка", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private WorkcellScene BuildWorkcellSceneDto()
        {
            var scene = new WorkcellScene { Name = "Cell" };
            foreach (var r in _robotInstances)
            {
                scene.Robots.Add(new WorkcellRobotInstance
                {
                    Id = r.Id,
                    RobotDefinitionId = r.Definition?.Id ?? "demo",
                    DisplayName = r.Name,
                    BaseX = r.BaseCad.X,
                    BaseY = r.BaseCad.Y,
                    BaseZ = r.BaseCad.Z,
                    JointsDeg = r.JointAngles.ToArray()
                });
            }
            foreach (var o in _workcellObjects)
            {
                scene.Obstacles.Add(new WorkcellObstacleDto
                {
                    Id = o.Id,
                    Name = o.Name,
                    Type = o.Type.ToString(),
                    X = o.X, Y = o.Y, Z = o.Z,
                    SizeX = o.SizeX, SizeY = o.SizeY, SizeZ = o.SizeZ,
                    Visible = o.Visible
                });
            }
            if (_programWaypoints.Count > 0)
            {
                scene.Program = new ProgramFileDto
                {
                    Robot = _currentRobotName,
                    Waypoints = _programWaypoints.ToList(),
                    Operations = _programOperations.ToList()
                };
            }
            return scene;
        }

        private void ApplyWorkcellSceneDto(WorkcellScene scene)
        {
            _workcellObjects.Clear();
            foreach (var o in scene.Obstacles)
            {
                var t = Enum.TryParse<WorkcellType>(o.Type, true, out var wt) ? wt : WorkcellType.Table;
                _workcellObjects.Add(new WorkcellObject
                {
                    Id = o.Id,
                    Name = o.Name,
                    Type = t,
                    X = o.X, Y = o.Y, Z = o.Z,
                    SizeX = o.SizeX, SizeY = o.SizeY, SizeZ = o.SizeZ,
                    Visible = o.Visible
                });
            }
            RebuildWorkcell3D();
            if (scene.Robots.Count > 0)
            {
                var first = scene.Robots[0];
                var def = RobotLibrary.FindById(first.RobotDefinitionId);
                if (def != null) LoadRobotPreset(def.DisplayName);
                _robotBaseCad = (first.BaseX, first.BaseY, first.BaseZ);
                if (first.JointsDeg.Length >= 6)
                {
                    Array.Copy(first.JointsDeg, _jointAngles, 6);
                    if (_robotInstances.Count > 0)
                    {
                        Array.Copy(first.JointsDeg, _robotInstances[0].JointAngles, 6);
                        _robotInstances[0].BaseCad = _robotBaseCad;
                    }
                }
            }
            if (scene.Program != null)
            {
                _programWaypoints.Clear();
                foreach (var w in scene.Program.Waypoints) _programWaypoints.Add(w);
                _programOperations.Clear();
                foreach (var op in scene.Program.Operations) _programOperations.Add(op);
                RefreshWaypointsGrid();
                RefreshOperationsGrid();
                SyncProgramToDocument();
            }
            BuildRobot3D();
            SyncScene3D();
        }

        private async void ShopFtpList_Click(object sender, RoutedEventArgs e)
        {
            var p = BuildShopProfile();
            if (string.IsNullOrWhiteSpace(p.Host))
            {
                MessageBox.Show("Укажите IP контроллера.", "Цех", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            ShopStatusText.Text = $"FTP list → {p.Host}…";
            var (ok, msg, files) = await FtpProgramUploader.ListAsync(p);
            ShopStatusText.Text = msg;
            AppendOutput(msg);
            if (ok && files.Count > 0)
                AppendOutput("  " + string.Join(", ", files.Take(30)) + (files.Count > 30 ? "…" : ""));
            MessageBox.Show(ok ? msg + "\n\n" + string.Join("\n", files.Take(40)) : msg,
                ok ? "FTP список" : "Ошибка", MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private async void ShopFtpDownload_Click(object sender, RoutedEventArgs e)
        {
            var p = BuildShopProfile();
            if (string.IsNullOrWhiteSpace(p.Host))
            {
                MessageBox.Show("Укажите IP контроллера.", "Цех", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            string remoteName = System.IO.Path.GetFileName(_lastExportPath ?? "KengaCAD_Cell.src");
            var dlg = new SaveFileDialog
            {
                Title = "Куда сохранить файл с контроллера",
                FileName = "from_robot_" + remoteName,
                Filter = "All (*.*)|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            ShopStatusText.Text = $"FTP RETR {remoteName}…";
            var (ok, msg) = await FtpProgramUploader.DownloadAsync(p, remoteName, dlg.FileName);
            ShopStatusText.Text = msg;
            AppendOutput(msg);
            MessageBox.Show(msg, ok ? "Скачано" : "Ошибка FTP", MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void RunSelfCollisionCheck()
        {
            var fk = RobotKinematics.FkFull(_jointAngles, _currentDh);
            var links = fk.LinkPositions;
            var hits = CollisionDetector.CheckRobotSelfCollision(links);
            if (hits.Count == 0)
            {
                StatusText.Text = "Самоколлизия: не обнаружена";
                AppendOutput(StatusText.Text);
                return;
            }
            StatusText.Text = $"Самоколлизия: {hits.Count} пар звеньев";
            AppendOutput(StatusText.Text);
            foreach (var h in hits)
                AppendOutput($"  {h.ObjectA} ↔ {h.ObjectB}");
        }

        private void ShowCycleTime()
        {
            UpdateCycleTimeDisplay();
            StatusText.Text = $"Время цикла: {CycleTimeText.Text}";
            AppendOutput(StatusText.Text);
        }

        private List<(double X, double Y, double Z)> GetTrajectoryPointsForCollision()
        {
            if (_programWaypoints.Count > 0)
                return _programWaypoints.Select(w => (w.X, w.Y, w.Z)).ToList();
            return GetActiveTrajectory().Select(p => (p.X, p.Y, p.Z)).ToList();
        }

        // ===================== GRID FLOOR =====================

        private void BuildGridFloor()
        {
            GridFloor3D.Children.Clear();
            double extent = 1400;
            double step = 50;
            var matMinor = new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(60, 100, 100, 120)));
            var matMajor = new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(100, 120, 120, 150)));
            var matAxisX = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(200, 50, 50)));
            var matAxisY = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(50, 200, 50)));

            for (double v = -extent; v <= extent; v += step)
            {
                bool major = Math.Abs(v % 200) < 1;
                var mat = Math.Abs(v) < 1 ? matAxisY : (major ? matMajor : matMinor);
                double thick = Math.Abs(v) < 1 ? 2 : (major ? 1 : 0.5);
                AddFlatLine(GridFloor3D, new Point3D(v, -extent, 0), new Point3D(v, extent, 0), thick, mat);

                mat = Math.Abs(v) < 1 ? matAxisX : (major ? matMajor : matMinor);
                AddFlatLine(GridFloor3D, new Point3D(-extent, v, 0), new Point3D(extent, v, 0), thick, mat);
            }
        }

        private static void AddFlatLine(ModelVisual3D parent, Point3D from, Point3D to, double width, Material mat)
        {
            var dir = new Vector3D(to.X - from.X, to.Y - from.Y, 0);
            dir.Normalize();
            var perp = new Vector3D(-dir.Y, dir.X, 0);
            double hw = width * 0.5;
            var mesh = new MeshGeometry3D();
            mesh.Positions.Add(new Point3D(from.X + perp.X * hw, from.Y + perp.Y * hw, 0));
            mesh.Positions.Add(new Point3D(from.X - perp.X * hw, from.Y - perp.Y * hw, 0));
            mesh.Positions.Add(new Point3D(to.X - perp.X * hw, to.Y - perp.Y * hw, 0));
            mesh.Positions.Add(new Point3D(to.X + perp.X * hw, to.Y + perp.Y * hw, 0));
            mesh.Normals.Add(new Vector3D(0, 0, 1));
            mesh.Normals.Add(new Vector3D(0, 0, 1));
            mesh.Normals.Add(new Vector3D(0, 0, 1));
            mesh.Normals.Add(new Vector3D(0, 0, 1));
            mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(1); mesh.TriangleIndices.Add(2);
            mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(2); mesh.TriangleIndices.Add(3);
            var model = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
            parent.Children.Add(new ModelVisual3D { Content = model });
        }

        private void SyncScene3D()
        {
            DrawingOverlay3D.Children.Clear();
            var matLine = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0, 255, 100)));
            var matCircle = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(100, 200, 255)));
            var matArc = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(255, 200, 50)));
            var matRect = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(255, 100, 100)));
            var matPoly = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(200, 100, 255)));
            double zw = 0.5;
            double lineW = 2;

            foreach (var ent in _entities)
            {
                if (ent is LineEntity line)
                {
                    AddTube(DrawingOverlay3D,
                        CadToScene3D(line.Start.X, line.Start.Y, zw),
                        CadToScene3D(line.End.X, line.End.Y, zw), lineW, 6, matLine);
                }
                else if (ent is CircleEntity circle)
                {
                    int segs = 48;
                    for (int i = 0; i < segs; i++)
                    {
                        double a1 = 2 * Math.PI * i / segs;
                        double a2 = 2 * Math.PI * (i + 1) / segs;
                        float x1 = (float)(circle.Center.X + circle.Radius * Math.Cos(a1));
                        float y1 = (float)(circle.Center.Y + circle.Radius * Math.Sin(a1));
                        float x2 = (float)(circle.Center.X + circle.Radius * Math.Cos(a2));
                        float y2 = (float)(circle.Center.Y + circle.Radius * Math.Sin(a2));
                        AddTube(DrawingOverlay3D, CadToScene3D(x1, y1, zw), CadToScene3D(x2, y2, zw), lineW, 4, matCircle);
                    }
                }
                else if (ent is ArcEntity arc)
                {
                    int segs = 32;
                    for (int i = 0; i < segs; i++)
                    {
                        double d1 = arc.StartAngle + arc.SweepAngle * i / segs;
                        double d2 = arc.StartAngle + arc.SweepAngle * (i + 1) / segs;
                        double r1 = d1 * Math.PI / 180;
                        double r2 = d2 * Math.PI / 180;
                        float x1 = (float)(arc.Center.X + arc.Radius * Math.Cos(r1));
                        float y1 = (float)(arc.Center.Y + arc.Radius * Math.Sin(r1));
                        float x2 = (float)(arc.Center.X + arc.Radius * Math.Cos(r2));
                        float y2 = (float)(arc.Center.Y + arc.Radius * Math.Sin(r2));
                        AddTube(DrawingOverlay3D, CadToScene3D(x1, y1, zw), CadToScene3D(x2, y2, zw), lineW, 4, matArc);
                    }
                }
                else if (ent is RectangleEntity rect)
                {
                    AddTube(DrawingOverlay3D, CadToScene3D(rect.X0, rect.Y0, zw), CadToScene3D(rect.X1, rect.Y0, zw), lineW, 4, matRect);
                    AddTube(DrawingOverlay3D, CadToScene3D(rect.X1, rect.Y0, zw), CadToScene3D(rect.X1, rect.Y1, zw), lineW, 4, matRect);
                    AddTube(DrawingOverlay3D, CadToScene3D(rect.X1, rect.Y1, zw), CadToScene3D(rect.X0, rect.Y1, zw), lineW, 4, matRect);
                    AddTube(DrawingOverlay3D, CadToScene3D(rect.X0, rect.Y1, zw), CadToScene3D(rect.X0, rect.Y0, zw), lineW, 4, matRect);
                }
                else if (ent is PolylineEntity pl && pl.Points.Count >= 2)
                {
                    for (int i = 0; i < pl.Points.Count - 1; i++)
                    {
                        AddTube(DrawingOverlay3D,
                            CadToScene3D(pl.Points[i].X, pl.Points[i].Y, zw),
                            CadToScene3D(pl.Points[i + 1].X, pl.Points[i + 1].Y, zw),
                            lineW, 4, matPoly);
                    }
                }
            }
        }
    }

    public class ExecutionFrame
    {
        public double[] Joints { get; set; } = new double[RobotKinematics.NumJoints];
        public int? WaypointIndex { get; set; }
        public string? EventMessage { get; set; }

        /// <summary>Момент показа кадра от старта программы, мс (реальное время симуляции).</summary>
        public double TimeMs { get; set; }
    }
}

// ===================== ПАРАМЕТРИЧЕСКИЕ ОГРАНИЧЕНИЯ =====================

/// <summary>
/// Расширения MainWindow для работы с параметрическими ограничениями.
/// </summary>
public static class MainWindowConstraintExtensions
{
    // Методы будут добавлены в partial class MainWindow
}
