using RightPort.Core.Models;

namespace RightPort.Core.Services;

/// <summary>
/// Estimates real-world file transfer durations from measured benchmarks whenever available,
/// incorporating source read cap, destination write cap, and small-file metadata overhead.
/// Outputs ranges when exact predictions are unreliable.
/// </summary>
public sealed class TransferEstimatorService
{
    public TransferEstimateResult Estimate(
        long totalBytes,
        int fileCount,
        IReadOnlyList<BenchmarkRecord> deviceBenchmarks,
        double? sourceReadCapMBps = null,
        UsbDeviceCategory category = UsbDeviceCategory.ExternalHdd,
        IReadOnlyList<UsbSpeedCategory>? extraFallbackScenarios = null)
    {
        if (totalBytes <= 0)
        {
            return new TransferEstimateResult
            {
                TotalBytes = 0,
                FileCount = fileCount,
                Headline = "Enter a transfer size or choose files/folders to estimate."
            };
        }

        double totalMB = totalBytes / (1024d * 1024d);
        double avgFileBytes = fileCount > 0 ? totalBytes / (double)fileCount : totalBytes;

        // Small-file overhead multiplier (filesystem metadata + random seek penalty).
        double overheadFactor = 1.0;
        string smallFileNote = "Large sequential workload — throughput stays close to sustained speed.";
        if (fileCount >= 100 && avgFileBytes < 64 * 1024)
        {
            overheadFactor = category == UsbDeviceCategory.ExternalHdd ? 4.2 : 2.1;
            smallFileNote = $"Many tiny files ({fileCount:N0}, avg {UsbSpeedClassifier.FormatBytes((long)avgFileBytes)}). Metadata & seek overhead heavily slow transfers.";
        }
        else if (fileCount >= 100 && avgFileBytes < 512 * 1024)
        {
            overheadFactor = category == UsbDeviceCategory.ExternalHdd ? 2.4 : 1.45;
            smallFileNote = $"Small-file mix ({fileCount:N0} files, avg {UsbSpeedClassifier.FormatBytes((long)avgFileBytes)}). Expect noticeable overhead vs single large files.";
        }
        else if (fileCount >= 200 && avgFileBytes < 4 * 1024 * 1024)
        {
            overheadFactor = category == UsbDeviceCategory.ExternalHdd ? 1.35 : 1.15;
            smallFileNote = $"Medium-small files ({fileCount:N0}). Minor filesystem overhead applied.";
        }

        var options = new List<TransferEstimateOption>();

        // 1. Measured setups grouped by SetupLabel + Port
        var groups = deviceBenchmarks
            .GroupBy(b => $"{b.SetupLabel}|{b.PhysicalPortKey}", StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Average(x => x.WriteAvgMBps ?? x.ReadAvgMBps))
            .ToList();

        foreach (var g in groups)
        {
            var latest = g.OrderByDescending(x => x.Timestamp).First();
            bool hasWrite = g.Any(x => x.WriteAvgMBps.HasValue);
            double destSpeed = hasWrite
                ? g.Where(x => x.WriteAvgMBps.HasValue).Average(x => x.WriteAvgMBps!.Value)
                : g.Average(x => x.ReadAvgMBps) * (category == UsbDeviceCategory.ExternalHdd ? 0.90 : 0.85);

            double rawBottleneck = sourceReadCapMBps.HasValue
                ? Math.Min(destSpeed, sourceReadCapMBps.Value)
                : destSpeed;

            double effective = Math.Max(0.1, rawBottleneck / overheadFactor);
            var est = TimeSpan.FromSeconds(totalMB / effective);
            double uncertainty = (hasWrite ? 0.14 : 0.25) + (overheadFactor > 1.2 ? 0.18 : 0.0);

            options.Add(new TransferEstimateOption
            {
                Label = latest.SetupLabel != "Default setup" ? latest.SetupLabel : (latest.PortLabel ?? UsbSpeedClassifier.ToShortName(latest.NegotiatedSpeed)),
                Subtitle = $"{UsbSpeedClassifier.ToShortName(latest.NegotiatedSpeed)} · {latest.ConnectionPath}",
                EffectiveMBps = effective,
                EstimatedTime = est,
                RangeLow = TimeSpan.FromSeconds(est.TotalSeconds * Math.Max(0.5, 1.0 - uncertainty)),
                RangeHigh = TimeSpan.FromSeconds(est.TotalSeconds * (1.0 + uncertainty)),
                BasedOnMeasuredData = true,
                BasisLabel = hasWrite ? "Measured write/read" : "Estimated from measured read",
                IsUncertain = !hasWrite || overheadFactor > 1.2
            });
        }

        // 2. Fallback rough scenarios only when user has fewer than 2 measured setups
        if (options.Count == 0)
        {
            var defaults = extraFallbackScenarios ??
                [UsbSpeedCategory.HighSpeed, UsbSpeedCategory.SuperSpeed];
            foreach (var sp in defaults.Distinct())
            {
                double refSpeed = UsbSpeedClassifier.GetReferencePracticalMBps(sp, category) ?? 30.0;
                double rawBottleneck = sourceReadCapMBps.HasValue ? Math.Min(refSpeed, sourceReadCapMBps.Value) : refSpeed;
                double effective = Math.Max(0.1, rawBottleneck / overheadFactor);
                var est = TimeSpan.FromSeconds(totalMB / effective);
                options.Add(new TransferEstimateOption
                {
                    Label = $"{UsbSpeedClassifier.ToShortName(sp)} (unmeasured reference)",
                    Subtitle = "Run Speed Test to replace with real measurements",
                    EffectiveMBps = effective,
                    EstimatedTime = est,
                    RangeLow = TimeSpan.FromSeconds(est.TotalSeconds * 0.7),
                    RangeHigh = TimeSpan.FromSeconds(est.TotalSeconds * 1.45),
                    BasedOnMeasuredData = false,
                    BasisLabel = "Reference range (not measured)",
                    IsUncertain = true
                });
            }
        }

        TimeSpan? saved = null;
        string headline;
        if (options.Count >= 2)
        {
            var fastest = options.MinBy(o => o.EstimatedTime)!;
            var slowest = options.MaxBy(o => o.EstimatedTime)!;
            if (slowest.EstimatedTime > fastest.EstimatedTime + TimeSpan.FromSeconds(5))
            {
                saved = slowest.EstimatedTime - fastest.EstimatedTime;
                headline = $"Potential time saved: {UsbSpeedClassifier.FormatDuration(saved.Value)} ({fastest.Label} vs {slowest.Label})";
            }
            else
            {
                headline = "Tested setups produce nearly identical transfer times.";
            }
        }
        else
        {
            var only = options[0];
            headline = $"Estimated transfer time: {UsbSpeedClassifier.FormatDuration(only.EstimatedTime)} ({only.BasisLabel})";
        }

        return new TransferEstimateResult
        {
            TotalBytes = totalBytes,
            FileCount = Math.Max(1, fileCount),
            SmallFileNote = smallFileNote,
            Options = options.OrderBy(o => o.EstimatedTime).ToList(),
            PotentialTimeSaved = saved,
            Headline = headline
        };
    }

    /// <summary>
    /// Computes size & file count of user-selected paths WITHOUT reading file contents.
    /// </summary>
    public static (long TotalBytes, int FileCount) InspectSelectionMetadata(IEnumerable<string> paths, CancellationToken ct = default)
    {
        long total = 0;
        int count = 0;
        foreach (var path in paths)
        {
            ct.ThrowIfCancellationRequested();
            if (File.Exists(path))
            {
                var fi = new FileInfo(path);
                total += fi.Length;
                count++;
            }
            else if (Directory.Exists(path))
            {
                var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
                foreach (var fi in new DirectoryInfo(path).EnumerateFiles("*", opts))
                {
                    ct.ThrowIfCancellationRequested();
                    total += fi.Length;
                    count++;
                }
            }
        }
        return (total, count);
    }
}
