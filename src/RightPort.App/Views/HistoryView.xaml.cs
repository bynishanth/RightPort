using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RightPort.App.ViewModels;

namespace RightPort.App.Views;

public partial class HistoryView : UserControl
{
    public HistoryView() => InitializeComponent();

    private void ExportReport_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.WeeklyReport == null) return;
        var dlg = new SaveFileDialog
        {
            Title = "Export Weekly USB Report",
            Filter = "Markdown (*.md)|*.md",
            FileName = $"RightPort-Weekly-Report-{DateTime.Now:yyyy-MM-dd}.md"
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, vm.WeeklyReport.ToMarkdown());
            vm.ShowBanner("Weekly USB report exported.");
        }
    }
}
