namespace RightPort.Core.Models;

public sealed class DiagnosticFinding
{
    public string Code { get; init; } = "";
    public string Title { get; init; } = "";
    public string Detected { get; init; } = "";
    public string Evidence { get; init; } = "";
    public string PossibleExplanation { get; init; } = "";
    public DiagnosticConfidence Confidence { get; init; } = DiagnosticConfidence.Possible;
    public NotificationSeverity Severity { get; init; } = NotificationSeverity.Blue;
    public string RecommendedAction { get; init; } = "";
    public List<string> TroubleshootingSteps { get; init; } = [];
}

public sealed class DiagnosticSummary
{
    public NotificationSeverity OverallSeverity { get; init; } = NotificationSeverity.Grey;
    public string Headline { get; init; } = "Connection checked";
    public string ShortSummary { get; init; } = "";
    public bool ShouldAlertUser { get; init; }
    public List<DiagnosticFinding> Findings { get; init; } = [];
    public string? RecommendedPortKey { get; init; }
    public string? RecommendedPortLabel { get; init; }
}

public sealed class NotificationToastModel
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string DeviceIdentityKey { get; init; } = "";
    public NotificationSeverity Severity { get; init; } = NotificationSeverity.Blue;
    public string CategoryLabel { get; init; } = "USB CONNECTED";
    public string DeviceName { get; init; } = "";
    public List<(string Label, string Value)> Facts { get; init; } = [];
    public string Message { get; init; } = "";
    public string? RecommendedPortKey { get; init; }
    public bool ShowBestPortAction { get; init; }
    public bool ShowDiagnoseAction { get; init; } = true;
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class PortMapEntry
{
    public string PhysicalPortKey { get; set; } = "";
    public string Label { get; set; } = "";
    public PortSide Side { get; set; } = PortSide.Left;
    /// <summary>Normalized coordinate 0..1 along the side edge on the diagram.</summary>
    public double Position { get; set; } = 0.5;
    public PortConnectorType ConnectorType { get; set; } = PortConnectorType.Unknown;
    public bool IsExternalHub { get; set; }
    public bool IsUserMapped { get; set; }
    public List<string> MergedLogicalPortKeys { get; set; } = [];
    public string? HighestVerifiedSpeed { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class DeviceProfileRecord
{
    public string IdentityKey { get; set; } = "";
    public string DefaultName { get; set; } = "";
    public string? CustomName { get; set; }
    public string Manufacturer { get; set; } = "";
    public ushort VendorId { get; set; }
    public ushort ProductId { get; set; }
    public UsbDeviceCategory Category { get; set; }
    public bool HasUniqueSerial { get; set; }
    public bool IsIdentityAmbiguous { get; set; }
    public DateTimeOffset FirstConnectedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastConnectedAt { get; set; } = DateTimeOffset.UtcNow;
    public UsbSpeedCategory HighestObservedSpeed { get; set; } = UsbSpeedCategory.Unknown;
    public UsbSpeedCategory HighestReportedCapability { get; set; } = UsbSpeedCategory.Unknown;
    public string? BestObservedPortKey { get; set; }
    public string? BestMeasuredPortKey { get; set; }
    public double? BestMeasuredReadMBps { get; set; }
    public double? BestMeasuredWriteMBps { get; set; }
    public int ConnectionCount { get; set; }
    public int DisconnectCount { get; set; }
    public int UnexpectedDisconnectCount { get; set; }

    public string EffectiveName => !string.IsNullOrWhiteSpace(CustomName) ? CustomName! : DefaultName;
}

public sealed class ConnectionEventRecord
{
    public long Id { get; set; }
    public string DeviceIdentityKey { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public UsbDeviceCategory Category { get; set; }
    public string EventType { get; set; } = "Connected"; // Connected / Disconnected / Downgrade / Benchmark / SafeEject / UnexpectedDisconnect
    public string PhysicalPortKey { get; set; } = "";
    public string LogicalPortKey { get; set; } = "";
    public string? PortLabel { get; set; }
    public UsbSpeedCategory NegotiatedSpeed { get; set; } = UsbSpeedCategory.Unknown;
    public UsbSpeedCategory DeviceCapability { get; set; } = UsbSpeedCategory.Unknown;
    public int HubDepth { get; set; }
    public string? ParentHubName { get; set; }
    public string? DriveLetter { get; set; }
    public string? CableLabel { get; set; }
    public NotificationSeverity Severity { get; set; } = NotificationSeverity.Blue;
    public string? Summary { get; set; }
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class BenchmarkRecord
{
    public long Id { get; set; }
    public string DeviceIdentityKey { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string PhysicalPortKey { get; set; } = "";
    public string? PortLabel { get; set; }
    public string SetupLabel { get; set; } = "Default setup";
    public string CableLabel { get; set; } = "";
    public int HubDepth { get; set; }
    public string ConnectionPath { get; set; } = "Direct";
    public UsbSpeedCategory NegotiatedSpeed { get; set; } = UsbSpeedCategory.Unknown;
    public long TestSizeBytes { get; set; }
    public string Preset { get; set; } = "Quick";
    public bool WriteTestPerformed { get; set; }
    public bool UsedUnbufferedIo { get; set; }
    public bool IntegrityVerified { get; set; }
    public double ReadAvgMBps { get; set; }
    public double ReadPeakMBps { get; set; }
    public double? WriteAvgMBps { get; set; }
    public double? WritePeakMBps { get; set; }
    /// <summary>0..100 score reflecting throughput stability (100 - clamped CV%).</summary>
    public double ConsistencyPercent { get; set; }
    public double DurationSeconds { get; set; }
    public string TestConditions { get; set; } = "";
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public List<double> ReadSamplesMBps { get; set; } = [];
    public List<double> WriteSamplesMBps { get; set; } = [];
}

public sealed class PortRankingEntry
{
    public string PhysicalPortKey { get; init; } = "";
    public string PortLabel { get; init; } = "";
    public int HubDepth { get; init; }
    public UsbSpeedCategory BestNegotiatedSpeed { get; init; } = UsbSpeedCategory.Unknown;
    public int ConnectionCount { get; init; }
    public int BenchmarkCount { get; init; }
    public double? AverageReadMBps { get; init; }
    public double? AverageWriteMBps { get; init; }
    public double? ReadStdDevMBps { get; init; }
    public bool HasComparableMeasurements { get; init; }
    public string SummaryNote { get; init; } = "";
}

public sealed class PortMemoryRecommendation
{
    public string DeviceIdentityKey { get; init; } = "";
    public string RecommendationText { get; init; } = "";
    public string? BestNegotiatedPortKey { get; init; }
    public string? BestNegotiatedPortLabel { get; init; }
    public UsbSpeedCategory BestNegotiatedSpeed { get; init; } = UsbSpeedCategory.Unknown;
    public string? BestMeasuredPortKey { get; init; }
    public string? BestMeasuredPortLabel { get; init; }
    public double? BestMeasuredReadMBps { get; init; }
    public bool DifferenceIsMeaningful { get; init; }
    public List<PortRankingEntry> Rankings { get; init; } = [];
}

public sealed class LabComparisonResult
{
    public string BestSetupLabel { get; init; } = "";
    public double PercentageDifference { get; init; }
    public bool IsMeaningfulDifference { get; init; }
    public string Verdict { get; init; } = "";
    public List<LabSetupAggregate> Setups { get; init; } = [];
}

public sealed class LabSetupAggregate
{
    public string SetupLabel { get; init; } = "";
    public string CableLabel { get; init; } = "";
    public string PortLabel { get; init; } = "";
    public string ConnectionPath { get; init; } = "";
    public UsbSpeedCategory NegotiatedSpeed { get; init; } = UsbSpeedCategory.Unknown;
    public int RunCount { get; init; }
    public double AvgReadMBps { get; init; }
    public double? AvgWriteMBps { get; init; }
    public double ConsistencyPercent { get; init; }
    public double StdDevReadMBps { get; init; }
    public double DeltaPercentFromBest { get; init; }
}

public sealed class TransferEstimateOption
{
    public string Label { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public double EffectiveMBps { get; init; }
    public TimeSpan EstimatedTime { get; init; }
    public TimeSpan RangeLow { get; init; }
    public TimeSpan RangeHigh { get; init; }
    public bool BasedOnMeasuredData { get; init; }
    public string BasisLabel { get; init; } = "";
    public bool IsUncertain { get; init; }
}

public sealed class TransferEstimateResult
{
    public long TotalBytes { get; init; }
    public int FileCount { get; init; }
    public string SmallFileNote { get; init; } = "";
    public List<TransferEstimateOption> Options { get; init; } = [];
    public TimeSpan? PotentialTimeSaved { get; init; }
    public string Headline { get; init; } = "";
}

public sealed class StabilityReport
{
    public string DeviceIdentityKey { get; init; } = "";
    public string DeviceName { get; init; } = "";
    public int ConnectsLast7Days { get; init; }
    public int DisconnectsLast7Days { get; init; }
    public int UnexpectedDisconnectsLast7Days { get; init; }
    public int DowngradesLast7Days { get; init; }
    public string Status { get; init; } = "Stable";
    public NotificationSeverity Severity { get; init; } = NotificationSeverity.Green;
    public List<string> Recommendations { get; init; } = [];
}

public sealed class WeeklyUsbReport
{
    public DateTimeOffset PeriodStart { get; init; }
    public DateTimeOffset PeriodEnd { get; init; }
    public int TotalConnections { get; init; }
    public int UniqueDevices { get; init; }
    public int ConnectionDowngrades { get; init; }
    public int FrequentDisconnectDevices { get; init; }
    public string? FastestTestedSummary { get; init; }
    public List<string> Recommendations { get; init; } = [];
    public List<StabilityReport> DeviceStability { get; init; } = [];
    public string ToMarkdown()
    {
        var lines = new List<string>
        {
            $"# RightPort Weekly USB Report",
            $"Period: {PeriodStart:yyyy-MM-dd} to {PeriodEnd:yyyy-MM-dd}",
            "",
            $"- **Connections recorded:** {TotalConnections}",
            $"- **Unique devices:** {UniqueDevices}",
            $"- **Connection downgrades:** {ConnectionDowngrades}",
            $"- **Devices with unstable disconnects:** {FrequentDisconnectDevices}",
            $"- **Fastest tested setup:** {FastestTestedSummary ?? "No benchmarks run yet"}",
            "",
            "## Recommendations"
        };
        if (Recommendations.Count == 0)
            lines.Add("- No issues detected this week.");
        else
            foreach (var r in Recommendations) lines.Add($"- {r}");
        return string.Join(Environment.NewLine, lines);
    }
}

public sealed class AppSettings
{
    public bool IsDarkTheme { get; set; } = true;
    public bool NotificationsEnabled { get; set; } = true;
    public bool OnlyMeaningfulWarnings { get; set; } = true;
    public int NotificationDurationSeconds { get; set; } = 7;
    public bool SilentMode { get; set; }
    public bool GamingMode { get; set; }
    public bool PauseMonitoring { get; set; }
    public bool ConnectionLoggingEnabled { get; set; } = true;
    public bool LaunchAtStartup { get; set; }
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool ReducedMotion { get; set; }
    public bool ShowActivityWidget { get; set; }
    public bool WidgetAlwaysOnTop { get; set; } = true;
    public bool WidgetAutoHideInactive { get; set; } = true;
    public bool WidgetExpanded { get; set; }
    public double WidgetOpacity { get; set; } = 0.94;
    public bool GlobalHotkeyEnabled { get; set; } = true;
    public string GlobalHotkeyGesture { get; set; } = "Ctrl+Shift+U";
    public PortLayoutKind PortLayout { get; set; } = PortLayoutKind.Laptop;
}

public sealed class BenchmarkOptions
{
    public string TargetPath { get; init; } = "";
    public string VolumeRoot { get; init; } = "";
    public long TestSizeBytes { get; init; } = 100L * 1024 * 1024;
    public BenchmarkPreset Preset { get; init; } = BenchmarkPreset.Quick;
    public bool AllowWriteTest { get; init; }
    public bool UserConfirmedWriteConsent { get; init; }
    public bool PreferUnbufferedIo { get; init; } = true;
    public bool VerifyWrittenData { get; init; } = true;
    public uint SectorSize { get; init; } = 4096;
    public int ChunkSizeBytes { get; init; } = 4 * 1024 * 1024; // 4 MB aligned sequential blocks
}

public sealed class BenchmarkProgress
{
    public string Phase { get; init; } = "Preparing";
    public double PercentComplete { get; init; }
    public double CurrentMBps { get; init; }
    public double AverageMBps { get; init; }
    public double PeakMBps { get; init; }
    public bool IsWritePhase { get; init; }
}

public sealed class DiskThroughputSample
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
    public double ReadMBps { get; init; }
    public double WriteMBps { get; init; }
    public double ActivePercent { get; init; }
}

public sealed class SafeEjectResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public string VetoTypeName { get; init; } = "";
    public string VetoName { get; init; } = "";
}
