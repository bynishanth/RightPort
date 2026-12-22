namespace RightPort.Core.Models;

/// <summary>
/// Negotiated or capability speed tiers strictly separated from theoretical bandwidth
/// and measured file-transfer throughput.
/// </summary>
public enum UsbSpeedCategory
{
    Unknown = 0,
    LowSpeed = 1,            // USB 1.x — 1.5 Mbps signaling
    FullSpeed = 2,           // USB 1.x — 12 Mbps signaling
    HighSpeed = 3,           // USB 2.0 — 480 Mbps signaling
    SuperSpeed = 4,          // USB 3.0 / 3.2 Gen 1 — 5 Gbps signaling
    SuperSpeedPlus = 5,      // USB 3.1/3.2 Gen 2 (10 Gbps) or Gen 2x2 (20 Gbps)
    Usb4OrThunderbolt = 6    // Only reported when Windows directly verifies USB4/TB router
}

public enum UsbDeviceCategory
{
    Unknown = 0,
    ExternalHdd,
    ExternalSsd,
    FlashDrive,
    Smartphone,
    Hub,
    DockingStation,
    GameController,
    Keyboard,
    Mouse,
    Webcam,
    AudioInterface,
    CardReader,
    NetworkAdapter,
    BluetoothAdapter,
    CompositePeripheral,
    Other
}

public enum StorageProtocol
{
    NotApplicable = 0,
    Unknown = 1,
    BulkOnlyTransport = 2,   // USB Class 08 / SubClass 06 / Prot 50
    Uas = 3                  // USB Class 08 / SubClass 06 / Prot 62 (UASPStor)
}

public enum NotificationSeverity
{
    Grey = 0,   // Insufficient information
    Blue = 1,   // Informational
    Green = 2,  // Optimal connection
    Amber = 3,  // Possible performance limitation
    Red = 4     // Confirmed connection problem
}

public enum DiagnosticConfidence
{
    InsufficientEvidence = 0,
    Possible = 1,
    Likely = 2,
    Confirmed = 3
}

public enum PortLayoutKind
{
    Laptop = 0,
    DesktopTower = 1,
    MiniPc = 2,
    DockingStation = 3,
    Custom = 4
}

public enum PortSide
{
    Left = 0,
    Right = 1,
    Front = 2,
    Rear = 3,
    Hub = 4
}

public enum PortConnectorType
{
    Unknown = 0,
    UsbA = 1,
    UsbC = 2,
    UsbMicroB = 3,
    Internal = 4
}

public enum BenchmarkPreset
{
    Quick = 0,
    Standard = 1,
    Extended = 2
}

public sealed class UsbVolumeInfo
{
    public string DriveLetter { get; init; } = "";
    public string VolumeLabel { get; init; } = "";
    public string FileSystem { get; init; } = "";
    public long TotalBytes { get; init; }
    public long FreeBytes { get; init; }
    public int DiskNumber { get; init; } = -1;
    public string MediaType { get; init; } = "Unknown"; // HDD / SSD / Removable / Unknown
    public bool IsRemovable { get; init; }
    public uint BytesPerSector { get; init; } = 4096;

    public double TotalGb => TotalBytes / (1024d * 1024d * 1024d);
    public double FreeGb => FreeBytes / (1024d * 1024d * 1024d);
    public double UsedFraction => TotalBytes > 0 ? Math.Clamp((double)(TotalBytes - FreeBytes) / TotalBytes, 0d, 1d) : 0d;
}

public sealed class UsbCompanionPortRef
{
    public string HubSymbolicLink { get; init; } = "";
    public int PortNumber { get; init; }
    public string NormalizedKey => NormalizeHubLink(HubSymbolicLink) + $":{PortNumber}";

    public static string NormalizeHubLink(string link) =>
        (link ?? string.Empty).Trim().ToLowerInvariant()
            .Replace(@"\\?\", string.Empty)
            .Replace(@"\\.\", string.Empty);
}

public sealed class UsbPortCapabilities
{
    public bool SupportsUsb110 { get; init; }
    public bool SupportsUsb200 { get; init; }
    public bool SupportsUsb300 { get; init; }
    public bool IsUserConnectable { get; init; } = true;
    public bool IsTypeC { get; init; }
    public bool IsDebugCapable { get; init; }
    public bool HasMultipleCompanions { get; init; }
    public bool ConnectorPropertiesAvailable { get; init; }
    public bool ExV2Available { get; init; }

    public UsbSpeedCategory MaxReportedPortSpeed =>
        SupportsUsb300 ? UsbSpeedCategory.SuperSpeed
        : SupportsUsb200 ? UsbSpeedCategory.HighSpeed
        : SupportsUsb110 ? UsbSpeedCategory.FullSpeed
        : UsbSpeedCategory.Unknown;
}

public sealed class UsbDeviceInfo
{
    /// <summary>Privacy-safe salted SHA-256 identity key (raw serial never stored).</summary>
    public string IdentityKey { get; set; } = "";
    /// <summary>True when a unique serial number backs the identity key.</summary>
    public bool HasUniqueSerial { get; init; }
    /// <summary>True when identity may collide with another identical model without serial.</summary>
    public bool IsIdentityAmbiguous { get; init; }

    public string DisplayName { get; set; } = "USB Device";
    public string? CustomName { get; set; }
    public string FriendlyName { get; init; } = "";
    public string BusReportedDescription { get; init; } = "";
    public string Manufacturer { get; init; } = "";
    public ushort VendorId { get; init; }
    public ushort ProductId { get; init; }
    public ushort BcdUsb { get; init; }
    public ushort BcdDevice { get; init; }
    public byte DeviceClass { get; init; }
    public byte DeviceSubClass { get; init; }
    public byte DeviceProtocol { get; init; }
    public string PnpInstanceId { get; init; } = "";
    public string ServiceName { get; init; } = "";
    public string DriverDescription { get; init; } = "";
    public bool SafeRemovalRequired { get; init; }
    public bool IsInternalDevice { get; init; }
    public bool IsHub { get; init; }
    public bool IsComposite { get; init; }
    public int HubDepth { get; init; } // 0 = direct to root hub, >=1 = behind external hub
    public int SiblingDevicesOnParentHub { get; init; }

    public UsbDeviceCategory Category { get; set; } = UsbDeviceCategory.Unknown;
    public StorageProtocol StorageProtocol { get; init; } = StorageProtocol.NotApplicable;

    // Strictly separated speed concepts:
    public UsbSpeedCategory NegotiatedSpeed { get; init; } = UsbSpeedCategory.Unknown;
    public UsbSpeedCategory DeviceMaxCapability { get; init; } = UsbSpeedCategory.Unknown;
    public UsbSpeedCategory PortMaxCapability { get; init; } = UsbSpeedCategory.Unknown;
    /// <summary>Verified signaling rate in Mbps if explicitly established by Windows/BOS, else null.</summary>
    public int? VerifiedSignalingMbps { get; init; }
    /// <summary>BOS SuperSpeedPlus max advertised Gbps if descriptor explicitly returned it, else null.</summary>
    public int? BosAdvertisedMaxGbps { get; init; }
    /// <summary>True when connected through a USB4/Thunderbolt controller verified via PnP.</summary>
    public bool BehindUsb4Controller { get; init; }
    public bool IsOperatingAtSuperSpeedOrHigher { get; init; }
    public bool IsSuperSpeedCapableOrHigher { get; init; }
    public bool IsOperatingAtSuperSpeedPlusOrHigher { get; init; }
    public bool IsSuperSpeedPlusCapableOrHigher { get; init; }

    // Topology & physical correlation:
    public string ControllerName { get; init; } = "";
    public string ControllerInstanceId { get; init; } = "";
    public string ParentHubName { get; init; } = "";
    public string ParentHubSymbolicLink { get; init; } = "";
    public string ParentHubInstanceId { get; init; } = "";
    public int PortNumber { get; init; }
    public string LogicalPortKey { get; init; } = "";
    public string PhysicalPortKey { get; set; } = ""; // Canonical after companion port merge
    public string? PhysicalPortLabel { get; set; }
    public string LocationPath { get; init; } = "";
    public string BiosDeviceName { get; init; } = "";
    public string LocationInfo { get; init; } = "";
    public bool IsTypeCConnector { get; init; }
    public List<UsbCompanionPortRef> CompanionPorts { get; init; } = [];
    public UsbPortCapabilities PortCapabilities { get; init; } = new();

    // Storage metadata (never guessed):
    public List<UsbVolumeInfo> Volumes { get; init; } = [];
    public DateTimeOffset ConnectedAt { get; init; } = DateTimeOffset.UtcNow;

    // Enriched from local memory (read-only projections):
    public UsbSpeedCategory? BestObservedSpeed { get; set; }
    public string? BestObservedPortKey { get; set; }
    public string? BestObservedPortLabel { get; set; }
    public double? BestMeasuredReadMBps { get; set; }
    public double? BestMeasuredWriteMBps { get; set; }
    public DiagnosticSummary? LatestDiagnosis { get; set; }

    public string EffectiveName => !string.IsNullOrWhiteSpace(CustomName) ? CustomName! : DisplayName;
    public string VidPid => $"{VendorId:X4}:{ProductId:X4}";
    public string UsbSpecVersion => BcdUsb == 0 ? "Unknown" : $"{(BcdUsb >> 8):X}.{(BcdUsb & 0xFF) >> 4}{(BcdUsb & 0x0F)}";
    public bool IsStorageDevice =>
        Category is UsbDeviceCategory.ExternalHdd or UsbDeviceCategory.ExternalSsd or UsbDeviceCategory.FlashDrive or UsbDeviceCategory.CardReader
        || Volumes.Count > 0;
    public UsbVolumeInfo? PrimaryVolume => Volumes.FirstOrDefault(v => !string.IsNullOrEmpty(v.DriveLetter));
    public string ConnectionPathLabel => HubDepth == 0 ? "Direct to PC" : $"Via {HubDepth} USB hub(s)";
    public string PrimaryDriveLetter => PrimaryVolume?.DriveLetter ?? string.Empty;
    public string StorageProtocolLabel => StorageProtocol switch
    {
        StorageProtocol.Uas => "UAS",
        StorageProtocol.BulkOnlyTransport => "BOT",
        StorageProtocol.Unknown => "Unknown",
        _ => "N/A"
    };

    public override string ToString() => EffectiveName;
}

public sealed class UsbTopologyNode
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string PlainEnglishSummary { get; init; } = "";
    public string NodeKind { get; init; } = "Device"; // Controller / RootHub / ExternalHub / Port / Device / EmptyPort
    public UsbSpeedCategory Speed { get; init; } = UsbSpeedCategory.Unknown;
    public bool IsTypeC { get; init; }
    public bool IsUsb4OrThunderbolt { get; init; }
    public int? PortNumber { get; init; }
    public UsbDeviceInfo? Device { get; init; }
    public List<UsbTopologyNode> Children { get; init; } = [];
}

public sealed class UsbEnumerationSnapshot
{
    public DateTimeOffset CapturedAt { get; init; } = DateTimeOffset.UtcNow;
    public List<UsbTopologyNode> Controllers { get; init; } = [];
    public List<UsbDeviceInfo> Devices { get; init; } = [];
    public List<PhysicalPortDescriptor> LogicalPorts { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
    public bool HasUsb4Controller { get; init; }
    public string MachineDisplayName { get; init; } = Environment.MachineName;
}

public sealed class PhysicalPortDescriptor
{
    public string PhysicalPortKey { get; set; } = "";
    public List<string> LogicalPortKeys { get; init; } = [];
    public string HubSymbolicLink { get; init; } = "";
    public string HubName { get; init; } = "";
    public string ControllerName { get; init; } = "";
    public int PrimaryPortNumber { get; init; }
    public bool IsTypeC { get; init; }
    public bool IsUserConnectable { get; init; } = true;
    public bool IsExternalHubPort { get; init; }
    public bool IsUsb4OrThunderbolt { get; init; }
    public UsbSpeedCategory HighestCapableSpeed { get; init; } = UsbSpeedCategory.Unknown;
    public string? ConnectedDeviceIdentityKey { get; set; }
    public string? ConnectedDeviceName { get; set; }
    public UsbSpeedCategory ConnectedSpeed { get; set; } = UsbSpeedCategory.Unknown;
    public string LocationPath { get; init; } = "";
}
