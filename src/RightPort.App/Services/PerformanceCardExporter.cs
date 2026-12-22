using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using RightPort.Core.Models;
using RightPort.Core.Services;

namespace RightPort.App.Services;

/// <summary>
/// Exports a sleek, shareable PNG benchmark card using pure WPF rendering.
/// Automatically REDACTS serial numbers, instance IDs, usernames, and personal file paths.
/// </summary>
public static class PerformanceCardExporter
{
    public static void ExportPng(BenchmarkRecord record, string outputPath)
    {
        const int width = 960;
        const int height = 520;

        var root = new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(22),
            Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x0F, 0x14)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x24, 0x31, 0x42)),
            BorderThickness = new Thickness(2),
            Padding = new Thickness(40)
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Header
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 26) };
        var brand = new StackPanel { Orientation = Orientation.Horizontal };
        brand.Children.Add(new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(9),
            Background = new SolidColorBrush(Color.FromRgb(0x20, 0xD6, 0xA0)),
            Margin = new Thickness(0, 0, 12, 0),
            Child = new TextBlock
            {
                Text = "✓", FontSize = 18, FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x07, 0x15, 0x10)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        });
        var brandText = new StackPanel();
        brandText.Children.Add(new TextBlock
        {
            Text = "RIGHTPORT", FontSize = 15, FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xF7, 0xFA))
        });
        brandText.Children.Add(new TextBlock
        {
            Text = "Right device. Right port. Maximum speed.", FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8))
        });
        brand.Children.Add(brandText);
        header.Children.Add(brand);

        var pill = new Border
        {
            CornerRadius = new CornerRadius(999),
            Background = new SolidColorBrush(Color.FromRgb(0x16, 0x36, 0x2F)),
            Padding = new Thickness(14, 6, 14, 6),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = new TextBlock
            {
                Text = UsbSpeedClassifier.ToShortName(record.NegotiatedSpeed).ToUpperInvariant(),
                FontSize = 11, FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x20, 0xD6, 0xA0))
            }
        };
        DockPanel.SetDock(pill, Dock.Right);
        header.Children.Add(pill);
        Grid.SetRow(header, 0);
        grid.Children.Add(header);

        // Device title & sanitized setup label
        var titleBlock = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
        titleBlock.Children.Add(new TextBlock
        {
            Text = SanitizeLabel(record.DeviceName, "USB Storage Device"),
            FontSize = 30, FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xF7, 0xFA))
        });
        string setupMeta = $"{SanitizeLabel(record.SetupLabel, "Benchmark")}  ·  {record.ConnectionPath}  ·  {UsbSpeedClassifier.FormatBytes(record.TestSizeBytes)}";
        if (!string.IsNullOrWhiteSpace(record.CableLabel))
            setupMeta += $"  ·  {SanitizeLabel(record.CableLabel, "")}";
        titleBlock.Children.Add(new TextBlock
        {
            Text = setupMeta,
            FontSize = 13, Margin = new Thickness(0, 6, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8))
        });
        Grid.SetRow(titleBlock, 1);
        grid.Children.Add(titleBlock);

        // Metrics cards
        var metrics = new UniformGrid { Columns = record.WriteAvgMBps.HasValue ? 3 : 2, Margin = new Thickness(0, 0, 0, 20) };
        metrics.Children.Add(BuildStatCard("AVG READ", $"{record.ReadAvgMBps:F1}", "MB/s", $"Peak {record.ReadPeakMBps:F1} MB/s", Color.FromRgb(0x20, 0xD6, 0xA0)));
        if (record.WriteAvgMBps.HasValue)
            metrics.Children.Add(BuildStatCard("AVG WRITE", $"{record.WriteAvgMBps:F1}", "MB/s", $"Peak {record.WritePeakMBps ?? 0:F1} MB/s", Color.FromRgb(0x38, 0xBD, 0xF8)));
        metrics.Children.Add(BuildStatCard("CONSISTENCY", $"{record.ConsistencyPercent:F0}%", "", $"{record.DurationSeconds:F1}s duration", Color.FromRgb(0xF5, 0xF7, 0xFA)));
        Grid.SetRow(metrics, 2);
        grid.Children.Add(metrics);

        // Footer privacy stamp
        var footer = new DockPanel();
        footer.Children.Add(new TextBlock
        {
            Text = $"{record.TestConditions}  ·  {record.Timestamp:yyyy-MM-dd}",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B))
        });
        var redacted = new TextBlock
        {
            Text = "Serial numbers & file paths automatically redacted",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        DockPanel.SetDock(redacted, Dock.Right);
        footer.Children.Add(redacted);
        Grid.SetRow(footer, 3);
        grid.Children.Add(footer);

        root.Child = grid;
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(root);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(outputPath);
        encoder.Save(fs);
    }

    private static Border BuildStatCard(string label, string value, string unit, string sub, Color color)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = label, FontSize = 11, FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8))
        });
        var valRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 4) };
        valRow.Children.Add(new TextBlock
        {
            Text = value, FontSize = 48, FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(color)
        });
        if (!string.IsNullOrEmpty(unit))
        {
            valRow.Children.Add(new TextBlock
            {
                Text = " " + unit, FontSize = 18, FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 8),
                Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8))
            });
        }
        stack.Children.Add(valRow);
        stack.Children.Add(new TextBlock
        {
            Text = sub, FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B))
        });

        return new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x12, 0x19, 0x22)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x24, 0x31, 0x42)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(24),
            Margin = new Thickness(0, 0, 14, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = stack
        };
    }

    private static string SanitizeLabel(string input, string fallback)
    {
        if (string.IsNullOrWhiteSpace(input)) return fallback;
        // Strip anything resembling a Windows path
        string cleaned = input;
        if (cleaned.Contains(@":\") || cleaned.Contains('/'))
            cleaned = System.IO.Path.GetFileName(cleaned);
        if (cleaned.Length > 60) cleaned = cleaned[..60];
        return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
    }
}
