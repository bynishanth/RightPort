using System.Runtime.InteropServices;
using RightPort.Core.Models;
using RightPort.Core.Services;
using RightPort.Core.Storage;
using RightPort.Windows;
using Xunit;
using Xunit.Abstractions;

namespace RightPort.Tests;

public class CoreEngineTests
{
    [Fact]
    public void SpeedClassifier_NeverInfersNegotiatedSpeedFromBcdUsbOrTypeC()
    {
        var (speed, mbps) = UsbSpeedClassifier.ClassifyNegotiatedSpeed(
            exAvailable: true,
            exSpeedByte: 2, // HighSpeed (USB 2.0)
            exV2Available: true,
            operatingSuperSpeedOrHigher: false,
            operatingSuperSpeedPlusOrHigher: false,
            bosAdvertisedMaxGbps: 10);

        Assert.Equal(UsbSpeedCategory.HighSpeed, speed);
        Assert.Equal(480, mbps);

        var cap = UsbSpeedClassifier.ClassifyDeviceCapability(
            exV2Available: true,
            capableSuperSpeedOrHigher: true,
            capableSuperSpeedPlusOrHigher: true,
            bcdUsb: 0x0320,
            bosAdvertisedMaxGbps: 10,
            negotiatedSpeed: speed);

        Assert.Equal(UsbSpeedCategory.SuperSpeedPlus, cap);

        // Missing EX data returns Unknown, never guesses from BOS or bcdUSB
        var (unk, unkMbps) = UsbSpeedClassifier.ClassifyNegotiatedSpeed(
            exAvailable: false, exSpeedByte: 3, exV2Available: false,
            operatingSuperSpeedOrHigher: false, operatingSuperSpeedPlusOrHigher: false, bosAdvertisedMaxGbps: 20);
        Assert.Equal(UsbSpeedCategory.Unknown, unk);
        Assert.Null(unkMbps);
    }

    [Fact]
    public void DeviceIdentity_HashesSerialAndNeverMergesIdenticalSerialLessDevices()
    {
        var salt = DeviceIdentityService.CreateRandomSalt();
        var svc = new DeviceIdentityService(salt);

        // Unique serial stays stable across different ports (synthetic fixture)
        var a1 = svc.BuildIdentity(0x0BC2, 0x2030, "TESTSN0001", @"USB\VID_0BC2&PID_2030\TESTSN0001", "hub1:13");
        var a2 = svc.BuildIdentity(0x0BC2, 0x2030, "TESTSN0001", @"USB\VID_0BC2&PID_2030\TESTSN0001", "hub1:4");
        Assert.True(a1.HasUniqueSerial);
        Assert.False(a1.IsAmbiguous);
        Assert.Equal(a1.IdentityKey, a2.IdentityKey);
        Assert.DoesNotContain("TESTSN0001", a1.IdentityKey, StringComparison.OrdinalIgnoreCase);

        // Two identical drives without unique serials MUST NOT merge!
        var d1 = svc.BuildIdentity(0x152D, 0x0578, "000000000000", @"USB\VID_152D&PID_0578\5&1111&0&1", "hub1:1");
        var d2 = svc.BuildIdentity(0x152D, 0x0578, "000000000000", @"USB\VID_152D&PID_0578\5&1111&0&2", "hub1:2");
        Assert.False(d1.HasUniqueSerial);
        Assert.True(d1.IsAmbiguous);
        Assert.NotEqual(d1.IdentityKey, d2.IdentityKey);
    }

    [Fact]
    public void CompanionPortCorrelator_MergesUsb2AndUsb3PortsIntoOnePhysicalPort()
    {
        var ports = new List<PhysicalPortDescriptor>
        {
            new()
            {
                LogicalPortKeys = ["root0:3"],
                HubSymbolicLink = @"\\?\root0",
                PrimaryPortNumber = 3,
                HighestCapableSpeed = UsbSpeedCategory.HighSpeed
            },
            new()
            {
                LogicalPortKeys = ["root0:13"],
                HubSymbolicLink = @"\\?\root0",
                PrimaryPortNumber = 13,
                HighestCapableSpeed = UsbSpeedCategory.SuperSpeed,
                ConnectedDeviceIdentityKey = "dev1",
                ConnectedDeviceName = "Seagate Expansion 2TB",
                ConnectedSpeed = UsbSpeedCategory.SuperSpeed
            }
        };
        var devices = new List<UsbDeviceInfo>
        {
            new()
            {
                IdentityKey = "dev1",
                LogicalPortKey = "root0:13",
                CompanionPorts = [new UsbCompanionPortRef { HubSymbolicLink = @"\\?\root0", PortNumber = 3 }]
            }
        };

        CompanionPortCorrelator.Correlate(ports, devices);

        Assert.Single(ports);
        Assert.Equal(2, ports[0].LogicalPortKeys.Count);
        Assert.Equal(ports[0].PhysicalPortKey, devices[0].PhysicalPortKey);
        Assert.Equal(UsbSpeedCategory.SuperSpeed, ports[0].HighestCapableSpeed);
    }

    [Fact]
    public void BottleneckEngine_DetectsDowngrade_DoesNotBlameHddOnSuperSpeed_HandlesMissingData()
    {
        var engine = new BottleneckEngine();

        // Case 1: Seagate HDD on USB 2.0 hub
        var downgraded = new UsbDeviceInfo
        {
            IdentityKey = "seagate",
            DisplayName = "Seagate Expansion 2TB",
            Category = UsbDeviceCategory.ExternalHdd,
            NegotiatedSpeed = UsbSpeedCategory.HighSpeed,
            DeviceMaxCapability = UsbSpeedCategory.SuperSpeed,
            PortMaxCapability = UsbSpeedCategory.HighSpeed,
            HubDepth = 1,
            IsSuperSpeedCapableOrHigher = true
        };
        var memory = new PortMemoryRecommendation
        {
            BestNegotiatedPortKey = "phys_left",
            BestNegotiatedPortLabel = "Left USB-A port",
            BestNegotiatedSpeed = UsbSpeedCategory.SuperSpeed
        };
        var diag1 = engine.Analyze(downgraded, memory);
        Assert.Equal(NotificationSeverity.Red, diag1.OverallSeverity);
        Assert.True(diag1.ShouldAlertUser);
        Assert.Contains(diag1.Findings, f => f.Code == "UPSTREAM_HUB_LIMIT");

        // Case 2: Slow mechanical HDD on healthy SuperSpeed MUST NOT blame USB port
        var healthyHdd = new UsbDeviceInfo
        {
            IdentityKey = "seagate",
            DisplayName = "Seagate Expansion 2TB",
            Category = UsbDeviceCategory.ExternalHdd,
            NegotiatedSpeed = UsbSpeedCategory.SuperSpeed,
            DeviceMaxCapability = UsbSpeedCategory.SuperSpeed,
            PortMaxCapability = UsbSpeedCategory.SuperSpeed,
            HubDepth = 0,
            IsSuperSpeedCapableOrHigher = true
        };
        var diag2 = engine.Analyze(healthyHdd, memory, lastMeasuredReadMBps: 122);
        Assert.Equal(NotificationSeverity.Green, diag2.OverallSeverity);
        Assert.Contains(diag2.Findings, f => f.Code == "HDD_MEDIA_LIMIT");

        // Case 3: Missing hardware speed data => Grey / InsufficientEvidence
        var unknown = new UsbDeviceInfo
        {
            DisplayName = "Mystery Device",
            Category = UsbDeviceCategory.FlashDrive,
            NegotiatedSpeed = UsbSpeedCategory.Unknown
        };
        var diag3 = engine.Analyze(unknown);
        Assert.Equal(NotificationSeverity.Grey, diag3.OverallSeverity);
        Assert.Contains(diag3.Findings, f => f.Code == "UNKNOWN_SPEED");
    }

    [Fact]
    public void NotificationPolicy_SuppressesUsb2Mouse_Deduplicates_HonorsSilentAndGamingModes()
    {
        var policy = new NotificationPolicyService();
        var engine = new BottleneckEngine();
        var settings = new AppSettings { NotificationsEnabled = true, OnlyMeaningfulWarnings = true };
        var now = DateTimeOffset.UtcNow;

        // USB 2.0 mouse MUST NOT trigger notification
        var mouse = new UsbDeviceInfo
        {
            IdentityKey = "mouse1",
            DisplayName = "Logitech Mouse",
            Category = UsbDeviceCategory.Mouse,
            NegotiatedSpeed = UsbSpeedCategory.FullSpeed,
            DeviceMaxCapability = UsbSpeedCategory.FullSpeed
        };
        var mouseToast = policy.Evaluate(mouse, engine.Analyze(mouse), settings, now);
        Assert.Null(mouseToast);

        // Downgraded Seagate HDD triggers warning once, then deduplicates
        var hdd = new UsbDeviceInfo
        {
            IdentityKey = "hdd1",
            PhysicalPortKey = "phys_hub",
            DisplayName = "Seagate Expansion 2TB",
            Category = UsbDeviceCategory.ExternalHdd,
            NegotiatedSpeed = UsbSpeedCategory.HighSpeed,
            DeviceMaxCapability = UsbSpeedCategory.SuperSpeed,
            IsSuperSpeedCapableOrHigher = true,
            HubDepth = 1
        };
        var hddDiag = engine.Analyze(hdd);
        Assert.NotNull(policy.Evaluate(hdd, hddDiag, settings, now));
        Assert.Null(policy.Evaluate(hdd, hddDiag, settings, now.AddSeconds(3))); // dedup!

        // Gaming mode suppresses alerts
        settings.GamingMode = true;
        Assert.Null(policy.Evaluate(hdd, hddDiag, settings, now.AddMinutes(2)));
    }

    [Fact]
    public void FastestPortMemory_And_ConnectionLab_DistinguishNoiseFromMeaningfulGains()
    {
        var mem = new FastestPortMemoryService();
        var labels = new Dictionary<string, string> { ["p1"] = "Left USB-A", ["p2"] = "Right USB-A", ["p3"] = "USB Hub" };
        var benches = new List<BenchmarkRecord>
        {
            new() { DeviceIdentityKey = "d", PhysicalPortKey = "p1", SetupLabel = "Left Direct", NegotiatedSpeed = UsbSpeedCategory.SuperSpeed, ReadAvgMBps = 126, Timestamp = DateTimeOffset.UtcNow },
            new() { DeviceIdentityKey = "d", PhysicalPortKey = "p1", SetupLabel = "Left Direct", NegotiatedSpeed = UsbSpeedCategory.SuperSpeed, ReadAvgMBps = 125, Timestamp = DateTimeOffset.UtcNow },
            new() { DeviceIdentityKey = "d", PhysicalPortKey = "p2", SetupLabel = "Right Direct", NegotiatedSpeed = UsbSpeedCategory.SuperSpeed, ReadAvgMBps = 122, Timestamp = DateTimeOffset.UtcNow },
            new() { DeviceIdentityKey = "d", PhysicalPortKey = "p2", SetupLabel = "Right Direct", NegotiatedSpeed = UsbSpeedCategory.SuperSpeed, ReadAvgMBps = 121, Timestamp = DateTimeOffset.UtcNow }
        };
        var recClose = mem.BuildRecommendation("d", [], benches, labels);
        Assert.False(recClose.DifferenceIsMeaningful); // 125.5 vs 121.5 is minor (~3%)

        benches.Add(new() { DeviceIdentityKey = "d", PhysicalPortKey = "p3", SetupLabel = "USB 2.0 Hub", NegotiatedSpeed = UsbSpeedCategory.HighSpeed, ReadAvgMBps = 34, Timestamp = DateTimeOffset.UtcNow });
        var lab = new ConnectionLabService().CompareSetups(benches);
        Assert.Equal("Left Direct", lab.BestSetupLabel);
        Assert.Equal(3, lab.Setups.Count);
    }

    [Fact]
    public void TransferEstimator_UsesMeasuredData_AppliesSmallFilePenalty()
    {
        var est = new TransferEstimatorService();
        long size100Gb = 100L * 1024 * 1024 * 1024;
        var benches = new List<BenchmarkRecord>
        {
            new() { SetupLabel = "USB 2.0 Hub", PhysicalPortKey = "hub", NegotiatedSpeed = UsbSpeedCategory.HighSpeed, ReadAvgMBps = 34, WriteAvgMBps = 31, ConnectionPath = "Via 1 USB hub(s)" },
            new() { SetupLabel = "Direct USB 3.x", PhysicalPortKey = "left", NegotiatedSpeed = UsbSpeedCategory.SuperSpeed, ReadAvgMBps = 126, WriteAvgMBps = 120, ConnectionPath = "Direct to PC" }
        };
        var bigFile = est.Estimate(size100Gb, 1, benches, category: UsbDeviceCategory.ExternalHdd);
        Assert.NotNull(bigFile.PotentialTimeSaved);
        Assert.True(bigFile.Options[0].BasedOnMeasuredData);
        Assert.True(bigFile.Options[0].EstimatedTime < bigFile.Options[1].EstimatedTime);

        var manySmall = est.Estimate(500L * 1024 * 1024, 15000, benches, category: UsbDeviceCategory.ExternalHdd);
        Assert.Contains("tiny files", manySmall.SmallFileNote, StringComparison.OrdinalIgnoreCase);
        Assert.True(manySmall.Options[0].IsUncertain);
    }

    [Fact]
    public async Task StorageBenchmarkEngine_RequiresConsentForWrite_AndCleansUpTempFile_AndCancels()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), $"rp_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var engine = new StorageBenchmarkEngine(new WindowsUnbufferedFileIO());
            var dev = new UsbDeviceInfo { IdentityKey = "t1", DisplayName = "Test Drive", PhysicalPortKey = "p1" };

            // Refuse write without explicit consent
            await Assert.ThrowsAsync<InvalidOperationException>(() => engine.RunAsync(dev, new BenchmarkOptions
            {
                VolumeRoot = tmpDir,
                TestSizeBytes = 8 * 1024 * 1024,
                AllowWriteTest = true,
                UserConfirmedWriteConsent = false
            }, "Test", ""));

            // Write test with explicit consent cleans up its temp file
            var result = await engine.RunAsync(dev, new BenchmarkOptions
            {
                VolumeRoot = tmpDir,
                TestSizeBytes = 8 * 1024 * 1024,
                AllowWriteTest = true,
                UserConfirmedWriteConsent = true,
                PreferUnbufferedIo = false,
                VerifyWrittenData = true
            }, "Lab A", "Cable 1");

            Assert.True(result.WriteTestPerformed);
            Assert.True(result.IntegrityVerified);
            Assert.True(result.ReadAvgMBps > 0);
            Assert.Empty(Directory.GetFiles(tmpDir, "RightPort_TempBench_*.tmp"));

            // Cancellation stops cleanly and leaves no temp file
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                engine.RunAsync(dev, new BenchmarkOptions
                {
                    VolumeRoot = tmpDir,
                    TestSizeBytes = 32 * 1024 * 1024,
                    AllowWriteTest = true,
                    UserConfirmedWriteConsent = true
                }, "Cancel", "", ct: cts.Token));
            Assert.Empty(Directory.GetFiles(tmpDir, "RightPort_TempBench_*.tmp"));
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
    }

    [Fact]
    public void SqliteDatabase_RoundTripsProfilesEventsPortsBenchmarksAndPrivacyForget()
    {
        string dbPath = Path.Combine(Path.GetTempPath(), $"rp_db_{Guid.NewGuid():N}.db");
        try
        {
            using var db = new RightPortDatabase(dbPath);
            db.Initialize();

            db.UpsertDeviceProfile(new DeviceProfileRecord
            {
                IdentityKey = "rp_s_abc",
                DefaultName = "Seagate Expansion 2TB",
                VendorId = 0x0BC2,
                ProductId = 0x2030,
                Category = UsbDeviceCategory.ExternalHdd,
                HasUniqueSerial = true,
                HighestObservedSpeed = UsbSpeedCategory.SuperSpeed,
                ConnectionCount = 1
            });
            db.SetCustomDeviceName("rp_s_abc", "My Backup Drive");
            var profiles = db.GetDeviceProfiles();
            Assert.Single(profiles);
            Assert.Equal("My Backup Drive", profiles[0].EffectiveName);

            db.AddConnectionEvents([new ConnectionEventRecord
            {
                DeviceIdentityKey = "rp_s_abc",
                DeviceName = "My Backup Drive",
                Category = UsbDeviceCategory.ExternalHdd,
                EventType = "Connected",
                PhysicalPortKey = "phys_1",
                LogicalPortKey = "log_1",
                NegotiatedSpeed = UsbSpeedCategory.SuperSpeed
            }]);
            Assert.Single(db.GetConnectionEvents("Backup"));

            db.SavePortMapping(new PortMapEntry
            {
                PhysicalPortKey = "phys_1",
                Label = "Left USB-A",
                Side = PortSide.Left,
                Position = 0.35,
                ConnectorType = PortConnectorType.UsbA,
                IsUserMapped = true
            });
            Assert.Single(db.GetPortMappings());

            db.AddBenchmark(new BenchmarkRecord
            {
                DeviceIdentityKey = "rp_s_abc",
                DeviceName = "My Backup Drive",
                PhysicalPortKey = "phys_1",
                SetupLabel = "Original Cable",
                ReadAvgMBps = 124.5,
                ReadPeakMBps = 131.0,
                ConsistencyPercent = 96.2
            });
            Assert.Single(db.GetBenchmarks("rp_s_abc"));

            string json = db.ExportAllDataJson();
            Assert.Contains("My Backup Drive", json);

            db.ForgetDevice("rp_s_abc");
            Assert.Empty(db.GetDeviceProfiles());
            Assert.Empty(db.GetConnectionEvents());
            Assert.Empty(db.GetBenchmarks());
            Assert.Single(db.GetPortMappings()); // port map preserved when forgetting device
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { File.Delete(dbPath); } catch { }
            try { File.Delete(dbPath + "-wal"); } catch { }
            try { File.Delete(dbPath + "-shm"); } catch { }
        }
    }
}

public class WindowsHardwareProbeTests(ITestOutputHelper output)
{
    [Fact]
    public async Task LiveEnumeration_EnumeratesRealControllersAndDevicesWithoutCrashing()
    {
        var salt = DeviceIdentityService.CreateRandomSalt();
        var enumerator = new WindowsUsbEnumerator(new DeviceIdentityService(salt), new WindowsUsbIdsDatabase());
        var snapshot = await enumerator.EnumerateAsync();

        output.WriteLine($"Machine: {snapshot.MachineDisplayName}");
        output.WriteLine($"Controllers: {snapshot.Controllers.Count}, USB4 detected: {snapshot.HasUsb4Controller}");
        output.WriteLine($"Devices: {snapshot.Devices.Count}, Physical Ports (after companion merge): {snapshot.LogicalPorts.Count}");
        foreach (var w in snapshot.Warnings)
            output.WriteLine($"WARN: {w}");

        foreach (var d in snapshot.Devices)
        {
            output.WriteLine($"- {d.DisplayName} [{d.VidPid}] | Cat={d.Category} | Mfg={d.Manufacturer} | " +
                             $"Neg={d.NegotiatedSpeed} ({d.VerifiedSignalingMbps} Mbps) | Cap={d.DeviceMaxCapability} | " +
                             $"PortCap={d.PortMaxCapability} | TypeC={d.IsTypeCConnector} | Depth={d.HubDepth} | " +
                             $"Proto={d.StorageProtocol} | Drives={string.Join(",", d.Volumes.Select(v => v.DriveLetter + " " + v.FileSystem + " " + v.TotalGb.ToString("F0") + "GB"))} | " +
                             $"PhysKey={d.PhysicalPortKey} | Companions={d.CompanionPorts.Count} | Internal={d.IsInternalDevice} | " +
                             $"BOS={d.BosAdvertisedMaxGbps}Gbps | bcdUSB={d.UsbSpecVersion} | SafeRemove={d.SafeRemovalRequired}");
        }

        Assert.NotNull(snapshot.Controllers);
        Assert.NotNull(snapshot.Devices);

        bool isHeadlessCiVm =
            string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase) ||
            snapshot.MachineDisplayName.Contains("Virtual Machine", StringComparison.OrdinalIgnoreCase);

        if (!isHeadlessCiVm)
        {
            Assert.NotEmpty(snapshot.Controllers);
            Assert.NotEmpty(snapshot.Devices);
        }
        else
        {
            output.WriteLine("Running on headless virtual machine without USB host controllers; verified zero-crash enumeration.");
        }
    }
}
