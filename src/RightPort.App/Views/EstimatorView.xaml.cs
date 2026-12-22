using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RightPort.App.ViewModels;

namespace RightPort.App.Views;

public partial class EstimatorView : UserControl
{
    public EstimatorView() => InitializeComponent();

    private void PickFolder_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var dlg = new OpenFolderDialog { Title = "Select folder to measure size & file count (contents are never read)" };
        if (dlg.ShowDialog() == true)
            vm.ApplyPickedPaths([dlg.FolderName]);
    }
}
