using RightPort.Core.Models;

namespace RightPort.Core.Services;

/// <summary>
/// Ranks physical ports from historical connections and comparable benchmarks.
/// Clearly separates fastest observed negotiated link from fastest measured file transfer.
/// Does not claim a minor speed difference proves one physical port is superior.
/// </summary>
public sealed class FastestPortMemoryService
{
    public PortMemoryRecommendation BuildRecommendation(
        string deviceIdentityKey,
        IReadOnlyList<ConnectionEventRecord> events,
        IReadOnlyList<BenchmarkRecord> benchmarks,
        IReadOnlyDictionary<string, string> portLabels)
    {
        var devEvents = events.Where(e => e.DeviceIdentityKey == deviceIdentityKey && e.EventType is "Connected" or "Downgrade").ToList();
        var devBench = benchmarks.Where(b => b.DeviceIdentityKey == deviceIdentityKey).ToList();

        var allPortKeys = devEvents.Select(e => e.PhysicalPortKey)
            .Concat(devBench.Select(b => b.PhysicalPortKey))
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var rankings = new List<PortRankingEntry>();
        foreach (var pk in allPortKeys)
        {
            var pe = devEvents.Where(e => string.Equals(e.PhysicalPortKey, pk, StringComparison.OrdinalIgnoreCase)).ToList();
            var pb = devBench.Where(b => string.Equals(b.PhysicalPortKey, pk, StringComparison.OrdinalIgnoreCase)).ToList();
            var label = portLabels.TryGetValue(pk, out var mapped) && !string.IsNullOrWhiteSpace(mapped)
                ? mapped
                : (pe.LastOrDefault()?.PortLabel ?? pb.LastOrDefault()?.PortLabel ?? ShortenPortKey(pk));

            var bestSpeed = pe.Select(x => x.NegotiatedSpeed)
                .Concat(pb.Select(x => x.NegotiatedSpeed))
                .DefaultIfEmpty(UsbSpeedCategory.Unknown)
                .Max();

            double? avgRead = pb.Count > 0 ? pb.Average(x => x.ReadAvgMBps) : null;
            double? avgWrite = pb.Where(x => x.WriteAvgMBps.HasValue).Select(x => x.WriteAvgMBps!.Value).ToList() is { Count: > 0 } ws
                ? ws.Average()
                : null;
            double? stdDev = pb.Count >= 2 ? StdDev(pb.Select(x => x.ReadAvgMBps).ToList()) : null;

            rankings.Add(new PortRankingEntry
            {
                PhysicalPortKey = pk,
                PortLabel = label,
                HubDepth = pe.LastOrDefault()?.HubDepth ?? pb.LastOrDefault()?.HubDepth ?? 0,
                BestNegotiatedSpeed = bestSpeed,
                ConnectionCount = pe.Count,
                BenchmarkCount = pb.Count,
                AverageReadMBps = avgRead,
                AverageWriteMBps = avgWrite,
                ReadStdDevMBps = stdDev,
                HasComparableMeasurements = pb.Count >= 2,
                SummaryNote = avgRead.HasValue
                    ? $"{avgRead:F0} MB/s avg read ({pb.Count} test{(pb.Count == 1 ? "" : "s")})"
                    : $"{UsbSpeedClassifier.ToShortName(bestSpeed)} observed ({pe.Count}x)"
            });
        }

        var bestNegotiated = rankings
            .Where(r => r.BestNegotiatedSpeed != UsbSpeedCategory.Unknown)
            .OrderByDescending(r => r.BestNegotiatedSpeed)
            .ThenBy(r => r.HubDepth)
            .ThenByDescending(r => r.AverageReadMBps ?? 0)
            .FirstOrDefault();

        var measuredList = rankings
            .Where(r => r.AverageReadMBps.HasValue)
            .OrderByDescending(r => r.AverageReadMBps!.Value)
            .ToList();

        var bestMeasured = measuredList.FirstOrDefault();
        bool meaningful = false;
        string text;

        if (measuredList.Count >= 2)
        {
            var second = measuredList[1];
            double diffPct = (bestMeasured!.AverageReadMBps!.Value - second.AverageReadMBps!.Value) / Math.Max(0.1, second.AverageReadMBps.Value) * 100.0;
            double noise = Math.Max(bestMeasured.ReadStdDevMBps ?? 4.0, second.ReadStdDevMBps ?? 4.0);
            double absDiff = bestMeasured.AverageReadMBps.Value - second.AverageReadMBps.Value;
            meaningful = diffPct >= 8.0 && absDiff > noise * 1.5;

            text = meaningful
                ? $"Your best measured performance was on {bestMeasured.PortLabel} ({bestMeasured.AverageReadMBps:F0} MB/s), {diffPct:F0}% faster than {second.PortLabel} ({second.AverageReadMBps:F0} MB/s)."
                : $"Measured speeds on {bestMeasured.PortLabel} ({bestMeasured.AverageReadMBps:F0} MB/s) and {second.PortLabel} ({second.AverageReadMBps:F0} MB/s) are within normal variance — neither port is proven faster yet.";
        }
        else if (bestMeasured != null)
        {
            text = $"Fastest measured setup so far: {bestMeasured.PortLabel} at {bestMeasured.AverageReadMBps:F0} MB/s. Test another port in Connection Lab to compare.";
        }
        else if (bestNegotiated != null)
        {
            text = $"Fastest observed connection: {bestNegotiated.PortLabel} ({UsbSpeedClassifier.ToShortName(bestNegotiated.BestNegotiatedSpeed)}). Run a safe read-only benchmark to measure actual MB/s.";
        }
        else
        {
            text = "No historical connections recorded for this device yet.";
        }

        return new PortMemoryRecommendation
        {
            DeviceIdentityKey = deviceIdentityKey,
            RecommendationText = text,
            BestNegotiatedPortKey = bestNegotiated?.PhysicalPortKey,
            BestNegotiatedPortLabel = bestNegotiated?.PortLabel,
            BestNegotiatedSpeed = bestNegotiated?.BestNegotiatedSpeed ?? UsbSpeedCategory.Unknown,
            BestMeasuredPortKey = bestMeasured?.PhysicalPortKey,
            BestMeasuredPortLabel = bestMeasured?.PortLabel,
            BestMeasuredReadMBps = bestMeasured?.AverageReadMBps,
            DifferenceIsMeaningful = meaningful,
            Rankings = rankings
                .OrderByDescending(r => r.AverageReadMBps ?? -1)
                .ThenByDescending(r => r.BestNegotiatedSpeed)
                .ThenBy(r => r.HubDepth)
                .ToList()
        };
    }

    public static double StdDev(IReadOnlyList<double> values)
    {
        if (values.Count < 2) return 0;
        double mean = values.Average();
        double sumSq = values.Sum(v => (v - mean) * (v - mean));
        return Math.Sqrt(sumSq / (values.Count - 1));
    }

    private static string ShortenPortKey(string key) =>
        key.Length > 18 ? $"Port …{key[^12..]}" : key;
}
