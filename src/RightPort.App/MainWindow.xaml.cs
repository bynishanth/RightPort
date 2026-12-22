using System.ComponentModel;
using System.Windows;
using RightPort.App.Services;
using RightPort.App.ViewModels;
using RightPort.App.Views;

namespace RightPort.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly GlobalHotkeyService _hotkey = new();
    private bool _allowClose;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;

        // Wire section visibility cleanly
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.SelectedSection))
                SyncVisibleView();
        };
        SyncVisibleView();

        SourceInitialized += (_, _) =>
        {
            _hotkey.Attach(this);
            _hotkey.HotkeyPressed += (_, _) =>
            {
                if (IsVisible && WindowState != WindowState.Minimized)
                    Hide();
                else
                    RestoreWindow();
            };
            ApplyHotkeyFromSettings();
        };
    }

    public void ApplyHotkeyFromSettings()
    {
        if (!_vm.GlobalHotkeyEnabled)
        {
            _hotkey.Unregister();
            _vm.HotkeyStatusMessage = "Global shortcut disabled.";
            return;
        }
        bool ok = _hotkey.Register(_vm.GlobalHotkeyGesture);
        _vm.HotkeyStatusMessage = ok
            ? $"Active global shortcut: {_vm.GlobalHotkeyGesture}"
            : (_hotkey.LastError ?? "Could not register shortcut.");
        _vm.PersistSettings();
    }

    public void RestoreWindow()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    public void ForceExit()
    {
        _allowClose = true;
        _hotkey.Dispose();
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose && _vm?.MinimizeToTrayOnClose == true)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        _hotkey.Dispose();
        base.OnClosing(e);
    }

    private void SyncVisibleView()
    {
        var s = _vm.SelectedSection;
        OverviewHost.Visibility = s == NavSection.Overview ? Visibility.Visible : Visibility.Collapsed;
        DevicesHost.Visibility = s == NavSection.Devices ? Visibility.Visible : Visibility.Collapsed;
        PortMapHost.Visibility = s == NavSection.PortMap ? Visibility.Visible : Visibility.Collapsed;
        ConnectionLabHost.Visibility = s == NavSection.ConnectionLab ? Visibility.Visible : Visibility.Collapsed;
        SpeedTestHost.Visibility = s == NavSection.SpeedTest ? Visibility.Visible : Visibility.Collapsed;
        EstimatorHost.Visibility = s == NavSection.Estimator ? Visibility.Visible : Visibility.Collapsed;
        HistoryHost.Visibility = s == NavSection.History ? Visibility.Visible : Visibility.Collapsed;
        SettingsHost.Visibility = s == NavSection.Settings ? Visibility.Visible : Visibility.Collapsed;
    }
}
