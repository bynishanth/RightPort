using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using RightPort.Core.Models;
using RightPort.Core.Services;

namespace RightPort.App.Controls;

public sealed class MappedPortVisualItem
{
    public string PhysicalPortKey { get; init; } = "";
    public string Label { get; init; } = "";
    public PortSide Side { get; init; }
    public double Position { get; init; } = 0.5;
    public PortConnectorType ConnectorType { get; init; }
    public bool IsConnected { get; init; }
    public bool IsRecommended { get; init; }
    public bool IsSelected { get; init; }
    public string ConnectedDeviceName { get; init; } = "";
    public UsbSpeedCategory Speed { get; init; }
    public UsbSpeedCategory MaxSpeed { get; init; }
    public double? BestReadMBps { get; init; }
    public int ConnectionCount { get; init; }
}

/// <summary>
/// Interactive visual diagram supporting Laptop, Desktop Tower, Mini PC, Docking Station,
/// and Custom layouts. Strictly renders ONLY user-mapped physical ports on chassis edges
/// (never fabricates physical left/right positions).
/// </summary>
public partial class PortMapCanvas : UserControl
{
    public static readonly DependencyProperty LayoutKindProperty =
        DependencyProperty.Register(nameof(LayoutKind), typeof(PortLayoutKind), typeof(PortMapCanvas),
            new PropertyMetadata(PortLayoutKind.Laptop, OnVisualPropChanged));

    public static readonly DependencyProperty PortsProperty =
        DependencyProperty.Register(nameof(Ports), typeof(IEnumerable<MappedPortVisualItem>), typeof(PortMapCanvas),
            new PropertyMetadata(null, OnVisualPropChanged));

    public static readonly DependencyProperty HighlightedPortKeyProperty =
        DependencyProperty.Register(nameof(HighlightedPortKey), typeof(string), typeof(PortMapCanvas),
            new PropertyMetadata(null, OnVisualPropChanged));

    public static readonly DependencyProperty ReducedMotionProperty =
        DependencyProperty.Register(nameof(ReducedMotion), typeof(bool), typeof(PortMapCanvas),
            new PropertyMetadata(false, OnVisualPropChanged));

    public PortLayoutKind LayoutKind
    {
        get => (PortLayoutKind)GetValue(LayoutKindProperty);
        set => SetValue(LayoutKindProperty, value);
    }

    public IEnumerable<MappedPortVisualItem>? Ports
    {
        get => (IEnumerable<MappedPortVisualItem>?)GetValue(PortsProperty);
        set => SetValue(PortsProperty, value);
    }

    public string? HighlightedPortKey
    {
        get => (string?)GetValue(HighlightedPortKeyProperty);
        set => SetValue(HighlightedPortKeyProperty, value);
    }

    public bool ReducedMotion
    {
        get => (bool)GetValue(ReducedMotionProperty);
        set => SetValue(ReducedMotionProperty, value);
    }

    public event Action<string>? PortClicked;

    public PortMapCanvas()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Redraw();
        Loaded += (_, _) => Redraw();
    }

    private static void OnVisualPropChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((PortMapCanvas)d).Redraw();

    public void Redraw()
    {
        DiagramCanvas.Children.Clear();
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 120 || h < 120) return;

        var chassisFill = TryFindResource("ChassisFillBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(20, 29, 40));
        var chassisInner = TryFindResource("ChassisInnerBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(15, 22, 31));
        var borderBrush = TryFindResource("BorderBrushStrong") as Brush ?? new SolidColorBrush(Color.FromRgb(51, 68, 92));
        var muted = TryFindResource("MutedTextBrush") as Brush ?? Brushes.SlateGray;
        var primary = TryFindResource("PrimaryTextBrush") as Brush ?? Brushes.White;
        var accent = TryFindResource("AccentBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(32, 214, 160));
        var warning = TryFindResource("WarningBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(251, 191, 36));
        var secondary = TryFindResource("SecondaryAccentBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(56, 189, 248));

        // Chassis rectangle geometry centered with side margins for callout pills
        double padX = Math.Min(155, w * 0.22);
        double padY = 48;
        double cw = Math.Max(140, w - padX * 2);
        double ch = Math.Max(130, h - padY * 2);

        if (LayoutKind == PortLayoutKind.DesktopTower)
        {
            cw = Math.Min(cw * 0.56, 260);
            ch = Math.Max(180, h - 76);
        }
        else if (LayoutKind == PortLayoutKind.MiniPc)
        {
            cw = Math.Min(cw * 0.65, 280);
            ch = Math.Min(ch, 180);
        }
        else if (LayoutKind == PortLayoutKind.DockingStation)
        {
            cw = Math.Min(cw, 440);
            ch = 112;
        }

        double cx = (w - cw) / 2.0;
        double cy = (h - ch) / 2.0;

        // Subtle chassis shadow/glow frame
        var body = new Border
        {
            Width = cw,
            Height = ch,
            CornerRadius = new CornerRadius(LayoutKind == PortLayoutKind.DockingStation ? 16 : 20),
            Background = chassisFill,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1.5)
        };
        Canvas.SetLeft(body, cx);
        Canvas.SetTop(body, cy);
        DiagramCanvas.Children.Add(body);

        // Layout-specific hardware cues
        DrawChassisDetails(cx, cy, cw, ch, chassisInner, borderBrush, muted, primary);

        // Side labels
        AddSideCaption("LEFT", cx - 12, cy + ch / 2 - 8, muted, TextAlignment.Right);
        AddSideCaption("RIGHT", cx + cw + 12, cy + ch / 2 - 8, muted, TextAlignment.Left);
        if (LayoutKind is PortLayoutKind.DesktopTower or PortLayoutKind.MiniPc or PortLayoutKind.DockingStation)
        {
            AddSideCaption("REAR", cx + cw / 2 - 20, cy - 26, muted, TextAlignment.Center);
            AddSideCaption("FRONT", cx + cw / 2 - 22, cy + ch + 10, muted, TextAlignment.Center);
        }

        var items = Ports?.ToList() ?? [];
        if (items.Count == 0)
        {
            var hint = new TextBlock
            {
                Text = "No physical ports mapped yet.\nClick \"Map My Ports\" to assign real USB positions.",
                TextAlignment = TextAlignment.Center,
                FontSize = 12,
                Foreground = muted,
                Width = cw - 32,
                TextWrapping = TextWrapping.Wrap
            };
            Canvas.SetLeft(hint, cx + 16);
            Canvas.SetTop(hint, cy + ch / 2 + (LayoutKind == PortLayoutKind.Laptop ? 22 : -18));
            DiagramCanvas.Children.Add(hint);
            return;
        }

        foreach (var port in items)
        {
            double pos = Math.Clamp(port.Position, 0.14, 0.86);
            double px, py;
            bool labelLeft = false;
            bool labelCenter = false;

            switch (port.Side)
            {
                case PortSide.Left:
                    px = cx;
                    py = cy + ch * pos;
                    labelLeft = true;
                    break;
                case PortSide.Right:
                    px = cx + cw;
                    py = cy + ch * pos;
                    labelLeft = false;
                    break;
                case PortSide.Rear:
                    px = cx + cw * pos;
                    py = cy;
                    labelCenter = true;
                    break;
                case PortSide.Front:
                default:
                    px = cx + cw * pos;
                    py = cy + ch;
                    labelCenter = true;
                    break;
            }

            bool isHighlighted = !string.IsNullOrEmpty(HighlightedPortKey) &&
                                 string.Equals(HighlightedPortKey, port.PhysicalPortKey, StringComparison.OrdinalIgnoreCase);

            Brush stateBrush = port.IsRecommended || isHighlighted ? accent
                : port.IsConnected && port.Speed >= UsbSpeedCategory.SuperSpeed ? accent
                : port.IsConnected && port.Speed == UsbSpeedCategory.HighSpeed ? warning
                : port.IsConnected ? secondary
                : borderBrush;

            // Pulsing Port Finder halo
            if (isHighlighted || port.IsRecommended)
            {
                var ring = new Ellipse
                {
                    Width = 34, Height = 34,
                    Stroke = accent,
                    StrokeThickness = 2.5,
                    Fill = new SolidColorBrush(Color.FromArgb(40, 0x20, 0xD6, 0xA0)),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(ring, px - 17);
                Canvas.SetTop(ring, py - 17);
                DiagramCanvas.Children.Add(ring);

                if (!ReducedMotion)
                {
                    var pulse = new DoubleAnimation(0.95, 0.25, TimeSpan.FromMilliseconds(950))
                    {
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever
                    };
                    ring.BeginAnimation(OpacityProperty, pulse);
                }
            }

            // Connector socket pill
            bool isVert = port.Side is PortSide.Left or PortSide.Right;
            double sw = isVert ? 12 : (port.ConnectorType == PortConnectorType.UsbC ? 20 : 28);
            double sh = isVert ? (port.ConnectorType == PortConnectorType.UsbC ? 20 : 28) : 12;

            var socket = new Border
            {
                Width = sw,
                Height = sh,
                CornerRadius = new CornerRadius(port.ConnectorType == PortConnectorType.UsbC ? 6 : 3),
                Background = port.IsConnected ? stateBrush : chassisInner,
                BorderBrush = port.IsSelected || isHighlighted ? primary : stateBrush,
                BorderThickness = new Thickness(port.IsSelected ? 2.2 : 1.6),
                Cursor = Cursors.Hand,
                ToolTip = $"{port.Label}\n{(port.IsConnected ? $"{port.ConnectedDeviceName} · {UsbSpeedClassifier.ToShortName(port.Speed)}" : "Empty")}\nClick for port history"
            };
            string keyCopy = port.PhysicalPortKey;
            socket.MouseLeftButtonUp += (_, _) => PortClicked?.Invoke(keyCopy);
            Canvas.SetLeft(socket, px - sw / 2);
            Canvas.SetTop(socket, py - sh / 2);
            DiagramCanvas.Children.Add(socket);

            // Callout label pill
            var tagStack = new StackPanel { Orientation = Orientation.Vertical };
            tagStack.Children.Add(new TextBlock
            {
                Text = port.Label,
                FontSize = 11,
                FontWeight = port.IsSelected || isHighlighted ? FontWeights.Bold : FontWeights.SemiBold,
                Foreground = primary
            });
            string sub = port.IsConnected
                ? $"{Shorten(port.ConnectedDeviceName, 16)} · {UsbSpeedClassifier.ToShortName(port.Speed)}"
                : port.BestReadMBps.HasValue
                    ? $"Best {port.BestReadMBps:F0} MB/s"
                    : UsbSpeedClassifier.ToShortName(port.MaxSpeed);
            tagStack.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 10,
                Foreground = port.IsConnected ? stateBrush : muted
            });

            var tag = new Border
            {
                Background = TryFindResource("SurfaceBrush") as Brush ?? Brushes.Black,
                BorderBrush = isHighlighted || port.IsSelected ? stateBrush : (TryFindResource("BorderBrushSubtle") as Brush ?? borderBrush),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 4, 8, 4),
                Cursor = Cursors.Hand,
                Child = tagStack
            };
            tag.MouseLeftButtonUp += (_, _) => PortClicked?.Invoke(keyCopy);

            tag.Measure(new Size(220, 80));
            double tw = tag.DesiredSize.Width;
            double th = tag.DesiredSize.Height;

            if (labelCenter)
            {
                Canvas.SetLeft(tag, Math.Clamp(px - tw / 2, 4, w - tw - 4));
                Canvas.SetTop(tag, port.Side == PortSide.Rear ? Math.Max(2, py - th - 12) : Math.Min(h - th - 2, py + 12));
            }
            else if (labelLeft)
            {
                Canvas.SetLeft(tag, Math.Max(2, px - tw - 16));
                Canvas.SetTop(tag, py - th / 2);
            }
            else
            {
                Canvas.SetLeft(tag, Math.Min(w - tw - 2, px + 16));
                Canvas.SetTop(tag, py - th / 2);
            }

            DiagramCanvas.Children.Add(tag);
        }
    }

    private void DrawChassisDetails(double cx, double cy, double cw, double ch, Brush inner, Brush border, Brush muted, Brush primary)
    {
        if (LayoutKind == PortLayoutKind.Laptop)
        {
            // Minimalist top-down laptop deck: hinge bar, keyboard well, trackpad
            var hinge = new Rectangle { Width = cw - 36, Height = 5, RadiusX = 2.5, RadiusY = 2.5, Fill = border, Opacity = 0.7 };
            Canvas.SetLeft(hinge, cx + 18);
            Canvas.SetTop(hinge, cy + 12);
            DiagramCanvas.Children.Add(hinge);

            double kbW = Math.Max(90, cw - 52);
            double kbH = Math.Max(56, ch * 0.42);
            var kbWell = new Border
            {
                Width = kbW, Height = kbH, CornerRadius = new CornerRadius(10),
                Background = inner, BorderBrush = border, BorderThickness = new Thickness(1)
            };
            Canvas.SetLeft(kbWell, cx + (cw - kbW) / 2);
            Canvas.SetTop(kbWell, cy + 28);
            DiagramCanvas.Children.Add(kbWell);

            // Subtle key grid lines
            int rows = 4, cols = 10;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    double kw = (kbW - 24 - (cols - 1) * 4) / cols;
                    double kh = (kbH - 20 - (rows - 1) * 4) / rows;
                    var key = new Rectangle
                    {
                        Width = kw, Height = kh, RadiusX = 2, RadiusY = 2,
                        Fill = border, Opacity = 0.25
                    };
                    Canvas.SetLeft(key, cx + (cw - kbW) / 2 + 12 + c * (kw + 4));
                    Canvas.SetTop(key, cy + 28 + 10 + r * (kh + 4));
                    DiagramCanvas.Children.Add(key);
                }
            }

            double tpW = Math.Min(110, cw * 0.3);
            double tpH = Math.Max(34, ch * 0.22);
            var trackpad = new Border
            {
                Width = tpW, Height = tpH, CornerRadius = new CornerRadius(8),
                Background = inner, BorderBrush = border, BorderThickness = new Thickness(1)
            };
            Canvas.SetLeft(trackpad, cx + (cw - tpW) / 2);
            Canvas.SetTop(trackpad, cy + ch - tpH - 18);
            DiagramCanvas.Children.Add(trackpad);
        }
        else
        {
            string title = LayoutKind switch
            {
                PortLayoutKind.DesktopTower => "DESKTOP TOWER",
                PortLayoutKind.MiniPc => "MINI PC",
                PortLayoutKind.DockingStation => "DOCKING STATION",
                _ => "CUSTOM LAYOUT"
            };
            var lbl = new TextBlock
            {
                Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold,
                Foreground = muted, Width = cw, TextAlignment = TextAlignment.Center
            };
            Canvas.SetLeft(lbl, cx);
            Canvas.SetTop(lbl, cy + 16);
            DiagramCanvas.Children.Add(lbl);
        }
    }

    private void AddSideCaption(string text, double x, double y, Brush brush, TextAlignment align)
    {
        var tb = new TextBlock
        {
            Text = text, FontSize = 10, FontWeight = FontWeights.SemiBold,
            Foreground = brush, Width = 48, TextAlignment = align, Opacity = 0.65
        };
        Canvas.SetLeft(tb, align == TextAlignment.Right ? x - 48 : x);
        Canvas.SetTop(tb, y);
        DiagramCanvas.Children.Add(tb);
    }

    private static string Shorten(string s, int max) =>
        s.Length <= max ? s : s[..(max - 1)] + "…";
}
