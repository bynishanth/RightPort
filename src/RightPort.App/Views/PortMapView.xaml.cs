using System.Windows.Controls;
using RightPort.App.ViewModels;

namespace RightPort.App.Views;

public partial class PortMapView : UserControl
{
    public PortMapView() => InitializeComponent();

    private void MapCanvas_PortClicked(string portKey)
    {
        if (DataContext is MainViewModel vm)
            vm.SelectVisualPort(portKey);
    }
}
