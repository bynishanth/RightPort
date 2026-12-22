using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RightPort.App.Controls;
using RightPort.App.Services;
using RightPort.Core.Models;
using RightPort.Core.Services;

namespace RightPort.App.ViewModels;

public enum NavSection
{
    Overview,
    Devices,
    PortMap,
    ConnectionLab,
    SpeedTest,
    Estimator,
    History,
    Settings
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly AppRuntimeServices _services;
    private readonly DispatcherTimer _debounceTimer;
    private readonly Dictionary<string, UsbDeviceInfo> _previousConnected = new(StringComparer.OrdinalIgnoreCase);
    private bool _isInitialScanDone;
    private bool _pendingArrival;

    public AppRuntimeServices Services => _services;

    public event Action<NotificationToastModel>? ToastRequested;
    public event Action<string>? PortFinderRequested;
    public event Action<bool>? WidgetVisibilityChanged;
    public event Action? ExitRequested;

    [ObservableProperty] private NavSection _selectedSection = NavSection.Overview;
    [ObservableProperty] private string _machineName = "Windows PC";
    [ObservableProperty] private string _statusHeadline = "Checking USB connections…";
    [ObservableProperty] private string _statusSubtitle = "Scanning host controllers and hubs";
    [ObservableProperty] private NotificationSeverity _overallSeverity = NotificationSeverity.Grey;
    [ObservableProperty] private int _connectedCount;
    [ObservableProperty] private int _issueCount;
    [ObservableProperty] private bool _hasUsb4;
    [ObservableProperty] private bool _isScanning;
    [ObservableProperty] private bool _isDarkTheme = true;
    [ObservableProperty] private bool _isSilentMode;
    [ObservableProperty] private bool _isGamingMode;
    [ObservableProperty] private bool _isMonitoringPaused;
    [ObservableProperty] private bool _showWidget;
    [ObservableProperty] private bool _reducedMotion;
    [ObservableProperty] private string _traySummary = "Monitoring USB";
    [ObservableProperty] private string? _hotkeyStatusMessage;
    [ObservableProperty] private string _bannerMessage = "";
    [ObservableProperty] private bool _hasBanner;

    // Live Data Collections
    public ObservableCollection<UsbDeviceInfo> ConnectedDevices { get; } = [];
    public ObservableCollection<UsbDeviceInfo> ExternalDevices { get; } = [];
    public ObservableCollection<UsbDeviceInfo> StorageDevices { get; } = [];
    public ObservableCollection<UsbTopologyNode> TopologyRoots { get; } = [];
    public ObservableCollection<PhysicalPortDescriptor> LogicalPorts { get; } = [];
    public ObservableCollection<PortMapEntry> SavedPortMappings { get; } = [];
    public ObservableCollection<MappedPortVisualItem> VisualPorts { get; } = [];
    public ObservableCollection<PhysicalPortDescriptor> UnmappedPorts { get; } = [];
    public ObservableCollection<ConnectionEventRecord> HistoryEvents { get; } = [];
    public ObservableCollection<BenchmarkRecord> BenchmarkHistory { get; } = [];
    public ObservableCollection<DeviceProfileRecord> DeviceProfiles { get; } = [];
    public ObservableCollection<StabilityReport> StabilityReports { get; } = [];

    // Selected items & view state
    [ObservableProperty] private UsbDeviceInfo? _selectedDevice;
    [ObservableProperty] private string _customDeviceNameDraft = "";
    [ObservableProperty] private PortMemoryRecommendation? _selectedDeviceMemory;
    [ObservableProperty] private bool _showInternalDevices;
    [ObservableProperty] private string _historySearchText = "";
    [ObservableProperty] private WeeklyUsbReport? _weeklyReport;

    // Port Map & Wizard
    [ObservableProperty] private PortLayoutKind _selectedPortLayout = PortLayoutKind.Laptop;
    [ObservableProperty] private string? _highlightedPortKey;
    [ObservableProperty] private PortMapEntry? _selectedPortMapping;
    [ObservableProperty] private string _editPortLabel = "";
    [ObservableProperty] private PortSide _editPortSide = PortSide.Left;
    [ObservableProperty] private double _editPortPosition = 0.5;
    [ObservableProperty] private PortConnectorType _editPortConnector = PortConnectorType.UsbA;
    [ObservableProperty] private bool _isWizardActive;
    [ObservableProperty] private int _wizardStep;
    [ObservableProperty] private string _wizardInstruction = "";
    [ObservableProperty] private UsbDeviceInfo? _wizardDetectedDevice;
    [ObservableProperty] private PortSide _wizardSelectedSide = PortSide.Left;
    [ObservableProperty] private double _wizardSelectedPosition = 0.35;
    [ObservableProperty] private string _wizardPortLabel = "Left USB-A";
    [ObservableProperty] private PortConnectorType _wizardConnectorType = PortConnectorType.UsbA;

    // Speed Test
    [ObservableProperty] private UsbDeviceInfo? _benchmarkDevice;
    [ObservableProperty] private BenchmarkPreset _benchmarkPreset = BenchmarkPreset.Quick;
    [ObservableProperty] private string _readTestFilePath = "";
    [ObservableProperty] private bool _allowWriteBenchmark;
    [ObservableProperty] private bool _userConfirmedWriteConsent;
    [ObservableProperty] private string _setupLabelDraft = "Direct connection";
    [ObservableProperty] private string _cableLabelDraft = "";
    [ObservableProperty] private bool _isBenchmarkRunning;
    [ObservableProperty] private string _benchmarkPhase = "Ready (read-only default)";
    [ObservableProperty] private double _benchmarkPercent;
    [ObservableProperty] private double _benchmarkCurrentMBps;
    [ObservableProperty] private double _benchmarkAvgMBps;
    [ObservableProperty] private double _benchmarkPeakMBps;
    [ObservableProperty] private BenchmarkRecord? _latestBenchmarkResult;
    public ObservableCollection<double> LiveBenchmarkSamples { get; } = [];
    private CancellationTokenSource? _benchmarkCts;

    // Connection Lab
    [ObservableProperty] private LabComparisonResult? _labComparison;
    [ObservableProperty] private UsbDeviceInfo? _labSelectedDevice;

    // Transfer Estimator
    [ObservableProperty] private double _estimatorSizeGb = 100;
    [ObservableProperty] private int _estimatorFileCount = 1;
    [ObservableProperty] private UsbDeviceInfo? _estimatorTargetDevice;
    [ObservableProperty] private double? _estimatorSourceReadCapMBps;
    [ObservableProperty] private TransferEstimateResult? _estimateResult;

    // Settings mirrors
    [ObservableProperty] private bool _notificationsEnabled = true;
    [ObservableProperty] private bool _onlyMeaningfulWarnings = true;
    [ObservableProperty] private int _notificationDurationSeconds = 7;
    [ObservableProperty] private bool _connectionLoggingEnabled = true;
    [ObservableProperty] private bool _launchAtStartup;
    [ObservableProperty] private bool _minimizeToTrayOnClose = true;
    [ObservableProperty] private bool _widgetAlwaysOnTop = true;
    [ObservableProperty] private bool _widgetAutoHideInactive = true;
    [ObservableProperty] private double _widgetOpacity = 0.94;
    [ObservableProperty] private bool _globalHotkeyEnabled = true;
    [ObservableProperty] private string _globalHotkeyGesture = "Ctrl+Shift+U";

    public MainViewModel(AppRuntimeServices services)
    {
        _services = services;
        LoadSettingsIntoProps();

        _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
        _debounceTimer.Tick += async (_, _) =>
        {
            _debounceTimer.Stop();
            await RefreshHardwareAsync(triggeredByEvent: true, wasArrival: _pendingArrival);
            _pendingArrival = false;
        };

        _services.EventMonitor.DeviceChanged += (_, args) =>
        {
            if (IsMonitoringPaused) return;
            _pendingArrival |= args.IsArrival;
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                _debounceTimer.Stop();
                _debounceTimer.Start();
            });
        };
    }

    public async Task StartAsync()
    {
        ReloadDatabaseViews();
        await RefreshHardwareAsync(triggeredByEvent: false, wasArrival: false);
        _services.EventMonitor.Start();
        RecalculateEstimate();
    }

    private void LoadSettingsIntoProps()
    {
        var s = _services.Settings;
        IsDarkTheme = s.IsDarkTheme;
        IsSilentMode = s.SilentMode;
        IsGamingMode = s.GamingMode;
        IsMonitoringPaused = s.PauseMonitoring;
        ShowWidget = s.ShowActivityWidget;
        ReducedMotion = s.ReducedMotion;
        SelectedPortLayout = s.PortLayout;
        NotificationsEnabled = s.NotificationsEnabled;
        OnlyMeaningfulWarnings = s.OnlyMeaningfulWarnings;
        NotificationDurationSeconds = s.NotificationDurationSeconds;
        ConnectionLoggingEnabled = s.ConnectionLoggingEnabled;
        LaunchAtStartup = _services.StartupService.IsEnabled();
        MinimizeToTrayOnClose = s.MinimizeToTrayOnClose;
        WidgetAlwaysOnTop = s.WidgetAlwaysOnTop;
        WidgetAutoHideInactive = s.WidgetAutoHideInactive;
        WidgetOpacity = s.WidgetOpacity;
        GlobalHotkeyEnabled = s.GlobalHotkeyEnabled;
        GlobalHotkeyGesture = s.GlobalHotkeyGesture;
    }

    public void PersistSettings()
    {
        var s = _services.Settings;
        s.IsDarkTheme = IsDarkTheme;
        s.SilentMode = IsSilentMode;
        s.GamingMode = IsGamingMode;
        s.PauseMonitoring = IsMonitoringPaused;
        s.ShowActivityWidget = ShowWidget;
        s.ReducedMotion = ReducedMotion;
        s.PortLayout = SelectedPortLayout;
        s.NotificationsEnabled = NotificationsEnabled;
        s.OnlyMeaningfulWarnings = OnlyMeaningfulWarnings;
        s.NotificationDurationSeconds = Math.Clamp(NotificationDurationSeconds, 3, 25);
        s.ConnectionLoggingEnabled = ConnectionLoggingEnabled;
        s.LaunchAtStartup = LaunchAtStartup;
        s.MinimizeToTrayOnClose = MinimizeToTrayOnClose;
        s.WidgetAlwaysOnTop = WidgetAlwaysOnTop;
        s.WidgetAutoHideInactive = WidgetAutoHideInactive;
        s.WidgetOpacity = Math.Clamp(WidgetOpacity, 0.35, 1.0);
        s.GlobalHotkeyEnabled = GlobalHotkeyEnabled;
        s.GlobalHotkeyGesture = GlobalHotkeyGesture;
        _services.SaveSettings();
    }

    partial void OnIsDarkThemeChanged(bool value) { ThemeService.ApplyTheme(value); PersistSettings(); }
    partial void OnIsSilentModeChanged(bool value) => PersistSettings();
    partial void OnIsGamingModeChanged(bool value) => PersistSettings();
    partial void OnIsMonitoringPausedChanged(bool value) => PersistSettings();
    partial void OnReducedMotionChanged(bool value) => PersistSettings();
    partial void OnShowWidgetChanged(bool value) { PersistSettings(); WidgetVisibilityChanged?.Invoke(value); }
    partial void OnSelectedPortLayoutChanged(PortLayoutKind value) => PersistSettings();
    partial void OnNotificationsEnabledChanged(bool value) => PersistSettings();
    partial void OnOnlyMeaningfulWarningsChanged(bool value) => PersistSettings();
    partial void OnNotificationDurationSecondsChanged(int value) => PersistSettings();
    partial void OnConnectionLoggingEnabledChanged(bool value) => PersistSettings();
    partial void OnMinimizeToTrayOnCloseChanged(bool value) => PersistSettings();
    partial void OnWidgetAlwaysOnTopChanged(bool value) => PersistSettings();
    partial void OnWidgetAutoHideInactiveChanged(bool value) => PersistSettings();
    partial void OnWidgetOpacityChanged(double value) => PersistSettings();
    partial void OnHistorySearchTextChanged(string value) => ReloadHistory();
    partial void OnEstimatorSizeGbChanged(double value) => RecalculateEstimate();
    partial void OnEstimatorFileCountChanged(int value) => RecalculateEstimate();
    partial void OnEstimatorTargetDeviceChanged(UsbDeviceInfo? value) => RecalculateEstimate();
    partial void OnEstimatorSourceReadCapMBpsChanged(double? value) => RecalculateEstimate();
    partial void OnLabSelectedDeviceChanged(UsbDeviceInfo? value) => RefreshLabComparison();
    partial void OnShowInternalDevicesChanged(bool value) => RefreshDeviceLists();

    partial void OnSelectedDeviceChanged(UsbDeviceInfo? value)
    {
        CustomDeviceNameDraft = value?.CustomName ?? "";
        if (value != null)
        {
            var labels = SavedPortMappings.ToDictionary(p => p.PhysicalPortKey, p => p.Label, StringComparer.OrdinalIgnoreCase);
            SelectedDeviceMemory = _services.PortMemory.BuildRecommendation(
                value.IdentityKey, HistoryEvents.ToList(), BenchmarkHistory.ToList(), labels);
        }
        else
        {
            SelectedDeviceMemory = null;
        }
    }

    [RelayCommand]
    public void Navigate(string section)
    {
        if (Enum.TryParse<NavSection>(section, true, out var target))
            SelectedSection = target;
    }

    [RelayCommand]
    public async Task RefreshNowAsync() =>
        await RefreshHardwareAsync(triggeredByEvent: false, wasArrival: false);

    public async Task RefreshHardwareAsync(bool triggeredByEvent, bool wasArrival)
    {
        if (IsScanning) return;
        IsScanning = true;
        try
        {
            var snapshot = await _services.Enumerator.EnumerateAsync();
            MachineName = snapshot.MachineDisplayName;
            HasUsb4 = snapshot.HasUsb4Controller;

            var portLabels = SavedPortMappings.ToDictionary(p => p.PhysicalPortKey, p => p.Label, StringComparer.OrdinalIgnoreCase);
            var profiles = _services.Database.GetDeviceProfiles().ToDictionary(p => p.IdentityKey, StringComparer.OrdinalIgnoreCase);
            var allEvents = _services.Database.GetConnectionEvents(limit: 1000);
            var allBenches = _services.Database.GetBenchmarks();
            var stability = _services.StabilityAnalyzer.Analyze(allEvents, DateTimeOffset.UtcNow);
            var stabMap = stability.ToDictionary(s => s.DeviceIdentityKey, StringComparer.OrdinalIgnoreCase);

            var eventsToLog = new List<ConnectionEventRecord>();
            var newMap = new Dictionary<string, UsbDeviceInfo>(StringComparer.OrdinalIgnoreCase);

            foreach (var d in snapshot.Devices)
            {
                if (profiles.TryGetValue(d.IdentityKey, out var prof))
                    d.CustomName = prof.CustomName;
                if (portLabels.TryGetValue(d.PhysicalPortKey, out var lbl))
                    d.PhysicalPortLabel = lbl;

                var mem = _services.PortMemory.BuildRecommendation(d.IdentityKey, allEvents, allBenches, portLabels);
                d.BestObservedSpeed = mem.BestNegotiatedSpeed == UsbSpeedCategory.Unknown ? null : mem.BestNegotiatedSpeed;
                d.BestObservedPortKey = mem.BestNegotiatedPortKey;
                d.BestObservedPortLabel = mem.BestNegotiatedPortLabel;
                d.BestMeasuredReadMBps = mem.BestMeasuredReadMBps;
                var devBench = allBenches.Where(b => b.DeviceIdentityKey == d.IdentityKey).ToList();
                d.BestMeasuredWriteMBps = devBench.Where(b => b.WriteAvgMBps.HasValue).Select(b => b.WriteAvgMBps).DefaultIfEmpty().Max();

                stabMap.TryGetValue(d.IdentityKey, out var devStab);
                d.LatestDiagnosis = _services.BottleneckEngine.Analyze(d, mem, devStab, mem.BestMeasuredReadMBps);
                newMap[d.IdentityKey] = d;

                // Arrival tracking & smart notifications
                bool isNewArrival = _isInitialScanDone && !_previousConnected.ContainsKey(d.IdentityKey);
                if (isNewArrival || !_isInitialScanDone)
                {
                    if (ConnectionLoggingEnabled && !d.IsInternalDevice)
                    {
                        bool downgrade = d.LatestDiagnosis.OverallSeverity >= NotificationSeverity.Amber &&
                                         d.LatestDiagnosis.Findings.Any(f => f.Code is "SS_DEVICE_AT_USB2" or "USB2_PORT_LIMIT" or "UPSTREAM_HUB_LIMIT" or "SLOWER_THAN_BEST_HISTORY");
                        eventsToLog.Add(new ConnectionEventRecord
                        {
                            DeviceIdentityKey = d.IdentityKey,
                            DeviceName = d.EffectiveName,
                            Category = d.Category,
                            EventType = downgrade ? "Downgrade" : "Connected",
                            PhysicalPortKey = d.PhysicalPortKey,
                            LogicalPortKey = d.LogicalPortKey,
                            PortLabel = d.PhysicalPortLabel ?? d.LocationInfo,
                            NegotiatedSpeed = d.NegotiatedSpeed,
                            DeviceCapability = d.DeviceMaxCapability,
                            HubDepth = d.HubDepth,
                            ParentHubName = d.ParentHubName,
                            DriveLetter = d.PrimaryDriveLetter,
                            Severity = d.LatestDiagnosis.OverallSeverity,
                            Summary = d.LatestDiagnosis.ShortSummary,
                            Timestamp = DateTimeOffset.UtcNow
                        });

                        int existingCount = profiles.TryGetValue(d.IdentityKey, out var existingP) ? existingP.ConnectionCount : 0;
                        _services.Database.UpsertDeviceProfile(new DeviceProfileRecord
                        {
                            IdentityKey = d.IdentityKey,
                            DefaultName = d.DisplayName,
                            CustomName = d.CustomName,
                            Manufacturer = d.Manufacturer,
                            VendorId = d.VendorId,
                            ProductId = d.ProductId,
                            Category = d.Category,
                            HasUniqueSerial = d.HasUniqueSerial,
                            IsIdentityAmbiguous = d.IsIdentityAmbiguous,
                            FirstConnectedAt = existingP?.FirstConnectedAt ?? DateTimeOffset.UtcNow,
                            LastConnectedAt = DateTimeOffset.UtcNow,
                            HighestObservedSpeed = (UsbSpeedCategory)Math.Max((int)(existingP?.HighestObservedSpeed ?? UsbSpeedCategory.Unknown), (int)d.NegotiatedSpeed),
                            HighestReportedCapability = (UsbSpeedCategory)Math.Max((int)(existingP?.HighestReportedCapability ?? UsbSpeedCategory.Unknown), (int)d.DeviceMaxCapability),
                            BestObservedPortKey = d.NegotiatedSpeed >= (existingP?.HighestObservedSpeed ?? UsbSpeedCategory.Unknown) ? d.PhysicalPortKey : existingP?.BestObservedPortKey,
                            BestMeasuredPortKey = existingP?.BestMeasuredPortKey,
                            BestMeasuredReadMBps = existingP?.BestMeasuredReadMBps,
                            BestMeasuredWriteMBps = existingP?.BestMeasuredWriteMBps,
                            ConnectionCount = existingCount + 1,
                            DisconnectCount = existingP?.DisconnectCount ?? 0,
                            UnexpectedDisconnectCount = existingP?.UnexpectedDisconnectCount ?? 0
                        });
                    }

                    if (isNewArrival && triggeredByEvent)
                    {
                        var toast = _services.NotificationPolicy.Evaluate(d, d.LatestDiagnosis, _services.Settings, DateTimeOffset.UtcNow);
                        if (toast != null)
                            ToastRequested?.Invoke(toast);

                        if (IsWizardActive && WizardStep == 1 && !d.IsInternalDevice)
                        {
                            WizardDetectedDevice = d;
                            WizardStep = 2;
                            WizardInstruction = $"Detected \"{d.EffectiveName}\" ({UsbSpeedClassifier.ToShortName(d.NegotiatedSpeed)}). Select which physical position on your {SelectedPortLayout} you plugged it into.";
                        }
                    }
                }
            }

            // Removal tracking (detect unexpected disconnects for storage drives not safely ejected)
            if (_isInitialScanDone && ConnectionLoggingEnabled)
            {
                foreach (var (oldKey, oldDev) in _previousConnected)
                {
                    if (!newMap.ContainsKey(oldKey) && !oldDev.IsInternalDevice)
                    {
                        bool unexpected = oldDev.IsStorageDevice && oldDev.SafeRemovalRequired;
                        eventsToLog.Add(new ConnectionEventRecord
                        {
                            DeviceIdentityKey = oldDev.IdentityKey,
                            DeviceName = oldDev.EffectiveName,
                            Category = oldDev.Category,
                            EventType = unexpected ? "UnexpectedDisconnect" : "Disconnected",
                            PhysicalPortKey = oldDev.PhysicalPortKey,
                            LogicalPortKey = oldDev.LogicalPortKey,
                            PortLabel = oldDev.PhysicalPortLabel ?? oldDev.LocationInfo,
                            NegotiatedSpeed = oldDev.NegotiatedSpeed,
                            DeviceCapability = oldDev.DeviceMaxCapability,
                            HubDepth = oldDev.HubDepth,
                            Severity = unexpected ? NotificationSeverity.Amber : NotificationSeverity.Grey,
                            Summary = unexpected ? "Removed without Safe Eject." : "Device disconnected.",
                            Timestamp = DateTimeOffset.UtcNow
                        });
                    }
                }
            }

            if (eventsToLog.Count > 0)
                _services.Database.AddConnectionEvents(eventsToLog);

            _previousConnected.Clear();
            foreach (var kv in newMap) _previousConnected[kv.Key] = kv.Value;
            _isInitialScanDone = true;

            // Update ObservableCollections
            ConnectedDevices.Clear();
            foreach (var d in snapshot.Devices.OrderByDescending(x => x.IsStorageDevice).ThenBy(x => x.IsInternalDevice).ThenBy(x => x.EffectiveName))
                ConnectedDevices.Add(d);

            RefreshDeviceLists();

            TopologyRoots.Clear();
            foreach (var root in snapshot.Controllers) TopologyRoots.Add(root);

            LogicalPorts.Clear();
            foreach (var lp in snapshot.LogicalPorts) LogicalPorts.Add(lp);

            // Auto-select sensible default storage device for Benchmark, Lab, and Estimator
            if (BenchmarkDevice == null || !StorageDevices.Any(x => x.IdentityKey == BenchmarkDevice.IdentityKey))
                BenchmarkDevice = StorageDevices.FirstOrDefault();
            if (LabSelectedDevice == null || !StorageDevices.Any(x => x.IdentityKey == LabSelectedDevice.IdentityKey))
                LabSelectedDevice = StorageDevices.FirstOrDefault();
            if (EstimatorTargetDevice == null || !StorageDevices.Any(x => x.IdentityKey == EstimatorTargetDevice.IdentityKey))
                EstimatorTargetDevice = StorageDevices.FirstOrDefault();
            if (SelectedDevice == null || !ConnectedDevices.Any(x => x.IdentityKey == SelectedDevice.IdentityKey))
                SelectedDevice = StorageDevices.FirstOrDefault() ?? ExternalDevices.FirstOrDefault() ?? ConnectedDevices.FirstOrDefault();

            ReloadDatabaseViews();
            RebuildVisualPortMap();
            UpdateHeroStatus();
            RefreshLabComparison();
            RecalculateEstimate();

            // Delayed re-scan on arrival so newly mounted storage volumes finish assigning drive letters
            if (wasArrival && !snapshot.Devices.Any(d => d.Category is UsbDeviceCategory.ExternalHdd or UsbDeviceCategory.ExternalSsd && d.Volumes.Count > 0))
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(1800);
                    Application.Current?.Dispatcher.BeginInvoke(async () => await RefreshHardwareAsync(false, false));
                });
            }
        }
        catch (Exception ex)
        {
            ShowBanner($"Hardware scan warning: {ex.Message}");
        }
        finally
        {
            IsScanning = false;
        }
    }

    private void RefreshDeviceLists()
    {
        ExternalDevices.Clear();
        StorageDevices.Clear();
        foreach (var d in ConnectedDevices)
        {
            if (ShowInternalDevices || !d.IsInternalDevice)
                ExternalDevices.Add(d);
            if (d.IsStorageDevice)
                StorageDevices.Add(d);
        }
        ConnectedCount = ExternalDevices.Count;
        IssueCount = ExternalDevices.Count(d => d.LatestDiagnosis?.OverallSeverity >= NotificationSeverity.Amber);
    }

    private void UpdateHeroStatus()
    {
        var flagged = ExternalDevices
            .Where(d => d.LatestDiagnosis?.OverallSeverity >= NotificationSeverity.Amber)
            .OrderByDescending(d => d.LatestDiagnosis!.OverallSeverity)
            .FirstOrDefault();

        if (flagged != null)
        {
            OverallSeverity = flagged.LatestDiagnosis!.OverallSeverity;
            StatusHeadline = $"{flagged.EffectiveName}: {flagged.LatestDiagnosis.Headline}";
            StatusSubtitle = flagged.LatestDiagnosis.ShortSummary;
            TraySummary = $"{IssueCount} connection issue(s)";
            return;
        }

        var topStorage = StorageDevices.FirstOrDefault();
        if (topStorage != null && topStorage.NegotiatedSpeed >= UsbSpeedCategory.SuperSpeed)
        {
            OverallSeverity = NotificationSeverity.Green;
            StatusHeadline = "You're getting the best connection";
            StatusSubtitle = $"{topStorage.EffectiveName} is connected at {UsbSpeedClassifier.ToShortName(topStorage.NegotiatedSpeed)}{(topStorage.StorageProtocol == StorageProtocol.Uas ? " (UAS)" : "")} · {topStorage.ConnectionPathLabel}";
            TraySummary = $"{topStorage.EffectiveName}: {UsbSpeedClassifier.ToShortName(topStorage.NegotiatedSpeed)}";
            return;
        }

        if (ExternalDevices.Count == 0)
        {
            OverallSeverity = NotificationSeverity.Grey;
            StatusHeadline = "No external USB devices connected";
            StatusSubtitle = "Plug in a drive, phone, hub, or accessory — RightPort analyzes it instantly.";
            TraySummary = "Monitoring quietly";
            return;
        }

        OverallSeverity = NotificationSeverity.Blue;
        StatusHeadline = "All connected USB devices look healthy";
        StatusSubtitle = $"{ExternalDevices.Count} device(s) active across {TopologyRoots.Count} host controller(s).";
        TraySummary = $"{ExternalDevices.Count} devices active";
    }

    public void ReloadDatabaseViews()
    {
        SavedPortMappings.Clear();
        foreach (var pm in _services.Database.GetPortMappings()) SavedPortMappings.Add(pm);

        DeviceProfiles.Clear();
        foreach (var dp in _services.Database.GetDeviceProfiles()) DeviceProfiles.Add(dp);

        BenchmarkHistory.Clear();
        foreach (var bm in _services.Database.GetBenchmarks()) BenchmarkHistory.Add(bm);

        ReloadHistory();

        var allEvents = _services.Database.GetConnectionEvents(limit: 2000);
        StabilityReports.Clear();
        foreach (var sr in _services.StabilityAnalyzer.Analyze(allEvents, DateTimeOffset.UtcNow))
            StabilityReports.Add(sr);

        WeeklyReport = _services.WeeklyReports.BuildReport(allEvents, BenchmarkHistory.ToList(), DateTimeOffset.UtcNow);
    }

    private void ReloadHistory()
    {
        HistoryEvents.Clear();
        foreach (var ev in _services.Database.GetConnectionEvents(HistorySearchText, limit: 500))
            HistoryEvents.Add(ev);
    }

    public void RebuildVisualPortMap()
    {
        VisualPorts.Clear();
        UnmappedPorts.Clear();

        var mappedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allEvents = HistoryEvents.ToList();
        var allBenches = BenchmarkHistory.ToList();

        foreach (var entry in SavedPortMappings)
        {
            mappedKeys.Add(entry.PhysicalPortKey);
            foreach (var lk in entry.MergedLogicalPortKeys) mappedKeys.Add(lk);

            var livePort = LogicalPorts.FirstOrDefault(p =>
                string.Equals(p.PhysicalPortKey, entry.PhysicalPortKey, StringComparison.OrdinalIgnoreCase) ||
                entry.MergedLogicalPortKeys.Any(mk => p.LogicalPortKeys.Contains(mk, StringComparer.OrdinalIgnoreCase)));

            var connDev = livePort != null
                ? ConnectedDevices.FirstOrDefault(d => d.IdentityKey == livePort.ConnectedDeviceIdentityKey)
                : ConnectedDevices.FirstOrDefault(d => string.Equals(d.PhysicalPortKey, entry.PhysicalPortKey, StringComparison.OrdinalIgnoreCase));

            double? bestRead = allBenches
                .Where(b => string.Equals(b.PhysicalPortKey, entry.PhysicalPortKey, StringComparison.OrdinalIgnoreCase))
                .Select(b => (double?)b.ReadAvgMBps)
                .DefaultIfEmpty()
                .Max();

            int connCount = allEvents.Count(e =>
                string.Equals(e.PhysicalPortKey, entry.PhysicalPortKey, StringComparison.OrdinalIgnoreCase) &&
                e.EventType is "Connected" or "Downgrade");

            VisualPorts.Add(new MappedPortVisualItem
            {
                PhysicalPortKey = entry.PhysicalPortKey,
                Label = entry.Label,
                Side = entry.Side,
                Position = entry.Position,
                ConnectorType = entry.ConnectorType != PortConnectorType.Unknown ? entry.ConnectorType : (livePort?.IsTypeC == true ? PortConnectorType.UsbC : PortConnectorType.UsbA),
                IsConnected = connDev != null,
                IsRecommended = !string.IsNullOrEmpty(HighlightedPortKey) && string.Equals(HighlightedPortKey, entry.PhysicalPortKey, StringComparison.OrdinalIgnoreCase),
                IsSelected = SelectedPortMapping?.PhysicalPortKey == entry.PhysicalPortKey,
                ConnectedDeviceName = connDev?.EffectiveName ?? "",
                Speed = connDev?.NegotiatedSpeed ?? UsbSpeedCategory.Unknown,
                MaxSpeed = livePort?.HighestCapableSpeed ?? UsbSpeedCategory.Unknown,
                BestReadMBps = bestRead,
                ConnectionCount = connCount
            });
        }

        foreach (var lp in LogicalPorts.Where(p => p.IsUserConnectable))
        {
            if (mappedKeys.Contains(lp.PhysicalPortKey) || lp.LogicalPortKeys.Any(lk => mappedKeys.Contains(lk)))
                continue;
            UnmappedPorts.Add(lp);
        }
    }

    // ---------- Port Map & Guided Wizard ----------
    [RelayCommand]
    public void StartMapWizard()
    {
        IsWizardActive = true;
        WizardStep = 1;
        WizardDetectedDevice = null;
        WizardInstruction = "Plug a USB device (like a flash drive or phone cable) into the port you want to map. For storage drives, always safely eject before unplugging.";
    }

    [RelayCommand]
    public void CancelMapWizard()
    {
        IsWizardActive = false;
        WizardStep = 0;
        WizardDetectedDevice = null;
    }

    [RelayCommand]
    public void UseDeviceForWizard(UsbDeviceInfo? device)
    {
        if (device == null) return;
        WizardDetectedDevice = device;
        WizardConnectorType = device.IsTypeCConnector ? PortConnectorType.UsbC : PortConnectorType.UsbA;
        WizardPortLabel = $"{WizardSelectedSide} {(WizardConnectorType == PortConnectorType.UsbC ? "USB-C" : "USB-A")}";
        WizardStep = 2;
        WizardInstruction = $"Selected \"{device.EffectiveName}\" on logical port #{device.PortNumber}. Pick its physical side, position, and label below.";
    }

    [RelayCommand]
    public void SaveWizardPort()
    {
        if (WizardDetectedDevice == null) return;
        var entry = new PortMapEntry
        {
            PhysicalPortKey = WizardDetectedDevice.PhysicalPortKey,
            Label = string.IsNullOrWhiteSpace(WizardPortLabel) ? $"{WizardSelectedSide} USB" : WizardPortLabel.Trim(),
            Side = WizardSelectedSide,
            Position = Math.Clamp(WizardSelectedPosition, 0.14, 0.86),
            ConnectorType = WizardConnectorType,
            IsExternalHub = WizardDetectedDevice.HubDepth > 0,
            IsUserMapped = true,
            MergedLogicalPortKeys = [WizardDetectedDevice.LogicalPortKey, .. WizardDetectedDevice.CompanionPorts.Select(c => c.NormalizedKey)],
            HighestVerifiedSpeed = UsbSpeedClassifier.ToShortName(WizardDetectedDevice.PortMaxCapability),
            UpdatedAt = DateTimeOffset.UtcNow
        };
        _services.Database.SavePortMapping(entry);
        ReloadDatabaseViews();
        _ = RefreshHardwareAsync(false, false);
        ShowBanner($"Saved mapping: {entry.Label}");
        WizardStep = 1;
        WizardDetectedDevice = null;
        WizardInstruction = "Mapping saved! Safely remove (if storage) and connect to your next port to continue, or click Done.";
    }

    [RelayCommand]
    public void SelectVisualPort(string physicalPortKey)
    {
        SelectedPortMapping = SavedPortMappings.FirstOrDefault(p => string.Equals(p.PhysicalPortKey, physicalPortKey, StringComparison.OrdinalIgnoreCase));
        if (SelectedPortMapping != null)
        {
            EditPortLabel = SelectedPortMapping.Label;
            EditPortSide = SelectedPortMapping.Side;
            EditPortPosition = SelectedPortMapping.Position;
            EditPortConnector = SelectedPortMapping.ConnectorType;
        }
        RebuildVisualPortMap();
    }

    [RelayCommand]
    public void SaveSelectedPortEdit()
    {
        if (SelectedPortMapping == null) return;
        SelectedPortMapping.Label = string.IsNullOrWhiteSpace(EditPortLabel) ? SelectedPortMapping.Label : EditPortLabel.Trim();
        SelectedPortMapping.Side = EditPortSide;
        SelectedPortMapping.Position = Math.Clamp(EditPortPosition, 0.14, 0.86);
        SelectedPortMapping.ConnectorType = EditPortConnector;
        SelectedPortMapping.UpdatedAt = DateTimeOffset.UtcNow;
        _services.Database.SavePortMapping(SelectedPortMapping);
        ReloadDatabaseViews();
        RebuildVisualPortMap();
        ShowBanner($"Updated port \"{SelectedPortMapping.Label}\".");
    }

    [RelayCommand]
    public void DeleteSelectedPortMapping()
    {
        if (SelectedPortMapping == null) return;
        _services.Database.DeletePortMapping(SelectedPortMapping.PhysicalPortKey);
        SelectedPortMapping = null;
        ReloadDatabaseViews();
        RebuildVisualPortMap();
    }

    [RelayCommand]
    public void ResetAllPortMappings()
    {
        _services.Database.ResetAllPortMappings();
        SelectedPortMapping = null;
        HighlightedPortKey = null;
        ReloadDatabaseViews();
        RebuildVisualPortMap();
        ShowBanner("All physical port mappings have been reset.");
    }

    public void FocusRecommendedPort(string portKey)
    {
        HighlightedPortKey = portKey;
        SelectedSection = NavSection.PortMap;
        RebuildVisualPortMap();
        PortFinderRequested?.Invoke(portKey);
    }

    // ---------- Device Actions ----------
    [RelayCommand]
    public void SaveCustomDeviceName()
    {
        if (SelectedDevice == null) return;
        _services.Database.SetCustomDeviceName(SelectedDevice.IdentityKey, CustomDeviceNameDraft);
        SelectedDevice.CustomName = string.IsNullOrWhiteSpace(CustomDeviceNameDraft) ? null : CustomDeviceNameDraft.Trim();
        ShowBanner($"Saved name \"{SelectedDevice.EffectiveName}\".");
        OnPropertyChanged(nameof(SelectedDevice));
    }

    [RelayCommand]
    public async Task SafeEjectDeviceAsync(UsbDeviceInfo? device)
    {
        var target = device ?? SelectedDevice;
        if (target == null) return;
        var res = await _services.SafeEject.RequestSafeEjectAsync(target);
        ShowBanner(res.Message);
        if (res.Success)
            await RefreshHardwareAsync(false, false);
    }

    [RelayCommand]
    public void ForgetDevice(UsbDeviceInfo? device)
    {
        var target = device ?? SelectedDevice;
        if (target == null) return;
        _services.Database.ForgetDevice(target.IdentityKey);
        ReloadDatabaseViews();
        ShowBanner($"Forgot local history for {target.EffectiveName}.");
    }

    // ---------- Benchmarking ----------
    [RelayCommand]
    public async Task RunBenchmarkAsync()
    {
        if (IsBenchmarkRunning || BenchmarkDevice == null) return;

        long testBytes = StorageBenchmarkEngine.GetSizeForPreset(BenchmarkPreset);
        string root = BenchmarkDevice.PrimaryVolume != null ? BenchmarkDevice.PrimaryVolume.DriveLetter + "\\" : "";

        if (AllowWriteBenchmark && !UserConfirmedWriteConsent)
        {
            ShowBanner("Write test blocked: please confirm the SSD/drive write consent checkbox first.");
            return;
        }
        if (!AllowWriteBenchmark && (string.IsNullOrWhiteSpace(ReadTestFilePath) || !File.Exists(ReadTestFilePath)))
        {
            ShowBanner("Select an existing file on the USB drive for safe read-only benchmarking.");
            return;
        }

        IsBenchmarkRunning = true;
        LiveBenchmarkSamples.Clear();
        BenchmarkPercent = 0;
        BenchmarkCurrentMBps = 0;
        BenchmarkAvgMBps = 0;
        BenchmarkPeakMBps = 0;
        _benchmarkCts = new CancellationTokenSource();

        try
        {
            var opts = new BenchmarkOptions
            {
                TargetPath = ReadTestFilePath,
                VolumeRoot = root,
                TestSizeBytes = testBytes,
                Preset = BenchmarkPreset,
                AllowWriteTest = AllowWriteBenchmark,
                UserConfirmedWriteConsent = UserConfirmedWriteConsent,
                PreferUnbufferedIo = true,
                VerifyWrittenData = true,
                SectorSize = BenchmarkDevice.PrimaryVolume?.BytesPerSector ?? 4096
            };

            var progress = new Progress<BenchmarkProgress>(p =>
            {
                BenchmarkPhase = p.Phase;
                BenchmarkPercent = p.PercentComplete;
                BenchmarkCurrentMBps = p.CurrentMBps;
                BenchmarkAvgMBps = p.AverageMBps;
                BenchmarkPeakMBps = p.PeakMBps;
                LiveBenchmarkSamples.Add(p.CurrentMBps);
                OnPropertyChanged(nameof(LiveBenchmarkSamples));
            });

            var result = await _services.BenchmarkEngine.RunAsync(
                BenchmarkDevice, opts, SetupLabelDraft, CableLabelDraft, progress, _benchmarkCts.Token);

            _services.Database.AddBenchmark(result);
            LatestBenchmarkResult = result;
            BenchmarkPhase = $"Done — {result.ReadAvgMBps:F1} MB/s avg read" +
                             (result.WriteAvgMBps.HasValue ? $" · {result.WriteAvgMBps:F1} MB/s avg write" : "");
            ReloadDatabaseViews();
            RefreshLabComparison();
            RecalculateEstimate();
            ShowBanner($"Benchmark saved: {result.ReadAvgMBps:F1} MB/s avg read on {result.SetupLabel}.");
        }
        catch (OperationCanceledException)
        {
            BenchmarkPhase = "Cancelled — temporary files removed.";
            ShowBanner("Benchmark cancelled safely.");
        }
        catch (Exception ex)
        {
            BenchmarkPhase = $"Stopped: {ex.Message}";
            ShowBanner($"Benchmark stopped: {ex.Message}");
        }
        finally
        {
            IsBenchmarkRunning = false;
            _benchmarkCts?.Dispose();
            _benchmarkCts = null;
        }
    }

    [RelayCommand]
    public void CancelBenchmark() => _benchmarkCts?.Cancel();

    public void RefreshLabComparison()
    {
        var dev = LabSelectedDevice;
        var filtered = dev != null
            ? BenchmarkHistory.Where(b => b.DeviceIdentityKey == dev.IdentityKey).ToList()
            : BenchmarkHistory.ToList();
        LabComparison = _services.ConnectionLab.CompareSetups(filtered);
    }

    // ---------- Transfer Estimator ----------
    [RelayCommand]
    public void RecalculateEstimate()
    {
        long bytes = (long)Math.Max(0, EstimatorSizeGb) * 1024L * 1024L * 1024L;
        var dev = EstimatorTargetDevice;
        var devBenches = dev != null
            ? BenchmarkHistory.Where(b => b.DeviceIdentityKey == dev.IdentityKey).ToList()
            : [];
        EstimateResult = _services.Estimator.Estimate(
            bytes,
            Math.Max(1, EstimatorFileCount),
            devBenches,
            EstimatorSourceReadCapMBps is > 0 ? EstimatorSourceReadCapMBps : null,
            dev?.Category ?? UsbDeviceCategory.ExternalHdd);
    }

    public void ApplyPickedPaths(IEnumerable<string> paths)
    {
        try
        {
            var (totalBytes, count) = TransferEstimatorService.InspectSelectionMetadata(paths);
            EstimatorSizeGb = Math.Round(totalBytes / (1024d * 1024d * 1024d), 3);
            EstimatorFileCount = Math.Max(1, count);
            ShowBanner($"Measured selection metadata: {UsbSpeedClassifier.FormatBytes(totalBytes)} across {count:N0} file(s) (contents never read).");
        }
        catch (Exception ex)
        {
            ShowBanner($"Could not inspect selection: {ex.Message}");
        }
    }

    // ---------- Privacy / Maintenance ----------
    [RelayCommand]
    public void ClearHistory()
    {
        _services.Database.ClearHistory();
        ReloadDatabaseViews();
        ShowBanner("Connection history cleared.");
    }

    [RelayCommand]
    public void ToggleSilentMode() => IsSilentMode = !IsSilentMode;

    [RelayCommand]
    public void TogglePauseMonitoring() => IsMonitoringPaused = !IsMonitoringPaused;

    [RelayCommand]
    public void ToggleTheme() => IsDarkTheme = !IsDarkTheme;

    [RelayCommand]
    public void ExitApp() => ExitRequested?.Invoke();

    public void ApplyStartupSetting(bool enabled)
    {
        string? exe = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(exe))
        {
            bool ok = _services.StartupService.SetEnabled(enabled, exe);
            LaunchAtStartup = ok && enabled;
            PersistSettings();
            ShowBanner(ok
                ? (enabled ? "RightPort will launch quietly at Windows sign-in." : "Disabled launch at startup.")
                : "Could not update Windows startup setting.");
        }
    }

    public void ShowBanner(string message)
    {
        BannerMessage = message;
        HasBanner = !string.IsNullOrWhiteSpace(message);
    }

    [RelayCommand]
    public void DismissBanner() => HasBanner = false;

    public void Dispose()
    {
        _debounceTimer.Stop();
        _benchmarkCts?.Cancel();
        _benchmarkCts?.Dispose();
    }
}
