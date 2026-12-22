using System.Diagnostics;
using System.Security.Cryptography;
using RightPort.Core.Interfaces;
using RightPort.Core.Models;

namespace RightPort.Core.Services;

/// <summary>
/// Safe, user-initiated sequential storage benchmarking engine.
/// - Read-only by default (uses an existing user-selected file).
/// - Write tests require explicit opt-in consent, create a unique temp file only,
///   never overwrite existing files, never touch raw sectors, verify data when requested,
///   support immediate cancellation, and clean up ONLY files created by RightPort.
/// </summary>
public sealed class StorageBenchmarkEngine
{
    private readonly IUnbufferedFileIO _io;

    public StorageBenchmarkEngine(IUnbufferedFileIO io)
    {
        _io = io;
    }

    public static long GetSizeForPreset(BenchmarkPreset preset) => preset switch
    {
        BenchmarkPreset.Quick => 100L * 1024 * 1024,
        BenchmarkPreset.Standard => 500L * 1024 * 1024,
        BenchmarkPreset.Extended => 1024L * 1024 * 1024,
        _ => 100L * 1024 * 1024
    };

    public async Task<BenchmarkRecord> RunAsync(
        UsbDeviceInfo device,
        BenchmarkOptions options,
        string setupLabel,
        string cableLabel,
        IProgress<BenchmarkProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (options.AllowWriteTest && !options.UserConfirmedWriteConsent)
            throw new InvalidOperationException("Write benchmarking requires explicit user confirmation.");

        if (options.TestSizeBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "Test size must be positive.");

        return await Task.Run(() => Execute(device, options, setupLabel, cableLabel, progress, ct), ct);
    }

    private BenchmarkRecord Execute(
        UsbDeviceInfo device,
        BenchmarkOptions options,
        string setupLabel,
        string cableLabel,
        IProgress<BenchmarkProgress>? progress,
        CancellationToken ct)
    {
        uint sector = options.SectorSize >= 512 ? options.SectorSize : 4096;
        int chunkSize = AlignUp(Math.Clamp(options.ChunkSizeBytes, 64 * 1024, 8 * 1024 * 1024), (int)sector);
        byte[] buffer = new byte[chunkSize];

        string? createdTempFile = null;
        var readSamples = new List<double>();
        var writeSamples = new List<double>();
        bool usedUnbuffered = false;
        bool integrityOk = false;
        double writeAvg = 0, writePeak = 0;
        var totalSw = Stopwatch.StartNew();

        try
        {
            if (options.AllowWriteTest)
            {
                string root = string.IsNullOrWhiteSpace(options.VolumeRoot)
                    ? Path.GetPathRoot(options.TargetPath) ?? ""
                    : options.VolumeRoot;

                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                    throw new DirectoryNotFoundException("Target drive is not accessible or was disconnected.");

                var driveInfo = new DriveInfo(root);
                long requiredSpace = options.TestSizeBytes + (64L * 1024 * 1024); // keep 64 MB safety buffer
                if (driveInfo.AvailableFreeSpace < requiredSpace)
                    throw new IOException($"Not enough free space. Need {UsbSpeedClassifier.FormatBytes(requiredSpace)} free (includes 64 MB safety margin).");

                // Unique file name guaranteed not to overwrite any existing user file.
                createdTempFile = Path.Combine(root, $"RightPort_TempBench_{Guid.NewGuid():N}.tmp");
                if (File.Exists(createdTempFile))
                    throw new IOException("Refusing to overwrite an existing file.");

                // Fill buffer with deterministic pseudo-random bytes so compression/zero-dedup cannot skew speed.
                RandomNumberGenerator.Fill(buffer);
                byte expectedFirstByte = buffer[0];
                byte expectedLastByte = buffer[chunkSize - 1];

                long bytesToWrite = AlignUpLong(options.TestSizeBytes, chunkSize);
                long written = 0;
                var phaseSw = Stopwatch.StartNew();

                using (var writer = _io.OpenWrite(createdTempFile, options.PreferUnbufferedIo, writeThrough: true, sector))
                {
                    usedUnbuffered = writer.UsedUnbufferedIo;
                    while (written < bytesToWrite)
                    {
                        ct.ThrowIfCancellationRequested();
                        var stepSw = Stopwatch.StartNew();
                        writer.WriteAligned(buffer, chunkSize);
                        stepSw.Stop();
                        written += chunkSize;

                        double mbps = chunkSize / (1024d * 1024d) / Math.Max(0.0001, stepSw.Elapsed.TotalSeconds);
                        writeSamples.Add(mbps);
                        writePeak = Math.Max(writePeak, mbps);
                        double avgSoFar = (written / (1024d * 1024d)) / Math.Max(0.0001, phaseSw.Elapsed.TotalSeconds);
                        progress?.Report(new BenchmarkProgress
                        {
                            Phase = "Writing temporary test file",
                            PercentComplete = (double)written / bytesToWrite * 45.0,
                            CurrentMBps = mbps,
                            AverageMBps = avgSoFar,
                            PeakMBps = writePeak,
                            IsWritePhase = true
                        });
                    }
                    writer.Flush();
                }

                phaseSw.Stop();
                writeAvg = (written / (1024d * 1024d)) / Math.Max(0.0001, phaseSw.Elapsed.TotalSeconds);

                // Read back & optionally verify integrity
                long readBack = 0;
                var rSw = Stopwatch.StartNew();
                bool dataMatched = true;
                using (var reader = _io.OpenRead(createdTempFile, options.PreferUnbufferedIo, sector))
                {
                    while (readBack < bytesToWrite)
                    {
                        ct.ThrowIfCancellationRequested();
                        var stepSw = Stopwatch.StartNew();
                        int got = reader.ReadAligned(buffer, chunkSize);
                        stepSw.Stop();
                        if (got <= 0) break;

                        if (options.VerifyWrittenData && readBack == 0 && got >= chunkSize)
                        {
                            if (buffer[0] != expectedFirstByte || buffer[chunkSize - 1] != expectedLastByte)
                                dataMatched = false;
                        }

                        readBack += got;
                        double mbps = got / (1024d * 1024d) / Math.Max(0.0001, stepSw.Elapsed.TotalSeconds);
                        readSamples.Add(mbps);
                        double avgSoFar = (readBack / (1024d * 1024d)) / Math.Max(0.0001, rSw.Elapsed.TotalSeconds);
                        progress?.Report(new BenchmarkProgress
                        {
                            Phase = "Reading & verifying",
                            PercentComplete = 45.0 + (double)readBack / bytesToWrite * 55.0,
                            CurrentMBps = mbps,
                            AverageMBps = avgSoFar,
                            PeakMBps = readSamples.Max(),
                            IsWritePhase = false
                        });
                    }
                }
                rSw.Stop();
                integrityOk = options.VerifyWrittenData && dataMatched;
                double readAvg = (readBack / (1024d * 1024d)) / Math.Max(0.0001, rSw.Elapsed.TotalSeconds);
                double readPeak = readSamples.Count > 0 ? readSamples.Max() : readAvg;
                double consistency = ComputeConsistency(readSamples);
                totalSw.Stop();

                return new BenchmarkRecord
                {
                    DeviceIdentityKey = device.IdentityKey,
                    DeviceName = device.EffectiveName,
                    PhysicalPortKey = device.PhysicalPortKey,
                    PortLabel = device.PhysicalPortLabel ?? device.LocationInfo,
                    SetupLabel = string.IsNullOrWhiteSpace(setupLabel) ? "Default setup" : setupLabel.Trim(),
                    CableLabel = cableLabel.Trim(),
                    HubDepth = device.HubDepth,
                    ConnectionPath = device.ConnectionPathLabel,
                    NegotiatedSpeed = device.NegotiatedSpeed,
                    TestSizeBytes = bytesToWrite,
                    Preset = options.Preset.ToString(),
                    WriteTestPerformed = true,
                    UsedUnbufferedIo = usedUnbuffered,
                    IntegrityVerified = integrityOk,
                    ReadAvgMBps = Math.Round(readAvg, 2),
                    ReadPeakMBps = Math.Round(readPeak, 2),
                    WriteAvgMBps = Math.Round(writeAvg, 2),
                    WritePeakMBps = Math.Round(writePeak, 2),
                    ConsistencyPercent = Math.Round(consistency, 1),
                    DurationSeconds = Math.Round(totalSw.Elapsed.TotalSeconds, 2),
                    TestConditions = usedUnbuffered ? "Unbuffered + Write-Through (4K aligned)" : "Buffered fallback (OS cache may affect peaks)",
                    Timestamp = DateTimeOffset.UtcNow,
                    ReadSamplesMBps = readSamples,
                    WriteSamplesMBps = writeSamples
                };
            }
            else
            {
                // Read-only default mode on a user-selected existing file
                if (string.IsNullOrWhiteSpace(options.TargetPath) || !File.Exists(options.TargetPath))
                    throw new FileNotFoundException("Select an existing file on the USB drive for read-only benchmarking.");

                using var reader = _io.OpenRead(options.TargetPath, options.PreferUnbufferedIo, sector);
                usedUnbuffered = reader.UsedUnbufferedIo;
                long fileLen = reader.Length;
                if (fileLen < 1024 * 1024)
                    throw new IOException("Selected file is smaller than 1 MB. Choose a larger file for meaningful results.");

                long targetBytes = Math.Min(options.TestSizeBytes, fileLen);
                long totalRead = 0;
                var rSw = Stopwatch.StartNew();

                while (totalRead < targetBytes)
                {
                    ct.ThrowIfCancellationRequested();
                    int remaining = (int)Math.Min(chunkSize, targetBytes - totalRead);
                    int toRead = usedUnbuffered ? AlignDown(remaining, (int)sector) : remaining;
                    if (toRead <= 0) break;

                    var stepSw = Stopwatch.StartNew();
                    int got = reader.ReadAligned(buffer, toRead);
                    stepSw.Stop();
                    if (got <= 0) break;

                    totalRead += got;
                    double mbps = got / (1024d * 1024d) / Math.Max(0.0001, stepSw.Elapsed.TotalSeconds);
                    readSamples.Add(mbps);
                    double avgSoFar = (totalRead / (1024d * 1024d)) / Math.Max(0.0001, rSw.Elapsed.TotalSeconds);
                    progress?.Report(new BenchmarkProgress
                    {
                        Phase = "Reading existing file (read-only)",
                        PercentComplete = (double)totalRead / targetBytes * 100.0,
                        CurrentMBps = mbps,
                        AverageMBps = avgSoFar,
                        PeakMBps = readSamples.Max(),
                        IsWritePhase = false
                    });
                }

                rSw.Stop();
                totalSw.Stop();
                double readAvg = (totalRead / (1024d * 1024d)) / Math.Max(0.0001, rSw.Elapsed.TotalSeconds);
                double readPeak = readSamples.Count > 0 ? readSamples.Max() : readAvg;
                double consistency = ComputeConsistency(readSamples);

                return new BenchmarkRecord
                {
                    DeviceIdentityKey = device.IdentityKey,
                    DeviceName = device.EffectiveName,
                    PhysicalPortKey = device.PhysicalPortKey,
                    PortLabel = device.PhysicalPortLabel ?? device.LocationInfo,
                    SetupLabel = string.IsNullOrWhiteSpace(setupLabel) ? "Read-only test" : setupLabel.Trim(),
                    CableLabel = cableLabel.Trim(),
                    HubDepth = device.HubDepth,
                    ConnectionPath = device.ConnectionPathLabel,
                    NegotiatedSpeed = device.NegotiatedSpeed,
                    TestSizeBytes = totalRead,
                    Preset = options.Preset.ToString(),
                    WriteTestPerformed = false,
                    UsedUnbufferedIo = usedUnbuffered,
                    IntegrityVerified = false,
                    ReadAvgMBps = Math.Round(readAvg, 2),
                    ReadPeakMBps = Math.Round(readPeak, 2),
                    ConsistencyPercent = Math.Round(consistency, 1),
                    DurationSeconds = Math.Round(totalSw.Elapsed.TotalSeconds, 2),
                    TestConditions = usedUnbuffered ? "Read-only unbuffered (OS cache bypassed)" : "Read-only buffered fallback",
                    Timestamp = DateTimeOffset.UtcNow,
                    ReadSamplesMBps = readSamples
                };
            }
        }
        finally
        {
            // Strictly delete ONLY the unique temp file created by RightPort in this run.
            if (createdTempFile != null)
            {
                try
                {
                    if (File.Exists(createdTempFile))
                        File.Delete(createdTempFile);
                }
                catch
                {
                    // Device may have been unplugged mid-test; never crash during cleanup.
                }
            }
        }
    }

    private static double ComputeConsistency(IReadOnlyList<double> samples)
    {
        if (samples.Count < 2) return 100.0;
        double mean = samples.Average();
        if (mean <= 0.01) return 0;
        double cv = FastestPortMemoryService.StdDev(samples) / mean * 100.0;
        return Math.Clamp(100.0 - cv, 0, 100);
    }

    private static int AlignUp(int value, int alignment) =>
        ((value + alignment - 1) / alignment) * alignment;

    private static long AlignUpLong(long value, long alignment) =>
        ((value + alignment - 1) / alignment) * alignment;

    private static int AlignDown(int value, int alignment) =>
        (value / alignment) * alignment;
}
