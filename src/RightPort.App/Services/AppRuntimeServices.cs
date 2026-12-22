using System.IO;
using System.Text.Json;
using RightPort.Core.Interfaces;
using RightPort.Core.Models;
using RightPort.Core.Services;
using RightPort.Core.Storage;
using RightPort.Windows;

namespace RightPort.App.Services;

/// <summary>
/// Central composition root managing local SQLite database, settings JSON, genuine Windows
/// hardware services, diagnostic engines, and clean resource disposal.
/// </summary>
public sealed class AppRuntimeServices : IDisposable
{
    public AppSettings Settings { get; private set; }
    public RightPortDatabase Database { get; }
    public DeviceIdentityService IdentityService { get; }
    public WindowsUsbIdsDatabase VendorLookup { get; }
    public IUsbEnumerator Enumerator { get; }
    public IUsbEventMonitor EventMonitor { get; }
    public ISafeEjectService SafeEject { get; }
    public IDiskThroughputMonitor DiskThroughput { get; }
    public IUnbufferedFileIO UnbufferedIO { get; }
    public IStartupService StartupService { get; }

    public BottleneckEngine BottleneckEngine { get; } = new();
    public FastestPortMemoryService PortMemory { get; } = new();
    public NotificationPolicyService NotificationPolicy { get; } = new();
    public TransferEstimatorService Estimator { get; } = new();
    public ConnectionLabService ConnectionLab { get; } = new();
    public StabilityAnalyzer StabilityAnalyzer { get; } = new();
    public WeeklyReportService WeeklyReports { get; } = new();
    public StorageBenchmarkEngine BenchmarkEngine { get; }

    public AppRuntimeServices()
    {
        Settings = LoadSettings();
        Database = new RightPortDatabase(WindowsAppPaths.DatabasePath);
        Database.Initialize();

        byte[] salt = WindowsAppPaths.LoadOrCreateSalt();
        IdentityService = new DeviceIdentityService(salt);
        VendorLookup = new WindowsUsbIdsDatabase();
        Enumerator = new WindowsUsbEnumerator(IdentityService, VendorLookup);
        EventMonitor = new WindowsUsbEventMonitor();
        SafeEject = new WindowsSafeEjectService();
        DiskThroughput = new WindowsDiskThroughputMonitor();
        UnbufferedIO = new WindowsUnbufferedFileIO();
        StartupService = new WindowsStartupService();
        BenchmarkEngine = new StorageBenchmarkEngine(UnbufferedIO);
    }

    public static AppSettings LoadSettings()
    {
        try
        {
            string path = WindowsAppPaths.SettingsPath;
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path));
                if (loaded != null) return loaded;
            }
        }
        catch { }
        return new AppSettings();
    }

    public void SaveSettings()
    {
        try
        {
            string json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(WindowsAppPaths.SettingsPath, json);
        }
        catch { }
    }

    public void Dispose()
    {
        EventMonitor.Dispose();
        DiskThroughput.Dispose();
        Database.Dispose();
    }
}
