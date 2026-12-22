using RightPort.Core.Models;

namespace RightPort.Core.Services;

public sealed class ConnectionLabService
{
    public LabComparisonResult CompareSetups(IReadOnlyList<BenchmarkRecord> records)
    {
        if (records.Count == 0)
        {
            return new LabComparisonResult
            {
                Verdict = "Run at least two labeled setups in Connection Lab to compare cables, hubs, or ports."
            };
        }

        var grouped = records
            .GroupBy(r => string.IsNullOrWhiteSpace(r.SetupLabel) ? "Unnamed setup" : r.SetupLabel.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var latest = g.OrderByDescending(x => x.Timestamp).First();
                var reads = g.Select(x => x.ReadAvgMBps).ToList();
                var writes = g.Where(x => x.WriteAvgMBps.HasValue).Select(x => x.WriteAvgMBps!.Value).ToList();
                return new LabSetupAggregate
                {
                    SetupLabel = g.Key,
                    CableLabel = latest.CableLabel,
                    PortLabel = latest.PortLabel ?? "Unmapped port",
                    ConnectionPath = latest.ConnectionPath,
                    NegotiatedSpeed = latest.NegotiatedSpeed,
                    RunCount = g.Count(),
                    AvgReadMBps = reads.Average(),
                    AvgWriteMBps = writes.Count > 0 ? writes.Average() : null,
                    ConsistencyPercent = g.Average(x => x.ConsistencyPercent),
                    StdDevReadMBps = FastestPortMemoryService.StdDev(reads)
                };
            })
            .OrderByDescending(x => x.AvgReadMBps)
            .ToList();

        double bestAvg = Math.Max(0.1, grouped[0].AvgReadMBps);
        var withDeltas = grouped.Select(s => new LabSetupAggregate
        {
            SetupLabel = s.SetupLabel,
            CableLabel = s.CableLabel,
            PortLabel = s.PortLabel,
            ConnectionPath = s.ConnectionPath,
            NegotiatedSpeed = s.NegotiatedSpeed,
            RunCount = s.RunCount,
            AvgReadMBps = s.AvgReadMBps,
            AvgWriteMBps = s.AvgWriteMBps,
            ConsistencyPercent = s.ConsistencyPercent,
            StdDevReadMBps = s.StdDevReadMBps,
            DeltaPercentFromBest = s.SetupLabel == grouped[0].SetupLabel ? 0 : ((s.AvgReadMBps - bestAvg) / bestAvg) * 100.0
        }).ToList();

        if (withDeltas.Count == 1)
        {
            return new LabComparisonResult
            {
                BestSetupLabel = withDeltas[0].SetupLabel,
                Verdict = $"Baseline saved: {withDeltas[0].SetupLabel} ({withDeltas[0].AvgReadMBps:F1} MB/s read). Safely reconnect with another cable, hub, or port and run the same test.",
                Setups = withDeltas
            };
        }

        var best = withDeltas[0];
        var second = withDeltas[1];
        double pctGain = ((best.AvgReadMBps - second.AvgReadMBps) / Math.Max(0.1, second.AvgReadMBps)) * 100.0;
        double noise = Math.Max(best.StdDevReadMBps, second.StdDevReadMBps);
        bool repeated = best.RunCount >= 2 && second.RunCount >= 2;
        bool meaningful = pctGain >= 15.0 || (repeated && pctGain >= 8.0 && (best.AvgReadMBps - second.AvgReadMBps) > noise * 1.5);

        string verdict = meaningful
            ? $"{best.SetupLabel} is meaningfully faster (+{pctGain:F0}% vs {second.SetupLabel})."
            : repeated
                ? $"Difference between {best.SetupLabel} and {second.SetupLabel} ({pctGain:F1}%) is within normal run-to-run variance."
                : $"{best.SetupLabel} leads by {pctGain:F1}%, but repeat each setup at least twice to confirm it isn't temporary cache or disk variance.";

        return new LabComparisonResult
        {
            BestSetupLabel = best.SetupLabel,
            PercentageDifference = pctGain,
            IsMeaningfulDifference = meaningful,
            Verdict = verdict,
            Setups = withDeltas
        };
    }
}

public sealed class StabilityAnalyzer
{
    public List<StabilityReport> Analyze(IReadOnlyList<ConnectionEventRecord> events, DateTimeOffset nowUtc)
    {
        var cutoff = nowUtc.AddDays(-7);
        var recent = events.Where(e => e.Timestamp >= cutoff).ToList();

        return recent
            .GroupBy(e => e.DeviceIdentityKey)
            .Select(g =>
            {
                string name = g.OrderByDescending(x => x.Timestamp).First().DeviceName;
                int connects = g.Count(x => x.EventType is "Connected" or "Downgrade");
                int disconnects = g.Count(x => x.EventType is "Disconnected" or "UnexpectedDisconnect");
                int unexpected = g.Count(x => x.EventType == "UnexpectedDisconnect");
                int downgrades = g.Count(x => x.EventType == "Downgrade");

                var recs = new List<string>();
                string status = "Stable";
                var severity = NotificationSeverity.Green;

                if (unexpected >= 3 || disconnects >= 10)
                {
                    status = "Unstable";
                    severity = NotificationSeverity.Red;
                    recs.Add("Multiple drops recorded. Connect directly to a PC port and test with a known-good cable.");
                    recs.Add("Avoid unpowered hubs for external HDDs and use Safe Eject before unplugging.");
                }
                else if (unexpected >= 1 || downgrades >= 2)
                {
                    status = "Watch";
                    severity = NotificationSeverity.Amber;
                    if (unexpected >= 1) recs.Add("Unexpected disconnect detected — verify plug fit and hub power.");
                    if (downgrades >= 2) recs.Add("Repeated USB 2.0 downgrades — use your mapped SuperSpeed port.");
                }

                return new StabilityReport
                {
                    DeviceIdentityKey = g.Key,
                    DeviceName = name,
                    ConnectsLast7Days = connects,
                    DisconnectsLast7Days = disconnects,
                    UnexpectedDisconnectsLast7Days = unexpected,
                    DowngradesLast7Days = downgrades,
                    Status = status,
                    Severity = severity,
                    Recommendations = recs
                };
            })
            .OrderByDescending(r => r.Severity)
            .ThenByDescending(r => r.UnexpectedDisconnectsLast7Days)
            .ToList();
    }
}

public sealed class WeeklyReportService
{
    private readonly StabilityAnalyzer _stability = new();

    public WeeklyUsbReport BuildReport(
        IReadOnlyList<ConnectionEventRecord> events,
        IReadOnlyList<BenchmarkRecord> benchmarks,
        DateTimeOffset nowUtc)
    {
        var start = nowUtc.AddDays(-7);
        var weekEvents = events.Where(e => e.Timestamp >= start).ToList();
        var weekBench = benchmarks.Where(b => b.Timestamp >= start).ToList();
        var stability = _stability.Analyze(weekEvents, nowUtc);

        var fastest = weekBench.OrderByDescending(b => b.ReadAvgMBps).FirstOrDefault();
        var recs = new List<string>();

        int downgrades = weekEvents.Count(e => e.EventType == "Downgrade");
        if (downgrades > 0)
            recs.Add($"{downgrades} slower connection event(s) occurred this week. Review Port Map to stick to SuperSpeed ports.");

        int unstable = stability.Count(s => s.Severity >= NotificationSeverity.Amber);
        if (unstable > 0)
            recs.Add($"{unstable} device(s) showed downgrades or unexpected disconnects — check direct port connections and cables.");

        if (weekBench.Count == 0 && weekEvents.Any(e => e.Category is UsbDeviceCategory.ExternalHdd or UsbDeviceCategory.ExternalSsd or UsbDeviceCategory.FlashDrive))
            recs.Add("Run a quick read-only benchmark on your storage device to unlock measured transfer time estimates.");

        return new WeeklyUsbReport
        {
            PeriodStart = start,
            PeriodEnd = nowUtc,
            TotalConnections = weekEvents.Count(e => e.EventType is "Connected" or "Downgrade"),
            UniqueDevices = weekEvents.Select(e => e.DeviceIdentityKey).Distinct().Count(),
            ConnectionDowngrades = downgrades,
            FrequentDisconnectDevices = stability.Count(s => s.UnexpectedDisconnectsLast7Days >= 2),
            FastestTestedSummary = fastest != null
                ? $"{fastest.DeviceName} — {fastest.ReadAvgMBps:F0} MB/s on {fastest.PortLabel ?? fastest.SetupLabel} ({UsbSpeedClassifier.ToShortName(fastest.NegotiatedSpeed)})"
                : null,
            Recommendations = recs,
            DeviceStability = stability
        };
    }
}
