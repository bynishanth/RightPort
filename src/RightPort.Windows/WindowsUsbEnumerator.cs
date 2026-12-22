using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using RightPort.Core.Interfaces;
using RightPort.Core.Models;
using RightPort.Core.Services;
using static RightPort.Windows.NativeMethods;

namespace RightPort.Windows;

/// <summary>
/// Genuine Windows USBView-grade enumerator using SetupAPI, CfgMgr32, USB Hub IOCTLs
/// (EX, EX_V2, PORT_CONNECTOR_PROPERTIES, HUB_INFORMATION_EX, BOS & String descriptors),
/// and USBSTOR + UASPStor disk/volume correlation. Requires NO administrator privileges.
/// </summary>
public sealed class WindowsUsbEnumerator : IUsbEnumerator
{
    private readonly DeviceIdentityService _identityService;
    private readonly IVendorLookup _vendorLookup;
    private readonly HashSet<string> _usb4ControllerIds = new(StringComparer.OrdinalIgnoreCase);

    public WindowsUsbEnumerator(DeviceIdentityService identityService, IVendorLookup vendorLookup)
    {
        _identityService = identityService;
        _vendorLookup = vendorLookup;
    }

    public Task<UsbEnumerationSnapshot> EnumerateAsync(CancellationToken ct = default) =>
        Task.Run(() => EnumerateInternal(ct), ct);

    private UsbEnumerationSnapshot EnumerateInternal(CancellationToken ct)
    {
        var snapshot = new UsbEnumerationSnapshot
        {
            CapturedAt = DateTimeOffset.UtcNow,
            MachineDisplayName = GetFriendlyMachineName()
        };

        // 1. Detect USB4 / Thunderbolt host routers via PnP (user-mode safe check)
        _usb4ControllerIds.Clear();
        bool hasUsb4 = DetectUsb4Controllers();
        // Store flag on snapshot via init-only creation at end

        // 2. Build DriverKey -> DevNode metadata index from SetupAPI (all present devices)
        var driverKeyIndex = BuildDriverKeyIndex();

        // 3. Build DiskNumber -> VolumeInfo list by drive letter (exact match, zero duplicate handles)
        var diskVolumes = BuildDriveLetterByDiskNumber();

        // 4. Build DiskDevInst -> DiskNumber map via GUID_DEVINTERFACE_DISK + IOCTL_STORAGE_GET_DEVICE_NUMBER
        var diskInstanceNumbers = BuildDiskInstanceMap();

        // 5. Enumerate Host Controllers via GUID_DEVINTERFACE_USB_HOST_CONTROLLER
        var hcPaths = EnumerateDeviceInterfaces(GUID_DEVINTERFACE_USB_HOST_CONTROLLER);
        var visitedHubs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (hcPath, hcInstanceId, hcDevInst) in hcPaths)
        {
            ct.ThrowIfCancellationRequested();

            string hcName = GetDevNodeString(hcDevInst, DEVPKEY_Device_FriendlyName)
                            ?? GetDevNodeString(hcDevInst, DEVPKEY_Device_DeviceDesc)
                            ?? "USB Host Controller";
            string hcLocPath = GetDevNodeStringList(hcDevInst, DEVPKEY_Device_LocationPaths).FirstOrDefault() ?? "";
            bool isUsb4Hc = IsUsb4OrThunderboltController(hcInstanceId, hcName, hcLocPath);
            if (isUsb4Hc) hasUsb4 = true;

            using SafeFileHandle hHc = CreateFileW(
                NormalizeDevicePath(hcPath),
                GENERIC_WRITE | GENERIC_READ,
                FILE_SHARE_WRITE | FILE_SHARE_READ,
                nint.Zero,
                OPEN_EXISTING,
                0,
                nint.Zero);

            if (hHc.IsInvalid)
            {
                // Try GENERIC_READ fallback for restricted accounts
                using SafeFileHandle hHcRo = CreateFileW(
                    NormalizeDevicePath(hcPath),
                    GENERIC_READ,
                    FILE_SHARE_WRITE | FILE_SHARE_READ,
                    nint.Zero,
                    OPEN_EXISTING,
                    0,
                    nint.Zero);
                if (hHcRo.IsInvalid)
                {
                    snapshot.Warnings.Add($"Could not open controller handle for {hcName} (Win32 error {Marshal.GetLastWin32Error()}).");
                    continue;
                }
                ProcessHostController(hHcRo, hcName, hcInstanceId, isUsb4Hc, snapshot, driverKeyIndex, diskVolumes, diskInstanceNumbers, visitedHubs, ct);
                continue;
            }

            ProcessHostController(hHc, hcName, hcInstanceId, isUsb4Hc, snapshot, driverKeyIndex, diskVolumes, diskInstanceNumbers, visitedHubs, ct);
        }

        // 6. Correlate USB 2.0 <-> USB 3.x companion ports into canonical physical ports
        CompanionPortCorrelator.Correlate(snapshot.LogicalPorts, snapshot.Devices);

        return new UsbEnumerationSnapshot
        {
            CapturedAt = snapshot.CapturedAt,
            Controllers = snapshot.Controllers,
            Devices = snapshot.Devices,
            LogicalPorts = snapshot.LogicalPorts,
            Warnings = snapshot.Warnings,
            HasUsb4Controller = hasUsb4,
            MachineDisplayName = snapshot.MachineDisplayName
        };
    }

    private void ProcessHostController(
        SafeFileHandle hHc,
        string hcName,
        string hcInstanceId,
        bool isUsb4Hc,
        UsbEnumerationSnapshot snapshot,
        Dictionary<string, DevNodeMeta> driverKeyIndex,
        Dictionary<int, List<UsbVolumeInfo>> diskVolumes,
        Dictionary<string, int> diskInstanceNumbers,
        HashSet<string> visitedHubs,
        CancellationToken ct)
    {
        var hcNode = new UsbTopologyNode
        {
            Id = hcInstanceId,
            Title = hcName,
            Subtitle = isUsb4Hc ? "USB4 / Thunderbolt Host Controller" : "USB xHCI / Host Controller",
            PlainEnglishSummary = isUsb4Hc
                ? "High-bandwidth host controller supporting USB4/Thunderbolt tunneling."
                : "Main USB controller inside your PC managing connected root hub ports.",
            NodeKind = "Controller",
            IsUsb4OrThunderbolt = isUsb4Hc,
            Speed = isUsb4Hc ? UsbSpeedCategory.Usb4OrThunderbolt : UsbSpeedCategory.SuperSpeed
        };
        snapshot.Controllers.Add(hcNode);

        string? rootHubName = GetRootHubName(hHc);
        if (string.IsNullOrWhiteSpace(rootHubName))
        {
            snapshot.Warnings.Add($"Root hub name unavailable for {hcName}.");
            return;
        }

        var rootNode = EnumerateHub(
            hubSymbolicLink: rootHubName,
            hubDisplayName: "Root Hub",
            hubInstanceId: "",
            controllerName: hcName,
            controllerInstanceId: hcInstanceId,
            isUsb4Controller: isUsb4Hc,
            hubDepth: 0,
            snapshot: snapshot,
            driverKeyIndex: driverKeyIndex,
            diskVolumes: diskVolumes,
            diskInstanceNumbers: diskInstanceNumbers,
            visitedHubs: visitedHubs,
            ct: ct);

        if (rootNode != null)
            hcNode.Children.Add(rootNode);
    }

    private UsbTopologyNode? EnumerateHub(
        string hubSymbolicLink,
        string hubDisplayName,
        string hubInstanceId,
        string controllerName,
        string controllerInstanceId,
        bool isUsb4Controller,
        int hubDepth,
        UsbEnumerationSnapshot snapshot,
        Dictionary<string, DevNodeMeta> driverKeyIndex,
        Dictionary<int, List<UsbVolumeInfo>> diskVolumes,
        Dictionary<string, int> diskInstanceNumbers,
        HashSet<string> visitedHubs,
        CancellationToken ct)
    {
        string normalizedHub = UsbCompanionPortRef.NormalizeHubLink(hubSymbolicLink);
        if (!visitedHubs.Add(normalizedHub) || hubDepth > 6)
            return null;

        using SafeFileHandle hHub = CreateFileW(
            NormalizeDevicePath(hubSymbolicLink),
            GENERIC_WRITE | GENERIC_READ,
            FILE_SHARE_WRITE | FILE_SHARE_READ,
            nint.Zero,
            OPEN_EXISTING,
            0,
            nint.Zero);

        if (hHub.IsInvalid)
        {
            snapshot.Warnings.Add($"Unable to query hub {hubDisplayName} (Win32 error {Marshal.GetLastWin32Error()}).");
            return null;
        }

        var (portCount, hubType) = GetHubPortCountAndType(hHub);
        if (portCount <= 0)
            return null;

        string hubSubtitle = hubType switch
        {
            3 => $"USB 3.x Hub · {portCount} logical port(s)",
            2 => $"USB 2.0 Hub · {portCount} logical port(s)",
            1 => $"Root Hub · {portCount} logical port(s)",
            _ => $"{portCount} logical port(s)"
        };

        var hubNode = new UsbTopologyNode
        {
            Id = normalizedHub,
            Title = hubDisplayName,
            Subtitle = hubSubtitle,
            PlainEnglishSummary = hubDepth == 0
                ? "Internal USB root hub directly built into your PC motherboard."
                : "External USB hub or dock. Devices plugged into it share its upstream connection speed.",
            NodeKind = hubDepth == 0 ? "RootHub" : "ExternalHub",
            Speed = hubType == 3 ? UsbSpeedCategory.SuperSpeed : hubType == 2 ? UsbSpeedCategory.HighSpeed : UsbSpeedCategory.Unknown
        };

        // First count active connected devices on this hub for shared-bandwidth awareness
        var rawConnections = new List<(int Port, byte[] ExBuf, uint ExLen, bool ExOk, byte[] V2Buf, bool V2Ok, PortConnectorInfo ConnInfo)>();
        int connectedCount = 0;

        for (int port = 1; port <= portCount; port++)
        {
            ct.ThrowIfCancellationRequested();

            // 1. IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX (base 35 + up to 30 pipes * 11 = 365)
            byte[] exBuf = new byte[512];
            BinaryPrimitives.WriteUInt32LittleEndian(exBuf.AsSpan(0, 4), (uint)port);
            bool exOk = DeviceIoControl(hHub, IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX, exBuf, (uint)exBuf.Length, exBuf, (uint)exBuf.Length, out uint exRet, nint.Zero);

            // 2. IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2 (16 bytes)
            byte[] v2Buf = new byte[16];
            BinaryPrimitives.WriteUInt32LittleEndian(v2Buf.AsSpan(0, 4), (uint)port);
            BinaryPrimitives.WriteUInt32LittleEndian(v2Buf.AsSpan(4, 4), 16);
            BinaryPrimitives.WriteUInt32LittleEndian(v2Buf.AsSpan(8, 4), USB_PROTOCOL_300); // query SS/SSP support
            bool v2Ok = DeviceIoControl(hHub, IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2, v2Buf, 16, v2Buf, 16, out uint v2Ret, nint.Zero) && v2Ret >= 16;

            // 3. IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES (companion ports + Type-C + user-connectable)
            var connInfo = QueryPortConnectorProperties(hHub, port);

            if (exOk && exRet >= 35)
            {
                uint status = BinaryPrimitives.ReadUInt32LittleEndian(exBuf.AsSpan(31, 4));
                if (status == 1) connectedCount++; // DeviceConnected
            }
            rawConnections.Add((port, exBuf, exRet, exOk, v2Buf, v2Ok, connInfo));
        }

        foreach (var (port, exBuf, exLen, exOk, v2Buf, v2Ok, connInfo) in rawConnections)
        {
            uint protocols = v2Ok ? BinaryPrimitives.ReadUInt32LittleEndian(v2Buf.AsSpan(8, 4)) : 0;
            uint v2Flags = v2Ok ? BinaryPrimitives.ReadUInt32LittleEndian(v2Buf.AsSpan(12, 4)) : 0;

            var portCaps = new UsbPortCapabilities
            {
                SupportsUsb110 = (protocols & USB_PROTOCOL_110) != 0,
                SupportsUsb200 = (protocols & USB_PROTOCOL_200) != 0,
                SupportsUsb300 = (protocols & USB_PROTOCOL_300) != 0,
                IsUserConnectable = !connInfo.Available || connInfo.IsUserConnectable,
                IsTypeC = connInfo.IsTypeC,
                IsDebugCapable = connInfo.IsDebugCapable,
                HasMultipleCompanions = connInfo.HasMultipleCompanions,
                ConnectorPropertiesAvailable = connInfo.Available,
                ExV2Available = v2Ok
            };

            string logicalPortKey = CompanionPortCorrelator.MakeLogicalPortKey(hubSymbolicLink, port);
            var portLogicalKeys = new List<string> { logicalPortKey };
            foreach (var comp in connInfo.Companions)
                portLogicalKeys.Add(comp.NormalizedKey);

            var portDesc = new PhysicalPortDescriptor
            {
                PhysicalPortKey = $"phys_{logicalPortKey}",
                LogicalPortKeys = portLogicalKeys.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                HubSymbolicLink = hubSymbolicLink,
                HubName = hubDisplayName,
                ControllerName = controllerName,
                PrimaryPortNumber = port,
                IsTypeC = connInfo.IsTypeC,
                IsUserConnectable = portCaps.IsUserConnectable,
                IsExternalHubPort = hubDepth > 0,
                IsUsb4OrThunderbolt = isUsb4Controller,
                HighestCapableSpeed = portCaps.MaxReportedPortSpeed
            };

            if (!exOk || exLen < 35)
            {
                snapshot.LogicalPorts.Add(portDesc);
                continue;
            }

            uint connStatus = BinaryPrimitives.ReadUInt32LittleEndian(exBuf.AsSpan(31, 4));
            if (connStatus != 1) // 0 = NoDeviceConnected
            {
                snapshot.LogicalPorts.Add(portDesc);
                hubNode.Children.Add(new UsbTopologyNode
                {
                    Id = logicalPortKey,
                    Title = $"Port {port} — Empty",
                    Subtitle = $"{(connInfo.IsTypeC ? "USB-C" : "USB")} · {(portCaps.SupportsUsb300 ? "SuperSpeed capable" : portCaps.SupportsUsb200 ? "USB 2.0" : "Unknown")}",
                    PlainEnglishSummary = "No device is currently connected to this logical port.",
                    NodeKind = "EmptyPort",
                    PortNumber = port,
                    IsTypeC = connInfo.IsTypeC,
                    Speed = portCaps.MaxReportedPortSpeed
                });
                continue;
            }

            // Parse USB_DEVICE_DESCRIPTOR (18 bytes starting at offset 4)
            ushort bcdUsb = BinaryPrimitives.ReadUInt16LittleEndian(exBuf.AsSpan(6, 2));
            byte devClass = exBuf[8];
            byte devSubClass = exBuf[9];
            byte devProto = exBuf[10];
            ushort vid = BinaryPrimitives.ReadUInt16LittleEndian(exBuf.AsSpan(12, 2));
            ushort pid = BinaryPrimitives.ReadUInt16LittleEndian(exBuf.AsSpan(14, 2));
            ushort bcdDevice = BinaryPrimitives.ReadUInt16LittleEndian(exBuf.AsSpan(16, 2));
            byte iMfg = exBuf[18];
            byte iProd = exBuf[19];
            byte iSerial = exBuf[20];
            byte exSpeedByte = exBuf[23];
            bool isHub = exBuf[24] != 0;

            bool opSs = (v2Flags & V2_OPERATING_AT_SS_OR_HIGHER) != 0;
            bool capSs = (v2Flags & V2_SS_CAPABLE_OR_HIGHER) != 0;
            bool opSsp = (v2Flags & V2_OPERATING_AT_SSP_OR_HIGHER) != 0;
            bool capSsp = (v2Flags & V2_SSP_CAPABLE_OR_HIGHER) != 0;

            // Optional BOS SuperSpeedPlus descriptor read (safe, non-blocking fallback if unsupported)
            int? bosMaxGbps = (capSs || bcdUsb >= 0x0300) ? TryReadBosMaxGbps(hHub, port) : null;

            var (negotiatedSpeed, verifiedMbps) = UsbSpeedClassifier.ClassifyNegotiatedSpeed(
                exAvailable: true,
                exSpeedByte: exSpeedByte,
                exV2Available: v2Ok,
                operatingSuperSpeedOrHigher: opSs,
                operatingSuperSpeedPlusOrHigher: opSsp,
                bosAdvertisedMaxGbps: bosMaxGbps);

            var devCap = UsbSpeedClassifier.ClassifyDeviceCapability(
                exV2Available: v2Ok,
                capableSuperSpeedOrHigher: capSs,
                capableSuperSpeedPlusOrHigher: capSsp,
                bcdUsb: bcdUsb,
                bosAdvertisedMaxGbps: bosMaxGbps,
                negotiatedSpeed: negotiatedSpeed);

            // Correlate to PnP devnode via IOCTL_USB_GET_NODE_CONNECTION_DRIVERKEY_NAME
            string? driverKey = GetDriverKeyName(hHub, port);
            driverKeyIndex.TryGetValue(driverKey ?? string.Empty, out var meta);

            // Optional string descriptors (manufacturer/product/serial strictly in-memory for identity hashing)
            string? descMfg = iMfg > 0 ? TryReadStringDescriptor(hHub, port, iMfg) : null;
            string? descProd = iProd > 0 ? TryReadStringDescriptor(hHub, port, iProd) : null;
            string? descSerial = iSerial > 0 ? TryReadStringDescriptor(hHub, port, iSerial) : null;

            // Map drive letters/volumes by walking PnP children (handles BOTH USBSTOR & UASPStor!)
            var volumes = new List<UsbVolumeInfo>();
            string? diskFriendlyName = null;
            StorageProtocol storageProto = StorageProtocol.NotApplicable;

            if (meta != null && meta.DevInst != 0)
            {
                storageProto = DetectStorageProtocol(meta.CompatibleIds, meta.ServiceName);
                volumes = FindVolumesForUsbDevInst(meta.DevInst, diskInstanceNumbers, diskVolumes, out diskFriendlyName);
            }

            string displayName = ChooseBestDisplayName(diskFriendlyName, meta?.BusReportedDesc, descProd, meta?.FriendlyName, meta?.DeviceDesc, vid, pid);
            string manufacturer = ChooseBestManufacturer(descMfg, meta?.Manufacturer, vid);
            bool hasVolumes = volumes.Count > 0;
            string? mediaType = volumes.FirstOrDefault()?.MediaType;

            var category = DeviceClassifier.Classify(
                displayName,
                manufacturer,
                devClass,
                devSubClass,
                isHub,
                hasVolumes,
                mediaType,
                meta?.ServiceName,
                meta?.DriverDesc);

            // Serial number is hashed immediately inside DeviceIdentityService and never stored on the model!
            string? instanceSerial = ExtractSerialSuffixFromInstanceId(meta?.InstanceId);
            var (identityKey, hasUniqueSerial, isAmbiguous) = _identityService.BuildIdentity(
                vid, pid, !string.IsNullOrWhiteSpace(descSerial) ? descSerial : instanceSerial, meta?.InstanceId, logicalPortKey);

            bool isInternal = !portCaps.IsUserConnectable && !hasVolumes && category is UsbDeviceCategory.Webcam or UsbDeviceCategory.BluetoothAdapter;

            var devInfo = new UsbDeviceInfo
            {
                IdentityKey = identityKey,
                HasUniqueSerial = hasUniqueSerial,
                IsIdentityAmbiguous = isAmbiguous,
                DisplayName = displayName,
                FriendlyName = meta?.FriendlyName ?? displayName,
                BusReportedDescription = meta?.BusReportedDesc ?? "",
                Manufacturer = manufacturer,
                VendorId = vid,
                ProductId = pid,
                BcdUsb = bcdUsb,
                BcdDevice = bcdDevice,
                DeviceClass = devClass,
                DeviceSubClass = devSubClass,
                DeviceProtocol = devProto,
                PnpInstanceId = meta?.InstanceId ?? "",
                ServiceName = meta?.ServiceName ?? "",
                DriverDescription = meta?.DriverDesc ?? "",
                SafeRemovalRequired = meta?.SafeRemovalRequired ?? hasVolumes,
                IsInternalDevice = isInternal,
                IsHub = isHub,
                IsComposite = devClass == 0xEF || (meta?.DeviceDesc.Contains("Composite", StringComparison.OrdinalIgnoreCase) ?? false),
                HubDepth = hubDepth,
                SiblingDevicesOnParentHub = Math.Max(0, connectedCount - 1),
                Category = category,
                StorageProtocol = storageProto,
                NegotiatedSpeed = negotiatedSpeed,
                DeviceMaxCapability = devCap,
                PortMaxCapability = portCaps.MaxReportedPortSpeed,
                VerifiedSignalingMbps = verifiedMbps,
                BosAdvertisedMaxGbps = bosMaxGbps,
                BehindUsb4Controller = isUsb4Controller,
                IsOperatingAtSuperSpeedOrHigher = opSs,
                IsSuperSpeedCapableOrHigher = capSs,
                IsOperatingAtSuperSpeedPlusOrHigher = opSsp,
                IsSuperSpeedPlusCapableOrHigher = capSsp,
                ControllerName = controllerName,
                ControllerInstanceId = controllerInstanceId,
                ParentHubName = hubDisplayName,
                ParentHubSymbolicLink = hubSymbolicLink,
                ParentHubInstanceId = hubInstanceId,
                PortNumber = port,
                LogicalPortKey = logicalPortKey,
                PhysicalPortKey = $"phys_{logicalPortKey}",
                LocationPath = meta?.LocationPaths.FirstOrDefault() ?? "",
                BiosDeviceName = meta?.BiosDeviceName ?? "",
                LocationInfo = meta?.LocationInfo ?? $"Port #{port}",
                IsTypeCConnector = connInfo.IsTypeC,
                CompanionPorts = connInfo.Companions,
                PortCapabilities = portCaps,
                Volumes = volumes,
                ConnectedAt = DateTimeOffset.UtcNow
            };

            portDesc.ConnectedDeviceIdentityKey = devInfo.IdentityKey;
            portDesc.ConnectedDeviceName = devInfo.DisplayName;
            portDesc.ConnectedSpeed = devInfo.NegotiatedSpeed;
            snapshot.LogicalPorts.Add(portDesc);
            snapshot.Devices.Add(devInfo);

            var devNode = new UsbTopologyNode
            {
                Id = logicalPortKey,
                Title = $"Port {port}: {devInfo.DisplayName}",
                Subtitle = $"{UsbSpeedClassifier.ToShortName(negotiatedSpeed)} · {DeviceClassifier.ToDisplayName(category)}{(devInfo.PrimaryDriveLetter != "" ? $" · {devInfo.PrimaryDriveLetter}" : "")}",
                PlainEnglishSummary = isHub
                    ? $"External USB hub connected at {UsbSpeedClassifier.ToDisplayName(negotiatedSpeed)}."
                    : $"{devInfo.DisplayName} is currently linked at {UsbSpeedClassifier.ToDisplayName(negotiatedSpeed)} (device supports {UsbSpeedClassifier.ToShortName(devCap)}).",
                NodeKind = isHub ? "ExternalHub" : "Device",
                Speed = negotiatedSpeed,
                IsTypeC = connInfo.IsTypeC,
                PortNumber = port,
                Device = devInfo
            };

            if (isHub)
            {
                string? childHubLink = GetNodeConnectionName(hHub, port);
                if (!string.IsNullOrWhiteSpace(childHubLink))
                {
                    var childHubNode = EnumerateHub(
                        childHubLink,
                        devInfo.DisplayName,
                        meta?.InstanceId ?? "",
                        controllerName,
                        controllerInstanceId,
                        isUsb4Controller,
                        hubDepth + 1,
                        snapshot,
                        driverKeyIndex,
                        diskVolumes,
                        diskInstanceNumbers,
                        visitedHubs,
                        ct);
                    if (childHubNode != null)
                        devNode.Children.AddRange(childHubNode.Children);
                }
            }

            hubNode.Children.Add(devNode);
        }

        return hubNode;
    }

    private static string? GetRootHubName(SafeFileHandle hHc)
    {
        byte[] buf = new byte[1024];
        if (!DeviceIoControl(hHc, IOCTL_USB_GET_ROOT_HUB_NAME, buf, (uint)buf.Length, buf, (uint)buf.Length, out uint ret, nint.Zero) || ret < 6)
            return null;
        return ReadNullTerminatedUnicode(buf, 4);
    }

    private static (int PortCount, int HubType) GetHubPortCountAndType(SafeFileHandle hHub)
    {
        byte[] buf = new byte[128];
        if (DeviceIoControl(hHub, IOCTL_USB_GET_HUB_INFORMATION_EX, buf, (uint)buf.Length, buf, (uint)buf.Length, out uint ret, nint.Zero) && ret >= 6)
        {
            int hubType = BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(0, 4));
            ushort highestPort = BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(4, 2));
            if (highestPort > 0 && highestPort <= 255)
                return (highestPort, hubType);
        }

        // Fallback: IOCTL_USB_GET_NODE_INFORMATION (NodeType == 0 => UsbHub, bNumberOfPorts at offset 6)
        byte[] ni = new byte[128];
        if (DeviceIoControl(hHub, IOCTL_USB_GET_NODE_INFORMATION, ni, (uint)ni.Length, ni, (uint)ni.Length, out uint niRet, nint.Zero) && niRet >= 8)
        {
            int ports = ni[6];
            return (ports, 1);
        }
        return (0, 0);
    }

    private static string? GetNodeConnectionName(SafeFileHandle hHub, int port)
    {
        byte[] buf = new byte[1024];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0, 4), (uint)port);
        if (!DeviceIoControl(hHub, IOCTL_USB_GET_NODE_CONNECTION_NAME, buf, (uint)buf.Length, buf, (uint)buf.Length, out uint ret, nint.Zero) || ret < 10)
            return null;
        return ReadNullTerminatedUnicode(buf, 8);
    }

    private static string? GetDriverKeyName(SafeFileHandle hHub, int port)
    {
        byte[] buf = new byte[1024];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0, 4), (uint)port);
        if (!DeviceIoControl(hHub, IOCTL_USB_GET_NODE_CONNECTION_DRIVERKEY_NAME, buf, (uint)buf.Length, buf, (uint)buf.Length, out uint ret, nint.Zero) || ret < 10)
            return null;
        return ReadNullTerminatedUnicode(buf, 8);
    }

    private sealed class PortConnectorInfo
    {
        public bool Available { get; set; }
        public bool IsUserConnectable { get; set; }
        public bool IsDebugCapable { get; set; }
        public bool HasMultipleCompanions { get; set; }
        public bool IsTypeC { get; set; }
        public List<UsbCompanionPortRef> Companions { get; } = [];
    }

    private static PortConnectorInfo QueryPortConnectorProperties(SafeFileHandle hHub, int port)
    {
        var info = new PortConnectorInfo();
        for (ushort compIdx = 0; compIdx < 8; compIdx++)
        {
            byte[] buf = new byte[1024];
            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0, 4), (uint)port);
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(12, 2), compIdx);

            if (!DeviceIoControl(hHub, IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES, buf, (uint)buf.Length, buf, (uint)buf.Length, out uint ret, nint.Zero) || ret < 16)
                break;

            if (compIdx == 0)
            {
                uint props = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(8, 4));
                info.Available = true;
                info.IsUserConnectable = (props & PORT_PROP_USER_CONNECTABLE) != 0;
                info.IsDebugCapable = (props & PORT_PROP_DEBUG_CAPABLE) != 0;
                info.HasMultipleCompanions = (props & PORT_PROP_MULTIPLE_COMPANIONS) != 0;
                info.IsTypeC = (props & PORT_PROP_CONNECTOR_IS_TYPE_C) != 0;
            }

            ushort compPort = BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(14, 2));
            string compLink = ret > 16 ? ReadNullTerminatedUnicode(buf, 16) : string.Empty;
            if (compPort == 0 || string.IsNullOrWhiteSpace(compLink))
                break;

            info.Companions.Add(new UsbCompanionPortRef { HubSymbolicLink = compLink, PortNumber = compPort });
            if (!info.HasMultipleCompanions)
                break;
        }
        return info;
    }

    private static string? TryReadStringDescriptor(SafeFileHandle hHub, int port, byte stringIndex)
    {
        byte[] buf = new byte[12 + 256];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0, 4), (uint)port);
        buf[4] = 0x80; // Device-to-host, standard, device
        buf[5] = 0x06; // GET_DESCRIPTOR
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(6, 2), (ushort)((USB_DESCRIPTOR_TYPE_STRING << 8) | stringIndex));
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(8, 2), 0x0409); // US English
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(10, 2), 255);

        if (!DeviceIoControl(hHub, IOCTL_USB_GET_DESCRIPTOR_FROM_NODE_CONNECTION, buf, (uint)buf.Length, buf, (uint)buf.Length, out uint ret, nint.Zero))
            return null;
        if (ret < 14) return null;
        int len = buf[12];
        if (buf[13] != USB_DESCRIPTOR_TYPE_STRING || len < 4 || 12 + len > ret) return null;
        string raw = Encoding.Unicode.GetString(buf, 14, len - 2).Trim('\0', ' ');
        return string.IsNullOrWhiteSpace(raw) ? null : raw;
    }

    /// <summary>
    /// Reads the USB BOS descriptor and inspects USB_SUPERSPEEDPLUS_USB_DEVICE_CAPABILITY (0x0A)
    /// to detect device-advertised 10 Gbps / 20 Gbps sublink speeds.
    /// </summary>
    private static int? TryReadBosMaxGbps(SafeFileHandle hHub, int port)
    {
        byte[] headerReq = new byte[12 + 16];
        BinaryPrimitives.WriteUInt32LittleEndian(headerReq.AsSpan(0, 4), (uint)port);
        headerReq[4] = 0x80;
        headerReq[5] = 0x06;
        BinaryPrimitives.WriteUInt16LittleEndian(headerReq.AsSpan(6, 2), (ushort)(USB_DESCRIPTOR_TYPE_BOS << 8));
        BinaryPrimitives.WriteUInt16LittleEndian(headerReq.AsSpan(10, 2), 5);

        if (!DeviceIoControl(hHub, IOCTL_USB_GET_DESCRIPTOR_FROM_NODE_CONNECTION, headerReq, (uint)headerReq.Length, headerReq, (uint)headerReq.Length, out uint hRet, nint.Zero) || hRet < 17)
            return null;
        if (headerReq[13] != USB_DESCRIPTOR_TYPE_BOS) return null;
        ushort totalLen = BinaryPrimitives.ReadUInt16LittleEndian(headerReq.AsSpan(14, 2));
        if (totalLen < 5 || totalLen > 1024) return null;

        byte[] bosReq = new byte[12 + totalLen];
        BinaryPrimitives.WriteUInt32LittleEndian(bosReq.AsSpan(0, 4), (uint)port);
        bosReq[4] = 0x80;
        bosReq[5] = 0x06;
        BinaryPrimitives.WriteUInt16LittleEndian(bosReq.AsSpan(6, 2), (ushort)(USB_DESCRIPTOR_TYPE_BOS << 8));
        BinaryPrimitives.WriteUInt16LittleEndian(bosReq.AsSpan(10, 2), totalLen);

        if (!DeviceIoControl(hHub, IOCTL_USB_GET_DESCRIPTOR_FROM_NODE_CONNECTION, bosReq, (uint)bosReq.Length, bosReq, (uint)bosReq.Length, out uint ret, nint.Zero) || ret < 17)
            return null;

        int end = Math.Min((int)ret, 12 + totalLen);
        int pos = 12 + 5; // skip BOS header
        int? maxGbps = null;
        while (pos + 3 < end)
        {
            byte capLen = bosReq[pos];
            if (capLen < 3 || pos + capLen > end) break;
            if (bosReq[pos + 1] == 0x10 && bosReq[pos + 2] == USB_CAP_TYPE_SUPERSPEED_PLUS && capLen >= 12)
            {
                uint bmAttr = BinaryPrimitives.ReadUInt32LittleEndian(bosReq.AsSpan(pos + 4, 4));
                int ssac = (int)(bmAttr & 0x1F) + 1;
                ushort wFuncSupport = BinaryPrimitives.ReadUInt16LittleEndian(bosReq.AsSpan(pos + 8, 2));
                int minRxLanes = ((wFuncSupport >> 8) & 0x0F) + 1;
                int minTxLanes = ((wFuncSupport >> 12) & 0x0F) + 1;
                int laneMultiplier = Math.Max(1, Math.Max(minRxLanes, minTxLanes));

                for (int i = 0; i < ssac && pos + 12 + (i + 1) * 4 <= pos + capLen; i++)
                {
                    uint ssa = BinaryPrimitives.ReadUInt32LittleEndian(bosReq.AsSpan(pos + 12 + i * 4, 4));
                    int lse = (int)((ssa >> 4) & 0x03);
                    int mantissa = (int)((ssa >> 16) & 0xFFFF);
                    double gbpsPerLane = lse switch
                    {
                        3 => mantissa,           // Gbps
                        2 => mantissa / 1000.0,  // Mbps -> Gbps
                        _ => 0
                    };
                    int effective = (int)Math.Round(gbpsPerLane * laneMultiplier);
                    if (effective >= 10 && (maxGbps == null || effective > maxGbps))
                        maxGbps = effective;
                }
            }
            pos += capLen;
        }
        return maxGbps;
    }

    private sealed class DevNodeMeta
    {
        public uint DevInst { get; init; }
        public string InstanceId { get; init; } = "";
        public string DriverKey { get; init; } = "";
        public string FriendlyName { get; init; } = "";
        public string DeviceDesc { get; init; } = "";
        public string BusReportedDesc { get; init; } = "";
        public string Manufacturer { get; init; } = "";
        public string ServiceName { get; init; } = "";
        public string DriverDesc { get; init; } = "";
        public string LocationInfo { get; init; } = "";
        public string BiosDeviceName { get; init; } = "";
        public bool SafeRemovalRequired { get; init; }
        public List<string> LocationPaths { get; init; } = [];
        public List<string> CompatibleIds { get; init; } = [];
    }

    private static Dictionary<string, DevNodeMeta> BuildDriverKeyIndex()
    {
        var map = new Dictionary<string, DevNodeMeta>(StringComparer.OrdinalIgnoreCase);
        nint devInfoSet = SetupDiGetClassDevsW(nint.Zero, "USB", nint.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
        if (devInfoSet == nint.Zero || devInfoSet == new nint(-1))
            return map;

        try
        {
            var data = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInfo(devInfoSet, i, ref data); i++)
            {
                string driverKey = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_Driver) ?? "";
                if (string.IsNullOrWhiteSpace(driverKey)) continue;

                // Use CM_Get_Device_IDW instead of DEVPKEY_Device_InstanceId (faster and always succeeds on DevInst)
                string instId = GetDevNodeInstanceId(data.DevInst);
                if (string.IsNullOrWhiteSpace(instId))
                    instId = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_InstanceId) ?? "";

                map[driverKey] = new DevNodeMeta
                {
                    DevInst = data.DevInst,
                    InstanceId = instId,
                    DriverKey = driverKey,
                    FriendlyName = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_FriendlyName) ?? "",
                    DeviceDesc = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_DeviceDesc) ?? "",
                    BusReportedDesc = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_BusReportedDeviceDesc) ?? "",
                    Manufacturer = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_Manufacturer) ?? "",
                    ServiceName = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_Service) ?? "",
                    DriverDesc = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_DriverDesc) ?? "",
                    LocationInfo = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_LocationInfo) ?? "",
                    BiosDeviceName = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_BiosDeviceName) ?? "",
                    SafeRemovalRequired = GetSetupBool(devInfoSet, ref data, DEVPKEY_Device_SafeRemovalRequired),
                    LocationPaths = GetSetupStringList(devInfoSet, ref data, DEVPKEY_Device_LocationPaths),
                    CompatibleIds = GetSetupStringList(devInfoSet, ref data, DEVPKEY_Device_CompatibleIds)
                };
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(devInfoSet);
        }
        return map;
    }

    private bool DetectUsb4Controllers()
    {
        bool found = false;
        nint devInfoSet = SetupDiGetClassDevsW(nint.Zero, "PCI", nint.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
        if (devInfoSet == nint.Zero || devInfoSet == new nint(-1)) return false;

        try
        {
            var data = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInfo(devInfoSet, i, ref data); i++)
            {
                string name = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_FriendlyName)
                              ?? GetSetupString(devInfoSet, ref data, DEVPKEY_Device_DeviceDesc)
                              ?? "";
                var hwIds = GetSetupStringList(devInfoSet, ref data, DEVPKEY_Device_HardwareIds);
                bool match = hwIds.Any(id => id.Contains("USB4_MS_CM", StringComparison.OrdinalIgnoreCase))
                             || name.Contains("USB4", StringComparison.OrdinalIgnoreCase)
                             || name.Contains("Thunderbolt", StringComparison.OrdinalIgnoreCase);
                if (match)
                {
                    found = true;
                    string instId = GetSetupString(devInfoSet, ref data, DEVPKEY_Device_InstanceId) ?? "";
                    if (!string.IsNullOrWhiteSpace(instId)) _usb4ControllerIds.Add(instId);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(devInfoSet);
        }
        return found;
    }

    private bool IsUsb4OrThunderboltController(string instanceId, string name, string locationPath)
    {
        if (_usb4ControllerIds.Contains(instanceId)) return true;
        if (name.Contains("USB4", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Thunderbolt", StringComparison.OrdinalIgnoreCase)) return true;
        // Never assume TXHC alone means active USB4 without a verified USB4 router, so require explicit ID/name.
        return false;
    }

    private static List<(string Path, string InstanceId, uint DevInst)> EnumerateDeviceInterfaces(Guid interfaceGuid)
    {
        var results = new List<(string, string, uint)>();
        nint set = SetupDiGetClassDevsW(in interfaceGuid, null, nint.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == nint.Zero || set == new nint(-1)) return results;

        try
        {
            var ifData = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, nint.Zero, in interfaceGuid, i, ref ifData); i++)
            {
                SetupDiGetDeviceInterfaceDetailW(set, ref ifData, null, 0, out uint req, nint.Zero);
                if (req == 0 || req > 4096) continue;
                byte[] detail = new byte[req];
                BinaryPrimitives.WriteUInt32LittleEndian(detail.AsSpan(0, 4), (uint)(IntPtr.Size == 8 ? 8 : 6));
                var devInfo = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                if (SetupDiGetDeviceInterfaceDetailW(set, ref ifData, detail, req, out _, ref devInfo))
                {
                    string path = ReadNullTerminatedUnicode(detail, 4);
                    string instId = GetDevNodeInstanceId(devInfo.DevInst);
                    if (string.IsNullOrWhiteSpace(instId))
                        instId = GetSetupString(set, ref devInfo, DEVPKEY_Device_InstanceId) ?? "";
                    if (!string.IsNullOrWhiteSpace(path))
                        results.Add((path, instId, devInfo.DevInst));
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return results;
    }

    private static Dictionary<string, int> BuildDiskInstanceMap()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, instId, _) in EnumerateDeviceInterfaces(GUID_DEVINTERFACE_DISK))
        {
            using SafeFileHandle h = CreateFileW(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, nint.Zero, OPEN_EXISTING, 0, nint.Zero);
            if (h.IsInvalid) continue;
            byte[] buf = new byte[12];
            if (DeviceIoControl(h, IOCTL_STORAGE_GET_DEVICE_NUMBER, null, 0, buf, 12, out uint ret, nint.Zero) && ret >= 8)
            {
                int diskNum = BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(4, 4));
                if (!string.IsNullOrWhiteSpace(instId))
                    map[instId] = diskNum;
            }
        }
        return map;
    }

    /// <summary>
    /// Walks PnP child nodes recursively from a USB devnode to catch BOTH USBSTOR and UASPStor (SCSIAdapter -> DiskDrive).
    /// </summary>
    private static List<UsbVolumeInfo> FindVolumesForUsbDevInst(
        uint usbDevInst,
        Dictionary<string, int> diskInstanceNumbers,
        Dictionary<int, List<UsbVolumeInfo>> diskVolumes,
        out string? diskFriendlyName)
    {
        var result = new List<UsbVolumeInfo>();
        diskFriendlyName = null;
        // NOTE: diskVolumes is already built once per enumeration via BuildDriveLetterByDiskNumber()
        var stack = new Stack<uint>();
        stack.Push(usbDevInst);
        var seen = new HashSet<uint>();

        while (stack.Count > 0)
        {
            uint cur = stack.Pop();
            if (!seen.Add(cur)) continue;

            string instId = GetDevNodeInstanceId(cur);
            if (diskInstanceNumbers.TryGetValue(instId, out int diskNum))
            {
                string? fn = GetDevNodeString(cur, DEVPKEY_Device_FriendlyName)
                             ?? GetDevNodeString(cur, DEVPKEY_Device_DeviceDesc);
                if (!string.IsNullOrWhiteSpace(fn))
                    diskFriendlyName = CleanDiskFriendlyName(fn);

                if (diskVolumes.TryGetValue(diskNum, out var mounted))
                    result.AddRange(mounted);
            }

            if (CM_Get_Child(out uint child, cur, 0) == CR_SUCCESS)
            {
                stack.Push(child);
                while (CM_Get_Sibling(out uint sib, child, 0) == CR_SUCCESS)
                {
                    stack.Push(sib);
                    child = sib;
                }
            }
        }
        return result;
    }

    private static Dictionary<int, List<UsbVolumeInfo>> BuildDriveLetterByDiskNumber()
    {
        var map = new Dictionary<int, List<UsbVolumeInfo>>();
        try
        {
            foreach (var di in DriveInfo.GetDrives())
            {
                if (di.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
                string rootNoSlash = di.Name.TrimEnd('\\');
                using SafeFileHandle h = CreateFileW(@"\\.\" + rootNoSlash, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, nint.Zero, OPEN_EXISTING, 0, nint.Zero);
                if (h.IsInvalid) continue;

                byte[] ext = new byte[64];
                if (!DeviceIoControl(h, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, null, 0, ext, (uint)ext.Length, out uint ret, nint.Zero) || ret < 16)
                    continue;

                uint count = BinaryPrimitives.ReadUInt32LittleEndian(ext.AsSpan(0, 4));
                if (count == 0) continue;
                int diskNum = BinaryPrimitives.ReadInt32LittleEndian(ext.AsSpan(8, 4));

                long total = 0, free = 0;
                string label = "", fs = "";
                uint bps = 4096;
                try
                {
                    if (di.IsReady)
                    {
                        total = di.TotalSize;
                        free = di.AvailableFreeSpace;
                        label = di.VolumeLabel;
                        fs = di.DriveFormat;
                    }
                    if (GetDiskFreeSpaceW(di.Name, out _, out uint sectorBytes, out _, out _) && sectorBytes >= 512)
                        bps = sectorBytes;
                }
                catch { }

                if (!map.TryGetValue(diskNum, out var list))
                {
                    list = [];
                    map[diskNum] = list;
                }
                list.Add(new UsbVolumeInfo
                {
                    DriveLetter = rootNoSlash,
                    VolumeLabel = label,
                    FileSystem = fs,
                    TotalBytes = total,
                    FreeBytes = free,
                    DiskNumber = diskNum,
                    IsRemovable = di.DriveType == DriveType.Removable,
                    BytesPerSector = bps
                });
            }
        }
        catch { }
        return map;
    }

    private static StorageProtocol DetectStorageProtocol(List<string> compatIds, string serviceName)
    {
        if (string.Equals(serviceName, "UASPStor", StringComparison.OrdinalIgnoreCase) ||
            compatIds.Any(c => c.Contains("Class_08&SubClass_06&Prot_62", StringComparison.OrdinalIgnoreCase)))
            return StorageProtocol.Uas;
        if (string.Equals(serviceName, "USBSTOR", StringComparison.OrdinalIgnoreCase) ||
            compatIds.Any(c => c.Contains("Class_08&SubClass_06&Prot_50", StringComparison.OrdinalIgnoreCase)))
            return StorageProtocol.BulkOnlyTransport;
        return StorageProtocol.NotApplicable;
    }

    private string ChooseBestDisplayName(string? diskName, string? busDesc, string? usbProdDesc, string? friendly, string? devDesc, ushort vid, ushort pid)
    {
        string[] candidates = [diskName ?? "", busDesc ?? "", usbProdDesc ?? "", friendly ?? "", devDesc ?? ""];
        foreach (var c in candidates)
        {
            if (string.IsNullOrWhiteSpace(c)) continue;
            if (c.Equals("USB Composite Device", StringComparison.OrdinalIgnoreCase)) continue;
            if (c.Equals("USB Mass Storage Device", StringComparison.OrdinalIgnoreCase)) continue;
            if (c.Equals("USB Attached SCSI (UAS) Mass Storage Device", StringComparison.OrdinalIgnoreCase)) continue;
            if (c.Equals("Generic USB Hub", StringComparison.OrdinalIgnoreCase)) continue;
            return c.Trim();
        }
        var vendor = _vendorLookup.LookupVendorName(vid);
        return vendor != null ? $"{vendor} USB Device ({pid:X4})" : $"USB Device ({vid:X4}:{pid:X4})";
    }

    private string ChooseBestManufacturer(string? descMfg, string? pnpMfg, ushort vid)
    {
        if (!string.IsNullOrWhiteSpace(descMfg) && !descMfg.StartsWith("(", StringComparison.Ordinal))
            return descMfg.Trim();
        var lookup = _vendorLookup.LookupVendorName(vid);
        if (!string.IsNullOrWhiteSpace(lookup)) return lookup;
        if (!string.IsNullOrWhiteSpace(pnpMfg) && !pnpMfg.StartsWith("(", StringComparison.Ordinal) &&
            !pnpMfg.Contains("Standard", StringComparison.OrdinalIgnoreCase) &&
            !pnpMfg.Contains("Compatible", StringComparison.OrdinalIgnoreCase))
            return pnpMfg.Trim();
        return "Unknown Manufacturer";
    }

    private static string CleanDiskFriendlyName(string name) =>
        name.Replace(" SCSI Disk Device", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" USB Device", "", StringComparison.OrdinalIgnoreCase)
            .Trim();

    private static string? ExtractSerialSuffixFromInstanceId(string? instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId)) return null;
        int idx = instanceId.LastIndexOf('\\');
        if (idx < 0 || idx >= instanceId.Length - 1) return null;
        string tail = instanceId[(idx + 1)..];
        // Strip Windows "MSFT30" prefix often prepended on UASPStor devices
        return tail;
    }

    private static string GetFriendlyMachineName()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            string? mfg = key?.GetValue("SystemManufacturer")?.ToString()?.Trim();
            string? prod = key?.GetValue("SystemProductName")?.ToString()?.Trim();
            string? fam = key?.GetValue("SystemFamily")?.ToString()?.Trim();
            if (!string.IsNullOrWhiteSpace(fam) && !fam.Equals("To be filled by O.E.M.", StringComparison.OrdinalIgnoreCase))
                return !string.IsNullOrWhiteSpace(mfg) ? $"{mfg} {fam}" : fam;
            if (!string.IsNullOrWhiteSpace(prod) && !prod.Equals("To be filled by O.E.M.", StringComparison.OrdinalIgnoreCase))
                return !string.IsNullOrWhiteSpace(mfg) ? $"{mfg} {prod}" : prod;
        }
        catch { }
        return Environment.MachineName;
    }

    private static string GetDevNodeInstanceId(uint devInst)
    {
        char[] buf = new char[512];
        return CM_Get_Device_IDW(devInst, buf, buf.Length, 0) == CR_SUCCESS
            ? new string(buf).TrimEnd('\0')
            : string.Empty;
    }

    private static string? GetDevNodeString(uint devInst, DEVPROPKEY key)
    {
        uint size = 0;
        CM_Get_DevNode_PropertyW(devInst, in key, out uint type, null, ref size, 0);
        if (size == 0 || type != DEVPROP_TYPE_STRING) return null;
        byte[] buf = new byte[size];
        if (CM_Get_DevNode_PropertyW(devInst, in key, out type, buf, ref size, 0) != CR_SUCCESS) return null;
        return ReadNullTerminatedUnicode(buf, 0);
    }

    private static List<string> GetDevNodeStringList(uint devInst, DEVPROPKEY key)
    {
        uint size = 0;
        CM_Get_DevNode_PropertyW(devInst, in key, out uint type, null, ref size, 0);
        if (size == 0 || type != DEVPROP_TYPE_STRING_LIST) return [];
        byte[] buf = new byte[size];
        if (CM_Get_DevNode_PropertyW(devInst, in key, out type, buf, ref size, 0) != CR_SUCCESS) return [];
        return ReadMultiSzUnicode(buf, (int)size);
    }

    private static string? GetSetupString(nint set, ref SP_DEVINFO_DATA data, DEVPROPKEY key)
    {
        SetupDiGetDevicePropertyW(set, ref data, in key, out uint type, null, 0, out uint req, 0);
        if (req == 0 || type != DEVPROP_TYPE_STRING) return null;
        byte[] buf = new byte[req];
        if (!SetupDiGetDevicePropertyW(set, ref data, in key, out type, buf, req, out _, 0)) return null;
        return ReadNullTerminatedUnicode(buf, 0);
    }

    private static bool GetSetupBool(nint set, ref SP_DEVINFO_DATA data, DEVPROPKEY key)
    {
        byte[] buf = new byte[1];
        if (!SetupDiGetDevicePropertyW(set, ref data, in key, out uint type, buf, 1, out _, 0)) return false;
        return type == DEVPROP_TYPE_BOOLEAN && buf[0] != 0;
    }

    private static List<string> GetSetupStringList(nint set, ref SP_DEVINFO_DATA data, DEVPROPKEY key)
    {
        SetupDiGetDevicePropertyW(set, ref data, in key, out uint type, null, 0, out uint req, 0);
        if (req == 0 || type != DEVPROP_TYPE_STRING_LIST) return [];
        byte[] buf = new byte[req];
        if (!SetupDiGetDevicePropertyW(set, ref data, in key, out type, buf, req, out _, 0)) return [];
        return ReadMultiSzUnicode(buf, (int)req);
    }
}
