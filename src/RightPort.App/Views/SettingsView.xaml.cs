using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RightPort.App.ViewModels;

namespace RightPort.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private void StartupToggle_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && sender is CheckBox cb)
            vm.ApplyStartupSetting(cb.IsChecked == true);
    }

    private void ApplyHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && Application.Current.MainWindow is MainWindow mw)
            mw.ApplyHotkeyFromSettings();
    }

    private void ExportData_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var dlg = new SaveFileDialog
        {
            Title = "Export RightPort Local Data",
            Filter = "JSON (*.json)|*.json",
            FileName = $"RightPort-Export-{DateTime.Now:yyyyMMdd}.json"
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, vm.Services.Database.ExportAllDataJson());
            vm.ShowBanner("Exported all local RightPort data to JSON.");
        }
    }

    private void DeleteAll_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var res = MessageBox.Show(
            "Delete all RightPort history, device passports, benchmarks, and port mappings from this PC? This cannot be undone.",
            "RightPort — Delete All Data",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (res == MessageBoxResult.Yes)
        {
            vm.Services.Database.WipeAllData();
            vm.ReloadDatabaseViews();
            vm.RebuildVisualPortMap();
            vm.ShowBanner("All local RightPort data has been deleted.");
        }
    }
}
