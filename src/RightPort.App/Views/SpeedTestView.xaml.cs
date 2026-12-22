using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RightPort.App.Services;
using RightPort.App.ViewModels;

namespace RightPort.App.Views;

public partial class SpeedTestView : UserControl
{
    public SpeedTestView() => InitializeComponent();

    private void PickReadFile_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var dlg = new OpenFileDialog
        {
            Title = "Choose an existing file on your USB drive (Read-Only)",
            InitialDirectory = vm.BenchmarkDevice?.PrimaryVolume != null
                ? vm.BenchmarkDevice.PrimaryVolume.DriveLetter + "\\"
                : null
        };
        if (dlg.ShowDialog() == true)
            vm.ReadTestFilePath = dlg.FileName;
    }

    private void ExportCard_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.LatestBenchmarkResult == null)
        {
            (DataContext as MainViewModel)?.ShowBanner("Run a benchmark first to generate a shareable PNG card.");
            return;
        }
        var dlg = new SaveFileDialog
        {
            Title = "Save Shareable Benchmark Card (Redacted)",
            Filter = "PNG Image (*.png)|*.png",
            FileName = $"RightPort-Benchmark-{DateTime.Now:yyyyMMdd-HHmm}.png"
        };
        if (dlg.ShowDialog() == true)
        {
            PerformanceCardExporter.ExportPng(vm.LatestBenchmarkResult, dlg.FileName);
            vm.ShowBanner("Exported redacted benchmark card (serial numbers & file paths excluded).");
        }
    }
}
