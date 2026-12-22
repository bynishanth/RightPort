using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RightPort.App.Services;
using RightPort.App.ViewModels;
using RightPort.App.Views;
using RightPort.Core.Models;

namespace RightPort.App;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private AppRuntimeServices? _services;
    private MainViewModel? _mainVm;
    private MainWindow? _mainWindow;
    private TrayIconService? _tray;
    private TrayPopupWindow? _trayPopup;
    private ActivityWidgetWindow? _widget;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string? captureDir = ParseArgValue(e.Args, "--capture-shots");
        bool startInTray = e.Args.Contains("--tray", StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrEmpty(captureDir))
        {
            _singleInstanceMutex = new Mutex(true, @"Local\RightPort_SingleInstance_v1", out bool isNew);
            if (!isNew)
            {
                Shutdown(0);
                return;
            }
        }

        string? captureLog = !string.IsNullOrEmpty(captureDir)
            ? Path.Combine(captureDir, "capture.log")
            : null;
        void LogCapture(string msg)
        {
            if (captureLog == null) return;
            try
            {
                Directory.CreateDirectory(captureDir!);
                File.AppendAllText(captureLog, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}{Environment.NewLine}");
            }
            catch { }
        }

        DispatcherUnhandledException += (_, ex) =>
        {
            LogCapture($"DISPATCHER EXCEPTION: {ex.Exception}");
            _mainVm?.ShowBanner($"Unexpected error handled safely: {ex.Exception.Message}");
            ex.Handled = true;
        };

        try
        {
            LogCapture("Creating AppRuntimeServices...");
            _services = new AppRuntimeServices();
            ThemeService.ApplyTheme(_services.Settings.IsDarkTheme);

            LogCapture("Creating MainViewModel...");
            _mainVm = new MainViewModel(_services);
            LogCapture("Creating MainWindow...");
            _mainWindow = new MainWindow(_mainVm);
            MainWindow = _mainWindow;

            LogCapture("Initializing Tray...");
            _tray = new TrayIconService();
            _tray.Initialize();
            _tray.SyncToggleStates(_mainVm.IsSilentMode, _mainVm.IsMonitoringPaused);

            _trayPopup = new TrayPopupWindow(_mainVm);
            _trayPopup.OpenSectionRequested += section =>
            {
                _mainVm.SelectedSection = section;
                _mainWindow.RestoreWindow();
            };

            _widget = new ActivityWidgetWindow(_mainVm);
            if (_mainVm.ShowWidget && string.IsNullOrEmpty(captureDir))
                _widget.Show();

            _tray.LeftClicked += () =>
            {
                if (_trayPopup.IsVisible) _trayPopup.Hide();
                else _trayPopup.ShowNearTray();
            };
            _tray.DoubleClicked += () => _mainWindow.RestoreWindow();
            _tray.MenuCommandRequested += cmd => HandleTrayCommand(cmd);

            _mainVm.PropertyChanged += (_, pe) =>
            {
                if (pe.PropertyName is nameof(MainViewModel.TraySummary))
                    _tray.UpdateTooltip(_mainVm.TraySummary);
                else if (pe.PropertyName is nameof(MainViewModel.IsSilentMode) or nameof(MainViewModel.IsMonitoringPaused))
                    _tray.SyncToggleStates(_mainVm.IsSilentMode, _mainVm.IsMonitoringPaused);
            };

            _mainVm.ToastRequested += toast =>
            {
                var popup = new NotificationPopup(toast, _mainVm.NotificationDurationSeconds, _mainVm.ReducedMotion);
                popup.ShowBestPortRequested += key =>
                {
                    _mainVm.FocusRecommendedPort(key);
                    _mainWindow.RestoreWindow();
                };
                popup.DiagnoseRequested += devId =>
                {
                    var target = _mainVm.ConnectedDevices.FirstOrDefault(d => d.IdentityKey == devId);
                    if (target != null) _mainVm.SelectedDevice = target;
                    _mainVm.SelectedSection = NavSection.Devices;
                    _mainWindow.RestoreWindow();
                };
                popup.Show();
            };

            _mainVm.WidgetVisibilityChanged += show =>
            {
                if (show) _widget.Show();
                else _widget.Hide();
            };

            _mainVm.ExitRequested += ExitCleanly;

            if (!startInTray)
            {
                LogCapture("Showing MainWindow...");
                _mainWindow.Show();
            }

            LogCapture("Calling StartAsync...");
            await _mainVm.StartAsync();
            LogCapture($"StartAsync finished. Devices={_mainVm.ConnectedDevices.Count}, Storage={_mainVm.StorageDevices.Count}, Banner={_mainVm.BannerMessage}");

            if (!string.IsNullOrEmpty(captureDir))
            {
                await CaptureRealScreenshotsAsync(captureDir);
                LogCapture("Screenshots captured. Exiting cleanly.");
                ExitCleanly();
            }
        }
        catch (Exception ex)
        {
            LogCapture($"FATAL STARTUP: {ex}");
            if (!string.IsNullOrEmpty(captureDir))
                ExitCleanly();
            else
                MessageBox.Show($"RightPort encountered a startup issue:\n{ex.Message}", "RightPort", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void HandleTrayCommand(string cmd)
    {
        if (_mainVm == null || _mainWindow == null) return;
        switch (cmd)
        {
            case "Open": _mainWindow.RestoreWindow(); break;
            case "Devices": _mainVm.SelectedSection = NavSection.Devices; _mainWindow.RestoreWindow(); break;
            case "PortMap": _mainVm.SelectedSection = NavSection.PortMap; _mainWindow.RestoreWindow(); break;
            case "SpeedTest": _mainVm.SelectedSection = NavSection.SpeedTest; _mainWindow.RestoreWindow(); break;
            case "Estimator": _mainVm.SelectedSection = NavSection.Estimator; _mainWindow.RestoreWindow(); break;
            case "SafeEject":
                _mainVm.SelectedSection = NavSection.Devices;
                _mainWindow.RestoreWindow();
                var drive = _mainVm.StorageDevices.FirstOrDefault();
                if (drive != null) _ = _mainVm.SafeEjectDeviceAsync(drive);
                break;
            case "ToggleSilent": _mainVm.ToggleSilentMode(); break;
            case "TogglePause": _mainVm.TogglePauseMonitoring(); break;
            case "Settings": _mainVm.SelectedSection = NavSection.Settings; _mainWindow.RestoreWindow(); break;
            case "Exit": ExitCleanly(); break;
        }
    }

    private async Task CaptureRealScreenshotsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        if (_mainWindow == null || _mainVm == null) return;

        async Task Snap(NavSection section, string fileName)
        {
            _mainVm.SelectedSection = section;
            await Task.Delay(250);
            _mainWindow.UpdateLayout();
            RenderElementToPng(_mainWindow, Path.Combine(outDir, fileName));
        }

        await Snap(NavSection.Overview, "01-overview.png");
        await Snap(NavSection.Devices, "02-devices-passport.png");
        await Snap(NavSection.PortMap, "03-port-map.png");
        await Snap(NavSection.ConnectionLab, "04-connection-lab.png");
        await Snap(NavSection.SpeedTest, "05-speed-test.png");
        await Snap(NavSection.Estimator, "06-transfer-estimator.png");
        await Snap(NavSection.History, "07-history-report.png");
        await Snap(NavSection.Settings, "08-settings.png");

        // Also render PulseBar notification popup example using real detected Seagate drive metadata
        var toastSample = new NotificationToastModel
        {
            Severity = NotificationSeverity.Green,
            CategoryLabel = "OPTIMAL CONNECTION",
            DeviceName = _mainVm.StorageDevices.FirstOrDefault()?.EffectiveName ?? "USB Storage Device",
            Facts =
            [
                ("Connection", "SuperSpeed (5 Gbps)"),
                ("Protocol", "UAS (UASPStor)"),
                ("Status", "Best observed connection")
            ],
            Message = "Your device is connected at its fastest recorded speed.",
            ShowBestPortAction = false,
            ShowDiagnoseAction = true
        };
        var popup = new NotificationPopup(toastSample, 10, reducedMotion: true);
        popup.Show();
        await Task.Delay(180);
        popup.UpdateLayout();
        RenderElementToPng(popup, Path.Combine(outDir, "09-notification-popup.png"));
        popup.Close();
    }

    private static void RenderElementToPng(FrameworkElement el, string path)
    {
        if (el is NotificationPopup)
        {
            // Floating transparent-window popup renders cleanly around its own margin at 1:1 DIPs
            int pw = Math.Max(1, (int)Math.Ceiling(el.ActualWidth));
            int ph = Math.Max(1, (int)Math.Ceiling(el.ActualHeight));
            var prtb = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
            prtb.Render(el);
            var penc = new PngBitmapEncoder();
            penc.Frames.Add(BitmapFrame.Create(prtb));
            using var pfs = File.Create(path);
            penc.Save(pfs);
            return;
        }

        // Render MainWindow content explicitly onto the active theme background so PNGs have zero transparent gaps
        var target = el is Window win && win.Content is FrameworkElement content ? content : el;
        int w = Math.Max(1, (int)Math.Ceiling(target.ActualWidth));
        int h = Math.Max(1, (int)Math.Ceiling(target.ActualHeight));
        var bg = (el as Window)?.Background ?? new SolidColorBrush(Color.FromRgb(0x0B, 0x0F, 0x14));

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(target) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top },
                null, new Rect(0, 0, w, h));
        }

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    private static string? ParseArgValue(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }

    private void ExitCleanly()
    {
        _tray?.Dispose();
        _widget?.Close();
        _trayPopup?.Close();
        _mainWindow?.ForceExit();
        _mainVm?.Dispose();
        _services?.Dispose();
        _singleInstanceMutex?.Dispose();
        Shutdown(0);
    }
}
