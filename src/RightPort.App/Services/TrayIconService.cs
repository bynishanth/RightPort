using System.Drawing;
using System.IO;
using System.Windows;
using Forms = System.Windows.Forms;

namespace RightPort.App.Services;

/// <summary>
/// Lightweight system tray icon using inbox System.Windows.Forms.NotifyIcon (zero third-party tray packages).
/// Supports crisp themed WPF popups on left/right click and graceful cleanup.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private Forms.NotifyIcon? _notifyIcon;
    private Icon? _icon;

    public event Action? LeftClicked;
    public event Action? DoubleClicked;
    public event Action<string>? MenuCommandRequested;

    public bool IsSilentMode { get; set; }
    public bool IsMonitoringPaused { get; set; }

    public void Initialize()
    {
        if (_notifyIcon != null) return;

        try
        {
            var res = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/rightport.ico"));
            if (res?.Stream != null)
            {
                _icon = new Icon(res.Stream);
            }
        }
        catch { }

        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "RightPort — USB Speed Assistant",
            Icon = _icon ?? SystemIcons.Application,
            Visible = true,
            ContextMenuStrip = BuildMenu()
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
                Application.Current?.Dispatcher.BeginInvoke(() => LeftClicked?.Invoke());
        };
        _notifyIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
                Application.Current?.Dispatcher.BeginInvoke(() => DoubleClicked?.Invoke());
        };
    }

    public void UpdateTooltip(string statusLine)
    {
        if (_notifyIcon == null) return;
        // NotifyIcon.Text limit is 63 chars on older Windows; keep concise.
        string text = $"RightPort — {statusLine}";
        _notifyIcon.Text = text.Length > 62 ? text[..62] : text;
    }

    public void SyncToggleStates(bool silent, bool paused)
    {
        IsSilentMode = silent;
        IsMonitoringPaused = paused;
        if (_notifyIcon?.ContextMenuStrip != null)
        {
            foreach (Forms.ToolStripItem item in _notifyIcon.ContextMenuStrip.Items)
            {
                if (item is Forms.ToolStripMenuItem mi)
                {
                    if (mi.Tag as string == "Silent") mi.Checked = silent;
                    if (mi.Tag as string == "Pause") mi.Checked = paused;
                }
            }
        }
    }

    private Forms.ContextMenuStrip BuildMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.BackColor = Color.FromArgb(18, 25, 34);
        menu.ForeColor = Color.FromArgb(245, 247, 250);
        menu.ShowImageMargin = false;
        menu.Renderer = new DarkMenuRenderer();

        void Add(string text, string cmd, bool checkable = false, string? tag = null)
        {
            var item = new Forms.ToolStripMenuItem(text)
            {
                ForeColor = Color.FromArgb(245, 247, 250),
                BackColor = Color.FromArgb(18, 25, 34),
                CheckOnClick = false,
                Tag = tag
            };
            item.Click += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() => MenuCommandRequested?.Invoke(cmd));
            menu.Items.Add(item);
        }

        Add("Open RightPort", "Open");
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("Connected Devices", "Devices");
        Add("Show Port Map", "PortMap");
        Add("Run Speed Test", "SpeedTest");
        Add("Transfer Calculator", "Estimator");
        Add("Safely Eject…", "SafeEject");
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("Silent Mode", "ToggleSilent", tag: "Silent");
        Add("Pause Monitoring", "TogglePause", tag: "Pause");
        Add("Settings", "Settings");
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("Exit", "Exit");

        return menu;
    }

    public void Dispose()
    {
        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.ContextMenuStrip?.Dispose();
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
        _icon?.Dispose();
        _icon = null;
    }

    private sealed class DarkMenuRenderer : Forms.ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }
    }

    private sealed class DarkColorTable : Forms.ProfessionalColorTable
    {
        public override Color MenuItemSelected => Color.FromArgb(25, 35, 49);
        public override Color MenuItemBorder => Color.FromArgb(32, 214, 160);
        public override Color ToolStripDropDownBackground => Color.FromArgb(18, 25, 34);
        public override Color ImageMarginGradientBegin => Color.FromArgb(18, 25, 34);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(18, 25, 34);
        public override Color ImageMarginGradientEnd => Color.FromArgb(18, 25, 34);
        public override Color SeparatorDark => Color.FromArgb(36, 49, 66);
        public override Color MenuBorder => Color.FromArgb(36, 49, 66);
    }
}
