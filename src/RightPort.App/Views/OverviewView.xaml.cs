using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RightPort.App.ViewModels;
using RightPort.Core.Models;

namespace RightPort.App.Views;

public partial class OverviewView : UserControl
{
    public OverviewView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel vm)
            {
                vm.ExternalDevices.CollectionChanged += OnDevicesChanged;
                UpdateEmptyState(vm);
            }
        };
    }

    private void OnDevicesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (DataContext is MainViewModel vm) UpdateEmptyState(vm);
    }

    private void UpdateEmptyState(MainViewModel vm) =>
        EmptyDevicesCard.Visibility = vm.ExternalDevices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void DeviceCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is UsbDeviceInfo dev && DataContext is MainViewModel vm)
        {
            vm.SelectedDevice = dev;
            vm.SelectedSection = NavSection.Devices;
        }
    }
}
