using RightPort.Core.Models;

namespace RightPort.Core.Services;

/// <summary>
/// Explainable offline diagnostic engine. Every finding states what was detected,
/// supporting evidence, possible explanation, confidence level, and concrete next action.
/// Never blames a cable or faulty port based solely on slow transfer speed.
/// </summary>
public sealed class BottleneckEngine
{
    public DiagnosticSummary Analyze(
        UsbDeviceInfo device,
        PortMemoryRecommendation? memory = null,
        StabilityReport? stability = null,
        double? lastMeasuredReadMBps = null,
        bool competingDiskActivity = false,
        int? transferFileCount = null,
        long? transferTotalBytes = null)
    {
        var findings = new List<DiagnosticFinding>();
        bool isLowBwPeripheral = DeviceClassifier.IsLowBandwidthPeripheral(device.Category);

        // 1. Speed downgrade: USB 3.x capable device operating at USB 2.0 / 1.x
        bool negotiatedBelowSuperSpeed = device.NegotiatedSpeed is UsbSpeedCategory.LowSpeed or UsbSpeedCategory.FullSpeed or UsbSpeedCategory.HighSpeed;
        bool deviceSupportsSuperSpeed = device.DeviceMaxCapability >= UsbSpeedCategory.SuperSpeed || device.IsSuperSpeedCapableOrHigher;

        if (device.NegotiatedSpeed != UsbSpeedCategory.Unknown && negotiatedBelowSuperSpeed && deviceSupportsSuperSpeed)
        {
            bool viaHub = device.HubDepth > 0;
            bool portSupportsSs = device.PortMaxCapability >= UsbSpeedCategory.SuperSpeed || device.PortCapabilities.SupportsUsb300;
            string bestPortText = !string.IsNullOrWhiteSpace(memory?.BestNegotiatedPortLabel)
                ? $" Previously reached {UsbSpeedClassifier.ToShortName(memory!.BestNegotiatedSpeed)} on {memory.BestNegotiatedPortLabel}."
                : string.Empty;

            if (viaHub)
            {
                findings.Add(new DiagnosticFinding
                {
                    Code = "UPSTREAM_HUB_LIMIT",
                    Title = "Slower upstream USB hub",
                    Detected = $"{device.EffectiveName} supports {UsbSpeedClassifier.ToShortName(device.DeviceMaxCapability)} but is connected at {UsbSpeedClassifier.ToShortName(device.NegotiatedSpeed)} through {device.HubDepth} hub(s).",
                    Evidence = $"Negotiated: {UsbSpeedClassifier.FormatVerifiedSignaling(device.NegotiatedSpeed, device.VerifiedSignalingMbps)}; device capability: {UsbSpeedClassifier.ToDisplayName(device.DeviceMaxCapability)}; hub depth: {device.HubDepth}.",
                    PossibleExplanation = "The USB hub or dock port in between may only support USB 2.0, or its USB 3.x link did not negotiate.",
                    Confidence = DiagnosticConfidence.Likely,
                    Severity = device.IsStorageDevice ? NotificationSeverity.Red : NotificationSeverity.Amber,
                    RecommendedAction = "Connect the device directly to a SuperSpeed port on your PC to bypass the hub.",
                    TroubleshootingSteps =
                    [
                        "Safely eject the device first if it is a storage drive.",
                        "Plug it directly into a PC USB port (avoid hubs and adapters)." + bestPortText,
                        "Re-check the negotiated speed in RightPort."
                    ]
                });
            }
            else if (!portSupportsSs && device.PortCapabilities.ExV2Available)
            {
                findings.Add(new DiagnosticFinding
                {
                    Code = "USB2_PORT_LIMIT",
                    Title = "Connected to a USB 2.0 port",
                    Detected = $"{device.EffectiveName} supports {UsbSpeedClassifier.ToShortName(device.DeviceMaxCapability)} but this port reports no SuperSpeed protocol support.",
                    Evidence = $"EX_V2 SupportedUsbProtocols: USB 3.0 = False; negotiated: {UsbSpeedClassifier.ToShortName(device.NegotiatedSpeed)}.",
                    PossibleExplanation = "This physical port appears limited to USB 2.0 speeds.",
                    Confidence = DiagnosticConfidence.Confirmed,
                    Severity = device.IsStorageDevice ? NotificationSeverity.Red : NotificationSeverity.Amber,
                    RecommendedAction = !string.IsNullOrWhiteSpace(memory?.BestNegotiatedPortLabel)
                        ? $"Move this device to {memory.BestNegotiatedPortLabel}, which previously negotiated {UsbSpeedClassifier.ToShortName(memory.BestNegotiatedSpeed)}."
                        : "Try a different USB port on your PC that supports SuperSpeed.",
                    TroubleshootingSteps =
                    [
                        "Safely eject the device if it contains mounted volumes.",
                        "Reconnect to a verified USB 3.x port on your PC.",
                        "Use Port Map to label fast and slow ports for next time."
                    ]
                });
            }
            else
            {
                findings.Add(new DiagnosticFinding
                {
                    Code = "SS_DEVICE_AT_USB2",
                    Title = "USB 3.x device running at USB 2.0 speed",
                    Detected = $"{device.EffectiveName} supports {UsbSpeedClassifier.ToShortName(device.DeviceMaxCapability)}, but Windows reports a {UsbSpeedClassifier.ToDisplayName(device.NegotiatedSpeed)} connection.",
                    Evidence = $"Negotiated: {UsbSpeedClassifier.FormatVerifiedSignaling(device.NegotiatedSpeed, device.VerifiedSignalingMbps)}; device capability: {UsbSpeedClassifier.ToDisplayName(device.DeviceMaxCapability)}; hub depth: {device.HubDepth}." + bestPortText,
                    PossibleExplanation = "Multiple causes are possible: a charge-only or USB 2.0 cable/adapter, a partially seated plug, or a port that fell back to USB 2.0.",
                    Confidence = DiagnosticConfidence.Likely,
                    Severity = device.IsStorageDevice ? NotificationSeverity.Red : NotificationSeverity.Amber,
                    RecommendedAction = "Try connecting the device directly using a known SuperSpeed-compatible cable or test another port.",
                    TroubleshootingSteps =
                    [
                        "Safely eject the drive before unplugging.",
                        "Fully reseat the connector (partial insertion can leave only USB 2.0 pins contacting).",
                        "Swap to a known SuperSpeed-rated cable (passive USB cables cannot be electronically identified by Windows).",
                        "Test a different physical port on the PC."
                    ]
                });
            }
        }

        // 2. SuperSpeedPlus capable device running at base SuperSpeed (5 Gbps) — only relevant for SSDs/docks/NICs
        if (device.NegotiatedSpeed == UsbSpeedCategory.SuperSpeed &&
            (device.DeviceMaxCapability == UsbSpeedCategory.SuperSpeedPlus || device.IsSuperSpeedPlusCapableOrHigher) &&
            device.Category is UsbDeviceCategory.ExternalSsd or UsbDeviceCategory.DockingStation or UsbDeviceCategory.CardReader)
        {
            findings.Add(new DiagnosticFinding
            {
                Code = "SSP_FALLBACK_TO_SS",
                Title = "Running at 5 Gbps instead of SuperSpeedPlus (10 Gbps+)",
                Detected = $"{device.EffectiveName} advertises SuperSpeedPlus capability, but Windows reports a standard SuperSpeed (5 Gbps) link.",
                Evidence = $"Negotiated: SuperSpeed (5 Gbps signaling); Device SuperSpeedPlus capable: Yes; Port Type-C: {(device.IsTypeCConnector ? "Yes" : "No")}.",
                PossibleExplanation = "The PC port, hub, adapter, or cable may be capped at 5 Gbps (note: a USB-C connector shape alone does not guarantee 10 Gbps support).",
                Confidence = DiagnosticConfidence.Possible,
                Severity = NotificationSeverity.Amber,
                RecommendedAction = "If you need speeds above ~420 MB/s, test a verified 10 Gbps port and cable in Connection Lab.",
                TroubleshootingSteps =
                [
                    "Check your laptop specs for which port supports USB 3.2 Gen 2 (10 Gbps) or USB4.",
                    "Test with a certified 10 Gbps+ data cable.",
                    "Bypass hubs or passive adapters during comparison."
                ]
            });
        }

        // 3. Previously observed faster connection on another port
        if (memory?.BestNegotiatedSpeed > device.NegotiatedSpeed &&
            device.NegotiatedSpeed != UsbSpeedCategory.Unknown &&
            !findings.Any(f => f.Code is "SS_DEVICE_AT_USB2" or "USB2_PORT_LIMIT" or "UPSTREAM_HUB_LIMIT"))
        {
            findings.Add(new DiagnosticFinding
            {
                Code = "SLOWER_THAN_BEST_HISTORY",
                Title = "Slower than your best recorded port",
                Detected = $"Currently connected at {UsbSpeedClassifier.ToShortName(device.NegotiatedSpeed)}, below your previous best of {UsbSpeedClassifier.ToShortName(memory.BestNegotiatedSpeed)}.",
                Evidence = $"Current port: {device.PhysicalPortLabel ?? device.LocationInfo}; best recorded port: {memory.BestNegotiatedPortLabel ?? "previously mapped port"}.",
                PossibleExplanation = "Another port or direct connection on this PC previously negotiated a faster link.",
                Confidence = DiagnosticConfidence.Confirmed,
                Severity = NotificationSeverity.Amber,
                RecommendedAction = $"Move this device to {memory.BestNegotiatedPortLabel ?? "your fastest recorded port"}.",
                TroubleshootingSteps = ["Safely eject if it is a storage drive.", "Reconnect to the highlighted port on Port Map."]
            });
        }

        // 4. Shared hub bandwidth
        if (device.HubDepth > 0 && device.SiblingDevicesOnParentHub >= 2 && DeviceClassifier.IsHighBandwidthBeneficiary(device.Category))
        {
            findings.Add(new DiagnosticFinding
            {
                Code = "SHARED_HUB_BANDWIDTH",
                Title = "Shared USB hub bandwidth",
                Detected = $"Connected through a hub alongside {device.SiblingDevicesOnParentHub} other device(s).",
                Evidence = $"Parent hub: {device.ParentHubName}; sibling devices attached: {device.SiblingDevicesOnParentHub}.",
                PossibleExplanation = "All downstream devices on a hub share a single upstream link back to the PC.",
                Confidence = DiagnosticConfidence.Possible,
                Severity = NotificationSeverity.Blue,
                RecommendedAction = "For large transfers, connect high-speed drives directly to the PC or avoid running heavy traffic on other hub ports simultaneously."
            });
        }

        // 5. Mechanical HDD ceiling explanation (prevents falsely blaming a healthy USB 3.x port!)
        if (device.Category == UsbDeviceCategory.ExternalHdd &&
            device.NegotiatedSpeed >= UsbSpeedCategory.SuperSpeed &&
            lastMeasuredReadMBps is >= 60 and <= 185)
        {
            findings.Add(new DiagnosticFinding
            {
                Code = "HDD_MEDIA_LIMIT",
                Title = "Normal mechanical HDD speed ceiling",
                Detected = $"Measured {lastMeasuredReadMBps:F0} MB/s on a healthy {UsbSpeedClassifier.ToShortName(device.NegotiatedSpeed)} connection.",
                Evidence = "Mechanical 2.5\" external hard drives typically sustain ~90–145 MB/s sequentially regardless of USB 3.x link speed (5 Gbps / 10 Gbps).",
                PossibleExplanation = "The drive's spinning platters—not the USB port or cable—are setting the speed ceiling.",
                Confidence = DiagnosticConfidence.Likely,
                Severity = NotificationSeverity.Green,
                RecommendedAction = "No port or cable change is needed. An external SSD is required to saturate SuperSpeed bandwidth."
            });
        }

        // 6. Legacy Bulk-Only Transport vs UAS on USB 3.x storage
        if (device.IsStorageDevice && device.StorageProtocol == StorageProtocol.BulkOnlyTransport &&
            device.NegotiatedSpeed >= UsbSpeedCategory.SuperSpeed)
        {
            findings.Add(new DiagnosticFinding
            {
                Code = "BOT_PROTOCOL_NOTE",
                Title = "Using legacy BOT storage protocol",
                Detected = "Drive is using USB Bulk-Only Transport (BOT) instead of UAS.",
                Evidence = $"USB Storage protocol reported by driver/compatible ID: BOT (0x50), service: {device.ServiceName}.",
                PossibleExplanation = "The enclosure bridge chip or adapter may not support USB Attached SCSI (UAS), which reduces command queuing efficiency for small files.",
                Confidence = DiagnosticConfidence.Possible,
                Severity = NotificationSeverity.Blue,
                RecommendedAction = "This is normal for older enclosures and flash drives; no action required unless small-file performance is critical."
            });
        }

        // 7. Competing disk activity
        if (competingDiskActivity && device.IsStorageDevice)
        {
            findings.Add(new DiagnosticFinding
            {
                Code = "COMPETING_DISK_ACTIVITY",
                Title = "Competing disk activity detected",
                Detected = "Other disk reads or writes are active while measuring throughput.",
                Evidence = "Live activity exceeded baseline background idle threshold during inspection.",
                PossibleExplanation = "Background indexing, cloud sync, antivirus scans, or another copy job can halve external HDD throughput.",
                Confidence = DiagnosticConfidence.Possible,
                Severity = NotificationSeverity.Blue,
                RecommendedAction = "Pause heavy downloads or backups and repeat the benchmark for comparable results."
            });
        }

        // 8. Small-file transfer overhead
        if (transferFileCount is >= 500 && transferTotalBytes is > 0)
        {
            double avgBytes = transferTotalBytes.Value / (double)transferFileCount.Value;
            if (avgBytes < 512 * 1024)
            {
                findings.Add(new DiagnosticFinding
                {
                    Code = "SMALL_FILE_OVERHEAD",
                    Title = "Small-file transfer overhead",
                    Detected = $"{transferFileCount:N0} files averaging {UsbSpeedClassifier.FormatBytes((long)avgBytes)} per file.",
                    Evidence = "Filesystem metadata updates and random seek latency dominate transfers of many small files.",
                    PossibleExplanation = "Even on a fast USB 3.x link, thousands of small files transfer much slower than one large file of the same total size.",
                    Confidence = DiagnosticConfidence.Likely,
                    Severity = NotificationSeverity.Blue,
                    RecommendedAction = "Archiving the folder into a single uncompressed .zip/.tar file can speed up transfers substantially on HDDs."
                });
            }
        }

        // 9. Connection stability / repeated disconnects
        if (stability is { UnexpectedDisconnectsLast7Days: >= 2 } || stability is { DisconnectsLast7Days: >= 6 })
        {
            findings.Add(new DiagnosticFinding
            {
                Code = "UNSTABLE_CONNECTION",
                Title = "Repeated disconnects recorded",
                Detected = $"{stability.UnexpectedDisconnectsLast7Days} unexpected disconnect(s) and {stability.DisconnectsLast7Days} total disconnect(s) in the last 7 days.",
                Evidence = "Tracked locally from Windows arrival/removal events.",
                PossibleExplanation = "Loose connector fit, insufficient hub power, aggressive USB selective suspend, or an intermittent cable could cause drops.",
                Confidence = DiagnosticConfidence.Possible,
                Severity = NotificationSeverity.Amber,
                RecommendedAction = "Connect directly to the PC (avoid unpowered hubs for HDDs) and test with a different cable/port before diagnosing hardware failure.",
                TroubleshootingSteps =
                [
                    "Avoid unpowered USB hubs for spinning external hard drives.",
                    "Test a second port directly on the PC.",
                    "Always use Safe Eject before disconnecting storage drives."
                ]
            });
        }

        // 10. Insufficient hardware speed data
        if (device.NegotiatedSpeed == UsbSpeedCategory.Unknown)
        {
            findings.Add(new DiagnosticFinding
            {
                Code = "UNKNOWN_SPEED",
                Title = "Insufficient speed information",
                Detected = "Windows did not return negotiated USB link speed for this device.",
                Evidence = "Parent hub IOCTL EX/EX_V2 returned unavailable or restricted status.",
                PossibleExplanation = "Some virtual hubs, docking bridges, or driver stacks hide raw port connection status from user-mode apps.",
                Confidence = DiagnosticConfidence.InsufficientEvidence,
                Severity = NotificationSeverity.Grey,
                RecommendedAction = "RightPort reports 'Unknown' rather than guessing. You can still run a safe read-only benchmark if it is a storage drive."
            });
        }

        // Compute overall summary
        if (findings.Count == 0)
        {
            if (isLowBwPeripheral)
            {
                return new DiagnosticSummary
                {
                    OverallSeverity = NotificationSeverity.Blue,
                    Headline = "Normal peripheral connection",
                    ShortSummary = $"{device.EffectiveName} works at full responsiveness on {UsbSpeedClassifier.ToShortName(device.NegotiatedSpeed)}.",
                    ShouldAlertUser = false,
                    Findings = findings
                };
            }

            bool isBestRecorded = memory?.BestNegotiatedSpeed == null || device.NegotiatedSpeed >= memory.BestNegotiatedSpeed;
            return new DiagnosticSummary
            {
                OverallSeverity = NotificationSeverity.Green,
                Headline = "Optimal connection",
                ShortSummary = isBestRecorded
                    ? $"Connected at {UsbSpeedClassifier.ToShortName(device.NegotiatedSpeed)} — best observed speed."
                    : $"Connected at {UsbSpeedClassifier.ToShortName(device.NegotiatedSpeed)}.",
                ShouldAlertUser = device.IsStorageDevice || device.NegotiatedSpeed >= UsbSpeedCategory.SuperSpeed,
                Findings = findings,
                RecommendedPortKey = memory?.BestNegotiatedPortKey,
                RecommendedPortLabel = memory?.BestNegotiatedPortLabel
            };
        }

        var worst = findings.OrderByDescending(f => f.Severity).First();
        bool alert = worst.Severity >= NotificationSeverity.Amber && !isLowBwPeripheral;
        return new DiagnosticSummary
        {
            OverallSeverity = worst.Severity,
            Headline = worst.Title,
            ShortSummary = worst.Detected,
            ShouldAlertUser = alert || (worst.Severity == NotificationSeverity.Green && device.IsStorageDevice),
            Findings = findings,
            RecommendedPortKey = memory?.BestNegotiatedPortKey,
            RecommendedPortLabel = memory?.BestNegotiatedPortLabel
        };
    }
}
