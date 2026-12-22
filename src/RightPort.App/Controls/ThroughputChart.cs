using System.Globalization;
using System.Windows;
using System.Windows.Media;
using RightPort.Core.Models;

namespace RightPort.App.Controls;

/// <summary>
/// Ultra-lightweight native WPF StreamGeometry throughput chart.
/// Zero third-party charting bloat; stops rendering completely when hidden or not visible.
/// </summary>
public sealed class ThroughputChart : FrameworkElement
{
    public static readonly DependencyProperty SamplesProperty =
        DependencyProperty.Register(nameof(Samples), typeof(IReadOnlyList<double>), typeof(ThroughputChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SecondarySamplesProperty =
        DependencyProperty.Register(nameof(SecondarySamples), typeof(IReadOnlyList<double>), typeof(ThroughputChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LineBrushProperty =
        DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(ThroughputChart),
            new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0x20, 0xD6, 0xA0)), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SecondaryLineBrushProperty =
        DependencyProperty.Register(nameof(SecondaryLineBrush), typeof(Brush), typeof(ThroughputChart),
            new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitLabelProperty =
        DependencyProperty.Register(nameof(UnitLabel), typeof(string), typeof(ThroughputChart),
            new FrameworkPropertyMetadata("MB/s", FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Samples
    {
        get => (IReadOnlyList<double>?)GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    public IReadOnlyList<double>? SecondarySamples
    {
        get => (IReadOnlyList<double>?)GetValue(SecondarySamplesProperty);
        set => SetValue(SecondarySamplesProperty, value);
    }

    public Brush LineBrush
    {
        get => (Brush)GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    public Brush SecondaryLineBrush
    {
        get => (Brush)GetValue(SecondaryLineBrushProperty);
        set => SetValue(SecondaryLineBrushProperty, value);
    }

    public string UnitLabel
    {
        get => (string)GetValue(UnitLabelProperty);
        set => SetValue(UnitLabelProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!IsVisible || ActualWidth < 20 || ActualHeight < 20)
            return;

        double w = ActualWidth;
        double h = ActualHeight;
        double padL = 42, padR = 10, padT = 10, padB = 14;
        double plotW = Math.Max(10, w - padL - padR);
        double plotH = Math.Max(10, h - padT - padB);

        var gridBrush = TryFindResource("BorderBrushSubtle") as Brush ?? new SolidColorBrush(Color.FromArgb(80, 148, 163, 184));
        var textBrush = TryFindResource("MutedTextBrush") as Brush ?? Brushes.SlateGray;
        var gridPen = new Pen(gridBrush, 1) { DashStyle = new DashStyle([3, 3], 0) };
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var primary = Samples ?? [];
        var secondary = SecondarySamples ?? [];

        double maxVal = 10.0;
        foreach (var v in primary) if (v > maxVal) maxVal = v;
        foreach (var v in secondary) if (v > maxVal) maxVal = v;
        maxVal *= 1.15;

        // Horizontal gridlines + Y labels
        var typeface = new Typeface(new FontFamily("Segoe UI Variable, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        for (int i = 0; i <= 3; i++)
        {
            double frac = i / 3.0;
            double y = padT + plotH * (1.0 - frac);
            dc.DrawLine(gridPen, new Point(padL, y), new Point(w - padR, y));
            double labelVal = maxVal * frac;
            var ft = new FormattedText(
                labelVal >= 100 ? $"{labelVal:F0}" : $"{labelVal:F1}",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10, textBrush, dpi);
            dc.DrawText(ft, new Point(Math.Max(0, padL - ft.Width - 6), y - ft.Height / 2));
        }

        if (primary.Count < 2 && secondary.Count < 2)
        {
            var empty = new FormattedText($"Waiting for samples ({UnitLabel})", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, typeface, 11, textBrush, dpi);
            dc.DrawText(empty, new Point(padL + (plotW - empty.Width) / 2, padT + (plotH - empty.Height) / 2));
            return;
        }

        if (secondary.Count >= 2)
            DrawSeries(dc, secondary, SecondaryLineBrush, padL, padT, plotW, plotH, maxVal, fillArea: false);

        if (primary.Count >= 2)
            DrawSeries(dc, primary, LineBrush, padL, padT, plotW, plotH, maxVal, fillArea: true);
    }

    private static void DrawSeries(DrawingContext dc, IReadOnlyList<double> data, Brush brush, double x0, double y0, double plotW, double plotH, double maxVal, bool fillArea)
    {
        var lineGeo = new StreamGeometry();
        var fillGeo = new StreamGeometry();
        int n = data.Count;
        double step = n > 1 ? plotW / (n - 1) : plotW;

        using (var ctx = lineGeo.Open())
        {
            for (int i = 0; i < n; i++)
            {
                double x = x0 + i * step;
                double y = y0 + plotH * (1.0 - Math.Clamp(data[i] / maxVal, 0, 1));
                if (i == 0) ctx.BeginFigure(new Point(x, y), false, false);
                else ctx.LineTo(new Point(x, y), true, true);
            }
        }
        lineGeo.Freeze();

        if (fillArea)
        {
            using (var ctx = fillGeo.Open())
            {
                ctx.BeginFigure(new Point(x0, y0 + plotH), true, true);
                for (int i = 0; i < n; i++)
                {
                    double x = x0 + i * step;
                    double y = y0 + plotH * (1.0 - Math.Clamp(data[i] / maxVal, 0, 1));
                    ctx.LineTo(new Point(x, y), true, true);
                }
                ctx.LineTo(new Point(x0 + (n - 1) * step, y0 + plotH), true, true);
            }
            fillGeo.Freeze();

            Color c = (brush as SolidColorBrush)?.Color ?? Color.FromRgb(0x20, 0xD6, 0xA0);
            var areaBrush = new LinearGradientBrush(
                Color.FromArgb(72, c.R, c.G, c.B),
                Color.FromArgb(4, c.R, c.G, c.B),
                new Point(0, 0), new Point(0, 1));
            dc.DrawGeometry(areaBrush, null, fillGeo);
        }

        var pen = new Pen(brush, 2.0) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawGeometry(null, pen, lineGeo);
    }
}

public static class SeverityBrushHelper
{
    public static Brush GetBrush(NotificationSeverity severity)
    {
        var app = Application.Current;
        return severity switch
        {
            NotificationSeverity.Green => app?.TryFindResource("AccentBrush") as Brush ?? Brushes.MediumSpringGreen,
            NotificationSeverity.Amber => app?.TryFindResource("WarningBrush") as Brush ?? Brushes.Gold,
            NotificationSeverity.Red => app?.TryFindResource("CriticalBrush") as Brush ?? Brushes.IndianRed,
            NotificationSeverity.Blue => app?.TryFindResource("SecondaryAccentBrush") as Brush ?? Brushes.SkyBlue,
            _ => app?.TryFindResource("SecondaryTextBrush") as Brush ?? Brushes.SlateGray
        };
    }

    public static Brush GetDimBrush(NotificationSeverity severity)
    {
        var app = Application.Current;
        return severity switch
        {
            NotificationSeverity.Green => app?.TryFindResource("AccentDimBrush") as Brush ?? Brushes.DarkSlateGray,
            NotificationSeverity.Amber => app?.TryFindResource("WarningDimBrush") as Brush ?? Brushes.SaddleBrown,
            NotificationSeverity.Red => app?.TryFindResource("CriticalDimBrush") as Brush ?? Brushes.DarkRed,
            NotificationSeverity.Blue => app?.TryFindResource("SecondaryDimBrush") as Brush ?? Brushes.MidnightBlue,
            _ => app?.TryFindResource("NeutralDimBrush") as Brush ?? Brushes.DimGray
        };
    }
}
