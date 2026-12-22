using System.Windows;
using RightPort.App.ViewModels;

namespace RightPort.App.Views;

public partial class TrayPopupWindow : Window
{
    public event Action<NavSection>? OpenSectionRequested;

    public TrayPopupWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 8;
            Top = wa.Bottom - ActualHeight - 8;
        };
        Deactivated += (_, _) => Hide();
    }

    public void ShowNearTray()
    {
        Show();
        Activate();
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - ActualWidth - 8;
        Top = wa.Bottom - ActualHeight - 8;
    }

    private void Open_Click(object sender, RoutedEventArgs e) { Hide(); OpenSectionRequested?.Invoke(NavSection.Overview); }
    private void PortMap_Click(object sender, RoutedEventArgs e) { Hide(); OpenSectionRequested?.Invoke(NavSection.PortMap); }
    private void SpeedTest_Click(object sender, RoutedEventArgs e) { Hide(); OpenSectionRequested?.Invoke(NavSection.SpeedTest); }
    private void Estimator_Click(object sender, RoutedEventArgs e) { Hide(); OpenSectionRequested?.Invoke(NavSection.Estimator); }
}
