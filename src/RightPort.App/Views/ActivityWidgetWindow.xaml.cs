using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using RightPort.App.ViewModels;
using RightPort.Core.Services;

namespace RightPort.App.Views;

/// <summary>
/// Optional compact/expanded live USB disk throughput widget.
/// Stops polling PerformanceCounters completely when hidden so idle CPU stays near 0%.
/// Reports true device-level read/write MB/s without pretending to know Explorer transfer ETAs.
/// </summary>
public partial class ActivityWidgetWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _timer;
    private readonly List<double> _readSeries = [];
    private readonly List<double> _writeSeries = [];
    private bool _expanded;

    public ActivityWidgetWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        Topmost = vm.WidgetAlwaysOnTop;
        Opacity = vm.WidgetOpacity;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
        _timer.Tick += (_, _) => SampleTick();

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Topmost = _vm.WidgetAlwaysOnTop;
                Opacity = _vm.WidgetOpacity;
                PositionBottomRight();
                _timer.Start();
            }
            else
            {
                _timer.Stop();
                _vm.Services.DiskThroughput.Reset();
            }
        };
    }

    private void PositionBottomRight()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - Width - 16;
        Top = wa.Bottom - ActualHeight - 16;
    }

    private void SampleTick()
    {
        Topmost = _vm.WidgetAlwaysOnTop;
        Opacity = _vm.WidgetOpacity;
        var drive = _vm.StorageDevices.FirstOrDefault();
        if (drive?.PrimaryVolume == null)
        {
            DeviceLabel.Text = "No USB storage drive";
            ReadText.Text = "0.0 MB/s";
            WriteText.Text = "0.0 MB/s";
            LinkText.Text = "—";
            ActiveText.Text = "Idle";
            return;
        }

        var sample = _vm.Services.DiskThroughput.SampleDisk(drive.PrimaryVolume.DiskNumber, drive.PrimaryVolume.DriveLetter);
        DeviceLabel.Text = $"{drive.EffectiveName} ({drive.PrimaryDriveLetter})";
        ReadText.Text = $"{sample.ReadMBps:F1} MB/s";
        WriteText.Text = $"{sample.WriteMBps:F1} MB/s";
        LinkText.Text = UsbSpeedClassifier.ToShortName(drive.NegotiatedSpeed);
        ActiveText.Text = $"{sample.ActivePercent:F0}% active";

        _readSeries.Add(sample.ReadMBps);
        _writeSeries.Add(sample.WriteMBps);
        if (_readSeries.Count > 36) _readSeries.RemoveAt(0);
        if (_writeSeries.Count > 36) _writeSeries.RemoveAt(0);

        if (_expanded)
        {
            LiveChart.Samples = _readSeries.ToArray();
            LiveChart.SecondarySamples = _writeSeries.ToArray();
        }
    }

    private void ToggleExpand_Click(object sender, RoutedEventArgs e)
    {
        _expanded = !_expanded;
        LiveChart.Visibility = _expanded ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Hide_Click(object sender, RoutedEventArgs e) => _vm.ShowWidget = false;

    private void Window_Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
