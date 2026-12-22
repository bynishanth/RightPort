using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using RightPort.App.Controls;
using RightPort.Core.Models;

namespace RightPort.App.Views;

public partial class NotificationPopup : Window
{
    private readonly DispatcherTimer _timer;
    private NotificationToastModel? _model;
    private readonly bool _reducedMotion;

    public event Action<string>? ShowBestPortRequested;
    public event Action<string>? DiagnoseRequested;

    public NotificationPopup(NotificationToastModel model, int durationSeconds, bool reducedMotion)
    {
        InitializeComponent();
        _model = model;
        _reducedMotion = reducedMotion;

        var accent = SeverityBrushHelper.GetBrush(model.Severity);
        Dot.Fill = accent;
        CategoryText.Foreground = accent;
        CategoryText.Text = model.CategoryLabel;
        Card.BorderBrush = accent;
        DeviceNameText.Text = model.DeviceName;
        FactsList.ItemsSource = model.Facts.Select(f => new { f.Label, f.Value }).ToList();
        MessageText.Text = model.Message;
        BestPortBtn.Visibility = model.ShowBestPortAction ? Visibility.Visible : Visibility.Collapsed;
        DiagnoseBtn.Visibility = model.ShowDiagnoseAction ? Visibility.Visible : Visibility.Collapsed;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Clamp(durationSeconds, 3, 25)) };
        _timer.Tick += (_, _) => Dismiss();

        Loaded += (_, _) =>
        {
            PositionNearTray();
            if (!_reducedMotion)
            {
                Opacity = 0;
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            }
            _timer.Start();
        };

        MouseEnter += (_, _) => _timer.Stop();
        MouseLeave += (_, _) => _timer.Start();
    }

    private void PositionNearTray()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - ActualWidth - 10;
        Top = wa.Bottom - ActualHeight - 10;
    }

    private void Dismiss()
    {
        _timer.Stop();
        if (_reducedMotion)
        {
            Close();
            return;
        }
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Dismiss();

    private void BestPort_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_model?.RecommendedPortKey))
            ShowBestPortRequested?.Invoke(_model.RecommendedPortKey);
        Dismiss();
    }

    private void Diagnose_Click(object sender, RoutedEventArgs e)
    {
        if (_model != null)
            DiagnoseRequested?.Invoke(_model.DeviceIdentityKey);
        Dismiss();
    }
}
